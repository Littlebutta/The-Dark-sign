using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Standalone boss spawns: what a DS3 boss needs around it when the F1 menu spawns it anywhere, as a table the test
/// menu acts on itself (TestMenu bossfight.c), because Elden Ring's event scripts never see characters the debug
/// creator spawns (1.0.410): its fight partners, its health bars, its music and the characters and tracks DS3's map
/// script brings in later. Since the menu answers for its characters when a script looks one up, a fight with a boss
/// kit also runs DS3's own scripts (<see cref="SpawnKits"/>), and the menu only does the bars and the music.
/// <para>For every boss fight in DS3's map scripts (<see cref="BossArenas.Find"/>) the fight's own events
/// (<see cref="BossArenas.FightEvents"/>) are read as steps: a condition the menu can check on the spawned characters
/// (the fight has begun; a character's HP ratio at or below a value; a character has a SpEffect), and what DS3 then
/// does that the menu can do too: show a health bar (2003[11]), turn on boss music (2010[04] on a music region), or
/// enable a character (2004[05]). A condition on a flag is followed to the fight event that turns that flag on, and
/// the fight's entry / first-encounter flags count as "the fight has begun" (a spawn is the fight). Conditions the
/// menu can't check (AI event messages, regions, action buttons) are written to the port log, so what a boss still
/// lacks standalone is listed per boss.</para>
/// <para>darksign_boss_spawns.tsv, one line per boss whose characters the enemy port ported:
/// "boss model, NpcParam, name, characters, steps". Characters (index 0 is the boss): model:NpcParam:ThinkParam:dx:dy:dz:late,
/// with the offset in the boss's own frame (x right, z ahead, metres) and late = 1 for one a step brings in. Steps,
/// ';'-separated, "condition&gt;action,action": conditions start | hp:index:ratio | fx:index:SpEffect (the ported
/// row); actions b:index:slot:name (an Elden Ring NpcName number) | m:file (a darksign_music WAV) | c:index.</para>
/// <para>People (c0000: the Champion's Gravetender, Halflight) are part of a fight like any character. They wear their
/// look through CharaInitParam, so a person's entry carries an eighth field, the CharaInitParam row of its ported
/// placement (model:NpcParam:ThinkParam:dx:dy:dz:late:look); a menu that reads seven fields takes "late:look" as late.
/// A person whose ported placement has no look is left out of the fight, with the steps on it.</para>
/// <para>A standalone spawn is the fight: what DS3 waits for as the player arrives (the player in an area or near the
/// boss, at the fog wall's button, the player's own state) counts as the fight having begun, and a boss whose bar only
/// shows on a condition the menu can't check shows it as the fight begins.</para>
/// </summary>
public static class BossSpawns
{
    public const string FileName = "darksign_boss_spawns.tsv";

    /// <summary>A character of a standalone fight, in DS3's IDs, with its place relative to the boss.</summary>
    public sealed record Character(int Ds3Entity, string Model, int NpcParam, int ThinkParam, Vector3 Offset, bool Late);

    /// <summary>What a step checks before it acts.</summary>
    public abstract record Condition;
    public sealed record Begun : Condition;
    public sealed record HpAtMost(int Entity, float Ratio) : Condition;
    public sealed record HasEffect(int Entity, int SpEffect) : Condition;

    /// <summary>What a step does.</summary>
    public abstract record Action;
    public sealed record ShowBar(int Entity, int Slot, int Name) : Action;
    public sealed record PlayMusic(int SoundId) : Action;
    public sealed record Enable(int Entity) : Action;

    public sealed record Step(Condition When, IReadOnlyList<Action> Do, long Event);

    public sealed record Fight(MapId Map, string Name, IReadOnlyList<Character> Characters, IReadOnlyList<Step> Steps)
    {
        /// <summary>Fight events with something to do whose condition the menu can't check, as "event: why".</summary>
        public IReadOnlyList<string> LeftOut { get; init; } = [];

        /// <summary>The flag DS3 turns on when this fight is won.</summary>
        public int Defeated { get; init; }

        /// <summary>The fight's own scripts (<see cref="BossKits"/>), and where its characters stand from the first of them.</summary>
        public BossKits.Kit? Kit { get; init; }
        public IReadOnlyList<Vector3> KitPlaces { get; init; } = [];
    }

    // DS3 forms (DarkScript3 ds3-common.emedf; arguments 4-byte aligned).
    private const int Comparison_LessOrEqual = 5, Comparison_Less = 3;

    /// <summary>DS3's entity number for the player (the host).</summary>
    private const int Player = 10000;

    /// <summary>The standalone fights of one DS3 map.</summary>
    public static List<Fight> Find(MSB3 msb, EMEVD script, MapId ds3, Func<MSB3.Part.Enemy, string?>? name = null, IReadOnlyList<BossKits.Kit>? kits = null)
    {
        // People too: a fight's person (the Champion's Gravetender, Halflight) is spawned with its look (Lines).
        var enemies = msb.Parts.Enemies.Where(e => e.EntityID > 0).GroupBy(e => e.EntityID).ToDictionary(g => g.Key, g => g.First());
        var music = msb.Regions.GetEntries().OfType<MSB3.Region.Sound>().Where(r => r.EntityID > 0 && r.SoundID > 0)
            .GroupBy(r => r.EntityID).ToDictionary(g => g.Key, g => g.First().SoundID);
        var byId = script.Events.GroupBy(e => e.ID).ToDictionary(g => g.Key, g => g.First());
        var fights = new List<Fight>();
        foreach (var f in BossArenas.Find(msb, script, ds3, name))
        {
            var events = f.Events.Where(id => byId.ContainsKey(id) && byId[id].Parameters.Count == 0).Select(id => byId[id]).ToList();
            var begun = new HashSet<long> { f.Entry };
            if (f.FirstEncounter > 0)
                begun.Add(f.FirstEncounter);
            // Which fight event turns each flag on (2003[02] / [62] Set (Network-Connected) Event Flag: flag, state).
            var setters = new Dictionary<long, EMEVD.Event>();
            foreach (var e in events)
                foreach (var ins in e.Instructions)
                    if (ins.Bank == 2003 && ins.ID is 2 or 62 && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1)
                        setters.TryAdd(BitConverter.ToUInt32(ins.ArgData, 0), e);

            var steps = new List<Step>();
            var left = new List<string>();
            foreach (var e in events)
            {
                var actions = Actions(e, enemies, music);
                if (actions.Count == 0)
                    continue;
                var (when, why) = ConditionOf(e, begun, setters, enemies, 0);
                if (when is null)
                    left.Add($"{e.ID}: {why}");
                else
                    steps.Add(new Step(when, actions, e.ID));
            }

            // The boss: the first bar a step shows for a placed character, else the first DS3 shows at all (on a
            // condition the menu can't check), else the call's boss.
            var bars = steps.SelectMany(s => s.Do.OfType<ShowBar>()).OrderBy(b => b.Slot).ToList();
            var anyBar = events.SelectMany(e => Actions(e, enemies, music).OfType<ShowBar>().Select(b => (Bar: b, Event: e.ID)))
                .OrderBy(b => b.Bar.Slot).ToList();
            var main = bars.Select(b => b.Entity).Concat(anyBar.Select(b => b.Bar.Entity)).Where(enemies.ContainsKey).DefaultIfEmpty(f.Boss).First();
            if (!enemies.TryGetValue(main, out var boss))
                continue;
            // A boss's own bar shows as the fight begins when DS3 only shows it on a condition the menu can't check
            // (Halflight's waits on the online-session flag and an arena trigger): a spawned boss always has its bar.
            if (!bars.Any(b => b.Entity == main) && anyBar.FirstOrDefault(b => b.Bar.Entity == main) is { Bar: not null } own)
            {
                steps.Insert(0, new Step(new Begun(), [own.Bar], own.Event));
                bars.Insert(0, own.Bar);
            }
            // Its characters: the boss group and every character a step shows a bar for or enables. Late: one a step
            // enables that the fight's beginning doesn't (Pontiff's clone, Friede's later stages).
            var startEnabled = steps.Where(s => s.When is Begun).SelectMany(s => s.Do.OfType<Enable>()).Select(a => a.Entity).ToHashSet();
            var late = steps.Where(s => s.When is not Begun).SelectMany(s => s.Do.OfType<Enable>()).Select(a => a.Entity)
                .Where(id => !startEnabled.Contains(id)).ToHashSet();
            // Characters enabled only by steps the menu can't run stay out: nothing would bring them in.
            var stuck = events.Where(e => left.Any(l => l.StartsWith($"{e.ID}:", StringComparison.Ordinal)))
                .SelectMany(e => Actions(e, enemies, music).OfType<Enable>()).Select(a => a.Entity).ToHashSet();
            // And every character a step watches (the Champion's Gravetender, whose health brings the Greatwolf's bar).
            var watched = steps.Select(s => s.When switch { HpAtMost h => h.Entity, HasEffect x => x.Entity, _ => 0 }).Where(id => id > 0);
            var ids = BossArenas.Members(msb, main).Concat(bars.Select(b => b.Entity)).Concat(late).Concat(watched)
                .Where(id => id != main && enemies.ContainsKey(id) && !(stuck.Contains(id) && !startEnabled.Contains(id) && !late.Contains(id)))
                .Distinct().Order().Prepend(main).ToList();
            var chars = ids.Select(id => new Character(id, enemies[id].ModelName, enemies[id].NPCParamID, enemies[id].ThinkParamID,
                Local(boss, enemies[id]), late.Contains(id))).ToList();
            var known = ids.ToHashSet();
            // Steps on characters that didn't come along are dropped, and actions on them.
            var kept = steps.Select(s => s with { Do = s.Do.Where(a => a switch
                {
                    ShowBar b => known.Contains(b.Entity),
                    Enable c => known.Contains(c.Entity),
                    _ => true,
                }).ToList() })
                .Where(s => s.Do.Count > 0 && s.When switch
                {
                    HpAtMost h => known.Contains(h.Entity),
                    HasEffect x => known.Contains(x.Entity),
                    _ => true,
                }).ToList();
            var kit = kits?.FirstOrDefault(k => k.Map == ds3 && k.Defeated == (int)f.Defeated);
            fights.Add(new Fight(ds3, f.Name, chars, kept)
            {
                LeftOut = left,
                Defeated = (int)f.Defeated,
                Kit = kit,
                KitPlaces = kit is null ? [] : kit.Characters.Select(c => Local(enemies[kit.Boss.Ds3Entity], enemies[c.Ds3Entity])).ToList(),
            });
        }
        return fights;
    }

    /// <summary>What an event does that the menu can do: bars, boss music on, characters enabled.</summary>
    internal static List<Action> Actions(EMEVD.Event e, IReadOnlyDictionary<int, MSB3.Part.Enemy> enemies, IReadOnlyDictionary<int, int> music)
    {
        var list = new List<Action>();
        foreach (var ins in e.Instructions)
        {
            // Display Boss Health Bar (2003[11]): state, entity, slot, name.
            if (ins.Bank == 2003 && ins.ID == 11 && ins.ArgData.Length >= 16 && ins.ArgData[0] == 1
                && BitConverter.ToInt32(ins.ArgData, 4) is var who && enemies.ContainsKey(who))
                list.Add(new ShowBar(who, BitConverter.ToInt16(ins.ArgData, 8), BitConverter.ToInt32(ins.ArgData, 12)));
            // Enable Boss Map Sound (2010[04]): region, state.
            else if (ins.Bank == 2010 && ins.ID == 4 && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1
                && music.TryGetValue(BitConverter.ToInt32(ins.ArgData, 0), out var sound))
                list.Add(new PlayMusic(sound));
            // Change Character Enable State (2004[05]): entity, state.
            else if (ins.Bank == 2004 && ins.ID == 5 && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1
                && BitConverter.ToInt32(ins.ArgData, 0) is var c && enemies.ContainsKey(c))
                list.Add(new Enable(c));
        }
        return list;
    }

    /// <summary>
    /// The condition an event waits for, as the menu can check it, or null and why not. Any one checkable condition
    /// counts (DS3's fight events wait on one thing, often with "boss still alive" or an AI message beside it).
    /// </summary>
    internal static (Condition? When, string Why) ConditionOf(EMEVD.Event e, IReadOnlySet<long> begun, IReadOnlyDictionary<long, EMEVD.Event> setters,
        IReadOnlyDictionary<int, MSB3.Part.Enemy> enemies, int depth)
    {
        Condition? found = null;
        var blockers = new List<string>();
        foreach (var ins in e.Instructions)
        {
            var a = ins.ArgData;
            switch ((ins.Bank, ins.ID))
            {
                // IF Event Flag (3[00]): group, state, type, flag.
                case (3, 0) when a.Length >= 8:
                    var flag = BitConverter.ToUInt32(a, 4);
                    if (a[1] != 1)
                        break; // waits for a flag to be off: true at the start of a standalone fight
                    if (begun.Contains(flag))
                        found ??= new Begun();
                    else if (depth < 3 && setters.TryGetValue(flag, out var setter) && setter != e
                             && ConditionOf(setter, begun, setters, enemies, depth + 1).When is { } inner)
                        found ??= inner;
                    else
                        blockers.Add($"flag {flag}");
                    break;
                // IF Character HP Ratio (4[02]): group, entity, comparison, ratio, comparison, count.
                case (4, 2) when a.Length >= 16:
                    if (enemies.ContainsKey(BitConverter.ToInt32(a, 4)) && (sbyte)a[8] is Comparison_LessOrEqual or Comparison_Less)
                        found ??= new HpAtMost(BitConverter.ToInt32(a, 4), BitConverter.ToSingle(a, 12));
                    break;
                // IF Character Has SpEffect (4[05]): group, entity, SpEffect, should have.
                case (4, 5) when a.Length >= 13:
                    if (a[12] == 1 && enemies.ContainsKey(BitConverter.ToInt32(a, 4)))
                        found ??= new HasEffect(BitConverter.ToInt32(a, 4), BitConverter.ToInt32(a, 8));
                    break;
                case (4, 8):
                    blockers.Add("AI event message");
                    break;
                // The player arriving: in an area / near an entity (3[02], 3[03]: group, inside, entity, ...), at a
                // button (3[24], the fog wall's): a standalone spawn is that arrival. Anything else in an area waits.
                case (3, 2) or (3, 3) when a.Length >= 8 && a[1] == 1 && BitConverter.ToInt32(a, 4) == Player:
                case (3, 24):
                    break;
                case (3, 2) or (3, 3):
                    blockers.Add("a character in an area");
                    break;
                // The player's own state as the fight starts (4[03] character type, 4[27]: group, entity, ...): the
                // spawning player is the host.
                case (4, 3) or (4, 27) when a.Length >= 8 && BitConverter.ToInt32(a, 4) == Player:
                    break;
                case (4, 7):
                    break; // Character Backread Status: a spawned character is loaded
                // Any other condition (a character's death, a hit, an object, an item) the menu doesn't check.
                case var (bank, id) when bank is >= 2 and <= 5:
                    blockers.Add($"{bank}[{id:D2}]");
                    break;
            }
        }
        if (found is not null)
            return (found, "");
        // Nothing to wait for that a standalone fight lacks (no condition, or only "loaded" / "flag off" ones): it
        // runs as the fight begins.
        return blockers.Count == 0 ? (new Begun(), "") : (null, string.Join(", ", blockers.Distinct()));
    }

    /// <summary>How far from a spawned boss its partners stand at most (m): DS3 places some across its arena (Father
    /// Ariandel 19 m behind Friede, the Demon Prince's pair 41 m apart), which a spawn on a wave survival ring or in
    /// the open puts outside the arena.</summary>
    public const float MaxReach = 12f;

    /// <summary>How far above or below a spawned boss a partner may stand (m): beyond a step's height DS3's own ledges
    /// and pits (the Champion's Gravetender 22 m below the Greatwolf's ledge) would put it inside the ground.</summary>
    public const float MaxRise = 2f;

    /// <summary>A character's place in the boss's frame: x right, z ahead (DS3 yaw 0 looks along -Z, PR #406), at most
    /// <see cref="MaxReach"/> away and <see cref="MaxRise"/> up or down (else level with the boss).</summary>
    internal static Vector3 Local(MSB3.Part.Enemy boss, MSB3.Part.Enemy other) => Local(boss.Position, boss.Rotation.Y, other.Position);

    /// <inheritdoc cref="Local(MSB3.Part.Enemy, MSB3.Part.Enemy)"/>
    internal static Vector3 Local(Vector3 boss, float facing, Vector3 other)
    {
        var d = other - boss;
        float yaw = facing * MathF.PI / 180f;
        // Ahead = (-sin yaw, -cos yaw), right = (-cos yaw, sin yaw) in DS3's x/z.
        float ahead = -MathF.Sin(yaw) * d.X - MathF.Cos(yaw) * d.Z;
        float right = -MathF.Cos(yaw) * d.X + MathF.Sin(yaw) * d.Z;
        float reach = MathF.Sqrt(ahead * ahead + right * right);
        if (reach > MaxReach)
            (ahead, right) = (ahead * MaxReach / reach, right * MaxReach / reach);
        return new Vector3(right, MathF.Abs(d.Y) <= MaxRise ? d.Y : 0, ahead);
    }

    /// <summary>The standalone fights of every DS3 map the game files hold, and a note per map. <paramref name="name"/>
    /// names a fight by its boss (as the boss arenas are named), else "Boss {defeated flag}".</summary>
    public static List<Fight> Plan(GameArchives ds3, List<string> notes, Func<MSB3.Part.Enemy, string?>? name = null, IReadOnlyList<BossKits.Kit>? kits = null)
    {
        var fights = new List<Fight>();
        foreach (var map in BossKits.Ds3Maps)
        {
            if (!ds3.Contains(MapEvents.ScriptPath(map)) || !ds3.Contains(MapPorter.MsbPath(map)))
                continue;
            try
            {
                var found = Find(MSB3.Read(ds3.Read(MapPorter.MsbPath(map))), EMEVD.Read(ds3.Read(MapEvents.ScriptPath(map))), map, name, kits);
                fights.AddRange(found);
                foreach (var f in found)
                    notes.Add($"{map} {f.Name}: {f.Characters.Count} characters ({f.Characters.Count(c => c.Late)} later), "
                        + $"{f.Steps.Count} steps ({f.Steps.Sum(s => s.Do.OfType<ShowBar>().Count())} bars, "
                        + $"{f.Steps.Sum(s => s.Do.OfType<PlayMusic>().Count())} tracks)"
                        + (f.Kit is null ? "" : ", its own scripts")
                        + (f.LeftOut.Count > 0 ? (f.Kit is null ? "; not standalone: " : "; without its scripts not standalone: ") + string.Join("; ", f.LeftOut) : ""));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"{map}: not read ({ex.Message})");
            }
        }
        return fights;
    }

    /// <summary>
    /// darksign_boss_spawns.tsv: one line per fight whose characters the enemy port all ported (the first fight of a
    /// boss model wins; a person's by its NpcParam too, people share c0000). <paramref name="spEffects"/> gives the
    /// ported row of a DS3 SpEffect; <paramref name="name"/> the Elden Ring NpcName number of a DS3 one
    /// (<see cref="MapText"/>). A person comes with its ported placement's look (<see cref="Look"/>); one without a look
    /// is left out of its fight with the steps on it, and a fight led by one has no line.
    /// </summary>
    /// <param name="scripts">The kits the menu may start (<see cref="SpawnKits.AddTo"/>): a fight with one gets a sixth column.</param>
    public static List<string> Lines(IEnumerable<Fight> fights, Func<Character, EnemyPort.ErEnemy?> ported, Func<long, long?>? spEffects,
        Func<long, long> name, IReadOnlyList<SpawnKits.Entry>? scripts = null)
    {
        var lines = new List<string> { "# boss model\tNpcParam\tname\tcharacters model:NpcParam:ThinkParam:dx:dy:dz:late\t"
            + "steps when>action,...\tits own scripts flags|characters (written by DarkSignPorter port-maps; read by the F1 menu, TestMenu bossfight.c)" };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string F(float v) => MathF.Round(v, 3) is var r && r != 0 ? r.ToString("0.###", CultureInfo.InvariantCulture) : "0";
        foreach (var whole in fights)
        {
            var unlooked = whole.Characters.Where(c => BossKits.IsPerson(c.Model) && Look(ported(c)) <= 0).Select(c => c.Ds3Entity).ToHashSet();
            if (unlooked.Contains(whole.Characters[0].Ds3Entity))
                continue;
            var f = Without(whole, unlooked);
            var er = f.Characters.Select(c => ported(c)).ToList();
            if (er.Any(x => x is null) || !seen.Add($"{er[0]!.Model}:{er[0]!.NpcParam}"))
                continue;
            var index = f.Characters.Select((c, i) => (c.Ds3Entity, i)).ToDictionary(x => x.Ds3Entity, x => x.i);
            var chars = string.Join(',', f.Characters.Select((c, i) =>
                $"{er[i]!.Model}:{er[i]!.NpcParam}:{er[i]!.ThinkParam}:{F(c.Offset.X)}:{F(c.Offset.Y)}:{F(c.Offset.Z)}:{(c.Late ? 1 : 0)}"
                + (BossKits.IsPerson(c.Model) ? $":{Look(er[i])}" : "")));
            var steps = string.Join(';', f.Steps.Select(s =>
            {
                var when = s.When switch
                {
                    HpAtMost h => $"hp:{index[h.Entity]}:{F(h.Ratio)}",
                    HasEffect x => $"fx:{index[x.Entity]}:{spEffects?.Invoke(x.SpEffect) ?? x.SpEffect}",
                    _ => "start",
                };
                var acts = s.Do.Select(a => a switch
                {
                    ShowBar b => $"b:{index[b.Entity]}:{b.Slot}:{name(b.Name)}",
                    PlayMusic m => $"m:{MapMusic.SoundName(m.SoundId)}.wav",
                    Enable c => $"c:{index[c.Entity]}",
                    _ => "",
                });
                return $"{when}>{string.Join(',', acts)}";
            }));
            var own = whole.Kit is { } kit && scripts?.FirstOrDefault(s => s.Kit == kit) is { } entry
                ? SpawnKits.Column(entry, kit.Characters.Zip(whole.KitPlaces, (c, at) =>
                    ported(new Character(c.Ds3Entity, c.Model, c.NpcParam, c.ThinkParam, at, false)) is { } p
                        ? $"{p.Model}:{p.NpcParam}:{p.ThinkParam}:{F(at.X)}:{F(at.Y)}:{F(at.Z)}:0:0:{index.GetValueOrDefault(c.Ds3Entity, -1)}" : null))
                : null;
            lines.Add(string.Join('\t', er[0]!.Model, er[0]!.NpcParam, f.Name.Replace('\t', ' '), chars, steps) + (own is null ? "" : "\t" + own));
        }
        return lines;
    }

    /// <summary>
    /// A spawned character with the ThinkParam ported from its own DS3 row: the chr map lists those by the Elden Ring
    /// model. Up to the full build b1224c they were looked up by DS3's, which never matched, so every spawned character
    /// thought with its model's first row (Friede in her second stage with her first's).
    /// </summary>
    internal static EnemyPort.ErEnemy? WithThink(EnemyPort.ChrMap map, EnemyPort.ErEnemy? ported, int ds3Think) =>
        ported is null ? null : ported with { ThinkParam = map.Think(ds3Think, ported.Model) ?? map.ThinkAny(ds3Think) ?? ported.ThinkParam };

    /// <summary>A ported person's look: the CharaInitParam row of its Elden Ring placement; 0 for anyone else.</summary>
    public static int Look(EnemyPort.ErEnemy? ported) =>
        ported is { Part: MSBE.Part.Enemy part } && BossKits.IsPerson(ported.Model) ? part.CharaInitID : 0;

    /// <summary>
    /// The fight without its unseen helpers (<see cref="Enemies.UnseenHelpers"/>, the Demon Prince's orbs): the map's
    /// scripts bring them to the boss when it attacks, and the menu runs none of those, so they would fire from where
    /// they stand. One the fight shows a bar for or watches stays (Lothric on his brother's back).
    /// </summary>
    internal static Fight WithoutHelpers(Fight f, Func<string, bool> unseen)
    {
        var used = f.Steps.SelectMany(s => s.Do.OfType<ShowBar>().Select(b => b.Entity))
            .Concat(f.Steps.Select(s => s.When switch { HpAtMost h => h.Entity, HasEffect x => x.Entity, _ => 0 })).ToHashSet();
        return Without(f, f.Characters.Skip(1).Where(c => unseen(c.Model) && !used.Contains(c.Ds3Entity)).Select(c => c.Ds3Entity).ToHashSet());
    }

    /// <summary>The fight without some of its characters (not the boss), and without the steps and actions on them.</summary>
    internal static Fight Without(Fight f, IReadOnlySet<int> dropped)
    {
        if (dropped.Count == 0)
            return f;
        var steps = f.Steps
            .Where(s => s.When switch
            {
                HpAtMost h => !dropped.Contains(h.Entity),
                HasEffect x => !dropped.Contains(x.Entity),
                _ => true,
            })
            .Select(s => s with { Do = s.Do.Where(a => a switch
            {
                ShowBar b => !dropped.Contains(b.Entity),
                Enable c => !dropped.Contains(c.Entity),
                _ => true,
            }).ToList() })
            .Where(s => s.Do.Count > 0).ToList();
        return f with { Characters = f.Characters.Where(c => !dropped.Contains(c.Ds3Entity)).ToList(), Steps = steps };
    }
}
