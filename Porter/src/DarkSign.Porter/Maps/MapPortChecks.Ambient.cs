using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> AmbientChecks()
    {
        yield return ("ambient sounds: DS3 environment Sound regions become Elden Ring Sound regions (type 0, new a IDs, children kept, other map state and soundless regions left out)", AmbientRegions);
        yield return ("ambient sounds: each slot's bank is named like Elden Ring's per-block map banks (cs_m11_010 for m11_10) and the IDs fit nine digits", AmbientNames);
        yield return ("ambient sounds: a map's MapDefaultInfoParam row names its bank, without which Elden Ring never loads it", AmbientBanksNamed);
        yield return ("script sounds: a map's bank gets the sounds its DS3 script plays, and each Play SE line names the number in its own map's bank", ScriptSoundLines);
    }

    private static void AmbientRegions()
    {
        var ds3 = new MSB3();
        MSB3.Region.Sound Env(string name, int entity, int sound, uint layer = 0xFFFFFFFF) => new()
        {
            Name = name, EntityID = entity, SoundID = sound, SoundType = MSB3.Region.Sound.SndType.Environment,
            Shape = new MSB.Shape.Box { Width = 30, Depth = 20, Height = 10 }, Position = new Vector3(1, 2, 3), MapStudioLayer = layer,
        };
        var wind = Env("wind 1", 4004300, 400000100);
        wind.ChildRegionNames[0] = "wind 1.1";
        ds3.Regions.Sounds.Add(wind);
        ds3.Regions.Sounds.Add(Env("wind 1.1", 0, 0));
        ds3.Regions.Sounds.Add(Env("crows", 0, 400000500));
        ds3.Regions.Sounds.Add(Env("eclipse wind", 0, 400000600, layer: 0x400));
        ds3.Regions.Sounds.Add(Env("no sample", 0, 400000700));
        ds3.Regions.Sounds.Add(new MSB3.Region.Sound { Name = "boss", SoundID = 400000, SoundType = MSB3.Region.Sound.SndType.BGM });
        ds3.Regions.Others.Add(new MSB3.Region.Other { Name = "base layer user", MapStudioLayer = 1 });

        var plan = MapAmbientSound.PlanOf(ds3);
        Expect(plan.Sounds.SequenceEqual([400000100, 400000500, 400000700]) && plan.OtherState == 1 && plan.Children == 1, $"plan: {string.Join(",", plan.Sounds)} other {plan.OtherState} children {plan.Children}");

        var msb = new MSBE();
        var ids = new Dictionary<int, int> { [400000100] = MapAmbientSound.SoundId(1, 0), [400000500] = MapAmbientSound.SoundId(1, 1) };
        var result = MapAmbientSound.Convert(ds3, msb, Ds3Id, ErId, ids);
        Expect(result is { Added: 2, Children: 1, Missing: 1, OtherState: 1 }, $"result {result}");
        var placed = msb.Regions.Sounds.Single(r => r.Name == MapAmbientSound.NamePrefix + "wind 1");
        Expect(placed.SoundType == MapAmbientSound.ErSoundType && placed.SoundID == MapAmbientSound.SoundId(1, 0) && placed.Position == new Vector3(1, 2, 3)
               && placed.Shape is MSB.Shape.Box { Width: 30 } && placed.EntityID == (uint)Ds3Id.MoveEntity(4004300, ErId), "the region keeps DS3's spot, shape and moved entity ID");
        Expect(placed.ChildRegionNames[0] == MapAmbientSound.NamePrefix + "wind 1.1"
               && msb.Regions.Sounds.Single(r => r.Name == placed.ChildRegionNames[0]).SoundID == 0, "the child is placed (sound 0) and named by its parent");
        Expect(!msb.Regions.Sounds.Any(r => r.Name.Contains("boss") || r.Name.Contains("eclipse") || r.Name.Contains("no sample")), "music, other-state and soundless regions stay out");

        var back = MSBE.Read(msb.Write());
        Expect(back.Regions.Sounds.Count == 3 && back.Regions.Sounds.Single(r => r.Name == placed.Name).ChildRegionNames[0] == placed.ChildRegionNames[0], "the regions survive a write");
        MapAmbientSound.Convert(ds3, back, Ds3Id, ErId, ids);
        Expect(back.Regions.Sounds.Count == 3, "a rebuild replaces our regions, never doubles them");
    }

    private static void AmbientNames()
    {
        Expect(MapAmbientSound.BankName(MapId.Parse("m11_10_00_00")) == "cs_m11_010" && MapAmbientSound.BankName(MapId.Parse("m45_03_00_00")) == "cs_m45_003", "bank names");
        int last = MapAmbientSound.SoundId(MapSlots.All.Count, MapAmbientSound.MaxPerSlot - 1);
        Expect(last <= 999_999_999 && MapAmbientSound.ErName(last).Length == 10, $"IDs fit nine digits ({last})");
    }

    private static void AmbientBanksNamed()
    {
        var def = new PARAMDEF { ParamType = "MAP_DEFAULT_INFO_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s16, "BgmPlaceInfo"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, MapAmbientSound.BankField));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        foreach (var (id, bgm, bank) in new (int, short, int)[] { (0, 1, -1), (11700000, 7, 11000), (45030000, 8, 45003), (45040000, 9, 45001) })
        {
            var row = new PARAM.Row(id, "", def);
            row["BgmPlaceInfo"].Value = bgm;
            row[MapAmbientSound.BankField].Value = bank;
            param.Rows.Add(row);
        }
        int Bank(int id) => Convert.ToInt32(param[id]![MapAmbientSound.BankField].Value);
        MapId M(string id) => MapId.Parse(id);
        (MapId, bool)[] maps = [(M("m19_70_00_00"), true), (M("m11_70_00_00"), true), (M("m45_03_00_00"), false), (M("m45_04_00_00"), false), (M("m38_13_00_00"), false)];
        var line = MapAmbientSound.NameBanks(param, maps);
        Expect(line.Contains("2 maps' banks named") && line.Contains("1 rows added, 1 old names taken out"), line);
        Expect(Bank(19700000) == 19070 && Convert.ToInt32(param[19700000]!["BgmPlaceInfo"].Value) == 1, "a map without a row gets row 0's with its bank (cs_m19_070)");
        Expect(Bank(11700000) == 11070 && Convert.ToInt32(param[11700000]!["BgmPlaceInfo"].Value) == 7, "an existing row keeps the rest");
        Expect(Bank(45030000) == -1 && Bank(45040000) == 45001 && param[38130000] is null, "no bank written: our old name goes, the game's own and a missing row stay");
        Expect(param.Rows.Select(r => r.ID).SequenceEqual([0, 11700000, 19700000, 45030000, 45040000]), "rows stay sorted");
        Expect(MapAmbientSound.NameBanks(param, maps).Contains("0 rows added)"), "a second run changes nothing");
    }

    private static void ScriptSoundLines()
    {
        // The Deacons (c5220) are placed on this map, the dragon (c5250) isn't: its sound has to come from the map's bank.
        var ds3 = new MSB3();
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5220_0000", ModelName = "c5220" });
        var played = new List<(int Kind, int Id, ScriptSounds.Home Home, int Chr)>
        {
            (5, 777777777, ScriptSounds.Home.Main, 0), (1, 522008010, ScriptSounds.Home.Character, 5220), (1, 525008010, ScriptSounds.Home.Character, 5250), (3, 381070000, ScriptSounds.Home.Map, 0),
        };
        var scripted = MapAmbientSound.Scripted(played, ds3);
        Expect(scripted.SequenceEqual([(1, 525008010), (3, 381070000)]), "in the map's bank: " + string.Join(" ", scripted));
        var wanted = MapAmbientSound.Wanted(2, [380000100, 381070000], [.. scripted, (0, 5)]);
        Expect(wanted.Select(w => w.Ds3Name).SequenceEqual(["a380000100", "a381070000", "c525008010", "a000000005"])
               && wanted[2].ErName == $"c{MapAmbientSound.SoundId(2, 2)}", "after the regions' sounds, one sound per ID, the letter kept: " + string.Join(" ", wanted));

        const string defs = """
        { "main_classes": [ { "name": "System", "index": 2000, "instrs": [
            { "name": "Initialize Event", "index": 0, "args": [ { "name": "Event Slot ID", "type": 5, "default": 0 }, { "name": "Event ID", "type": 2, "default": 0 }, { "name": "Parameters", "type": 2, "default": 0 } ] } ] },
          { "name": "Sound", "index": 2010, "instrs": [
            { "name": "Play SE", "index": 2, "args": [ { "name": "Entity ID", "type": 5, "default": 0 }, { "name": "Sound Type", "type": 5, "default": 0 }, { "name": "Sound ID", "type": 5, "default": 0 } ] } ] } ] }
        """;
        var script = OneEvent(0, Ins(2010, 2, 10000, 5, 777777777), Ins(2010, 2, 10000, 3, 381070000), Ins(2010, 2, 10000, 3, 42), Ins(2000, 0, 0, 14000200u, 381070000));
        var chime = new EMEVD.Event(14000200, EMEVD.Event.RestBehaviorType.Default);
        chime.Instructions.Add(Ins(2010, 2, 10000, 3, 0));
        chime.Parameters.Add(new EMEVD.Parameter(0, 8, 0, 4));
        script.Events.Add(chime);
        var ids = new Ds3Ids(new Dictionary<long, long>(), null, null).WithSounds(new()
        {
            [(ScriptSounds.Anywhere, 777777777)] = 977777777, [(ErId.ToString(), 381070000)] = 980080000, [("m99_00_00_00", 381070000)] = 1, [("m99_00_00_00", 42)] = 2,
        });
        var port = new EventPort(Emedf.Parse(defs), Emedf.Parse(defs), [(Ds3Id, ErId)], new FlagMap()) { Ids = ids, ScriptSlot = ErId };
        port.Learn(script);
        var lines = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions;
        int Last(int i) => BitConverter.ToInt32(lines[i].ArgData, 8);
        Expect(Last(0) == 977777777 && Last(1) == 980080000 && Last(2) == 42, $"anywhere's, this map's, and an unported one kept ({Last(0)} {Last(1)} {Last(2)})");
        Expect(Last(3) == 980080000, $"a sound passed to an event moves where the event is started ({Last(3)})");
        Expect(BitConverter.ToInt32(lines[1].ArgData, 4) == 3, "the sound's type stays");
        Expect(ids.Sound(381070000, null) is null && ids.Sound(777777777, null) == 977777777, "a common event has only the banks that are always loaded");
    }
}
