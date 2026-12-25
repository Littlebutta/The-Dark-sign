using DarkSign.Porter.Havok;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's 33 gestures in Elden Ring. Archdragon Peak can't be reached without one: event 13905900 (m39, the balcony of
/// Irithyll Dungeon) waits for the player to sit there in "Path of the Dragon" (its loop puts SpEffect 4400 on the
/// player) before it plays the cutscene that leads up, and event 13205910 asks for it twice more on the Peak. Up to
/// 1.0.13xx the lines that teach a gesture (events 2003[77], talk 1:66) had no Elden Ring form and were left out, and
/// Elden Ring has no move that casts 4400.
/// <para><b>Both games' systems</b> (DS3 1.15.2, Elden Ring 2.7.2). DS3 knows a gesture by its number (0 to 34): the
/// scripts teach that number and the program holds the move and the goods row with its name. Elden Ring has a table,
/// GestureParam: the row number is the gesture, itemId its name and icon, msgAnimId its move (80000 + 10 × row). A
/// script teaches a row with 2003[71], a talk script with 1:131. The player's script puts the row number into the graph
/// variable GestureID and asks whether the move + 1 exists: if so the gesture is held (move, + 1 the loop, + 2 the end),
/// else it plays once. The graph picks the clip by GestureID from blenders with one child per gesture.</para>
/// <para><b>What becomes of each gesture.</b> Seventeen of DS3's are Elden Ring's own under another name: the poses
/// agree within 6 degrees over the whole move (<see cref="Same"/>). A save has room for 64 gestures and Elden Ring uses
/// 57, so seven more fit: <see cref="Own"/>, with DS3's moves, Path of the Dragon first. The rest have an Elden Ring
/// gesture that says the same.</para>
/// </summary>
public static class Gestures
{
    /// <summary>A DS3 gesture: the number scripts teach, its move, whether it is held (loop + 1, end + 2), its goods row.</summary>
    public sealed record Ds3Gesture(int Index, string Name, int Move, bool Held, int Goods);

    /// <summary>DS3's gestures as its program lists them (20 and 21 are unused).</summary>
    public static readonly IReadOnlyList<Ds3Gesture> Ds3 =
    [
        new(0, "Beckon", 80000, false, 9000), new(1, "Praise the Sun", 80100, false, 9007), new(2, "Point up", 80200, false, 9008),
        new(3, "Point down", 80300, false, 9009), new(4, "Duel bow", 80400, false, 9005), new(5, "Point forward", 80500, false, 9001),
        new(6, "Welcome", 80600, false, 9015), new(7, "Prostration", 80700, true, 9012), new(8, "Proper bow", 80800, false, 9013),
        new(9, "Prayer", 80900, true, 9014), new(10, "Bow", 81000, false, 9003), new(11, "Wave", 81100, false, 9006),
        new(12, "Hurrah!", 81200, false, 9002), new(13, "Jump for joy", 81300, false, 9004), new(14, "Joy", 81400, false, 9016),
        new(15, "My thanks!", 81500, false, 9017), new(16, "Rejoice", 81600, false, 9018), new(17, "Rest", 81800, true, 9019),
        new(18, "By my sword", 82400, false, 9020), new(19, "Dignified bow", 83300, false, 9021), new(22, "Curl up", 84200, true, 9023),
        new(23, "Stretch out", 84300, true, 9024), new(24, "Call over", 84400, false, 9025), new(25, "Collapse", 84500, true, 9026),
        new(26, "Quiet Resolve", 84600, false, 9027), new(27, "Patches Squat", 84700, true, 9028), new(28, "Applause", 85000, false, 9029),
        new(PathOfTheDragon, "Path of the Dragon", 85100, true, 9030), new(30, "Legion Etiquette", 85200, false, 9031),
        new(31, "Darkmoon Loyalty", 85300, true, 9032), new(32, "Sleep", 85400, true, 9033), new(33, "Toast", 85500, true, 9034),
        new(34, "Silent Ally", 85600, true, 9035),
    ];

    public const int PathOfTheDragon = 29;

    /// <summary>
    /// DS3 gestures whose move Elden Ring still has: DS3's number to Elden Ring's row. Found by playing both games' clips
    /// side by side (mean angle between 13 bones at 20 moments): 1.5 to 5.5 degrees for all of these, 12 for Rest, 14 and
    /// up for a different move.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, int> Same = new Dictionary<int, int>
    {
        [0] = 23, [2] = 21, [3] = 22, [4] = 4, [5] = 20, [8] = 1, [9] = 100, [10] = 0, [11] = 7, [12] = 50, [14] = 51, [16] = 71,
        [17] = 92, [23] = 95, [25] = 80, [27] = 90, [28] = 60,
    };

    /// <summary>
    /// The Elden Ring gesture that says the same with another move, for those a save has no room for: Warm Welcome,
    /// Jump for Joy, My Thanks!, By My Sword, As You Wish, Grovel for Mercy, Balled Up, Beckon and Casual Greeting; and
    /// where one of <see cref="Own"/> finds no room, the nearest too.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, int> Alike = new Dictionary<int, int>
    {
        [6] = 6, [7] = 41, [13] = 70, [15] = 2, [18] = 52, [19] = 10, [22] = 97, [24] = 23, [26] = 8,
        [PathOfTheDragon] = 93, [1] = 51, [33] = 51, [32] = 95, [31] = 100, [30] = 52, [34] = 100,
    };

    /// <summary>
    /// DS3 gestures that get a row of their own, most needed first, with the row number. The numbers are fixed, because
    /// a save keeps them. Elden Ring's own end at 116.
    /// </summary>
    public static readonly IReadOnlyList<(int Index, int Row)> Own = [(PathOfTheDragon, 117), (1, 118), (33, 119), (32, 120), (31, 121), (30, 122), (34, 123)];

    /// <summary>How many gestures a save has places for (Elden Ring 2.7.2).</summary>
    public const int SavePlaces = 64;

    public const string Param = "GestureParam";

    /// <summary>A gesture's move in Elden Ring: 80000 + 10 × its row, + 1 the loop, + 2 the end.</summary>
    public static int Move(int row) => 80000 + 10 * row;

    /// <summary>What the scripts teach for each DS3 gesture, once <see cref="Apply"/> has made the rows; null before (nothing is taught).</summary>
    public static IReadOnlyDictionary<int, int>? Current { get; set; }

    /// <summary>The Elden Ring gesture a DS3 script's gesture number teaches, or null.</summary>
    public static int? Row(long ds3) => ds3 is >= 0 and < 100 && Current is { } map && map.TryGetValue((int)ds3, out int row) ? row : null;

    /// <summary>
    /// Adds the rows of <see cref="Own"/> as far as a save has room and returns what each DS3 gesture teaches.
    /// <paramref name="goods"/> gives a DS3 goods row's ported row (its name and icon).
    /// </summary>
    public static Dictionary<int, int> AddRows(PARAM param, Func<int, int?> goods, List<string> lines)
    {
        var map = new Dictionary<int, int>();
        foreach (var (index, row) in Same.Concat(Alike))
            if (param.Rows.Any(r => r.ID == row))
                map[index] = row;
            else
                lines.Add($"  WARN Elden Ring's {Param} has no row {row}; DS3's {NameOf(index)} teaches nothing");
        var like = param.Rows.FirstOrDefault(r => r.ID == 91) ?? param.Rows.FirstOrDefault();
        if (like is null)
        {
            lines.Add($"  FAIL {Param} is empty");
            return map;
        }
        foreach (var (index, id) in Own)
        {
            var gesture = Ds3.First(g => g.Index == index);
            var row = param.Rows.FirstOrDefault(r => r.ID == id);
            if (row is null && param.Rows.Count >= SavePlaces)
            {
                lines.Add($"  WARN {gesture.Name}: a save has {SavePlaces} places for gestures and all are taken; DS3's scripts teach Elden Ring's {map.GetValueOrDefault(index)} instead");
                continue;
            }
            if (goods(gesture.Goods) is not { } item)
            {
                lines.Add($"  WARN {gesture.Name}: its goods row {gesture.Goods} (name and icon) was not ported (port-weapons); DS3's scripts teach Elden Ring's {map.GetValueOrDefault(index)} instead");
                continue;
            }
            if (row is null)
                param.Rows.Add(row = PeopleArmour.CopyRow(param, like, id, gesture.Name));
            MapDrawParams.Set(row, "itemId", item);
            MapDrawParams.Set(row, "msgAnimId", Move(id));
            map[index] = id;
        }
        param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return map;
    }

    private static string NameOf(int index) => Ds3.FirstOrDefault(g => g.Index == index)?.Name ?? $"gesture {index}";

    /// <summary>The port-maps step, before the scripts are converted: rows in the regulation, and <see cref="Current"/>.</summary>
    public static string Apply(PorterContext ctx)
    {
        Current = null;
        var lines = new List<string>();
        var regulation = ActionButtons.LoadRegulation(ctx);
        var items = Enemies.DropPort.PortedItems(ctx, lines);
        var map = AddRows(regulation.Get(Param), g => items.TryGetValue((Enemies.DropPort.Kind.Goods, g), out int row) ? row : null, lines);
        regulation.Save(ctx.ModPath("regulation.bin"));
        Current = map;
        var own = Own.Where(o => map.GetValueOrDefault(o.Index) == o.Row).ToList();
        return $"gestures: DS3's {map.Count} of {Ds3.Count} can be learned; {own.Count} with a row of their own ({string.Join(", ", own.Select(o => $"{NameOf(o.Index)} {o.Row}"))}), "
               + $"{Same.Count} are Elden Ring's own under another name, {map.Count - own.Count - Same.Keys.Count(map.ContainsKey)} teach the one that says the same"
               + (lines.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, lines) : "");
    }

    /// <summary>A clip a gesture of <see cref="Own"/> plays: Elden Ring's number for it, DS3's, and which part it is (0 start or whole, 1 loop, 2 end).</summary>
    public sealed record Clip(int Row, int Part, int Id, int Ds3Id, bool Held);

    /// <summary>The clips to bring over for the rows <see cref="Current"/> teaches.</summary>
    public static List<Clip> Clips(IReadOnlyDictionary<int, int>? taught)
    {
        var clips = new List<Clip>();
        foreach (var (index, row) in Own.Where(o => taught?.GetValueOrDefault(o.Index) == o.Row))
        {
            var gesture = Ds3.First(g => g.Index == index);
            for (int part = 0; part < (gesture.Held ? 3 : 1); part++)
                clips.Add(new Clip(row, part, Move(row) + part, gesture.Move + part, gesture.Held));
        }
        return clips;
    }

    // ---- The player's graph ----

    /// <summary>One of the graph's gesture blenders: which part of a gesture its children play, and whether of held ones.</summary>
    private sealed record Blender(hkbBlenderGenerator Generator, int Part, bool Held);

    private static CustomManualSelectorGenerator? Selector(hkbBlenderGeneratorChild? child) => child?.m_generator as CustomManualSelectorGenerator;

    /// <summary>
    /// The gesture blenders: every child is a selector with the move of the gesture that is its weight, all with the same
    /// part. Those that play part 0 come twice over, for held gestures (the same gestures as the loops) and for the rest.
    /// </summary>
    private static List<Blender> Blenders(IEnumerable<IHavokObject> graph)
    {
        var found = new List<(hkbBlenderGenerator Generator, int Part, HashSet<int> Rows)>();
        foreach (var b in graph.OfType<hkbBlenderGenerator>().Where(b => b.m_children.Count >= 2))
        {
            var parts = b.m_children.Select(c => Selector(c) is { } s ? s.m_animId - Move((int)MathF.Round(c!.m_weight)) : -1).Distinct().ToList();
            if (parts is [>= 0 and <= 2])
                found.Add((b, parts[0], b.m_children.Select(c => (int)MathF.Round(c!.m_weight)).ToHashSet()));
        }
        var held = found.Where(f => f.Part == 1).SelectMany(f => f.Rows).ToHashSet();
        return found.Select(f => new Blender(f.Generator, f.Part, f.Part != 0 || held.Count > 0 && f.Rows.IsSubsetOf(held))).ToList();
    }

    /// <summary>Whether the graph plays the clip already (the maps ported again onto the same player files).</summary>
    public static bool Has(IEnumerable<IHavokObject> graph, Clip clip) => graph.OfType<CustomManualSelectorGenerator>().Any(s => s.m_animId == clip.Id);

    /// <summary>
    /// Gives each blender a child per clip that belongs in it, cloned from one of its own (a held gesture from 93, whose
    /// clips are found by their own number; most of Elden Ring's go through the idle animation category, which holds
    /// other numbers). The graph has every gesture blender twice, one that runs the events and one that only shows the
    /// move; both name the clip by one internal number. Returns how many clips every blender for them now has.
    /// </summary>
    public static int AddToGraph(IHavokObject root, IReadOnlyList<Clip> clips, List<string> lines)
    {
        var all = HavokGraph.All(root);
        var strings = all.OfType<hkbBehaviorGraphStringData>().FirstOrDefault();
        var blenders = Blenders(all);
        if (strings is null || blenders.Count == 0)
        {
            lines.Add("  FAIL the player's behaviour has no gesture blenders; DS3's own gestures don't play");
            return 0;
        }
        int nextInternal = all.OfType<hkbClipGenerator>().Max(c => (int)c.m_animationInternalId) + 1, added = 0;
        foreach (var clip in clips)
        {
            var targets = blenders.Where(b => b.Part == clip.Part && b.Held == clip.Held).ToList();
            if (targets.Count == 0)
            {
                lines.Add($"  FAIL {clip.Id}: the player's behaviour has no blender for part {clip.Part} of a {(clip.Held ? "held" : "single")} gesture");
                continue;
            }
            if (nextInternal > ClipBudget.Limit)
            {
                lines.Add($"  FAIL {clip.Id}: the behaviour's animation IDs are used up ({ClipBudget.Limit})");
                continue;
            }
            string name = $"a000_{clip.Id:D6}";
            short number = checked((short)nextInternal);
            bool used = false;
            foreach (var blender in targets)
            {
                var children = blender.Generator.m_children;
                if (children.Any(c => (int)MathF.Round(c!.m_weight) == clip.Row))
                    continue; // there already
                var donor = children.FirstOrDefault(c => Selector(c) is { m_offsetType: CustomManualSelectorGenerator.OffsetType.OffsetNone }) ?? children[0]!;
                var donorSelector = Selector(donor)!;
                if (donorSelector.m_generators.OfType<hkbClipGenerator>().FirstOrDefault() is not { } donorClip)
                {
                    lines.Add($"  FAIL {clip.Id}: {donorSelector.m_name} has no clip to lay it out like");
                    continue;
                }
                var made = HavokGraph.ShallowCopy(donorClip);
                made.m_name = name + ".hkx";
                made.m_animationName = name;
                made.m_animationInternalId = number;
                // The animation list is only extended while it is still as long as the numbers.
                if (!used && strings.m_animationNames.Count == nextInternal)
                    strings.m_animationNames.Add(strings.m_animationNames.FirstOrDefault(n => n is not null && n.EndsWith(donorClip.m_animationName + ".hkx", StringComparison.OrdinalIgnoreCase)) is { } path
                        ? path[..^(donorClip.m_animationName!.Length + 4)] + name + ".hkx" : name + ".hkx");
                used = true;
                var selector = HavokGraph.ShallowCopy(donorSelector);
                selector.m_name = donorSelector.m_name?.Replace($"_{(int)MathF.Round(donor.m_weight):D3}_", $"_{clip.Row:D3}_", StringComparison.Ordinal);
                selector.m_animId = clip.Id;
                selector.m_offsetType = CustomManualSelectorGenerator.OffsetType.OffsetNone;
                selector.m_generators = [made];
                var child = HavokGraph.ShallowCopy(donor);
                child.m_weight = clip.Row;
                child.m_generator = selector;
                // The blender looks its two nearest children up by weight, so they stay in order.
                int at = children.FindIndex(c => c!.m_weight > clip.Row);
                children.Insert(at < 0 ? children.Count : at, child);
            }
            if (!used)
                continue;
            nextInternal++;
            added++;
        }
        return added;
    }

    // ---- What a gesture tells the scripts ----

    /// <summary>
    /// The SpEffects DS3's gesture moves put on the player, for the scripts that ask for them: 4400 (Path of the Dragon)
    /// and 12500 to 12503, the four moods a person nearby answers (m40 14005605). 100200 is on every gesture of both games.
    /// </summary>
    public static bool IsMark(int effect) => effect != EveryGesture && effect > 0;

    public const int EveryGesture = 100200;

    /// <summary>
    /// Elden Ring's entries for the gestures that stand for a DS3 one cast DS3's marks too, at DS3's times, so the scripts
    /// that watch for a gesture see it. Returns how many entries got one.
    /// </summary>
    public static int MarkOwn(TAE er, TAE ds3, IReadOnlyDictionary<int, int> taught, IReadOnlyDictionary<int, HashSet<int>> lengths,
        IReadOnlyDictionary<int, TAE.EventGroup> groups, Func<long, long?>? spEffect)
    {
        int marked = 0;
        var own = Own.Select(o => o.Row).ToHashSet();
        foreach (var (index, row) in taught.Where(t => !own.Contains(t.Value)).OrderBy(t => t.Key))
        {
            var gesture = Ds3.First(g => g.Index == index);
            for (int part = 0; part < 3; part++)
            {
                // A DS3 gesture that plays once can stand for a held one and the other way round: only the first part then.
                if (PlayerEventAnims.Source(er, Move(row) + part) is not { } to || part > 0 && !gesture.Held || PlayerEventAnims.Source(ds3, gesture.Move + part) is not { } from)
                    continue;
                bool any = false;
                foreach (var e in from.Entry.Events.Where(e => e.Type is 66 or 67))
                {
                    if (e.GetParameterBytes(false) is not { Length: >= 4 } p || !IsMark(BitConverter.ToInt32(p, 0)) || !lengths.TryGetValue(e.Type, out var known)
                        || known.Count == 0 || spEffect?.Invoke(BitConverter.ToInt32(p, 0)) is not { } ported || ported > int.MaxValue)
                        continue;
                    if (to.Entry.Events.Any(x => x.Type == e.Type && x.GetParameterBytes(false) is { Length: >= 4 } q && BitConverter.ToInt32(q, 0) == ported))
                        continue;
                    var bytes = new byte[known.Contains(p.Length) ? p.Length : known.Min()];
                    p.AsSpan(0, Math.Min(p.Length, bytes.Length)).CopyTo(bytes);
                    BitConverter.GetBytes((int)ported).CopyTo(bytes, 0);
                    var group = to.Entry.EventGroups.FirstOrDefault(g => g.GroupType == e.Type);
                    if (group is null)
                        to.Entry.EventGroups.Add(group = groups.TryGetValue(e.Type, out var proto) ? proto.GetClone() : new TAE.EventGroup(e.Type));
                    to.Entry.Events.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, bytes, false) { Group = group });
                    any = true;
                }
                if (any)
                    marked++;
            }
        }
        return marked;
    }
}
