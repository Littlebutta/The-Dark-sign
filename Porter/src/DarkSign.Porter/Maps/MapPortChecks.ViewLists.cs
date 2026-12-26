using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> ViewListChecks()
    {
        yield return ("view lists: every floor and doorway shows the pieces and objects DS3 shows from it, by Elden Ring's rule, and nothing else", ViewLists);
        yield return ("view lists: a collision the port leaves out keeps its place in the layout, so the navmesh list still lines up", CollisionPlaces);
    }

    private static uint[] Bits(params int[] bits)
    {
        var g = new uint[8];
        foreach (var b in bits)
            g[b / 32] |= 1u << (b % 32);
        return g;
    }

    private static void SetGroups(MSB3.Part p, uint[] draw, uint[]? shows = null)
    {
        draw.CopyTo(p.DrawGroups, 0);
        (shows ?? new uint[8]).CopyTo(p.DispGroups, 0);
    }

    /// <summary>"map-diag view-lists" rewrites a built layout to each mode and back, in any order.</summary>
    private static void ViewListModes(MSBE wall)
    {
        // Gael's night sky: one dome from the hall, its twin from the yard.
        foreach (var (name, list) in new[] { ("AEG200_000_9000", Bits(3)), ("AEG200_000_9001", Bits(255)) })
        {
            var dome = ObjectPort.NewPart();
            (dome.Name, dome.ModelName, dome.Position) = (name, "AEG200_000", new Vector3(5, 5, 5));
            MapDrawGroups.Set(dome.Unk1, list, Bits([0, .. Enumerable.Range(1, 255).Where(b => (list[b / 32] & (1u << (b % 32))) != 0)]));
            wall.Parts.Assets.Add(dome);
        }
        var before = new HashSet<string> { "m980010_0000" };
        string Lists() => string.Join(" ", wall.Parts.MapPieces.Select(p => (p.Name, p.Unk1, p.Position)).Concat(wall.Parts.Assets.Select(a => (a.Name, a.Unk1, a.Position)))
            .Select(p => $"{p.Name}:{string.Join(",", p.Unk1.DisplayGroups)}/{string.Join(",", p.Unk1.CollisionMask)}@{p.Position}"));
        string built = Lists();
        MapViewLists.State Set(MapViewLists.Mode? mode) => MapViewLists.Switch(wall, mode, before);
        Expect(Set(null) == new MapViewLists.State(0, 7, 7, 0, 0) && Lists() == built, $"reading changes nothing: {Set(null)}");
        Expect(Set(MapViewLists.Mode.Drop) == new MapViewLists.State(0, 7, 0, 0, 0), $"drop: {Set(null)}");
        // The low copy of the castle and both domes keep DS3's lists.
        Expect(Set(MapViewLists.Mode.Near) == new MapViewLists.State(0, 3, 3, 4, 0), $"near: {Set(null)}");
        // The low copy and the dome fewer floors show are out of the way (their lists stay, for the way back).
        Expect(Set(MapViewLists.Mode.Old) is { OutOfTheWay: 2, ShownEverywhere: 5 } && wall.Parts.MapPieces.Single(p => p.Name == "m980010_0000").Position.Y < -4000
               && wall.Parts.Assets.Single(a => a.Name == "AEG200_000_9000").Position.Y == 5, $"old: {Set(null)}");
        Expect(Set(MapViewLists.Mode.Old).OutOfTheWay == 2 && Set(MapViewLists.Mode.Near).OutOfTheWay == 0, "twice moves nothing twice, and near puts them back");
        Set(MapViewLists.Mode.Old);
        Expect(Set(MapViewLists.Mode.Stay) == new MapViewLists.State(0, 7, 7, 0, 0) && Lists() == built, "stay puts back what the build wrote");
        wall.Parts.Assets.RemoveAll(a => a.ModelName == "AEG200_000");
    }

    /// <summary>
    /// The High Wall and Lothric Castle in small. High Wall: a hall (group 3), a yard (group 200) and the low copy of the
    /// castle (group 40), which the hall's floor shows and the doorway's hides; a floor copy over both floors, with no
    /// list; a torch that names the hall's floor and a banner with no group. Castle: its gate (group 0) and its own low
    /// copy of the High Wall (group 7), which its doorway into the High Wall never shows.
    /// </summary>
    private static void ViewLists()
    {
        MapId wallId = MapId.Parse("m30_00_00_00"), wallEr = MapId.Parse("m45_01_00_00"), castleId = MapId.Parse("m30_01_00_00"), castleEr = MapId.Parse("m45_03_00_00");
        MSB3.Part.Collision Hit(MSB3 msb, string name, uint[] draw, uint[] shows, byte filter = 8)
        {
            var c = new MSB3.Part.Collision { Name = name, ModelName = name, HitFilterID = filter };
            SetGroups(c, draw, shows);
            msb.Parts.Collisions.Add(c);
            return c;
        }
        void Piece(MSB3 msb, string name, uint[] draw)
        {
            var p = new MSB3.Part.MapPiece { Name = name, ModelName = name[..7] };
            SetGroups(p, draw);
            msb.Parts.MapPieces.Add(p);
        }
        void Object(MSB3 msb, string name, uint[] draw, string? on = null)
        {
            var o = new MSB3.Part.Object { Name = name, ModelName = name[..7], CollisionName = on };
            SetGroups(o, draw);
            msb.Parts.Objects.Add(o);
        }
        var wall = new MSB3();
        Hit(wall, "h000100", Bits(3), Bits(3, 40));
        Hit(wall, "h000200", Bits(200), Bits(200, 3, 255));
        Hit(wall, "h000209", Bits(), Bits(), MsbPort.Ds3FloorCopyFilter);
        Hit(wall, "h900000", Bits(), Bits(), 15);
        Piece(wall, "m000100_0000", Bits(3));
        Piece(wall, "m000200_0000", Bits(200));
        Piece(wall, "m980010_0000", Bits(40));
        Piece(wall, "m000300_0000", Bits());
        Object(wall, "o000100_0000", Bits(), "h000100");
        Object(wall, "o000200_0000", Bits());
        Object(wall, "o000300_0000", Bits(200), "h000100");
        var connect = new MSB3.Part.ConnectCollision { Name = "h000200_0000", ModelName = "h000200", CollisionName = "h000200" };
        new byte[] { 30, 1, 0, 0 }.CopyTo(connect.MapID, 0);
        SetGroups(connect, Bits(), Bits(0));
        wall.Parts.ConnectCollisions.Add(connect);
        var castle = new MSB3();
        Hit(castle, "h001000", Bits(0), Bits(0, 7));
        Piece(castle, "m001000_0000", Bits(0));
        Piece(castle, "m900200_0000", Bits(7));

        var cells = new List<MapWorldFloor.Cell>();
        for (int i = 0; i < 8; i++)
        {
            cells.Add(new(i < 5 ? "h000100" : "h000200", new Vector3(i * 4 + 1, 0.5f, 1)));
            cells.Add(new("h000209", new Vector3(i * 4 + 2, 0.6f, 1)));
        }
        var world = new List<MapViewLists.MapData>
        {
            new(wallId, wallEr, wall) { Floor = cells, Rooms = new HashSet<string> { "h000100" } },
            new(castleId, castleEr, castle),
        };
        var plans = MapViewLists.Build(world);
        var plan = plans[wallId];
        Expect(plan.Always == 0 && plans[castleId].Always == 1, $"the always-on group is the first no part uses: {plan.Always}, {plans[castleId].Always}");
        Expect(plan.Filled.Count == 2 && plan.Filled["h000209"].SequenceEqual(["h000100", "h000200"]) && plan.Filled["h900000"].Count == 0,
            $"the floor copy shows what both floors under it show: {string.Join(", ", plan.Filled.Select(f => $"{f.Key}: {string.Join("+", f.Value)}"))}");

        MSBE Layout(MSB3 ds3, MapId id, MapId er)
        {
            var msb = MsbPort.Convert(ds3, new MSBE(), id, er, world.Select(m => (m.Ds3, m.Er)).ToList(), new MSBE.Part.ConnectCollision()).Msb;
            var parts = MapViewLists.PartGroups(ds3);
            foreach (var o in ds3.Parts.Objects)
            {
                var asset = ObjectPort.NewPart();
                asset.Name = o.Name;
                MapViewLists.Write(asset.Unk1, MapViewLists.GroupsOf(o, parts));
                msb.Parts.Assets.Add(asset);
            }
            return msb;
        }
        var wallMsb = Layout(wall, wallId, wallEr);
        var castleMsb = Layout(castle, castleId, castleEr);
        // A grace copied from an Elden Ring map brings that map's groups.
        var grace = ObjectPort.NewPart();
        grace.Name = "AEG099_060_9000";
        MapDrawGroups.Set(grace.Unk1, Bits(77), Bits(77));
        wallMsb.Parts.Assets.Add(grace);
        wallMsb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c1000_0000", CollisionPartName = "h000100" });
        wallMsb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c1000_0001", CollisionPartName = "h000200" });
        MapViewLists.Apply(wallMsb, plan, world[0].Rooms);
        var result = MapViewLists.Apply(wallMsb, plan, world[0].Rooms);  // twice: the second pass changes nothing
        MapViewLists.Apply(castleMsb, plans[castleId], world[1].Rooms);

        MSBE.Part.UnkStruct2 Floor(string name) => wallMsb.Parts.Collisions.Single(c => c.Name == name).Unk2;
        string Shown(MSBE msb, MSBE.Part.UnkStruct2 list) => string.Join(" ", msb.Parts.MapPieces.Select(p => (p.Name, p.Unk1)).Concat(msb.Parts.Assets.Select(a => (a.Name, a.Unk1)))
            .Where(p => MapViewLists.ShownInEldenRing(p.Unk1, list.DispGroups)).Select(p => p.Name));
        Expect(Shown(wallMsb, Floor("h000100")) == "m000100_0000 m980010_0000 m000300_0000 o000100_0000 o000200_0000 o000300_0000 AEG099_060_9000", $"the hall: {Shown(wallMsb, Floor("h000100"))}");
        Expect(Shown(wallMsb, Floor("h000200")) == "m000100_0000 m000200_0000 m000300_0000 o000100_0000 o000200_0000 o000300_0000 AEG099_060_9000", $"the yard: {Shown(wallMsb, Floor("h000200"))}");
        Expect(Shown(wallMsb, Floor("h000209")).Split(' ').Length == 8, "the floor copy shows both");
        var doorway = wallMsb.Parts.ConnectCollisions.Single();
        Expect(Shown(castleMsb, doorway.Unk2) == "m001000_0000", $"through the doorway: {Shown(castleMsb, doorway.Unk2)}");
        Expect(doorway.Unk2.Condition == 1, "the doorway's number is the castle's always-on group");
        Expect(!MapViewLists.ShownInEldenRing(castleMsb.Parts.MapPieces[0].Unk1, new uint[8]), "an empty list shows nothing");
        foreach (var c in wallMsb.Parts.Collisions)
            Expect(c.Unk2.Condition == plan.Always && MapDrawGroups.Display(c.Unk1).SequenceEqual(Bits(plan.Always)) && MapViewLists.ShownInEldenRing(c.Unk1, c.Unk2.DispGroups),
                $"{c.Name}: characters on it are shown from everywhere");
        foreach (var p in wallMsb.Parts.MapPieces.Where(p => !MapDrawGroups.IsEmpty(MapDrawGroups.Display(p.Unk1))))
            Expect((MapDrawGroups.Draw(p.Unk1)[plan.Always / 32] & (1u << (plan.Always % 32))) != 0 && p.Unk1.Condition2 == 1, $"{p.Name} stays loaded while hidden");
        Expect(result is { Pieces: 3, Assets: 2, HostLists: 0 } && result.Freed.Count == 0 && wallMsb.Parts.Enemies[0].CollisionPartName == "" && wallMsb.Parts.Enemies[1].CollisionPartName == "h000200",
            $"three pieces and two objects have lists, the character in the closed room names no floor: {result}");

        ViewListModes(wallMsb);

        var written = new Dictionary<MapId, (MapViewLists.MapData, MSBE)> { [wallId] = (world[0], wallMsb), [castleId] = (world[1], castleMsb) };
        var ids = world.Select(m => m.Ds3).ToList();
        var check = MapViewLists.Check(world[0], ids, written);
        Expect(check is { Floors: 3, Missing: 0, Extra: 0, HiddenPairs: 3 }, check.Line);
        MapDrawGroups.Clear(wallMsb.Parts.MapPieces.Single(p => p.Name == "m980010_0000").Unk1);
        Floor("h000100").DispGroups[0] &= ~(1u << 3);
        var broken = MapViewLists.Check(world[0], ids, written);
        Expect(broken is { Missing: 1, Extra: 1 }, $"the check sees a piece shown everywhere and one gone: {broken.Line}");
    }

    /// <summary>A DS3 collision with a filter Elden Ring lacks (14) sits between two floors: its place stays, its hit goes far below.</summary>
    private static void CollisionPlaces()
    {
        var ds3 = new MSB3();
        foreach (var (name, filter) in new (string, byte)[] { ("h900001", 14), ("h000100", 8), ("h900002", 14), ("h000200", 8) })
            ds3.Parts.Collisions.Add(new MSB3.Part.Collision { Name = name, ModelName = name, HitFilterID = filter, Position = new Vector3(1, 2, 3) });
        var msb = MsbPort.Convert(ds3, new MSBE(), Ds3Id, ErId).Msb;
        var hits = msb.Parts.Collisions;
        Expect(string.Join(" ", hits.Select(c => c.Name)) == "h000100_9800 h000100 h000100_9801 h000200", string.Join(" ", hits.Select(c => c.Name)));
        Expect(hits[0].Position == new Vector3(1, 2 - MapViewLists.PlaceholderDrop, 3) && hits[0].ModelName == "h000100" && hits[0].HitFilterID == MSBE.Part.Collision.HitFilterType.Standard
               && hits[1].Position == new Vector3(1, 2, 3), "the stand-in is a copy of an ordinary floor, far below");
        Expect(string.Join(" ", msb.Models.Collisions.Select(m => m.Name)) == "h000100 h000200", "the left-out collisions' models are not named");
    }
}
