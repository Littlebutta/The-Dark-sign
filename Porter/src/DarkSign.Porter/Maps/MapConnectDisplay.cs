using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// What the next map shows from each "doorway" (connect collision), carried over from DS3 (the "world stand-ins"
/// step, <see cref="MapPorter"/>). This replaces the guesses of PRs #237 and #243 with DS3's own data.
/// <para>
/// <b>How DS3 hides one map's pieces while the player stands in another.</b> Each connect collision carries its own
/// display groups, read in the bit space of the map it names: standing on High Wall collision h002700, the Undead
/// Settlement shows only its pieces in group (word 6, bit 26), and Lothric Castle only its pieces in (word 5, bit 26)
/// and (word 7, bit 31). Lothric Castle's low-detail copies of the High Wall (m9002xx, groups word 6/7) are drawn from
/// 57 of the castle's 71 collisions and from none of the High Wall's connects into the castle, so DS3 never shows them
/// while the player is in the High Wall. Elden Ring keeps the same field: vanilla Stormveil's connects into m10_01
/// display groups that differ from their own collision's (h011600: connect 0000000000000508..., collision
/// ...0538001...), so the game evaluates a neighbour's parts against the connect, not the player's collision.
/// </para>
/// <para>
/// <b>What the port did.</b> Every ported connect displayed every group and every piece of the next map had none, so
/// once a neighbour loaded all of it was drawn: its stand-ins and far views of this map, and its copies of the pieces
/// along the border (m203291/m203395/m203396 at Dancer's hall). The "map-diag world" report on Devin's files (54,000
/// pieces, 514,000 floor cells, 2026-11-20) found 529 written pieces on 14 maps that sit over floor where DS3 never
/// shows them, all next to a border. #243 covered only the "low" textured stand-ins, and with bits of its own.
/// </para>
/// <para>
/// <b>What is written.</b> DS3's in-map culling stays off (map-groups A: every map's own pieces are drawn from every one
/// of its own collisions), and the groups are rewritten so that only the cross-map part of DS3's culling applies:
/// <list type="bullet">
/// <item>Own bit (word 0, bit = the map's place among the ported maps): every piece of the map has it, and every
/// collision of the map without a ported connect shows only it. So in-map drawing is unchanged, and a loaded
/// neighbour's pieces, which have a different own bit, are not shown from a collision with no doorway to it.</item>
/// <item>Doorway bits (words 4-7, numbered per map): each distinct DS3 display list of a connect into a map gets one
/// bit; a piece of that map has the bit when DS3 would show it from that connect (its DS3 draw groups meet the list,
/// or it has none). The connect shows only that bit. So what the next map shows from each doorway is exactly DS3's.</item>
/// <item>Border bits (words 1-3, numbered across all maps): a collision with a doorway also hides the map's own pieces
/// that stand over the floor of the map the doorway opens onto, where DS3 never shows them, when DS3 hides them on
/// this collision too (High Wall h004000 hides its castle stand-ins m980001/2/8 while the castle is shown). Each
/// distinct hidden set gets one bit; every other piece of the map has it, and the collision shows only it.</item>
/// <item>Room bits (the same pool as border bits): a collision that DS3 draws a backdrop from
/// (<see cref="MapStandIns.IsBackdrop"/>, the walls around Darkeater Midir's arena) shows only what DS3 shows from it,
/// so standing in a closed room the rest of the map, its stand-ins and its far views are hidden as in DS3. A backdrop
/// has no own bit: it is drawn only from those collisions (and through a neighbour's doorway where DS3 shows it).</item>
/// <item>Shell bits (words 4-7, from the top down, numbered per map, never the same bit in two joined maps): a big
/// piece that DS3 hides from a collision standing mostly inside it (<see cref="FindShells"/>: the Grand Archives'
/// outer shell m103010 around its entrance hall) has no own bit; it has one bit per set of collisions it hides from,
/// and every other collision of the map shows that bit as well as the own bit. So it is hidden where DS3 hides it,
/// and drawn from everywhere else as before.</item>
/// </list>
/// Collisions keep no draw groups of their own (enemies standing on a collision with draw groups can fall through,
/// MsbPort.ApplyCollisionGroups). Objects and characters keep none either and are drawn as before.
/// </para>
/// </summary>
public static class MapConnectDisplay
{
    public const int OwnWord = 0, BorderFirstWord = 1, BorderWords = 3, DoorwayFirstWord = 4, DoorwayWords = 4;

    /// <summary>Floor cells inside a piece's box (grown by this much) are "under or beside it".</summary>
    public const float Reach = 2f;

    /// <summary>A piece stands over a neighbour's floor when at least this many of that map's cells are inside its box.</summary>
    public const int MinCells = 3;

    /// <summary>
    /// Shells (<see cref="FindShells"/>): a piece at least this big across (its second-longest box side, metres) that
    /// DS3 hides from a collision with at least <see cref="ShellShare"/> of that collision's floor cells inside its box.
    /// </summary>
    public const float ShellMinSize = 20f;
    public const float ShellShare = 0.5f;

    /// <summary>
    /// A low-detail shell (at most <see cref="ShellLowVertices"/> vertices: a far view or stand-in the port keeps,
    /// such as the Grand Archives' 140-vertex outer wall m103000_1000) also counts the floor within
    /// <see cref="ShellLowReach"/> metres of its box: from right beside it, it is a flat wall across the view.
    /// </summary>
    public const int ShellLowVertices = 500;
    public const float ShellLowReach = 30f;

    /// <summary>One ported map: its DS3 layout, the boxes of its judged pieces and its walkable floor.</summary>
    public sealed record MapData(MapId Ds3, MapId Er, MSB3 Msb, IReadOnlyList<MapStandIns.PieceBox> Pieces, IReadOnlyList<MapWorldFloor.Cell> Floor)
    {
        /// <summary>The map's backdrops (<see cref="MapStandIns.Result.Backdrops"/>): piece -> the collisions DS3 draws it from.</summary>
        public IReadOnlyDictionary<string, IReadOnlyList<string>> Backdrops { get; init; } = new Dictionary<string, IReadOnlyList<string>>();
    }

    /// <summary>The groups to write into one ported layout.</summary>
    public sealed class MapPlan
    {
        public uint[] Fallback { get; init; } = new uint[8];
        public Dictionary<string, uint[]> PieceDraw { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, uint[]> CollisionDisplay { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, uint[]> ConnectDisplay { get; } = new(StringComparer.Ordinal);
        /// <summary>Own pieces hidden on at least one border collision, with the maps whose floor they stand over.</summary>
        public Dictionary<string, List<MapId>> BorderHidden { get; } = new(StringComparer.Ordinal);
        public int DoorwayLists { get; set; }
        /// <summary>What <see cref="LinkCollisionNumbers"/> wrote: collisions numbered, doorway stand-in collisions added, connects naming one.</summary>
        public (int Numbered, int StandIns, int Connects) Numbers { get; set; }
        /// <summary>Collisions that show only what DS3 shows from them (a backdrop is drawn from them).</summary>
        public List<string> Rooms { get; } = [];
        /// <summary>Shells (<see cref="FindShells"/>) with a shell bit: piece -> the collisions without a border bit it hides from.</summary>
        public Dictionary<string, List<string>> Shells { get; } = new(StringComparer.Ordinal);

        /// <summary>What <see cref="Apply"/> wrote: characters that stood on a room collision and now name none (<see cref="FreeRoomCharacters"/>).</summary>
        public List<string> RoomCharactersFreed { get; } = [];
    }

    public sealed record Plan(Dictionary<MapId, MapPlan> Maps, List<string> Notes);

    private static bool Empty(uint[] g)
    {
        foreach (var w in g)
            if (w != 0)
                return false;
        return true;
    }

    private static bool Meet(uint[] a, uint[] b)
    {
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            if ((a[i] & b[i]) != 0)
                return true;
        return false;
    }

    private static void SetBit(uint[] words, int bit) => words[bit / 32] |= 1u << (bit % 32);

    private sealed class ListKey : IEqualityComparer<uint[]>
    {
        public static readonly ListKey Instance = new();
        public bool Equals(uint[]? a, uint[]? b) => a is not null && b is not null && a.AsSpan().SequenceEqual(b);
        public int GetHashCode(uint[] a)
        {
            var h = new HashCode();
            foreach (var w in a)
                h.Add(w);
            return h.ToHashCode();
        }
    }

    /// <summary>The DS3 map a DS3 connect names among the ported maps, if it is another one.</summary>
    private static MapId? Target(MSB3.Part.ConnectCollision c, MapId own, IReadOnlyList<MapId> maps) =>
        MsbPort.ConnectTarget(c.MapID, maps) is { } t && t != own ? t : null;

    /// <summary>
    /// Whether DS3 shows <paramref name="draw"/> (a piece of <paramref name="pieceMap"/>) to a player on
    /// <paramref name="collision"/> of <paramref name="floorMap"/>.
    /// </summary>
    private static bool ShownOn(MapId pieceMap, uint[] draw, MapId floorMap, string collision,
        Dictionary<(MapId, string), uint[]> display, Dictionary<(MapId, string), List<(MapId Target, uint[] Display)>> doorways)
    {
        if (pieceMap == floorMap)
            return Empty(draw) || (display.TryGetValue((floorMap, collision), out var d) && Meet(draw, d));
        if (!doorways.TryGetValue((floorMap, collision), out var list))
            return false;
        foreach (var (t, d) in list)
            if (t == pieceMap && (Empty(draw) || Meet(draw, d)))
                return true;
        return false;
    }

    /// <summary>
    /// Shells of one map: pieces at least <see cref="ShellMinSize"/> across (second-longest box side) with DS3 draw
    /// groups, not backdrops, and for each the collisions of the map that DS3 hides it from while at least
    /// <see cref="ShellShare"/> (and <see cref="MinCells"/>) of their floor cells lie inside its box.
    /// <para>
    /// Why (1.0.931 playtest, 2026-12-05, Grand Archives entrance hall: "LOD walls visible and obscure vision on each
    /// side"): the Archives' outer shell m103010_1000 (122 x 158 x 125 m, 75,749 vertices) is drawn by DS3 only from
    /// collisions outside the building; from the entrance hall (h000030, h000055, h001020, h900300) DS3 hides it. With
    /// in-map culling off every own piece was drawn from every own collision, so its walls stood inside the hall.
    /// Measured on the 2026-11-20 world report: 287 such classes on 15 maps, 10 pieces on m34_01.
    /// </para>
    /// <para>
    /// 1.0.961 (PC test inside the hall, collision h000330): a flat black wall still cut across the view. The kept
    /// far view m103000_1000 (140 vertices, 61 x 45 x 49 m) stands 10 m from that floor, not around it, and DS3 hides
    /// it there. Low-detail pieces now also count the floor within <see cref="ShellLowReach"/> of their box (63
    /// classes on 15 maps).
    /// </para>
    /// </summary>
    public static Dictionary<string, List<string>> FindShells(MapData m, IReadOnlyDictionary<(MapId, string), uint[]> display)
    {
        var found = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var draws = new Dictionary<string, uint[]>(StringComparer.Ordinal);
        foreach (var p in m.Msb.Parts.MapPieces)
            draws.TryAdd(p.Name, p.DrawGroups);
        var floors = m.Floor.GroupBy(c => c.Collision, StringComparer.Ordinal)
            .Select(g =>
            {
                var at = g.Select(c => c.At).ToList();
                var lo = at.Aggregate(Vector3.Min);
                var hi = at.Aggregate(Vector3.Max);
                return (Collision: g.Key, Cells: at, Min: lo, Max: hi);
            })
            .Where(f => f.Cells.Count >= MinCells && display.ContainsKey((m.Ds3, f.Collision)))
            .ToList();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var piece in m.Pieces)
        {
            if (!seen.Add(piece.Name) || m.Backdrops.ContainsKey(piece.Name) || !draws.TryGetValue(piece.Name, out var draw) || Empty(draw))
                continue;
            var size = piece.Max - piece.Min;
            Span<float> sides = [size.X, size.Y, size.Z];
            sides.Sort();
            if (sides[1] < ShellMinSize)
                continue;
            List<string>? hiders = null;
            var grow = new Vector3(piece.Vertices <= ShellLowVertices ? ShellLowReach : 0f);
            var lo = piece.Min - grow;
            var hi = piece.Max + grow;
            foreach (var f in floors)
            {
                if (f.Max.X < lo.X || f.Min.X > hi.X || f.Max.Y < lo.Y || f.Min.Y > hi.Y || f.Max.Z < lo.Z || f.Min.Z > hi.Z)
                    continue;
                if (Meet(draw, display[(m.Ds3, f.Collision)]))
                    continue;
                int inside = 0;
                foreach (var at in f.Cells)
                    if (Vector3.Distance(Vector3.Clamp(at, piece.Min, piece.Max), at) <= grow.X)
                        inside++;
                if (inside >= MinCells && inside >= ShellShare * f.Cells.Count)
                    (hiders ??= []).Add(f.Collision);
            }
            if (hiders is not null)
                found[piece.Name] = hiders;
        }
        return found;
    }

    public static Plan Build(IReadOnlyList<MapData> maps)
    {
        var notes = new List<string>();
        var ids = maps.Select(m => m.Ds3).ToList();
        var byId = maps.ToDictionary(m => m.Ds3);
        var erOrder = maps.Select(m => m.Er).Distinct().OrderBy(m => m.ToString()).ToList();
        var display = new Dictionary<(MapId, string), uint[]>();
        var doorways = new Dictionary<(MapId, string), List<(MapId Target, uint[] Display)>>();
        var joined = ids.ToDictionary(m => m, _ => new HashSet<MapId>());
        foreach (var m in maps)
        {
            foreach (var c in m.Msb.Parts.Collisions)
                display[(m.Ds3, c.Name)] = c.DispGroups;
            foreach (var c in m.Msb.Parts.ConnectCollisions)
                if (Target(c, m.Ds3, ids) is { } t)
                {
                    if (!doorways.TryGetValue((m.Ds3, c.CollisionName ?? ""), out var list))
                        doorways[(m.Ds3, c.CollisionName ?? "")] = list = [];
                    list.Add((t, c.DispGroups));
                    joined[m.Ds3].Add(t);
                    joined[t].Add(m.Ds3);
                }
        }

        // Floor cells by 32 m column, for box queries.
        const float column = 32f;
        var floorIndex = new Dictionary<(int, int), List<(MapId Map, MapWorldFloor.Cell Cell)>>();
        foreach (var m in maps)
            foreach (var cell in m.Floor)
            {
                var key = ((int)MathF.Floor(cell.At.X / column), (int)MathF.Floor(cell.At.Z / column));
                if (!floorIndex.TryGetValue(key, out var list))
                    floorIndex[key] = list = [];
                list.Add((m.Ds3, cell));
            }

        // Each piece standing over a joined map's floor where DS3 shows it from none of the floor around it.
        var overNeighbour = new Dictionary<(MapId, string), List<MapId>>();
        foreach (var m in maps)
        {
            var draws = m.Msb.Parts.MapPieces.ToDictionary(p => p.Name, p => p.DrawGroups, StringComparer.Ordinal);
            foreach (var piece in m.Pieces)
            {
                if (!draws.TryGetValue(piece.Name, out var draw))
                    continue;
                var lo = piece.Min - new Vector3(Reach);
                var hi = piece.Max + new Vector3(Reach);
                bool shown = false;
                var hidden = new Dictionary<MapId, int>();
                for (int x = (int)MathF.Floor(lo.X / column); x <= (int)MathF.Floor(hi.X / column) && !shown; x++)
                    for (int z = (int)MathF.Floor(lo.Z / column); z <= (int)MathF.Floor(hi.Z / column) && !shown; z++)
                    {
                        if (!floorIndex.TryGetValue((x, z), out var cells))
                            continue;
                        foreach (var (floorMap, cell) in cells)
                        {
                            if (floorMap != m.Ds3 && !joined[m.Ds3].Contains(floorMap))
                                continue;
                            if (Vector3.Clamp(cell.At, lo, hi) != cell.At)
                                continue;
                            if (ShownOn(m.Ds3, draw, floorMap, cell.Collision, display, doorways))
                            {
                                shown = true;
                                break;
                            }
                            if (floorMap != m.Ds3)
                                hidden[floorMap] = hidden.GetValueOrDefault(floorMap) + 1;
                        }
                    }
                var over = hidden.Where(h => h.Value >= MinCells).Select(h => h.Key).OrderBy(h => h.ToString()).ToList();
                if (!shown && over.Count > 0)
                    overNeighbour[(m.Ds3, piece.Name)] = over;
            }
        }

        // Shells: big own pieces DS3 hides from collisions standing mostly inside them.
        var shells = maps.ToDictionary(m => m.Ds3, m => FindShells(m, display));

        // Maps that can be loaded together: a map, the maps its doorways open onto, and theirs (standing in a
        // neighbour, both of its neighbours can be loaded). Two such maps never share a border, room or shell bit.
        var near = ids.ToDictionary(m => m, m =>
        {
            var set = new HashSet<MapId>(joined[m]);
            foreach (var j in joined[m])
                set.UnionWith(joined[j]);
            set.Remove(m);
            return set;
        });

        // Border classes: the own pieces each doorway collision hides. Room collisions (a backdrop is drawn from them)
        // hide every own piece DS3 hides there, and share the same pool. Numbered per map: maps never loaded together
        // reuse the same bits (up to 1.0.96x one pool of 96 served all maps, and 1.0.961 ran out), rooms first.
        var borderBits = new Dictionary<(MapId, string), int>();
        var classes = new Dictionary<(MapId, string), HashSet<string>>();
        var roomClasses = new HashSet<(MapId, int)>();
        var rooms = new HashSet<(MapId, string)>();
        var mapClasses = ids.ToDictionary(m => m, _ => new List<(HashSet<string> Hidden, bool Room)>());
        var asked = new List<(MapId Map, string Collision, int Class, bool Room)>();
        foreach (var m in maps)
        {
            var draws = m.Msb.Parts.MapPieces.ToDictionary(p => p.Name, p => p.DrawGroups, StringComparer.Ordinal);
            var roomCollisions = m.Backdrops.Values.SelectMany(v => v).ToHashSet(StringComparer.Ordinal);
            foreach (var c in m.Msb.Parts.Collisions)
            {
                bool room = roomCollisions.Contains(c.Name);
                bool door = doorways.TryGetValue((m.Ds3, c.Name), out var list);
                if (!room && !door)
                    continue;
                var hide = new HashSet<string>(StringComparer.Ordinal);
                if (door)
                {
                    var targets = list!.Select(l => l.Target).ToHashSet();
                    foreach (var ((map, name), over) in overNeighbour)
                        if (map == m.Ds3 && over.Any(targets.Contains) && draws.TryGetValue(name, out var draw) && !Empty(draw) && !Meet(draw, c.DispGroups))
                            hide.Add(name);
                }
                if (room)
                    foreach (var p in m.Msb.Parts.MapPieces)
                        if (!Empty(p.DrawGroups) && !Meet(p.DrawGroups, c.DispGroups))
                            hide.Add(p.Name);
                if (hide.Count == 0)
                    continue;
                var mine = mapClasses[m.Ds3];
                int index = mine.FindIndex(k => k.Hidden.SetEquals(hide));
                if (index < 0)
                {
                    mine.Add((hide, room));
                    index = mine.Count - 1;
                }
                else if (room)
                    mine[index] = (mine[index].Hidden, true);
                asked.Add((m.Ds3, c.Name, index, room));
            }
        }
        var classBits = new Dictionary<(MapId, int), int>();
        var mapBorderBits = ids.ToDictionary(m => m, _ => new HashSet<int>());
        int classesDropped = 0;
        foreach (var m in maps)
        {
            var taken = near[m.Ds3].SelectMany(n => mapBorderBits[n]).ToHashSet();
            var order = mapClasses[m.Ds3].Select((k, i) => (k.Room, i)).OrderByDescending(k => k.Room).ThenBy(k => k.i);
            int next = 0;
            foreach (var (_, i) in order)
            {
                while (next < BorderWords * 32 && taken.Contains(BorderFirstWord * 32 + next))
                    next++;
                if (next >= BorderWords * 32)
                {
                    classesDropped++;
                    continue;
                }
                int bit = BorderFirstWord * 32 + next++;
                classBits[(m.Ds3, i)] = bit;
                mapBorderBits[m.Ds3].Add(bit);
            }
        }
        int borderDropped = 0;
        foreach (var (map, collision, index, room) in asked)
        {
            if (!classBits.TryGetValue((map, index), out var bit))
            {
                borderDropped++;
                continue;
            }
            borderBits[(map, collision)] = bit;
            classes[(map, collision)] = mapClasses[map][index].Hidden;
            if (room)
            {
                roomClasses.Add((map, bit));
                rooms.Add((map, collision));
            }
        }
        if (borderDropped > 0)
            notes.Add($"{borderDropped} doorway or room collisions ({classesDropped} hidden sets) found no free border bit among the {BorderWords * 32} "
                      + "their map and the maps loaded with it share; they hide nothing of their own map (a backdrop is not drawn from such a room)");

        // Shell bits: each shell's class is the collisions it hides from: those found by FindShells and every
        // doorway or room collision whose border class hides it. A shell carries no own and no border bit, only its
        // shell bit, and every collision (border and room collisions too) shows the shell bits whose class leaves it
        // out. So shells never add border classes: up to 1.0.961 a doorway collision inside a shell hid it with its
        // border bit, the extra hidden sets used up all 96 border bits, and 9 room collisions (Midir's arena copies in
        // m50, m040001_3000) lost theirs (1,083 cells hiding what DS3 shows in the port log's check). Bits come from the top of the doorway words, above every map's doorway lists, and two joined
        // maps never share one (whichever way the game reads a neighbour's pieces, a shell bit shown on one map's
        // collision is never a bit the other map's pieces carry). The biggest classes (most vertices) go first.
        int maxLists = Math.Min(DoorwayWords * 32, ids.Count == 0 ? 0 : ids.Max(t => TargetLists(maps, t, ids).Count));
        int shellTop = DoorwayFirstWord * 32 + DoorwayWords * 32 - 1, shellBottom = DoorwayFirstWord * 32 + maxLists;
        var shellBits = new Dictionary<MapId, List<(int Bit, HashSet<string> Collisions, List<string> Pieces)>>();
        int shellPieces = 0, shellDropped = 0;
        foreach (var m in maps)
        {
            // Biggest boxes first: a 30-vertex low shell around a whole building blocks as much view as a detailed one.
            var volume = m.Pieces.GroupBy(p => p.Name).ToDictionary(g => g.Key, g =>
            {
                var d = g.First().Max - g.First().Min;
                return (double)d.X * d.Y * d.Z;
            }, StringComparer.Ordinal);
            var shellClasses = shells[m.Ds3]
                .Select(kv => (Piece: kv.Key, Collisions: kv.Value
                    .Concat(classes.Where(k => k.Key.Item1 == m.Ds3 && k.Value.Contains(kv.Key)).Select(k => k.Key.Item2))
                    .Distinct(StringComparer.Ordinal).OrderBy(c => c, StringComparer.Ordinal).ToList()))
                .Where(x => x.Collisions.Count > 0)
                .GroupBy(x => string.Join(" ", x.Collisions))
                .Select(g => (Collisions: g.First().Collisions.ToHashSet(StringComparer.Ordinal), Pieces: g.Select(x => x.Piece).OrderBy(x => x, StringComparer.Ordinal).ToList()))
                .OrderByDescending(c => c.Pieces.Sum(p => volume.GetValueOrDefault(p)))
                .ThenBy(c => c.Pieces[0], StringComparer.Ordinal)
                .ToList();
            var taken = near[m.Ds3].Where(shellBits.ContainsKey).SelectMany(j => shellBits[j].Select(b => b.Bit)).ToHashSet();
            var mine = new List<(int, HashSet<string>, List<string>)>();
            int next = shellTop;
            foreach (var (collisions, pieces) in shellClasses)
            {
                while (next >= shellBottom && taken.Contains(next))
                    next--;
                if (next < shellBottom)
                {
                    shellDropped += pieces.Count;
                    continue;
                }
                mine.Add((next--, collisions, pieces));
                shellPieces += pieces.Count;
            }
            shellBits[m.Ds3] = mine;
        }
        notes.Add($"shells (big pieces DS3 hides from collisions standing inside them): {shells.Sum(s => s.Value.Count)} found, {shellPieces} with a shell bit "
                  + $"in {shellBits.Sum(s => s.Value.Count)} classes" + (shellDropped > 0 ? $", {shellDropped} left drawn (no free bit)" : "")
                  + (shells.Sum(s => s.Value.Count) == 0 ? "" : "; " + string.Join(", ", shellBits.Where(s => s.Value.Count > 0)
                      .Select(s => $"{s.Key}: {string.Join(" ", s.Value.SelectMany(v => v.Pieces).Take(6))}{(s.Value.Sum(v => v.Pieces.Count) > 6 ? " ..." : "")}"))));

        var plans = new Dictionary<MapId, MapPlan>();
        foreach (var m in maps)
        {
            int own = erOrder.IndexOf(m.Er);
            if (own >= 32)
            {
                notes.Add($"{m.Er}: more than 32 ported maps, no own bit; its groups are left as they were");
                continue;
            }
            // Doorway lists into this map, from every other ported map.
            var lists = new List<uint[]>();
            var listIndex = new Dictionary<uint[], int>(ListKey.Instance);
            foreach (var other in maps)
                foreach (var c in other.Msb.Parts.ConnectCollisions)
                    if (Target(c, other.Ds3, ids) == m.Ds3 && !listIndex.ContainsKey(c.DispGroups))
                    {
                        if (lists.Count >= DoorwayWords * 32)
                        {
                            notes.Add($"{m.Er}: more than {DoorwayWords * 32} distinct doorway lists; the rest show nothing");
                            break;
                        }
                        listIndex[c.DispGroups] = lists.Count;
                        lists.Add(c.DispGroups);
                    }
            var plan = new MapPlan { DoorwayLists = lists.Count };
            plans[m.Er] = plan;
            var myBorders = borderBits.Where(b => b.Key.Item1 == m.Ds3).Select(b => (b.Value, Hidden: classes[b.Key])).DistinctBy(b => b.Value).ToList();
            // A piece the port adds that DS3 doesn't have is drawn from everywhere this map's groups reach.
            SetBit(plan.Fallback, OwnWord * 32 + own);
            foreach (var (bit, _) in myBorders)
                SetBit(plan.Fallback, bit);
            for (int i = 0; i < lists.Count; i++)
                SetBit(plan.Fallback, DoorwayFirstWord * 32 + i);
            foreach (var p in m.Msb.Parts.MapPieces)
            {
                var g = new uint[8];
                // A backdrop is drawn only from the rooms DS3 draws it from.
                bool backdrop = m.Backdrops.ContainsKey(p.Name);
                int si = shellBits[m.Ds3].FindIndex(b => b.Pieces.Contains(p.Name));
                if (si >= 0)
                {
                    SetBit(g, shellBits[m.Ds3][si].Bit);
                    plan.Shells[p.Name] = shellBits[m.Ds3][si].Collisions.OrderBy(c => c, StringComparer.Ordinal).ToList();
                }
                else if (!backdrop)
                    SetBit(g, OwnWord * 32 + own);
                foreach (var (bit, hidden) in myBorders)
                    if (si < 0 && !hidden.Contains(p.Name) && (!backdrop || roomClasses.Contains((m.Ds3, bit))))
                        SetBit(g, bit);
                for (int i = 0; i < lists.Count; i++)
                    if (Empty(p.DrawGroups) || Meet(p.DrawGroups, lists[i]))
                        SetBit(g, DoorwayFirstWord * 32 + i);
                plan.PieceDraw[p.Name] = g;
                if (overNeighbour.TryGetValue((m.Ds3, p.Name), out var over) && myBorders.Any(b => b.Hidden.Contains(p.Name)))
                    plan.BorderHidden[p.Name] = over.Select(o => byId[o].Er).ToList();
            }
            foreach (var c in m.Msb.Parts.Collisions)
            {
                var g = new uint[8];
                SetBit(g, borderBits.TryGetValue((m.Ds3, c.Name), out var bit) ? bit : OwnWord * 32 + own);
                foreach (var (shell, hiders, _) in shellBits[m.Ds3])
                    if (!hiders.Contains(c.Name))
                        SetBit(g, shell);
                plan.CollisionDisplay[c.Name] = g;
                if (rooms.Contains((m.Ds3, c.Name)))
                    plan.Rooms.Add(c.Name);
            }
            foreach (var c in m.Msb.Parts.ConnectCollisions)
            {
                if (Target(c, m.Ds3, ids) is not { } t || byId[t].Er == m.Er)
                    continue;
                // Filled in below, once the target's lists are numbered.
                plan.ConnectDisplay[c.Name] = [];
            }
        }
        // Each connect shows the bit of its DS3 list in its target's numbering.
        foreach (var m in maps)
        {
            if (!plans.TryGetValue(m.Er, out var plan))
                continue;
            foreach (var c in m.Msb.Parts.ConnectCollisions)
            {
                if (!plan.ConnectDisplay.ContainsKey(c.Name) || Target(c, m.Ds3, ids) is not { } t)
                    continue;
                var g = new uint[8];
                var targetLists = TargetLists(maps, t, ids);
                int i = targetLists.FindIndex(l => l.AsSpan().SequenceEqual(c.DispGroups));
                if (i >= 0 && i < DoorwayWords * 32)
                    SetBit(g, DoorwayFirstWord * 32 + i);
                plan.ConnectDisplay[c.Name] = g;
            }
        }
        notes.Add($"over a neighbour's floor where DS3 never shows them: {overNeighbour.Count} pieces; border and room classes {mapClasses.Sum(k => k.Value.Count)} on "
                  + $"{mapClasses.Count(k => k.Value.Count > 0)} maps, bits reused across maps never loaded together, at most "
                  + $"{(ids.Count == 0 ? 0 : ids.Max(m => mapBorderBits[m].Concat(near[m].SelectMany(n => mapBorderBits[n])).Distinct().Count()))} of {BorderWords * 32} in use around one map "
                  + $"({roomClasses.Count} by {rooms.Count} room collisions around {maps.Sum(m => m.Backdrops.Count)} backdrops)");
        return new Plan(plans, notes);
    }

    /// <summary>The distinct doorway lists into <paramref name="target"/>, in the order <see cref="Build"/> numbers them.</summary>
    private static List<uint[]> TargetLists(IReadOnlyList<MapData> maps, MapId target, IReadOnlyList<MapId> ids)
    {
        var lists = new List<uint[]>();
        var seen = new HashSet<uint[]>(ListKey.Instance);
        foreach (var other in maps)
            foreach (var c in other.Msb.Parts.ConnectCollisions)
                if (Target(c, other.Ds3, ids) == target && seen.Add(c.DispGroups))
                    lists.Add(c.DispGroups);
        return lists;
    }

    /// <summary>Writes one map's groups into its ported layout. Returns (pieces, collisions, connects) written.</summary>
    public static (int Pieces, int Collisions, int Connects) Apply(MSBE msb, MapPlan plan)
    {
        int pieces = 0, collisions = 0, connects = 0;
        foreach (var p in msb.Parts.MapPieces)
        {
            MapDrawGroups.Set(p.Unk1, ReadOnlySpan<uint>.Empty, plan.PieceDraw.GetValueOrDefault(p.Name) ?? plan.Fallback);
            pieces++;
        }
        foreach (var c in msb.Parts.Collisions)
            if (plan.CollisionDisplay.TryGetValue(c.Name, out var g))
            {
                MapDrawGroups.Set(c.Unk1, g, ReadOnlySpan<uint>.Empty);
                collisions++;
            }
        foreach (var c in msb.Parts.ConnectCollisions)
            if (plan.ConnectDisplay.TryGetValue(c.Name, out var g))
            {
                if (Empty(g))
                    MapDrawGroups.Clear(c.Unk1);
                else
                    MapDrawGroups.Set(c.Unk1, g, ReadOnlySpan<uint>.Empty);
                connects++;
            }
        msb.Parts.ConnectCollisions.RemoveAll(IsNothingConnect);
        plan.Numbers = LinkCollisionNumbers(msb, plan);
        FreeRoomCharacters(msb, plan);
        return (pieces, collisions, connects);
    }

    /// <summary>
    /// Characters standing on a room collision name no collision. Why (1.0.863-1.0.894, Darkeater Midir): Midir
    /// (c7150_9000) stands on his arena's room collision h012100, which shows only its room bit. His wake script ran
    /// (bar, music, flags), but he was never drawn, could not be locked on and never attacked. Game test A6 on 1.0.894:
    /// giving the room collisions the own bit drew him but left him frozen in one pose; leaving the room bits alone and
    /// emptying only his CollisionPartName gave the whole fight (breath, beam, bite). So a character tied to a room
    /// collision is kept switched off by it, and one tied to none is not. Done for every character on every room of
    /// every map (Midir, the Old Demon King, the Smouldering Lake and Farron mobs on room collisions); the rooms still
    /// hide what DS3 hides there.
    /// </summary>
    public static int FreeRoomCharacters(MSBE msb, MapPlan plan)
    {
        if (plan.Rooms.Count == 0)
            return 0;
        var rooms = new HashSet<string>(plan.Rooms, StringComparer.Ordinal);
        int freed = 0;
        foreach (var e in msb.Parts.Enemies)
            if (!string.IsNullOrEmpty(e.CollisionPartName) && rooms.Contains(e.CollisionPartName))
            {
                plan.RoomCharactersFreed.Add($"{e.Name} (was on {e.CollisionPartName})");
                e.CollisionPartName = "";
                freed++;
            }
        return freed;
    }

    /// <summary>
    /// Instance numbers (name suffix) of the "show nothing" connects #321 added (9700 + n), removed again on every map.
    /// Why (1.0.715-1.0.725, High Wall start): a connect collision makes Elden Ring load the map it names while the
    /// player stands on it. #321 gave every collision of a map with a DS3 doorway into a neighbour a connect into that
    /// neighbour, so the neighbour was loaded everywhere in the map, and its own low copies of this map (drawn whatever
    /// their groups) hung over it: the dark slabs at the High Wall start toward the tower and Lothric Castle, absent in
    /// 1.0.706. The castle black slab #321 aimed at is fixed by <see cref="MapNeighbourCopies"/> (#323, 1.0.718), which
    /// needs no extra connect. Neighbours now load only from DS3's own doorways again.
    /// </summary>
    public const int NothingConnectInstance = 9700;

    private static bool IsNothingConnect(MSBE.Part.ConnectCollision c) =>
        c.Name.Length > 5 && c.Name[^5] == '_' && int.TryParse(c.Name[^4..], out var n)
        && n >= NothingConnectInstance && n < DoorwayStandInInstance && c.InstanceID == n;

    private static bool IsDoorwayStandIn(MSBE.Part.Collision c) =>
        c.Name.Length > 5 && c.Name[^5] == '_' && int.TryParse(c.Name[^4..], out var n)
        && n >= DoorwayStandInInstance && n < DoorwayStandInInstance + DoorwayWords * 32 && c.InstanceID == n;

    /// <summary>
    /// Collision number of the doorway stand-in collision for list i: the doorway bit itself (words 4-7), so the number is
    /// a group the stand-in shows. Real collisions are numbered by their lowest display bit (own or border bit, words 0-3),
    /// so the two ranges never meet.
    /// </summary>
    public static int DoorwayNumber(int list) => DoorwayFirstWord * 32 + list;

    /// <summary>The doorway stand-in collisions sit this far below the collision they copy, out of every player's reach.</summary>
    public const float DoorwayStandInDrop = 5000f;

    /// <summary>Instance numbers (name suffix) of the doorway stand-in collisions: list i gets 9800 + i.</summary>
    public const int DoorwayStandInInstance = 9800;

    public static string DoorwayStandInName(string model, int list) => $"{model}_{DoorwayStandInInstance + list:D4}";

    /// <summary>
    /// Makes Elden Ring obey the groups. Every collision's <c>Unk2</c> holds exactly its display groups, and its number
    /// (<c>Unk2.Condition</c>) is one of those groups' bits: the config proven in game on 2026-11-26 (Control K, "V1":
    /// with it the castle's own pieces hid, and the player, people and enemies stayed visible).
    /// <para>
    /// Why not number collisions 0, 1, 2... (#314/#315): vanilla Stormveil's display bits ARE its collision numbers, so
    /// there putting a collision's own number bit into its Unk2 groups shows nothing extra. The port's bit layout is
    /// different (word 0 = each ported map's own bit, words 1-3 = border/room bits numbered across all maps, words 4-7 =
    /// doorway bits), so collision number n switched on layout bit n: number 10 = High Wall's own bit, numbers 32-40 =
    /// the border bits that High Wall's far shells of Lothric Castle (m45_01 m980010/12/14) are drawn by. Every castle
    /// collision with such a number showed those shells (Devin's playtest after #315: "lots of LOD models" in the
    /// castle). Now no collision or connect carries a bit that is not one of its own display groups, on every map.
    /// </para>
    /// <para>
    /// A connect collision names, by number, the collision of the NEXT map whose groups the next map uses while the
    /// player stands on the connect (vanilla: Stormveil's connects into m10_01 carry 30, m10_01 has collision number
    /// 30). For each DS3 doorway list into this map (<see cref="MapPlan.DoorwayLists"/>, numbered as <see cref="Build"/>
    /// numbers them) a stand-in collision is added: a copy of the map's first collision, <see cref="DoorwayStandInDrop"/>
    /// below it, showing only that doorway's bit and numbered with that bit (<see cref="DoorwayNumber"/>). Each connect
    /// into another map carries the same number, so whether the game reads a connect's number as "that collision" or as
    /// "that group", the next map shows exactly what DS3 shows through that doorway. A connect with no list names no
    /// collision (-1, as Elden Ring's open-world connects).
    /// </para>
    /// </summary>
    public static (int Numbered, int StandIns, int Connects) LinkCollisionNumbers(MSBE msb, MapPlan plan)
    {
        msb.Parts.Collisions.RemoveAll(IsDoorwayStandIn);
        var real = msb.Parts.Collisions.ToList();
        int lists = Math.Min(plan.DoorwayLists, DoorwayWords * 32);
        int numbered = 0;
        foreach (var c in real)
        {
            if (c.Unk2 is not { } u2)
                continue;
            if (WriteGroups(u2, MapDrawGroups.Display(c.Unk1)) >= 0)
                numbered++;
        }

        int standIns = 0;
        var template = real.FirstOrDefault(c => c.Unk2 is not null);
        if (template is not null)
            for (int list = 0; list < lists; list++)
            {
                var c = (MSBE.Part.Collision)template.DeepCopy();
                c.Name = DoorwayStandInName(template.ModelName, list);
                c.InstanceID = DoorwayStandInInstance + list;
                c.Position = template.Position with { Y = template.Position.Y - DoorwayStandInDrop };
                c.EntityID = 0;
                Array.Fill(c.EntityGroupIDs, 0u);
                c.LocationTextID = -1;
                c.PlayRegionID = -1;
                var g = new uint[8];
                SetBit(g, DoorwayNumber(list));
                MapDrawGroups.Set(c.Unk1, g, ReadOnlySpan<uint>.Empty);
                WriteGroups(c.Unk2!, g);
                msb.Parts.Collisions.Add(c);
                standIns++;
            }

        int connects = 0;
        foreach (var c in msb.Parts.ConnectCollisions)
        {
            if (c.Unk2 is not { } u2)
                continue;
            int list = plan.ConnectDisplay.TryGetValue(c.Name, out var g) ? DoorwayList(g) : -1;
            Array.Clear(u2.DispGroups);
            if (list >= 0)
            {
                u2.Condition = DoorwayNumber(list);
                SetBit(u2.DispGroups, DoorwayNumber(list));
                connects++;
            }
            else
                u2.Condition = -1;
        }
        return (numbered, standIns, connects);
    }

    /// <summary>
    /// Collisions and connects of a written layout whose Unk2 shows a group that is not one of their own display groups,
    /// or whose number is not one of their Unk2 groups (RULE 4: the port log's "number clashes", 0 on every map).
    /// </summary>
    public static List<string> NumberClashes(MSBE msb)
    {
        var bad = new List<string>();
        void Look(string name, MSBE.Part.UnkStruct1? u1, MSBE.Part.UnkStruct2? u2)
        {
            if (u2 is null || u1 is null)
                return;
            var display = MapDrawGroups.Display(u1);
            for (int w = 0; w < Math.Min(display.Length, u2.DispGroups.Length); w++)
                if ((u2.DispGroups[w] & ~display[w]) != 0)
                {
                    bad.Add($"{name}: Unk2 word {w} shows {u2.DispGroups[w] & ~display[w]:X8} beyond its display");
                    return;
                }
            if (u2.Condition >= 0 && (u2.Condition >= 32 * u2.DispGroups.Length || (u2.DispGroups[u2.Condition / 32] & (1u << (u2.Condition % 32))) == 0))
                bad.Add($"{name}: number {u2.Condition} is not one of its Unk2 groups");
        }
        foreach (var c in msb.Parts.Collisions)
            Look(c.Name, c.Unk1, c.Unk2);
        foreach (var c in msb.Parts.ConnectCollisions)
            Look(c.Name, c.Unk1, c.Unk2);
        return bad;
    }

    /// <summary>Unk2 groups = <paramref name="display"/>; number = its lowest bit (-1 with none). Returns the number.</summary>
    private static int WriteGroups(MSBE.Part.UnkStruct2 u2, ReadOnlySpan<uint> display)
    {
        Array.Clear(u2.DispGroups);
        int number = -1;
        for (int w = 0; w < Math.Min(display.Length, u2.DispGroups.Length); w++)
        {
            u2.DispGroups[w] = display[w];
            if (number < 0 && display[w] != 0)
                number = w * 32 + System.Numerics.BitOperations.TrailingZeroCount(display[w]);
        }
        u2.Condition = number;
        return number;
    }

    /// <summary>The doorway list a connect's display names (its one bit in words 4-7), or -1.</summary>
    public static int DoorwayList(uint[] display)
    {
        for (int bit = 0; bit < DoorwayWords * 32; bit++)
            if ((display[DoorwayFirstWord + bit / 32] & (1u << (bit % 32))) != 0)
                return bit;
        return -1;
    }

    /// <summary>
    /// The check (RULE 4): for every piece and every walkable cell inside its box (grown by <see cref="Reach"/>) of its
    /// own map or a joined one, whether DS3 shows it there and whether the port draws it there. Before = as builds before
    /// this change drew it (every piece of a loaded map from everywhere, PR #243 aside); after = with <paramref name="plan"/>, reading Elden
    /// Ring's groups the way DS3 reads its own (a neighbour's pieces through the doorway the player stands on).
    /// Counts (piece, cell) pairs where the port draws a piece DS3 hides, split by own map and neighbours, and the
    /// pairs where the port now hides a piece DS3 shows (should be 0).
    /// </summary>
    public sealed record Check(long NeighbourBefore, long NeighbourAfter, long OwnBefore, long OwnAfter, long HiddenButShown,
        Dictionary<MapId, (long Before, long After)> PerMap, List<string> Leftovers)
    {
        public List<string> WronglyHidden { get; init; } = [];
    }

    public static Check Verify(IReadOnlyList<MapData> maps, Plan plan)
    {
        var ids = maps.Select(m => m.Ds3).ToList();
        var byId = maps.ToDictionary(m => m.Ds3);
        var display = new Dictionary<(MapId, string), uint[]>();
        var doorways = new Dictionary<(MapId, string), List<(MapId Target, uint[] Display)>>();
        var erDoorways = new Dictionary<(MapId, string), List<(MapId Target, uint[] Display)>>();
        var joined = ids.ToDictionary(m => m, _ => new HashSet<MapId>());
        foreach (var m in maps)
        {
            foreach (var c in m.Msb.Parts.Collisions)
                display[(m.Ds3, c.Name)] = c.DispGroups;
            plan.Maps.TryGetValue(m.Er, out var mp);
            foreach (var c in m.Msb.Parts.ConnectCollisions)
                if (Target(c, m.Ds3, ids) is { } t)
                {
                    var key = (m.Ds3, c.CollisionName ?? "");
                    if (!doorways.TryGetValue(key, out var l))
                        doorways[key] = l = [];
                    l.Add((t, c.DispGroups));
                    if (!erDoorways.TryGetValue(key, out var e))
                        erDoorways[key] = e = [];
                    e.Add((t, mp?.ConnectDisplay.GetValueOrDefault(c.Name) ?? Enumerable.Repeat(0xFFFFFFFFu, 8).ToArray()));
                    joined[m.Ds3].Add(t);
                    joined[t].Add(m.Ds3);
                }
        }
        const float column = 32f;
        var floorIndex = new Dictionary<(int, int), List<(MapId Map, MapWorldFloor.Cell Cell)>>();
        foreach (var m in maps)
            foreach (var cell in m.Floor)
            {
                var key = ((int)MathF.Floor(cell.At.X / column), (int)MathF.Floor(cell.At.Z / column));
                if (!floorIndex.TryGetValue(key, out var list))
                    floorIndex[key] = list = [];
                list.Add((m.Ds3, cell));
            }
        long nb = 0, na = 0, ob = 0, oa = 0, wrong = 0;
        var perMap = new Dictionary<MapId, (long, long)>();
        var left = new Dictionary<string, long>();
        var wrongAt = new Dictionary<string, long>();
        foreach (var m in maps)
        {
            plan.Maps.TryGetValue(m.Er, out var mp);
            var draws = m.Msb.Parts.MapPieces.ToDictionary(p => p.Name, p => p.DrawGroups, StringComparer.Ordinal);
            long mb = 0, ma = 0;
            foreach (var piece in m.Pieces)
            {
                if (!draws.TryGetValue(piece.Name, out var draw))
                    continue;
                var er = mp?.PieceDraw.GetValueOrDefault(piece.Name) ?? mp?.Fallback;
                var lo = piece.Min - new Vector3(Reach);
                var hi = piece.Max + new Vector3(Reach);
                var pairs = new List<(MapId Floor, string Collision, bool Ds3, bool After)>();
                for (int x = (int)MathF.Floor(lo.X / column); x <= (int)MathF.Floor(hi.X / column); x++)
                    for (int z = (int)MathF.Floor(lo.Z / column); z <= (int)MathF.Floor(hi.Z / column); z++)
                    {
                        if (!floorIndex.TryGetValue((x, z), out var cells))
                            continue;
                        foreach (var (floorMap, cell) in cells)
                        {
                            bool own = floorMap == m.Ds3;
                            if (!own && !joined[m.Ds3].Contains(floorMap))
                                continue;
                            if (Vector3.Clamp(cell.At, lo, hi) != cell.At)
                                continue;
                            bool ds3Shows = ShownOn(m.Ds3, draw, floorMap, cell.Collision, display, doorways);
                            bool after;
                            if (er is null)
                                after = true;
                            else if (own)
                                after = mp is null || !mp.CollisionDisplay.TryGetValue(cell.Collision, out var cd) || Drawn(er, cd);
                            else
                                after = erDoorways.TryGetValue((floorMap, cell.Collision), out var list) && list.Any(l => l.Target == m.Ds3 && Drawn(er, l.Display));
                            if (ds3Shows && !after)
                            {
                                wrong++;
                                var key = $"{m.Ds3} {piece.Name} hidden on {floorMap} {cell.Collision}";
                                wrongAt[key] = wrongAt.GetValueOrDefault(key) + 1;
                            }
                            pairs.Add((floorMap, cell.Collision, ds3Shows, after));
                        }
                    }
                // Neighbours' floor: every cell where DS3 hides the piece counts (earlier builds drew all of a
                // loaded map). Own floor counts only for a piece standing over a neighbour (shown over none of the floor
                // around it), on its own doorway collisions into that neighbour: there the neighbour's real pieces show.
                var over = pairs.Any(q => q.Ds3) ? [] : pairs.Where(q => q.Floor != m.Ds3).GroupBy(q => q.Floor).Where(g => g.Count() >= MinCells).Select(g => g.Key).ToHashSet();
                foreach (var q in pairs.Where(q => !q.Ds3))
                {
                    if (q.Floor != m.Ds3)
                    {
                        nb++;
                        mb++;
                        if (q.After)
                        {
                            na++;
                            ma++;
                            var key = $"{m.Ds3} {piece.Name} over {q.Floor}";
                            left[key] = left.GetValueOrDefault(key) + 1;
                        }
                    }
                    else if (over.Count > 0 && doorways.TryGetValue((m.Ds3, q.Collision), out var dl) && dl.Any(d => over.Contains(d.Target)))
                    {
                        ob++;
                        if (q.After)
                            oa++;
                    }
                }
            }
            perMap[m.Er] = (mb, ma);
        }
        return new Check(nb, na, ob, oa, wrong, perMap,
            left.OrderByDescending(l => l.Value).Take(20).Select(l => $"{l.Key}: {l.Value} cells").ToList())
        {
            WronglyHidden = wrongAt.OrderByDescending(l => l.Value).Take(20).Select(l => $"{l.Key}: {l.Value} cells").ToList(),
        };
    }

    /// <summary>Whether a piece with these groups is drawn while the player stands where <paramref name="display"/> is shown.</summary>
    public static bool Drawn(uint[] draw, uint[] display) => MapDrawGroups.DrawnFrom(draw, display);
}
