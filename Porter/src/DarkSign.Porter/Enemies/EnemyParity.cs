using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Every ported enemy against DS3, from the files the game gets (RULE 4): what the build wrote into Mods\ER (animation
/// binders, behaviour graph, regulation.bin) is read back and compared with DS3's own files, character by character.
/// Before this, only the ten characters whose files were at hand had been compared, by hand, and a fault in one of the
/// others showed in play or not at all.
///
/// <para>Compared, for every DS3 move that has an animation (its own, or the one its TAE entry borrows):</para>
/// <list type="bullet">
/// <item>the move is there, and has a state, when DS3's behaviour graph plays it or DS3's AI asks for it by number;</item>
/// <item>hits, shots and other attacks (TAE types 1, 2 and 5): the same ones at the same moments, and none besides;</item>
/// <item>the parts of a blow and the shots of a volley hurt once where they do in DS3 (<see cref="ChrTae.Blow"/>), and only there;</item>
/// <item>a hit does more where DS3 leaves the character open (<see cref="Openings"/>);</item>
/// <item>each of them leads to a row that does something (BehaviorParam, then AtkParam_Npc, Bullet or SpEffectParam)
/// exactly where DS3's does, for every NpcParam row of the character;</item>
/// <item>engine flags (type 0) and the events both programs read alike (<see cref="ChrTae.ReadAlike"/>) are there;</item>
/// <item>effects a move puts on its character (types 66, 67, 302, 331, 401): ported ones have their row.</item>
/// </list>
///
/// <para>Also how the body turns to its target, is set down on the ground and wobbles (<see cref="ChrRigFacts"/>), and where
/// its hands, weapons and hit points are while it moves (<see cref="EnemyPoses"/>).</para>
///
/// <para>Work\reports\enemy-parity.tsv has a line per character and per difference. A difference in what an enemy does is
/// a FAIL line in the build's report. "enemy-diag parity" runs it on a finished build without building anything, "enemy-diag parity all"
/// also plays every move instead of a dozen per character.</para>
/// </summary>
public static partial class EnemyParity
{
    public const string ReportFile = "enemy-parity.tsv";

    /// <summary>Events are written as 32-bit seconds in both games; anything under a third of a frame is the same moment.</summary>
    private const float Same = 0.011f;

    /// <summary>What DS3's AI scripts write for "no limit" where a move number could stand; many characters have an unused file of it.</summary>
    private const int NoMove = 9999;

    /// <summary>A whole string of a Havok file that names a clip.</summary>
    [GeneratedRegex(@"(?<=\0)a(\d{3})_(\d{6})(?=\0)")]
    private static partial Regex ClipString();

    /// <summary>
    /// The clips DS3's behaviour graph plays. Its Havok version isn't the one HKLib reads, but a clip generator's animation
    /// name is a string of its own; the lists of files next to the graph hold paths and don't match.
    /// </summary>
    internal static HashSet<(int Section, int Id)> Ds3Clips(BND4 behbnd) =>
        behbnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) && f.Name.Contains("Behaviors", StringComparison.OrdinalIgnoreCase))
            .SelectMany(f => ClipString().Matches(Encoding.Latin1.GetString(f.Bytes)))
            .Select(m => (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))).ToHashSet();

    /// <summary>A difference: what was compared, how many times it differs and the first places. Notes don't fail a build.</summary>
    public sealed record Finding(string What, int Count, string Where, bool Fail);

    /// <summary>One character's comparison.</summary>
    public sealed record Checked(string Model, string Ds3Model, string Name, int Moves, int Attacks, List<Finding> Findings, int Played = 0)
    {
        public bool Differs => Findings.Any(f => f.Fail);
    }

    /// <summary>What a game's rows make of a character's attacks: whether a number leads anywhere, and which SpEffects exist.</summary>
    internal sealed record Rows(Func<int, int, bool> Leads, Func<int, bool> HasEffect)
    {
        public static Rows Of(ParamStore store)
        {
            static int Int(PARAM.Row row, string field) => Convert.ToInt32(row[field]?.Value ?? 0, CultureInfo.InvariantCulture);
            PARAM Need(string name) => store.Get(name) ?? throw new InvalidDataException($"no {name}");
            HashSet<int> Ids(string name) => Need(name).Rows.Select(r => r.ID).ToHashSet();
            var effects = Ids("SpEffectParam");
            HashSet<int> hits = Ids("AtkParam_Npc"), shots = Ids("Bullet");
            var behaviours = new Dictionary<(int, int), bool>();
            // Only the rows a move finds: the game works out the row's number (AttackParamPort.Prefix).
            foreach (var row in Need("BehaviorParam").Rows.Where(r => AttackParamPort.Prefix(r) == 2))
                behaviours.TryAdd((Int(row, "variationId"), Int(row, "behaviorJudgeId")), Int(row, "refId") is var to && Int(row, "refType") switch
                {
                    0 => hits.Contains(to),
                    1 => shots.Contains(to),
                    2 => effects.Contains(to),
                    _ => false,
                });
            var variations = Need("NpcParam").Rows.GroupBy(r => r.ID).ToDictionary(g => g.Key, g => Int(g.First(), "behaviorVariationId"));
            return new Rows((npc, judge) => variations.TryGetValue(npc, out int v) && behaviours.GetValueOrDefault((v, judge)), effects.Contains);
        }
    }

    /// <summary>The number that leads an attack event to its row, or null for an event that is none.</summary>
    internal static int? Attack(TAE.Event e)
    {
        int at = e.Type switch { 1 or 2 => 8, 5 => 4, _ => -1 };
        var bytes = at < 0 ? [] : e.GetParameterBytes(false);
        return at >= 0 && bytes.Length >= at + 4 ? BitConverter.ToInt32(bytes, at) : null;
    }

    private static bool IsEffect(int type) => type is 66 or 67 or 302 or 331 or 401;

    /// <summary>
    /// A number the port gives a sound: c70xx to c79xx's own, and the shared ones (<see cref="SoundPort.IdBase"/>). From
    /// 999,000,000 on they are Elden Ring's own again (999996016, in its enemies' moves).
    /// </summary>
    private static bool IsPortedSound(int id) => id is >= 700_000_000 and < 800_000_000 or >= SoundPort.IdBase and < 999_000_000;

    /// <summary>
    /// The comparison itself. <paramref name="npcs"/> are the character's NpcParam rows, DS3's and the port's;
    /// <paramref name="states"/> the clips the port's behaviour graph plays, <paramref name="ds3States"/> those DS3's plays and
    /// <paramref name="asked"/> the moves DS3's AI names (null: not known, not compared).
    /// </summary>
    internal static (int Attacks, List<Finding> Findings) Compare(IReadOnlyDictionary<(int Section, int Id), ChrPort.Ds3Move> ds3,
        IReadOnlyDictionary<(int Section, int Id), ChrPort.Ds3Move> port, IReadOnlyList<(int Ds3, int Er)> npcs, Rows ds3Rows, Rows erRows,
        IReadOnlySet<(int Section, int Id)>? states = null, IReadOnlySet<(int Section, int Id)>? ds3States = null, IReadOnlySet<int>? asked = null)
    {
        var found = new Dictionary<(string What, bool Fail), List<string>>();
        void Add(string what, string where, bool fail = true)
        {
            if (!found.TryGetValue((what, fail), out var list))
                found[(what, fail)] = list = [];
            list.Add(where);
        }
        int attacks = 0;
        var judges = new HashSet<(int Type, int Judge)>();
        foreach (var (key, move) in ds3.OrderBy(m => m.Key))
        {
            var name = $"a{key.Section:D3}_{key.Id:D6}";
            // A variant without a move of its own plays the base section's in both games.
            if (!port.TryGetValue(key, out var made) && !(move.Hkx.Section == 0 && port.TryGetValue((0, key.Id), out made)))
            {
                // Files DS3's own graph has no clip for are left overs: DS3 never plays them.
                if (key.Id != NoMove && (ds3States is null || ds3States.Contains(key)))
                    Add("moves not in the port", name, ds3States is not null);
                continue;
            }
            var want = Attacks(move);
            var have = Attacks(made);
            attacks += want.Count;
            judges.UnionWith(want.Select(a => (a.Type, a.Judge)));
            foreach (var kind in want.Concat(have).Select(a => (a.Type, a.Judge)).Distinct().ToList())
            {
                var (d, p) = (Times(want, kind), Times(have, kind));
                if (d.Count != p.Count || d.Zip(p).Any(t => Math.Abs(t.First.Start - t.Second.Start) > Same || Math.Abs(t.First.End - t.Second.End) > Same))
                    Add(d.Count < p.Count ? "attacks DS3's move doesn't have" : d.Count > p.Count ? "attacks lost" : "attacks at another moment",
                        $"{name} attack {kind.Judge}: DS3 {Show(d)}, port {Show(p)}");
            }
            foreach (var e in move.Events)
            {
                var bytes = e.GetParameterBytes(false);
                if (e.Type == 0 && ChrTae.JumpTable(bytes, 16) is not null)
                {
                    if (!made.Events.Any(o => o.Type == 0 && ChrTae.JumpTableId(o) == ChrTae.JumpTableId(e) && Near(o, e)))
                        Add("engine flags lost", $"{name} flag {ChrTae.JumpTableId(e)} at {Second(e.StartTime)}");
                }
                else if (e.Type == PoisePort.EventType)
                {
                    if (PoisePort.Convert(bytes) is { } poise && !made.Events.Any(o => o.Type == e.Type && Near(o, e) && o.GetParameterBytes(false) is { Length: > 0 } b && b[0] == poise[0]))
                        Add("moves that no longer go on through a hit", $"{name} poise row {bytes[0]} at {Second(e.StartTime)}");
                }
                else if (e.Type is not (1 or 2 or 5) && ChrTae.Alike(e.Type, bytes, 16) is not null && !made.Events.Any(o => o.Type == e.Type && Near(o, e)))
                    Add("events lost", $"{name} type {e.Type} at {Second(e.StartTime)}");
                else if (IsEffect(e.Type) && bytes.Length >= 4 && BitConverter.ToInt32(bytes, 0) is > 0 and var id && ds3Rows.HasEffect(id)
                         && !made.Events.Any(o => IsEffect(o.Type) && Near(o, e)))
                    Add("effects a move puts on its character lost", $"{name} SpEffect {id} at {Second(e.StartTime)}", false);
            }
            Once(move, made, name);
            foreach (var e in move.Events.Where(e => e.Type == 0 && ChrTae.JumpTableId(e) == Openings.Flag))
                if (!made.Events.Any(o => Openings.Is(o) && Near(o, e) && Math.Abs(o.EndTime - e.EndTime) <= Same))
                    Add("openings in which a hit does no more damage", $"{name} at {Second(e.StartTime)}-{Second(e.EndTime)}");
            Sounds(move, made, name);
            // A template's own marks may have no row in Elden Ring either (34); the port's numbers must.
            foreach (var e in made.Events.Where(e => IsEffect(e.Type)))
                if (e.GetParameterBytes(false) is { Length: >= 4 } bytes && BitConverter.ToInt32(bytes, 0) is >= 1_000_000 and var id && !erRows.HasEffect(id))
                    Add("effects without a row", $"{name} SpEffect {id}");
        }
        foreach (var (from, to) in npcs)
            foreach (var (type, judge) in judges.Order())
                if (ds3Rows.Leads(from, judge) is var leads && erRows.Leads(to, judge) != leads)
                    Add(leads ? "attacks without a row" : "attacks DS3 has no row for", $"NpcParam {from} (now {to}) {(type == 2 ? "shot" : "attack")} {judge}");
        if (states is not null)
            foreach (var key in ds3.Keys.Where(k => port.ContainsKey(k) && !states.Contains(k)).Order())
            {
                if (key.Section == 0 && key.Id is >= 1000 and <= 999_999 and not NoMove && asked?.Contains(key.Id) == true)
                    Add("moves the AI asks for without a state", $"a000_{key.Id:D6}");
                else if (ds3States?.Contains(key) == true)
                    Add("moves without a state", $"a{key.Section:D3}_{key.Id:D6}");
            }
        return (attacks, found.Select(f => new Finding(f.Key.What, f.Value.Count, string.Join("; ", f.Value.Take(6)), f.Key.Fail))
            .OrderByDescending(f => f.Fail).ThenByDescending(f => f.Count).ToList());

        // What DS3 counts as one blow or volley sits in one of Elden Ring's one-hit windows, and nothing else does.
        void Once(ChrPort.Ds3Move move, ChrPort.Ds3Move made, string name)
        {
            var windows = made.Events.Where(e => e.Type == ChrTae.OneHitType).ToList();
            bool Together(IReadOnlyList<TAE.Event> parts) => windows.Any(w => parts.All(e => w.StartTime <= e.StartTime + Same && w.EndTime >= e.StartTime - Same));
            var blow = made.Events.Where(e => ChrTae.Priority(e) >= 0).ToList();
            foreach (var e in move.Events.Where(e => e.Type == 1 && !made.Events.Any(o => o.Type == 1 && Attack(o) == Attack(e) && Near(o, e) && ChrTae.Priority(o) == ChrTae.Priority(e))))
                if (made.Events.Any(o => o.Type == 1 && Attack(o) == Attack(e) && Near(o, e)))
                    Add("attacks that count for more or less in their blow", $"{name} attack {Attack(e)} at {Second(e.StartTime)}: DS3 {ChrTae.Priority(e)}");
            if (ChrTae.Blow(move.Events) is not null)
            {
                if (blow.Count < 2 || !Together(blow))
                    Add("blows that can hurt more than once", $"{name} attacks {string.Join(", ", blow.Select(e => $"{Attack(e)} at {Second(e.StartTime)}"))}");
            }
            else if (blow.Count > 1 && windows.Count > 0 && Together(blow))
                Add("attacks that hurt once and not each time", $"{name} at {Second(windows[0].StartTime)}");
            foreach (var (start, end) in ChrTae.Volleys(move.Events))
                if (made.Events.Where(e => e.Type == ChrTae.ShotType && e.StartTime >= start && e.StartTime <= end).ToList() is { Count: > 1 } shots
                    && (!Together(shots) || shots.Any(e => e.GetParameterBytes(false) is not { Length: > 18 } b || b[18] == 0xFF)))
                    Add("volleys that can hurt more than once", $"{name} at {Second(start)}");
        }
        // A ported sound is known by its number: DS3's last five digits after the character's own.
        void Sounds(ChrPort.Ds3Move move, ChrPort.Ds3Move made, string name)
        {
            var played = made.Events.Where(e => e.Type == 129 && SoundPort.Sound(e) is { } s && IsPortedSound(s.Id) && e.GetParameterBytes(false).Length >= 28).ToList();
            foreach (var e in played.Where(e => BitConverter.ToInt32(e.GetParameterBytes(false), 24) >= 0))
                Add("sounds with a second one over them", $"{name} sound {SoundPort.Sound(e)!.Value.Id} at {Second(e.StartTime)}");
            foreach (var e in move.Events.Where(e => SoundPort.Sound(e) is not null))
            {
                var place = ChrEffects.SoundPlace.Of(e);
                var same = played.Where(o => Near(o, e) && SoundPort.Sound(o)!.Value.Id % 100_000 == SoundPort.Sound(e)!.Value.Id % 100_000).ToList();
                if (same.Count > 0 && same.All(o => ChrEffects.SoundPlace.Of(o) != place))
                    Add("sounds at another place of the body, or held another way", $"{name} sound {SoundPort.Sound(e)!.Value.Id} at {Second(e.StartTime)}");
            }
        }
        static List<(int Type, int Judge, float Start, float End)> Attacks(ChrPort.Ds3Move move) =>
            move.Events.Where(e => Attack(e) is >= 0).Select(e => (e.Type, Attack(e)!.Value, e.StartTime, e.EndTime)).ToList();
        static List<(float Start, float End)> Times(List<(int Type, int Judge, float Start, float End)> all, (int, int) kind) =>
            all.Where(a => (a.Type, a.Judge) == kind).Select(a => (a.Start, a.End)).Order().ToList();
        static string Show(List<(float Start, float End)> times) => times.Count == 0 ? "none" : string.Join(" ", times.Take(4).Select(t => $"{Second(t.Start)}-{Second(t.End)}"));
        static bool Near(TAE.Event a, TAE.Event b) => Math.Abs(a.StartTime - b.StartTime) <= Same;
    }

    /// <summary>How the body turns to its target, stands on the ground and wobbles (<see cref="ChrRigFacts"/>): the two games' lines side by side.</summary>
    internal static List<Finding> Body(IReadOnlySet<string> ds3, IReadOnlySet<string> port)
    {
        var made = new List<Finding>();
        foreach (var (what, lines) in new[] { ("body settings lost (turns, feet, soft parts)", ds3.Except(port, StringComparer.OrdinalIgnoreCase)),
                     ("body settings DS3 doesn't have", port.Except(ds3, StringComparer.OrdinalIgnoreCase).Where(l => !l.StartsWith("Ref", StringComparison.Ordinal))) })
            if (lines.ToList() is { Count: > 0 } found)
                made.Add(new Finding(what, found.Count, string.Join("; ", found.Take(6)), true));
        return made;
    }

    private static string Second(float time) => time.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>A character's moves as its binders hold them (<see cref="ChrPort.Ds3Moves"/> reads both games' the same way).</summary>
    internal static Dictionary<(int Section, int Id), ChrPort.Ds3Move> Moves(IReadOnlyList<BinderFile> files)
    {
        var taes = new List<(int, TAE)>();
        foreach (var file in files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
            taes.Add((ChrPort.TaeSection(file.Name), TAE.Read(file.Bytes)));
        return ChrPort.Ds3Moves(taes, files.Select(f => ItemText.Leaf(f.Name)).Where(ChrPort.IsMoveFile).Select(ChrPort.MoveKey).ToHashSet());
    }

    /// <summary>
    /// Compares every ported character of the build in Mods\ER with DS3 and writes the report. Returns the summary line
    /// and, for the build's report, a FAIL line per kind of difference.
    /// </summary>
    /// <param name="asked">The moves each DS3 character's AI names (<see cref="ChrPort.Result.Askable"/>); null: worked out here.</param>
    /// <param name="poses">How many moves of each character are played on both bodies (<see cref="EnemyPoses"/>).</param>
    public static string Run(PorterContext ctx, GameArchives ds3, GameArchives er, IReadOnlyDictionary<int, IReadOnlySet<int>>? asked = null, int poses = EnemyPoses.Sampled)
    {
        var mapPath = ctx.ModPath(EnemyPort.ChrMap.FileName);
        if (!File.Exists(mapPath))
            return $"enemies against DS3: not compared (no {EnemyPort.ChrMap.FileName}: the enemy port didn't run)";
        TAE.ValidateEventBank = false;
        var ds3Store = ctx.LoadParams(PorterGame.DarkSouls3);
        Rows ds3Rows = Rows.Of(ds3Store), erRows = Rows.Of(ActionButtons.LoadRegulation(ctx));
        var characters = Characters(File.ReadLines(mapPath)).Where(c => File.Exists(ctx.ModPath("chr", $"{c.Model}.anibnd.dcx"))).ToList();
        MoveOwners.Learn(ds3Store.Get("NpcParam"), characters.Select(c => (c.Ds3, c.Npcs.Select(n => n.Ds3))));
        if (asked is null && ds3Store.Get("NpcThinkParam") is { } think && ctx.LoadParams(PorterGame.EldenRing).Get("NpcThinkParam") is { } erThink)
        {
            var ai = AiPort.Create(er, ds3, erThink);
            asked = characters.Select(c => c.Ds3).Distinct().ToDictionary(c => c, c => (IReadOnlySet<int>)ai.AskableFor(c, think, 0, 999_999));
        }
        var done = new ConcurrentBag<Checked>();
        var unread = new ConcurrentBag<string>();
        // Each character's binders are held whole while it is compared (up to some 100 MB).
        Parallel.ForEach(characters, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Parallelism.Threads / 2) }, c =>
        {
            try
            {
                var ds3Files = MoveOwners.Files(ds3, c.Ds3);
                var own = Moves(ds3Files);
                if (own.Count == 0)
                {
                    unread.Add($"c{c.Ds3:D4} {c.Name}: DS3 has no animations of its own for it");
                    return;
                }
                var binders = Directory.GetFiles(ctx.ModPath("chr"), $"{c.Model}*.anibnd.dcx").Order(StringComparer.Ordinal)
                    .Select(f => BND4.Read(DCX.Decompress(File.ReadAllBytes(f)))).ToList();
                var files = binders.SelectMany(b => b.Files).ToList();
                var made = Moves(files);
                var graph = ctx.ModPath("chr", $"{c.Model}.behbnd.dcx");
                var behaviour = File.Exists(graph) ? BND4.Read(DCX.Decompress(File.ReadAllBytes(graph))) : null;
                IReadOnlySet<(int, int)>? states = behaviour is null ? null : ChrGraphClips.Clips(behaviour);
                var ds3Graph = $"/chr/c{MoveOwners.Of(c.Ds3):D4}.behbnd.dcx";
                var ds3Behaviour = ds3.Contains(ds3Graph) ? BND4.Read(ds3.Read(ds3Graph)) : null;
                var ds3States = ds3Behaviour is null ? null : Ds3Clips(ds3Behaviour);
                var (attacks, findings) = Compare(own, made, c.Npcs, ds3Rows, erRows, states, ds3States, asked?.GetValueOrDefault(c.Ds3));
                if (behaviour is not null && ds3Behaviour is not null)
                {
                    var skeleton = AnimPort.ReadDs3Skeleton(ds3Files.First(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase)).Bytes);
                    findings.InsertRange(0, Body(ChrRigFacts.OfDs3(ds3Behaviour, skeleton.Names, skeleton.Parents.ConvertAll(p => (int)p)),
                        ChrRigFacts.OfPort(behaviour, ChrRigFacts.PortBones(files))));
                }
                int played = 0;
                var (ds3Body, body) = ($"/chr/c{c.Ds3:D4}.chrbnd.dcx", ctx.ModPath("chr", $"{c.Model}.chrbnd.dcx"));
                if (ds3.Contains(ds3Body) && File.Exists(body))
                {
                    (var apart, played) = EnemyPoses.Compare(ds3Files, BND4.Read(ds3.Read(ds3Body)), binders, BND4.Read(DCX.Decompress(File.ReadAllBytes(body))), own, made, poses);
                    findings.AddRange(apart);
                }
                done.Add(new Checked(c.Model, $"c{c.Ds3:D4}", c.Name, own.Count, attacks, findings, played));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                unread.Add($"c{c.Ds3:D4} {c.Name}: {ex.GetType().Name}: {ex.Message}");
            }
        });
        var all = done.OrderBy(c => c.Ds3Model, StringComparer.Ordinal).ToList();
        Directory.CreateDirectory(ctx.WorkPath("reports"));
        File.WriteAllLines(ctx.WorkPath("reports", ReportFile), ReportLines(all, unread));
        return Summary(all, unread.Count);
    }

    /// <summary>One ported character: its new model, DS3's number, its name and its NpcParam rows in both games.</summary>
    internal sealed record Ported(string Model, int Ds3, string Name, List<(int Ds3, int Er)> Npcs);

    /// <summary>The characters darksign_chr_map.tsv lists ("npc" lines: DS3 row, model, row, think, name, DS3 model).</summary>
    internal static List<Ported> Characters(IEnumerable<string> mapLines) =>
        mapLines.Select(l => l.Split('\t')).Where(p => p.Length >= 6 && p[0] == "npc")
            .Select(p => (Model: p[2], Npc: int.Parse(p[1], CultureInfo.InvariantCulture), Row: int.Parse(p[3], CultureInfo.InvariantCulture), Name: p[5],
                Ds3: p.Length > 6 && p[6].Length >= 5 && int.TryParse(p[6].AsSpan(1, 4), out int chr) ? chr : 0))
            .GroupBy(p => (p.Model, Ds3: p.Ds3 > 0 ? p.Ds3 : p.Npc / 100))
            .Select(g => new Ported(g.Key.Model, g.Key.Ds3, g.First().Name, g.Select(p => (p.Npc, p.Row)).Distinct().ToList())).ToList();

    internal static IEnumerable<string> ReportLines(IReadOnlyList<Checked> all, IEnumerable<string> unread)
    {
        yield return "# Every ported enemy against DS3, read back from the finished files (DarkSignPorter, enemy-diag parity). FAIL: it acts differently from DS3's. note: for information.";
        yield return "DS3\tmodel\tname\tmoves\tattacks\tresult\twhat\thow many\twhere";
        foreach (var c in all)
        {
            var head = $"{c.Ds3Model}\t{c.Model}\t{c.Name}\t{c.Moves}\t{c.Attacks}";
            if (c.Findings.Count == 0)
                yield return $"{head}\tsame\t\t\t";
            foreach (var f in c.Findings)
                yield return $"{head}\t{(f.Fail ? "FAIL" : "note")}\t{f.What}\t{f.Count}\t{f.Where}";
        }
        foreach (var line in unread.Order(StringComparer.Ordinal))
            yield return $"# not compared: {line}";
    }

    internal static string Summary(IReadOnlyList<Checked> all, int unread)
    {
        var lines = new List<string>
        {
            $"enemies against DS3: {all.Count(c => !c.Differs)} of {all.Count} characters do what DS3's do in the finished files "
            + $"({all.Sum(c => c.Moves):N0} moves, {all.Sum(c => c.Attacks):N0} attacks, {all.Sum(c => c.Played):N0} moves played on both bodies){(unread > 0 ? $"; {unread} not compared" : "")} (report: Work\\reports\\{ReportFile})",
        };
        lines.AddRange(all.SelectMany(c => c.Findings.Where(f => f.Fail).Select(f => (c, f))).GroupBy(t => t.f.What).OrderByDescending(g => g.Count())
            .Select(g => $"FAIL enemies against DS3: {g.Key} on {g.Count()} characters: "
                + string.Join(" | ", g.OrderByDescending(t => t.f.Count).Take(4).Select(t => $"{t.c.Ds3Model} {t.c.Name}: {t.f.Count} ({t.f.Where.Split("; ")[0]})"))));
        return string.Join(Environment.NewLine + "  ", lines);
    }
}
