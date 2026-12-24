using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of DS3's map states (ceremonies, <see cref="MapStates"/>).</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> StateChecks()
    {
        yield return ("map states: CeremonyParam rows give each map's ceremony -> layer bit; only ceremonies a script uses count", StateLayers);
        yield return ("map states: m40's later state (Untended Graves: Champion Gundyr, Black Knights) is placed with the first visit's parts, and the switching parts get entity IDs", StateParts);
        yield return ("map states: the map script turns off what its ceremony doesn't show and switches on a change; common.emevd applies requests", StateEvents);
        yield return ("map states: DS3's Set Map Ceremony / IF Map Ceremony State become the request and state flags", StateLines);
        yield return ("map states: warps enter a map in the state DS3's warp gives it (Firelink 0, Untended Graves 10, a boss's own state)", StateOnWarp);
    }

    // 1.0.824 sweep: the Fire Keeper (and every Firelink person) loaded but invisible after any trip out of m40: common
    // event 231 had put m40 in the Untended Graves state and no warp put it back, as DS3's bonfire warps do.
    private static void StateOnWarp() => WithStates(() =>
    {
        var m = M40States();
        var (first, last) = MapStates.StateFlags(m);
        var (rFirst, rLast) = MapStates.RequestFlags(m);
        bool Batch(EMEVD.Instruction i, uint a, uint b, byte state) => i.Bank == 2003 && i.ID == 22 && BitConverter.ToUInt32(i.ArgData, 0) == a
            && BitConverter.ToUInt32(i.ArgData, 4) == b && i.ArgData[8] == state;
        var home = MapStates.Enter(Ds3Id, 0);
        Expect(home.Count == 2 && Batch(home[0], first, last, 0) && Batch(home[1], rFirst, rLast, 0), "entering in ceremony 0: every state flag and request off");
        var graves = MapStates.Enter(Ds3Id, 10);
        Expect(graves.Count == 3 && graves[1] is { Bank: 2003, ID: 66 } on && BitConverter.ToUInt32(on.ArgData, 4) == MapStates.StateFlag(m, 10) && on.ArgData[8] == 1,
            "entering in ceremony 10 turns its state flag on");
        Expect(MapStates.Enter(Ds3Id, -1).Count == 0 && MapStates.Enter(Ds3Id, 20).Count == 0 && MapStates.Enter(MapId.Parse("m41_00_00_00"), 0).Count == 0,
            "-1 (DS3: keep), an unreachable ceremony and a map that doesn't switch add nothing");
        // DS3's BonfireWarpParam (rows 0-5, vanilla): Firelink's rows come first and name 0; the Untended Graves' name 10.
        var rows = new List<Bonfires.Ds3Row>
        {
            new(4001950, 14000000, 0, "Firelink", 0, 99, -1, 0), new(4001953, 14000003, 0, "Untended Graves", 4, 0, -1, 10),
            new(3001950, 13000000, 0, "High Wall", 6, 1, -1, -1),
        };
        Expect(MapStates.StartCeremony(rows, Ds3Id) == 0 && MapStates.StartCeremony(rows, MapId.Parse("m30_00_00_00")) == -1,
            "a map warp enters m40 as its first bonfire (Firelink, 0); High Wall keeps its state");
        // Bosses: Iudex (FFFFFFFD) is in c0, Champion Gundyr (FFFFFFFE) in c10, at the same spot.
        var msb = new MSB3();
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5110_0000", EntityID = 4000800, MapStudioLayer = 0xFFFFFFFD });
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5110_0001", EntityID = 4000830, MapStudioLayer = 0xFFFFFFFE });
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1300_0000", EntityID = 4000300, MapStudioLayer = 0xFFFFFFFF });
        Expect(MapStates.BossCeremony(msb, Ds3Id, [4000800]) == 0 && MapStates.BossCeremony(msb, Ds3Id, [4000830]) == 10 && MapStates.BossCeremony(msb, Ds3Id, [4000300]) == -1,
            "a boss warp enters the state its boss stands in (Iudex 0, Champion Gundyr 10; in every state: keep)");
        // The travel and map warp events carry the lines before their Warp Player.
        var common = new EMEVD(EMEVD.Game.Sekiro);
        BonfireTravel.AddEvents(common, [new BonfireTravel.Destination(ErId, 0, "Firelink Shrine", "Firelink", 0, 0, 1, 45000970) { Index = 0, Ds3 = Ds3Id, Ceremony = 0 }]);
        var travel = common.Events.Single(e => e.ID != 0).Instructions;
        int warp = travel.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        Expect(warp > 1 && Batch(travel[warp - 2], first, last, 0) && Batch(travel[warp - 1], rFirst, rLast, 0), "bonfire Travel resets the state before its warp");
        RunEvents.AddWarps(common, [new RunEvents.Warp(ErId, 45000990, 0, MapStates.Enter(Ds3Id, 0))]);
        var mapWarp = common.Events.Single(e => e.ID == RunEvents.WarpEventId(0)).Instructions;
        int w2 = mapWarp.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        Expect(w2 > 1 && Batch(mapWarp[w2 - 2], first, last, 0), "the F1 map warp resets the state before its warp");
    }, M40States());

    // DS3 CeremonyParam rows read from Devin's Data0.bdt on 2026-11-29 (row: nine s32; the second is the layer bit).
    private static readonly Dictionary<int, int[]> CeremonyRows = new()
    {
        [40000000] = [0, 0, 0, 0, 0, 0, 256, 0, 0],
        [40000010] = [1, 1, 10, 0, 0, 1, 0, 0, 0],
        [40000020] = [2, 2, 0, 0, 0, 0, 0, 0, 0],
        [32000000] = [0, 0, 0, 0, 0, 0, 0, 0, 0],
        [32000010] = [0, 10, 10, 0, 0, 1, 0, 0, 0],
        [41000000] = [0, 0, 0, 0, 0, 0, 0, 0, 0],
        [1000] = [0, 0, 0, 0, 0, 0, 0, 0, 0],
    };

    private static MapStates.MapInfo M40States() =>
        MapStates.Build(MapStates.LayersByMap(CeremonyRows), new Dictionary<MapId, SortedSet<int>> { [Ds3Id] = [0, 10] }).Single(m => m.Ds3 == Ds3Id);

    private static void WithStates(Action test, params MapStates.MapInfo[] maps)
    {
        MapStates.Use(maps);
        try { test(); }
        finally { MapStates.Use([]); }
    }

    private static void StateLayers()
    {
        var layers = MapStates.LayersByMap(CeremonyRows);
        Expect(layers[Ds3Id] is { Count: 3 } m40 && m40[0] == 0 && m40[10] == 1 && m40[20] == 2, "m40: c0 bit 0, c10 bit 1, c20 bit 2");
        Expect(layers[MapId.Parse("m32_00_00_00")][10] == 10 && !layers.Keys.Any(k => k.Area == 0), "m32 c10 bit 10; the non-map rows (1000-1005) are skipped");
        // m40's c20 has a row but no script sets it: not reachable. m41 has only c0: it doesn't switch.
        var maps = MapStates.Build(layers, new Dictionary<MapId, SortedSet<int>> { [Ds3Id] = [10, 99] });
        var m = maps.Single(x => x.Ds3 == Ds3Id);
        Expect(m.Reachable.SequenceEqual([0, 10]) && m.Switches && m.Mask == 0b11, $"m40 reachable {string.Join(",", m.Reachable)} (99 has no row, 20 no script)");
        Expect(maps.Single(x => x.Ds3.Area == 41) is { Switches: false }, "a map no script switches keeps its first state");
        Expect(MapStates.StateFlag(m, 10) == 1039297000 + 10 * MapStates.PerMap + 1 && MapStates.RequestFlag(m, 0) == 1039298000 + 10 * MapStates.PerMap,
            "m40 (DS3 map 10 in the list) has flags 1039297201+ (state) and 1039298200+ (requests)");
        Expect(DarkSign.Core.Preflight.JortPobLayout(MapStates.StateFlag(m, 10)) == "saved" && DarkSign.Core.Preflight.JortPobLayout(MapStates.RequestFlag(m, 0)) == "saved"
               && DarkSign.Core.Preflight.JortPobLayout(MapStates.ManagerEventId(m)) == "event" && DarkSign.Core.Preflight.JortPobLayout(MapStates.WatchEventId(m, 9)) == "event",
            "state and request flags are saved; the events are in the run block's event range");

        // The scripts: common event 231 sets m40 c10 (2003[59]); m40 checks c0 (3[28]); a passed-in ceremony is unknown.
        var defs = Emedf.Parse(CeremonyDefs);
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(231);
        e.Instructions.Add(new EMEVD.Instruction(2003, 59, new byte[] {40, 0, 0, 0, 0, 0, 0, 0, 10, 0, 0, 0}));
        e.Instructions.Add(new EMEVD.Instruction(3, 28, new byte[] {1, 1, 32, 0, 10, 0, 0, 0}));
        e.Instructions.Add(new EMEVD.Instruction(3, 28, new byte[] {1, 1, 40, 0, 20, 0, 0, 0}));
        e.Parameters.Add(new EMEVD.Parameter(2, 4, 0, 2));
        script.Events.Add(e);
        var used = MapStates.Used(defs, [(script, null)]);
        Expect(used[Ds3Id].SequenceEqual([10]) && used[MapId.Parse("m32_00_00_00")].SequenceEqual([10]), "Set Map Ceremony and IF Map Ceremony State name their map; a passed-in ceremony isn't counted");
    }

    private const string CeremonyDefs = """
    { "main_classes": [
      { "index": 3, "instrs": [
        { "name": "IF Map Ceremony State", "index": 28, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired State", "type": 0 }, { "name": "Area ID", "type": 0 },
          { "name": "Block ID", "type": 0 }, { "name": "Ceremony ID", "type": 1 } ] } ] },
      { "index": 2003, "instrs": [
        { "name": "Set Current Map Ceremony", "index": 57, "args": [ { "name": "Ceremony ID", "type": 2 } ] },
        { "name": "Set Map Ceremony", "index": 59, "args": [
          { "name": "Area ID", "type": 2 }, { "name": "Block ID", "type": 0 }, { "name": "Ceremony ID", "type": 2 } ] } ] }
    ] }
    """;

    /// <summary>m40 as DS3 has it: a first-visit hollow (bit 0 only), the Untended Graves' Black Knight and Champion
    /// Gundyr (every bit but 0), a shrine guard on every layer, a bonfire object for the later state with no entity.</summary>
    private static MSB3 StatesMsb()
    {
        var ds3 = SyntheticDs3();
        foreach (var piece in ds3.Parts.MapPieces)
            piece.MapStudioLayer = 0xFFFFFFFF;
        var collision = ds3.Parts.Collisions[0].Name;
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c1240" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0000", ModelName = "c1240", EntityID = 4000100, NPCParamID = 124000, CollisionName = collision, MapStudioLayer = 0xFFFFFFF9 });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0001", ModelName = "c1240", EntityID = 4000300, NPCParamID = 124000, CollisionName = collision, MapStudioLayer = 0xFFFFFFFE });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0002", ModelName = "c1240", EntityID = 4000830, NPCParamID = 124000, CollisionName = collision, MapStudioLayer = 0xFFFFFFFE });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0003", ModelName = "c1240", EntityID = 4000400, NPCParamID = 124000, CollisionName = collision, MapStudioLayer = 0xFFFFFFFF });
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o302590" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o302590_0000", ModelName = "o302590", EntityID = 0, MapStudioLayer = 2 });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o302590_0001", ModelName = "o302590", EntityID = 4001501, MapStudioLayer = 4 });   // c20 only: unreachable
        ds3.Regions.SFX.Add(new MSB3.Region.SFX { Name = "fog first visit", EffectID = 830050, MapStudioLayer = 1, Shape = new MSB.Shape.Point() });
        return ds3;
    }

    private static void StateParts() => WithStates(() =>
    {
        var ds3 = StatesMsb();
        EnemyPort.Ds3Enemy Describe(MSB3.Part.Enemy e) => new(e.ModelName, e.NPCParamID, e.EntityID == 4000300 ? "Black Knight" : "Lothric Knight", false, false);
        var assets = new Dictionary<string, ObjectPort.Asset>(StringComparer.OrdinalIgnoreCase)
            { ["o302590"] = new() { Ds3Model = "o302590", Index = 7, Name = "AEG920_007", Converted = true } };
        Expect(ObjectPort.LaterStateModels([(Ds3Id, ds3)]).SetEquals(["o302590"]) && ObjectPort.LaterStateModels([(MapId.Parse("m30_00_00_00"), ds3)]).Count == 0,
            "an object only later states show is known as one; a map without states shows everything from the start");
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var enemies = EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null), Describe);
        var objects = ObjectPort.PlaceParts(ds3, layout.Msb, Ds3Id, ErId, m => assets.GetValueOrDefault(m));
        Expect(enemies.Placed == 4 && layout.Msb.Parts.Enemies.Any(e => e.EntityID == 45000830) && layout.Msb.Parts.Enemies.Any(e => e.EntityID == 45000300),
            $"{enemies.Placed} enemies placed: Champion Gundyr and the Black Knight stand with the first visit's hollow");
        var plan = MapStates.Plan(ds3, Ds3Id, ErId);
        Expect(plan.Count(t => t.Kind == MapStates.Kind.Enemy) == 3 && plan.All(t => t.Ds3Name != "c1240_0003"),
            $"the hollow, the Black Knight and Gundyr switch; the guard on every layer doesn't ({string.Join(", ", plan.Select(t => t.Ds3Name))})");
        Expect(objects.Placed == 1 && layout.Msb.Parts.Assets.Single().EntityID == 45009000
               && plan.Single(t => t.Kind == MapStates.Kind.Asset).Entity == 45009000,
            $"the later state's object is placed with a new entity ID (9000) both steps agree on; the c20-only one (no script sets c20) is left out ({objects.Summary})");
        var effects = MapSfx.Convert(ds3, layout.Msb, Ds3Id, ErId, new Dictionary<int, int> { [830050] = FxrPort.IdBase + 830050 });
        Expect(effects.Added == 1 && layout.Msb.Regions.SFX.Single(r => r.Name.StartsWith(MapSfx.NamePrefix)).EntityID == 45009001,
            "a first-visit-only effect region is placed with its own entity ID, to be deleted in the later state");
        Expect(MapStates.Plan(ds3, MapId.Parse("m30_00_00_00"), ErId).Count == 0, "a map with no states read keeps its old rule (no plan)");
    }, M40States());

    private static void StateEvents() => WithStates(() =>
    {
        var info = M40States();
        var plan = MapStates.Plan(StatesMsb(), Ds3Id, ErId);
        var script = new EMEVD(EMEVD.Game.Sekiro);
        script.Events.Add(new EMEVD.Event(0));
        int added = MapStates.AddTo(script, info, plan);
        Expect(added == 4 && MapStates.AddTo(script, info, plan) == 4 && script.Events.Count == 5
               && script.Events[0].Instructions.Count(i => i.Bank == 2000 && i.ID == 0) == 4, "a load event, one some seconds later and a watch event per ceremony, started once from event 0 (a rerun replaces them)");
        var load = script.Events.Single(e => e.ID == MapStates.LoadEventId(info));
        uint F10 = MapStates.StateFlag(info, 10);
        // c10 block: skip it unless F10, then the first visit's parts off, end; then c0: the later state's parts off.
        Expect(load.Instructions[0].Bank == 1003 && load.Instructions[0].ID == 1 && BitConverter.ToUInt32(load.Instructions[0].ArgData, 4) == F10,
            "the load event first asks for ceremony 10's flag");
        var offIn10 = load.Instructions.Skip(1).TakeWhile(i => !(i.Bank == 1000 && i.ID == 4)).ToList();
        Expect(offIn10.Count == 2 && offIn10.Any(i => i.Bank == 2004 && i.ID == 5 && BitConverter.ToUInt32(i.ArgData, 0) == 45000100 && i.ArgData[4] == 0)
               && offIn10.Any(i => i.Bank == 2006 && i.ID == 1 && BitConverter.ToUInt32(i.ArgData, 0) == 45009001),
            "in ceremony 10 the first-visit hollow is disabled and its effect deleted");
        var offIn0 = load.Instructions.SkipWhile(i => !(i.Bank == 1000 && i.ID == 4)).Skip(1).ToList();
        Expect(offIn0.Count == 3 && offIn0.Count(i => i.Bank == 2004) == 2 && offIn0.Any(i => i.Bank == 2005 && i.ID == 3 && BitConverter.ToUInt32(i.ArgData, 0) == 45009000),
            "in ceremony 0 the Untended Graves' enemies and object are off");
        // Some seconds later the later state's object is turned on and off again in ceremony 0; nothing visual switches in 10.
        var settle = script.Events.Single(e => e.ID == MapStates.SettleEventId(info)).Instructions;
        Expect(settle.Select(i => (i.Bank, i.ID)).SequenceEqual([(1001, 0), (1003, 1), (1000, 4), (2005, 3), (2005, 3)]) && settle[1].ArgData[0] == 1
               && settle[3].ArgData[4] == 1 && settle[4].ArgData[4] == 0 && BitConverter.ToUInt32(settle[4].ArgData, 0) == 45009000,
            $"the hidden object is turned off again once the map stands ({string.Join(" ", settle.Select(i => $"{i.Bank}[{i.ID}]"))})");
        // A skip's lines fit its byte: 450 parts are cut into three skips, and every skip lands on the next one.
        var many = new EMEVD(EMEVD.Game.Sekiro);
        many.Events.Add(new EMEVD.Event(0));
        MapStates.AddTo(many, info, Enumerable.Range(0, 450).Select(i => new MapStates.Toggle(MapStates.Kind.Asset, $"o{i}", (uint)(45009000 + i), 1)).ToList());
        var cut = many.Events.Single(e => e.ID == MapStates.LoadEventId(info)).Instructions;
        int at = 0, skips = 0;
        for (; at < cut.Count && cut[at].Bank == 1003; at += 1 + cut[at].ArgData[0])
            skips++;
        Expect(skips == 3 && at == cut.Count && cut.Count == 454, $"{skips} skips over {cut.Count} lines end at line {at}");
        var watch10 = script.Events.Single(e => e.ID == MapStates.WatchEventId(info, 1));
        Expect(watch10.Instructions[0].Bank == 3 && watch10.Instructions[0].ID == 0 && watch10.Instructions[0].ArgData[1] == 0
               && watch10.Instructions[1].ArgData[1] == 1 && watch10.Instructions[^1].Bank == 1000 && watch10.Instructions[^1].ArgData[0] == 1
               && watch10.Instructions.Count(i => i.Bank == 2004 && i.ArgData[4] == 1) == 2,
            "the watch event waits to leave ceremony 10, then to come into it, then turns on the later state's parts and restarts");
        var watch0 = script.Events.Single(e => e.ID == MapStates.WatchEventId(info, 0));
        Expect(watch0.Instructions[0].Bank == 3 && watch0.Instructions[0].ID == 10 && watch0.Instructions[1].ID == 1 && watch0.Instructions[1].ArgData[1] == RunEvents.AllOff,
            "ceremony 0 is 'any state flag on' / 'all off' (3[01]'s Logical Operation Type 1, All OFF)");
        foreach (var e in script.Events)
            foreach (var i in e.Instructions)
                Expect(StateErDefs().Get(i.Bank, i.ID) is { } d && d.Length == i.ArgData.Length || i.Bank == 2000,
                    $"{i.Bank}[{i.ID}] has Elden Ring's argument layout ({i.ArgData.Length} bytes)");

        var common = new EMEVD(EMEVD.Game.Sekiro);
        var note = MapStates.AddManagers(common, [info]);
        MapStates.AddManagers(common, [info]);
        var manager = common.Events.Single(e => e.ID == MapStates.ManagerEventId(info));
        var (rFirst, rLast) = MapStates.RequestFlags(info);
        Expect(common.Events.Count == 2 && manager.Instructions[0].Bank == 3 && manager.Instructions[0].ID == 10
               && manager.Instructions.Any(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == F10 && i.ArgData[8] == 1)
               && manager.Instructions.Count(i => i.Bank == 2003 && i.ID == 22 && BitConverter.ToUInt32(i.ArgData, 0) == rFirst && BitConverter.ToUInt32(i.ArgData, 4) == rLast) == 3,
            $"the manager waits for a request, sets the state flags and clears the requests ({note})");
        Expect(MapStates.AddTo(script, info with { Reachable = [0] }, plan) == 0 && !script.Events.Any(e => MapStates.IsOurs(e.ID)), "a map that no longer switches loses its events");
    }, M40States());

    private static Emedf? _stateErDefs;
    private static Emedf StateErDefs() => _stateErDefs ??= Emedf.Parse(ErStateDefs);

    private const string ErStateDefs = """
    { "main_classes": [
      { "index": 3, "instrs": [
        { "name": "IF Event Flag", "index": 0, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Batch Event Flags", "index": 1, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Starting Target Event Flag ID", "type": 2 }, { "name": "Ending Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Count Event Flags", "index": 10, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Target Event Flag Type", "type": 0 },
          { "name": "Starting Target Event Flag ID", "type": 2 }, { "name": "Ending Target Event Flag ID", "type": 2 }, { "name": "Comparison Type", "type": 3 }, { "name": "Count Threshold", "type": 5 } ] } ] },
      { "index": 1000, "instrs": [ { "name": "END Unconditionally", "index": 4, "args": [ { "name": "Execution End Type", "type": 0 } ] } ] },
      { "index": 1001, "instrs": [ { "name": "WAIT Fixed Time (Seconds)", "index": 0, "args": [ { "name": "Number of Seconds", "type": 6 } ] } ] },
      { "index": 1003, "instrs": [ { "name": "SKIP IF Event Flag", "index": 1, "args": [ { "name": "Number Of Skipped Lines", "type": 0 },
          { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] } ] },
      { "index": 2003, "instrs": [
        { "name": "Change Map Hit Enable State", "index": 6, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] },
        { "name": "Batch Set Event Flags", "index": 22, "args": [ { "name": "Event Flag ID Start", "type": 2 }, { "name": "Event Flag ID End", "type": 2 }, { "name": "Flag State", "type": 0 } ] },
        { "name": "Set Event Flag", "index": 66, "args": [ { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 }, { "name": "Desired Flag State", "type": 0 } ] } ] },
      { "index": 2004, "instrs": [ { "name": "Change Character Enable State", "index": 5, "args": [ { "name": "Character Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] } ] },
      { "index": 2005, "instrs": [ { "name": "Change Asset Enable State", "index": 3, "args": [ { "name": "Target Asset Entity ID", "type": 2 }, { "name": "State", "type": 0 } ] } ] },
      { "index": 2006, "instrs": [
        { "name": "Delete Map SFX", "index": 1, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "Only Delete Root", "type": 0 } ] },
        { "name": "Spawn Map SFX", "index": 2, "args": [ { "name": "Entity ID", "type": 2 } ] } ] },
      { "index": 2012, "instrs": [ { "name": "Activate Map Part", "index": 1, "args": [ { "name": "Map Part Entity ID", "type": 2 }, { "name": "State", "type": 0 } ] } ] }
    ] }
    """;

    private static void StateLines() => WithStates(() =>
    {
        var info = M40States();
        var defs = Emedf.Parse(CeremonyDefs);
        var set = new EMEVD.Instruction(2003, 59, new byte[] {40, 0, 0, 0, 0, 0, 0, 0, 10, 0, 0, 0});
        bool HasSlot(MapId m) => m == Ds3Id;
        var converted = MapStates.Convert(defs.Get(2003, 59)!, set, new HashSet<long>(), null, HasSlot);
        Expect(converted is { Bank: 2003, ID: 66 } && BitConverter.ToUInt32(converted.ArgData, 4) == MapStates.RequestFlag(info, 10) && converted.ArgData[8] == 1,
            "Set Map Ceremony m40 10 sets m40's request flag for 10");
        var current = MapStates.Convert(defs.Get(2003, 57)!, new EMEVD.Instruction(2003, 57, new byte[] {0, 0, 0, 0}), new HashSet<long>(), Ds3Id, HasSlot);
        Expect(current is { Bank: 2003, ID: 66 } && BitConverter.ToUInt32(current.ArgData, 4) == MapStates.RequestFlag(info, 0)
               && MapStates.Convert(defs.Get(2003, 57)!, new EMEVD.Instruction(2003, 57, new byte[] {0, 0, 0, 0}), new HashSet<long>(), null, HasSlot) is null,
            "Set Current Map Ceremony names the script's own map (unknown in a common event)");
        var is10 = MapStates.Convert(defs.Get(3, 28)!, new EMEVD.Instruction(3, 28, new byte[] {0xF7, 1, 40, 0, 10, 0, 0, 0}), new HashSet<long>(), null, HasSlot);
        Expect(is10 is { Bank: 3, ID: 0 } && (sbyte)is10.ArgData[0] == -9 && is10.ArgData[1] == 1 && BitConverter.ToUInt32(is10.ArgData, 4) == MapStates.StateFlag(info, 10),
            "IF Map Ceremony State m40 10 (group -9) reads the state flag in the same group");
        var is0 = MapStates.Convert(defs.Get(3, 28)!, new EMEVD.Instruction(3, 28, new byte[] {1, 1, 40, 0, 0, 0, 0, 0}), new HashSet<long>(), null, HasSlot);
        var not0 = MapStates.Convert(defs.Get(3, 28)!, new EMEVD.Instruction(3, 28, new byte[] {1, 0, 40, 0, 0, 0, 0, 0}), new HashSet<long>(), null, HasSlot);
        Expect(is0 is { Bank: 3, ID: 1 } && is0.ArgData[1] == RunEvents.AllOff && not0 is { Bank: 3, ID: 10 }, "ceremony 0 is every state flag off (All OFF); 'not ceremony 0' counts them");
        Expect(MapStates.Convert(defs.Get(3, 28)!, new EMEVD.Instruction(3, 28, new byte[] {1, 1, 32, 0, 10, 0, 0, 0}), new HashSet<long>(), null, HasSlot) is null
               && MapStates.Convert(defs.Get(3, 28)!, new EMEVD.Instruction(3, 28, new byte[] {1, 1, 40, 0, 20, 0, 0, 0}), new HashSet<long>(), null, HasSlot) is null,
            "a map without a slot, or a ceremony no script sets, has no flag");
    }, M40States());
}
