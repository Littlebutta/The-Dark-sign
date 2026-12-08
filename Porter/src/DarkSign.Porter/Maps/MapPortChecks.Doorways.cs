using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> DoorwayChecks()
    {
        yield return ("world: a neighbour shows from each doorway only what DS3's doorway list shows; own stand-ins over the neighbour hide on that doorway only", Doorways);
        yield return ("neighbour copies: a map's low-detail copy of a joined neighbour becomes an asset hidden while that neighbour is loaded (Lothric Castle black slab)", NeighbourCopies);
        yield return ("rooms: a far view standing around every collision that shows it (Midir's arena walls) is kept and drawn only there, and the room shows only what DS3 shows from it", Backdrops);
        yield return ("shells: a big piece DS3 hides from a collision standing inside it (Grand Archives entrance hall walls) hides there and is drawn everywhere else", Shells);
        yield return ("rooms: border and room bits are numbered per map; maps never loaded together reuse them, maps up to two doorways apart never share one", RoomBitReuse);
        yield return ("floor copies: a DS3 filter-24 copy lying on a doorway gets that doorway's display and connect (Catacombs tunnel after the Abyss Watchers)", FloorCopies);
    }

    /// <summary>
    /// The Farron Keep doorway toward the Catacombs, in small: h006800 (filter 8) connects into m38; its floor copy h006809
    /// (filter 24) lies 3 cm above it on most of its cells; h001000 is unrelated floor; h002509 is a copy lying on no one
    /// floor. The copy takes h006800's groups and a connect into the same map; the stray copy and h001000 are untouched,
    /// and applying twice adds nothing.
    /// </summary>
    private static void FloorCopies()
    {
        var ds3 = new MSB3();
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h006800", ModelName = "h006800", HitFilterID = 8 });
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h006809", ModelName = "h006809", HitFilterID = MsbPort.Ds3FloorCopyFilter });
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h001000", ModelName = "h001000", HitFilterID = 8 });
        ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h002509", ModelName = "h002509", HitFilterID = MsbPort.Ds3FloorCopyFilter });
        var floor = new List<MapWorldFloor.Cell>();
        for (int i = 0; i < 10; i++)
        {
            floor.Add(new("h006800", new Vector3(300 + i * 4 + 1, -248.60f, -500)));
            if (i < 9)
                floor.Add(new("h006809", new Vector3(300 + i * 4 + 2, -248.57f, -500)));
            floor.Add(new("h001000", new Vector3(100 + i * 4, -200, -400)));
            floor.Add(new("h002509", new Vector3(500 + i * 4, -240, -500)));
        }
        floor.Add(new("h002509", new Vector3(101, -200, -400)));  // one cell on h001000: 1 of 11, not its floor
        var copies = MapFloorCopies.Find(ds3, floor);
        Expect(copies.Count == 1 && copies[0].Name == "h006809" && copies[0].Partner == "h006800",
            $"the copy's partner is the doorway it lies on ({string.Join(", ", copies.Select(c => c.Line))})");

        var msb = new MSBE();
        var door = new MSBE.Part.Collision { Name = "h006800", ModelName = "h006800" };
        var copy = new MSBE.Part.Collision { Name = "h006809", ModelName = "h006809" };
        var other = new MSBE.Part.Collision { Name = "h001000", ModelName = "h001000" };
        var stray = new MSBE.Part.Collision { Name = "h002509", ModelName = "h002509" };
        msb.Parts.Collisions.AddRange([door, copy, other, stray]);
        var doorGroups = new uint[8];
        doorGroups[0] = 1u << 7;
        doorGroups[1] = 1u << 4;
        var own = new uint[8];
        own[0] = 1u << 7;
        MapDrawGroups.Set(door.Unk1, doorGroups, ReadOnlySpan<uint>.Empty);
        door.Unk2.Condition = 7;
        Array.Copy(doorGroups, door.Unk2.DispGroups, 8);
        foreach (var c in new[] { copy, other, stray })
        {
            MapDrawGroups.Set(c.Unk1, own, ReadOnlySpan<uint>.Empty);
            c.Unk2.Condition = 7;
            Array.Copy(own, c.Unk2.DispGroups, 8);
        }
        var connect = new MSBE.Part.ConnectCollision { Name = "h006800_0000", ModelName = "h006800", CollisionName = "h006800", MapID = [38, 10, 0, 0] };
        connect.Unk2.Condition = -1;  // as the doorway pass leaves a connect that names no stand-in
        msb.Parts.ConnectCollisions.Add(connect);
        var (changed, added) = MapFloorCopies.Apply(msb, copies);
        MapFloorCopies.Apply(msb, copies);
        var mine = msb.Parts.ConnectCollisions.Where(c => c.CollisionName == "h006809").ToList();
        Expect(changed == 1 && added == 1 && mine.Count == 1 && mine[0].MapID.SequenceEqual(connect.MapID) && mine[0].ModelName == "h006809"
               && mine[0].Name == $"h006809_{MapFloorCopies.ConnectInstance:D4}",
            $"the copy connects into the doorway's map, once ({string.Join(", ", msb.Parts.ConnectCollisions.Select(c => $"{c.Name}->{c.CollisionName}"))})");
        Expect(msb.Parts.ConnectCollisions.Count == 2, "no connect on the unrelated floor or on the stray copy");
        Expect(MapDrawGroups.Display(copy.Unk1).ToArray().SequenceEqual(doorGroups) && copy.Unk2.DispGroups.AsSpan(0, 8).SequenceEqual(doorGroups) && copy.Unk2.Condition == 7,
            "the copy shows what the doorway shows");
        Expect(MapDrawGroups.Display(stray.Unk1).ToArray().SequenceEqual(own) && MapDrawGroups.Display(other.Unk1).ToArray().SequenceEqual(own),
            "the stray copy and the unrelated floor keep their groups");
        Expect(MapConnectDisplay.NumberClashes(msb).Count == 0, $"no number clashes ({string.Join(", ", MapConnectDisplay.NumberClashes(msb))})");
        MapConnectDisplay.Apply(msb, new MapConnectDisplay.MapPlan());
        Expect(msb.Parts.ConnectCollisions.Count == 2, "the doorway pass keeps the copy's connect (not taken for an old show-nothing connect)");
    }

    /// <summary>
    /// Darkeater Midir's arena as m51_00 has it, in small: arena collision h012100 (group 1) and city collision h001000
    /// (group 2). The arena surround m040001 (group 1) is a box around the whole map; inside it stand 12 city pieces
    /// (group 2), 3 arena pieces (group 1) and a city stand-in m900100 (group 3, drawn from a second city collision
    /// h002000). The surround passes the far view test (the city inside it is never drawn with it), but its only
    /// collision stands inside it, so it is a backdrop: kept, drawn from the arena only; and from the arena the city
    /// and its stand-in are hidden, as in DS3. A far view whose collision stands outside it is still left out.
    /// </summary>
    private static void Backdrops()
    {
        var ds3 = new MSB3();
        MSB3.Part.Collision Hit(string name, int bit)
        {
            var c = new MSB3.Part.Collision { Name = name, ModelName = name };
            Array.Clear(c.DrawGroups);
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = 1u << bit;
            ds3.Parts.Collisions.Add(c);
            return c;
        }
        Hit("h012100", 1);
        Hit("h001000", 2);
        Hit("h002000", 3);
        Hit("h003000", 4);
        var meshes = new Dictionary<string, List<MapModelPort.MeshInfo>>(StringComparer.OrdinalIgnoreCase);
        var boxes = new List<MapStandIns.PieceBox>();
        void Piece(string model, Vector3 at, float half, int vertices, uint groups)
        {
            var p = new MSB3.Part.MapPiece { Name = model + "_7000", ModelName = model, Position = at };
            Array.Clear(p.DrawGroups);
            p.DrawGroups[0] = groups;
            ds3.Parts.MapPieces.Add(p);
            var min = new Vector3(-half, -half / 4, -half);
            var max = new Vector3(half, half / 4, half);
            meshes[MapPorter.ModelNumber(model)] = [new MapModelPort.MeshInfo("M[ARSN]_l", "opaque", vertices, max - min, "m51_00_rock_wall_00_a") { Min = min, Max = max }];
            boxes.Add(new MapStandIns.PieceBox(p.Name, at + min, at + max, vertices, false));
        }
        Piece("m040001", Vector3.Zero, 900, 100, 0b0010);
        for (int i = 0; i < 12; i++)
            Piece($"m0010{i:00}", new Vector3(-300 + i * 50, 0, 200), 10, 1000, 0b0100);
        for (int i = 0; i < 3; i++)
            Piece($"m04010{i}", new Vector3(i * 20, -150, 0), 10, 500, 0b0010);
        Piece("m900100", new Vector3(0, 0, 300), 100, 1000, 0b1000);
        // A far view of the same city drawn only from a lookout far outside it (h003000, group 4).
        Piece("m901000", new Vector3(0, 0, 200), 350, 100, 0b10000);
        // A far view over the city drawn only from the arena (Midir's m040020_7147): none of the arena's floor is inside it.
        Piece("m040020", new Vector3(0, 0, 200), 340, 100, 0b0010);
        static IEnumerable<MapWorldFloor.Cell> Floor(string collision, Vector3 at) =>
            Enumerable.Range(-1, 3).SelectMany(i => Enumerable.Range(-1, 3).Select(k => new MapWorldFloor.Cell(collision, at + new Vector3(4 * i, 0, 4 * k))));
        var floor = Floor("h012100", new Vector3(0, -155, 0)).Concat(Floor("h001000", new Vector3(0, -2, 200)))
            .Concat(Floor("h002000", new Vector3(0, -2, 260))).Concat(Floor("h003000", new Vector3(3000, 0, 0))).ToList();

        var noFloor = MapStandIns.Find(ds3, meshes, new HashSet<string>());
        Expect(noFloor.FarViews.Contains("m040001_7000") && noFloor.Backdrops.Count == 0, "without the floor the surround is a far view, as up to 1.0.640: " + string.Join(" | ", noFloor.Lines));
        var judged = MapStandIns.Find(ds3, meshes, new HashSet<string>(), floor);
        Expect(!judged.LeftOut.Contains("m040001_7000") && judged.Backdrops.TryGetValue("m040001_7000", out var from) && from.SequenceEqual(["h012100"]),
            "the arena surround is a backdrop shown from the arena: " + string.Join(" | ", judged.Lines));
        Expect(judged.FarViews.Contains("m901000_7000"), "a far view whose collision stands outside it is still left out: " + string.Join(" | ", judged.Lines));
        Expect(!judged.LeftOut.Contains("m040020_7000") && judged.Backdrops.TryGetValue("m040020_7000", out var part) && part.SequenceEqual(["h012100"]),
            "a far view drawn only from a backdrop's room is part of its surroundings: " + string.Join(" | ", judged.Lines));
        Expect(MapStandIns.IsBackdrop([(10, 10)]) && MapStandIns.IsBackdrop([(5, 10), (12, 12)]) && !MapStandIns.IsBackdrop([(10, 10), (0, 30)])
               && !MapStandIns.IsBackdrop([(0, 0)]) && !MapStandIns.IsBackdrop([]), "the backdrop thresholds");

        var maps = new List<MapConnectDisplay.MapData>
        {
            new(MapId.Parse("m51_00_00_00"), MapId.Parse("m11_72_00_00"), ds3, boxes, floor) { Backdrops = judged.Backdrops },
        };
        var plan = MapConnectDisplay.Build(maps);
        var mp = plan.Maps[MapId.Parse("m11_72_00_00")];
        bool From(string piece, string collision) => MapConnectDisplay.Drawn(mp.PieceDraw[piece], mp.CollisionDisplay[collision]);
        Expect(From("m040001_7000", "h012100") && !From("m040001_7000", "h001000") && !From("m040001_7000", "h002000"), "the backdrop is drawn from its room only");
        Expect(From("m040100_7000", "h012100") && From("m040100_7000", "h001000"), "the arena's own pieces are drawn from the arena and, as before, from everywhere else");
        Expect(!From("m001000_7000", "h012100") && !From("m900100_7000", "h012100"), "from the arena the city and its stand-in are hidden, as in DS3");
        Expect(From("m001000_7000", "h001000") && From("m040100_7000", "h003000"), "away from the arena the own pieces are drawn, as before");
        Expect(!From("m900100_7000", "h001000") && From("m900100_7000", "h003000") && mp.Shells.ContainsKey("m900100_7000"),
            "the city's 200 m stand-in, a shell around h001000 that DS3 hides there, hides there too; the lookout still draws it");
        Expect(mp.Rooms.SequenceEqual(["h012100"]), "the room is reported: " + string.Join(",", mp.Rooms));
        var check = MapConnectDisplay.Verify(maps, plan);
        Expect(check.HiddenButShown == 0, $"{check.HiddenButShown} cells hide what DS3 shows: {string.Join(" | ", check.WronglyHidden)}");

        // A6 (1.0.894): Midir on the room collision was never switched on; with no collision named he fought. Characters on
        // a room collision name none; others keep theirs, and the room collision keeps only its room bit.
        var arena = new MSBE();
        var room = new MSBE.Part.Collision { Name = "h012100", ModelName = "h012100" };
        var city = new MSBE.Part.Collision { Name = "h001000", ModelName = "h001000" };
        arena.Parts.Collisions.Add(room);
        arena.Parts.Collisions.Add(city);
        var midir = new MSBE.Part.Enemy { Name = "c7150_9000", CollisionPartName = "h012100" };
        var knight = new MSBE.Part.Enemy { Name = "c1100_0000", CollisionPartName = "h001000" };
        arena.Parts.Enemies.Add(midir);
        arena.Parts.Enemies.Add(knight);
        MapConnectDisplay.Apply(arena, mp);
        Expect(midir.CollisionPartName == "" && knight.CollisionPartName == "h001000",
            $"the character on the room names no collision, others keep theirs ({midir.CollisionPartName}/{knight.CollisionPartName})");
        Expect(mp.RoomCharactersFreed.Count == 1 && mp.RoomCharactersFreed[0].StartsWith("c7150_9000"), "the freed character is reported: " + string.Join(",", mp.RoomCharactersFreed));
        Expect(MapDrawGroups.Display(room.Unk1).ToArray().SequenceEqual(mp.CollisionDisplay["h012100"]), "the room collision still shows only what DS3 shows from it");
    }

    /// <summary>
    /// Two DS3 maps in one space. A (m30_00) has doorway collision hA (shows A's group 1) with a connect into B that
    /// shows B's group 5, and collision hA2 far away (shows A's group 2, no doorway). B has a stand-in of A's ground
    /// (group 9, drawn only from B's own hB) and a border piece in group 5. A has a stand-in of B (group 2) standing
    /// over B's floor. With DS3's lists: from hA, B shows its border piece but not its stand-in of A; A's stand-in of B
    /// hides on hA and still shows on hA2; and nothing DS3 shows is hidden.
    /// </summary>
    private static void Doorways()
    {
        static MSB3.Part.MapPiece Piece(string name, int bit)
        {
            var p = new MSB3.Part.MapPiece { Name = name, ModelName = name[..7] };
            Array.Clear(p.DrawGroups);
            Array.Clear(p.DispGroups);
            p.DrawGroups[0] = 1u << bit;
            return p;
        }
        static MSB3.Part.Collision Hit(string name, int bit)
        {
            var c = new MSB3.Part.Collision { Name = name, ModelName = name };
            Array.Clear(c.DrawGroups);
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = 1u << bit;
            return c;
        }
        var a = new MSB3();
        a.Parts.Collisions.Add(Hit("h000100", 1));
        a.Parts.Collisions.Add(Hit("h000200", 2));
        var door = new MSB3.Part.ConnectCollision { Name = "h000100_0000", CollisionName = "h000100" };
        door.MapID[0] = 30; door.MapID[1] = 1;
        Array.Clear(door.DrawGroups);
        Array.Clear(door.DispGroups);
        door.DispGroups[0] = 1u << 5;
        a.Parts.ConnectCollisions.Add(door);
        a.Parts.MapPieces.Add(Piece("m000001_0000", 1));   // A's own ground at the doorway
        a.Parts.MapPieces.Add(Piece("m900001_0000", 2));   // A's stand-in of B
        var b = new MSB3();
        b.Parts.Collisions.Add(Hit("h000300", 9));
        b.Parts.MapPieces.Add(Piece("m900002_0000", 9));   // B's stand-in of A's ground
        b.Parts.MapPieces.Add(Piece("m000003_0000", 5));   // B's border piece
        static MapStandIns.PieceBox Box(string name, float x) => new(name, new Vector3(x - 8, -2, -8), new Vector3(x + 8, 10, 8), 100, false);
        static List<MapWorldFloor.Cell> Floor(string collision, float x) =>
            Enumerable.Range(-1, 3).SelectMany(i => Enumerable.Range(-1, 3).Select(k => new MapWorldFloor.Cell(collision, new Vector3(x + 4 * i, 0, 4 * k)))).ToList();
        var ids = (A: MapId.Parse("m30_00_00_00"), B: MapId.Parse("m30_01_00_00"));
        var maps = new List<MapConnectDisplay.MapData>
        {
            new(ids.A, MapId.Parse("m45_01_00_00"), a, [Box("m000001_0000", 0), Box("m900001_0000", 100)], [.. Floor("h000100", 0), .. Floor("h000200", 500)]),
            new(ids.B, MapId.Parse("m45_03_00_00"), b, [Box("m900002_0000", 0), Box("m000003_0000", 50)], Floor("h000300", 100)),
        };
        var plan = MapConnectDisplay.Build(maps);
        var pa = plan.Maps[MapId.Parse("m45_01_00_00")];
        var pb = plan.Maps[MapId.Parse("m45_03_00_00")];
        var doorShows = pa.ConnectDisplay["h000100_0000"];
        Expect(MapConnectDisplay.Drawn(pb.PieceDraw["m000003_0000"], doorShows), "B's border piece is shown through the doorway");
        Expect(!MapConnectDisplay.Drawn(pb.PieceDraw["m900002_0000"], doorShows), "B's stand-in of A is hidden through the doorway");
        Expect(!MapConnectDisplay.Drawn(pb.PieceDraw["m900002_0000"], pa.CollisionDisplay["h000200"]), "B is hidden from A's collision with no doorway to it");
        Expect(!MapConnectDisplay.Drawn(pa.PieceDraw["m900001_0000"], pa.CollisionDisplay["h000100"]), "A's stand-in of B hides on the doorway collision");
        Expect(MapConnectDisplay.Drawn(pa.PieceDraw["m900001_0000"], pa.CollisionDisplay["h000200"]), "A's stand-in of B still shows away from the doorway");
        Expect(MapConnectDisplay.Drawn(pa.PieceDraw["m000001_0000"], pa.CollisionDisplay["h000200"]), "A's own pieces are drawn from all of A's collisions");
        Expect(MapConnectDisplay.Drawn(pb.PieceDraw["m900002_0000"], pb.CollisionDisplay["h000300"]), "B's own pieces are drawn from B's collisions");
        var check = MapConnectDisplay.Verify(maps, plan);
        Expect(check.NeighbourBefore > 0 && check.NeighbourAfter == 0, $"neighbour clipping before {check.NeighbourBefore}, after {check.NeighbourAfter}");
        Expect(check.HiddenButShown == 0, $"{check.HiddenButShown} cells hide what DS3 shows");

        // The ported layout gets the groups in Elden Ring's fields (a piece's draw groups, a collision's display groups).
        var msb = new MSBE();
        var piece = new MSBE.Part.MapPiece { Name = "m900001_0000" };
        var hit = new MSBE.Part.Collision { Name = "h000100" };
        msb.Parts.MapPieces.Add(piece);
        msb.Parts.Collisions.Add(hit);
        MapConnectDisplay.Apply(msb, pa);
        Expect(!MapDrawGroups.DrawnFrom(MapDrawGroups.Draw(piece.Unk1), MapDrawGroups.Display(hit.Unk1)), "written groups hide the stand-in on the doorway collision");
        Expect(MapDrawGroups.IsEmpty(MapDrawGroups.Draw(hit.Unk1)), "a collision keeps no draw groups of its own");

        // Elden Ring finds collisions by number (Unk2.Condition): every collision is numbered, and A's connect into B
        // names B's stand-in collision for that doorway, which shows exactly the doorway's list.
        var connect = new MSBE.Part.ConnectCollision { Name = "h000100_0000", CollisionName = "h000100", MapID = [45, 3, 0, 0] };
        msb.Parts.ConnectCollisions.Add(connect);
        var away = new MSBE.Part.Collision { Name = "h000200", ModelName = "h000200" };
        msb.Parts.Collisions.Add(away);
        MapConnectDisplay.Apply(msb, pa);
        var msbB = new MSBE();
        var hitB = new MSBE.Part.Collision { Name = "h000300", ModelName = "h000300" };
        msbB.Parts.Collisions.Add(hitB);
        MapConnectDisplay.Apply(msbB, pb);
        MapConnectDisplay.Apply(msbB, pb);  // applying twice adds no second stand-in
        Expect(hit.Unk2.DispGroups.AsSpan(0, 8).SequenceEqual(MapDrawGroups.Display(hit.Unk1)) && hitB.Unk2.DispGroups.AsSpan(0, 8).SequenceEqual(MapDrawGroups.Display(hitB.Unk1)),
            "a collision's Unk2 groups are exactly its display groups (proven config V1; no collision-number bit beside them)");
        Expect(hit.Unk2.Condition >= 0 && (MapDrawGroups.Display(hit.Unk1)[hit.Unk2.Condition / 32] & (1u << (hit.Unk2.Condition % 32))) != 0,
            $"a collision's number is one of its own display bits ({hit.Unk2.Condition})");
        Expect(MapConnectDisplay.NumberClashes(msb).Count == 0 && MapConnectDisplay.NumberClashes(msbB).Count == 0,
            $"no collision number switches on a group of the bit layout: {string.Join(", ", MapConnectDisplay.NumberClashes(msb).Concat(MapConnectDisplay.NumberClashes(msbB)))}");
        // The #315 clash: a map with 41 collisions all showing the own bit; number 10 or 32-40 must not reach another map's bits.
        var many = new MSBE();
        for (int i = 0; i < 41; i++)
            many.Parts.Collisions.Add(new MSBE.Part.Collision { Name = $"h{i:D4}00", ModelName = $"h{i:D4}00" });
        var manyPlan = new MapConnectDisplay.MapPlan();
        var ownOnly = new uint[8];
        ownOnly[0] = 1u << 3;
        foreach (var c in many.Parts.Collisions)
            manyPlan.CollisionDisplay[c.Name] = ownOnly;
        MapConnectDisplay.Apply(many, manyPlan);
        Expect(many.Parts.Collisions.All(c => c.Unk2.Condition == 3 && c.Unk2.DispGroups.AsSpan(0, 8).SequenceEqual(ownOnly)),
            "41 collisions showing only the own bit carry only the own bit (no High Wall bit 10, no border bits 32-40)");
        var standIn = msbB.Parts.Collisions.Where(c => c != hitB).ToList();
        Expect(standIn.Count == pb.DoorwayLists && pb.DoorwayLists == 1, $"one stand-in per doorway list into B ({standIn.Count})");
        // 1.0.715-1.0.725 High Wall slabs: a connect loads the map it names, so a collision with no DS3 doorway into B must
        // get no connect into B (#321 gave it one, B loaded everywhere in A and drew its copies of A over A).
        Expect(msb.Parts.ConnectCollisions.Count == 1 && msb.Parts.ConnectCollisions[0] == connect,
            $"only DS3's own doorways connect into a neighbour; no added connects ({string.Join(", ", msb.Parts.ConnectCollisions.Select(c => c.Name))})");
        var stale = (MSBE.Part.ConnectCollision)connect.DeepCopy();
        stale.Name = "h000200_9700";
        stale.InstanceID = 9700;
        stale.CollisionName = "h000200";
        msb.Parts.ConnectCollisions.Add(stale);
        MapConnectDisplay.Apply(msb, pa);
        Expect(msb.Parts.ConnectCollisions.Count == 1, "an old show-nothing connect (_97xx) is removed");
        Expect(connect.Unk2.Condition == standIn[0].Unk2.Condition && connect.Unk2.Condition == MapConnectDisplay.DoorwayNumber(0),
            $"the connect names B's stand-in ({connect.Unk2.Condition} vs {standIn[0].Unk2.Condition})");
        Expect(MapDrawGroups.Display(standIn[0].Unk1).ToArray().SequenceEqual(doorShows), "the stand-in shows the doorway's list");
        Expect((doorShows[connect.Unk2.Condition / 32] & (1u << (connect.Unk2.Condition % 32))) != 0, "the connect's number is the doorway bit it shows");
        Expect(standIn[0].Position.Y <= hitB.Position.Y - MapConnectDisplay.DoorwayStandInDrop + 1, "the stand-in is far below");
        Expect(!MapConnectDisplay.Drawn(pb.PieceDraw["m900002_0000"], MapDrawGroups.Display(standIn[0].Unk1).ToArray())
               && MapConnectDisplay.Drawn(pb.PieceDraw["m000003_0000"], MapDrawGroups.Display(standIn[0].Unk1).ToArray()),
            "through the stand-in B shows its border piece and hides its stand-in of A");
    }

    /// <summary>
    /// High Wall (A, m30_00 -> m45_01) holds a low-detail shell of Lothric Castle (B, m30_01 -> m45_03), joined by a
    /// doorway; the castle's detail fills the shell's box. A second low piece of A stands over A's own detail, and a third
    /// over the detail of Painted World (C), which is not joined. Only the first is a copy; placed, it becomes an asset
    /// of its model, disabled while m45_03 is loaded, and the map piece is gone.
    /// </summary>
    private static void NeighbourCopies()
    {
        static MSB3.Part.MapPiece Piece(string name)
        {
            var p = new MSB3.Part.MapPiece { Name = name, ModelName = name[..7] };
            Array.Clear(p.DrawGroups);
            return p;
        }
        var a = new MSB3();
        var door = new MSB3.Part.ConnectCollision { Name = "h000100_0000", CollisionName = "h000100" };
        door.MapID[0] = 30; door.MapID[1] = 1;
        a.Parts.ConnectCollisions.Add(door);
        foreach (var n in new[] { "m980010_9500", "m980020_9500", "m980030_9500" })
            a.Parts.MapPieces.Add(Piece(n));
        var b = new MSB3();
        var c = new MSB3();
        static MapStandIns.PieceBox Box(string name, Vector3 at, float half, int vertices, bool low) =>
            new(name, at - new Vector3(half), at + new Vector3(half), vertices, low);
        var aBoxes = new List<MapStandIns.PieceBox>
        {
            Box("m980010_9500", new(500, 0, 0), 50, 80_000, true),
            Box("m980020_9500", new(0, 0, 0), 50, 80_000, true),
            Box("m980030_9500", new(-900, 0, 0), 50, 80_000, true),
        };
        for (int i = 0; i < 5; i++)
            aBoxes.Add(Box($"m00010{i}_0000", new(i * 10, 0, 0), 5, 30_000, false));
        var bBoxes = Enumerable.Range(0, 6).Select(i => Box($"m00020{i}_0000", new(480 + i * 8, 0, 0), 5, 40_000, false)).ToList();
        bBoxes.Add(Box("m900000_0000", new(500, 0, 0), 20, 99_000, true));   // B's own low piece does not count as detail
        var cBoxes = Enumerable.Range(0, 6).Select(i => Box($"m00030{i}_0000", new(-900 + i * 8, 0, 0), 5, 40_000, false)).ToList();
        var maps = new List<MapConnectDisplay.MapData>
        {
            new(MapId.Parse("m30_00_00_00"), MapId.Parse("m45_01_00_00"), a, aBoxes, []),
            new(MapId.Parse("m30_01_00_00"), MapId.Parse("m45_03_00_00"), b, bBoxes, []),
            new(MapId.Parse("m45_00_00_00"), MapId.Parse("m45_00_00_00"), c, cBoxes, []),
        };
        var copies = MapNeighbourCopies.Find(maps);
        Expect(copies.Count == 1 && copies[0] is { Piece: "m980010_9500", Covered: 6, CoveredVertices: 240_000 } && copies[0].NeighbourEr == MapId.Parse("m45_03_00_00"),
            "only the shell over the joined castle's detail is a copy: " + string.Join(" | ", copies.Select(x => x.Line)));
        Expect(MapNeighbourCopies.ModelKey(copies[0].Ds3, "m980010") == "m30_00_00_00_980010", "the model key reads like a cutscene map piece's");

        var er = new MSBE();
        er.Models.MapPieces.Add(new MSBE.Model.MapPiece { Name = "m980010" });
        er.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = "m980010_9500", ModelName = "m980010", Position = new Vector3(1, 2, 3) });
        var asset = new ObjectPort.Asset { Ds3Model = "m30_00_00_00_980010", Index = 0, Name = "AEG920_000", Converted = true };
        var notes = new List<string>();
        int replaced = MapNeighbourCopies.Place(er, copies, _ => asset, notes);
        var part = er.Parts.Assets.SingleOrDefault();
        Expect(replaced == 1 && er.Parts.MapPieces.Count == 0 && er.Models.MapPieces.Count == 0 && part is not null
               && part.ModelName == "AEG920_000" && part.Name == "AEG920_000_9000" && part.Position == new Vector3(1, 2, 3)
               && part.AssetUnk3.DisableWhenMapLoadedMapID.SequenceEqual(new sbyte[] { 45, 3, 0, 0 })
               && er.Models.Assets.Any(m => m.Name == "AEG920_000") && asset.Placed == 1,
            "the shell is an asset in its place, disabled while m45_03 is loaded, and the map piece is gone");
        var written = MSBE.Read(er.Write());
        Expect(written.Parts.Assets.Single().AssetUnk3.DisableWhenMapLoadedMapID.SequenceEqual(new sbyte[] { 45, 3, 0, 0 }), "the field survives writing the layout");
    }

    /// <summary>
    /// The Grand Archives in small: an outer shell (120 m, groups 3) around the entrance hall h000030 (shows group 1)
    /// and drawn from the courtyard h000100 outside it (shows 1 and 3); a small statue in the hall (group 3, 4 m) and
    /// the hall's own floor piece (group 1). The shell hides from the hall only; the statue, too small to be a shell,
    /// is drawn from everywhere as before; nothing DS3 shows is hidden.
    /// </summary>
    private static void Shells()
    {
        var ds3 = new MSB3();
        MSB3.Part.Collision Hit(string name, uint groups)
        {
            var c = new MSB3.Part.Collision { Name = name, ModelName = name };
            Array.Clear(c.DrawGroups);
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = groups;
            ds3.Parts.Collisions.Add(c);
            return c;
        }
        var boxes = new List<MapStandIns.PieceBox>();
        void Piece(string name, Vector3 at, float half, uint groups, int vertices = 1000)
        {
            var p = new MSB3.Part.MapPiece { Name = name, ModelName = name[..7], Position = at };
            Array.Clear(p.DrawGroups);
            p.DrawGroups[0] = groups;
            ds3.Parts.MapPieces.Add(p);
            boxes.Add(new MapStandIns.PieceBox(name, at - new Vector3(half), at + new Vector3(half), vertices, false));
        }
        Hit("h000030", 0b0010);
        Hit("h000100", 0b1010);
        Piece("m103010_1000", Vector3.Zero, 60, 0b1000);
        Piece("m103500_1000", new Vector3(0, 0, 0), 2, 0b1000);
        Piece("m103020_1000", new Vector3(0, -2, 0), 15, 0b0010);
        // A 140-vertex far wall standing 10 m beside the hall (m103000 by h000330), and a detailed one as near.
        Piece("m103000_1000", new Vector3(-45, 0, 0), 25, 0b1000, 140);
        Piece("m103001_1000", new Vector3(45, 0, 0), 25, 0b1000);
        static IEnumerable<MapWorldFloor.Cell> Floor(string collision, Vector3 at) =>
            Enumerable.Range(-1, 3).SelectMany(i => Enumerable.Range(-1, 3).Select(k => new MapWorldFloor.Cell(collision, at + new Vector3(4 * i, 0, 4 * k))));
        var floor = Floor("h000030", new Vector3(0, -2, 0)).Concat(Floor("h000100", new Vector3(200, -2, 0))).ToList();
        var maps = new List<MapConnectDisplay.MapData> { new(MapId.Parse("m34_01_00_00"), MapId.Parse("m38_13_00_00"), ds3, boxes, floor) };
        var plan = MapConnectDisplay.Build(maps);
        var mp = plan.Maps[MapId.Parse("m38_13_00_00")];
        bool From(string piece, string collision) => MapConnectDisplay.Drawn(mp.PieceDraw[piece], mp.CollisionDisplay[collision]);
        Expect(!From("m103010_1000", "h000030") && From("m103010_1000", "h000100"), "the shell hides in the hall and shows from the courtyard");
        Expect(From("m103500_1000", "h000030") && From("m103500_1000", "h000100"), "the small statue is drawn from everywhere, as before");
        Expect(From("m103020_1000", "h000030") && From("m103020_1000", "h000100"), "the hall's own floor piece is drawn from everywhere");
        Expect(!From("m103000_1000", "h000030") && From("m103000_1000", "h000100"), "the low far wall beside the hall hides there too");
        Expect(From("m103001_1000", "h000030"), "a detailed piece beside the hall, not around it, is drawn as before");
        Expect(mp.Shells.TryGetValue("m103010_1000", out var hiders) && hiders.SequenceEqual(["h000030"]) && mp.Shells.Count == 2,
            "the shell and where it hides are reported: " + string.Join(", ", mp.Shells.Keys));
        Expect(plan.Notes.Any(n => n.Contains("shells") && n.Contains("m103010_1000")), "the port log names it: " + string.Join(" | ", plan.Notes));
        var check = MapConnectDisplay.Verify(maps, plan);
        Expect(check.HiddenButShown == 0, $"{check.HiddenButShown} cells hide what DS3 shows: {string.Join(" | ", check.WronglyHidden)}");
        // A doorway collision inside the shell (h000030 opening onto the castle) hides it with the shell bit, not a
        // border class of its own: 1.0.961's shells used up all 96 border bits and rooms lost theirs.
        var door = new MSB3.Part.ConnectCollision { Name = "h000030_0000", CollisionName = "h000030" };
        door.MapID[0] = 30; door.MapID[1] = 0;
        Array.Clear(door.DrawGroups);
        Array.Clear(door.DispGroups);
        door.DispGroups[0] = 1;
        ds3.Parts.ConnectCollisions.Add(door);
        var castle = new MSB3();
        var wall = new MSB3.Part.Collision { Name = "h009000", ModelName = "h009000" };
        Array.Clear(wall.DispGroups);
        wall.DispGroups[0] = 1;
        castle.Parts.Collisions.Add(wall);
        var joined = new List<MapConnectDisplay.MapData>
        {
            maps[0],
            new(MapId.Parse("m30_00_00_00"), MapId.Parse("m45_01_00_00"), castle, [], Floor("h009000", new Vector3(900, 0, 0)).ToList()),
        };
        var joinedPlan = MapConnectDisplay.Build(joined);
        var jp = joinedPlan.Maps[MapId.Parse("m38_13_00_00")];
        Expect(!MapConnectDisplay.Drawn(jp.PieceDraw["m103010_1000"], jp.CollisionDisplay["h000030"]) && MapConnectDisplay.Drawn(jp.PieceDraw["m103010_1000"], jp.CollisionDisplay["h000100"]),
            "with a doorway on the hall the shell still hides there and shows from the courtyard");
        Expect(joinedPlan.Notes.Any(n => n.Contains("border and room classes 0 on")), "the shell takes no border bit: " + string.Join(" | ", joinedPlan.Notes));
        // The written collision is numbered by its own bit, never by a shell bit.
        var msb = new MSBE();
        var hall = new MSBE.Part.Collision { Name = "h000100", ModelName = "h000100" };
        msb.Parts.Collisions.Add(hall);
        MapConnectDisplay.Apply(msb, mp);
        Expect(hall.Unk2.Condition == System.Numerics.BitOperations.TrailingZeroCount(mp.CollisionDisplay["h000100"][0]) && MapConnectDisplay.NumberClashes(msb).Count == 0,
            $"the courtyard keeps its own-bit number ({hall.Unk2.Condition})");
    }

    /// <summary>
    /// Four maps in a row (A-B-C-D, a doorway between each pair), each with a room (collision hR, from which a backdrop
    /// is drawn, hiding the map's other piece). A and D are three doorways apart and share a room bit; A, B and C
    /// (two apart at most) each get their own, and every room still hides its piece and draws its backdrop.
    /// </summary>
    private static void RoomBitReuse()
    {
        var names = new[] { "m30_00_00_00", "m30_01_00_00", "m31_00_00_00", "m32_00_00_00" };
        var slots = new[] { "m45_01_00_00", "m45_03_00_00", "m45_04_00_00", "m45_05_00_00" };
        var maps = new List<MapConnectDisplay.MapData>();
        for (int i = 0; i < 4; i++)
        {
            var msb = new MSB3();
            var room = new MSB3.Part.Collision { Name = "h000100", ModelName = "h000100" };
            Array.Clear(room.DrawGroups);
            Array.Clear(room.DispGroups);
            room.DispGroups[0] = 1;
            msb.Parts.Collisions.Add(room);
            foreach (var (name, bit) in new[] { ("m040001_0000", 0), ("m001000_0000", 1) })
            {
                var p = new MSB3.Part.MapPiece { Name = name, ModelName = name[..7] };
                Array.Clear(p.DrawGroups);
                p.DrawGroups[0] = 1u << bit;
                msb.Parts.MapPieces.Add(p);
            }
            foreach (int j in new[] { i - 1, i + 1 })
            {
                if (j < 0 || j > 3)
                    continue;
                var door = new MSB3.Part.ConnectCollision { Name = $"h000100_000{j}", CollisionName = "h000100" };
                var id = MapId.Parse(names[j]);
                door.MapID[0] = (byte)id.Area; door.MapID[1] = (byte)id.Block;
                Array.Clear(door.DrawGroups);
                Array.Clear(door.DispGroups);
                msb.Parts.ConnectCollisions.Add(door);
            }
            var floor = Enumerable.Range(0, 9).Select(k => new MapWorldFloor.Cell("h000100", new Vector3(1000 * i + 4 * (k % 3), 0, 4 * (k / 3)))).ToList();
            var boxes = new List<MapStandIns.PieceBox> { new("m040001_0000", new Vector3(1000 * i - 5, -5, -5), new Vector3(1000 * i + 15, 5, 15), 100, false),
                new("m001000_0000", new Vector3(1000 * i + 200, 0, 0), new Vector3(1000 * i + 202, 2, 2), 100, false) };
            var backdrops = new Dictionary<string, IReadOnlyList<string>> { ["m040001_0000"] = ["h000100"] };
            maps.Add(new(MapId.Parse(names[i]), MapId.Parse(slots[i]), msb, boxes, floor) { Backdrops = backdrops });
        }
        var plan = MapConnectDisplay.Build(maps);
        int Room(int i) => System.Numerics.BitOperations.TrailingZeroCount(plan.Maps[MapId.Parse(slots[i])].CollisionDisplay["h000100"][MapConnectDisplay.BorderFirstWord]);
        var bits = Enumerable.Range(0, 4).Select(Room).ToList();
        Expect(bits.Take(3).Distinct().Count() == 3 && bits[3] == bits[0], "A, B and C get their own room bit, D reuses A's: " + string.Join(" ", bits));
        for (int i = 0; i < 4; i++)
        {
            var mp = plan.Maps[MapId.Parse(slots[i])];
            Expect(MapConnectDisplay.Drawn(mp.PieceDraw["m040001_0000"], mp.CollisionDisplay["h000100"]) && !MapConnectDisplay.Drawn(mp.PieceDraw["m001000_0000"], mp.CollisionDisplay["h000100"]),
                $"{names[i]}: the room draws its backdrop and hides the rest");
        }
        Expect(plan.Notes.Any(n => n.Contains("border and room classes 4 on 4 maps") && n.Contains("at most 3 of 96")), string.Join(" | ", plan.Notes));
    }
}
