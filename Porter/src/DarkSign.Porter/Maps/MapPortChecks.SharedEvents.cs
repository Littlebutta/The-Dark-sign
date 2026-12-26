using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    /// <summary>Shared events' numbers (<see cref="SharedEventNumbers"/>) and start values past a line's end (<see cref="EventLint"/>).</summary>
    private static IEnumerable<(string Name, Action Test)> SharedEventChecks()
    {
        yield return ("shared events: none switches on a flag of the map's own scripts when it ends", SharedEventsMoved);
        yield return ("event lines: a start value written past the end of its line is named", ValuesPastTheLine);
    }

    private static void SharedEventsMoved()
    {
        var map = MapId.Parse("m45_02_00_00");
        var script = new EMEVD(EMEVD.Game.Sekiro);
        var load = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        script.Events.Add(load);
        static EMEVD.Instruction Start(params uint[] values) => RunEvents.Make(2000, 6, [0, 1_038_291_000u, .. values.Select(v => (object)v)]);
        load.Instructions.AddRange([Start(1), RunEvents.Make(1014, 6), RunEvents.Make(2004, 6, 4500u, 1, (byte)0), RunEvents.Make(1014, 6), Start(2), Start(3)]);
        // Places 0, 3 and 4: the label counts once however often it stands there, the line of another bank with the same index too.
        Expect(SharedEventNumbers.First(map) == 45025000 && SharedEventNumbers.Starts(script).Select(s => s.Place).SequenceEqual([0, 3, 4]), "every line of index 6 has a place");
        Expect(SharedEventNumbers.Settle(script, map) == (0, 0) && load.Instructions.Count == 6, "nothing in the way, nothing added");

        // Hodrick's flags: the second start's number and the one after the last start's. One line skips up to that start, one past it.
        var hodrick = new EMEVD.Event(45025172, EMEVD.Event.RestBehaviorType.Restart);
        hodrick.Instructions.AddRange([RunEvents.Make(1003, 2, (byte)0, (byte)1, (byte)0, 45025003u), RunEvents.Make(2003, 69, (byte)0, 45025005u, (byte)1)]);
        script.Events.Add(hodrick);
        load.Instructions.Insert(0, RunEvents.Make(1003, 1, (byte)5, (byte)1, (byte)0, 1u));
        load.Instructions.Insert(1, RunEvents.Make(1000, 3, (byte)5));
        load.Parameters.AddRange([new EMEVD.Parameter(2, 8, 0, 4), new EMEVD.Parameter(6, 8, 4, 4)]);
        var other = new EMEVD(EMEVD.Game.Sekiro);
        other.Events.Add(new EMEVD.Event(1) { Instructions = [RunEvents.Make(2003, 22, 45025006u, 45025008u, (byte)0), RunEvents.Make(2000, 0, 0, 45025002u, 45025001u)] });
        Expect(SharedEventNumbers.Clashes(script, map).Single() == "flag 45025003 (event 0 line 6)", "the start on Hodrick's flag is named");
        Expect(SharedEventNumbers.Named(other, 45025000).Order().SequenceEqual(new uint[] { 45025001, 45025006, 45025007, 45025008 }), "a range counts with all it holds, an event that is started doesn't");
        Expect(SharedEventNumbers.Settle(script, map, [other], [45025004L, 13105161]) == (1, 0), "one was in the way, none is now");
        script = EMEVD.Read(script.Write());
        load = script.Events[0];
        // 5003 to 5008 are taken: six lines more, and the last start follows right behind.
        Expect(SharedEventNumbers.Starts(script).Select(s => s.Place).SequenceEqual([0, 9, 10]) && SharedEventNumbers.Clashes(script, map).Count == 0
               && load.Instructions.Count == 14 && load.Instructions.Skip(6).Take(6).All(i => i is { Bank: 2000, ID: 6 } && U(i, 4) == SharedEventNumbers.Nothing), "the start behind six that start nothing");
        Expect(load.Instructions[0].ArgData[0] == 5 && load.Instructions[1].ArgData[0] == 11 && load.Parameters.Select(p => p.InstructionIndex).SequenceEqual([2L, 12]),
            "lines and start values still meet");
        Expect(SharedEventNumbers.Settle(script, map, [other], [45025004L]) == (0, 0), "a second time changes nothing");
        Expect(SharedEventNumbers.Settle(script, map, null, Enumerable.Range(45025000, SharedEventNumbers.Room).Select(n => (long)n)) == (0, 3) && load.Instructions.Count == 14,
            "every number taken: said so, nothing moved");
        Expect(SharedEventNumbers.First(MapId.Parse("m60_40_35_00")) is null && SharedEventNumbers.Settle(script, MapId.Parse("m60_40_35_00")) == (0, 0), "the open world counts another way");
    }

    private static void ValuesPastTheLine()
    {
        var script = new EMEVD(EMEVD.Game.Sekiro);
        var e = new EMEVD.Event(1);
        e.Instructions.AddRange([RunEvents.Make(1003, 1, (byte)3, (byte)1, (byte)0, 0u), RunEvents.Make(1000, 3, (byte)3)]);
        e.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        script.Events.Add(e);
        Expect(EventLint.ValuesPastTheLine(script).Count == 0, "a flag written into a line that has room for it");
        e.Parameters.Add(new EMEVD.Parameter(1, 4, 0, 4));
        Expect(EventLint.ValuesPastTheLine(script).SequenceEqual(["event 1 line 1"]), "a skip has four bytes only");
    }
}
