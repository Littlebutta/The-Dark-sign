using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of the worlds of other characters the player can step into (<see cref="Visits"/>).</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> VisitChecks()
    {
        yield return ("visits: DS3's entries, layers and signs give each visit its state, its flag and the way back", VisitPlan);
        yield return ("visits: the map file gets Elden Ring's entry, a spawn point to arrive at and one to come back to", VisitPlaces);
        yield return ("visits: who stands only in a visited world is placed, and is off the layers of the map's own world", VisitPeople);
        yield return ("visits: the map script sends the player home, and the flag of a visit done is one a visit keeps", VisitEnds);
        yield return ("visits: a slot gets a row per state in Elden Ring's Ceremony table", VisitRows);
    }

    private const int VisitHost = 4000707, VisitFoe = 4000161, VisitLord = 4000725, VisitSign = 4001170, VisitPlace = 4002171;

    private static MapStates.MapInfo VisitStates()
    {
        var rows = new Dictionary<int, int[]>(CeremonyRows) { [40001000] = [0, 12, 0], [40001200] = [0, 14, 0] };
        return MapStates.Build(MapStates.LayersByMap(rows), new Dictionary<MapId, SortedSet<int>> { [Ds3Id] = [0, 10] }).Single(m => m.Ds3 == Ds3Id);
    }

    /// <summary>
    /// <see cref="StatesMsb"/> (own states on the bits 0 and 1) with a visit to a host and a foe at a sign (bit 14), one to
    /// a lord who is invaded with an item (bit 12), and one of a map that isn't this one.
    /// </summary>
    private static MSB3 VisitMsb()
    {
        var ds3 = StatesMsb();
        foreach (var e in ds3.Parts.Enemies)
            e.MapStudioLayer |= 1u << 14;
        ds3.Parts.Enemies[^1].MapStudioLayer = 0x43F; // gone in both visited worlds
        var collision = ds3.Parts.Collisions[0].Name;
        void Person(string name, int entity, uint layer) => ds3.Parts.Enemies.Add(new MSB3.Part.Enemy
            { Name = name, ModelName = "c1240", EntityID = entity, NPCParamID = 124000, CollisionName = collision, MapStudioLayer = layer });
        Person("c1240_0010", VisitHost, 0xFFF04000);
        Person("c1240_0011", VisitFoe, 0xFFF04000);
        Person("c1240_0012", VisitLord, 0xFFFF1000);
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o000499" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o000499_0000", ModelName = "o000499", EntityID = VisitSign, MapStudioLayer = 0xFFFFFFFF,
            Position = new Vector3(101, 0, 50), Rotation = new Vector3(0, 90, 0) });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "in front of the fog", EntityID = VisitPlace, Shape = new MSB.Shape.Sphere(2), Position = new Vector3(100, 0, 50) });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "the yard", Shape = new MSB.Shape.Sphere(10), Position = new Vector3(300, 4, 0) });
        ds3.Regions.InvasionPoints.Add(new MSB3.Region.InvasionPoint { Name = "beside the host", EntityID = 4002170, Shape = new MSB.Shape.Point(), Position = new Vector3(200, 5, 0), Rotation = new Vector3(0, 45, 0) });
        ds3.Regions.InvasionPoints.Add(new MSB3.Region.InvasionPoint { Name = "far from the lord", EntityID = 4002150, Shape = new MSB.Shape.Point(), Position = new Vector3(280, 4, 0) });
        void Visit(string name, int host, int ceremony, int arrival, int role, string place) => ds3.Events.PseudoMultiplayers.Add(new MSB3.Event.PseudoMultiplayer
            { Name = name, HostEntityID = host, EventFlagID = 13104170, UnkT0C = ceremony, UnkT10 = arrival, UnkT14 = role, PointName = place });
        Visit("helper", VisitHost, 40001200, 4002170, 1024, "in front of the fog");
        Visit("another map's", VisitHost, 32001200, 4002170, 1024, "in front of the fog");
        Visit("invader", VisitLord, 40001000, 4002150, 769, "the yard");
        return ds3;
    }

    /// <summary>DS3's lines: the sign with its flag and object, the kill that ends the invasion.</summary>
    private static EMEVD VisitScript() => OneEvent(0,
        Ins(2000, 6, 20005060u, 8260, 8261, 14001172, 14004171, 14005171, 10012031, 9360, VisitSign, 30001), Ins(2000, 6, 20005061u, 8240, VisitLord));

    private static void VisitPlan() => WithStates(() =>
    {
        var ds3 = VisitMsb();
        var visits = Visits.Of(ds3, Ds3Id);
        Expect(visits.Select(v => (v.Name, v.State, v.Bit, v.Layer, v.Role)).SequenceEqual([("helper", 20, 2, 14, 0), ("invader", 30, 3, 12, 1)]),
            "two visits of this map: " + string.Join(" ", visits.Select(v => $"{v.Name} {v.State}/{v.Bit} from bit {v.Layer} role {v.Role}")));
        Expect(MapStates.OwnLayers(ds3, Ds3Id) == 0b11 && MapStates.Layers(ds3, Ds3Id) == (0b11 | 1 << 12 | 1 << 14), "the map keeps the parts of its own states and of the visited worlds");
        Expect(MapStates.For(Ds3Id)!.Reachable.SequenceEqual([0, 10]), "a visited world is no state the map's own events switch to");
        var ways = Visits.Ways(ds3, VisitScript(), Ds3Id);
        Expect(ways.Select(w => (w.DoneFlag, w.ReturnLocal, w.Position)).SequenceEqual([(8260, 8700, new Vector3(101, 0, 50)), (8240, 8701, new Vector3(300, 4, 0))]),
            "the sign's flag and place, the kill's flag and the middle of the region: " + string.Join(" ", ways.Select(w => $"{w.DoneFlag} {w.ReturnLocal} {w.Position}")));
        var notes = new List<string>();
        Expect(Visits.Ways(ds3, OneEvent(0), Ds3Id, notes).Count == 0 && notes.Count == 2, "a visit no script ends is left out, and said");
        ds3.Parts.MapPieces.ForEach(p => p.MapStudioLayer = 2);
        Expect(Visits.Of(ds3, Ds3Id).Count == 0 && MapStates.Layers(ds3, Ds3Id) == MapStates.AllLayers, "a map that doesn't use its layers for states has none");
    }, VisitStates());

    private static void VisitPlaces() => WithStates(() =>
    {
        var ds3 = VisitMsb();
        var msb = new MSBE();
        var people = ds3.Parts.Enemies.ToDictionary(e => e.Name, e => e.Name.Replace("c1240", "c0000"));
        var regions = RegionPort.Convert(ds3, msb, Ds3Id, ErId, people);
        var notes = new List<string>();
        var line = Visits.Place(ds3, VisitScript(), msb, Ds3Id, ErId, people, notes);
        Expect(line.Contains("2 of 3 placed") && notes.Count == 0, line + string.Join("; ", notes));
        msb = MSBE.Read(msb.Write());
        var (helper, invader) = (msb.Events.PseudoMultiplayers[0], msb.Events.PseudoMultiplayers[1]);
        Expect(helper is { HostEntityID: 45000707, ActivateGoodsID: -1, UnkT0C: 20, UnkT10: 45002170, UnkT14: 0, UnkT18: -1, UnkT1C: 45000000, MapID: -1, UnkE0C: 255, UnkS0C: -1 }
               && helper.RegionName == "in front of the fog" && invader is { HostEntityID: 45000725, UnkT0C: 30, UnkT14: 3 } && invader.RegionName == "the yard",
            $"Elden Ring's entries (invader's role 3): {helper.HostEntityID} {helper.UnkT0C} {helper.UnkT10} {helper.UnkT14} {helper.UnkT1C}, {invader.HostEntityID} {invader.UnkT0C} {invader.UnkT14}");
        Expect(helper.EventFlagID != invader.EventFlagID && helper.EventID != invader.EventID, "each has a flag nobody sets and a number of its own");
        var arrival = msb.Regions.SpawnPoints.Single(r => r.EntityID == 45002170);
        Expect(arrival.Position == new Vector3(200, 5, 0) && arrival.Rotation.Y == 45 && msb.Regions.GetEntries().Count(r => r.EntityID == 45002170) == 1
               && msb.Regions.InvasionPoints.Count == regions.InvasionPoints, "the arrival point is a spawn point, and the invasion point DS3 used gives its number up");
        Expect(msb.Regions.SpawnPoints.Single(r => r.EntityID == 45008700) is { Rotation.Y: 90 } back && back.Position == new Vector3(101, 0, 50), "back at the sign, as it is turned");
        people.Remove("c1240_0010");
        var without = new MSBE();
        RegionPort.Convert(ds3, without, Ds3Id, ErId, people);
        Expect(Visits.Place(ds3, VisitScript(), without, Ds3Id, ErId, people, notes).Contains("1 of 3") && notes.Any(n => n.Contains("4000707")), "no visit to someone who isn't there");
        RegionPort.Strip(without);
        Expect(without.Events.PseudoMultiplayers.Count == 0, "taken out with the regions");
    }, VisitStates());

    private static void VisitPeople() => WithStates(() =>
    {
        var ds3 = VisitMsb();
        Expect(Visits.Visitors(ds3, Ds3Id).SetEquals(["c1240_0010", "c1240_0011", "c1240_0012"]), string.Join(" ", Visits.Visitors(ds3, Ds3Id)));
        // The Elden Ring placement they are copied from is a visitor of its own map, and switched off in the game as sold.
        var template = new MSBE.Part.Enemy { Name = "c1240_9000", ModelName = "c1240", MapStudioLayer = 0xFFFFFC04, GameEditionDisable = MSBE.Part.GameEditionDisableType.DisableInRelease };
        var who = new EnemyPort.ErEnemy("c1240", 124000000, 124000000, "Lothric Knight", false, "m14_00_00_00", template, new MSBE.Model.Enemy { Name = "c1240" });
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var names = new Dictionary<string, string>();
        var placed = EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, new EnemyPort.Chooser([who], null), e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, "Lothric Knight", false, false), partNames: names);
        Expect(names.ContainsKey("c1240_0010") && names.ContainsKey("c1240_0011") && names.ContainsKey("c1240_0012"), $"the visitors are placed: {placed.Placed}");
        var line = Visits.SetLayers(ds3, layout.Msb, Ds3Id, names);
        uint Of(string ds3Name) => layout.Msb.Parts.Enemies.Single(e => e.Name == names[ds3Name]).MapStudioLayer;
        Expect(Of("c1240_0010") == 0xFFFFFFF4 && Of("c1240_0011") == 0xFFFFFFF4 && Of("c1240_0012") == 0xFFFFFFF8, $"visitors: {Of("c1240_0010"):X} {Of("c1240_0011"):X} {Of("c1240_0012"):X}");
        var last = ds3.Parts.Enemies.Single(e => e.MapStudioLayer == 0x43F).Name;
        Expect(Of(last) == 0xFFFFFFF3 && Of("c1240_0001") == 0xFFFFFFFF, $"one who is in neither visited world, one who is in all: {Of(last):X} {Of("c1240_0001"):X}");
        Expect(layout.Msb.Parts.GetEntries().All(p => p.GameEditionDisable == MSBE.Part.GameEditionDisableType.NeverDisable), "nobody keeps the release switch of the part they were copied from");
        Expect(line.Contains("3 parts stand only in a visited world"), line);
        // A map without visits: everyone in every state.
        layout.Msb.Parts.Enemies[0].MapStudioLayer = 0xFFFFFC08;
        Expect(Visits.SetLayers(null, layout.Msb, null, names).StartsWith("5 parts") && layout.Msb.Parts.GetEntries().All(p => p.MapStudioLayer == 0xFFFFFFFF), "the layers of the copied parts go");
    }, VisitStates());

    private static void VisitEnds() => WithStates(() =>
    {
        var flags = new FlagMap();
        Expect(Visits.KeptFlags.All(f => flags.Flag(f.Key) == f.Value && Visits.Keeps(f.Value)) && !Visits.Keeps(flags.Flag(8201)) && Visits.KeptFlags.Values.Distinct().Count() == 4,
            "the four flags of a visit done are in the range a visit keeps, others aren't");
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(path, ["flag\t8240\t1030290005", "flag\t8241\t1030290006"]);
            var old = FlagMap.Load(path);
            Expect(old.Flag(8240) == 7992 && old.Flag(8241) == 1030290006, "an earlier table's number for one gives way");
        }
        finally { File.Delete(path); }

        var script = new EMEVD(EMEVD.Game.Sekiro);
        var ways = Visits.Ways(VisitMsb(), VisitScript(), Ds3Id);
        for (int run = 0; run < 2; run++) // a second run writes the same
            Expect(Visits.AddTo(script, ways, Ds3Id, ErId, flags.Flag) == 2, "one start per visit");
        var end = script.Events.Single(e => e.ID == Visits.EndEventId(Ds3Id));
        var starts = script.Events.Single(e => e.ID == 0).Instructions;
        Expect(end.Instructions.Select(i => (i.Bank, i.ID)).SequenceEqual([(1003, 208), (1003, 0), (1001, 0), (2003, 77), (2003, 74)]) && end.Instructions[^1].ArgData[0] == 1,
            "in that state only: wait for the flag, a moment, where to stand, the end: " + string.Join(" ", end.Instructions.Select(i => $"{i.Bank}[{i.ID}]")));
        Expect(starts.Count == 2 && starts.Select(s => (BitConverter.ToInt32(s.ArgData, 0), BitConverter.ToInt32(s.ArgData, 8), BitConverter.ToInt32(s.ArgData, 12), BitConverter.ToInt32(s.ArgData, 16)))
            .SequenceEqual([(0, 20, 7993, 45008700), (1, 30, 7992, 45008701)]), "slot, state, flag, point");
        // What an event is handed lands where its line reads it.
        Expect(end.Parameters.Select(p => (p.InstructionIndex, p.TargetStartByte, p.SourceStartByte)).SequenceEqual([(0L, 4L, 0L), (1L, 4L, 4L), (3L, 0L, 8L)])
               && end.Instructions[0].ArgData.Length == 8 && end.Instructions[0].ArgData[1] == 0, "the state to the check for \"not this state\", the flag to the wait, the point to the way back");
    }, VisitStates());

    private static void VisitRows()
    {
        var def = new PARAMDEF { ParamType = "CEREMONY_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        foreach (var field in new[] { "eventLayerId", "mapStudioLayerId", "overrideMapPlaceNameId" })
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, field));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        foreach (var id in new[] { 0, 14000020, 1035460040 })
            param.Rows.Add(new PARAM.Row(id, "", param.AppliedParamdef));
        param[0]!["overrideMapPlaceNameId"].Value = -1;
        WithStates(() =>
        {
            var visits = Visits.Of(VisitMsb(), Ds3Id);
            for (int run = 0; run < 2; run++)
                Expect(Visits.AddRows(param, ErId, visits) == 3, "the map's own world and two visits");
        }, VisitStates());
        Expect(param.Rows.Select(r => r.ID).SequenceEqual([0, 14000020, 45000000, 45000020, 45000030, 1035460040]), "in order: " + string.Join(" ", param.Rows.Select(r => r.ID)));
        Expect((int)param[45000030]!["mapStudioLayerId"].Value == 3 && (int)param[45000030]!["eventLayerId"].Value == 3 && (int)param[45000000]!["mapStudioLayerId"].Value == 0
               && (int)param[45000020]!["overrideMapPlaceNameId"].Value == -1, "state 30 is layer 3; the rest as row 0");
    }
}
