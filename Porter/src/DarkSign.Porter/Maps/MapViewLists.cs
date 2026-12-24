using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's own "what you see from here" lists on every ported map: each piece and object is shown exactly where DS3 shows
/// it, and nowhere else.
/// <para>
/// <b>DS3.</b> Every collision lists the groups it shows (DispGroups), every map piece and object the groups it belongs
/// to (DrawGroups): standing on a collision shows the parts that share a group with it. A connect collision lists what
/// its neighbour shows from there, in the neighbour's own groups. DS3 hides 61 to 5,841 of a map's pieces at each
/// bonfire this way: rooms behind walls, and above all the low-detail copies and far views that stand in for a place
/// while its detail is off.
/// </para>
/// <para>
/// <b>Elden Ring</b> (read in its code, 24 Dec 2026, 2.7.2) does the same with other fields:
/// <list type="number">
/// <item>What a map shows is a list per loaded map: the number (<c>Unk2.Condition</c>) and the groups
/// (<c>Unk2.DispGroups</c>) of the collision the player stands on; for a neighbour, those of the connect collisions that
/// lead into it from there. An empty list shows nothing.</item>
/// <item>A piece or asset is shown while its FIRST list (<c>Unk1.DisplayGroups</c>, merged with the alternate one through
/// the mask) meets the map's. <b>An empty first list becomes every group: always shown.</b> Builds from 1.0.418 on wrote
/// the pieces' groups into the fourth list and left the first empty, so nothing written on a collision could ever hide
/// a piece ("Elden Ring ignores draw groups", 1.0.681, was this).</item>
/// <item>A part that isn't shown stays loaded while its draw groups (the fourth list) meet the lists of the floors
/// around the player, and is unloaded otherwise.</item>
/// <item>Characters take the first list of the collision they stand on; one that takes an empty list is switched off.</item>
/// </list>
/// </para>
/// <para>
/// <b>What is written.</b> The parts' lists are DS3's, unchanged (<see cref="Write"/>, by the layout and object steps). One
/// group no DS3 part of the map uses (<see cref="MapPlan.Always"/>; every map has at least 124) is on in every list of the
/// map, its neighbours' connects included: collisions and characters belong to it, so they behave as before, and it is
/// every collision's number. Parts carry it as a draw group too, so a hidden piece stays loaded and turning a corner
/// never waits for the disk. A floor DS3 gives no list to (its filter-24 floor copies, mostly) shows what the floors it
/// lies on show together.
/// </para>
/// <para>
/// This replaces the steps that guessed at the same thing from shapes: low-detail stand-ins and far views left out
/// (#143), the castle copies that hide while the castle is loaded (#323; never seen since #328), the room backdrops'
/// script (#301), the shell and doorway bits (#254, #434), cutscene-only pieces left out.
/// </para>
/// </summary>
public static class MapViewLists
{
    public const int Words = MapDrawGroups.Words, Groups = Words * 32;

    /// <summary>Instance numbers (name suffix) of the stand-ins that keep a left-out collision's place in the layout (<see cref="ToPlaceholder"/>).</summary>
    public const int PlaceholderInstance = 9800;

    /// <summary>How far below the collision it copies a placeholder lies.</summary>
    public const float PlaceholderDrop = 5000f;

    /// <summary>One DS3 map of the world; the floor cells only for a map this run ports.</summary>
    public sealed record MapData(MapId Ds3, MapId Er, MSB3 Msb)
    {
        public IReadOnlyList<MapWorldFloor.Cell> Floor { get; init; } = [];

        /// <summary>Collisions of closed rooms (<see cref="FreeRoomCharacters"/>).</summary>
        public IReadOnlySet<string> Rooms { get; init; } = new HashSet<string>();

        /// <summary>The pieces builds up to 1.0.111x left out or hid by script, with why (<see cref="Mode.Near"/>).</summary>
        public IReadOnlyDictionary<string, string> LeftOutBefore { get; init; } = new Dictionary<string, string>();
    }

    /// <summary>What the built layouts can be switched to without a build (<see cref="Diag"/>).</summary>
    public enum Mode
    {
        /// <summary>As built: DS3's lists, and a piece that isn't shown stays loaded.</summary>
        Stay,

        /// <summary>DS3's lists, and Elden Ring drops what isn't shown by the floors around the player.</summary>
        Drop,

        /// <summary>
        /// Everything is always shown, as before the lists, but for the far views, low copies and cutscene pieces those
        /// builds left out: they keep DS3's lists. For a build whose lists hide something they shouldn't.
        /// </summary>
        Near,

        /// <summary>Like <see cref="Near"/>, with those pieces out of the way (<see cref="PlaceholderDrop"/> below the map). For a build whose lists hide nothing.</summary>
        Old,
    }

    /// <summary>What one map's layout gets.</summary>
    public sealed class MapPlan
    {
        /// <summary>The group no DS3 part of the map uses: on in every list.</summary>
        public required int Always { get; init; }

        /// <summary>The group lists DS3's pieces and objects have, to tell them from a host part's.</summary>
        public HashSet<uint[]> PartLists { get; } = new(ListComparer.Instance);

        /// <summary>Collision -> the groups standing on it shows.</summary>
        public Dictionary<string, uint[]> Floors { get; } = new(StringComparer.Ordinal);

        /// <summary>Connect collision -> the groups its neighbour shows, in the neighbour's groups, and the neighbour's <see cref="Always"/>.</summary>
        public Dictionary<string, (uint[] Shows, int Always)> Doorways { get; } = new(StringComparer.Ordinal);

        /// <summary>Collisions DS3 gives no list, with the floors whose lists they show together (empty: every list of the map).</summary>
        public Dictionary<string, List<string>> Filled { get; } = new(StringComparer.Ordinal);
    }

    public sealed record Written(int Pieces, int Assets, int AlwaysShown, int HostLists, int Floors, int Doorways, List<string> Freed);

    private sealed class ListComparer : IEqualityComparer<uint[]>
    {
        public static readonly ListComparer Instance = new();
        public bool Equals(uint[]? a, uint[]? b) => a is not null && b is not null && a.AsSpan().SequenceEqual(b);
        public int GetHashCode(uint[] a)
        {
            var h = new HashCode();
            foreach (var w in a)
                h.Add(w);
            return h.ToHashCode();
        }
    }

    private static uint[] Copy(ReadOnlySpan<uint> groups)
    {
        var g = new uint[Words];
        groups[..Math.Min(Words, groups.Length)].CopyTo(g);
        return g;
    }

    private static void Add(uint[] to, ReadOnlySpan<uint> groups)
    {
        for (int i = 0; i < Math.Min(to.Length, groups.Length); i++)
            to[i] |= groups[i];
    }

    private static uint[] With(uint[] groups, int group)
    {
        var g = Copy(groups);
        g[group / 32] |= 1u << (group % 32);
        return g;
    }

    /// <summary>
    /// The groups DS3 draws an object by: its own and those of the part it names. 1,152 of DS3's 18,069 objects have none
    /// of their own but name the collision or piece they stand on; 83 have both, and are shown wherever either is.
    /// </summary>
    public static uint[] GroupsOf(MSB3.Part.Object o, IReadOnlyDictionary<string, uint[]> partGroups)
    {
        var g = Copy(o.DrawGroups);
        if (!string.IsNullOrEmpty(o.CollisionName) && partGroups.TryGetValue(o.CollisionName, out var named))
            Add(g, named);
        return g;
    }

    /// <summary>The draw groups of the parts an object can name (<see cref="GroupsOf"/>).</summary>
    public static Dictionary<string, uint[]> PartGroups(MSB3 ds3) =>
        ds3.Parts.Collisions.Select(c => (c.Name, c.DrawGroups)).Concat(ds3.Parts.MapPieces.Select(p => (p.Name, p.DrawGroups)))
            .GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().DrawGroups, StringComparer.Ordinal);

    /// <summary>
    /// Writes a DS3 part's groups into an Elden Ring piece or asset: the list it is shown by and the list it stays loaded
    /// by. None: both stay empty, which Elden Ring takes as always shown, like DS3.
    /// </summary>
    public static void Write(MSBE.Part.UnkStruct1? unk1, ReadOnlySpan<uint> groups) => MapDrawGroups.Set(unk1, groups, groups);

    /// <summary>
    /// Every map's lists. <paramref name="world"/> holds every DS3 map the port has a slot for, ported in this run or
    /// not: what a doorway shows is written in the neighbour's groups.
    /// </summary>
    public static Dictionary<MapId, MapPlan> Build(IReadOnlyList<MapData> world)
    {
        var ids = world.Select(m => m.Ds3).ToList();
        var plans = new Dictionary<MapId, MapPlan>();
        foreach (var m in world)
        {
            var parts = PartGroups(m.Msb);
            var lists = m.Msb.Parts.MapPieces.Select(p => Copy(p.DrawGroups)).Concat(m.Msb.Parts.Objects.Select(o => GroupsOf(o, parts)))
                .Where(g => !MapDrawGroups.IsEmpty(g)).ToHashSet(ListComparer.Instance);
            var used = new uint[Words];
            foreach (var g in lists)
                Add(used, g);
            int always = Enumerable.Range(0, Groups).FirstOrDefault(b => (used[b / 32] & (1u << (b % 32))) == 0, -1);
            if (always < 0)
                throw new InvalidDataException($"{m.Ds3}: DS3's parts use all {Groups} groups; none is left for what is always on");
            var plan = new MapPlan { Always = always };
            plan.PartLists.UnionWith(lists);
            plans[m.Ds3] = plan;
        }
        foreach (var m in world)
        {
            var plan = plans[m.Ds3];
            var own = new Dictionary<string, uint[]>(StringComparer.Ordinal);
            foreach (var c in m.Msb.Parts.Collisions.Where(c => !MapDrawGroups.IsEmpty(c.DispGroups)))
                own[c.Name] = Copy(c.DispGroups);
            var all = new uint[Words];
            foreach (var g in own.Values)
                Add(all, g);
            var under = FloorsUnder(m.Msb.Parts.Collisions.Select(c => c.Name).Where(n => !own.ContainsKey(n)).ToHashSet(StringComparer.Ordinal), own.Keys, m.Floor);
            foreach (var c in m.Msb.Parts.Collisions)
            {
                if (own.TryGetValue(c.Name, out var shows))
                {
                    plan.Floors[c.Name] = With(shows, plan.Always);
                    continue;
                }
                var floors = under.GetValueOrDefault(c.Name) ?? [];
                var sum = new uint[Words];
                foreach (var floor in floors)
                    Add(sum, own[floor]);
                plan.Floors[c.Name] = With(floors.Count > 0 ? sum : all, plan.Always);
                plan.Filled[c.Name] = floors;
            }
            foreach (var c in m.Msb.Parts.ConnectCollisions)
                if (MsbPort.ConnectTarget(c.MapID, ids) is { } to && plans.TryGetValue(to, out var next))
                    plan.Doorways[c.Name] = (With(c.DispGroups, next.Always), next.Always);
        }
        return plans;
    }

    /// <summary>How far, in floor cells, a floor without a list looks for one with a list.</summary>
    public const int NearCells = 3;

    /// <summary>
    /// The share of a list-less floor's cells another floor must lie under to count. DS3's floor copies reach a little over
    /// the edge of the floors beside theirs, and every floor counted shows its rooms on the whole copy. Measured on every
    /// DS3 map (54,000 cells of 260 copies): counting all of them shows a median of up to 604 pieces more than DS3 does at
    /// the spot, this share up to 173 (of 1,559 to 4,423 hidden), and leaves 1 cell in 100 without a piece DS3 shows there.
    /// </summary>
    public const double MinShare = 0.02;

    /// <summary>
    /// The floors with a list that each of <paramref name="without"/> lies on: under each of its cells the one nearest in
    /// height, or the nearest one around, and of those the ones under at least <see cref="MinShare"/> of the cells.
    /// </summary>
    private static Dictionary<string, List<string>> FloorsUnder(IReadOnlySet<string> without, IEnumerable<string> with, IReadOnlyList<MapWorldFloor.Cell> cells)
    {
        var listed = with.ToHashSet(StringComparer.Ordinal);
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        static (int X, int Z) Column(Vector3 at) => ((int)MathF.Floor(at.X / MapWorldFloor.Grid), (int)MathF.Floor(at.Z / MapWorldFloor.Grid));
        var columns = cells.Where(c => listed.Contains(c.Collision)).GroupBy(c => Column(c.At)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var group in cells.Where(c => without.Contains(c.Collision)).GroupBy(c => c.Collision, StringComparer.Ordinal))
        {
            var under = new Dictionary<string, int>(StringComparer.Ordinal);
            int count = 0;
            foreach (var cell in group)
            {
                count++;
                var (x, z) = Column(cell.At);
                (float Distance, string Name)? nearest = null;
                for (int reach = 0; reach <= NearCells && nearest is null; reach += NearCells)
                    for (int dx = -reach; dx <= reach; dx++)
                        for (int dz = -reach; dz <= reach; dz++)
                            foreach (var floor in columns.GetValueOrDefault((x + dx, z + dz)) ?? [])
                            {
                                float up = MathF.Abs(floor.At.Y - cell.At.Y), d = reach == 0 ? up : Vector3.Distance(floor.At, cell.At);
                                if (up <= MapWorldFloor.Grid * Math.Max(1, reach)
                                    && (nearest is not { } n || d < n.Distance || (d == n.Distance && string.CompareOrdinal(floor.Collision, n.Name) < 0)))
                                    nearest = (d, floor.Collision);
                            }
                if (nearest is { } found)
                    under[found.Name] = under.GetValueOrDefault(found.Name) + 1;
            }
            result[group.Key] = [.. under.Where(u => u.Value >= MinShare * count).OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal).Select(u => u.Key)];
        }
        return result;
    }

    /// <summary>
    /// Writes one map's lists into its ported layout. Pieces and assets already carry DS3's groups (<see cref="Write"/>);
    /// they get the always-on group as a draw group, so they stay loaded while hidden. With <paramref name="stayLoaded"/>
    /// off they keep DS3's groups alone, and Elden Ring loads and drops them by the floors around the player.
    /// </summary>
    public static Written Apply(MSBE msb, MapPlan plan, IReadOnlySet<string> rooms, bool stayLoaded = true)
    {
        int pieces = 0, assets = 0, alwaysShown = 0, host = 0;
        bool Part(MSBE.Part.UnkStruct1? u)
        {
            if (u is null)
                return false;
            var groups = MapDrawGroups.Display(u).ToArray();
            if (MapDrawGroups.IsEmpty(groups))
            {
                alwaysShown++;
                MapDrawGroups.Clear(u);
                return false;
            }
            if (!plan.PartLists.Contains(groups))
            {
                // A host map's part (a grace, a fog wall): its groups mean nothing here.
                host++;
                MapDrawGroups.Clear(u);
                return false;
            }
            MapDrawGroups.Set(u, groups, stayLoaded ? With(groups, plan.Always) : groups);
            return true;
        }
        foreach (var p in msb.Parts.MapPieces)
            pieces += Part(p.Unk1) ? 1 : 0;
        foreach (var a in msb.Parts.Assets)
            assets += Part(a.Unk1) ? 1 : 0;

        var alwaysOn = With([], plan.Always);
        foreach (var c in msb.Parts.Collisions)
        {
            MapDrawGroups.Set(c.Unk1, alwaysOn, ReadOnlySpan<uint>.Empty);
            WriteList(c.Unk2, plan.Floors.GetValueOrDefault(c.Name) ?? alwaysOn, plan.Always);
        }
        int doorways = 0;
        foreach (var c in msb.Parts.ConnectCollisions)
        {
            MapDrawGroups.Set(c.Unk1, alwaysOn, ReadOnlySpan<uint>.Empty);
            if (!plan.Doorways.TryGetValue(c.Name, out var doorway))
                continue;
            WriteList(c.Unk2, doorway.Shows, doorway.Always);
            doorways++;
        }
        return new Written(pieces, assets, alwaysShown, host, msb.Parts.Collisions.Count, doorways, FreeRoomCharacters(msb, rooms));
    }

    /// <summary>Work\\reports: the pieces <see cref="Mode.Near"/> and <see cref="Mode.Old"/> treat apart (Elden Ring map, piece, why).</summary>
    public const string LeftOutReport = "map-left-out-before.tsv";

    /// <summary>
    /// "map-diag view-lists [stay|drop|near|old]": what the built layouts' view lists hold; with a word, rewrites them to
    /// that <see cref="Mode"/> without a build, from any other. Returns the exit code.
    /// </summary>
    public static int Diag(PorterContext ctx, IReadOnlyList<string> args)
    {
        Mode? mode = null;
        if (args.Count > 0)
            mode = Enum.TryParse<Mode>(args[0], true, out var word) && Enum.IsDefined(word) ? word
                : throw new ArgumentException("map-diag view-lists [stay|drop|near|old]");
        var before = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (mode is Mode.Near or Mode.Old)
            foreach (var row in File.ReadAllLines(ctx.WorkPath("reports", LeftOutReport)).Skip(1).Select(l => l.Split('\t')))
                (before.TryGetValue(row[0], out var names) ? names : before[row[0]] = new HashSet<string>(StringComparer.Ordinal)).Add(row[1]);
        using var archives = ctx.OpenArchives(PorterGame.EldenRing);  // registers Oodle for the mod's files
        foreach (var slot in MapSlots.All.Where(s => !s.Probe))
        {
            var path = ctx.ModPath(MapPorter.MsbPath(slot.Er).TrimStart('/').Split('/'));
            if (!File.Exists(path))
                continue;
            var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
            if (msb.Parts.Collisions.Select(c => c.Unk2.Condition).Distinct().Count() != 1)
            {
                Console.WriteLine($"{slot.Ds3} -> {slot.Er}: built without view lists, left as it is");
                continue;
            }
            Console.WriteLine($"{slot.Ds3} -> {slot.Er}: {Switch(msb, mode, before.GetValueOrDefault(slot.Er.ToString()) ?? [])}");
            if (mode is not null)
                File.WriteAllBytes(path, DcxPack.Compress(msb.Write(), compression));
        }
        return 0;
    }

    /// <summary>What <see cref="Switch"/> found or left in a layout.</summary>
    public sealed record State(int Always, int Listed, int Staying, int ShownEverywhere, int OutOfTheWay)
    {
        public override string ToString() => $"group {Always} is always on; {Listed} pieces and objects shown only from DS3's floors, {Staying} of them loaded while hidden; "
                                             + $"{ShownEverywhere} with a DS3 list shown from everywhere, {OutOfTheWay} moved out of the way";
    }

    /// <summary>
    /// Counts a written layout's parts by how they are shown, after setting them to <paramref name="mode"/> (null: as they
    /// are). DS3's list is read back from the draw groups, which every mode keeps.
    /// </summary>
    public static State Switch(MSBE msb, Mode? mode, IReadOnlySet<string> leftOutBefore)
    {
        int always = msb.Parts.Collisions.FirstOrDefault()?.Unk2.Condition ?? -1, listed = 0, staying = 0, everywhere = 0, away = 0;
        if (always < 0)
            return new State(always, 0, 0, 0, 0);
        var parts = msb.Parts.MapPieces.Select(p => ((MSBE.Part)p, p.Unk1)).Concat(msb.Parts.Assets.Select(a => ((MSBE.Part)a, a.Unk1))).ToList();
        uint[] ListOf(MSBE.Part.UnkStruct1 u)
        {
            var groups = Copy(MapDrawGroups.IsEmpty(MapDrawGroups.Display(u)) ? MapDrawGroups.Draw(u) : MapDrawGroups.Display(u));
            groups[always / 32] &= ~(1u << (always % 32));
            return groups;
        }
        var apart = mode is Mode.Near or Mode.Old ? Twins(msb, a => ListOf(a.Unk1), all: mode is Mode.Near) : [];
        apart.UnionWith(leftOutBefore);
        foreach (var (part, u) in parts)
        {
            var groups = ListOf(u);
            if (MapDrawGroups.IsEmpty(groups))
                continue;
            if (mode is { } m)
            {
                bool low = part.Position.Y < -PlaceholderDrop / 2, own = m is Mode.Stay or Mode.Drop || apart.Contains(part.Name);
                MapDrawGroups.Set(u, own ? groups : [], m is Mode.Drop ? groups : With(groups, always));
                if (low != (m is Mode.Old && own))
                    part.Position += new Vector3(0, low ? PlaceholderDrop : -PlaceholderDrop, 0);
            }
            if (MapDrawGroups.IsEmpty(MapDrawGroups.Display(u)))
                everywhere++;
            else
                listed++;
            if (!MapDrawGroups.IsEmpty(MapDrawGroups.Display(u)) && (MapDrawGroups.Draw(u)[always / 32] & (1u << (always % 32))) != 0)
                staying++;
            if (part.Position.Y < -PlaceholderDrop / 2)
                away++;
        }
        return new State(always, listed, staying, everywhere, away);
    }

    /// <summary>
    /// Objects DS3 has twice at one place with lists that share no group, so it never draws both (Gael's night sky dome,
    /// o517010_9000 and _9100): all of them, or all but the one the most floors show.
    /// </summary>
    private static HashSet<string> Twins(MSBE msb, Func<MSBE.Part.Asset, uint[]> listOf, bool all)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        // In whole centimetres, wherever the last switch left them.
        static (int X, int Y, int Z) Place(Vector3 at) =>
            ((int)MathF.Round(at.X * 100), (int)MathF.Round((at.Y < -PlaceholderDrop / 2 ? at.Y + PlaceholderDrop : at.Y) * 100), (int)MathF.Round(at.Z * 100));
        foreach (var group in msb.Parts.Assets.GroupBy(a => (a.ModelName, Place(a.Position), a.Rotation, a.Scale)).Where(g => g.Count() > 1))
        {
            var twins = group.Select(a => (a.Name, List: listOf(a))).Where(t => !MapDrawGroups.IsEmpty(t.List))
                .OrderByDescending(t => msb.Parts.Collisions.Count(c => MapDrawGroups.DrawnFrom(t.List, c.Unk2.DispGroups))).ToList();
            var kept = new List<uint[]>();
            foreach (var (name, list) in twins)
                if (kept.Count > 0 && kept.All(k => !MapDrawGroups.DrawnFrom(k, list)))
                    result.Add(name);
                else
                    kept.Add(list);
            if (all && twins.Any(t => result.Contains(t.Name)))
                result.UnionWith(twins.Select(t => t.Name));
        }
        return result;
    }

    private static void WriteList(MSBE.Part.UnkStruct2? u, uint[] shows, int number)
    {
        if (u is null)
            return;
        Array.Clear(u.DispGroups);
        shows.AsSpan(0, Math.Min(shows.Length, u.DispGroups.Length)).CopyTo(u.DispGroups);
        u.Condition = number;
    }

    /// <summary>
    /// Characters standing in a closed room (<paramref name="rooms"/>: the collisions DS3 draws a backdrop from) name no
    /// collision. Darkeater Midir (c7150_9000 on h012100) was never drawn, locked on or attacking while he named his
    /// room's collision, and fought in full with the name emptied (test A6 on 1.0.894, #414).
    /// </summary>
    public static List<string> FreeRoomCharacters(MSBE msb, IReadOnlySet<string> rooms)
    {
        var freed = new List<string>();
        foreach (var e in msb.Parts.Enemies.Where(e => !string.IsNullOrEmpty(e.CollisionPartName) && rooms.Contains(e.CollisionPartName)))
        {
            freed.Add($"{e.Name} (was on {e.CollisionPartName})");
            e.CollisionPartName = "";
        }
        return freed;
    }

    /// <summary>
    /// Turns a collision the port can't use into a copy of <paramref name="like"/> far below the map. The game takes the
    /// n-th entry of the map's navmesh list as the navmesh of the n-th collision of the layout (read in its code), and
    /// the port writes the list in DS3's order, so a collision that is dropped shifts every later one: the floors "near
    /// the player", which decide what is loaded, would be other floors.
    /// </summary>
    public static void ToPlaceholder(MSBE msb, MSBE.Part.Collision part, MSBE.Part.Collision like)
    {
        var names = msb.Parts.Collisions.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int n = PlaceholderInstance;
        while (names.Contains($"{like.ModelName}_{n:D4}"))
            n++;
        part.Name = $"{like.ModelName}_{n:D4}";
        part.InstanceID = n;
        part.ModelName = like.ModelName;
        part.HitFilterID = like.HitFilterID;
        part.Position = like.Position - new Vector3(0, PlaceholderDrop, 0);
        part.Rotation = like.Rotation;
        part.Scale = like.Scale;
        part.EntityID = 0;
        Array.Clear(part.EntityGroupIDs);
        part.LocationTextID = -1;
        part.PlayRegionID = -1;
    }

    /// <summary>What <see cref="Check"/> counted, in (floor, piece) pairs.</summary>
    public sealed record CheckResult(int Floors, long Pairs, long Missing, long Extra, long HiddenPairs, List<string> Examples)
    {
        public string Line => $"{Floors} floors and doorways, {Pairs:N0} floor and piece pairs: {HiddenPairs:N0} hidden as in DS3, "
                              + $"{Missing:N0} missing, {Extra:N0} extra{(Examples.Count > 0 ? $" ({string.Join(", ", Examples)})" : "")}";
    }

    /// <summary>
    /// The check (RULE 4): Elden Ring's rule (class summary) on the written layouts against DS3's on its own, for every
    /// floor DS3 gives a list and every doorway into a neighbour among <paramref name="written"/>.
    /// </summary>
    public static CheckResult Check(MapData map, IReadOnlyList<MapId> world, IReadOnlyDictionary<MapId, (MapData Data, MSBE Msb)> written)
    {
        int floors = 0;
        long pairs = 0, missing = 0, extra = 0, hidden = 0;
        var examples = new List<string>();
        var msb = written[map.Ds3].Msb;
        void Floor(string name, uint[] ds3Shows, MSBE.Part.UnkStruct2 er, MapId target)
        {
            floors++;
            var list = Copy(er.DispGroups);
            if (er.Condition >= 0)
                list = With(list, er.Condition);
            var (data, layout) = written[target];
            var ds3Pieces = PieceGroups(data);
            foreach (var p in layout.Parts.MapPieces)
            {
                if (!ds3Pieces.TryGetValue(p.Name, out var groups))
                    continue;
                pairs++;
                bool inDs3 = MapDrawGroups.DrawnFrom(groups, ds3Shows), inEr = ShownInEldenRing(p.Unk1, list);
                if (!inDs3 && !inEr)
                    hidden++;
                if (inDs3 == inEr)
                    continue;
                if (inDs3) missing++;
                else extra++;
                if (examples.Count < 6)
                    examples.Add($"{p.Name} {(inDs3 ? "missing" : "extra")} from {name}");
            }
        }
        var erFloors = msb.Parts.Collisions.GroupBy(c => c.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var c in map.Msb.Parts.Collisions)
            if (!MapDrawGroups.IsEmpty(c.DispGroups) && erFloors.TryGetValue(c.Name, out var er) && er.Unk2 is { } u)
                Floor(c.Name, c.DispGroups, u, map.Ds3);
        var erDoorways = msb.Parts.ConnectCollisions.GroupBy(c => c.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var c in map.Msb.Parts.ConnectCollisions)
            if (erDoorways.TryGetValue(c.Name, out var er) && er.Unk2 is { } u && MsbPort.ConnectTarget(c.MapID, world) is { } to && written.ContainsKey(to))
                Floor($"{c.Name} into {to}", c.DispGroups, u, to);
        return new CheckResult(floors, pairs, missing, extra, hidden, examples);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MSB3, Dictionary<string, uint[]>> PieceGroupsOf = new();

    private static Dictionary<string, uint[]> PieceGroups(MapData data) =>
        PieceGroupsOf.GetValue(data.Msb, m => m.Parts.MapPieces.GroupBy(p => p.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().DrawGroups, StringComparer.Ordinal));

    /// <summary>Elden Ring's rule: whether a part with these lists is shown while its map shows <paramref name="list"/>.</summary>
    public static bool ShownInEldenRing(MSBE.Part.UnkStruct1? u, ReadOnlySpan<uint> list)
    {
        if (MapDrawGroups.IsEmpty(list))
            return false;
        if (u is null)
            return true;
        bool any = false, meets = false;
        for (int w = 0; w < Words; w++)
        {
            uint display = MapDrawGroups.Display(u)[w];
            if (u.Condition2 != 0)
                display = (display & MapDrawGroups.AltDisplayMask(u)[w]) | (MapDrawGroups.AltDisplay(u)[w] & ~MapDrawGroups.AltDisplayMask(u)[w]);
            any |= display != 0;
            meets |= (display & list[w]) != 0;
        }
        return !any || meets;
    }

    /// <summary>The port log's line for one map.</summary>
    public static string Line(MapData map, MapPlan plan, Written w)
    {
        var filled = plan.Filled.Where(f => f.Value.Count > 0).ToList();
        return $"{map.Ds3} -> {map.Er}: {w.Pieces} pieces and {w.Assets} objects shown only where DS3 shows them, {w.AlwaysShown} always"
               + (w.HostLists > 0 ? $" ({w.HostLists} Elden Ring parts' own groups cleared)" : "")
               + $"; {w.Floors} floors, {w.Doorways} doorways; group {plan.Always} is always on"
               + $"; floors DS3 gives no list: {plan.Filled.Count}, {filled.Count} show what the floors they lie on show"
               + (filled.Count > 0 ? $" ({string.Join(", ", filled.Take(8).Select(f => $"{f.Key}->{string.Join("+", f.Value.Take(4))}{(f.Value.Count > 4 ? "+..." : "")}"))}{(filled.Count > 8 ? ", ..." : "")})" : "")
               + (w.Freed.Count > 0 ? $"; {w.Freed.Count} characters in a closed room name no collision (kept switched on): {string.Join(", ", w.Freed.Take(12))}{(w.Freed.Count > 12 ? ", ..." : "")}" : "");
    }
}
