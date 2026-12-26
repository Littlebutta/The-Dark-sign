using System.Collections.Concurrent;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using DarkSign.Porter.Maps;
using HKLib.hk2018;
using HKLib.Serialization.hk2018.Binary;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The enemy porter: one pass over every Dark Souls III enemy and boss placed in DS3's maps, each converted the same
/// way, so whatever is fixed for one is fixed for all (Devin, 2026-11-03: "load everything at a time").
///
/// For each DS3 character it picks the Elden Ring enemy whose skeleton shares the most bone names (and, between
/// equals, the same kind and boss-ness) as its template, gives it a new character ID (c7000-c7999, which Elden Ring
/// doesn't ship) and builds it from the template's files: DS3's model and DS3's animations. The template's skeleton
/// takes DS3's bone positions, DS3's animations replace the template's with the same IDs (so the behaviour graph,
/// which asks for those IDs, plays DS3's moves), their attack events come from DS3 with DS3's attack data
/// (BehaviorParam / AtkParam_Npc) under the character's own behaviour variation. The character thinks with DS3's own
/// AI scripts and NpcThinkParam senses (<see cref="AiPort"/>), DS3 attacks the template has no slot for get new
/// behaviour states (<see cref="ChrMoves"/>), and the template's own SpEffects (a skeleton's revival) are taken off
/// (<see cref="TemplateEffects"/>). The behaviour graph's other states, ragdoll and anything DS3 doesn't have are the
/// template's. A character whose files can't be built ("stats") keeps the template's own model with DS3's name and
/// health.
/// </list>
/// The result is Mods\ER\darksign_chr_map.tsv (read by port-maps, which places the ported characters at DS3's spots
/// and lists them for the randomizer) and Work\reports\enemy-port.tsv (one line per character). Every character is
/// built on its own: one that fails is left to the stand-ins and the rest go on.
///
/// The steps follow GompDS's DS3PortingTool (which ports characters the other way, into DS3): model materials to the
/// target game's, Havok to the target version, TAE events filtered to what the target understands.
/// </summary>
public static partial class ChrPort
{
    public enum Method { Full, Stats }

    public const int FirstNewChr = 7000, LastNewChr = 7999;

    /// <summary>
    /// The template of every DS3 character whose model has nothing to draw (<see cref="EnemyPort.ChrMap.Unseen"/>):
    /// Elden Ring's invisible dummy c1000 on the row its grace talkers use (NpcParam 10000000, ThinkParam 1; see
    /// <see cref="Maps.Bonfires"/>). Its row is copied and DS3's values put in it like any ported row (PortParams),
    /// so the character has DS3's health and team and is seen by nobody. Up to 1.0.79x these were left out, or a boss's
    /// kept a visible Elden Ring stand-in (the Twin Princes' helper c5251 stood as a Soldier of Godrick).
    /// </summary>
    public static readonly EnemyPort.ErEnemy UnseenTemplate = new(EnemyPort.InvisibleModel, Maps.Bonfires.GraceNpc, Maps.Bonfires.GraceThink,
        "Elden Ring invisible dummy", false, "invisible dummy");
    public const string ManifestFile = "darksign_chr_files.txt";
    public const string ReportFile = "enemy-port.tsv";

    /// <summary>
    /// Below this share of DS3's bones a template doesn't "fit": one that does is always preferred. Up to 1.0.479 a
    /// character no template fitted wasn't ported at all (C: an Elden Ring body with DS3's name and health), which
    /// left 19 of DS3's characters as Elden Ring enemies: the Dancer of the Boreal Valley a Red Wolf of Radagon,
    /// Aldrich an Ulcerated Tree Spirit, the High Wall's wyvern a Dragonkin Soldier, Ariandel's Tree Women foot
    /// soldiers. Since then every DS3 character is carried by the best template, however few bones they share.
    /// </summary>
    public const double MinBoneMatch = 0.25;

    /// <summary>A DS3 character as the maps use it: its model, the NpcParam rows placed with it, its name.</summary>
    /// <param name="People">The NpcParam rows DS3 places as people (someone to talk to who is not a boss): friendly in Elden Ring too.</param>
    /// <param name="Default">The NpcParam row the chr map's model line (and so the F1 spawn list) uses: the
    /// lowest placed row whose DS3 name doesn't call it a dummy (the name is that row's); 0 = the lowest row. DS3 places invisible HP holders on a fighter's
    /// model (c5020 row 502000 "Demon Prince - HP Dummy", 399942 HP, beside the two demons on 502001/502002), and the
    /// lowest row picked that one: the menu spawned an invisible enemy under the dummy's name (2026-11-27 playtest).</param>
    public sealed record Ds3Chr(int Chr, string Name, bool Boss, SortedSet<int> NpcParams, SortedSet<int>? People = null, int Default = 0)
    {
        /// <summary>The NpcThinkParam rows DS3's maps place it with.</summary>
        public SortedSet<int> Thinks { get; init; } = [];

        public static bool IsDummyName(string name) => name.Contains("Dummy", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The team Elden Ring's own people are on: the commonest teamType of its human NPC rows (523xxxxxx: 26 on 130 of
    /// 288 rows in 1.16, Varré, Tanith, the merchants), which doesn't fight the player until struck.
    /// </summary>
    public static int FriendlyTeam(PARAM npcParam) =>
        npcParam.Rows.Where(r => r.ID is >= 523_000_000 and < 524_000_000).Select(r => Maps.PeopleArmour.Cell(r, "teamType")).Where(t => t > 0)
            .GroupBy(t => t).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).FirstOrDefault(26);

    /// <summary>
    /// Puts the rows of DS3's people on Elden Ring's friendly team. A ported character's row is its template enemy's
    /// with DS3's numbers, so without this a ported Fire Keeper would be on the enemies' side.
    /// </summary>
    public static int MakePeopleFriendly(PARAM npcParam, IEnumerable<(Plan Plan, Dictionary<int, int> NpcRows)> ported)
    {
        int team = FriendlyTeam(npcParam), done = 0;
        foreach (var (plan, rows) in ported)
            foreach (var ds3Id in plan.Ds3.People ?? [])
                if (rows.TryGetValue(ds3Id, out var id) && npcParam[id] is { } row && Maps.PeopleArmour.SetCell(row, "teamType", team))
                    done++;
        return done;
    }

    /// <summary>The choice for one DS3 character.</summary>
    public sealed record Plan(Ds3Chr Ds3, EnemyPort.ErEnemy Template, int TemplateChr, double BoneMatch, Method Method, int NewChr, Stage Stage = Stage.All)
    {
        /// <summary>An unseen helper with moves of its own (<see cref="UnseenHelpers"/>): built like any character, with nothing to draw.</summary>
        public bool Unseen { get; init; }
    }

    /// <summary>
    /// How far a character's port goes. Every ported character is <see cref="All"/>; the others are the test set
    /// (<see cref="TestPlans"/>): the same character built one step further each time, so a fault seen in game (an
    /// enemy that freezes once it is hit) can be pinned to the step that brings it in with one play session.
    /// </summary>
    public enum Stage
    {
        /// <summary>The template's files under the new ID, nothing from DS3; the template's NpcParam row.</summary>
        Clone = 1,
        /// <summary>+ DS3's model and textures.</summary>
        Model,
        /// <summary>+ DS3's bones in the animation skeleton (the template's animations still play).</summary>
        Skeleton,
        /// <summary>+ DS3's animations in the template's files (the template's events untouched).</summary>
        Moves,
        /// <summary>+ DS3's events in the moves: the full port's files, still on the template's NpcParam row.</summary>
        Events,
        /// <summary>The full port: + DS3's health and attack data.</summary>
        All,
    }

    /// <summary>What a test stage adds, for the F1 spawn list and the report.</summary>
    public static string StageName(Stage stage) => stage switch
    {
        Stage.Clone => "Elden Ring template files only",
        Stage.Model => "+ DS3 model and textures",
        Stage.Skeleton => "+ DS3 bones",
        Stage.Moves => "+ DS3 animations",
        Stage.Events => "+ DS3 move events",
        _ => "full port",
    };

    /// <summary>DS3 characters the test set is built for: the Jailer, the enemy every playtest so far has used.</summary>
    public static readonly int[] TestChrs = [2230];

    /// <summary>Health of the test set's characters: enough to be hit many times by a strong character.</summary>
    public const int TestHp = 200_000;

    /// <summary>
    /// The test set: each <see cref="TestChrs"/> character that is fully ported, once more per stage before
    /// <see cref="Stage.All"/>, under character IDs taken from the top of the pool (so the ordinary characters keep
    /// theirs from build to build).
    /// </summary>
    public static List<Plan> TestPlans(IReadOnlyList<Plan> plans, Func<int, bool> taken)
    {
        var tests = new List<Plan>();
        var used = plans.Select(p => p.NewChr).ToHashSet();
        int next = LastNewChr;
        foreach (var plan in plans.Where(p => p.Method == Method.Full && TestChrs.Contains(p.Ds3.Chr)).OrderBy(p => p.Ds3.Chr))
            foreach (var stage in new[] { Stage.Clone, Stage.Model, Stage.Skeleton, Stage.Moves, Stage.Events })
            {
                while (next >= FirstNewChr && (used.Contains(next) || taken(next)))
                    next--;
                if (next < FirstNewChr)
                    return tests;
                used.Add(next);
                tests.Add(plan with { NewChr = next--, Stage = stage });
            }
        return tests;
    }

    [GeneratedRegex(@"^c(\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex ChrModelName();

    [GeneratedRegex(@"^a(\d{3})_(\d{6})\.hkx$", RegexOptions.IgnoreCase)]
    private static partial Regex AnimLeaf();

    public static int ChrId(string model) => ChrModelName().Match(model) is { Success: true } m ? int.Parse(m.Groups[1].Value) : -1;

    // ---- Planning (pure; offline-tested by enemy-selftest) ----

    /// <summary>
    /// A character's animation skeleton as the template choice sees it: bones, their parents, and how big it stands
    /// in its rest pose (metres; 0 = unknown): Size is the diagonal of the box around the middle 80% of its bones on
    /// each axis (helper bones stand far off: every skeleton has a throw target 3 m up), Head the height of its
    /// "Head" bone when it has one (the Imp 0.96, the Jailer 2.20, Lorian 4.29).
    /// Moves is how many animations a DS3 character's own binders (and its base's) hold; -1 = not counted.
    /// </summary>
    public sealed record Shape(IReadOnlyList<string> Names, IReadOnlyList<short> Parents, float Size = 0, float Head = 0, int Moves = -1)
    {
        /// <summary>DS3 never draws it, but it fights: an unseen helper (<see cref="UnseenHelpers"/>).</summary>
        public bool Unseen { get; init; }
    }

    /// <summary>
    /// How many DS3 bones land on a bone the template has (the same count <see cref="MergeSkeleton"/> reports as
    /// shared + moved under their DS3 parent): those are the bones the template's ragdoll, hit shapes and behaviour
    /// know. Without parents on either side, the names both have.
    /// </summary>
    public static int KeptBones(Shape template, Shape ds3)
    {
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int b = 0; b < template.Names.Count; b++)
            index.TryAdd(template.Names[b], b);
        if (template.Parents.Count != template.Names.Count || ds3.Parents.Count != ds3.Names.Count)
            return ds3.Names.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count(index.ContainsKey);
        var target = new int[ds3.Names.Count];
        int next = template.Names.Count, kept = 0;
        for (int d = 0; d < ds3.Names.Count; d++)
        {
            target[d] = -1;
            int ds3Parent = ds3.Parents[d];
            int parent = ds3Parent >= 0 && ds3Parent < d ? target[ds3Parent] : -1;
            if (ds3Parent >= 0 && parent < 0)
                continue;
            if (index.TryGetValue(ds3.Names[d], out var b) && (template.Parents[b] == parent || parent < b))
            {
                target[d] = b;
                kept++;
            }
            else
            {
                index[ds3.Names[d]] = target[d] = next++;
            }
        }
        return kept;
    }

    /// <summary>Share of bone names two skeletons have in common (Jaccard, case-insensitive; 0 when either is empty).</summary>
    public static double BoneMatch(IEnumerable<string> a, IEnumerable<string> b)
    {
        var x = a.Where(n => n.Length > 0).Select(n => n.ToLowerInvariant()).ToHashSet();
        var y = b.Where(n => n.Length > 0).Select(n => n.ToLowerInvariant()).ToHashSet();
        if (x.Count == 0 || y.Count == 0)
            return 0;
        return x.Intersect(y).Count() / (double)x.Union(y).Count();
    }

    /// <summary>How alike two sizes are, 0 to 1 (1 = equal; 0.5 when either is unknown).</summary>
    public static double SizeMatch(float a, float b) => a <= 0 || b <= 0 ? 0.5 : Math.Min(a, b) / Math.Max(a, b);

    /// <summary>How alike two characters' sizes are: by head height when both have a head, else by their boxes.</summary>
    public static double SizeMatch(Shape a, Shape b) => a.Head > 0 && b.Head > 0 ? SizeMatch(a.Head, b.Head) : SizeMatch(a.Size, b.Size);

    /// <summary>Below this size match a template is only used when nothing fits (a dragon's files for a skeleton).</summary>
    public const double MinSizeMatch = 0.2;

    /// <summary>
    /// The template for a DS3 character. The template gives the new character everything DS3's files don't: its AI,
    /// its behaviour (which moves follow which), its ragdoll and hit shapes. So the best one has DS3's bones (half
    /// the score: the share of DS3's bones it has), stands as big (0.3: an Imp's AI keeps an Imp's distance, wrong
    /// for the Nameless King), and is the same kind (0.15: knight, dog...) and boss-ness (0.05). Until 1.0.271 the
    /// score was the share of bone names in common out of all names of both, which the smallest skeleton with the
    /// usual human bone names won nearly every time: 58 of 93 DS3 enemies were Imps and 26 Giant Beast Skeletons.
    /// Match is the share of DS3's bones the template has. A template with too few of DS3's bones to carry its
    /// model (<see cref="MinBoneMatch"/>) or of a wholly different size comes after every one that fits, whatever
    /// its score: the DS3 model is only given up when no template can carry it.
    /// </summary>
    public static (EnemyPort.ErEnemy Template, double Match)? PickTemplate(Ds3Chr ds3, Shape ds3Shape,
        IReadOnlyList<EnemyPort.ErEnemy> candidates, Func<EnemyPort.ErEnemy, Shape?> shapeOf) =>
        RankTemplates(ds3, ds3Shape, candidates, shapeOf).Select(r => ((EnemyPort.ErEnemy, double)?)(r.Template, r.Match)).FirstOrDefault();

    /// <summary>Every candidate with a skeleton, best first (the diagnostics list the first few).</summary>
    public static List<(EnemyPort.ErEnemy Template, double Match, double Size, double Score)> RankTemplates(Ds3Chr ds3, Shape ds3Shape,
        IReadOnlyList<EnemyPort.ErEnemy> candidates, Func<EnemyPort.ErEnemy, Shape?> shapeOf)
    {
        var kind = EnemyPort.KindOf(ds3.Name);
        int bones = ds3Shape.Names.Count(n => n.Length > 0);
        var ranked = new List<(EnemyPort.ErEnemy, double, double, double)>();
        // Per model, the placement that fits best (a model placed as a boss and as a plain enemy is both).
        foreach (var group in candidates.GroupBy(c => c.Model, StringComparer.OrdinalIgnoreCase))
        {
            if (shapeOf(group.First()) is not { Names.Count: > 0 } shape)
                continue;
            double match = bones == 0 ? 0 : KeptBones(shape, ds3Shape) / (double)bones;
            double size = SizeMatch(shape, ds3Shape);
            var c = group.OrderByDescending(c => (kind.Length > 0 && c.Kind == kind ? 3 : 0) + (c.Boss == ds3.Boss ? 1 : 0)).First();
            double score = 0.5 * match + 0.3 * size + (kind.Length > 0 && c.Kind == kind ? 0.15 : 0) + (c.Boss == ds3.Boss ? 0.05 : 0);
            ranked.Add((c, match, size, score));
        }
        return ranked.OrderByDescending(r => r.Item2 >= MinBoneMatch && r.Item3 >= MinSizeMatch).ThenByDescending(r => r.Item3 >= MinSizeMatch)
            .ThenByDescending(r => r.Item4)
            .ThenBy(r => r.Item1.Model, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The Elden Ring body for a DS3 character whose own model isn't ported (method C: the bone match is below
    /// <see cref="MinBoneMatch"/>, or the template has no animations). The player sees this body, so it is picked
    /// by what the enemy is, not by leftover bone names: an enemy of the same kind and boss-ness, else of the same
    /// kind, else of the same boss-ness, else any; the bone match only ranks within the first group that has one.
    /// Until 1.0.271 the best bone match was kept, which made DS3's skeletons deer and Midir an eagle.
    /// </summary>
    public static (EnemyPort.ErEnemy Template, double Match)? PickBody(Ds3Chr ds3, IReadOnlyList<string> ds3Bones,
        IReadOnlyList<EnemyPort.ErEnemy> candidates, Func<EnemyPort.ErEnemy, IReadOnlyList<string>?> bonesOf)
    {
        var kind = EnemyPort.KindOf(ds3.Name);
        var bodies = candidates.DistinctBy(c => c.Model, StringComparer.OrdinalIgnoreCase)
            .Where(c => !DarkSign.Randomizer.Logic.EnemyKinds.IsBystander(c.Name) && bonesOf(c) is { Count: > 0 }).ToList();
        Func<EnemyPort.ErEnemy, bool>[] groups =
        [
            c => kind.Length > 0 && c.Kind == kind && c.Boss == ds3.Boss,
            c => kind.Length > 0 && c.Kind == kind,
            c => c.Boss == ds3.Boss,
            _ => true,
        ];
        foreach (var group in groups)
        {
            (EnemyPort.ErEnemy, double)? best = null;
            foreach (var c in bodies.Where(group))
            {
                var match = BoneMatch(ds3Bones, bonesOf(c)!);
                if (best is null || match > best.Value.Item2)
                    best = (c, match);
            }
            if (best is not null)
                return best;
        }
        return null;
    }

    /// <summary>New character IDs, in DS3 ID order (so every PC gets the same ones), skipping IDs the game has.</summary>
    public static Dictionary<int, int> AssignIds(IEnumerable<int> ds3Chrs, Func<int, bool> taken)
    {
        var ids = new Dictionary<int, int>();
        int next = FirstNewChr;
        foreach (var chr in ds3Chrs.Distinct().Order())
        {
            while (next <= LastNewChr && taken(next))
                next++;
            if (next > LastNewChr)
                break;
            ids[chr] = next++;
        }
        return ids;
    }

    /// <summary>An archive or binder path under the new character ID: every "c&lt;template&gt;" becomes "c&lt;new&gt;".</summary>
    public static string Rename(string path, int from, int to) =>
        Regex.Replace(path, $"c{from:D4}", $"c{to:D4}", RegexOptions.IgnoreCase);

    /// <summary>
    /// Renames the character ID inside a Havok file's own strings, in place. A behbnd's project data names its
    /// character and behaviour files (Characters\c4300.hkx, Behaviors\c4300.hkx) and the character's string data names
    /// its skeleton, ragdoll and animation files; the game looks every one of them up by name when the behbnd loads.
    /// Renaming the binder entries alone leaves those lookups finding nothing: every spawn of a cloned character
    /// crashed right after its behbnd loaded (2026-11-08 me3 logs, crash in the behaviour set-up at RVA 0x1421be8
    /// reading the result of a failed keyed lookup). Both IDs are 5 characters, so the bytes are replaced in place
    /// and no offset in the file moves. Only an ID that stands on its own is replaced (not part of a longer name or
    /// number). Returns how many occurrences changed.
    /// </summary>
    public static int RenameInside(byte[] bytes, int from, int to)
    {
        var old = System.Text.Encoding.ASCII.GetBytes($"c{from:D4}");
        var fresh = System.Text.Encoding.ASCII.GetBytes($"c{to:D4}");
        int count = 0;
        for (int i = 0; i + old.Length <= bytes.Length; i++)
        {
            if ((bytes[i] | 0x20) != old[0])
                continue;
            bool match = true;
            for (int k = 1; k < old.Length && match; k++)
                match = bytes[i + k] == old[k];
            if (!match)
                continue;
            if (i > 0 && IsNameChar(bytes[i - 1]))
                continue;
            if (i + old.Length < bytes.Length && bytes[i + old.Length] is >= (byte)'0' and <= (byte)'9')
                continue;
            for (int k = 1; k < old.Length; k++)
                bytes[i + k] = fresh[k];
            count++;
            i += old.Length - 1;
        }
        return count;

        static bool IsNameChar(byte b) => b is >= (byte)'0' and <= (byte)'9' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';
    }

    /// <summary>
    /// Vertex bone indices of a DS3 mesh as indices into the model's node list: DS3 meshes index a per-mesh palette
    /// (Mesh.BoneIndices), Elden Ring's index the nodes directly.
    /// </summary>
    public static void GlobalBoneIndices(FLVER2 flver)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.BoneIndices is not { Count: > 0 } palette)
                continue;
            foreach (var v in mesh.Vertices)
                for (int i = 0; i < 4; i++)
                {
                    int local = v.BoneIndices[i];
                    v.BoneIndices[i] = local >= 0 && local < palette.Count ? palette[local] : 0;
                }
            mesh.BoneIndices = [];
        }
    }

    /// <summary>A chr map npc/chr line put back on its template's ThinkParam (when the AI port's scripts couldn't be written).</summary>
    private static string RestoreThink(string line, IEnumerable<Plan> plans)
    {
        var p = line.Split('\t');
        if (p.Length < 5 || p[0] is not ("npc" or "chr"))
            return line;
        var plan = plans.FirstOrDefault(x => $"c{x.NewChr:D4}" == p[2] || x.Template.Model == p[2]);
        if (plan is null)
            return line;
        p[4] = plan.Template.ThinkParam.ToString();
        return string.Join('\t', p);
    }

    /// <summary>darksign_chr_map.tsv lines for a ported character (EnemyPort.ChrMap's format).</summary>
    public static IEnumerable<string> MapLines(Plan plan, IReadOnlyDictionary<int, int> npcRows, int thinkParam)
    {
        var model = plan.Method == Method.Stats ? plan.Template.Model : $"c{plan.NewChr:D4}";
        var name = plan.Ds3.Name.Replace('\t', ' ');
        foreach (var (ds3Npc, erNpc) in npcRows.OrderBy(r => r.Key))
            yield return string.Join('\t', "npc", ds3Npc, model, erNpc, thinkParam, name, $"c{plan.Ds3.Chr:D4}");
        if (npcRows.Count > 0)
            yield return string.Join('\t', "chr", $"c{plan.Ds3.Chr:D4}", model,
                npcRows.TryGetValue(plan.Ds3.Default, out var main) ? main : npcRows.OrderBy(r => r.Key).First().Value, thinkParam, name);
    }

    // ---- The run ----

    public sealed class Result
    {
        public int Characters, Full, Stats, Unseen, Helpers, Failed, Animations, NpcRows, Tests;
        public List<string> Lines = [];
        public List<string> Notes = [];
        /// <summary>What the params step adds once port-weapons has written regulation.bin.</summary>
        public List<(Plan Plan, Dictionary<int, int> NpcRows)> Params = [];
        /// <summary>DS3 item lots the ported maps' scripts award, given ItemLotParam_map rows with the drops (DropPort.PortScriptLots).</summary>
        public IReadOnlyCollection<int> ScriptLots = [];
        /// <summary>DS3 behaviour rows the ported maps' scripts fire by ID (AttackParamPort.PortScriptRow).</summary>
        public IReadOnlyCollection<int> ScriptBehaviors = [];
        public List<ChrMaterial> Materials = [];
        /// <summary>Both games' item names, read while DS3's archives are open, for the drops (<see cref="DropPort"/>).</summary>
        public DropPort.Names? ItemNames;
        /// <summary>The new numbers of DS3's pictures of marks on the ground (<see cref="GroundMarks"/>); null when they weren't written.</summary>
        public IReadOnlyDictionary<int, int>? MarkPictures;
        /// <summary>The effect, sound and ability port of this build (null: off or failed, the templates' stay).</summary>
        public ChrEffects? Effects;
        /// <summary>DS3's AI for the fully ported characters (<see cref="AiPort"/>): their NpcThinkParam rows, added by the params step.</summary>
        public List<(Plan Plan, AiPort.ChrAi Ai)> Ai = [];
        /// <summary>The AI port itself, once its scripts are written: the maps' step gives their event flags numbers (<see cref="MapEvents.EnemyFlags"/>).</summary>
        public AiPort? Scripts;
        /// <summary>The moves each DS3 character's own AI scripts name (<see cref="AiPort.AskableFor"/>), for the finished build's check (<see cref="EnemyParity"/>).</summary>
        public IReadOnlyDictionary<int, IReadOnlySet<int>>? Askable;
        /// <summary>The DS3 SpEffects the ported AI scripts check, pointed at their ported rows: the params step adds those rows.</summary>
        public IReadOnlyCollection<int> AiSpEffects = [];
        /// <summary>
        /// What went wrong when DS3 models that should have been built weren't: how many, and the reason most of them
        /// share (one cause usually fails them all). Null when every planned model was built. Printed as a FAIL line
        /// by the build and by map-validate, so a build with no DS3 enemy models can't pass for a good one
        /// (1.0.234-1.0.242 did: 93 of 93 failed and the report still read "0 FAIL").
        /// </summary>
        public string? Problem => FailureSummary(Failed, Full, Notes);

        public string Summary => $"{Characters} DS3 characters: {Full} with DS3 model and animations, " +
                                 $"{Stats} on an Elden Ring body, {Unseen} unseen on Elden Ring's own unseen characters, {Helpers} unseen helpers with their DS3 attacks, {Failed} fell back; {Animations} DS3 animations, {NpcRows} NpcParam rows";
    }

    /// <summary>The marker of a "files failed" note (<see cref="Build"/> writes them, <see cref="FailureSummary"/> reads them).</summary>
    public const string FilesFailed = ": files failed (";

    /// <summary><see cref="Result.Problem"/>, from the counts and notes (also read back from the report by map-validate).</summary>
    public static string? FailureSummary(int failed, int built, IEnumerable<string> notes)
    {
        if (failed <= 0)
            return null;
        const string tail = "); using the template's body";
        var reasons = notes.Where(n => n.Contains(FilesFailed, StringComparison.Ordinal))
            .Select(n => n[(n.IndexOf(FilesFailed, StringComparison.Ordinal) + FilesFailed.Length)..])
            .Select(r => r.EndsWith(tail, StringComparison.Ordinal) ? r[..^tail.Length] : r)
            .GroupBy(r => r).OrderByDescending(g => g.Count()).FirstOrDefault();
        return $"{failed} of {failed + built} DS3 enemy models could not be built and are on Elden Ring bodies" +
               (reasons is null ? "" : $" ({reasons.Count()} with: {reasons.Key})");
    }

    /// <summary><see cref="FailureSummary"/> from the lines of Work\reports\enemy-port.tsv (what map-validate has to go on).</summary>
    public static string? ReportProblem(IEnumerable<string> reportLines)
    {
        int built = 0;
        var notes = new List<string>();
        foreach (var line in reportLines)
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                if (line.Contains(FilesFailed, StringComparison.Ordinal))
                    notes.Add(line[2..]);
            }
            else if (line.Split('\t') is { Length: >= 8 } p && p[7] is "full" or "model")
                built++;
        }
        return FailureSummary(notes.Count, built, notes);
    }

    /// <summary>A character binder file that holds the character's cloth simulation (cNNNN_c.hkx / cNNNN_c.clm2).</summary>
    public static bool IsClothFile(string binderName)
    {
        var leaf = ItemText.Leaf(binderName);
        return leaf.EndsWith("_c.hkx", StringComparison.OrdinalIgnoreCase) || leaf.EndsWith("_c.clm2", StringComparison.OrdinalIgnoreCase);
    }

    public const int CarryMinMoves = 30;

    /// <summary>
    /// Which of the ranked templates carries a character none fits: the first with at least <see cref="CarryMinMoves"/>
    /// animations (its own or its base's), else the first with any; null when none has animations.
    /// </summary>
    public static int? CarryPick<T>(IReadOnlyList<T> ranked, Func<T, int> animations)
    {
        int? any = null;
        for (int i = 0; i < ranked.Count; i++)
        {
            int count = animations(ranked[i]);
            if (count >= CarryMinMoves)
                return i;
            if (count > 0)
                any ??= i;
        }
        return any;
    }

    /// <summary>The choice for every DS3 character: its template, how it is ported, its new ID.</summary>
    public static List<Plan> MakePlans(GameArchives erArchives, GameArchives ds3Archives, IReadOnlyList<Ds3Chr> characters,
        IReadOnlyList<EnemyPort.ErEnemy> catalog, Method method, List<string> notes, Action<Ds3Chr>? skipped = null,
        Action<Ds3Chr, List<(EnemyPort.ErEnemy Template, double Match, double Size, double Score)>>? ranked = null,
        Action<Ds3Chr>? unseen = null)
    {
        var erShapes = new ConcurrentDictionary<int, Shape?>();
        Shape? ErShape(EnemyPort.ErEnemy e) => erShapes.GetOrAdd(ChrId(e.Model), c => ErShapeOf(erArchives, c));
        IReadOnlyList<string>? ErNames(EnemyPort.ErEnemy e) => ErShape(e)?.Names;
        // DS3's skeletons are in its animation binders (large): read side by side, once.
        var ds3Shapes = new ConcurrentDictionary<int, Shape?>();
        Parallel.ForEach(characters, Parallelism.Options, c => ds3Shapes[c.Chr] = Ds3ShapeOf(ds3Archives, c.Chr));
        // Characters with no moves of their own play those of the character with their skeleton (PickAnimationDonors).
        AnimationDonors.Clear();
        foreach (var (chr, donor) in PickAnimationDonors(ds3Shapes.Where(p => p.Value is { Unseen: false }).ToDictionary(p => p.Key, p => p.Value!)))
        {
            AnimationDonors[chr] = donor;
            var name = characters.FirstOrDefault(c => c.Chr == chr)?.Name ?? "";
            var donorName = characters.FirstOrDefault(c => c.Chr == donor)?.Name ?? "";
            notes.Add($"c{chr:D4} {name}: DS3 gives it no animations of its own; it plays c{donor:D4} {donorName}'s (the same skeleton)");
        }
        var ids = AssignIds(characters.Select(c => c.Chr), n => erArchives.Contains($"/chr/c{n:D4}.chrbnd.dcx"));

        var plans = new List<Plan>();
        var fileChrs = new ConcurrentDictionary<int, int>();
        var moveCounts = new ConcurrentDictionary<int, int>();
        foreach (var ds3Chr in characters)
        {
            if (ds3Shapes.GetValueOrDefault(ds3Chr.Chr) is { } known)
                ranked?.Invoke(ds3Chr, RankTemplates(ds3Chr, known, catalog, ErShape));
            if (ds3Shapes.GetValueOrDefault(ds3Chr.Chr) is not { } shape || PickTemplate(ds3Chr, shape, catalog, ErShape) is not { } pick || !ids.TryGetValue(ds3Chr.Chr, out var newChr))
            {
                // A model with nothing to draw: DS3 never shows this character (a boss's helper, a spell's source).
                if (ds3Shapes.GetValueOrDefault(ds3Chr.Chr) is null or { Unseen: true } && ds3Archives.Contains($"/chr/c{ds3Chr.Chr:D4}.chrbnd.dcx"))
                {
                    unseen?.Invoke(ds3Chr);
                    // Ported all the same, on Elden Ring's own invisible dummy (UnseenTemplate) with DS3's NpcParam rows:
                    // DS3's scripts name these characters (the Twin Princes' helper holds Lothric's health and the fight
                    // ends on it; dummies own the bullets traps fire), so they must exist, unseen as in DS3. The one that
                    // leads groups stands on Elden Ring's own group leader, which walks and sees (GroupLeaders).
                    if (ds3Chr.NpcParams.Count > 0 && ids.TryGetValue(ds3Chr.Chr, out var unseenChr))
                    {
                        bool leads = ds3Chr.Chr == GroupLeaders.Ds3Chr && erArchives.Contains($"/chr/{GroupLeaders.Model}.chrbnd.dcx");
                        if (ds3Chr.Chr == GroupLeaders.Ds3Chr && !leads)
                            notes.Add($"c{ds3Chr.Chr:D4} {ds3Chr.Name}: Elden Ring's {GroupLeaders.Model} was not found; groups that walk together stay where they stand");
                        var stand = leads ? GroupLeaders.Template : UnseenTemplate;
                        plans.Add(new Plan(ds3Chr, stand, ChrId(stand.Model), 0, Method.Stats, unseenChr));
                        continue;
                    }
                }
                skipped?.Invoke(ds3Chr);
                continue;
            }
            if (shape.Unseen)
                unseen?.Invoke(ds3Chr);
            // No template fits (too few of DS3's bones): the character is carried by the best one that has
            // animations of its own or its base's (Rykard's Corpse, the Ancient Wyvern's best by size, has none).
            // It must also have a move set to put DS3's moves in (CarryMinMoves): in 1.0.501 the Ancient Wyvern and the
            // Pilgrim Butterfly sat on Rykard's Corpse, whose base has one animation, and so had one move.
            // An unseen helper's handful of bones fits nearly every template, so the match says nothing about the moves.
            if ((pick.Match < MinBoneMatch || shape.Unseen) && method != Method.Stats)
            {
                int Files(EnemyPort.ErEnemy t) => fileChrs.GetOrAdd(ChrId(t.Model), c => FileChr(c, chr => AnimationCount(erArchives, chr)));
                var order = RankTemplates(ds3Chr, shape, catalog, ErShape);
                if (CarryPick(order.Select(r => r.Template).ToList(), t => Files(t) is >= 0 and var f ? moveCounts.GetOrAdd(f, c => AnimationCount(erArchives, c)) : 0) is { } at)
                    pick = (order[at].Template, order[at].Match);
            }
            var chosen = method;
            double boneMatch = pick.Match;
            // The template's own body will be what stands there: pick it by kind (PickBody), not by bone names.
            if (chosen == Method.Stats && PickBody(ds3Chr, shape.Names, catalog, ErNames) is { } body)
                pick = body;
            int templateChr = ChrId(pick.Template.Model);
            if (chosen != Method.Stats)
            {
                // A variant (c3061) keeps its animations and behaviour in its base character (c3060): the new
                // character is built from the base's files, which are complete.
                int files = fileChrs.GetOrAdd(templateChr, c => FileChr(c, chr => AnimationCount(erArchives, chr)));
                if (files < 0 && shape.Unseen)
                {
                    plans.Add(OnDummy(ds3Chr, newChr));
                    continue;
                }
                if (files < 0)
                {
                    notes.Add($"c{ds3Chr.Chr:D4} {ds3Chr.Name}: template {pick.Template.Model} and its base have no animations; using an Elden Ring body");
                    chosen = Method.Stats;
                    if (PickBody(ds3Chr, shape.Names, catalog, ErNames) is { } other)
                        pick = other;
                    templateChr = ChrId(pick.Template.Model);
                }
                else
                    templateChr = files;
            }
            plans.Add(new Plan(ds3Chr, pick.Template, templateChr, boneMatch, chosen, newChr) { Unseen = shape.Unseen });
        }
        return plans;
    }

    /// <summary>The plan of a character DS3 never draws that stands on Elden Ring's invisible dummy (<see cref="UnseenTemplate"/>).</summary>
    private static Plan OnDummy(Ds3Chr ds3, int newChr) => new(ds3, UnseenTemplate, ChrId(UnseenTemplate.Model), 0, Method.Stats, newChr);

    /// <summary>
    /// Step 1 (port-maps, side by side with port-weapons): plans every DS3 character placed in DS3's maps, builds and
    /// writes its files, and writes darksign_chr_map.tsv, so the maps placed after it use the ported characters. The
    /// NpcParam row numbers are picked from Elden Ring's own params, so they are known before regulation.bin exists.
    /// </summary>
    public static Result Build(PorterContext ctx, GameArchives erArchives, GameArchives ds3Archives)
    {
        var result = new Result();
        CleanOutputs(ctx);
        const Method method = Method.Full;
        var notes = result.Notes;
        var erParams = ctx.LoadParams(PorterGame.EldenRing);
        var erNpc = erParams.Get("NpcParam") ?? throw new InvalidDataException("Elden Ring has no NpcParam");
        var catalog = EnemyPort.BuildCatalog(erArchives, erNpc, notes, out var erPeople, thinkParam: erParams.Get("NpcThinkParam"));
        WaveVendors.Write(ctx, erPeople, erNpc, erParams.Get("NpcThinkParam"));
        TAE.ValidateEventBank = false;
        var ds3Npc = ctx.LoadParams(PorterGame.DarkSouls3).Get("NpcParam");
        var characters = Ds3Characters(ds3Archives, ds3Npc);
        result.ItemNames = DropPort.Names.Load(erArchives, ds3Archives, notes);
        Console.WriteLine($"enemies: {characters.Count} DS3 characters in DS3's maps, {catalog.Count} Elden Ring templates");

        var unseen = new List<Ds3Chr>();
        var plans = MakePlans(erArchives, ds3Archives, characters, catalog, method, notes,
            skipped => result.Lines.Add(Line(skipped, null, "skipped", unseen.Contains(skipped)
                ? "DS3 never draws it (its model has no meshes) and it has no NpcParam row or no free character ID: the maps place nothing for it"
                : "no Elden Ring template or no free character ID")), unseen: unseen.Add);

        // DS3's effects, sounds and abilities for every fully ported character (ChrEffects); null leaves the templates'.
        var fx = method == Method.Full ? ChrEffects.Create(ctx, erArchives, ds3Archives, plans, notes) : null;
        result.Effects = fx;

        // DS3's AI (AiPort): every fully ported character thinks with DS3's goal scripts; null keeps the templates'.
        AiPort? ai = null;
        PARAM? ds3Think = null, erThink = null;
        var borrowed = new Dictionary<int, List<int>>();
        if (method == Method.Full)
            try
            {
                ds3Think = ctx.LoadParams(PorterGame.DarkSouls3).Get("NpcThinkParam") ?? throw new InvalidDataException("DS3 has no NpcThinkParam");
                erThink = ctx.LoadParams(PorterGame.EldenRing).Get("NpcThinkParam") ?? throw new InvalidDataException("Elden Ring has no NpcThinkParam");
                ai = AiPort.Create(erArchives, ds3Archives, erThink);
                // The moves DS3's AI asks for outside 3000-3999 (phase changes) get behaviour states (ChrMoves).
                var aiFamily = ChrMoves.Families.First(f => f.Name == ChrMoves.AiMoveFamily);
                ChrMoves.AiNamed = ai.NamedNumbers(aiFamily.Min, aiFamily.Max);
                // Template moves only the AI or a map script asks for by number get no stand-in unless a script names them.
                // Each character's own scripts only (AiPort.AskableFor), worked out before the files are built side by side.
                var askable = new Dictionary<int, IReadOnlySet<int>>();
                var ported = plans.Where(p => p.Method == Method.Full).Select(p => p.Ds3.Chr).ToHashSet();
                foreach (var ds3 in plans.Select(p => p.Ds3).DistinctBy(c => c.Chr))
                {
                    borrowed[ds3.Chr] = AiPort.Borrowed(ds3.Chr, ds3.Thinks, ported, ds3Think);
                    if (borrowed[ds3.Chr].Count > 0 || ds3Think.Rows.Any(r => r.ID / 100 == ds3.Chr))
                        askable[ds3.Chr] = ai.AskableFor(ds3.Chr, ds3Think, 0, 999_999, borrowed[ds3.Chr]);
                }
                result.Askable = ChrStandIns.Named = askable;
                // The scripts' SpEffect checks point at the rows of what gives the effect: the enemies' (700,000,000 + DS3 ID),
                // or the ported weapons', spells' and items'.
                if (fx is not null && ctx.LoadParams(PorterGame.DarkSouls3).Get("SpEffectParam") is { } ds3Sp)
                {
                    var items = SpEffectPort.ReadReport(ctx);
                    if (items.Count == 0)
                        notes.Add($"FAIL enemy AI: no Work\\reports\\{SpEffectPort.ReportFile}, so DS3's people never know whether their own buffs are on; run port-weapons first");
                    ai.SpEffectRow = id => AiPort.RowOf(id, e => ds3Sp[e] is not null, items);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"enemy AI: not ported ({Describe(ex)}); the templates' AI stays");
            }
        var usedThink = erThink?.Rows.Select(r => r.ID).ToHashSet() ?? [];
        // The untrimmed behaviour graph every ported character's own is cut from (ChrGraphTrim).
        ChrGraphTrim.Full = method == Method.Full ? ChrGraphTrim.ReadFull(erArchives, notes) : null;
        if (ChrGraphTrim.Full is not null)
            notes.Add("behaviour graph: DS3's own names for scripted moves, " + Havok.BehaviourNameIds.Register(ctx, erArchives, Havok.BehaviourNameIds.Events, ChrGraphTrim.Ds3Events.Keys));

        var mapLines = new List<string> { "# kind\tDS3\tElden Ring model\tNpcParam\tThinkParam\tname (written by DarkSignPorter port-maps, enemy port)" };
        var written = new List<string>();
        var portedModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Files are built side by side; the Havok serializer is used one thread at a time (AnimPort.HavokLock).
        var built = new ConcurrentDictionary<int, (ChrFiles? Files, string? Error)>();
        MaskedErrors.Install();
        var filesClock = System.Diagnostics.Stopwatch.StartNew();
        Parallel.ForEach(plans.Where(p => p.Method != Method.Stats), Parallelism.Options, plan =>
        {
            try
            {
                built[plan.Ds3.Chr] = (Timing.Measure("enemy files, every character (all threads)", () => BuildFiles(ctx, erArchives, ds3Archives, plan, fx)), null);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                built[plan.Ds3.Chr] = (null, Describe(ex));
            }
        });
        // Where the side-by-side build waited: a one-at-a-time section whose total nears this wall time is the next
        // thing to speed up (Timing.BusyReport).
        Console.WriteLine($"time: enemy files {filesClock.Elapsed.TotalSeconds:F1} s");
        Console.WriteLine(Timing.BusyReport());

        var usedRows = erNpc.Rows.Select(r => r.ID).ToHashSet();
        foreach (var plan in plans.OrderBy(p => p.Ds3.Chr))
        {
            var effective = plan;
            ChrFiles? files = null;
            if (plan.Method != Method.Stats && built.TryGetValue(plan.Ds3.Chr, out var b))
            {
                if (b.Files is null)
                {
                    // Files failed: this character falls back to the template's body (C) instead of a stand-in.
                    // An unseen helper goes back to the invisible dummy: nobody may stand where DS3 shows nothing.
                    notes.Add($"c{plan.Ds3.Chr:D4} {plan.Ds3.Name}{FilesFailed}{b.Error}); using {(plan.Unseen ? "the invisible dummy, without its attacks" : "the template's body")}");
                    result.Failed++;
                    effective = plan.Unseen ? OnDummy(plan.Ds3, plan.NewChr) : plan with { Method = Method.Stats };
                }
                else
                    files = b.Files;
            }
            var npcRows = NpcRowIds(effective, usedRows);
            if (npcRows.Count == 0)
            {
                result.Lines.Add(Line(plan.Ds3, plan, "skipped", "no free NpcParam rows"));
                continue;
            }
            if (files is not null)
            {
                foreach (var (path, bytes) in files.Outputs)
                {
                    var full = ctx.ModPath(ModParts(path));
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    File.WriteAllBytes(full, bytes);
                    written.Add(full);
                }
                result.Materials.AddRange(files.Materials);
                portedModels.Add($"c{plan.NewChr:D4}");
            }
            result.Params.Add((effective, npcRows));
            AiPort.ChrAi? chrAi = null;
            bool leader = ReferenceEquals(plan.Template, GroupLeaders.Template);
            if (ai is not null && ds3Think is not null && (files is not null && effective.Method == Method.Full || leader))
                try
                {
                    chrAi = ai.Port(plan.Ds3.Chr, plan.NewChr, plan.Ds3.Name, ds3Think, usedThink.Contains, borrowed.GetValueOrDefault(plan.Ds3.Chr));
                    if (chrAi is not null)
                    {
                        usedThink.UnionWith(chrAi.Rows.Select(r => r.ErThink));
                        result.Ai.Add((effective, chrAi));
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    notes.Add($"c{plan.Ds3.Chr:D4} {plan.Ds3.Name}: DS3 AI not ported ({Describe(ex)}); the template's stays");
                }
            mapLines.AddRange(MapLines(effective, npcRows, chrAi?.Primary ?? effective.Template.ThinkParam));
            if (chrAi is not null)
                mapLines.AddRange(chrAi.Rows.Select(r => string.Join('\t', "think", r.Ds3Think, leader ? GroupLeaders.Model : $"c{plan.NewChr:D4}", r.ErThink, plan.Ds3.Name.Replace('\t', ' '))));
            result.Characters++;
            result.NpcRows += npcRows.Count;
            result.Animations += files?.Animations ?? 0;
            switch (effective.Method)
            {
                case Method.Full: result.Full++; break;
                case Method.Stats when leader || ReferenceEquals(effective.Template, UnseenTemplate): break;
                default: result.Stats++; break;
            }
            if (leader || ReferenceEquals(effective.Template, UnseenTemplate))
            {
                result.Unseen++;
                result.Lines.Add(Line(plan.Ds3, effective, "unseen", leader
                    ? $"DS3 never draws it: Elden Ring's own unseen group leader {GroupLeaders.Model} with DS3's NpcParam rows and {(chrAi is null ? "Elden Ring's senses" : $"DS3's senses ({chrAi.Rows.Count} NpcThinkParam rows)")}; it walks the routes of the groups that patrol together"
                    : $"DS3 never draws it (its model has no meshes): Elden Ring's invisible dummy {UnseenTemplate.Model} with DS3's NpcParam rows (health, team), no AI or moves"));
                continue;
            }
            if (effective.Unseen)
                result.Helpers++;
            result.Lines.Add(Line(plan.Ds3, effective, effective.Method.ToString().ToLowerInvariant(),
                (effective.Unseen ? "DS3 never draws it: an unseen helper with DS3's moves, attacks and scripts; " : "")
                + (files is not null && effective.Method != Method.Stats && plan.BoneMatch < MinBoneMatch
                    ? $"carried by its template (bone match {plan.BoneMatch:0.00}): the model, moves, AI, effects and sounds are DS3's, the hit shapes the template's; "
                    : "")
                + (files?.Note ?? "")));
        }

        // DS3's people (c0000 humans on an Elden Ring person's body) think with DS3's own goal scripts too.
        if (ai is not null && ds3Think is not null)
            try
            {
                var (lines, summary) = PortPeopleAi(ai, ds3Think, PeopleThinks(ds3Archives));
                mapLines.AddRange(lines);
                notes.Add(summary);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"people AI: not ported ({Describe(ex)}); DS3's people keep their stand-in's AI");
            }

        // The test set (RULE 4): one character built stage by stage, only in the F1 spawn list, never placed in a map.
        var testLines = new List<string>();
        foreach (var test in TestPlans(plans.Where(p => portedModels.Contains($"c{p.NewChr:D4}")).ToList(), c => erArchives.Contains($"/chr/c{c:D4}.chrbnd.dcx")))
        {
            string label = $"TEST {(int)test.Stage} {test.Ds3.Name}: {StageName(test.Stage)}";
            try
            {
                var files = BuildFiles(ctx, erArchives, ds3Archives, test);
                int row = test.NewChr * 10000;
                if (test.Ds3.NpcParams.Count == 0 || !usedRows.Add(row))
                    continue;
                foreach (var (path, bytes) in files.Outputs)
                {
                    var full = ctx.ModPath(ModParts(path));
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    File.WriteAllBytes(full, bytes);
                    written.Add(full);
                }
                result.Materials.AddRange(files.Materials);
                result.Params.Add((test, new Dictionary<int, int> { [test.Ds3.NpcParams.Min] = row }));
                testLines.Add(SpawnList.Line("DS3", $"c{test.NewChr:D4}", row, test.Template.ThinkParam, false, label, true));
                result.Lines.Add(Line(test.Ds3, test, $"test {(int)test.Stage}", $"{StageName(test.Stage)}; {files.Note}"));
                result.Tests++;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"{label}: not built ({Describe(ex)})");
            }
        }
        if (result.Tests > 0)
            Console.WriteLine($"enemies: test set: {result.Tests} staged builds at the top of the F1 spawn list (TEST 1-5), for pinning a fault to one port step");

        if (ai is not null)
            try
            {
                foreach (var (path, bytes) in ai.Finish())
                {
                    var full = ctx.ModPath(ModParts(path));
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    File.WriteAllBytes(full, bytes);
                    written.Add(full);
                }
                result.AiSpEffects = ai.SpEffectIds;
                result.Scripts = ai;
                File.WriteAllLines(ctx.WorkPath("reports", AiPort.ReportFile), ai.ReportLines());
                Console.WriteLine($"enemies: {ai.Summary} (report: Work\\reports\\{AiPort.ReportFile})");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Without the scripts the new think rows would name goals that don't exist: the templates' AI stays.
                notes.Add($"enemy AI: scripts not written ({Describe(ex)}); the templates' AI stays");
                result.Ai.Clear();
                mapLines.RemoveAll(l => l.StartsWith("think\t", StringComparison.Ordinal) || l.StartsWith(EnemyPort.ChrMap.PersonKind + "\t", StringComparison.Ordinal));
                mapLines = mapLines.Select(l => RestoreThink(l, plans)).ToList();
            }
        // Characters DS3 never draws: the maps must not put a visible Elden Ring enemy there (EnemyPort.ChrMap.Unseen).
        mapLines.AddRange(unseen.Select(u => string.Join('\t', "unseen", $"c{u.Chr:D4}", "", "", "", u.Name.Replace('\t', ' '))));
        File.WriteAllLines(ctx.ModPath(EnemyPort.ChrMap.FileName), mapLines);
        WriteSpawnList(ctx, mapLines, catalog, plans.Where(p => p.Ds3.Boss).Select(p => $"c{p.Ds3.Chr:D4}").ToHashSet(), portedModels, testLines);
        try
        {
            (var marks, result.MarkPictures, var line) = GroundMarks.WritePictures(ctx, erArchives, ds3Archives);
            if (marks is not null)
                written.Add(marks);
            notes.Add(line);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"marks on the ground: pictures FAILED ({Describe(ex)})"); }
        if (fx is not null)
        {
            written.AddRange(fx.Written);
            try { fx.WriteReport(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { notes.Add($"enemy effects report not written ({ex.Message})"); }
        }
        // Sorted: the characters add their files as they finish, so the list's order changed from build to build.
        File.WriteAllLines(ctx.ModPath(ManifestFile), written.Select(w => Path.GetRelativePath(ctx.ModPath(), w)).Order(StringComparer.Ordinal));
        WriteReport(ctx, result);
        Console.WriteLine($"enemies: {result.Summary} (report: Work\\reports\\{ReportFile})");
        if (result.Problem is { } problem)
            Console.WriteLine($"enemies: FAIL: {problem}");
        foreach (var note in notes.Take(10))
            Console.WriteLine($"enemies: note: {note}");
        return result;
    }

    /// <summary>
    /// Step 2 (port-maps, once port-weapons has written regulation.bin): the param rows and the materials. A failure
    /// here leaves the files but takes the characters back out of darksign_chr_map.tsv... it can't, the maps are
    /// already placed; so rows are added even when a part fails, and the report says what didn't.
    /// </summary>
    /// <param name="people">The placed DS3 people: their rows are written along, with the enemies' effects and drops.</param>
    public static string ApplyParams(PorterContext ctx, GameArchives erArchives, Result result, Maps.QuietStandIns? people = null)
    {
        if (result.Params.Count == 0)
            return "enemies: nothing to add";
        var regulation = ActionButtons.LoadRegulation(ctx);
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3);
        // With the effect port, DS3's SpEffects and projectiles are ported along with the attacks (ChrEffects).
        var fx = result.Effects;
        if (fx is not null)
            (fx.AiSpEffectIds, fx.ScriptBehaviorIds) = (result.AiSpEffects.ToHashSet(), result.ScriptBehaviors);
        var attacks = fx?.Attacks(regulation, ds3, result.Notes) ?? new AttackParamPort(regulation, ds3, "BehaviorParam", "AtkParam_Npc");
        int rows = 0, failed = 0;
        // DS3's drops for every ported row (one port for all of them: rows that share DS3 lots share the new ones).
        var drops = DropPort.Create(ctx, regulation, ds3, result.ItemNames, result.Notes);
        TemplateEffects? templateFx = null;
        try { templateFx = new TemplateEffects(regulation.Get("NpcParam")!, regulation.Get("SpEffectParam")); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { result.Notes.Add($"template effects: kept ({Describe(ex)})"); }
        Ds3FieldsCopied = TemplateFieldsCleared = RowsWithDs3Fields = Ds3TeamsCopied = CoopScalingSet = PhantomRows = DetailRows = KnockbackRows = 0;
        PARAM? ds3Phantoms = null;
        result.Notes.Add(GroundMarks.AddRows(regulation.Get(GroundMarks.ParamName), ds3.Get(GroundMarks.ParamName), result.MarkPictures));
        result.Notes.Add(ChrDetail.AddRows(regulation.Get(ChrDetail.ParamName), ds3.Get(ChrDetail.Ds3ParamName)));
        var knockback = ChrKnockback.Match(regulation.Get(ChrKnockback.ParamName), ds3.Get(ChrKnockback.ParamName));
        result.Notes.Add(ChrKnockback.Report(regulation.Get(ChrKnockback.ParamName), ds3.Get(ChrKnockback.ParamName), knockback));
        try
        {
            ds3Phantoms = ChrPhantoms.Share(regulation, ds3);
            result.Notes.Add(ds3Phantoms is null ? $"phantom colours: no {ChrPhantoms.ParamName} in one of the games; phantoms draw as ordinary characters"
                : $"phantom colours: DS3's {ds3Phantoms.Rows.Count} {ChrPhantoms.ParamName} rows at {ChrPhantoms.RowBase:N0} + DS3's row");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ds3Phantoms = null;
            result.Notes.Add($"phantom colours: FAILED ({Describe(ex)}); phantoms draw as ordinary characters");
        }
        foreach (var (plan, npcRows) in result.Params)
        {
            try
            {
                rows += PortParams(regulation, ds3, attacks, plan, npcRows, result.Notes, drops, fx, templateFx, ds3Phantoms, knockback);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failed++;
                result.Notes.Add($"c{plan.Ds3.Chr:D4} {plan.Ds3.Name}: params failed ({Describe(ex)})");
            }
        }
        string peopleLine = "";
        if (people is { HasRows: true })
            try { peopleLine = "\n  " + people.WriteParams(regulation, ds3, drops); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { result.Notes.Add($"people: DS3's values not written ({Describe(ex)}); the stand-in step tries again without DS3's drops"); }
        if (regulation.Get("LockCamParam") is { } erCams && ds3.Get("LockCamParam") is { } ds3Cams)
            try
            {
                int cams = LockCams.Port(erCams, ds3Cams);
                Maps.Ds3Ids.WriteTable(ctx, LockCams.TableFile, "LockCamParam", ds3Cams.Rows.Where(r => r.ID > 0).Select(r => ((long)r.ID, (long)LockCams.Id(r.ID))));
                result.Notes.Add($"lock-on cameras: {cams} DS3 LockCamParam rows at {LockCams.Base:N0} + the DS3 row");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { result.Notes.Add($"lock-on cameras: not ported ({Describe(ex)}); bosses keep their templates' cameras"); }
        if (result.ScriptBehaviors.Count > 0)
        {
            var moved = result.ScriptBehaviors.Select(b => (Ds3: (long)b, Er: (long)attacks.PortScriptRow(b))).Where(t => t.Er > 0).ToList();
            Maps.Ds3Ids.WriteTable(ctx, Maps.Ds3Ids.ScriptBehaviorsFile, "BehaviorParam", moved);
            result.Notes.Add($"script behaviours: {moved.Count} of the {result.ScriptBehaviors.Count} behaviour rows the DS3 scripts fire ported (BehaviorParam {AttackParamPort.ScriptRowBase:N0} + the DS3 row)");
        }
        // Backstabs, ripostes and grabs: ThrowParam rows under the new character IDs (ThrowRows).
        if (regulation.Get("ThrowParam") is { } erThrow && ds3.Get("ThrowParam") is { } ds3Throw)
            try
            {
                var throws = ThrowRows.Port(erThrow, ds3Throw,
                    result.Params.Where(p => p.Plan.Method != Method.Stats && p.Plan.NewChr > 0).Select(p => (p.Plan.TemplateChr, p.Plan.NewChr, p.Plan.Ds3.Chr)));
                result.Notes.Add($"throws: {throws.Criticals} rows for DS3's backstabs and critical hits, {throws.Ds3Grabs} DS3 grabs and {throws.Copied} of the templates' for {throws.Characters} ported characters (ThrowParam {ThrowRows.Base:N0}+); {throws.Unhurt} can't be backstabbed or riposted, as in DS3");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { result.Notes.Add($"throws: not ported ({Describe(ex)}); ported enemies can't be backstabbed, riposted or grab"); }
        int friendly = MakePeopleFriendly(regulation.Get("NpcParam")!, result.Params);
        if (friendly > 0)
            result.Notes.Add($"people: {friendly} NpcParam rows of DS3's people with a body of their own put on Elden Ring's friendly team ({FriendlyTeam(regulation.Get("NpcParam")!)})");
        int thinkRows = 0;
        if (result.Ai.Count > 0 && regulation.Get("NpcThinkParam") is { } erThink)
        {
            var ds3Think = ds3.Get("NpcThinkParam");
            foreach (var (plan, ai) in result.Ai)
            {
                try { thinkRows += AiPort.ApplyParams(erThink, ds3Think, plan.Template.ThinkParam, ai, result.Notes); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { result.Notes.Add($"c{plan.Ds3.Chr:D4} {plan.Ds3.Name}: NpcThinkParam rows failed ({Describe(ex)})"); }
            }
            // A placed character whose NpcThinkParam row is missing has no AI at all: every row the maps name exists.
            thinkRows += EnsureNpcRows(erThink, result.Ai.SelectMany(a => a.Ai.Rows.Select(r => (a.Plan.Template.ThinkParam, r.ErThink))));
        }
        int fallback = EnsureNpcRows(regulation.Get("NpcParam")!,
            result.Params.SelectMany(p => p.NpcRows.Values.Select(row => (p.Plan.Template.NpcParam, row))));
        if (fallback > 0)
            result.Notes.Add($"{fallback} NpcParam rows added as plain copies of their template's (their params step failed)");
        string dropSummary = "";
        if (drops is not null)
        {
            if (result.ScriptLots.Count > 0)
                try { dropSummary = "\n  " + drops.PortScriptLots(ctx, result.ScriptLots); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { dropSummary = $"\n  script item lots: FAILED ({Describe(ex)}); the scripts' awards give nothing"; }
            dropSummary += "\n  " + drops.Finish(ctx);
            result.Notes.AddRange(drops.Notes);
        }
        if (templateFx is not null)
            try { File.WriteAllLines(ctx.WorkPath("reports", TemplateEffects.ReportFile), templateFx.ReportLines()); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { result.Notes.Add($"template effects report not written ({ex.Message})"); }
        regulation.Save(ctx.ModPath("regulation.bin"));
        string effects = "";
        if (fx is not null)
            try { effects = "; " + fx.Finish(result.Notes); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { result.Notes.Add($"enemy effects: {Describe(ex)}"); }
        try
        {
            if (result.Materials.Count > 0)
                ChrMaterial.Write(ctx, erArchives, result.Materials);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            result.Notes.Add($"materials: failed ({ex.Message}); ported models may render untextured");
        }
        WriteReport(ctx, result);
        return $"enemies: {rows + fallback} NpcParam rows ({fallback} plain template copies; {RowsWithDs3Fields} with DS3's own values in " +
               $"{Ds3FieldsCopied} shared fields and {TemplateFieldsCleared} template-only fields cleared, {Ds3TeamsCopied} on DS3's own team, {PhantomRows} with DS3's phantom colours, {DetailRows} with DS3's detail distances, {KnockbackRows} with DS3's knockback, {CoopScalingSet} given DS3's kind of co-op scaling), {thinkRows} NpcThinkParam rows (DS3 AI), {attacks.Summary}" +
               $"{(failed > 0 ? $", {failed} characters' params failed (first: {result.Notes.FirstOrDefault(n => n.Contains("params failed")) ?? ""})" : "")}" +
               $"{(result.Notes.FirstOrDefault(n => n.Contains("attacks not ported")) is { } a ? $"; {a}" : "")}" + effects + dropSummary + peopleLine;
    }

    /// <summary>The F1 menu's spawn list; a failure only costs the menu its list (it falls back to a built-in one).</summary>
    private static void WriteSpawnList(PorterContext ctx, IEnumerable<string> mapLines, IEnumerable<EnemyPort.ErEnemy> catalog, ISet<string> ds3Bosses,
        ISet<string> portedModels, IEnumerable<string>? testLines = null)
    {
        try
        {
            SpawnList.Write(ctx, mapLines, catalog, ds3Bosses, portedModels, testLines);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"enemies: F1 spawn list not written ({ex.Message})");
        }
    }

    /// <summary>
    /// port-enemies: the enemy port on its own (port-maps runs it too), then a read-back of what the game will look up:
    /// every NpcParam row darksign_chr_map.tsv names must be in the mod's regulation.bin, and every new model must
    /// have its chrbnd, anibnd and behbnd with a TAE and animations. Run it with --root on a scratch folder to try a
    /// porter build without touching the real mod. Returns 1 when a check fails.
    /// </summary>
    public static int Run(PorterContext ctx)
    {
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        var result = Build(ctx, er, ds3);
        Console.WriteLine(ApplyParams(ctx, er, result));
        if (result.Scripts is { } scripts)
            Console.WriteLine(MapEvents.EnemyFlags(ctx, scripts, MapSlots.All.Where(s => !s.Probe).ToList()));
        Console.WriteLine(EnemyParity.Run(ctx, ds3, er, result.Askable));
        var check = CheckOutputs(ctx, model => er.Contains($"/chr/{model}.chrbnd.dcx"));
        foreach (var line in check)
            Console.WriteLine(line);
        foreach (var note in result.Notes.Where(n => n.Contains("failed") || n.Contains("not ported")).Take(15))
            Console.WriteLine($"enemies: note: {note}");
        return check.Any(l => l.StartsWith("FAIL", StringComparison.Ordinal)) ? 1 : 0;
    }

    /// <summary>The read-back of port-enemies (and of validate tools): missing rows and incomplete models are FAIL lines.</summary>
    /// <param name="gameHas">Whether Elden Ring itself has a model (those are bodies the port borrows, not models it made).</param>
    public static List<string> CheckOutputs(PorterContext ctx, Func<string, bool> gameHas)
    {
        var lines = new List<string>();
        var mapPath = ctx.ModPath(EnemyPort.ChrMap.FileName);
        if (!File.Exists(mapPath))
            return ["check: no darksign_chr_map.tsv (enemy port off or failed)"];
        var rows = File.ReadLines(mapPath).Where(l => !l.StartsWith('#')).Select(l => l.Split('\t')).Where(p => p.Length >= 5).ToList();
        var npc = ActionButtons.LoadRegulation(ctx).Get("NpcParam")!;
        var missing = rows.Where(p => int.TryParse(p[3], out var id) && npc[id] is null).Select(p => $"{p[3]} ({p[^1]})").Distinct().ToList();
        lines.Add(missing.Count == 0
            ? $"check: ok   all {rows.Select(p => p[3]).Distinct().Count()} NpcParam rows the maps and spawn list use are in regulation.bin"
            : $"FAIL check: {missing.Count} NpcParam rows missing from regulation.bin (the game crashes loading them): {string.Join(", ", missing.Take(8))}");
        // A row that refers to another character's animations or textures plays that character's vanilla clips (OwnResources).
        var borrowing = rows.Where(p => int.TryParse(p[3], out var id) && ChrId(p[2]) is >= FirstNewChr and <= LastNewChr && !gameHas(p[2])
                                        && npc[id] is { } r && ResourceSwapFields.Any(f => Cell(r, f) is { Value: not null and not byte[] } c && Convert.ToInt64(c.Value) != -1))
            .Select(p => $"{p[3]} ({p[2]})").Distinct().ToList();
        lines.Add(borrowing.Count == 0
            ? "check: ok   no ported model's NpcParam row refers to another character's animations, model or textures"
            : $"FAIL check: {borrowing.Count} ported NpcParam rows refer to another character's animations, model or textures ({string.Join(", ", ResourceSwapFields)}): {string.Join(", ", borrowing.Take(8))}");
        int bad = 0;
        foreach (var model in rows.Select(p => p[2]).Where(m => ChrId(m) is >= FirstNewChr and <= LastNewChr && !gameHas(m)).Distinct())
        {
            var problems = new List<string>();
            foreach (var kind in new[] { "chrbnd", "anibnd", "behbnd" })
                if (!File.Exists(ctx.ModPath("chr", $"{model}.{kind}.dcx")))
                    problems.Add($"no {kind}");
            var anibnd = ctx.ModPath("chr", $"{model}.anibnd.dcx");
            if (File.Exists(anibnd))
            {
                var files = Directory.GetFiles(Path.GetDirectoryName(anibnd)!, $"{model}*.anibnd.dcx")
                    .SelectMany(f => BND4.Read(DCX.Decompress(File.ReadAllBytes(f))).Files).ToList();
                if (!files.Any(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
                    problems.Add("no TAE");
                if (!files.Any(f => AnimLeaf().IsMatch(ItemText.Leaf(f.Name))))
                    problems.Add("no animations");
            }
            var behbnd = ctx.ModPath("chr", $"{model}.behbnd.dcx");
            if (File.Exists(behbnd))
            {
                // The game resolves the project's Characters\cXXXX.hkx and Behaviors\cXXXX.hkx by name: a template's ID
                // left inside means a crash at spawn.
                var foreign = BND4.Read(DCX.Decompress(File.ReadAllBytes(behbnd))).Files
                    .Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(f => Regex.Matches(System.Text.Encoding.Latin1.GetString(f.Bytes), @"(?:Characters|Behaviors)\\(c\d{4})\.hkx", RegexOptions.IgnoreCase)
                        .Select(m => m.Groups[1].Value.ToLowerInvariant()))
                    .Where(id => id != model.ToLowerInvariant()).Distinct().ToList();
                if (foreign.Count > 0)
                    problems.Add($"behbnd still names {string.Join(", ", foreign)} inside");
            }
            if (problems.Count > 0 && bad++ < 8)
                lines.Add($"FAIL check: {model}: {string.Join(", ", problems)}");
        }
        if (bad == 0)
            lines.Add("check: ok   every new model has its chrbnd, anibnd (TAE and animations) and behbnd, named its own inside");
        else if (bad > 8)
            lines.Add($"FAIL check: {bad} new models incomplete in all");
        return lines;
    }

    private static void WriteReport(PorterContext ctx, Result result)
    {
        var report = new List<string> { "DS3 chr\tname\tboss\ttemplate\ttemplate name\tbone match\tnew chr\tmethod\tnotes" };
        report.AddRange(result.Lines);
        report.AddRange(result.Notes.Select(n => "# " + n));
        File.WriteAllLines(ctx.WorkPath("reports", ReportFile), report);
    }

    /// <summary>New NpcParam row IDs for a character: its new character ID * 10000 and up, one per DS3 row placed with it.</summary>
    public static Dictionary<int, int> NpcRowIds(Plan plan, HashSet<int> used)
    {
        var rows = new Dictionary<int, int>();
        int baseId = plan.NewChr * 10000, next = baseId;
        foreach (var ds3Id in plan.Ds3.NpcParams)
        {
            while (used.Contains(next) && next < baseId + 9999)
                next++;
            if (used.Contains(next))
                break;
            used.Add(next);
            rows[ds3Id] = next++;
        }
        return rows;
    }

    private static string Line(Ds3Chr ds3, Plan? plan, string what, string note) => string.Join('\t',
        $"c{ds3.Chr:D4}", ds3.Name.Replace('\t', ' '), ds3.Boss ? 1 : 0, plan?.Template.Model ?? "", plan?.Template.Name.Replace('\t', ' ') ?? "",
        plan is null ? "" : plan.BoneMatch.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
        plan is null || plan.Method == Method.Stats ? "" : $"c{plan.NewChr:D4}", what, note.Replace('\t', ' '));

    /// <summary>Deletes what the last enemy port wrote (its manifest), so a method change or a smaller port leaves nothing behind.</summary>
    public static void CleanOutputs(PorterContext ctx)
    {
        var manifest = ctx.ModPath(ManifestFile);
        if (File.Exists(manifest))
            foreach (var rel in File.ReadAllLines(manifest).Where(l => l.Length > 0))
            {
                var full = Path.GetFullPath(Path.Combine(ctx.ModPath(), rel));
                if (full.StartsWith(Path.GetFullPath(ctx.ModPath()), StringComparison.OrdinalIgnoreCase) && File.Exists(full)
                    && !full.EndsWith("regulation.bin", StringComparison.OrdinalIgnoreCase))
                    File.Delete(full);
            }
        foreach (var file in new[] { manifest, ctx.ModPath(EnemyPort.ChrMap.FileName), ctx.ModPath(SpawnList.FileName) })
            if (File.Exists(file))
                File.Delete(file);
    }

    private static string[] ModParts(string archivePath) => archivePath.TrimStart('/').Split('/');

    // ---- DS3 side ----

    /// <summary>Every enemy character (not c0000 humans, not talkers unless they are a boss) placed in DS3's single-player maps.</summary>
    /// <summary>
    /// The NpcThinkParam rows of DS3's people (c0000 humans) placed in the ported maps, and the ones the maps' scripts switch them
    /// to (<see cref="EnemyPort.StyleChanges"/>). Their bodies are Elden Ring
    /// people's (<see cref="EnemyPort.People"/>), so the character port above never sees them (c0000 has no character ID).
    /// </summary>
    public static SortedSet<int> PeopleThinks(GameArchives ds3)
    {
        var thinks = new SortedSet<int>();
        foreach (var (id, _) in MapSlots.Ds3Maps)
        {
            var path = MapPorter.MsbPath(MapId.Parse(id));
            if (!ds3.Contains(path))
                continue;
            MSB3 msb;
            try { msb = MSB3.Read(ds3.Read(path)); }
            catch (Exception) { continue; }
            var people = msb.Parts.Enemies.Where(e => EnemyPort.People.IsHuman(e.ModelName) && e.ThinkParamID > 0).ToList();
            thinks.UnionWith(people.Select(e => e.ThinkParamID));
            try
            {
                var styles = EnemyPort.StyleChanges(MapPorter.Ds3Scripts(ds3, MapId.Parse(id)));
                thinks.UnionWith(people.Where(e => e.EntityID > 0).SelectMany(e => styles[e.EntityID]));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Console.WriteLine($"FAIL people AI: {id}'s scripts can't be read ({ex.GetType().Name}: {ex.Message}); people they give another fighting style keep the first");
            }
        }
        return thinks;
    }

    /// <summary>
    /// DS3's battle goal and logic for each of DS3's people's think rows (<see cref="PeopleThinks"/>), ported like a
    /// character's (<see cref="AiPort.PortBattle"/>, <see cref="AiPort.PortLogic"/>), as chr map lines
    /// (<see cref="EnemyPort.ChrMap.PersonKind"/>, DS3 think, Elden Ring battle goal, Elden Ring logic; empty: the
    /// stand-in's stays) the maps put on the people's think copies (<see cref="Maps.QuietStandIns.PersonGoals"/>).
    /// <para>Up to 2026-12-04 a person's think copy kept its Elden Ring stand-in's goal scripts: Halflight (DS3 goal
    /// 21800, GOAL_NPC_Yellow_Substitute) fought with Inquisitor Ghiza's AI, which never picks his items (the Ritual and
    /// Divine Spear Fragments, <see cref="Maps.PeopleArmour.ItemSlots"/>), so he cast no spears. DS3's people scripts
    /// press NPC_ATK_* inputs, which Elden Ring's people scripts name the same (aicommon of both games: the same names,
    /// a few with other numbers; a ported script reads Elden Ring's), on the stand-in's player-like body.</para>
    /// </summary>
    public static (List<string> Lines, string Summary) PortPeopleAi(AiPort ai, PARAM ds3Think, IEnumerable<int> thinks)
    {
        var lines = new List<string>();
        int rows = 0, kept = 0;
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var id in thinks)
        {
            if (ds3Think[id] is not { } row)
                continue;
            rows++;
            ai.PersonThink(id, QuietStandIns.PersonRowBase + id);
            int battle = AiPort.IntCell(row, "battleGoalId"), logic = AiPort.IntCell(row, "logicId");
            var (erBattle, battleNote) = battle > 0 ? ai.PortBattle(battle) : (null, "");
            var (erLogic, logicNote) = logic > 0 ? ai.PortLogic(logic) : (null, "");
            if (battle > 0 && erBattle is null)
                reasons[battleNote] = reasons.GetValueOrDefault(battleNote) + 1;
            if (logic > 0 && erLogic is null)
                reasons[logicNote] = reasons.GetValueOrDefault(logicNote) + 1;
            if (erBattle is null && erLogic is null)
            {
                kept++;
                continue;
            }
            lines.Add(string.Join('\t', EnemyPort.ChrMap.PersonKind, id, erBattle?.ToString() ?? "", erLogic?.ToString() ?? "", (row.Name ?? "").Replace('\t', ' ')));
        }
        var summary = $"people AI: {lines.Count} of {rows} DS3 people's think rows run DS3's goal scripts, {kept} keep their stand-in's"
                      + (reasons.Count > 0 ? $" ({string.Join("; ", reasons.Take(8).Select(r => $"{r.Key} x{r.Value}"))})" : "");
        return (lines, summary);
    }

    public static List<Ds3Chr> Ds3Characters(GameArchives ds3, PARAM? ds3Npc)
    {
        var byChr = new SortedDictionary<int, Ds3Chr>();
        var hostile = new HashSet<(int Chr, int Npc)>();
        foreach (var (id, _) in MapSlots.Ds3Maps)
        {
            var mapId = MapId.Parse(id);
            var path = MapPorter.MsbPath(mapId);
            if (!ds3.Contains(path))
                continue;
            MSB3 msb;
            try { msb = MSB3.Read(ds3.Read(path)); }
            catch (Exception) { continue; }
            var scripts = new List<EMEVD>();
            foreach (var script in new[] { MapEvents.ScriptPath(mapId), MapEvents.CommonFunc })
                if (ds3.Contains(script))
                    try { scripts.Add(EMEVD.Read(ds3.Read(script))); } catch (Exception) { }
            var bosses = EnemyPort.BossEncounter(msb, EnemyPort.BossEntities(scripts, ds3Layout: true));
            foreach (var e in msb.Parts.Enemies)
            {
                int chr = ChrId(e.ModelName);
                if (chr <= 0 || e.NPCParamID <= 0)
                    continue;
                var name = ds3Npc?[e.NPCParamID]?.Name is { Length: > 0 } n ? n : $"c{chr:D4}";
                // Talkers are people, except bosses who speak (Friede, Ariandel): see EnemyPort.BossEncounter. A person
                // with a body of their own (Fire Keeper c1400, Andre c3190...) is ported like any character, on the
                // friendly team; up to 1.0.47x they were skipped here, so the maps had nobody to place and left them out.
                // DS3's invisible logic characters (talk dummy c1000, patrol leader c0100) have nothing to port.
                bool person = e.TalkID > 0 && !bosses.Contains(e.EntityID);
                if (person && EnemyPort.People.IsLogic(e.ModelName, name))
                    continue;
                if (!byChr.TryGetValue(chr, out var known))
                    byChr[chr] = known = new Ds3Chr(chr, name, false, [], [], Ds3Chr.IsDummyName(name) ? 0 : e.NPCParamID);
                else if (!Ds3Chr.IsDummyName(name) && (known.Default == 0 || e.NPCParamID < known.Default))
                    byChr[chr] = known = known with { Name = name, Default = e.NPCParamID };
                known.NpcParams.Add(e.NPCParamID);
                known.Thinks.Add(e.ThinkParamID);
                // A row DS3 also places as an enemy somewhere stays an enemy's (hostile wins: nothing friendly should hit).
                if (person && !hostile.Contains((chr, e.NPCParamID)))
                    known.People!.Add(e.NPCParamID);
                else if (!person && hostile.Add((chr, e.NPCParamID)))
                    known.People?.Remove(e.NPCParamID);
                if (bosses.Contains(e.EntityID) && !known.Boss)
                    byChr[chr] = known with { Boss = true };
            }
        }
        return byChr.Values.ToList();
    }

    /// <summary>The bone (node) names of a character's model, or null when it has no readable model.</summary>
    /// <param name="undrawn">Also those of a model with nothing to draw.</param>
    public static IReadOnlyList<string>? FlverBones(GameArchives archives, int chr, bool undrawn = false)
    {
        var path = $"/chr/c{chr:D4}.chrbnd.dcx";
        if (chr <= 0 || !archives.Contains(path))
            return null;
        try
        {
            var bnd = BND4.Read(archives.Read(path));
            var file = bnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes));
            if (file is null)
                return null;
            var flver = FLVER2.Read(file.Bytes);
            // A model with nothing to draw (an invisible dummy, or c0000, whose body comes from equipment) can't carry or
            // be replaced by another model: treated as having no model.
            if (!undrawn && !HasBody(flver))
                return null;
            return flver.Nodes.Select(n => n.Name ?? "").ToList();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// An Elden Ring character's shape: the animation skeleton of the character whose files it plays with (itself, or
    /// its base: c3061 -> c3060); its model's bones when it has no skeleton file. Null when it has no model to wear.
    /// </summary>
    public static Shape? ErShapeOf(GameArchives er, int chr)
    {
        if (FlverBones(er, chr) is not { } model)
            return null;
        foreach (var candidate in new[] { chr, chr / 10 * 10, chr / 100 * 100 }.Distinct())
        {
            var path = $"/chr/c{candidate:D4}.anibnd.dcx";
            if (candidate <= 0 || !er.Contains(path))
                continue;
            try
            {
                var bnd = BND4.Read(er.Read(path));
                if (bnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase)) is not { } file)
                    continue;
                lock (AnimPort.HavokLock)
                {
                    var s = AnimPort.ReadErSkeleton(file.Bytes, Compendium(bnd));
                    var (size, head) = RestSize(s.Names, s.Parents, s.ReferencePose.Select(t =>
                        (new Vector3(t.m_translation.X, t.m_translation.Y, t.m_translation.Z), t.m_rotation)).ToList());
                    return new Shape(s.Names, s.Parents, size, head);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
            }
        }
        return new Shape(model, []);
    }

    /// <summary>A DS3 character's shape: its animation skeleton (its own or its base's); its model's bones without one; null without a model.</summary>
    public static Shape? Ds3ShapeOf(GameArchives ds3, int chr)
    {
        bool unseen = false;
        if (FlverBones(ds3, chr) is not { } model)
        {
            // Nothing to draw: a helper that fights unseen has moves of its own, a dummy hasn't (UnseenHelpers).
            if (!UnseenHelpers.Is(ds3, chr) || FlverBones(ds3, chr, undrawn: true) is not { } bones)
                return null;
            (model, unseen) = (bones, true);
        }
        try
        {
            Shape? found = null;
            int moves = 0;
            foreach (int source in new[] { chr, chr / 10 * 10 }.Distinct())
                foreach (var entry in ds3.Entries.Where(e => e.Path is { } p && Regex.IsMatch(ItemText.Leaf(p), $@"^c{source:D4}(_.*)?\.anibnd\.dcx$", RegexOptions.IgnoreCase))
                             .OrderBy(e => e.Path, StringComparer.Ordinal))
                {
                    var files = BND4.Read(ds3.Read(entry.Path!)).Files;
                    moves += files.Count(f => IsMoveFile(ItemText.Leaf(f.Name)));
                    if (found is null && files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase)) is { } file)
                    {
                        var s = AnimPort.ReadDs3Skeleton(file.Bytes);
                        var (size, head) = RestSize(s.Names, s.Parents, s.ReferencePose.Select(t => (t.Translation, t.Rotation)).ToList());
                        found = new Shape(s.Names, s.Parents, size, head);
                    }
                }
            if (found is not null)
                return found with { Moves = moves, Unseen = unseen };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
        }
        return new Shape(model, []) { Unseen = unseen };
    }

    /// <summary>A skeleton's size in its rest pose (see <see cref="Shape"/>): the box diagonal and the head height.</summary>
    public static (float Size, float Head) RestSize(IReadOnlyList<string> names, IReadOnlyList<short> parents, IReadOnlyList<(Vector3 T, Quaternion R)> local)
    {
        if (local.Count == 0)
            return (0, 0);
        var pos = new Vector3[local.Count];
        var rot = new Quaternion[local.Count];
        for (int i = 0; i < local.Count; i++)
        {
            int p = i < parents.Count ? parents[i] : -1;
            bool top = p < 0 || p >= i;
            pos[i] = top ? local[i].T : pos[p] + Vector3.Transform(local[i].T, rot[p]);
            rot[i] = top ? local[i].R : rot[p] * local[i].R;
        }
        float Spread(Func<Vector3, float> axis)
        {
            var v = pos.Select(axis).OrderBy(x => x).ToArray();
            return v[(int)(0.9 * (v.Length - 1))] - v[(int)(0.1 * (v.Length - 1))];
        }
        int head = Enumerable.Range(0, Math.Min(names.Count, pos.Length)).FirstOrDefault(i => names[i].Equals("Head", StringComparison.OrdinalIgnoreCase), -1);
        return (new Vector3(Spread(v => v.X), Spread(v => v.Y), Spread(v => v.Z)).Length(), head >= 0 ? Math.Max(0, pos[head].Y) : 0);
    }

    /// <summary>
    /// The character whose files a new character is built from: the template itself when its anibnd has a TAE and
    /// animations, else its base (c3061 -> c3060), else -1. <paramref name="animations"/> counts a character's.
    /// </summary>
    public static int FileChr(int chr, Func<int, int> animations)
    {
        foreach (var candidate in new[] { chr, chr / 10 * 10, chr / 100 * 100 }.Distinct())
            if (candidate > 0 && animations(candidate) > 0)
                return candidate;
        return -1;
    }

    /// <summary>Animations (hkx) in a character's anibnds when its main anibnd has a TAE; 0 otherwise.</summary>
    public static int AnimationCount(GameArchives er, int chr)
    {
        var main = $"/chr/c{chr:D4}.anibnd.dcx";
        if (!er.Contains(main))
            return 0;
        try
        {
            if (!BND4.Read(er.Read(main)).Files.Any(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
                return 0;
            return er.Entries.Where(e => e.Path is { } p && p.StartsWith($"/chr/c{chr:D4}", StringComparison.OrdinalIgnoreCase)
                                         && p.EndsWith(".anibnd.dcx", StringComparison.OrdinalIgnoreCase)
                                         && Regex.IsMatch(ItemText.Leaf(p), $@"^c{chr:D4}(_div\d+)?\.anibnd\.dcx$", RegexOptions.IgnoreCase))
                .Sum(e => BND4.Read(er.Read(e.Path!)).Files.Count(f => AnimLeaf().IsMatch(ItemText.Leaf(f.Name))));
        }
        catch (Exception)
        {
            return 0;
        }
    }

    public readonly record struct SkeletonMerge(int Shared, int Added, int Replaced, int Reparented = 0);

    /// <summary>
    /// Makes the template's animation skeleton carry DS3's whole skeleton. A bone both have, under the same parent,
    /// stays where it is in the template's list (the template's other animations, ragdoll and behaviour name bones by
    /// number) and takes DS3's rest position. Every other DS3 bone (weapons, skirts, hats, capes, a boss's second
    /// body) is added at the end under its DS3 parent: until 1.0.263 those had no bone to follow, so the meshes
    /// skinned to them stood still or stretched while the rest of the body moved, and the dummy points on them
    /// (weapon hit boxes) never left their rest place. A bone both have under different parents is moved under its
    /// DS3 parent where it is (it keeps its number, so nothing after it changes); only when that parent comes later in
    /// the list (parents must come first) the template's is renamed (name + "_er") and DS3's is added like a new one.
    /// Until 1.0.271 every such bone was set aside, and so was everything below it: one different parent near the
    /// root (the Lothric Knight on the beast skeleton) left 7 bones shared and 79 set aside.
    /// </summary>
    public static SkeletonMerge MergeSkeleton(hkaSkeleton skeleton, AnimPort.Ds3Skeleton ds3) => MergeSkeleton(skeleton, ds3, true);

    public static SkeletonMerge MergeSkeleton(hkaSkeleton skeleton, AnimPort.Ds3Skeleton ds3, bool addBones)
    {
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int b = 0; b < skeleton.m_bones.Count; b++)
            index.TryAdd(skeleton.m_bones[b].m_name ?? "", b);
        hkQsTransform Pose(int d) => new()
        {
            m_translation = new Vector4(ds3.ReferencePose[d].Translation, 0),
            m_rotation = ds3.ReferencePose[d].Rotation,
            m_scale = new Vector4(ds3.ReferencePose[d].Scale, 0),
        };
        bool hierarchy = addBones && ds3.Parents.Count == ds3.Names.Count;
        var target = new int[ds3.Names.Count];
        int shared = 0, added = 0, replaced = 0, reparented = 0;
        for (int d = 0; d < ds3.Names.Count && d < ds3.ReferencePose.Count; d++)
        {
            target[d] = -1;
            bool has = index.TryGetValue(ds3.Names[d], out var b) && b < skeleton.m_referencePose.Count;
            if (!hierarchy)
            {
                if (!has)
                    continue;
                skeleton.m_referencePose[b] = Pose(d);
                shared++;
                continue;
            }
            int ds3Parent = ds3.Parents[d];
            int parent = ds3Parent >= 0 && ds3Parent < d ? target[ds3Parent] : -1;
            if (ds3Parent >= 0 && parent < 0)
                continue; // its parent could not be placed (a malformed DS3 skeleton): left out
            if (has && skeleton.m_parentIndices[b] == parent)
            {
                skeleton.m_referencePose[b] = Pose(d);
                target[d] = b;
                shared++;
                continue;
            }
            if (has && parent < b)
            {
                skeleton.m_parentIndices[b] = (short)parent;
                skeleton.m_referencePose[b] = Pose(d);
                target[d] = b;
                reparented++;
                continue;
            }
            if (skeleton.m_bones.Count >= short.MaxValue)
                continue;
            if (has)
            {
                skeleton.m_bones[b].m_name += "_er";
                index.Remove(ds3.Names[d]);
                replaced++;
            }
            skeleton.m_bones.Add(new hkaBone { m_name = ds3.Names[d], m_lockTranslation = false });
            skeleton.m_parentIndices.Add((short)parent);
            skeleton.m_referencePose.Add(Pose(d));
            target[d] = skeleton.m_bones.Count - 1;
            index[ds3.Names[d]] = target[d];
            added++;
        }
        return new SkeletonMerge(shared, added, replaced, reparented);
    }

    /// <summary>The blocks of a thousand animation IDs looked in for a stand-in, in order: the move's own, then the one that plays alike.</summary>
    private static int[] MoveBands(int band) => band switch
    {
        1 => [1, 0],      // idle variants -> idle
        5 => [5, 6],      // steps <-> dodges
        6 => [6, 5],
        10 => [10, 11],   // deaths
        11 => [11, 10],
        _ => [band],
    };

    /// <summary>
    /// The DS3 move that plays where the template has move <paramref name="want"/> (section, ID): DS3's move of the same
    /// ID (in that section, else the base section); else the nearest DS3 move of the
    /// same block of a thousand (both games number enemy moves alike: 2xxx walking, 3xxx attacks, 5xxx/6xxx steps,
    /// 8xxx/9xxx being hit, 10xxx/11xxx dying), preferring the same last digit (the direction: 8031 -> 8021); else
    /// DS3's idle. A template animation left in place plays the template's bone lengths on the DS3 body: the Jailer
    /// backstepping as an Imp, with its legs pulled to an Imp's size (1.0.271). Null when DS3 has no moves.
    /// </summary>
    public static (int Section, int Id)? ChooseMove((int Section, int Id) want, IReadOnlySet<(int Section, int Id)> have)
    {
        if (have.Contains(want))
            return want;
        if (have.Contains((0, want.Id)))
            return (0, want.Id);
        var ids = have.Where(k => k.Section == 0).Select(k => k.Id).ToList();
        if (ids.Count == 0)
            return null;
        foreach (int band in MoveBands(want.Id / 1000))
        {
            int near = band * 1000 + want.Id % 1000;
            var inBand = ids.Where(x => x / 1000 == band).ToList();
            if (inBand.Count > 0)
                return (0, inBand.OrderBy(x => x % 10 == want.Id % 10 ? 0 : 1).ThenBy(x => Math.Abs(x - near)).ThenBy(x => x).First());
        }
        return (0, ids.Contains(0) ? 0 : ids.Min());
    }

    /// <summary>
    /// The template file holding each DS3 animation file: for every DS3 animation some template file was filled with,
    /// the file filled with DS3's move of that file's own ID (or its base) first, then the lowest key.
    /// </summary>
    public static Dictionary<(int Section, int Id), (int Section, int Id)> SameIdHolders(
        IReadOnlyDictionary<(int Section, int Id), (int Section, int Id)> chosen, Func<(int Section, int Id), (int Section, int Id)> hkxOf)
    {
        var holders = new Dictionary<(int, int), (int, int)>();
        foreach (var (fileKey, pick) in chosen.OrderBy(p => p.Value == p.Key || p.Value == (0, p.Key.Id) ? 0 : 1).ThenBy(p => p.Key))
            holders.TryAdd(hkxOf(pick), fileKey);
        return holders;
    }

    /// <summary>
    /// DS3's section fallback for a TAE entry. DS3 plays a section move it has no animation of as the base move
    /// (the Lothric Knight's a001 spear set falls back to a000 for every move it lacks; see <see cref="ChrVariants"/>),
    /// and its behaviour asks for event animations through selectors that list every section (c9997's
    /// Event20002_CMSG: a000, a001, a005). A template entry of a section DS3 has no move of, which borrows another
    /// move's file, played that other move: the Demon in Pain carries +1,000,000, and the template's 1020002 (a 3 s
    /// clip with 14 events, no SpEffect 15202) stood where DS3 plays its 22 s revival 20002, so the map script's
    /// revival never took (1.0.851). Returns the template file to borrow instead: the one holding DS3's move of the
    /// entry's own ID (that section's, else the base), when the entry's file holds another animation. Only within the
    /// entry's own TAE section or from section 0, where the borrowed ID reads the same in both games.
    /// </summary>
    public static (int Section, int Id)? SectionFallback((int Section, int Id) entry, int taeSection, (int Section, int Id) playing,
        Func<(int Section, int Id), (int Section, int Id)?> ds3Hkx, IReadOnlyDictionary<(int Section, int Id), (int Section, int Id)> holders)
    {
        var own = ds3Hkx(entry) ?? ds3Hkx((0, entry.Id));
        if (own is not { } hkx || hkx == playing || !holders.TryGetValue(hkx, out var holder))
            return null;
        return taeSection == 0 || holder.Section == taeSection ? holder : null;
    }

    /// <summary>A DS3 move: its TAE events and the animation file it plays (its own, or the one its TAE entry borrows).</summary>
    public sealed record Ds3Move(List<TAE.Event> Events, (int Section, int Id) Hkx);

    /// <summary>
    /// DS3's moves by (section, ID): every TAE entry whose animation file exists (following "plays another entry" and
    /// "borrows another entry's animation": the Jailer's idle, entry 0, plays file 20), and every animation file
    /// without an entry (no events).
    /// </summary>
    public static Dictionary<(int Section, int Id), Ds3Move> Ds3Moves(IEnumerable<(int Section, TAE Tae)> taes, IReadOnlySet<(int Section, int Id)> hkx)
    {
        var moves = new Dictionary<(int, int), Ds3Move>();
        foreach (var (section, tae) in taes)
        {
            var byId = tae.Animations.GroupBy(a => a.ID).ToDictionary(g => g.Key, g => g.First());
            foreach (var anim in tae.Animations)
            {
                var source = anim;
                for (int hop = 0; hop < 4 && source.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim imp
                                          && byId.TryGetValue(imp.ImportFromAnimID, out var other); hop++)
                    source = other;
                var file = source.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true } s
                    ? AnimKey(s.ImportHKXSourceAnimID, section)
                    : AnimKey(source.ID, section);
                // DS3's section fallback (see SectionFallback): a section entry whose section has no file of that ID
                // plays the base section's file with its own events. Sister Friede's phase-2 moves 1003015 and 1003039
                // have no a001 files; DS3 plays a000_003015/a000_003039 with 1003015's ice bullet (judge 800) and
                // 1003039's 71 events. Up to 1.0.973 such entries counted as no move, so the template's entries took
                // the phase-1 moves' events (3015's, 3039's) and the phase-2 ice attacks lost their ice (Devin, 8 Dec).
                if (!hkx.Contains(file) && file.Section != 0 && hkx.Contains((0, file.Id)))
                    file = (0, file.Id);
                if (hkx.Contains(file))
                    moves.TryAdd(AnimKey(anim.ID, section), new Ds3Move(source.Events, file));
            }
        }
        foreach (var file in hkx)
            moves.TryAdd(file, new Ds3Move([], file));
        return moves;
    }

    /// <summary>The animation file an Elden Ring TAE entry plays: its own, or the one it borrows; null when it plays another entry whole.</summary>
    public static (int Section, int Id)? ErHkx(TAE.Animation anim, int section) => anim.MiniHeader switch
    {
        TAE.Animation.AnimMiniHeader.ImportOtherAnim => null,
        TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true } s => AnimKey(s.ImportHKXSourceAnimID, section),
        _ => AnimKey(anim.ID, section),
    };

    /// <summary>
    /// DS3's ModelDispMask0-31 onto Elden Ring's modelDispMask0-31 (same meaning: mask N shows the meshes whose
    /// material name starts with "#NN#"). Returns how many were copied.
    /// </summary>
    public static int CopyDisplayMasks(PARAM.Row ds3Row, PARAM.Row erRow)
    {
        int copied = 0;
        for (int k = 0; k < 32; k++)
            if (Cell(ds3Row, $"ModelDispMask{k}") is { } from && Cell(erRow, $"modelDispMask{k}") is { } to)
            {
                Set(to, from.Value);
                copied++;
            }
        return copied;
    }

    /// <summary>The DS3 characters whose animations a DS3 character can play: itself, then its base (c2191 -> c2190).</summary>
    public static int[] Ds3AnimationSources(int chr)
    {
        var sources = new List<int> { chr, chr / 10 * 10 };
        if (AnimationDonors.TryGetValue(chr, out var donor))
            sources.AddRange([donor, donor / 10 * 10]);
        return sources.Distinct().ToArray();
    }

    /// <summary>
    /// The files of a DS3 character's animation binders. A variant (c2191) plays its base's animations (c2190): its own
    /// files first, then the base's.
    /// </summary>
    internal static List<BinderFile> Ds3AnimationFiles(GameArchives ds3, int chr) =>
        Ds3AnimationSources(chr).SelectMany(source => ds3.Entries
                .Where(e => e.Path is { } p && Regex.IsMatch(ItemText.Leaf(p), $@"^c{source:D4}(_.*)?\.anibnd\.dcx$", RegexOptions.IgnoreCase))
                .OrderBy(e => e.Path, StringComparer.Ordinal)
                .SelectMany(e => BND4.Read(ds3.Read(e.Path!)).Files))
            .ToList();

    /// <summary>The (section, ID) of a move file's name (<see cref="IsMoveFile"/>): a001_003000.hkx is (1, 3000).</summary>
    internal static (int Section, int Id) MoveKey(string leaf) =>
        AnimLeaf().Match(leaf) is { Success: true } m ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : default;

    /// <summary>
    /// DS3 characters with no animations of their own, and the character whose animations they play
    /// (<see cref="PickAnimationDonors"/>), set while the plans are made.
    /// </summary>
    public static readonly ConcurrentDictionary<int, int> AnimationDonors = new();

    /// <summary>An animation file that is a move: "a000_003000.hkx", not the "a999_999999.hkx" placeholder an empty DS3 binder holds.</summary>
    public static bool IsMoveFile(string leaf) => AnimLeaf().Match(leaf) is { Success: true } m && m.Groups[1].Value != "999";

    /// <summary>
    /// DS3 gives some characters a model of their own and no moves: their animation binder holds a skeleton and a
    /// placeholder clip, and they play another character's whole move set, the one with the very same skeleton. The
    /// Undead Clerics of the Cemetery of Ash (c1430), the Devout of the Deep and Sage's Prentices (c1440-c1446) have
    /// the Hollow Soldier's 104 bones (c1100: 323 animations), the Irithyll Dog (c2290) the Undead Dog's 54 (c2020).
    /// Up to 1.0.479 the port looked only in a character's own binders and its base's (c2191 -> c2190), found no DS3
    /// move for these seven, and left them every animation and move event of their Elden Ring template: the Giant
    /// Beast Skeleton's and the Large Stray's moves on DS3 bodies, with DS3's AI asking for attacks they didn't have.
    /// <para>The donor of a character without moves is the character with moves whose skeleton has the same bones
    /// under the same parents; between several, the one that stands as tall (the Large Hollow Soldier has the Hollow
    /// Soldier's bones), then the one with the most animations, then the lowest ID. None when no skeleton matches.</para>
    /// </summary>
    public static Dictionary<int, int> PickAnimationDonors(IReadOnlyDictionary<int, Shape> shapes)
    {
        static string Key(Shape s) => string.Join('|', s.Names.Select((n, i) => $"{n.ToLowerInvariant()}>{(i < s.Parents.Count ? s.Parents[i] : -2)}"));
        var withMoves = shapes.Where(p => p.Value.Moves > 0 && p.Value.Names.Count > 1).GroupBy(p => Key(p.Value)).ToDictionary(g => g.Key, g => g.ToList());
        var donors = new Dictionary<int, int>();
        foreach (var (chr, shape) in shapes.Where(p => p.Value.Moves == 0 && p.Value.Names.Count > 1).OrderBy(p => p.Key))
            if (withMoves.TryGetValue(Key(shape), out var same))
                donors[chr] = same.OrderByDescending(d => Math.Round(SizeMatch(d.Value, shape), 2)).ThenByDescending(d => d.Value.Moves).ThenBy(d => d.Key).First().Key;
        return donors;
    }

    /// <summary>Whether a model draws anything: meshes with faces, materials and a GX list to give them.</summary>
    public static bool HasBody(FLVER2 flver) =>
        flver.Materials.Count > 0 && flver.GXLists.Count > 0 && flver.Nodes.Count > 0
        && flver.Meshes.Any(m => m.Vertices.Count > 0 && m.FaceSets.Any(f => f.Indices.Count > 0));

    // ---- Files ----

    /// <summary>Everything one character's port writes (archive path -> bytes) and the materials its model needs.</summary>
    public sealed class ChrFiles
    {
        public List<(string Path, byte[] Bytes)> Outputs = [];
        public List<ChrMaterial> Materials = [];
        public int Animations;
        public string Note = "";
        public int TemplateVariation;
    }


    /// <summary>
    /// Where a template's files live: its character binders, its effects and its behaviour script
    /// (action\script\cXXXX.hks). The script is cloned too: the behaviour graph's script loader is handed a null
    /// buffer when action\script has no file for the character's ID, and Havok Script asserts on it, so every spawn of
    /// a ported character whose template has a script crashed right after its behbnd loaded (2026-11-08 evening,
    /// RVA 0x14e34d1, hksi_hksL_loadbuffer "Parameter 'buff' must not be NULL").
    /// </summary>
    private static readonly string[] ClonedFolders = ["/chr/", "/sfx/", "/action/script/"];

    /// <summary>The behaviour script all enemies share.</summary>
    private const string SharedScript = "/action/script/c9997.hks";

    // Whether a template animation file is additive (AnimPort.IsAdditive), from the build cache: the answer needs the
    // whole file read under the Havok lock, one thread at a time, and the enemy port asks it 16,000 times a build
    // (355 s of the characters' time in the 12-20 profile, nearly all of it waiting for the lock). Keyed by the file,
    // its compendium and the fingerprints of the Havok code and of the libraries that read it (HKLib, SoulsFormats), so
    // a change to the reader asks again. Read from the character's bundle (BuildCache.Bundle) when it holds the answer;
    // false when the file can't be read.
    private static bool TemplateIsAdditive(BuildCache.Bundle cache, byte[] hkx, byte[]? compendium)
    {
        try
        {
            return Timing.Measure("enemy animations: is the template file additive (cached)", () =>
                cache.GetOrAdd("additive", key =>
                {
                    key.Add(BuildCache.CodeFingerprint("Anim"));
                    key.Add(BuildCache.CodeFingerprint("AnimLibraries"));
                    key.Add(hkx);
                    key.Add(compendium ?? []);
                }, () => [AnimPort.IsAdditive(hkx, compendium) ? (byte)1 : (byte)0]) is [1]);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    internal static ChrFiles BuildFiles(PorterContext ctx, GameArchives er, GameArchives ds3, Plan plan, ChrEffects? fx = null)
    {
        int t = plan.TemplateChr, n = plan.NewChr, x = plan.Ds3.Chr;
        var files = new ChrFiles();
        var notes = new List<string>();
        // The template's character and effect files, under the new ID. Its sound bank isn't copied: the new NpcParam
        // rows load the template's own bank (SoundAddBankId), so its sound events keep playing.
        var binders = new Dictionary<string, (BND4 Bnd, DCX.CompressionInfo Compression)>(StringComparer.OrdinalIgnoreCase);
        int renamedInside = 0, fromVariant = 0;
        // The files come from the character that holds the template's animations (a variant such as c4353 keeps them
        // in its base, c4350), then, for every file the base lacks, from the variant itself: a base can be nothing
        // but animations and behaviour (c4350 has no chrbnd), and with the base alone every enemy on such a template
        // failed to build and stood there as the Elden Ring body (the Lothric Knight on the Leyndell Knight, 1.0.284).
        int variant = ChrId(plan.Template.Model);
        foreach (int from in new[] { t, variant }.Where(c => c > 0).Distinct())
            foreach (var entry in er.Entries.Where(e => e.Path is { } p && ClonedFolders.Any(f => p.StartsWith(f, StringComparison.OrdinalIgnoreCase))
                                                         && Regex.IsMatch(ItemText.Leaf(p), $@"(^|_)c{from:D4}(\.|_)", RegexOptions.IgnoreCase))
                         .OrderBy(e => e.Path, StringComparer.Ordinal))
            {
                var path = Rename(entry.Path!, from, n);
                if (binders.ContainsKey(path) || files.Outputs.Any(o => o.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var (bytes, compression) = er.ReadWithCompression(entry.Path!);
                if (BND4.Is(bytes))
                {
                    var bnd = BND4.Read(bytes);
                    foreach (var f in bnd.Files)
                    {
                        f.Name = Rename(f.Name, from, n);
                        if (f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))
                            renamedInside += RenameInside(f.Bytes, from, n);
                    }
                    binders[path] = (bnd, compression);
                }
                else
                    files.Outputs.Add((path, compression.Type == DCX.Type.None ? bytes : DcxPack.Compress(bytes, compression)));
                if (from != t)
                    fromVariant++;
            }
        var chrbndPath = $"/chr/c{n:D4}.chrbnd.dcx";
        if (!binders.ContainsKey(chrbndPath))
            throw new InvalidDataException($"template c{t:D4} has no chrbnd");
        if (fromVariant > 0)
            notes.Add($"{fromVariant} files from the template's own model c{variant:D4} (its base c{t:D4} lacks them)");
        notes.Add(binders.ContainsKey($"/chr/c{n:D4}.behbnd.dcx") ? $"{renamedInside} Havok names renamed" : $"template c{t:D4} has no behbnd; {renamedInside} Havok names renamed");
        notes.Add(files.Outputs.Any(o => o.Path.Equals($"/action/script/c{n:D4}.hks", StringComparison.OrdinalIgnoreCase)) ? "behaviour script cloned" : $"template c{t:D4} has no behaviour script");

        if (plan.Stage == Stage.Clone)
        {
            foreach (var (path, (bnd, compression)) in binders.OrderBy(b => b.Key, StringComparer.Ordinal))
                files.Outputs.Add((path, DcxPack.Compress(bnd.Write(), compression)));
            files.Note = string.Join("; ", notes);
            return files;
        }

        // The DS3 model, on the template's binder.
        var ds3Chrbnd = BND4.Read(ds3.Read($"/chr/c{x:D4}.chrbnd.dcx"));
        var ds3FlverFile = ds3Chrbnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) ?? throw new InvalidDataException($"DS3 c{x:D4} has no model");
        var chrbnd = binders[chrbndPath].Bnd;
        var templateFlverFile = chrbnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) ?? throw new InvalidDataException($"template c{t:D4} has no model");
        var templateFlver = FLVER2.Read(templateFlverFile.Bytes);
        var flver = FLVER2.Read(ds3FlverFile.Bytes);
        var textureNames = ChrModel.TextureNames(flver);
        var textureOwners = ChrModel.TextureOwners(flver, x);
        int glowing = flver.Materials.Count(m => Ds3Glow.Slot(m) is not null);

        // DS3's textures, renamed to the new ID, in the new character's texture binders.
        bool ownFile = true;
        var ds3Textures = ds3.Entries.Where(e => e.Path is { } p && p.StartsWith($"/chr/c{x:D4}", StringComparison.OrdinalIgnoreCase)
                                                 && p.EndsWith(".texbnd.dcx", StringComparison.OrdinalIgnoreCase)).Select(e => e.Path!).ToList();
        var sources = new List<TPF>();
        // Textures the model names under another character's ID (the Undead Dog c2020 wears c2029's, c6080 some of
        // c6089's): that character's binders, only the textures named. Without them the mesh draws nothing.
        foreach (int owner in textureOwners)
            foreach (var path in ds3.Entries.Where(e => e.Path is { } p && p.StartsWith($"/chr/c{owner:D4}", StringComparison.OrdinalIgnoreCase)
                                                         && p.EndsWith(".texbnd.dcx", StringComparison.OrdinalIgnoreCase)).Select(e => e.Path!).ToList())
                foreach (var f in BND4.Read(ds3.Read(path)).Files.Where(f => TPF.Is(f.Bytes)))
                {
                    var tpf = TPF.Read(f.Bytes);
                    tpf.Textures.RemoveAll(tx => !textureNames.Contains(tx.Name));
                    if (tpf.Textures.Count > 0)
                        sources.Add(tpf);
                }
        foreach (var path in ds3Textures)
            foreach (var f in BND4.Read(ds3.Read(path)).Files.Where(f => TPF.Is(f.Bytes)))
                sources.Add(TPF.Read(f.Bytes));
        foreach (var f in ds3Chrbnd.Files.Where(f => TPF.Is(f.Bytes)))
            sources.Add(TPF.Read(f.Bytes));
        // What is still missing of the maps the port draws: DS3's shared, object, part and map textures.
        var held = sources.SelectMany(p => p.Textures).Select(tx => tx.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var elsewhere = ChrSharedTextures.Find(ds3, ChrModel.DrawnTextures(flver).Where(path => !held.Contains(ChrSharedTextures.NameOf(path))), x);
        if (elsewhere.Count > 0)
        {
            var shared = new TPF { Platform = TPF.TPFPlatform.PC };
            shared.Textures.AddRange(elsewhere.Select(e => e.Texture));
            sources.Add(shared);
            notes.Add($"{elsewhere.Count} textures from outside DS3's character binders ({string.Join(", ", elsewhere.Take(8).Select(e => $"{e.Texture.Name} from {e.From}"))}{(elsewhere.Count > 8 ? ", ..." : "")})");
        }
        var ds3Mtds = ChrBlend.Ds3Mtds(ds3);
        var mixed = new List<TPF.Texture>();
        var layers = ChrLayers.Bake(flver, ds3Mtds, name => sources.SelectMany(p => p.Textures).FirstOrDefault(tx => tx.Name.Equals(name, StringComparison.OrdinalIgnoreCase)), mixed);
        var mail = ChrMail.Bake(flver, name => sources.SelectMany(p => p.Textures).FirstOrDefault(tx => tx.Name.Equals(name, StringComparison.OrdinalIgnoreCase)), mixed);
        int burning = ChrEmber.Bake(flver, ds3Mtds, paths => ChrSharedTextures.Find(ds3, paths, x).Select(f => f.Texture),
            name => sources.SelectMany(p => p.Textures).FirstOrDefault(tx => tx.Name.Equals(name, StringComparison.OrdinalIgnoreCase)), mixed);
        if (mixed.Count > 0)
            sources.Add(new TPF { Platform = TPF.TPFPlatform.PC, Textures = mixed });
        if (layers.Count > 0)
            notes.Add($"two-layer materials: {string.Join("; ", layers)}");
        if (mail.Count > 0)
            notes.Add($"chain mail on Elden Ring's: {string.Join("; ", mail)}");
        // Every texture this character ships carries its own ID, borrowed and generic ones too (ChrModel.Owned).
        var shipped = sources.SelectMany(p => p.Textures).Select(tx => tx.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string oldChrTag = $"c{x:D4}", newChrTag = $"c{n:D4}";
        var rename = ChrModel.OwnedNames(name => ChrModel.TextureName(name, oldChrTag, newChrTag), newChrTag, shipped);
        int borrowed = shipped.Count(name => !ChrModel.TextureName(name, oldChrTag, newChrTag).StartsWith(newChrTag, StringComparison.OrdinalIgnoreCase)
                                             && !name.StartsWith("SYSTEX", StringComparison.OrdinalIgnoreCase));
        if (borrowed > 0)
            notes.Add($"{borrowed} borrowed or generic DS3 texture names given this character's ID");
        var tpfs = new List<TPF>();
        var notDds = new List<string>();
        foreach (var tpf in sources)
            tpfs.Add(ChrModel.ConvertTpf(tpf, rename, notDds));
        if (notDds.Count > 0)
            notes.Add($"FAIL textures: {notDds.Count} DS3 textures are not DDS files and are left out: {string.Join("; ", notDds.Take(6))}{(notDds.Count > 6 ? "; ..." : "")}");
        // Materials whose colour texture the port does not find (another sampler name, or a path left to the DS3
        // material file): they draw blank. Named here so one build report tells which enemies and why.
        var blank = flver.Materials.Where(m => !m.Textures.Any(tx => tx.Path.Length > 0
                && (tx.ParamName.EndsWith("g_DiffuseTexture", StringComparison.Ordinal) || tx.ParamName.EndsWith("_AlbedoMap_0", StringComparison.Ordinal))))
            .Select(m => $"{Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD))} [{string.Join(",", m.Textures.Select(tx => tx.ParamName + (tx.Path.Length > 0 ? "" : "=empty")))}]")
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var areas = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var tx in tpfs.SelectMany(p => p.Textures).Where(tx => tx.Bytes.Length >= 20))
            areas.TryAdd(tx.Name, (long)BitConverter.ToInt32(tx.Bytes, 16) * BitConverter.ToInt32(tx.Bytes, 12));
        if (ChrFlow.Bulge(flver, name => sources.SelectMany(p => p.Textures).FirstOrDefault(tx => tx.Name.Equals(rename(name), StringComparison.OrdinalIgnoreCase))?.Bytes) is > 0 and var bulged)
            notes.Add($"{bulged} meshes of flowing goo pushed out by DS3's height map");
        bool seeThroughWanted = flver.Materials.Any(m => ds3Mtds.TryGetValue(ChrBlend.Key(m.MTD), out var draw) && draw.Blended);
        // DS3's moving cloth (ClothPort). If it can't be carried over the meshes are drawn as before, stiff.
        var (ds3Cloth, ds3ClothLists) = ClothPort.FilesOf(ds3Chrbnd);
        var (moving, clothMeshes, clothNote) = plan.Method == Method.Full && plan.Stage > Stage.Model ? ClothPort.Prepare(ds3Cloth, ds3ClothLists, flver) : default;
        if (clothNote is not null)
            notes.Add(clothNote);
        if (plan.Unseen)
            UnseenHelpers.Convert(flver, templateFlver);
        var made = plan.Unseen ? [] : ChrModel.Convert(flver, templateFlver, x, n, name => areas.GetValueOrDefault(name), glowing > 0 ? ChrGlow.Find(er) : null, rename,
            ds3Mtds, seeThroughWanted ? ChrBlend.Find(er) : null, clothMeshes);
        if (plan.Unseen)
            notes.Add($"nothing to draw, as in DS3: {flver.Nodes.Count} bones and {flver.Dummies.Count} dummy points");
        else
            DrawNotes(notes, flver, made, burning, glowing, blank);
        if (FlverMaterialNumbers.Apply(flver) is > 0 and var numbered)
            notes.Add($"{numbered} materials numbered as Elden Ring numbers them ({flver.Materials.Select(m => m.Index).Distinct().Count()} distinct)");
        templateFlverFile.Bytes = flver.Write();
        if (chrbnd.Files.RemoveAll(f => IsClothFile(f.Name)) is > 0 and var cloth)
            notes.Add($"the template's cloth left out ({cloth} files): it simulates the template's own meshes and bones");
        if (moving is not null)
            ClothPort.AddFiles(chrbnd, templateFlverFile, moving, ds3ClothLists!, flver);
        var texbnd = binders.Keys.Where(k => k.EndsWith(".texbnd.dcx", StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k.Contains("_h", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
        if (plan.Unseen)
            foreach (var (path, binder) in binders.Where(b => b.Key.EndsWith(".texbnd.dcx", StringComparison.OrdinalIgnoreCase)))
                foreach (var f in binder.Bnd.Files.Where(f => TPF.Is(f.Bytes)))
                {
                    var tpf = TPF.Read(f.Bytes);
                    UnseenHelpers.Trim(tpf, $"c{n:D4}_unused{(path.EndsWith("_l.texbnd.dcx", StringComparison.OrdinalIgnoreCase) ? "_l" : "")}");
                    f.Bytes = tpf.Write();
                }
        (int W, int H) templateLargest = (0, 0);
        if (texbnd is not null)
            foreach (var f in binders[texbnd].Bnd.Files.Where(f => TPF.Is(f.Bytes)))
                foreach (var tx in TPF.Read(f.Bytes).Textures.Where(tx => tx.Bytes.Length >= 20))
                    if ((long)BitConverter.ToInt32(tx.Bytes, 16) * BitConverter.ToInt32(tx.Bytes, 12) > (long)templateLargest.W * templateLargest.H)
                        templateLargest = (BitConverter.ToInt32(tx.Bytes, 16), BitConverter.ToInt32(tx.Bytes, 12));
        var shippedTextures = new List<string>();
        if (tpfs.Count > 0)
        {
            var merged = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
            merged.Textures.AddRange(tpfs.SelectMany(p => p.Textures).DistinctBy(tx => tx.Name, StringComparer.OrdinalIgnoreCase));
            made = ChrModel.ConvertSurfaces(merged, made);
            shippedTextures.AddRange(merged.Textures.Select(tx => tx.Name));
            var target = texbnd is not null ? binders[texbnd].Bnd : chrbnd;
            var like = target.Files.FirstOrDefault(f => TPF.Is(f.Bytes)) ?? target.Files[0];
            var folder = like.Name[..^ItemText.Leaf(like.Name).Length];
            string where;
            if (ownFile && texbnd is not null && TPF.Is(like.Bytes))
            {
                // Elden Ring's character texture binders hold one file each (cXXXX_h.tpf, and cXXXX_l.tpf with the
                // same textures two sizes down under name + "_l"). Up to 1.0.271 DS3's textures were a second file in
                // the high-quality binder, which the game never read: every ported enemy drew blank (silver). They
                // now are that one file (the template's textures are of no use to a DS3 model), in both binders,
                // with metal read from DS3's reflectance maps the way the weapon port does it.
                like.Bytes = merged.Write();
                target.Files.RemoveAll(f => f != like && TPF.Is(f.Bytes));
                where = "in the character's own texture file";
                var lowKey = binders.Keys.FirstOrDefault(k => k.EndsWith("_l.texbnd.dcx", StringComparison.OrdinalIgnoreCase));
                if (lowKey is not null && binders[lowKey].Bnd.Files.FirstOrDefault(f => TPF.Is(f.Bytes)) is { } lowFile)
                {
                    lowFile.Bytes = ChrModel.LowTpf(merged).Write();
                    binders[lowKey].Bnd.Files.RemoveAll(f => f != lowFile && TPF.Is(f.Bytes));
                    where += " and its low-quality copy";
                }
            }
            else
            {
                target.Files.Add(new BinderFile(like.Flags, target.Files.Max(f => f.ID) + 1, $"{folder}c{n:D4}_ds3.tpf", merged.Write()));
                where = texbnd is not null ? "in a second file of the template's texture binder" : "in the character binder (the template has no texture binder)";
            }
            // Sizes, so a "low resolution" report can be told from small DS3 textures: the largest texture in the
            // file the game reads at full quality, the file's size, and the template's own largest for comparison.
            static (int W, int H) Size(byte[] dds) => dds.Length >= 20 ? (BitConverter.ToInt32(dds, 16), BitConverter.ToInt32(dds, 12)) : (0, 0);
            var largest = merged.Textures.Select(tx => Size(tx.Bytes)).MaxBy(sz => (long)sz.W * sz.H);
            notes.Add($"largest DS3 texture {largest.W}x{largest.H}, {merged.Textures.Sum(tx => (long)tx.Bytes.Length) / 1048576} MB in all"
                      + (templateLargest.W > 0 ? $" (the template's largest was {templateLargest.W}x{templateLargest.H})" : ""));
            notes.Add($"{merged.Textures.Count} DS3 textures {where}" + (textureOwners.Count > 0 ? $" (some from {string.Join(", ", textureOwners.Select(o => $"c{o:D4}"))})" : ""));
        }
        files.Materials.AddRange(made);
        var have = tpfs.SelectMany(p => p.Textures).Select(tx => tx.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        have.UnionWith(shippedTextures);
        var lacking = made.SelectMany(m => new[] { m.Albedo, m.Normal }).Where(t => t is not null && !have.Contains(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (lacking.Count > 0)
            notes.Add($"FAIL textures: {lacking.Count} named by the model are in no DS3 binder ({string.Join(", ", lacking.Take(4))}{(lacking.Count > 4 ? ", ..." : "")}); those meshes draw wrong or not at all");

        if (plan.Method == Method.Full && plan.Stage > Stage.Model)
        {
            // The character's own behaviour script, which its rules go in below; DS3's hit reactions want all of them there.
            var hksPath = $"/action/script/c{n:D4}.hks";
            int hks = files.Outputs.FindIndex(o => o.Path.Equals(hksPath, StringComparison.OrdinalIgnoreCase));
            var sharedHks = er.Contains(SharedScript) ? er.Read(SharedScript) : null;
            bool reacts = hks >= 0 && ScriptRules.CanReact(sharedHks);
            var animated = PortAnimations(ds3, x, binders, n, notes, ref reacts, t, plan.Stage, plan.Stage == Stage.All ? fx : null, plan, ds3Cloth);
            files.Animations = animated;

            // DS3's own hit shapes on the ported skeleton, in place of the template's (ChrHitShapes).
            notes.Add(PortHitShapes(binders, ds3Chrbnd, n));

            // The scripted moves hand over to the states DS3's behaviour script names (Gundyr's sword pull 20003 on to
            // his stand-up 20002, which starts his fight), not the template's (EventChains).
            if (hks >= 0)
            {
                var ds3Hks = $"/action/script/c{x:D4}.hks";
                var (changed, note) = EventChains.Apply(files.Outputs[hks].Bytes, ds3.Contains(ds3Hks) ? ds3.Read(ds3Hks) : null,
                    () => binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var beh) ? EventChains.GraphEvents(beh.Bnd) : []);
                if (changed is not null)
                    files.Outputs[hks] = (files.Outputs[hks].Path, changed);
                notes.Add(note);
                // DS3's rules Elden Ring's shared script lacks, for the marks this character carries, and DS3's reactions to a
                // hit for every character whose borrowed ones were left out, and the ways every character has (ScriptRules).
                IReadOnlyList<ScriptRules.Rule> rules = [.. fx?.Characters.GetValueOrDefault(n)?.Rules ?? [], .. reacts ? ScriptRules.Reactions : [], .. ScriptRules.Always];
                var (ruled, about) = ScriptRules.Apply(files.Outputs[hks].Bytes, sharedHks, rules);
                if (ruled is not null)
                    files.Outputs[hks] = (files.Outputs[hks].Path, ruled);
                notes.Add(about);
            }
            else if (fx?.Characters.GetValueOrDefault(n)?.Rules is { Count: > 0 } unwritten)
                notes.Add($"FAIL {unwritten.Count} DS3 rules not written: the template c{t:D4} has no behaviour script of its own");
        }

        foreach (var (path, (bnd, compression)) in binders.OrderBy(b => b.Key, StringComparer.Ordinal))
            files.Outputs.Add((path, DcxPack.Compress(bnd.Write(), compression)));
        files.Note = string.Join("; ", notes);
        return files;
    }

    /// <summary>What the last model conversion on this thread (<see cref="ChrModel.Convert"/>) did with DS3's materials, for the report.</summary>
    private static void DrawNotes(List<string> notes, FLVER2 flver, List<ChrMaterial> made, int burning, int glowing, List<string> blank)
    {
        if (ChrModel.GlowDark > 0)
            notes.Add($"{ChrModel.GlowDark} glow maps left dark: DS3 draws them at strength 0");
        if (ChrModel.GlowLive > 0)
            notes.Add($"{ChrModel.GlowLive} ember glow maps a SpEffect can light ({Ds3Glow.LiveShader})");
        if (made.Where(m => m.Emissive is not null).ToList() is { Count: > 0 } shining)
            notes.Add($"glow strength and bloom, DS3's own: {string.Join(", ", shining.Select(m => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{m.Emissive} {m.Glow.Strength:0.###}/{m.Glow.Bloom:0.##}")).Distinct().Take(8))}");
        if (ChrModel.Flowing > 0)
            notes.Add($"{ChrModel.Flowing} flowing DS3 materials on Elden Ring's {ChrFlow.Shader}");
        if (ChrModel.Furry > 0)
            notes.Add($"{ChrModel.Furry} DS3 fur materials on Elden Ring's fur shader, strands in the body's colour");
        if (ChrModel.Ghosts > 0)
            notes.Add($"{ChrModel.Ghosts} DS3 ghost materials on Elden Ring's ghost shader: smoke with a bright outline");
        if (ChrModel.Embers > 0)
            notes.Add($"{ChrModel.Embers} meshes copied for the embers that crawl over {burning} DS3 materials");
        if (ChrModel.Crystals > 0)
            notes.Add($"{ChrModel.Crystals} DS3 crystal materials on Elden Ring's crystal shader: glass, with DS3's glow");
        if (ChrModel.Veiled > 0)
            notes.Add($"{ChrModel.Veiled} DS3 veils in DS3's colours by viewing angle: {string.Join(", ", made.Where(m => m.Veil is not null).Select(m => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{m.Albedo} {m.Veil!.Kind} rim from {m.Veil.Rim.From:0.##} power {m.Veil.Rim.Power:0.##}")).Distinct())}");
        if (ChrModel.HairCutOut > 0)
            notes.Add($"{ChrModel.HairCutOut} hair/edge DS3 materials cut out by alpha (their MTD, shader or colour texture is hair, no g_AlphaRef)");
        if (ChrModel.SeeThrough > 0 || ChrModel.SeeThroughSolid > 0)
            notes.Add($"{ChrModel.SeeThrough} see-through DS3 materials blended as DS3 blends them"
                      + (ChrModel.SeeThroughSolid > 0 ? $", {ChrModel.SeeThroughSolid} drawn solid (no see-through Elden Ring material, or not convertible)" : ""));
        if (ChrModel.BuffersJoined > 0)
            notes.Add($"{ChrModel.BuffersJoined} meshes' vertex buffers joined into one (DS3 splits them in two; ray tracing flickered)");
        if (ChrModel.VertexColoursSet > 0 || ChrModel.SecondLayers > 0)
            notes.Add($"{ChrModel.VertexColoursSet} vertex colours set to Elden Ring's" + (ChrModel.SecondLayers > 0 ? $", {ChrModel.SecondLayers} two-layer materials show their larger layer" : ""));
        if (blank.Count > 0)
            notes.Add($"FAIL textures: {blank.Count} kinds of DS3 material name no colour texture the port reads ({string.Join("; ", blank.Take(6))}{(blank.Count > 6 ? "; ..." : "")})");
        notes.Add($"{flver.Meshes.Count} meshes, {flver.Materials.Count} DS3 materials on {made.Count} plain character materials"
                  + $" ({made.Count(m => m.AlphaTest)} cut-out, {flver.Materials.Count(m => ChrModel.MaskPrefix(m.Name).Length > 0)} with a display mask"
                  + (glowing > 0 ? ChrModel.Glowing > 0 ? $", {ChrModel.Glowing} glowing ones on Elden Ring's glowing material" + (glowing > ChrModel.Glowing ? $" ({glowing - ChrModel.Glowing} without their glow)" : "")
                      : $", {glowing} glowing ones drawn without their glow" : "") + ")"
                  + $"; node flags {string.Join(" ", flver.Nodes.GroupBy(node => (int)node.Flags).OrderBy(g => g.Key).Select(g => $"{g.Key}x{g.Count()}"))}");
    }

    /// <summary>
    /// Method A: DS3's bone positions in the template's skeleton, and DS3's animations in place of the template's with
    /// the same IDs, with their TAE events merged (template's behaviour windows, sounds and effects, stretched to the
    /// DS3 move's length; DS3's attacks and the rest where both games lay the event out the same).
    /// </summary>
    /// <param name="reacts">Whether the character's script can carry DS3's reactions to a hit (<see cref="ScriptRules.Reactions"/>); after it,
    /// whether its moves are DS3's own for them: the graph has DS3's flinches and the borrowed moves are left out.</param>
    private static int PortAnimations(GameArchives ds3, int x, Dictionary<string, (BND4 Bnd, DCX.CompressionInfo Compression)> binders, int n, List<string> notes,
        ref bool reacts, int templateChr = 0, Stage stage = Stage.All, ChrEffects? fx = null, Plan? plan = null, byte[]? ds3Cloth = null)
    {
        // The character's converted animations and template checks come from one file (BuildCache.Bundle), saved
        // again once its animations are done.
        var cache = BuildCache.Bundle.Open($"enemy-anims-c{x:D4}-as-c{n:D4}-{stage}");
        int replaced = PortAnimations(cache, ds3, x, binders, n, notes, ref reacts, templateChr, stage, fx, plan, ds3Cloth);
        cache.Save();
        return replaced;
    }

    private static int PortAnimations(BuildCache.Bundle cache, GameArchives ds3, int x, Dictionary<string, (BND4 Bnd, DCX.CompressionInfo Compression)> binders,
        int n, List<string> notes, ref bool reacts, int templateChr, Stage stage, ChrEffects? fx, Plan? plan, byte[]? ds3Cloth)
    {
        bool canReact = reacts;
        reacts = false;
        var ds3Files = Ds3AnimationFiles(ds3, x);
        var ds3SkeletonFile = ds3Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase));
        if (ds3SkeletonFile is null)
        {
            notes.Add("DS3 has no skeleton; template animations kept");
            return 0;
        }
        var ds3Skeleton = AnimPort.ReadDs3Skeleton(ds3SkeletonFile.Bytes);
        var ds3Hkx = ds3Files.Where(f => AnimLeaf().IsMatch(ItemText.Leaf(f.Name)))
            .GroupBy(f => ItemText.Leaf(f.Name).ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Bytes);
        // Numbers DS3 left invalid in a move, for bones it hides, before anything reads the moves.
        var mendedMoves = new List<string>();
        foreach (var name in ds3Hkx.Keys.ToList())
        {
            ds3Hkx[name] = ClipNumbers.Mend(ds3Hkx[name], out int mended);
            if (mended > 0)
                mendedMoves.Add(Path.GetFileNameWithoutExtension(name));
        }
        if (mendedMoves.Count > 0)
            notes.Add($"moves with invalid numbers for hidden bones in DS3's file, mended: {string.Join(", ", mendedMoves.Order(StringComparer.Ordinal))}");
        (int, int) LeafKey(string leaf) => AnimLeaf().Match(leaf) is var lm ? (int.Parse(lm.Groups[1].Value), int.Parse(lm.Groups[2].Value)) : default;
        var ds3Taes = new List<(int, TAE)>();
        foreach (var file in ds3Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
            try { ds3Taes.Add((TaeSection(file.Name), TAE.Read(file.Bytes))); }
            catch (Exception) { }
        var ds3Keys = ds3Hkx.Keys.Select(LeafKey).ToHashSet();
        var moves = Ds3Moves(ds3Taes, ds3Keys);
        var moveKeys = moves.Keys.ToHashSet();
        // Additive clips (flinches played on top of the current move, 9000-9499 in both games) and whole poses only
        // stand in for their own kind. Builds 1.0.284-1.0.285 filled every template file with the nearest DS3 move by
        // ID alone, which could put a whole-body move in an additive slot: added to the pose the enemy already has
        // each time it is hit.
        var ds3Additive = ds3Hkx.Where(f => { try { return AnimPort.Ds3Additive(f.Value); } catch (Exception) { return false; } })
            .Select(f => LeafKey(f.Key)).ToHashSet();
        var additiveKeys = moveKeys.Where(k => ds3Additive.Contains(moves[k].Hkx)).ToHashSet();
        var wholeKeys = moveKeys.Where(k => !ds3Additive.Contains(moves[k].Hkx)).ToHashSet();

        var anibnds = binders.Where(b => b.Key.EndsWith(".anibnd.dcx", StringComparison.OrdinalIgnoreCase)).ToList();
        var main = anibnds.FirstOrDefault(b => b.Key.Equals($"/chr/c{n:D4}.anibnd.dcx", StringComparison.OrdinalIgnoreCase));
        if (main.Value.Bnd is null)
        {
            notes.Add("template has no anibnd; template animations kept");
            return 0;
        }
        var skeletonFile = main.Value.Bnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase));
        if (skeletonFile is null)
        {
            notes.Add("template has no skeleton.hkx; template animations kept");
            return 0;
        }
        var compendium = Compendium(main.Value.Bnd);
        AnimPort.ErSkeleton erSkeleton;
        lock (AnimPort.HavokLock)
        {
            // The template's skeleton with DS3's bone positions, so DS3's animations and model need no stretching.
            var root = (hkRootLevelContainer)AnimPort.ReadEr(skeletonFile.Bytes, compendium);
            var skeleton = AnimPort.Container(root).m_skeletons.First()!;
            var merge = MergeSkeleton(skeleton, ds3Skeleton);
            // Armour DS3's cloth moves rides on the bone that cloth followed whenever the cloth is off (ClothBones).
            if (ds3Cloth is not null)
                try
                {
                    var cloths = ClothBones.Read(ds3Cloth);
                    var tracked = ClothBones.Tracked(ds3Hkx.Values, ds3Skeleton.Names, cloths.SelectMany(c => c.Driven));
                    var moved = ClothBones.Reparent(skeleton, cloths, tracked);
                    if (tracked.Count > 0)
                        notes.Add($"cloth bones: {tracked.Count} DS3's animations also move stay on their DS3 parent ({string.Join(", ", tracked.Order(StringComparer.Ordinal).Take(6))}{(tracked.Count > 6 ? ", ..." : "")})");
                    if (moved.Count > 0)
                        notes.Add($"cloth bones: {moved.Count} pieces DS3's cloth moves now ride on their body bone ({string.Join(", ", moved.Take(8).Select(m => $"{m.Bone} -> {m.To}"))}{(moved.Count > 8 ? ", ..." : "")})");
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    notes.Add($"cloth bones: left where they rest ({Describe(ex)})");
                }
            using var output = new MemoryStream();
            new HavokBinarySerializer().Write(root, output);
            skeletonFile.Bytes = output.ToArray();
            erSkeleton = new AnimPort.ErSkeleton { Names = skeleton.m_bones.Select(bone => bone.m_name ?? "").ToList(), ReferencePose = skeleton.m_referencePose, Parents = skeleton.m_parentIndices };
            notes.Add($"skeleton: {merge.Shared} bones shared with the template, {merge.Added} DS3 bones added"
                      + (merge.Reparented > 0 ? $", {merge.Reparented} moved under their DS3 parent" : "")
                      + (merge.Replaced > 0 ? $", {merge.Replaced} template bones set aside (other parent in DS3)" : "") + $", {skeleton.m_bones.Count} in all");
        }

        if (stage == Stage.Skeleton)
            return 0;

        // How the character turns head and trunk, sets its feet down, pins its limbs and which soft parts wobble: DS3's own (ChrRig), since
        // from here on every animation is DS3's.
        if (binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var rigBehbnd))
            try
            {
                var ds3Path = $"/chr/c{x:D4}.behbnd.dcx";
                if (!ds3.Contains(ds3Path))
                    throw new FileNotFoundException($"DS3 has no {ds3Path}");
                var rig = ChrRig.Port(rigBehbnd.Bnd, BND4.Read(ds3.Read(ds3Path)),
                    new ChrRig.Bones(ds3Skeleton.Names, ds3Skeleton.Parents.ConvertAll(p => (int)p), erSkeleton.Names, erSkeleton.Parents.ConvertAll(p => (int)p)));
                notes.Add(rig.Summary);
                notes.AddRange(rig.Problems.Select(p => $"FAIL body: {p}"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"FAIL body: the template's head turns, feet and limbs kept ({Describe(ex)})");
                // Then at least the template's limbs whose target bone DS3 never moves are let go: Father Ariandel's arms were pulled to
                // where Placidusax's front feet rest.
                try
                {
                    var ik = ChrIk.Fit(rigBehbnd.Bnd, erSkeleton.Names, ds3Skeleton.Names.ToHashSet(StringComparer.OrdinalIgnoreCase));
                    if (ik.Off.Count > 0)
                        notes.Add($"limb IK: {ik.Off.Count} of the template's {ik.Limbs} pinned limbs let go (target bones DS3 doesn't animate: {string.Join(", ", ik.Off)})");
                }
                catch (Exception inner) when (inner is not OutOfMemoryException)
                {
                    notes.Add($"limb IK: the template's kept ({Describe(inner)})");
                }
            }

        // Every DS3 move Elden Ring's full enemy graph can play (ChrGraphTrim) gets a file and a TAE entry; the character's
        // graph is trimmed again from the full one to its entries at the end. Without it (the template's graph is not a
        // cut of the common one) the character is left with the states its template has.
        HashSet<(int Section, int Id)>? playable = null;
        var granted = new List<(int Section, int Id)>();
        if (stage == Stage.All && plan is not null && plan.Method == Method.Full && binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var graphBehbnd))
            try
            {
                playable = ChrGraphTrim.Playable(graphBehbnd.Bnd, out var why);
                if (playable is null)
                    notes.Add($"behaviour graph: the template's kept ({why}), so DS3 moves it has no state for can't play");
                else if (anibnds.SelectMany(b => b.Value.Bnd.Files).FirstOrDefault(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase) && TaeSection(f.Name) == 0) is { } taeFile)
                {
                    var tae = TAE.Read(taeFile.Bytes);
                    var clipFiles = anibnds.SelectMany(b => b.Value.Bnd.Files.Select(f => (b.Value.Bnd, File: f, Leaf: ItemText.Leaf(f.Name).ToLowerInvariant())))
                        .Where(p => AnimLeaf().IsMatch(p.Leaf)).Select(p => (p.Bnd, p.File, Key: LeafKey(p.Leaf))).ToList();
                    var carriers = clipFiles.Where(p => p.Key.Item1 == 0).ToLookup(p => TemplateIsAdditive(cache, p.File.Bytes, Compendium(p.Bnd) ?? compendium), p => (p.Bnd, p.File, p.Key.Item2));
                    var result = ChrGraphClips.AddPlayableMoves(tae, playable, clipFiles.Select(p => p.Key).ToHashSet(),
                        [(wholeKeys, carriers[false].ToList()), (additiveKeys, carriers[true].ToList())]);
                    granted = result.Files;
                    if (granted.Count > 0)
                        taeFile.Bytes = tae.Write();
                    notes.Add($"DS3 moves Elden Ring's enemy graph can play that the template has no animation of: {granted.Count} given their own file"
                              + (granted.Count > 0 ? $" ({ChrStandIns.Summary(granted.Select(k => k.Id))})" : "")
                              + (result.Unmatched.Count > 0 ? $"; {result.Unmatched.Count} left out, the template has no clip of their kind to copy: {ChrStandIns.Summary(result.Unmatched.Select(k => k.Id))}" : ""));
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"behaviour graph: the template's kept ({Describe(ex)})");
                playable = null;
            }

        // DS3 attacks, waiting poses and map-script moves the template has no slot for (ChrMoves): a file and TAE entry
        // each, filled below like any move, and a behaviour state once the events are in. Attacks only with DS3's AI,
        // which is what asks for them; the rest for DS3's map scripts, which force them.
        var extra = new List<ChrMoves.Added>();
        if (stage == Stage.All && plan is not null && plan.Method == Method.Full)
            try
            {
                var attackFiles = anibnds.SelectMany(b => b.Value.Bnd.Files.Select(f => (b.Value.Bnd, File: f)))
                    .Select(p => (p.Bnd, p.File, Leaf: ItemText.Leaf(p.File.Name).ToLowerInvariant()))
                    .Where(p => AnimLeaf().IsMatch(p.Leaf) && LeafKey(p.Leaf) is (0, var id) && ChrMoves.FamilyOf(id) is not null).ToList();
                var templateFiles = attackFiles.Select(p => LeafKey(p.Leaf).Item2).ToHashSet();
                var templateAdditive = attackFiles.Where(p => TemplateIsAdditive(cache, p.File.Bytes, Compendium(p.Bnd) ?? compendium)).Select(p => LeafKey(p.Leaf).Item2).ToHashSet();
                var templateEntries = anibnds.SelectMany(b => b.Value.Bnd.Files)
                    .Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase) && TaeSection(f.Name) == 0)
                    .SelectMany(f => TAE.Read(f.Bytes).Animations.Select(a => (int)a.ID)).ToHashSet();
                // A move DS3 has only in a variant section (Iudex Gundyr's Pus of Man attack a001_003015, which his
                // phase-two AI asks for) gets its base slot too: ChrVariants only gives a section its own clip next to a
                // base move, so until 1.0.640 such moves had no state at all and the second phase played the first's.
                var wanted = ChrMoves.Plan(wholeKeys.Where(k => (k.Item1 == 0 || !moves.ContainsKey((0, k.Item2))) && ChrMoves.Wanted(k.Item2, true))
                        .Select(k => k.Item2).Distinct(),
                    templateEntries, templateFiles, templateAdditive);
                // A new file copies one of the template's own whole clips of these families (the animation port
                // then fills it with DS3's move), so a family whose entries all borrow another clip still gets files.
                extra = ChrMoves.AddAnimations(anibnds.Select(b => b.Value.Bnd), wanted, templateFiles.Except(templateAdditive).ToHashSet());
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"extra DS3 moves: not added ({Describe(ex)})");
                extra.Clear();
            }

        // DS3's variant move sets (TAE sections 1+: the spear Lothric Knight's a001), next to the template's base moves
        // (ChrVariants); the loops below fill them like any move.
        var variants = new List<(int Section, int Id)>();
        if (stage == Stage.All && plan is not null && plan.Method == Method.Full)
            try
            {
                var leaves = anibnds.SelectMany(b => b.Value.Bnd.Files.Select(f => (b.Value.Bnd, File: f, Leaf: ItemText.Leaf(f.Name).ToLowerInvariant())))
                    .Where(p => AnimLeaf().IsMatch(p.Leaf)).ToList();
                var templateEntries = anibnds.SelectMany(b => b.Value.Bnd.Files)
                    .Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(f => TAE.Read(f.Bytes).Animations.Select(a => AnimKey(a.ID, TaeSection(f.Name)))).ToHashSet();
                var templateHas = leaves.Select(p => LeafKey(p.Leaf)).Concat(templateEntries).ToHashSet();
                var baseMoves = leaves.Where(p => LeafKey(p.Leaf) is (0, var id) && templateEntries.Contains((0, id))).ToList();
                var baseAdditive = baseMoves.Where(p => TemplateIsAdditive(cache, p.File.Bytes, Compendium(p.Bnd) ?? compendium)).Select(p => LeafKey(p.Leaf).Item2).ToHashSet();
                var skipped = new List<((int Section, int Id) Move, string Why)>();
                var wanted = ChrVariants.Plan(baseMoves.Select(p => LeafKey(p.Leaf).Item2), templateHas, moves.ToDictionary(m => m.Key, m => m.Value.Hkx),
                    baseAdditive.Contains, ds3Additive.Contains, leaves.Select(p => LeafKey(p.Leaf)).ToHashSet(), skipped,
                    k => !moves.TryGetValue((0, k.Id), out var baseMove) || ChrVariants.EventsDiffer(moves[k].Events, baseMove.Events));
                variants = ChrVariants.AddSectionFiles(anibnds.Select(b => b.Value.Bnd), wanted, skipped);
                // Which DS3 section moves did not get a place, and why (diagnostic: the Cathedral giant's a003 swings and
                // the Dragonslayer Armour's a001 moves were missing from the 1.0.931 build, reports/combat-1205).
                if (skipped.Count > 0)
                    notes.Add($"DS3 variant moves not added: {skipped.Count}: {ChrVariants.SkipSummary(skipped)}");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"DS3 variant moves: not added ({Describe(ex)})");
                variants.Clear();
            }

        // Clips the behaviour graph plays that the character has no animation for (ChrGraphClips), when its graph can't be
        // trimmed to its moves (above): the template had them from another character's files, which a ported character no longer reads. Where DS3 has the move under
        // the same ID, it gets a file of its own (filled below with DS3's clip like every move) and a TAE entry; its
        // other sections' clips play that file. A clip DS3 has no move of stays as it is: no stand-in move is played.
        var graphMissing = new List<(int Section, int Id)>();
        if (playable is null && stage == Stage.All && plan is not null && plan.Method == Method.Full
            && binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var clipBehbnd))
            try
            {
                var graphClips = ChrGraphClips.Clips(clipBehbnd.Bnd);
                var taeFile = anibnds.SelectMany(b => b.Value.Bnd.Files)
                    .FirstOrDefault(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase) && TaeSection(f.Name) == 0);
                if (taeFile is not null)
                {
                    var tae = TAE.Read(taeFile.Bytes);
                    var clipFiles = anibnds.SelectMany(b => b.Value.Bnd.Files.Select(f => (b.Value.Bnd, File: f, Leaf: ItemText.Leaf(f.Name).ToLowerInvariant())))
                        .Where(p => AnimLeaf().IsMatch(p.Leaf)).Select(p => (p.Bnd, p.File, Key: LeafKey(p.Leaf))).ToList();
                    var carriers = clipFiles.Where(p => p.Key.Item1 == 0 && !TemplateIsAdditive(cache, p.File.Bytes, Compendium(p.Bnd) ?? compendium)).Select(p => (p.Bnd, p.File, p.Key.Item2)).ToList();
                    var result = ChrGraphClips.AddDs3Moves(tae, graphClips, clipFiles.Select(p => p.Key).ToHashSet(), wholeKeys, carriers);
                    graphMissing = result.Unmatched;
                    if (result.Files.Count + result.Borrowed.Count > 0)
                    {
                        taeFile.Bytes = tae.Write();
                        notes.Add($"clips the behaviour plays that the template had from another character's files: {result.Files.Count} DS3 moves of the same ID given their own file"
                                  + (result.Files.Count > 0 ? $" ({ChrGraphClips.Summary(result.Files)})" : "")
                                  + (result.Borrowed.Count > 0 ? $", {result.Borrowed.Count} section clips play DS3's base move of the same ID" : "")
                                  + (graphMissing.Count > 0 ? $"; {graphMissing.Count} have no DS3 move of their ID and stay empty: {ChrGraphClips.Summary(graphMissing)}" : ""));
                    }
                    else if (graphMissing.Count > 0)
                        notes.Add($"clips the behaviour plays that the template had from another character's files: {graphMissing.Count} have no DS3 move of their ID and stay empty: {ChrGraphClips.Summary(graphMissing)}");
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"behaviour clips with no animation: left as they were ({Describe(ex)})");
            }

        // Template moves DS3 has no move of that nothing will ask for (ChrStandIns): left out instead of given a stand-in.
        // They are taken out after the TAE merge, so the template's event layouts still count every entry.
        var unasked = new HashSet<(int Section, int Id)>();
        var unaskedEntries = new HashSet<(int Section, int Id)>();
        // Files of moves the character is to say it hasn't got, still played by a move that stays (the template's 8600 plays 8050's).
        var borrowedOnly = new HashSet<(int Section, int Id)>();
        var named = ChrStandIns.Named?.GetValueOrDefault(x);
        canReact &= playable is not null;
        if (stage == Stage.All && plan is not null && plan.Method == Method.Full && (named is not null || canReact)
            && binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var standInBehbnd))
            try
            {
                IReadOnlySet<int> askedOnly = named is null ? new HashSet<int>() : ChrStandIns.AskedOnly(standInBehbnd.Bnd);
                // DS3 has no move of the ID (in the slot's section or the base one): the file would hold a stand-in or the template's own move.
                bool standIn((int Section, int Id) k) => !moveKeys.Contains(k) && !moveKeys.Contains((0, k.Id));
                var taeFiles = anibnds.SelectMany(b => b.Value.Bnd.Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)).Select(f => (b.Value.Bnd, File: f))).ToList();
                var entries = new List<((int, int) Key, (int, int)? File, (int, int)? Borrows)>();
                foreach (var (bnd, file) in taeFiles)
                {
                    TAE tae;
                    try { tae = TAE.Read(file.Bytes); }
                    catch (Exception) { continue; }
                    int section = TaeSection(file.Name);
                    foreach (var anim in tae.Animations)
                        entries.Add((AnimKey(anim.ID, section), ErHkx(anim, section),
                            anim.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim imp ? AnimKey(imp.ImportFromAnimID, section) : null));
                }
                var clipFiles = anibnds.SelectMany(b => b.Value.Bnd.Files.Select(f => (b.Value.Bnd, File: f, Leaf: ItemText.Leaf(f.Name).ToLowerInvariant())))
                    .Where(p => AnimLeaf().IsMatch(p.Leaf)).Select(p => (p.Bnd, p.File, Key: LeafKey(p.Leaf))).ToList();
                // What the behaviour script looks for before it plays it, where DS3's character hasn't got it, and Elden Ring's own flinches.
                bool refused((int Section, int Id) k) => ChrStandIns.NewFlinch(k.Id) || ChrStandIns.AsksFirst(k.Id) && standIn(k);
                var (dropFiles, dropEntries) = ChrStandIns.Drops(clipFiles.Select(c => c.Key), entries, standIn, askedOnly, named, canReact ? refused : null);
                unasked.UnionWith(dropFiles);
                unaskedEntries.UnionWith(dropEntries);
                if (canReact)
                {
                    reacts = true;
                    borrowedOnly.UnionWith(clipFiles.Select(c => c.Key).Where(k => refused(k) && !dropFiles.Contains(k)));
                    var left = dropEntries.Where(refused).Select(k => k.Id).ToHashSet();
                    var still = entries.Where(e => refused(e.Key) && !dropEntries.Contains(e.Key)).Select(e => e.Key.Item2).ToList();
                    notes.Add($"reactions DS3's script finds the character has no move for: {left.Count} left out"
                              + (left.Count > 0 ? $" ({ChrStandIns.Summary(left)})" : "")
                              + (still.Count > 0 ? $"; {still.Count} stay because another move borrows them ({ChrStandIns.Summary(still)})" : ""));
                    dropEntries.RemoveWhere(refused);
                    dropFiles.RemoveWhere(refused);
                }
                int keptStandIns = clipFiles.Count(c => !unasked.Contains(c.Key) && standIn(c.Key));
                var keptNamed = clipFiles.Where(c => !unasked.Contains(c.Key) && standIn(c.Key) && askedOnly.Contains(c.Key.Item2) && named?.Contains(c.Key.Item2) == true)
                    .Select(c => c.Key.Item2).Distinct().ToList();
                notes.Add($"template moves DS3 has no move of: {dropEntries.Count} that only the AI or a map script asks for by number, and no script names, left out ({dropFiles.Count} files)"
                          + (dropEntries.Count > 0 ? $": {ChrStandIns.Summary(dropEntries.Select(k => k.Id))}" : "")
                          + $"; {keptStandIns} the behaviour plays itself (guards, turns, deaths) or a script names keep the nearest DS3 move"
                          + (keptNamed.Count > 0 ? $" (asked for by number and named by this enemy's AI scripts: {ChrStandIns.Summary(keptNamed)})" : ""));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"template moves DS3 has no move of: all keep the nearest DS3 move ({Describe(ex)})");
            }

        int replaced = 0, failed = 0, filled = 0, kept = 0, additive = 0;
        var durations = new Dictionary<(int, int), (float Ds3, float Er)>();
        var chosen = new Dictionary<(int, int), (int, int)>();
        foreach (var (_, (bnd, _)) in anibnds)
        {
            var bndCompendium = Compendium(bnd) ?? compendium;
            foreach (var file in bnd.Files)
            {
                var leaf = ItemText.Leaf(file.Name).ToLowerInvariant();
                if (!AnimLeaf().IsMatch(leaf))
                    continue;
                var key = LeafKey(leaf);
                if (unasked.Contains(key))
                    continue;
                bool isAdditive = TemplateIsAdditive(cache, file.Bytes, bndCompendium);
                if (isAdditive)
                    additive++;
                if (ChooseMove(key, isAdditive ? additiveKeys : wholeKeys) is not { } pick
                    || !ds3Hkx.TryGetValue($"a{moves[pick].Hkx.Section:D3}_{moves[pick].Hkx.Id:D6}.hkx", out var ds3Bytes))
                {
                    kept++;
                    continue;
                }
                try
                {
                    var (hkx, _, templateDuration) = AnimPort.ConvertTimed(ds3Bytes, ds3Skeleton, erSkeleton, file.Bytes, bndCompendium, true, bundle: cache);
                    file.Bytes = hkx;
                    durations[key] = (AnimPort.Duration(ds3Bytes), templateDuration);
                    chosen[key] = pick;
                    replaced++;
                    if (pick != key && pick != (0, key.Item2))
                        filled++;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    failed++;
                }
            }
        }
        // What the character shows, sounds like and casts (the full port only): its effect binder and sound bank are
        // made first, so each move's DS3 events can name what was converted. A failure leaves the template's.
        ChrEffects.Session? session = null;
        if (fx is not null && plan is not null && stage > Stage.Moves)
            try
            {
                session = fx.Open(plan, binders, ds3Taes.SelectMany(t => t.Item2.Animations.SelectMany(a => a.Events)).ToList(), notes);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"effects: not ported, the template's effects and sounds stay ({Describe(ex)})");
            }
        int merged = 0;
        var signals = new Dictionary<int, int>();
        var volleys = new SortedSet<(int Section, int Id)>();
        var unlaid = new Dictionary<int, int>();
        var lethal = new Dictionary<int, int>();
        // Each event type's layout over all of the template's TAE files and all of DS3's (ChrTae.Layout): one file's
        // first event of a type is no measure of it.
        Dictionary<int, int>? pooledLengths = null, ds3Lengths = null;
        Dictionary<int, TAE.EventGroup>? pooledGroups = null;
        if (stage > Stage.Moves)
        {
            var templateEvents = new List<TAE.Event>();
            foreach (var (_, (bnd, _)) in anibnds)
                foreach (var file in bnd.Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
                    try { templateEvents.AddRange(TAE.Read(file.Bytes).Animations.SelectMany(a => a.Events)); }
                    catch (Exception) { }
            pooledLengths = ChrTae.Layout(templateEvents);
            pooledGroups = templateEvents.Where(e => e.Group is not null).GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!);
            ds3Lengths = ChrTae.Layout(ds3Taes.SelectMany(t => t.Item2.Animations.SelectMany(a => a.Events)));
            // A type the template never uses but other Elden Ring characters do at DS3's length comes along too (its
            // group from those characters, see ChrTae.Merge): the Hollow Manservant's 114 type-795 events.
            if (fx is not null)
                foreach (var (type, length) in ds3Lengths)
                    if (!pooledLengths.ContainsKey(type) && !ChrTae.ReadDifferently.Contains(type)
                        && fx.Lengths.TryGetValue(type, out var erLengths) && erLengths.Contains(length))
                        pooledLengths[type] = length;
        }
        // The additive layers DS3 has a clip for and the character now plays it (ChrTae.AdditiveType).
        var layers = Enumerable.Range(0, ChrTae.LayerCount).Where(l => (0, ChrTae.FirstLayerClip + l) is var clip && chosen.TryGetValue(clip, out var from) && from == clip).ToHashSet();
        if (layers.Count > 0)
            notes.Add($"DS3 clips layered on top of the body's moves: {string.Join(", ", layers.Order().Select(l => $"a000_{ChrTae.FirstLayerClip + l:D6}"))}");
        // DS3's engine shows every footfall's dust by itself, Elden Ring's only where a move says so (Footfalls).
        List<Footfalls.Foot> feet = [];
        if (stage > Stage.Moves)
            try { feet = Footfalls.Feet(FLVER2.Read(BND4.Read(ds3.Read($"/chr/c{x:D4}.chrbnd.dcx")).Files.First(f => FLVER2.Is(f.Bytes)).Bytes)); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"footsteps: DS3's model not read, its steps raise no dust ({Describe(ex)})"); }
        List<string> fallsUnread = [];
        var falls = feet.Count > 0 ? Footfalls.OfAll(cache, ds3Hkx, ds3SkeletonFile.Bytes, feet, out fallsUnread) : [];
        int fallsAdded = 0;
        // The template file that holds each DS3 animation (a file filled with DS3's move of its own ID first).
        var holders = SameIdHolders(chosen, k => moves[k].Hkx);
        int repointed = 0;
        foreach (var (_, (bnd, _)) in anibnds)
            foreach (var file in bnd.Files.Where(f => stage > Stage.Moves && f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
            {
                TAE tae;
                try { tae = TAE.Read(file.Bytes); }
                catch (Exception) { continue; }
                int section = TaeSection(file.Name);
                var lengths = pooledLengths ?? tae.Animations.SelectMany(a => a.Events).GroupBy(e => e.Type)
                    .ToDictionary(g => g.Key, g => g.First().GetParameterBytes(false).Length);
                var groups = pooledGroups ?? tae.Animations.SelectMany(a => a.Events).Where(e => e.Group is not null)
                    .GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!);
                bool changed = false;
                foreach (var anim in tae.Animations)
                {
                    // The entry's events go with the animation its file now holds: DS3's entry of the same ID when
                    // that plays the same DS3 animation, else the DS3 move the file was filled with.
                    if (ErHkx(anim, section) is not { } hkxKey || !durations.TryGetValue(hkxKey, out var d) || !chosen.TryGetValue(hkxKey, out var content))
                        continue;
                    // DS3's fallback (SectionFallback): an entry DS3 plays a move of the same ID for, whose borrowed file
                    // holds another DS3 move, plays that move's file instead.
                    if (hkxKey != AnimKey(anim.ID, section) && SectionFallback(AnimKey(anim.ID, section), section, moves[content].Hkx, k => moves.TryGetValue(k, out var m) ? m.Hkx : null, holders) is { } fallback
                        && durations.TryGetValue(fallback, out var fd) && chosen.TryGetValue(fallback, out var fc)
                        && anim.MiniHeader is TAE.Animation.AnimMiniHeader.Standard std)
                    {
                        std.ImportsHKX = true;
                        std.ImportHKXSourceAnimID = fallback.Section * ChrVariants.SectionStep + fallback.Id;
                        (hkxKey, d, content) = (fallback, fd, fc);
                        repointed++;
                    }
                    // A file named after a move the character hasn't got: the one that holds the same DS3 animation under its own name instead.
                    if (borrowedOnly.Contains(hkxKey) && holders.TryGetValue(moves[content].Hkx, out var holder) && !borrowedOnly.Contains(holder)
                        && !unasked.Contains(holder) && (section == 0 || holder.Item1 == section) && anim.MiniHeader is TAE.Animation.AnimMiniHeader.Standard borrower)
                    {
                        borrower.ImportsHKX = true;
                        borrower.ImportHKXSourceAnimID = holder.Item1 * ChrVariants.SectionStep + holder.Item2;
                    }
                    var source = ChooseMove(AnimKey(anim.ID, section), ds3Additive.Contains(moves[content].Hkx) ? additiveKeys : wholeKeys) is { } own
                                 && moves[own].Hkx == moves[content].Hkx ? own : content;
                    var steps = falls.GetValueOrDefault($"a{moves[content].Hkx.Section:D3}_{moves[content].Hkx.Id:D6}.hkx");
                    fallsAdded += steps?.Count ?? 0;
                    anim.Events = ChrTae.Merge(moves[source].Events, anim, lengths, groups, d.Ds3, d.Er, session, fx?.Groups, signals, unlaid, ds3Lengths, lethal,
                        standIn: source.Item2 != AnimKey(anim.ID, section).Id, layers: layers, steps: steps);
                    if (anim.Events.Any(e => e.Type == ChrTae.OneHitType))
                        volleys.Add(AnimKey(anim.ID, section));
                    changed = true;
                    merged++;
                }
                if (changed)
                    file.Bytes = tae.Write();
            }
        foreach (var file in borrowedOnly.Count == 0 ? [] : anibnds.SelectMany(b => b.Value.Bnd.Files).Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
            try
            {
                int section = TaeSection(file.Name);
                borrowedOnly.ExceptWith(TAE.Read(file.Bytes).Animations.Where(a => !unaskedEntries.Contains(AnimKey(a.ID, section))).Select(a => ErHkx(a, section)).OfType<(int, int)>());
            }
            catch (Exception) { borrowedOnly.Clear(); }
        unasked.UnionWith(borrowedOnly);
        if (unasked.Count + unaskedEntries.Count > 0)
            foreach (var (_, (bnd, _)) in anibnds)
            {
                bnd.Files.RemoveAll(f => AnimLeaf().IsMatch(ItemText.Leaf(f.Name).ToLowerInvariant()) && unasked.Contains(LeafKey(ItemText.Leaf(f.Name).ToLowerInvariant())));
                foreach (var file in bnd.Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
                {
                    TAE tae;
                    try { tae = TAE.Read(file.Bytes); }
                    catch (Exception) { continue; }
                    int section = TaeSection(file.Name);
                    if (tae.Animations.RemoveAll(a => unaskedEntries.Contains(AnimKey(a.ID, section))) > 0)
                        file.Bytes = tae.Write();
                }
            }
        if (feet.Count > 0)
            notes.Add($"footsteps: {fallsAdded} footfalls on {falls.Count} animations raise the floor's dust, as DS3's engine does at body points {string.Join(", ", feet.Select(f => f.Dummy))}"
                      + (fallsUnread.Count > 0 ? $" ({fallsUnread.Count} animations not read: {string.Join(", ", fallsUnread.Take(5))})" : ""));
        else if (stage > Stage.Moves)
            notes.Add("footsteps: DS3's model has no foot points (400-409, 420-429); its steps raise no dust, in DS3 neither");
        if (repointed > 0)
            notes.Add($"section fallback: {repointed} template entries that borrowed another move's file now play DS3's move of their own ID (DS3 plays the base move for a section it has no move of)");
        notes.Add($"{replaced} DS3 animations ({failed} failed; {filled} are the nearest DS3 move in place of a template move DS3 has no match for, {kept} template animations kept; {additive} additive flinch files matched with DS3 additive clips only), {merged} moves with DS3 events"
                  + (signals.Count > 0 ? $"; DS3 events kept that the template has no event of (ChrTae.ReadAlike): {string.Join(" ", signals.OrderBy(p => p.Key).Select(p => $"{p.Key}x{p.Value}"))}" : "")
                  + (volleys.Count > 0 ? $"; blows and volleys that hurt once, as in DS3: {string.Join(", ", volleys.Select(v => $"a{v.Section:D3} {v.Id}"))}" : "")
                  + (unlaid.Count > 0 ? $"; DS3 event types the template lays out differently or lacks, dropped: {string.Join(" ", unlaid.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Take(8).Select(p => $"{p.Key}x{p.Value}"))}" : "")
                  + (lethal.Count > 0 ? $"; kill/disappear JumpTables of DS3 moves standing in for another move left off: {string.Join(" ", lethal.OrderBy(p => p.Key).Select(p => $"JT{p.Key}x{p.Value}"))}" : ""));
        // RULE 4: DS3's own moves that found no place (no template move of their ID, no family ChrMoves adds states
        // for): the character can't play them, whatever DS3's AI or map scripts ask for.
        if (stage == Stage.All && LostMoves(moves, wholeKeys, chosen.Values) is { Count: > 0 } lost)
            notes.Add($"{lost.Count} DS3 moves with no place in the template (not playable): {LostSummary(lost)}");
        // The character's graph: Elden Ring's full one, trimmed to the moves the character now has (ChrGraphTrim).
        var stateOnly = new List<ChrMoves.Added>();
        if (playable is not null && binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var trimBehbnd))
            try
            {
                var entries = new List<((int, int) Key, (int, int)? File, (int, int)? Borrows)>();
                foreach (var file in anibnds.SelectMany(b => b.Value.Bnd.Files).Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)))
                {
                    int section = TaeSection(file.Name);
                    foreach (var anim in TAE.Read(file.Bytes).Animations)
                        entries.Add((AnimKey(anim.ID, section), ErHkx(anim, section),
                            anim.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim imp ? AnimKey(imp.ImportFromAnimID, section) : null));
                }
                var files = anibnds.SelectMany(b => b.Value.Bnd.Files).Select(f => ItemText.Leaf(f.Name).ToLowerInvariant()).Where(l => AnimLeaf().IsMatch(l)).Select(LeafKey).ToHashSet();
                var has = ChrGraphTrim.Moves(entries, files);
                // Moves DS3's AI asks for as attacks that Elden Ring's graph has for another use only (the side steps
                // 6001-6003, which its own step goal asks for) keep an attack state too, as before.
                var attackMoves = ChrGraphTrim.AttackMoves(ChrGraphTrim.Full!);
                var donors = has.Where(k => k.Section == 0 && ChrMoves.IsAttack(k.Id) && attackMoves.Contains(k.Id)).Select(k => k.Id).Order().ToList();
                if (donors.Count > 0)
                    stateOnly = granted.Select(k => k.Id).Where(id => !attackMoves.Contains(id) && ChrMoves.FamilyOf(id)?.Machine == "Attack_SM" && ChrMoves.Wanted(id, true))
                        .Except(extra.Select(e => e.Id)).Select(id => new ChrMoves.Added(id, donors.MinBy(d => (Math.Abs(d - id), d)))).ToList();
                // The states ChrMoves copies for moves outside the common graph.
                has.UnionWith(extra.Concat(stateOnly).Select(e => (0, e.Donor)));
                if (ChrGraphTrim.Apply(trimBehbnd.Bnd, has) is { } graph)
                    notes.Add($"behaviour graph: cut from Elden Ring's full one to the character's own moves: {graph.States} states (the template had {graph.StatesBefore}), {graph.Clips} clips ({graph.ClipsBefore})"
                              + (graph.Gained.Count > 0 ? $"; state machines gained: {string.Join(", ", graph.Gained)}" : ""));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"behaviour graph: the template's kept, DS3 moves it has no state for can't play ({Describe(ex)})");
                stateOnly.Clear();
            }
        extra.AddRange(stateOnly);
        if (extra.Count > 0)
        {
            int states = 0;
            if (binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var behbnd))
                try { states = ChrMoves.AddStates(behbnd.Bnd, extra, notes); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"extra DS3 moves: behaviour states not added ({Describe(ex)})"); }
            bool aiMove(ChrMoves.Added e) => ChrMoves.FamilyOf(e.Id)?.Name == ChrMoves.AiMoveFamily;
            var attacks = extra.Where(e => ChrMoves.IsAttack(e.Id) && !e.FileOnly).ToList();
            var aiMoves = extra.Where(aiMove).ToList();
            var others = extra.Where(e => !ChrMoves.IsAttack(e.Id) && !aiMove(e) && !e.FileOnly).ToList();
            var ownFiles = extra.Where(e => e.FileOnly).ToList();
            notes.Add((attacks.Count > 0 ? $"{attacks.Count} DS3 attacks the template has no slot for added ({string.Join(",", attacks.Select(e => e.Id))}), " : "")
                      + (aiMoves.Count > 0 ? $"{aiMoves.Count} other moves DS3's AI asks for (phase changes) added ({string.Join(",", aiMoves.Select(e => e.Id))}), " : "")
                      + (others.Count > 0 ? $"{others.Count} DS3 poses and map-script moves added ({string.Join(",", others.Select(e => e.Id))}), " : "")
                      + (ownFiles.Count > 0 ? $"{ownFiles.Count} template moves that borrowed another clip given DS3's own ({string.Join(",", ownFiles.Select(e => e.Id))}), " : "")
                      + $"{states} behaviour states");
        }
        if (variants.Count > 0)
        {
            int clips = 0;
            if (binders.TryGetValue($"/chr/c{n:D4}.behbnd.dcx", out var behbnd))
                try { clips = ChrVariants.AddSelectorClips(behbnd.Bnd, variants); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"DS3 variant moves: behaviour clips not added ({Describe(ex)})"); }
            notes.Add($"DS3 variant moves: {variants.Count} in sections {string.Join(",", variants.GroupBy(v => v.Section).OrderBy(g => g.Key).Select(g => $"a{g.Key:D3} x{g.Count()}"))}, {clips} behaviour clips");
        }
        return replaced;
    }

    /// <summary>
    /// DS3's whole (not additive) base-section moves whose animation plays nowhere in the ported character: neither
    /// under their own ID nor as a stand-in for a template move.
    /// </summary>
    public static List<int> LostMoves(IReadOnlyDictionary<(int Section, int Id), Ds3Move> moves, IEnumerable<(int Section, int Id)> whole,
        IEnumerable<(int Section, int Id)> played)
    {
        var used = played.Where(moves.ContainsKey).Select(k => moves[k].Hkx).ToHashSet();
        return whole.Where(k => k.Section == 0 && moves.ContainsKey(k) && !used.Contains(moves[k].Hkx)).Select(k => k.Id).Distinct().Order().ToList();
    }

    /// <summary>Lost moves by block of a thousand IDs, largest first, with the first few IDs of each: "3xxx x4 (3020,3021,...)".</summary>
    public static string LostSummary(IReadOnlyList<int> lost) =>
        string.Join(" ", lost.GroupBy(id => id / 1000).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(8)
            .Select(g => $"{g.Key}xxx x{g.Count()} ({string.Join(",", g.Take(6))}{(g.Count() > 6 ? ",..." : "")})"));


    /// <summary>
    /// Replaces the new character's physics file (chrbnd cXXXX.hkx: ragdoll, hit shapes, mappers) and its hkxpwv with
    /// DS3's, mapped onto the merged skeleton the anibnd now carries (<see cref="ChrHitShapes"/>). Keeps the template's
    /// when anything is missing or doesn't convert, and says why.
    /// </summary>
    private static string PortHitShapes(Dictionary<string, (BND4 Bnd, DCX.CompressionInfo Compression)> binders, BND4 ds3Chrbnd, int n)
    {
        try
        {
            if (!binders.TryGetValue($"/chr/c{n:D4}.chrbnd.dcx", out var chr) || !binders.TryGetValue($"/chr/c{n:D4}.anibnd.dcx", out var ani))
                return "hit shapes: the template's kept (no chrbnd or anibnd)";
            static bool Physics(string name) => name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) && !ChrPort.IsClothFile(name);
            var hkx = chr.Bnd.Files.FirstOrDefault(f => Physics(f.Name));
            var ds3Hkx = ds3Chrbnd.Files.FirstOrDefault(f => Physics(f.Name));
            var skeletonFile = ani.Bnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase));
            if (hkx is null || ds3Hkx is null || skeletonFile is null)
                return $"hit shapes: the template's kept ({(hkx is null ? "template" : ds3Hkx is null ? "DS3" : "anibnd")} has no {(skeletonFile is null ? "skeleton" : "physics file")})";
            var ds3Pwv = ds3Chrbnd.Files.FirstOrDefault(f => f.Name.EndsWith(".hkxpwv", StringComparison.OrdinalIgnoreCase));
            ChrHitShapes.Result result;
            lock (AnimPort.HavokLock)
            {
                var merged = AnimPort.Container((hkRootLevelContainer)AnimPort.ReadEr(skeletonFile.Bytes, Compendium(ani.Bnd))).m_skeletons.First()!;
                result = ChrHitShapes.Convert(hkx.Bytes, ds3Hkx.Bytes, merged, ds3Pwv?.Bytes);
            }
            hkx.Bytes = result.Hkx;
            var pwv = chr.Bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".hkxpwv", StringComparison.OrdinalIgnoreCase));
            if (pwv is not null)
                pwv.Bytes = result.Pwv;
            else
                chr.Bnd.Files.Add(new BinderFile(hkx.Flags, 500, hkx.Name[..^4] + ".hkxpwv", result.Pwv));
            return result.Note;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return $"hit shapes: the template's kept ({Describe(ex)})";
        }
    }

    private static byte[]? Compendium(BND4 bnd) =>
        bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;

    /// <summary>A TAE file's section: "a00.tae"/"a000.tae" -> 0; a character's own "c1020.tae" -> 0.</summary>
    public static int TaeSection(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(ItemText.Leaf(name));
        return stem.Length > 1 && (stem[0] is 'a' or 'A') && int.TryParse(stem[1..], out var s) ? s : 0;
    }

    /// <summary>(section, animation) of a TAE animation ID, which is either the bare number or section * 1e6 + number.</summary>
    public static (int Section, int Id) AnimKey(long id, int fileSection) =>
        id >= 1_000_000 ? ((int)(id / 1_000_000), (int)(id % 1_000_000)) : (fileSection, (int)id);

    // ---- Params ----

    /// <summary>
    /// The new character's param rows: ChrModelParam (copied from the template), one NpcParam row per DS3 NpcParam
    /// row placed with it (the template's row with DS3's health and souls, the template's sound bank, and for method A
    /// DS3's attack data under its own behaviour variation). Returns how many NpcParam rows were added.
    /// </summary>
    private static int PortParams(ParamStore er, ParamStore ds3, AttackParamPort attacks, Plan plan, IReadOnlyDictionary<int, int> npcRows,
        List<string>? notes = null, DropPort? drops = null, ChrEffects? fx = null, TemplateEffects? templateFx = null,
        PARAM? ds3Phantoms = null, IReadOnlyDictionary<int, int>? knockback = null)
    {
        var npc = er.Get("NpcParam")!;
        var ds3Npc = ds3.Get("NpcParam");
        var template = npc[plan.Template.NpcParam] ?? throw new InvalidDataException($"template NpcParam {plan.Template.NpcParam} is missing");
        bool newModel = plan.Method != Method.Stats;
        // ChrModelParam is optional (a model without a row loads with the defaults) and Paramdex's def for it doesn't
        // fit Elden Ring 2.7.2 (row size 16): reading it threw before any NpcParam row was added (2026-11-07 test).
        if (newModel)
            try
            {
                if (er.Get("ChrModelParam") is { } models && models[plan.TemplateChr] is { } modelRow && models[plan.NewChr] is null)
                {
                    models.Rows.Add(CopyRow(models, modelRow, plan.NewChr));
                    models.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (notes is not null && !notes.Any(n => n.StartsWith("ChrModelParam:", StringComparison.Ordinal)))
                    notes.Add($"ChrModelParam: left out ({Describe(ex)}); the new models load with the defaults");
            }
        int added = 0;
        long? quietThreat = MusicThreatLevel(npc);
        foreach (var (ds3Id, id) in npcRows.OrderBy(r => r.Key))
        {
            if (npc[id] is not null)
                continue;
            var row = CopyRow(npc, template, id);
            // No Elden Ring battle music: the template's threat level (a field boss's starts its music) gives way to
            // the one ordinary Elden Ring enemies have. DS3's own music comes from DS3's map scripts (MapMusic).
            if (quietThreat is { } threat && Cell(row, "threatLv") is { } threatCell)
                Set(threatCell, threat);
            row.Name = $"[DS3] {ds3Npc?[ds3Id]?.Name ?? plan.Ds3.Name}" + (plan.Stage == Stage.All ? "" : $" (test {(int)plan.Stage})");
            // The test set stays on the template's row with health to spare, so it can be hit again and again.
            if (plan.Stage != Stage.All && Cell(row, "hp") is { } testHp)
                Set(testHp, TestHp);
            if (plan.Stage == Stage.All && ds3Npc?[ds3Id] is { } source)
                foreach (var field in new[] { "hp", "getSoul", "stamina", "mp" })
                    if (Cell(source, field) is { } from && Cell(row, field) is { } to)
                        Set(to, from.Value);
            // Not the template's weaknesses (Pus of Man took the Giant Beast Skeleton's).
            if (plan.Stage == Stage.All)
                ClearDamageRates(row);
            // DS3's own values in every field both games' NpcParams have (CopyDs3Fields), then DS3's stats with
            // special rules (CopyDs3Stats), and the Elden Ring-only fields that only describe the template cleared.
            if (plan.Stage == Stage.All && ds3Npc?[ds3Id] is { } statSource)
            {
                int fields = CopyDs3Fields(statSource, row);
                if (CopyDs3Team(statSource, row))
                    Interlocked.Increment(ref Ds3TeamsCopied);
                CopyDs3Stats(statSource, row);
                int cleared = ClearTemplateOnly(row) + ClearTemplateDummies(row) + SetNeutral(row);
                Footfalls.SetSize(statSource, row);
                HitEffectPort.Point(er.Get("HitEffectSfxConceptParam"), row);
                if (ChrPhantoms.Apply(ds3Phantoms, statSource, row))
                    Interlocked.Increment(ref PhantomRows);
                if (ChrDetail.Point(er.Get(ChrDetail.ParamName), statSource, row))
                    Interlocked.Increment(ref DetailRows);
                if (ChrKnockback.Point(knockback, statSource, row))
                    Interlocked.Increment(ref KnockbackRows);
                if (SetCoopScaling(statSource, row))
                    Interlocked.Increment(ref CoopScalingSet);
                Interlocked.Add(ref Ds3FieldsCopied, fields);
                Interlocked.Add(ref TemplateFieldsCleared, cleared);
                Interlocked.Increment(ref RowsWithDs3Fields);
            }
            // DS3's body on a template's row: the body capsule is DS3's size (Ariandel's wolf kept the Elden Ring wolf's).
            if (newModel && plan.Stage != Stage.Clone && ds3Npc?[ds3Id] is { } sizeSource)
            {
                CopyBodySize(sizeSource, row);
                CopyHitStop(sizeSource, row);
            }
            // DS3's model hides and shows its "#NN#" meshes (weapon and armour variants) by DS3's display masks.
            if (newModel && plan.Stage != Stage.Clone && ds3Npc?[ds3Id] is { } maskSource)
                CopyDisplayMasks(maskSource, row);
            // The new model's own animations, model and textures, not those of the character the template's row
            // refers to (OwnResources): Gundyr played the Giant Skeleton's (c3060) vanilla clips.
            if (newModel && OwnResources(row) is { Count: > 0 } swaps && notes is not null
                && !notes.Any(x => x.StartsWith($"c{plan.NewChr:D4} resources:", StringComparison.Ordinal)))
                notes.Add($"c{plan.NewChr:D4} resources: the template row's {string.Join(", ", swaps)} cleared (the model plays its own anibnd)");
            // DS3's variant (the section of moves its weapon set plays), not the template's (ChrVariants).
            if (plan.Method == Method.Full && plan.Stage == Stage.All && ds3Npc?[ds3Id] is { } variantSource)
            {
                var spEffects = er.Get("SpEffectParam");
                var taken = spEffects is null ? [] : ChrVariants.StripTemplateOffsets(row, id => spEffects[id]);
                int ds3Offset = Cell(variantSource, "animIdOffset") is { Value: not byte[] } own ? Convert.ToInt32(own.Value) : 0;
                foreach (var c in variantSource.Cells.Where(c => c.Def.InternalName.Equals("animIdOffset", StringComparison.OrdinalIgnoreCase) && c.Value is not byte[]))
                    ds3Offset = Math.Max(ds3Offset, Convert.ToInt32(c.Value));
                if (Cell(row, "animIdOffset") is { } offsetCell)
                    Set(offsetCell, Math.Max(0, ds3Offset));
                if (taken.Count > 0 && notes is not null && !notes.Any(x => x.StartsWith($"c{plan.Ds3.Chr:D4} variant:", StringComparison.Ordinal)))
                    notes.Add($"c{plan.Ds3.Chr:D4} variant: the template's animation-offset effects {string.Join(",", taken.Distinct())} taken off its rows");
            }
            // DS3's drops with DS3's chances, on any body; the staged test set keeps the template's.
            if (plan.Stage == Stage.All && ds3Npc?[ds3Id] is { } dropSource)
                drops?.Apply(dropSource, row);
            // The template's own effects (a skeleton's revival) don't come with its body (TemplateEffects).
            if (templateFx is not null && plan.Method == Method.Full && plan.Stage == Stage.All)
                templateFx.Strip(row, plan.Template.NpcParam, plan.Template.Name);
            // Nor its sheathed weapon: the weapon on/off SpEffects its think row names (13065 "weapon off" on the
            // Soldier of Godrick that Crystal Sage, Vordt, the Abyss Watchers and Friede are built on). The ported
            // think row has weapon on/off turned off (AiPort.ClearTemplateThink), so nothing would ever lift it.
            if (plan.Method == Method.Full && plan.Stage == Stage.All && er.Get("NpcThinkParam")?[plan.Template.ThinkParam] is { } templateThink
                && StripEffects(row, AiPort.WeaponStateEffects(templateThink).ToHashSet()) is { Count: > 0 } sheathed && notes is not null
                && !notes.Any(x => x.StartsWith($"c{plan.NewChr:D4} weapon state:", StringComparison.Ordinal)))
                notes.Add($"c{plan.NewChr:D4} weapon state: the template's weapon on/off effects {string.Join(",", sheathed.Distinct())} taken off its rows (DS3 has no sheathed weapon)");
            if (newModel && Cell(row, "SoundAddBankId") is { } bank && Convert.ToInt32(bank.Value) < 0)
                Set(bank, plan.TemplateChr);
            // The row goes in first: a placed or spawned character whose NpcParam row is missing crashes the game, a
            // character that keeps the template's attack data only hits like the template.
            npc.Rows.Add(row);
            added++;
            // DS3's own effects (a lantern's glow, an aura), and the character's effect binder and sound bank.
            if (fx is not null && plan.Method == Method.Full && plan.Stage == Stage.All)
                try { fx.ApplyNpc(row, ds3Npc?[ds3Id], plan); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { notes?.Add($"c{plan.Ds3.Chr:D4} {plan.Ds3.Name}: DS3 effects not added to its row ({Describe(ex)})"); }
            if (plan.Method == Method.Full && plan.Stage == Stage.All && ds3Npc?[ds3Id] is { } src && Cell(src, "behaviorVariationId") is { } ds3Var
                && Cell(row, "behaviorVariationId") is { } erVar)
            {
                try
                {
                    // DS3's rows and nothing else: every move is DS3's, and a number DS3 has no row for hits nothing there. The
                    // Elden Ring template's row used to answer it, and whoever DS3 gives no attack row at all kept the
                    // template's whole set: the ghosts of the Irithyll Knights (c1480, c1490), Rosaria, Andre, Emma, Ludleth.
                    int variation = attacks.PortVariation(Convert.ToInt32(ds3Var.Value), newVariation: plan.NewChr * 10);
                    Set(erVar, variation > 0 ? variation : attacks.NoAttacks(plan.NewChr * 10));
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    notes?.Add($"c{plan.Ds3.Chr:D4} {plan.Ds3.Name}: DS3 attacks not ported, the template's kept ({Describe(ex)})");
                }
            }
        }
        npc.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return added;
    }

    /// <summary>
    /// DS3 NpcParam fields copied onto the ported row: the same meaning in both games, renamed where Elden Ring renamed
    /// them (Paramdex defs, checked on both games' NpcParam dumps 2026-11-22). Up to 1.0.57x a ported enemy took these
    /// from its Elden Ring template: a DS3 boss staggered like the Elden Ring enemy it was built on, resisted status as
    /// that enemy did and turned at its speed. Elden Ring's sleep and madness, which DS3 lacks, stay the template's;
    /// DS3's toxic is Elden Ring's poison guard where DS3's toxic resistance is higher.
    /// </summary>
    internal static readonly (string Ds3, string Er)[] Ds3StatFields =
    [
        ("superArmorDurability", "superArmorDurability"), ("SuperArmorRecoverCorrection", "superArmorRecoverCorrection"),
        ("SuperArmorBrakeKnockbackDist", "superArmorBrakeKnockbackDist"),
        ("resistPoison", "resist_poison"), ("resistBlood", "resist_blood"), ("resistCurse", "resist_curse"), ("resistFrost", "resist_freeze"),
        ("poisonGuardResist", "poisonGuardResist"), ("bloodGuardResist", "bloodGuardResist"), ("curseGuardResist", "curseGuardResist"),
        ("turnVellocity", "turnVellocity"),
    ];

    /// <summary>
    /// DS3 NpcParam fields whose Elden Ring name differs by more than case and underscores (Paramdex DS3
    /// NPC_PARAM_ST vs Elden Ring NpcParam, compared field by field 2026-11-24). Keys and values are normalised
    /// (<see cref="NormField"/>).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> Ds3NpcRenames = new Dictionary<string, string>
    {
        ["networkwarpdisp"] = "networkwarpdist", ["staminarecoverbaseval"] = "staminarecoverbasevel",
        ["mprecoverbaseval"] = "mprecoverbasevel", ["falldamagedamp"] = "falldamagedump", ["parrydefense"] = "parrydefence",
        ["disableintiliazedead"] = "disableinitializedead", ["basictoughnessvalue"] = "toughness",
        ["resistfrost"] = "resistfreeze",
        // What a character is made of: the hit sound and what flies off it (HitEffectPort). There are two materials (skin
        // and armour), each with one for its weak spots. Paramdex's names for DS3's four are misplaced. Both programs read the
        // two of a kind in one function (DS3 +0x8abd12 and +0x9d6fd0, Elden Ring +0xd43cc0 and +0xd43cf0): DS3's 0x164 and
        // 0x16C are Elden Ring's materials 1 and 2 (0x16C, 0x174), its 0x132 and 0x168 their weak spots (0x136, 0x170), and
        // the values agree (109 flesh, 110 flesh's weak spot, 106 metal, 139 nothing). Up to 1.0.1218 they went by name, so
        // every hit on a ported enemy looked and sounded like one on a weak spot, and one on armour like one on flesh.
        ["submaterial"] = "materialse1", ["submaterialsfx"] = "materialsfx1", ["submaterialweak"] = "materialse2",
        ["submaterialsfxweak"] = "materialsfx2", ["material"] = "materialseweak1", ["materialsfx"] = "materialsfxweak1",
        ["materialweak"] = "materialseweak2", ["materialsfxweak"] = "materialsfxweak2",
        // What a character takes of each kind of damage. Paramdex calls DS3's fields "regainRate", but they are its damage
        // rates: the function that hands them to the damage formula is the same in both programs (2026-12-24, DS3 1.15.2
        // +0x637b00, Elden Ring 2.7.2 +0x68ae70), and DS3's weaknesses are in them (Pus of Man 1.88 fire, Lothric Knight
        // 1.33 lightning, Nameless King 0.17 lightning, Demon Prince 0.22 fire). Up to 1.0.1187 every ported
        // enemy took all kinds alike.
        ["regainratephysneutral"] = "neutraldamagecutrate", ["regainratephysslash"] = "slashdamagecutrate",
        ["regainratephysblow"] = "blowdamagecutrate", ["regainratephysthrust"] = "thrustdamagecutrate",
        ["regainratemagic"] = "magicdamagecutrate", ["regainratefire"] = "firedamagecutrate",
        ["regainratethunder"] = "thunderdamagecutrate", ["regainratedark"] = "darkdamagecutrate",
        // How long poise takes to come back (DS3 +0x9efa1a, Elden Ring +0x487b3d: the same function, 1 + the field).
        ["gamesystemparamcorrection"] = "toughnessrecovercorrection",
        // The kinds of enemy some weapons are made against: each kind a row is multiplies in the weapon's rate for it (DS3
        // +0x8864af, Elden Ring +0x3e9dfc). DS3's four are demons, the reanimated, hollows and the Abyss's; Elden Ring's
        // A is its voidborn, B its undead, C and D its dragons, and E and F are on none of its characters. By name DS3's
        // hollows were voidborn and the Abyss's undead. WeaponPort.WeakRates gives DS3's weapons the same kinds.
        ["isdemon"] = "isweaka", ["isweaksaint"] = "isweakb", ["isweaka"] = "isweakf", ["isweakb"] = "isweake",
        // Fields Paramdex names wrongly in DS3 (2026-12-24). From 0x100 to 0x15b every DS3 field sits 4 bytes before Elden
        // Ring's (bits and all), from 0x170 to 0x223 8 bytes; these were the ones whose name said otherwise, and both
        // programs read each pair the same way. DS3's 0x149 bit 4, set on 790 of its 1,077 rows, is "shake the controller
        // when hit" (DS3 1.15.2 +0x9d0070, Elden Ring 2.7.2 +0x44febd). By name it became Elden Ring's isSoulGetByBoss,
        // which means "a boss: his souls come with the boss reward" (+0x595a97), and a row with it gives nothing when
        // killed (+0x652cc5): no souls and no wisps flying to the player from 601 kinds of ported enemy. DS3's own bit for
        // that is 0x159 bit 0 (+0x485805 and +0x899286).
        ["issoulgetbyboss"] = "ishitrumble", ["ismultmodeboss"] = "issoulgetbyboss",
        ["ismultilingual"] = "issmoothturn",            // 0x149 bit 5: +0x3cfe96, +0x322c60
        ["maxankleangle"] = "darkguardcutrate",         // 0x1bc: +0x637320, +0x68a690
        ["subnpctype"] = "freezeguardresist",           // 0x1da: 0, 60, 75, 80... on the rows that guard
        ["footankle"] = "maxanklepitchangle",           // 0x1d4: how far a foot tilts to the ground (+0x9a2f9f, +0x4198c2)
        ["behmemsize"] = "isuselowhitfootik",           // 0x159 bit 2: the giants', dragons' and big demons' feet
        ["unk4"] = "iscalculatepvpdamage",              // 0x159 bit 3: +0x633385, +0x684092
        // The size of the texture blood, water and dirt are painted on (256 for most, 64 to 128 for small ones; +0x8aa092,
        // +0x4cfa61), and the model detail from which cloth stands still (-1 on nearly all: never; +0x88f0f2, +0x3f2b82).
        ["staminaguarddefval"] = "paintrendertargetsize", ["subclothupdateoffset"] = "clothofflodlevel",
        // Turning round by walking an arc instead of on the spot: the kind (0x158), from how far off the target (0x15c: 999
        // on rows of kind 0 in both games) and "always, with no way there either" (0x148 bit 7). DS3 gives kind 1 to its
        // Old Demon King, demons, Storm King, Sandworm, Dancer and walking mimics, all of them with the "always" bit (and
        // nobody else has it), and to Vordt from 8 m. They stood and turned like tops: 0 was set on every ported row.
        ["turnvelocitytype"] = "specialturntype", ["subturnvelocity"] = "specialturndistancethreshold",
        ["isenabledropsoulcapture"] = "doesalwaysusespecialturn",
        // How far a body leans with the slope it stands on (+0x8aaac0; Elden Ring +0x3c76e0). The rest of that rule is
        // among NeutralFields.
        ["maxundurationang"] = "forwardundulationlimit",
        // The cone under a huge character in which it can't be locked on to (0x220): Yhorm 20, the Old Demon King 50, the
        // Storm King and Oceiros 25, Midir and Aldrich 90.
        ["lockcorrection"] = "disablelockonang",
        // Flask charges a kill gives back: how many (EstusFlaskParamId, a row of HP and MPEstusFlaskRecoveryParam, whose
        // rows 1001, 1002 and 5000 are the same in both games), and the chances out of 10,000 for the two flasks together,
        // the red and the blue one, and what each miss adds. Paramdex calls DS3's chances "RestoreId", but one function
        // rolls them in both programs (DS3 1.15.2 +0x625910, Elden Ring 2.7.2 +0x679270). Most DS3 enemies have 3 %,
        // knights 15 %, some casters 40 % for the blue one. Up to PR 639 no ported enemy gave any back.
        ["estusflaskparamid"] = "estusflaskrecoveryparamid", ["hp&mprestoreid0"] = "estusflasklotpoint",
        ["hprestoreid0"] = "hpestusflasklotpoint", ["mprestoreid0"] = "mpestusflasklotpoint",
        ["hp&mprestoreid1"] = "estusflaskrecoveryfailedlotpointadd", ["hprestoreid1"] = "hpestusflaskrecoveryfailedlotpointadd",
        ["mprestoreid1"] = "mpestusflaskrecoveryfailedlotpointadd",
    };

    /// <summary>
    /// Shared fields that keep the template's value (normalised names; a trailing '*' is a prefix): the ones another
    /// step sets (health and souls by stage, attacks, variant offset, effects, name, body capsule, display masks, drops),
    /// ones that number something differently in the two games (the team, which <see cref="CopyDs3Team"/> takes from DS3 where
    /// it means the same; the detail distances, which are <see cref="ChrDetail"/>'s; knockback
    /// and model-swap rows; DS3's resident SpEffect IDs). Whether other characters' cloth collides with the body and how
    /// far off its own is worked out are DS3's, as the cloth is (<see cref="ClothPort"/>). The movement type and the rates of the numbered and weak body parts are DS3's: both programs
    /// switch on the same movement types (DS3 1.15.2 +0x409d70 and +0x9db592, Elden Ring 2.7.2 +0x2c1de0 and +0x46051c; Elden
    /// Ring only adds 13), and the hit shapes are DS3's with their part numbers (<see cref="ChrHitShapes"/>; both games'
    /// heads are part 31). DS3's 0 deactivate distance would mean 0 m in
    /// Elden Ring, whose "use the default" is -1. DS3's hitOffset is left out: Paramdex doesn't say whether it is
    /// Elden Ring's display offset (hitYOffset) or a capsule offset, and a wrong guess floats or sinks the model.
    /// </summary>
    internal static readonly string[] TemplateKeptFields =
    [
        "behaviorvariationid", "aithinkid", "nameid", "hp", "mp", "getsoul", "stamina", "humanitylotid", "gameclearspeffectid",
        "animidoffset", "ghostmodelid", "defaultlodparamid", "knockbackparamid", "teamtype", "npctype", "drawtype",
        "vowtype0", "hitheight", "hitradius", "deactivatedistance", "lockcamparamid", "resisttoxic", "toxicguardresist",
        "speffectid*", "dbgbehavior*", "normalchange*", "modeldispmask*", "itemlotid*",
    ];

    /// <summary>Rows whose DS3 team <see cref="CopyDs3Team"/> took (for the summary line).</summary>
    public static int Ds3TeamsCopied;

    /// <summary>Rows with DS3's phantom colours (<see cref="ChrPhantoms"/>, for the summary line).</summary>
    public static int PhantomRows;

    /// <summary>Rows with DS3's detail and draw distances (<see cref="ChrDetail"/>, for the summary line).</summary>
    public static int DetailRows;

    /// <summary>Rows that hits slide back as in DS3 (<see cref="ChrKnockback"/>, for the summary line).</summary>
    public static int KnockbackRows;

    /// <summary>
    /// The teams that mean the same in both games: each program's table of who fights whom (DS3 1.15.2 +0x45b7660, 34
    /// teams; Elden Ring 2.7.2 +0x3b1f0e0, 79 teams) gives them the same answer against each other. Only 30 differs, and
    /// only for DS3's objects. Teams 8 to 12 and 23 are nobody's friend or enemy in DS3 (bonfires), and Elden Ring gave
    /// those numbers to others.
    /// </summary>
    internal static bool SharedTeam(int team) => team is >= 1 and <= 7 or >= 13 and <= 22 or >= 24 and <= 33;

    /// <summary>
    /// The DS3 row's team, when it means the same in Elden Ring (<see cref="SharedTeam"/>). DS3 team 29 "Arena"
    /// fights everyone; Elden Ring puts its Colosseum rows 41009200 / 57009200 on 29; 24 Darkwraiths and Lycanthropes,
    /// who fight the other enemies; 7 bosses; 2 white phantoms; 33 crabs and grave wardens. The rows kept the
    /// template's team (6 for most), so the Abyss Watchers' red-eyed add (DS3 304002, team 29) fought on the boss's
    /// side like the others instead of turning on the main Watcher (1.0.973 playtest, built row 70860002 on team 6).
    /// Teams none of Elden Ring's own rows is on (13, 15-18, 31, 32) kept the template's as well at first, though its
    /// table still has them: the Undead Settlement's naked hollows (15) among them.
    /// Team names: DS3 Cheat Engine table by igromanru (Dark-Souls-III-Cheat-Engine-Guide, archive DS3_v1.2.4_2020.CT).
    /// </summary>
    public static bool CopyDs3Team(PARAM.Row ds3, PARAM.Row er)
    {
        int team = Maps.PeopleArmour.Cell(ds3, "teamType");
        if (!SharedTeam(team) || Maps.PeopleArmour.Cell(er, "teamType") == team)
            return false;
        return Maps.PeopleArmour.SetCell(er, "teamType", team);
    }

    /// <summary>A field name without case or underscores ("resist_poison" = DS3 "resistPoison").</summary>
    internal static string NormField(string name) => name.Replace("_", "").ToLowerInvariant();

    internal static bool TemplateKept(string normalised) =>
        TemplateKeptFields.Any(k => k.EndsWith('*') ? normalised.StartsWith(k[..^1], StringComparison.Ordinal) : normalised == k);

    /// <summary>Totals over the port (for the summary line): DS3 fields copied, template-only fields cleared, rows.</summary>
    public static int Ds3FieldsCopied, TemplateFieldsCleared, RowsWithDs3Fields;

    /// <summary>
    /// Every field both games' NpcParams have, by name ignoring case and underscores plus <see cref="Ds3NpcRenames"/>,
    /// takes DS3's value, except <see cref="TemplateKeptFields"/>. Up to 1.0.6xx only the dozen fields of
    /// <see cref="Ds3StatFields"/> did: the other ~110 shared fields stayed the Elden Ring template's, so a ported enemy
    /// sounded and sparked like the template when hit (defence materials), guarded, parried, staggered and fell like it
    /// (guard angle and cut rates, parry and flick values, knockback, toughness, fall damage), weighed what it weighed,
    /// locked on from its distance and burned with its fire size. A value that doesn't fit the Elden Ring field
    /// (a DS3 -1 in an unsigned field) leaves the template's. Returns how many fields were copied.
    /// </summary>
    public static int CopyDs3Fields(PARAM.Row ds3, PARAM.Row er)
    {
        var targets = er.Cells.GroupBy(c => NormField(c.Def.InternalName)).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        int copied = 0;
        foreach (var group in ds3.Cells.GroupBy(c => NormField(c.Def.InternalName)).Where(g => g.Count() == 1))
        {
            var key = Ds3NpcRenames.GetValueOrDefault(group.Key, group.Key);
            if (key.StartsWith("pad", StringComparison.Ordinal) || key.Contains("reserve") || TemplateKept(group.Key) || TemplateKept(key)
                || !targets.TryGetValue(key, out var to))
                continue;
            var from = group.Single();
            if (from.Value is null or byte[] || to.Value is null or byte[])
                continue;
            // Whole numbers go into whole-number fields only (a float rate into a byte would round to 0 or 1); a whole
            // number may go into a float field (DS3's s16 super armour is Elden Ring's f32).
            if (IsFloat(from.Value) && !IsFloat(to.Value))
                continue;
            try
            {
                var value = Convert.ChangeType(from.Value, to.Value.GetType());
                if (!Equals(value, to.Value))
                    to.Value = value;
                copied++;
            }
            catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException) { }
        }
        return copied;
    }

    private static bool IsFloat(object v) => v is float or double;

    /// <summary>
    /// Elden Ring-only NpcParam fields that only describe the template character: when it appears (time of day,
    /// weather), an asset it carries, its spirit shader, its footprint effects and decals, its resident material
    /// effects, its summon icon and role name, the item a Sleep hit drops, a tutorial flag its death sets, and its
    /// being a dragon (isWeakC and D; see <see cref="Ds3NpcRenames"/>). DS3 has none of these, so the ported row goes back to the field's
    /// default instead of keeping the template's. Returns how many fields changed.
    /// </summary>
    internal static readonly string[] TemplateOnlyFields =
    [
        "chrActivateConditionParamId", "loadAssetId", "phantomShaderId", "WanderGhostPhantomId",
        "autoFootEffectSfxId", "autoFootEffectDecalBaseId1", "autoFootEffectDecalBaseId2", "autoFootEffectDecalBaseId3",
        "residentMaterialExParamId00", "residentMaterialExParamId01", "residentMaterialExParamId02", "residentMaterialExParamId03",
        "residentMaterialExParamId04", "faceIconId", "roleNameId", "sleepCollectorItemLotId_enemy", "sleepCollectorItemLotId_map",
        "chrDeadTutorialFlagId", "isWeakC", "isWeakD", "materialVariationValue", "materialVariationValue_Weak",
    ];

    /// <summary>
    /// NpcParam fields that make a character use another character's resources (Paramdex: normalChangeAnimChrId
    /// "replace the animations with the anibnd of this ID", RetargetReferenceChrId "the character referenced for motion
    /// retargeting", normalChangeTexChrId / normalChangeModelId / normalChangeResouceId the same for textures, model and
    /// resources; -1 = the character's own, the vanilla default). The port copied the template's row, so 221 of 585
    /// ported rows inherited a RetargetReferenceChrId (3060 x82, 4350 x33, 4310 x23, 3450 x19, 3000 x18, 3660 x17...),
    /// and those enemies played the referenced character's vanilla clips instead of the DS3 clips in their own binders;
    /// every clip the port added (Gundyr's 30001/30002 kneel and 3014, the High Wall hollows' 700s, phase changes
    /// 1500/1600) did nothing, because the referenced character has no such file. Proven on Gundyr (rows
    /// 71120000/71120001: RetargetReferenceChrId 3060, normalChangeTexChrId 3060): other bytes in our c7112_div00 3012
    /// changed nothing, the same in a copy of vanilla c3060_div00 did, and with both fields -1 he kneels on load and
    /// swings DS3's swing (probes 11-13, reports/boss-start).
    /// </summary>
    internal static readonly string[] ResourceSwapFields =
        ["normalChangeAnimChrId", "RetargetReferenceChrId", "normalChangeModelId", "normalChangeTexChrId", "normalChangeResouceId"];

    /// <summary>
    /// A ported model ships its own anibnd, skeleton, model and textures: every <see cref="ResourceSwapFields"/> field
    /// that points at another character goes back to -1. Returns "field=old" for each one changed.
    /// </summary>
    public static List<string> OwnResources(PARAM.Row row)
    {
        var changed = new List<string>();
        foreach (var name in ResourceSwapFields)
        {
            if (Cell(row, name) is not { Value: not null and not byte[] } cell)
                continue;
            long value = Convert.ToInt64(cell.Value);
            if (value == -1)
                continue;
            changed.Add($"{name}={value}");
            Set(cell, -1);
        }
        return changed;
    }

    /// <summary>Takes the given SpEffects off a row's spEffectID slots (the rest move up); returns those taken.</summary>
    public static List<int> StripEffects(PARAM.Row row, IReadOnlySet<int> effects)
    {
        var taken = new List<int>();
        if (effects.Count == 0)
            return taken;
        var kept = new List<int>();
        for (int k = 0; k < TemplateEffects.Slots; k++)
        {
            int id = ParamDefaults.Int(row, $"spEffectID{k}");
            if (id <= 0)
                continue;
            if (effects.Contains(id))
                taken.Add(id);
            else
                kept.Add(id);
        }
        if (taken.Count > 0)
            for (int k = 0; k < TemplateEffects.Slots; k++)
                ParamDefaults.Set(row, $"spEffectID{k}", k < kept.Count ? kept[k] : 0);
        return taken;
    }

    /// <summary>
    /// Elden Ring-only NpcParam fields that name the template model's dummy polys: lockGazePoint0-7 (the points the
    /// player's lock-on picks between, by dummy poly ID; -1 = the model's standard lock-on point) and
    /// overlapCameraDmypolyId. A ported character wears DS3's model, whose dummy polys of those IDs are other points or
    /// none, and DS3 has neither field (its lock-on always uses the standard point). Up to 1.0.931 the ported rows kept
    /// the template's: the Dragonslayer Armour (template c4910 Magma Wyrm) had lockGazePoint0 240 and lockGazePoint1
    /// 90, and locking on to him in his arena turned the camera to the ground (Devin's 5 Dec playtest; reports/combat-1205).
    /// Vanilla Elden Ring sets them on 44-50 of 7,045 rows, all its multi-part bosses.
    /// </summary>
    internal static readonly string[] TemplateDummyFields =
    [
        "lockGazePoint0", "lockGazePoint1", "lockGazePoint2", "lockGazePoint3", "lockGazePoint4", "lockGazePoint5",
        "lockGazePoint6", "lockGazePoint7", "overlapCameraDmypolyId",
    ];

    /// <summary>Sets every <see cref="TemplateDummyFields"/> field to -1 (Paramdex's default for all of them; the
    /// paramdef reader drops written defaults, so it is set here, not read). Returns how many changed.</summary>
    public static int ClearTemplateDummies(PARAM.Row er)
    {
        int cleared = 0;
        foreach (var name in TemplateDummyFields)
        {
            if (Cell(er, name) is not { Value: not null and not byte[] } cell || Convert.ToInt64(cell.Value) == -1)
                continue;
            Set(cell, -1);
            cleared++;
        }
        return cleared;
    }

    /// <summary>
    /// Elden Ring-only NpcParam fields that change how the character moves or takes hits, with the value that makes it
    /// act as DS3's engine does (what DS3 does without the field). Up to 1.0.1110 the ported rows kept the template's.
    /// <list type="bullet">
    /// <item>saRecoveryRate: both games wait (1 + superArmorRecoverCorrection) x 5 s after a stance hit; DS3 then gives all
    /// of it back at once, Elden Ring 45 x this rate per second (read in both programs, 2026-12-24: Elden Ring 2.7.2
    /// 0x47F040, DS3 1.15.2 0x8A8B40). At the usual 0.29 a boss got 13 a second back, so his stance broke sooner.</item>
    /// <item>retargetMoveRate: scales the ground its moves cover (1.3 on the Carthus swordsmen and the Ghrus, 0.85 on the
    /// dogs) when its clips are retargeted from another character's; the port plays its own.</item>
    /// <item>isSkipWeakDamageAnim: no flinch from a hit on a weak part.</item>
    /// <item>sideUndulationLimit: a DS3 body leans forward and back with the slope it faces and never sideways (DS3
    /// +0x8aaac0 takes the ground's direction in the plane of up and ahead only, up to maxUndurationAng). Elden Ring has a
    /// second angle for sideways: skeletons on a stair leaned up to 30 degrees to the side.</item>
    /// <item>undulationCorrectGain: how fast it leans, a tenth of the way each step in DS3 (the 0.1 at +0x3d7ed70), which is
    /// also Elden Ring's usual value.</item>
    /// <item>isUseFootIKNormalByUnduration, useUndulationAddAnimFB: Elden Ring's leaning by where the feet landed, or by
    /// a lean animation of its own; DS3 leans by the ground under the body.</item>
    /// <item>resistCorrectId_*: Elden Ring makes an enemy harder to poison, bleed or freeze each time it has worked
    /// (ResistCorrectParam). DS3's program knows no such table: its enemies bleed as easily the fifth time.</item>
    /// <item>lockScoreOffset: how readily the lock-on picks it (the skeletons' template +100, the crabs' -40).</item>
    /// <item>isRideAtkTarget: takes more from attacks on horseback (the Deacons had it).</item>
    /// <item>isStealthTarget: Elden Ring deals 1.2 times the damage (GameSystemCommonParam +0x18, times the weapon's
    /// stealthAtkRate; stance damage too) to an enemy that has not noticed the player yet (Elden Ring 2.7.2 +0x447ec7 and
    /// +0x47e6bb). DS3's program has no such rule and its GameSystemParam no such number.</item>
    /// </list>
    /// </summary>
    internal static readonly (string Field, double Value)[] NeutralFields =
    [
        ("saRecoveryRate", 99), ("retargetMoveRate", 1), ("isSkipWeakDamageAnim", 0),
        ("sideUndulationLimit", 0), ("undulationCorrectGain", 0.1), ("isUseFootIKNormalByUnduration", 0), ("useUndulationAddAnimFB", 0),
        .. new[] { "poison", "disease", "blood", "curse", "freeze", "sleep", "madness" }.Select(status => ($"resistCorrectId_{status}", -1d)),
        ("lockScoreOffset", 0), ("isRideAtkTarget", 0), ("isStealthTarget", 0),
    ];

    /// <summary>Sets every <see cref="NeutralFields"/> field; returns how many changed.</summary>
    public static int SetNeutral(PARAM.Row er)
    {
        int changed = 0;
        foreach (var (name, value) in NeutralFields)
        {
            if (Cell(er, name) is not { Value: not null and not byte[] } cell
                || Equals(cell.Value, Convert.ChangeType(value, cell.Value.GetType())))
                continue;
            Set(cell, value);
            changed++;
        }
        return changed;
    }

    public static int ClearTemplateOnly(PARAM.Row er)
    {
        int cleared = 0;
        foreach (var name in TemplateOnlyFields)
        {
            if (Cell(er, name) is not { Value: not null and not byte[] } cell)
                continue;
            object? value;
            try { value = Convert.ChangeType(cell.Def.Default ?? 0, cell.Value.GetType()); }
            catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException) { continue; }
            if (Equals(value, cell.Value))
                continue;
            cell.Value = value;
            cleared++;
        }
        return cleared;
    }

    /// <summary>Copies <see cref="Ds3StatFields"/> and the name (NameId -> nameId at MapText.Name) from the DS3 row.</summary>
    public static int CopyDs3Stats(PARAM.Row ds3, PARAM.Row er)
    {
        int copied = 0;
        foreach (var (from, to) in Ds3StatFields)
            if (Cell(ds3, from) is { Value: not null and not byte[] } source && Cell(er, to) is { } target)
            {
                Set(target, source.Value);
                copied++;
            }
        if (Cell(ds3, "toxicGuardResist") is { Value: not null and not byte[] } toxic && Cell(er, "poisonGuardResist") is { } poison
            && Convert.ToDouble(toxic.Value) > Convert.ToDouble(poison.Value))
            Set(poison, toxic.Value);
        // DS3's lock-on camera, or none (-1, the default camera) when DS3's row has none: the template's own is an Elden
        // Ring boss's framing (Yhorm and the Cathedral giant kept the Troll's 4600 up to 1.0.931).
        if (Cell(ds3, "lockCamParamId") is { Value: not null and not byte[] } cam && Cell(er, "lockCameraParamId") is { } erCam)
            Set(erCam, Convert.ToInt32(cam.Value) > 0 ? LockCams.Id(Convert.ToInt32(cam.Value)) : -1);
        if (Cell(ds3, "NameId") is { Value: not null and not byte[] } name && Convert.ToInt64(name.Value) > 0 && Cell(er, "nameId") is { } erName)
        {
            Set(erName, Maps.MapText.Name(Convert.ToInt64(name.Value)));
            copied++;
        }
        return copied;
    }

    /// <summary>
    /// The threat level that starts no music: the one most of Elden Ring's NpcParam rows have (its ordinary enemies;
    /// Paramdex's default for threatLv is 1). Elden Ring starts its field battle music from a character's threatLv
    /// (the "NPC Threat Level" of its event instructions "IF Field Battle BGM Active" and "Set Field Battle BGM Heat
    /// Up"), and every ported row is a copy of its template's, so an enemy built on a field boss played that boss's
    /// music in the DS3 maps (Devin's 2026-11-19 report). Null when the param has no such field.
    /// </summary>
    public static long? MusicThreatLevel(PARAM npc)
    {
        var counts = new Dictionary<long, int>();
        foreach (var row in npc.Rows)
            if (Cell(row, "threatLv") is { Value: not null and not byte[] } cell)
            {
                long v = Convert.ToInt64(cell.Value);
                counts[v] = counts.GetValueOrDefault(v) + 1;
            }
        return counts.Count == 0 ? null : counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key).First().Key;
    }

    /// <summary>Rows whose template scaled for co-op partners like another kind of enemy than DS3's row says.</summary>
    public static int CoopScalingSet;

    /// <summary>
    /// How much stronger an enemy gets for each co-op partner. Both games name a MultiPlayCorrectionParam row in NpcParam
    /// (Elden Ring's multiPlayCorrectionParamId, DS3's MultiPlayCorrectionId), which names an effect for one, two and three
    /// partners, and both number the kinds alike: 100 ordinary enemies (health x1.25, 1.35, 1.5 in both games), 200 strong
    /// ones (DS3 1.25, 1.4, 1.5; Elden Ring 1.3, 1.5, 1.6), 300 bosses, applied when the fight starts (DS3 1.5, 2, 2.3;
    /// Elden Ring 1.6, 2.3, 2.7; both also cut the stance damage they take to 0.6, 0.35, 0.25), -1 nobody. DS3 has rows 301 to
    /// 339 for single bosses besides. They are kind 300 here, but for two whose health one partner doesn't raise at all: the
    /// crowd of Deacons (305: x1, 1.3, 1.5) and the King of the Storm (320: x1, 1.2, 1.5) are nearest to 100.
    /// <para>Up to PR 639 this said DS3 had no such field, and a ported row kept its template's kind: 178 of 607 scaled as
    /// another kind than in DS3: every Mimic took on a boss's health, Slave Knight Gael only a strong enemy's, and the
    /// skeletons of the Catacombs were strong enemies (build b1224c).</para>
    /// <para>The numbers stay Elden Ring's own rows on purpose: online play goes through Seamless Co-op, whose settings
    /// file has its own share for enemies and for bosses, and what it goes by is not published.</para>
    /// </summary>
    /// <returns>The Elden Ring row for a DS3 one.</returns>
    public static int CoopScaling(int ds3) => ds3 switch { < 100 => -1, < 200 or 305 or 320 => 100, < 300 => 200, _ => 300 };

    /// <summary>Puts DS3's kind of co-op scaling (<see cref="CoopScaling"/>) on a ported row; whether its template's was another.</summary>
    public static bool SetCoopScaling(PARAM.Row ds3, PARAM.Row row)
    {
        if (Cell(ds3, "MultiPlayCorrectionId") is not { Value: not null and not byte[] } from
            || Cell(row, "multiPlayCorrectionParamId") is not { Value: not null and not byte[] } to)
            return false;
        int kind = CoopScaling(Convert.ToInt32(from.Value));
        if (Convert.ToInt32(to.Value) == kind)
            return false;
        Set(to, kind);
        return true;
    }

    /// <summary>The NpcParam fields Elden Ring multiplies the damage of each kind a character takes by.</summary>
    public static readonly string[] DamageRateFields =
        ["neutralDamageCutRate", "slashDamageCutRate", "blowDamageCutRate", "thrustDamageCutRate",
         "magicDamageCutRate", "fireDamageCutRate", "thunderDamageCutRate", "darkDamageCutRate"];

    /// <summary>
    /// The template's own weaknesses off a ported row (the Giant Beast Skeleton's 1.4 strike / 0.6 lightning were on the
    /// Pus of Man): Elden Ring's per-kind damage rates all 1. DS3's own go on with its other fields
    /// (<see cref="CopyDs3Fields"/>), its damage-changing effects (a phantom's 0.5) with its effects (ChrEffects.ApplyNpc).
    /// </summary>
    public static void ClearDamageRates(PARAM.Row row)
    {
        foreach (var field in DamageRateFields)
            if (Cell(row, field) is { Value: float } cell)
                Set(cell, 1f);
    }

    /// <summary>
    /// The two capsules of a character, DS3's names and Elden Ring's: the one against the map and the one other characters
    /// bump into. Paramdex calls DS3's second one subHitHeight / subHitRadius; it sits where Elden Ring's sits (0x150 and
    /// 0x154, 4 bytes before as every field there).
    /// </summary>
    internal static readonly (string Ds3, string Er)[] BodySizes =
        [("hitHeight", "hitHeight"), ("hitRadius", "hitRadius"), ("subHitHeight", "chrHitHeight"), ("subHitRadius", "chrHitRadius")];

    /// <summary>
    /// DS3's capsule sizes on a ported row (<see cref="BodySizes"/>); a size DS3 leaves at 0 stays the template's. Up to
    /// 1.0.410 the row kept the template's capsules (Ariandel's wolf: 1.2 / 0.6 for DS3's 1.7 / 0.55). After that the
    /// second one was the template's, scaled by how much the first one changed. DS3 makes it slimmer on the characters
    /// you fight up close: the Dragonslayer Armour's radius is 0.5 m inside a body of 1.5 m, the Dancer's 1.2 inside 1.8.
    /// <para>
    /// 38 huge characters (Vordt, Gundyr's Pus of Man form, the Demon Prince, Aldrich, Midir, the mimics...) are bumped into limb by
    /// limb instead: DS3's useRagdoll says that others touch the capsules on their bones (<see cref="ChrHitShapes"/>) and not
    /// that one. Elden Ring's is a group, <see cref="LimbGroup"/>. It was the template's: ten of the 38 were one round post,
    /// and the arms, cloak and weapons of others (the Dancer, the Dragonslayer Armour, Lorian, Pontiff, the skeletons)
    /// pushed the player about.
    /// </para>
    /// </summary>
    public static void CopyBodySize(PARAM.Row ds3, PARAM.Row row)
    {
        foreach (var (from, to) in BodySizes)
            if (Cell(ds3, from)?.Value is float size and > 0 && Cell(row, to) is { Value: float } cell)
                Set(cell, size);
        if (Cell(ds3, "useRagdoll") is { Value: not null } limbs && Cell(row, "chrHitGroupAndNavimesh") is { } group)
            Set(group, Convert.ToInt32(limbs.Value) != 0 ? LimbGroup : 0);
    }

    /// <summary>
    /// Whether your weapon sticks for a moment when it hits this character (hitStopType). Both programs know 0 never,
    /// 1 by one shared factor and 2 fully; DS3 also has 3, only when the hit landed on a weak point (DS3 1.15.2 +0x9d06d0).
    /// Elden Ring's function (2.7.2 +0x450320) takes every number it doesn't know for never, so blows on the
    /// Curse-rotted Greatwood's sacs, Wolnir's bracelets, the Stray Demon and the Monstrosity of Sin went through as if
    /// through air. They stick on the whole body now: Elden Ring can't tell the weak point here.
    /// </summary>
    public static void CopyHitStop(PARAM.Row ds3, PARAM.Row row)
    {
        if (Cell(ds3, "hitStopType") is { Value: not null } kind && Convert.ToInt32(kind.Value) == HitStopOnWeakPoint
            && Cell(row, "hitStopType") is { } cell)
            Set(cell, HitStopAlways);
    }

    private const int HitStopAlways = 2, HitStopOnWeakPoint = 3;

    /// <summary>
    /// Elden Ring's chrHitGroupAndNavimesh for a character others touch limb by limb. Both programs were read, and their
    /// tables of what collides with what worked out by running the code that fills them (2026-12-25): with DS3's useRagdoll the
    /// capsule goes on layer 5, which only meets other such capsules, and the limbs on layer 17, which everybody else runs into
    /// (DS3 1.15.2 +0x9db638, +0x5c7031, table +0x7d1edb). Elden Ring's group 5 does the same with its layers 9 and 39 (+0x462380,
    /// +0x3c9e85, table +0xc5f6b0); in 0 the limbs meet nobody. Its 2 and 3 are steps between, for its flying and its small
    /// characters, which DS3 doesn't have.
    /// </summary>
    internal const int LimbGroup = 5;

    /// <summary>
    /// The last safety net: every NpcParam row the maps and the F1 spawn list name exists, at least as a plain copy of
    /// the template's row (a missing row crashes the game when the character loads). Returns how many were added.
    /// An NpcParam copy gets the quiet threat level too (<see cref="MusicThreatLevel"/>): a plain copy of a field
    /// boss's row started Elden Ring's battle music on a DS3 map.
    /// </summary>
    public static int EnsureNpcRows(PARAM npc, IEnumerable<(int Template, int Row)> rows)
    {
        int added = 0;
        long? quiet = null;
        bool quietKnown = false;
        foreach (var (templateId, id) in rows)
        {
            if (npc[id] is not null || npc[templateId] is not { } template)
                continue;
            if (!quietKnown)
            {
                quiet = MusicThreatLevel(npc);
                quietKnown = true;
            }
            var row = CopyRow(npc, template, id);
            if (quiet is { } threat && Cell(row, "threatLv") is { } threatCell)
                Set(threatCell, threat);
            npc.Rows.Add(row);
            added++;
        }
        if (added > 0)
            npc.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return added;
    }

    /// <summary>An exception as one report line: type, message and the method it came from.</summary>
    public static string Describe(Exception ex)
    {
        var frame = ex.StackTrace?.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("at ", StringComparison.Ordinal)) ?? "";
        var at = frame.Length > 0 ? " " + (frame.IndexOf(" in ", StringComparison.Ordinal) is > 0 and var i ? frame[..i] : frame) : "";
        // A write's "Not all reservations filled" hides what stopped it: name that first, the reservations after.
        if (MaskedErrors.Cause(ex) is { } cause)
            return $"{Describe(cause)} (then: {ex.GetType().Name}: {(ex.Message.Length > 120 ? ex.Message[..120] + "..." : ex.Message)})";
        return $"{ex.GetType().Name}: {ex.Message}{at}";
    }

    private static PARAM.Row CopyRow(PARAM param, PARAM.Row from, int id)
    {
        var row = new PARAM.Row(id, from.Name ?? "", param.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = from.Cells[i].Value is byte[] b ? b.Clone() : from.Cells[i].Value;
        return row;
    }

    private static PARAM.Cell? Cell(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static void Set(PARAM.Cell cell, object? value)
    {
        if (value is null || cell.Value is null)
            return;
        try { cell.Value = Convert.ChangeType(value, cell.Value.GetType()); }
        catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException) { }
    }

    public static IEnumerable<string> OutputFiles(PorterContext ctx) => [ctx.ModPath(ManifestFile), ctx.ModPath(EnemyPort.ChrMap.FileName), ctx.ModPath(SpawnList.FileName)];

    internal static string Describe(Plan p) => new StringBuilder()
        .Append($"c{p.Ds3.Chr:D4} {p.Ds3.Name} -> {p.Template.Model} ({p.Template.Name}, bone match {p.BoneMatch:0.00}) as c{p.NewChr:D4}, {p.Method}")
        .ToString();
}
