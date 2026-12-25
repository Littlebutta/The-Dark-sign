using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    // DarkScript3's layouts of the lines DS3's new-game events use (ds3-common, then er-common).
    private const string Ds3SetupDefs = """
    { "main_classes": [
      { "index": 0, "instrs": [
        { "name": "IF Condition Group", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Condition Group State", "type": 0 }, { "name": "Target Condition Group", "type": 3 } ] } ] },
      { "index": 1000, "instrs": [
        { "name": "WAIT For Condition Group State", "index": 0, "args": [ { "name": "Desired Condition Group State", "type": 0 }, { "name": "Target Condition Group", "type": 1 } ] },
        { "name": "END Unconditionally", "index": 4, "args": [ { "name": "Execution End Type", "type": 0 } ] },
        { "name": "GOTO Unconditionally", "index": 103, "args": [ { "name": "Label", "type": 0 } ] },
        { "name": "SKIP IF Condition Group State (Compiled)", "index": 7, "args": [
          { "name": "Number Of Skipped Lines", "type": 0 }, { "name": "Desired Condition Group State", "type": 0 }, { "name": "Target Condition Group", "type": 1 } ] } ] },
      { "index": 1001, "instrs": [ { "name": "WAIT Fixed Time (Frames)", "index": 1, "args": [ { "name": "Time (Frames)", "type": 5 } ] } ] },
      { "index": 1014, "instrs": [ { "name": "Label 2", "index": 2, "args": [] } ] },
      { "index": 1003, "instrs": [
        { "name": "WAIT For Event Flag", "index": 0, "args": [
          { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "END IF Event Flag", "index": 2, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] } ] },
      { "index": 3, "instrs": [
        { "name": "IF Event Flag", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Player In/Out Map", "index": 8, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Should Player Be Inside", "type": 0 }, { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 } ] },
        { "name": "IF Map Ceremony State", "index": 28, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired State", "type": 0 }, { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Ceremony ID", "type": 1 } ] },
        { "name": "IF Something Elden Ring Lacks", "index": 99, "args": [ { "name": "Result Condition Group", "type": 3 } ] },
        { "name": "IF Game Cycle", "index": 17, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Comparison Type", "type": 0 }, { "name": "Completed Game Cycles Threshold", "type": 0 } ] } ] },
      { "index": 11, "instrs": [ { "name": "IF Player Standing On Hit", "index": 2, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Hit Entity ID", "type": 5 } ] } ] },
      { "index": 2000, "instrs": [
        { "name": "Initialize Event", "index": 0, "args": [ { "name": "Event Slot ID", "type": 5 }, { "name": "Event ID", "type": 2 }, { "name": "Parameters", "type": 2 } ] } ] },
      { "index": 2003, "instrs": [
        { "name": "Set Event Flag", "index": 2, "args": [ { "name": "Event Flag ID", "type": 5 }, { "name": "Flag State", "type": 0 } ] },
        { "name": "Warp Player", "index": 14, "args": [ { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Initial Area Entity ID", "type": 2 } ] } ] },
      { "index": 2004, "instrs": [
        { "name": "Set Character Immortality", "index": 12, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "Disabled/Enabled", "type": 0 } ] },
        { "name": "Clear SpEffect", "index": 21, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "SpEffect ID", "type": 5 } ] },
        { "name": "Set Character Remaining Yoel Levels", "index": 60, "args": [ { "name": "Level Count", "type": 0 } ] } ] }
    ] }
    """;

    private const string ErSetupDefs = """
    { "main_classes": [
      { "index": 0, "instrs": [
        { "name": "IF Condition Group", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Condition Group State", "type": 0 }, { "name": "Target Condition Group", "type": 3 } ] } ] },
      { "index": 1000, "instrs": [
        { "name": "END Unconditionally", "index": 4, "args": [ { "name": "Execution End Type", "type": 0 } ] },
        { "name": "GOTO Unconditionally", "index": 103, "args": [ { "name": "Label", "type": 0 } ] },
        { "name": "SKIP IF Condition Group State (Compiled)", "index": 7, "args": [
          { "name": "Number Of Skipped Lines", "type": 0 }, { "name": "Desired Condition Group State", "type": 0 }, { "name": "Target Condition Group", "type": 1 } ] } ] },
      { "index": 1001, "instrs": [ { "name": "WAIT Fixed Time (Frames)", "index": 1, "args": [ { "name": "Time (Frames)", "type": 5 } ] } ] },
      { "index": 1014, "instrs": [ { "name": "Label 2", "index": 2, "args": [] } ] },
      { "index": 1003, "instrs": [
        { "name": "END IF Event Flag", "index": 2, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] } ] },
      { "index": 3, "instrs": [
        { "name": "IF Event Flag", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 }, { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Player In/Out Map", "index": 8, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Should Player Be Inside", "type": 0 }, { "name": "Area ID", "type": 3 }, { "name": "Block ID", "type": 3 },
          { "name": "Region ID", "type": 3 }, { "name": "Index ID", "type": 3 } ] },
        { "name": "IF Game Cycle", "index": 17, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Comparison Type", "type": 0 }, { "name": "Completed Game Cycles Threshold", "type": 0 } ] } ] },
      { "index": 11, "instrs": [ { "name": "IF Player Standing On Hit", "index": 2, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Hit Entity ID", "type": 2 } ] } ] },
      { "index": 2000, "instrs": [
        { "name": "Initialize Event", "index": 0, "args": [ { "name": "Event Slot ID", "type": 5 }, { "name": "Event ID", "type": 2 }, { "name": "Parameters", "type": 2 } ] } ] },
      { "index": 2003, "instrs": [
        { "name": "Set Event Flag", "index": 66, "args": [
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 }, { "name": "Desired Flag State", "type": 0 } ] },
        { "name": "Event Value Operation", "index": 41, "args": [
          { "name": "Base Event Flag ID", "type": 2 }, { "name": "Number of Used Flag Bits", "type": 2 }, { "name": "Operand", "type": 5 },
          { "name": "Base Event Flag ID (Operand)", "type": 2 }, { "name": "Number of Used Event Flag Bits (Operand)", "type": 2 },
          { "name": "Calculation Type", "type": 3 } ] },
        { "name": "Warp Player", "index": 14, "args": [ { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Initial Area Entity ID", "type": 2 } ] } ] },
      { "index": 2004, "instrs": [
        { "name": "Set Character Immortality", "index": 12, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] },
        { "name": "Clear SpEffect", "index": 21, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "SpEffect ID", "type": 5 } ] } ] }
    ] }
    """;

    private static IEnumerable<(string Name, Action Test)> SetupChecks()
    {
        yield return ("common: the rest of DS3's common.emevd runs in a DS3 run, each event numbered as its own DS3 flag (slots as one saved range)", Ds3CommonEvents);
        yield return ("setup: DS3's new-game events (started by DS3's common event 50, flags only) run from Elden Ring's event 0, once per save on a saved flag", Ds3NewGameSetup);
        yield return ("visited maps: DS3's common event 130 becomes one event per place, which sets the place's flag as the player gets there", VisitedMapFlags);
        yield return ("endings: a DS3 ending frees the player and takes them back to Firelink Shrine", AfterAnEnding);
    }

    private static void AfterAnEnding()
    {
        var common = new EMEVD(EMEVD.Game.Sekiro);
        common.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        var flags = new FlagMap();
        var port = new EventPort(Emedf.Parse(Ds3SetupDefs), Emedf.Parse(ErSetupDefs), [(Ds3Id, ErId)], flags);
        var home = new RunEvents.Warp(ErId, 45000990, 3);
        Endings.AddTo(common, port, home);
        var line = Endings.AddTo(common, port, home); // a second build replaces, never doubles
        var lines = common.Events.Single(e => e.ID == Endings.EventId).Instructions;
        uint Flag(EMEVD.Instruction i) => BitConverter.ToUInt32(i.ArgData, 4);
        Expect(line.Contains("back to Firelink Shrine") && common.Events[0].Instructions.Count == 1, line);
        var moved = Endings.Flags.Select(f => flags.Flags[f]).ToList();
        Expect(lines.Take(4).All(i => i is { Bank: 3, ID: 0 } && (sbyte)i.ArgData[0] == -1) && lines.Take(4).Select(i => (long)Flag(i)).SequenceEqual(moved)
               && moved.All(f => f > 1000), "any of DS3's four endings, under the port's numbers (Elden Ring's own 20 to 24 start its credits)");
        Expect(lines.Skip(5).Take(4).All(i => i is { Bank: 2003, ID: 66 } && i.ArgData[8] == 0) && lines.Skip(5).Take(4).Select(i => (long)Flag(i)).SequenceEqual(moved),
            "the flags go off again, as DS3's program does");
        Expect(lines.Count(i => i is { Bank: 2004, ID: 21 }) == 3 && lines.Single(i => i is { Bank: 2004, ID: 12 }).ArgData[4] == 0, "the player can move, die and see again");
        Expect(lines[^2] is { Bank: 2003, ID: 66 } ask && Flag(ask) == RunEvents.WarpRequestFlag(3) && ask.ArgData[8] == 1 && lines[^1] is { Bank: 1000, ID: 4 },
            "then the menu's own warp to Firelink Shrine is asked for");
        Expect(Endings.AddTo(common, port, null).Contains("isn't in this build") && common.Events.Count == 1 && common.Events[0].Instructions.Count == 0, "nothing without Firelink Shrine");
    }

    private static void VisitedMapFlags()
    {
        static EMEVD.Instruction M(int bank, int id, params object[] args) => new(bank, id, args);
        static EMEVD.Instruction Start(int slot, byte area, int floor, short ceremony) =>
            M(2000, 0, slot, 130u, area, (byte)0, (byte)0, (byte)0, floor, ceremony, (short)0, -1);
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var start = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        start.Instructions.AddRange([Start(0, 40, 4004110, 0), Start(14, 40, 4004111, 10), Start(3, 33, 3304110, 0), M(2000, 0, 0, 9000u, 0u)]);
        ds3.Events.Add(start);
        var visited = new EMEVD.Event(VisitedMaps.Ds3Event, EMEVD.Event.RestBehaviorType.Default);
        visited.Instructions.AddRange([M(3, 28, (sbyte)1, (byte)1, (byte)0, (byte)0, (ushort)0), M(11, 2, (sbyte)1, 0)]);
        ds3.Events.Add(visited);

        var places = VisitedMaps.Places(ds3);
        Expect(places.SequenceEqual([new(0, 40, 0, 4004110, 0), new(3, 33, 0, 3304110, 0), new(14, 40, 0, 4004111, 10)]), "places: " + string.Join("; ", places));

        (EMEVD Common, FlagMap Flags, string Line) Port()
        {
            var common = new EMEVD(EMEVD.Game.Sekiro);
            common.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
            var flags = new FlagMap();
            var maps = new List<(MapId, MapId)> { (Ds3Id, ErId), (new MapId(33, 0, 0, 0), new MapId(45, 4, 0, 0)) };
            string line = "";
            for (int build = 0; build < 2; build++) // a second build replaces, never doubles
                line = VisitedMaps.AddTo(common, ds3, new EventPort(Emedf.Parse(Ds3SetupDefs), Emedf.Parse(ErSetupDefs), maps, flags));
            return (common, flags, line);
        }
        static uint Asked(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);

        // Without states Cemetery of Ash is always as it first is, and never the Untended Graves.
        var (common, flags, line) = Port();
        var events = common.Events.Where(e => e.ID != 0).ToList();
        Expect(events.Count == 2 && line.Contains("2 of 3") && line.Contains("144 (m40_00)"), line);
        Expect(common.Events[0].Instructions.Select(i => (long)Asked(i, 4)).SequenceEqual(events.Select(e => e.ID)), "each is started once");
        var road = events[1].Instructions;
        Expect(road[0] is { Bank: 1003, ID: 2 } && Asked(road[0], 4) == flags.Flags[133], "over once its flag is on");
        Expect(road[1] is { Bank: 3, ID: 8 } && road[1].ArgData[2] == 45 && road[1].ArgData[3] == 4, "asks for the ported map");
        Expect(road[2] is { Bank: 11, ID: 2 } && road[2].ArgData[0] == 1, "and the floor");
        Expect(road[^1] is { Bank: 2003, ID: 66 } && Asked(road[^1], 4) == flags.Flags[133], "sets the flag the maps' scripts read");

        // With them it asks for the state too.
        WithStates(() =>
        {
            var (withStates, stateFlags, stateLine) = Port();
            var graves = withStates.Events.Single(e => e.Instructions.Count > 0 && e.ID != 0 && Asked(e.Instructions[^1], 4) == stateFlags.Flags[144]);
            Expect(stateLine.Contains("3 of 3"), stateLine);
            Expect(graves.Instructions[3] is { Bank: 3, ID: 0 } i && Asked(i, 4) == MapStates.StateFlag(M40States(), 10), "the Untended Graves' flag asks for that state");
        }, M40States());
    }

    private static void Ds3NewGameSetup()
    {
        static EMEVD.Instruction M(int bank, int id, params object[] args) => new(bank, id, args);
        // DS3's event 700, shortened: own-flag guard, flags, a game cycle check, the Yoel levels line.
        var once = new EMEVD.Event(700, EMEVD.Event.RestBehaviorType.Default);
        once.Instructions.AddRange([
            M(1003, 2, (byte)0, (byte)1, (byte)2, 0u),
            M(2003, 2, 50006020u, (byte)1),
            M(2004, 60, (byte)5),
            M(3, 17, (sbyte)6, (byte)4, (byte)1),
            M(1000, 7, (byte)1, (byte)0, (sbyte)6),
            M(2003, 2, 70000900u, (byte)1),
            M(1000, 4, (byte)0)]);
        var always = new EMEVD.Event(701, EMEVD.Event.RestBehaviorType.Default);
        always.Instructions.AddRange([M(2003, 2, 6000u, (byte)0), M(2003, 2, 6001u, (byte)1)]);
        var waits = new EMEVD.Event(741, EMEVD.Event.RestBehaviorType.Default);
        waits.Instructions.AddRange([M(1003, 0, (byte)1, (byte)0, 743u), M(2003, 2, 744u, (byte)1)]);
        var passed = new EMEVD.Event(9080, EMEVD.Event.RestBehaviorType.Default);
        passed.Instructions.Add(M(2003, 2, 0u, (byte)0));
        passed.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        var notStarted = new EMEVD.Event(702, EMEVD.Event.RestBehaviorType.Default);
        notStarted.Instructions.Add(M(2003, 2, 745u, (byte)1));
        var load = new EMEVD.Event(Ds3Setup.LoadEvent, EMEVD.Event.RestBehaviorType.Default);
        foreach (var id in new uint[] { 701, 700, 741, 9080 })
            load.Instructions.Add(M(2000, 0, 0, id, 0u));
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        ds3.Events.AddRange([load, once, always, waits, passed, notStarted]);

        Expect(Ds3Setup.SetupEvents(ds3).Select(e => e.ID).SequenceEqual(new long[] { 701, 700 }),
            "flag-only events event 50 starts, in its order: " + string.Join(",", Ds3Setup.SetupEvents(ds3).Select(e => e.ID)));

        var common = new EMEVD(EMEVD.Game.Sekiro);
        common.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        var flags = new FlagMap();
        var port = new EventPort(Emedf.Parse(Ds3SetupDefs), Emedf.Parse(ErSetupDefs), [(Ds3Id, ErId)], flags);
        long[] owned = [.. Ds3Setup.Expansions.Select(x => x.Flag)];
        var line = Ds3Setup.AddTo(common, ds3, port, owned);
        Ds3Setup.AddTo(common, ds3, port, owned); // a second build replaces, never doubles
        uint Flag(EMEVD.Instruction i) => BitConverter.ToUInt32(i.ArgData, 4);
        Expect(line.Contains("2 of DS3's new-game events") && line.Contains($"once per save, flag {Ds3Setup.FirstDoneFlag + 1}"), line);
        var starts = common.Events[0].Instructions.Select(i => BitConverter.ToUInt32(i.ArgData, 4)).ToList();
        Expect(starts.SequenceEqual(new[] { Ds3Setup.FirstEventId, Ds3Setup.FirstEventId + 1, Ds3Setup.FirstRuleEventId, Ds3Setup.AlwaysOnEventId, Ds3Setup.YoelCountEventId }), "event 0 starts each once: " + string.Join(",", starts));
        // Engine flag 131 (Firelink kindled): on once DS3's Firelink bonfire flags are, under the maps' numbers.
        var rule = common.Events.Single(e => e.ID == Ds3Setup.FirstRuleEventId).Instructions;
        Expect(line.Contains("engine flags: 131 on once 14000000 or 14000101"), line);
        Expect(rule.Count == 4 && rule.Take(2).All(i => i is { Bank: 3, ID: 0 } && (sbyte)i.ArgData[0] == -1)
               && rule.Take(2).Select(i => BitConverter.ToUInt32(i.ArgData, 4)).Distinct().Count() == 2
               && rule[2] is { Bank: 0, ID: 0 } && rule[3] is { Bank: 2003, ID: 66 } && Flag(rule[3]) == flags.Flags[131] && rule[3].ArgData[8] == 1,
            "the rule waits for either Firelink bonfire flag (OR group) and turns 131 on, all moved by the flag table");
        // DS3's program says so where the player owns the expansions: Gael in the Cathedral and the bonfires to the Dreg Heap wait for it.
        // The opening counts as played: with it off, DS3 takes an ended game for a new journey and removes the key items.
        var atOnce = common.Events.Single(e => e.ID == Ds3Setup.AlwaysOnEventId).Instructions;
        Expect(owned.SequenceEqual(new long[] { 6951, 6952 }) && atOnce.All(i => i is { Bank: 2003, ID: 66 } && i.ArgData[8] == 1)
               && atOnce.Take(2).Select(i => (long)Flag(i)).SequenceEqual(owned.Select(f => flags.Flags[f])), "both expansions are owned, under the flag table's numbers");
        Expect(atOnce.Count == 3 && Flag(atOnce[2]) == port.Move(Ds3Setup.OpeningSeen, EventPort.Kind.Flag), "the opening counts as played");
        Expect(Ds3Setup.AddTo(new EMEVD(EMEVD.Game.Sekiro), ds3, port).Contains("expansions owned: none"), "without their maps the ways into them stay shut");
        var setup = common.Events.Single(e => e.ID == Ds3Setup.FirstEventId + 1);
        Expect(setup.Instructions[0] is { Bank: 2003, ID: 66 } && Flag(setup.Instructions[0]) == flags.Flags[700] && setup.Instructions[0].ArgData[8] == 1,
            "DS3's own flag of the event (700: Yuria asks it) is on in every save, one from before this line too");
        Expect(setup.Instructions[1] is { Bank: 1003, ID: 2 } && Flag(setup.Instructions[1]) == Ds3Setup.FirstDoneFlag + 1 && setup.Instructions[1].ArgData[1] == 1
               && setup.Instructions[2] is { Bank: 2003, ID: 66 } && Flag(setup.Instructions[2]) == Ds3Setup.FirstDoneFlag + 1 && setup.Instructions[2].ArgData[8] == 1,
            "a once-per-save event ends if its saved flag is on, else turns it on first");
        Expect(EventPort.IsNoOp(setup.Instructions[3]), "DS3's own-flag guard is a no-op");
        Expect(setup.Instructions[4] is { Bank: 2003, ID: 66 } && Flag(setup.Instructions[4]) == flags.Flags[50006020] && setup.Instructions[4].ArgData[8] == 1,
            "50006020 is set on, under the maps' number for it");
        Expect(setup.Instructions[5] is { Bank: 2003, ID: 41 } && BitConverter.ToUInt32(setup.Instructions[5].ArgData, 0) == EventPort.YoelDrawnFlag
               && BitConverter.ToInt32(setup.Instructions[5].ArgData, 8) == 0 && (sbyte)setup.Instructions[5].ArgData[20] == 5,
            "DS3's 'Yoel has 5 levels left' assigns 0 drawn to the mod's saved count");
        var count = common.Events.Single(e => e.ID == Ds3Setup.YoelCountEventId).Instructions;
        Expect(count.Count == 4 && count[0] is { Bank: 3, ID: 0 } && Flag(count[0]) == EventPort.YoelDrawPulse && count[0].ArgData[0] == 0
               && count[1] is { Bank: 2003, ID: 31 } && BitConverter.ToUInt32(count[1].ArgData, 0) == EventPort.YoelDrawnFlag
               && count[2] is { Bank: 2003, ID: 66 } && Flag(count[2]) == EventPort.YoelDrawPulse && count[2].ArgData[8] == 0 && count[3] is { Bank: 1000, ID: 4 },
            "Yoel's draws: wait for the talk pulse, add one (to 5 at most), turn the pulse off, start again");
        Expect(Preflight(EventPort.YoelDrawnFlag) == "saved" && Preflight(EventPort.YoelDrawPulse) == "saved", "Yoel's count is in the saved range");
        Expect(setup.Instructions.Count == once.Instructions.Count + 3 && setup.Instructions[7] is { Bank: 1000, ID: 7 } && setup.Instructions[7].ArgData[0] == 1,
            "line for line, so skips still land where DS3's do");
        Expect(Preflight(Ds3Setup.FirstDoneFlag) == "saved" && Preflight(Ds3Setup.FirstDoneFlag + Ds3Setup.MaxEvents - 1) == "saved",
            "the once-per-save flags are in JortPob's saved range");
        Expect(Ds3Setup.FirstEventId + Ds3Setup.MaxEvents <= BonfireTravel.EventId(0), "setup events stop before the bonfire travel events");
    }

    private static void Ds3CommonEvents()
    {
        static EMEVD.Instruction M(int bank, int id, params object[] args) => new(bank, id, args);
        static EMEVD.Instruction Init(int slot, uint id) => M(2000, 0, slot, id, 0u);
        static EMEVD.Event Ev(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.AddRange(lines);
            return e;
        }
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        ds3.Events.AddRange([
            Ev(0, Init(0, 9000), Init(0, 9010), Init(1, 9010), Init(2, 9010), Init(0, 9020), Init(0, 9030), Init(0, 9025)),
            Ev(Ds3Setup.LoadEvent, Init(0, 701), Init(0, 700)),
            // Once per save (own-flag guard), marks event 9010's slot 1 as run, starts 9040.
            Ev(9000, M(1003, 2, (byte)0, (byte)1, (byte)2, 0u), M(2003, 2, 9011u, (byte)1), Init(0, 9040)),
            Ev(9010, M(3, 0, (sbyte)0, (byte)1, (byte)0, 50001u), M(2003, 2, 50002u, (byte)1)),
            // A wait after a warp never ends (the load starts common over); a flag set in the same moment as the warp is set.
            Ev(9020, M(2003, 14, (byte)40, (byte)0, 4000990u), M(3, 0, (sbyte)0, (byte)1, (byte)0, 50001u), M(2003, 2, 50003u, (byte)1)),
            Ev(9025, M(2003, 14, (byte)40, (byte)0, 4000990u), M(1000, 103, (byte)2), M(3, 0, (sbyte)0, (byte)1, (byte)0, 50001u), M(1014, 2), M(2003, 2, 50007u, (byte)1),
                M(1001, 1, 0), M(1000, 4, (byte)0)),
            Ev(9030, M(3, 99, (sbyte)0), M(2003, 2, 50004u, (byte)1)),
            Ev(9040, M(2003, 2, 50005u, (byte)1)),
            Ev(9999, M(2003, 2, 50006u, (byte)1)), // started by nothing
            Ev(700, M(1003, 2, (byte)0, (byte)1, (byte)2, 0u), M(2003, 2, 50006020u, (byte)1)),
            Ev(701, M(2003, 2, 6000u, (byte)0))]);

        var common = new EMEVD(EMEVD.Game.Sekiro);
        common.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        var flags = new FlagMap();
        flags.Flag(123); // the table already has numbers from the maps
        EventPort Make(Func<long, EventPort.Kind, long?> over) =>
            new(Emedf.Parse(Ds3SetupDefs), Emedf.Parse(ErSetupDefs), [(Ds3Id, ErId)], flags) { Override = over };
        var rows = new List<string>();
        var line = Ds3Common.AddTo(common, ds3, flags, Make, rows);
        Ds3Common.AddTo(common, ds3, flags, Make); // a second build replaces, never doubles

        long Id(long ds3Event) => flags.Flags[ds3Event];
        Expect(Ds3Common.Reachable(ds3).SequenceEqual(new long[] { 700, 701, 9000, 9010, 9020, 9025, 9030, 9040 }),
            "reachable: " + string.Join(",", Ds3Common.Reachable(ds3)));
        Expect(Ds3Common.IsSavedRange(Id(9000)) && Preflight(Id(9000)) == "saved", $"9000 numbered {Id(9000)} in the saved range");
        Expect(Id(9011) == Id(9010) + 1 && Id(9012) == Id(9010) + 2, "9010's three slots are one range");
        var ids = common.Events.Select(e => e.ID).ToList();
        Expect(ids.Count(i => i == Id(9000)) == 1 && ids.Contains(Id(9010)) && ids.Contains(Id(9040)), "ported once each: " + string.Join(",", ids));
        Expect(!flags.Flags.ContainsKey(9999) || !ids.Contains(Id(9999)), "an event nothing starts stays out");
        Expect(!ids.Contains(Id(9020)) && !ids.Contains(Id(9030)), "an event that waits after its warp and an unconvertible one are left out");
        Expect(ids.Contains(Id(9025)), "one that only sets a flag in the moment of the warp is ported (DS3's 710: both lords dead, back to the High Wall)");
        var e9000 = common.Events.Single(e => e.ID == Id(9000));
        Expect(e9000.Instructions[0] is { Bank: 1003, ID: 2 } && e9000.Instructions[0].ArgData[2] == 2, "the own-flag guard stays (its flag is saved now)");
        Expect(BitConverter.ToUInt32(e9000.Instructions[1].ArgData, 4) == Id(9010) + 1, "flag 9011 = event 9010 slot 1's own flag");
        Expect(BitConverter.ToUInt32(e9000.Instructions[2].ArgData, 4) == Id(9040), "starts 9040 under its new number");
        var start = common.Events.Single(e => e.ID == Ds3Common.StartEventId);
        Expect(start.Instructions[0] is { Bank: 3, ID: 0 } && BitConverter.ToUInt32(start.Instructions[0].ArgData, 4) == RunEvents.Ds3RunActive
               && start.Instructions[0].ArgData[0] == 0, "DS3's event 0 waits for the DS3 run");
        Expect(start.Instructions.Skip(5).Take(2).All(i => EventPort.IsNoOp(i)), "the calls of left-out events are no-ops");
        var load = common.Events.Single(e => e.ID == Ds3Common.LoadEventId);
        Expect(load.Instructions.Skip(1).All(i => EventPort.IsNoOp(i)), "the setup events (Ds3Setup starts them) aren't started twice");
        var inits = common.Events[0].Instructions.Select(i => BitConverter.ToUInt32(i.ArgData, 4)).ToList();
        Expect(inits.SequenceEqual(new[] { Ds3Common.StartEventId, Ds3Common.LoadEventId }), "event 0 starts each root once: " + string.Join(",", inits));
        Expect(line.Contains("4 of 8 events") && line.Contains("(waits after a warp): 9020") && line.Contains("(9030)"), line);
        Expect(rows.Count == 1 + 6 + 2, "report rows: " + rows.Count);
        Expect(Ds3Common.LoadEventId < RunEvents.FlagBlock + 3100 && !Ds3Common.IsOurs(Ds3Setup.FirstEventId) && !Ds3Common.IsOurs(RunEvents.StartEventId),
            "root IDs clear of the run block's other events");
    }

    private static string Preflight(long flag) => DarkSign.Core.Preflight.JortPobLayout(flag);
}
