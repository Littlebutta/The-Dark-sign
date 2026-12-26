using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> PeoplePoseChecks()
    {
        yield return ("people's poses: what the map scripts play on people with the player's body is read, on others not; a group counts when all in it are people", PeoplePosesRead);
        yield return ("people's poses: a talk script's pose is found among its other numbers", PeoplePosesInTalk);
        yield return ("people's poses: a spoken line carries DS3's gesture where Elden Ring's program looks for it", PeopleLineGestures);
        yield return ("people's poses: a script's question about a pose is asked of people themselves, and keeps the fixed answer for the player and other bodies", PeoplePoseQuestions);
        yield return ("people's poses: a number that is another motion in Elden Ring moves, in the script's lines and in what they pass on", PeoplePoseNumbers);
    }

    /// <summary>Hawkwood and a neighbour (in one group), the Fire Keeper, and a group with both kinds of body.</summary>
    private static PeoplePoses.Cast SmallCast()
    {
        static MSB3.Part.Enemy Placed(string model, int entity, params int[] groups)
        {
            var part = new MSB3.Part.Enemy { Name = $"{model}_{entity}", ModelName = model, EntityID = entity };
            groups.CopyTo(part.EntityGroups, 0);
            return part;
        }
        var msb = new MSB3();
        msb.Parts.Enemies.AddRange([Placed("c0000", 4000750, 4005750), Placed("c0000", 4000755, 4005750, 4005760), Placed("c1400", 4000700, 4005760), Placed("c0000", 0, 4005770)]);
        return PeoplePoses.CastOf(PeoplePoses.Placed(msb));
    }

    private static void PeoplePosesRead()
    {
        var cast = SmallCast();
        Expect(cast.IsPerson(4000750) && cast.IsPerson(4005750) && cast.IsPerson(4005770), "people, a group of them, and somebody known only by a group");
        Expect(!cast.IsPerson(4000700) && cast.ModelOf(4000700) == "c1400" && !cast.IsPerson(4005760) && cast.ModelOf(4005760) is null && !cast.IsPerson(4000999),
            "not another body, a mixed group or somebody no map places");

        // m40 14005520 (read 2026-12-26): the person, the pose and the place are passed in from event 50.
        var map = new EMEVD();
        var pose = new EMEVD.Event(14005520, EMEVD.Event.RestBehaviorType.Default);
        pose.Instructions.Add(RunEvents.Make(2003, 18, 0, 0, (byte)0, (byte)0, (byte)0, (byte)0, 1f));
        pose.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        pose.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 4));
        map.Events.Add(pose);
        var start = new EMEVD.Event(50, EMEVD.Event.RestBehaviorType.Default);
        start.Instructions.Add(RunEvents.Make(2000, 0, 0, 14005520, 4000750, 90300, 4004750, 4001751));
        start.Instructions.Add(RunEvents.Make(2000, 0, 1, 14005520, 4000700, 20000, 0, 0));
        start.Instructions.Add(RunEvents.Make(2003, 18, 4005750, 90900, (byte)0, (byte)0, (byte)0, (byte)0, 1f));
        start.Instructions.Add(RunEvents.Make(2003, 18, 4000700, 20001, (byte)0, (byte)0, (byte)0, (byte)0, 1f));
        start.Instructions.Add(RunEvents.Make(2003, 18, 10000, 90250, (byte)0, (byte)0, (byte)0, (byte)0, 1f));
        map.Events.Add(start);
        var defs = Emedf.Parse(Ds3RotateDefs);
        var uses = PlayerEventAnims.Scripted([map], defs, out _, cast.IsPerson).Select(u => (u.Entity, u.Anim)).Order().ToList();
        Expect(uses.SequenceEqual([(10000, 90250), (4000750, 90300), (4005750, 90900)]), string.Join(" ", uses));
        Expect(PlayerEventAnims.Scripted([map], defs, out _).Select(u => u.Anim).SequenceEqual([90250]), "without the cast, the player's alone");
    }

    private static void PeoplePosesInTalk()
    {
        var esd = new ESD(false, 1) { StateGroups = new() { [0x7FFFFFFF] = new() { [0] = new ESD.State() } } };
        esd.StateGroups[0x7FFFFFFF][0].EntryCommands.Add(new ESD.CommandCall(1, 1, TalkInt(61000100), TalkInt(-1), TalkInt(-1)));
        esd.StateGroups[0x7FFFFFFF][0].EntryCommands.Add(new ESD.CommandCall(1, 28, TalkInt(91110), TalkInt(90001)));
        var named = PeoplePoses.Named(esd, new HashSet<int> { 90900, 91110 }).ToList();
        Expect(named.SequenceEqual([91110]), string.Join(" ", named));
    }

    private static void PeopleLineGestures()
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32;
        var ds3 = PeopleParam("TALK_PARAM_ST", [("SpEffectId0", S32, -1), ("AnimationId0", S32, -1), ("SpEffectId1", S32, -1), ("AnimationId1", S32, -1)],
            (12000000, [("SpEffectId0", 151), ("AnimationId0", 20002), ("SpEffectId1", 150), ("AnimationId1", 20009)]),
            (13000000, [("AnimationId0", 20000)]),
            (13000200, [("SpEffectId0", 152), ("AnimationId0", 20), ("AnimationId1", 20000)]),
            (23000100, [("SpEffectId0", 150), ("AnimationId0", 90400)]),
            (24000900, [("SpEffectId0", 159), ("AnimationId0", 90430)]),
            (24000901, []));
        Expect(PeoplePoses.OfLines(ds3).SequenceEqual([20, 20000, 20002, 20009, 90400, 90430]), string.Join(" ", PeoplePoses.OfLines(ds3)));
        var er = PeopleParam("TALK_PARAM_ST", [("voiceId", S32, -1), ("spEffectId0", S32, -1), ("motionId0", S32, -1), ("spEffectId1", S32, -1), ("motionId1", S32, -1)],
            (1, [("voiceId", 900_000_001)]), (2, [("voiceId", 900_000_002)]), (3, [("voiceId", 900_000_003)]), (4, [("voiceId", 900_000_004)]), (5, [("voiceId", 900_000_005)]),
            (6, []), (7, []));
        Func<long, long?> rows = id => id is 150 or 151 or 152 ? 700_000_000 + id : null;
        string Line(int id) => string.Join(" ", new[] { "spEffectId0", "motionId0", "spEffectId1", "motionId1" }.Select(f => PeopleArmour.Cell(er[id], f)));
        string note = PeoplePoses.WriteAll([.. new[] { (1, 12000000), (2, 13000000), (3, 13000200), (4, 23000100), (5, 24000900), (6, 13000000), (7, 23000100) }
            .Select(l => (er[l.Item1], PeoplePoses.GesturesOf(ds3[l.Item2])))], rows);
        Expect(Line(1) == "-1 700000150 20009 -1", "two gestures: the usual one, as the second pair the program reads (motionId0, spEffectId1): " + Line(1));
        Expect(Line(2) == "-1 -1 20000 -1" && Line(3) == "-1 -1 20000 -1", $"a gesture that asks for nothing: {Line(2)}; {Line(3)}");
        Expect(Line(4) == "-1 700000150 95400 -1", "a number Elden Ring's body has no animation for has its own: " + Line(4));
        Expect(Line(5) == "-1 -1 -1 -1" && Line(7) == "-1 -1 -1 -1", $"none without a row to ask for, or a voice when it must ask: {Line(5)}; {Line(7)}");
        Expect(Line(6) == "20000 -1 -1 -1", "a line with no voice has it as the first pair: " + Line(6));
        Expect(note.Contains("5 of 7 lines", StringComparison.Ordinal) && note.Contains("2 have two", StringComparison.Ordinal) && note.Contains("5: no row for SpEffect 159", StringComparison.Ordinal)
               && note.Contains("7: no voice", StringComparison.Ordinal), note);
    }

    private static void PeoplePoseQuestions()
    {
        var er = Emedf.Parse(ErDefs);
        var cast = SmallCast();
        EventPort Port(Func<long, long?> rows) => new(Emedf.Parse(Ds3Defs), er, [(Ds3Id, ErId)], new FlagMap())
            { PlayerPoses = new HashSet<long> { 150, 151, 155, 159 }, IsPerson = cast.IsPerson, SpEffects = rows };
        var common = new EMEVD();
        // A pose question about somebody passed in: once people only, once also the Fire Keeper.
        foreach (var id in new[] { 20006020, 20006021 })
        {
            var asks = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
            asks.Instructions.Add(Ins(4, 5, (sbyte)1, 0, 0, (byte)0, (sbyte)0, 1f));
            asks.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
            asks.Parameters.Add(new EMEVD.Parameter(0, 8, 4, 4));
            common.Events.Add(asks);
        }
        var map = OneEvent(14005521,
            Ins(4, 5, (sbyte)1, 4000750, 159, (byte)0, (sbyte)0, 1f),     // the person has left the pose
            Ins(4, 5, (sbyte)1, 10000, 150, (byte)1, (sbyte)0, 1f),       // the player holds one
            Ins(4, 5, (sbyte)1, 4000700, 155, (byte)1, (sbyte)0, 1f),     // the Fire Keeper does
            Ins(2000, 6, 20006020, 4000750, 151), Ins(2000, 6, 20006020, 4000755, 150),
            Ins(2000, 6, 20006021, 4000750, 151), Ins(2000, 6, 20006021, 4000700, 150));
        var port = Port(id => 700_000_000 + id);
        port.Learn(common, common: true);
        port.Learn(map);
        var lines = port.Convert(map, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions;
        Expect(lines[0].Bank == 4 && Arg(lines[0], "SpEffect ID", er) == 700_000_159, "a person is asked, about the ported row");
        Expect(lines[1].Bank == 3 && lines[2].Bank == 3, "the player's and the Fire Keeper's answers stay fixed");
        var shared = port.Convert(common, EMEVD.Game.Sekiro, MoveToSlot).Events;
        Expect(shared.Single(e => e.Parameters.Count == 2).Instructions[0].Bank == 4 && shared.Single(e => e.Parameters.Count == 0).Instructions[0].Bank == 3,
            "an event started with people alone asks; one started with the Fire Keeper too keeps the fixed answer");
        Expect(port.PersonPoseChecks == 2 && port.PlayerPoseChecks == 3, $"{port.PersonPoseChecks} asked, {port.PlayerPoseChecks} answered");
        var rowless = Port(_ => null);
        Expect(rowless.Convert(map, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions[0].Bank == 3, "without a row for the pose's effect nobody can hold it: the fixed answer");
    }

    private static void PeoplePoseNumbers()
    {
        Expect(PeoplePoses.OwnNumbers.Values.Distinct().Count() == PeoplePoses.OwnNumbers.Count && PeoplePoses.OwnNumbers.Values.All(n => n is >= 94_000 and < 98_000),
            "each has its own, where neither game has any");
        var defs = Emedf.Parse(Ds3RotateDefs);
        var map = new EMEVD();
        var pose = new EMEVD.Event(20006030, EMEVD.Event.RestBehaviorType.Default);
        pose.Instructions.Add(RunEvents.Make(2003, 18, 4000750, 0, (byte)0, (byte)0, (byte)0, (byte)0, 1f));
        pose.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        pose.Instructions.Add(RunEvents.Make(2004, 14, 10000, 4000750, 60750, (byte)0));
        pose.Instructions.Add(RunEvents.Make(2003, 18, 4000750, 90900, (byte)0, (byte)0, (byte)0, (byte)0, 1f));
        map.Events.Add(pose);
        var start = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        start.Instructions.Add(RunEvents.Make(2000, 6, 20006030, 90300));
        start.Instructions.Add(RunEvents.Make(2000, 6, 20006030, 90900));
        map.Events.Add(start);
        var port = new EventPort(defs, defs, [(Ds3Id, ErId)], new FlagMap());
        port.Learn(map);
        var events = port.Convert(map, EMEVD.Game.DarkSouls3, id => id).Events;
        long Anim(EMEVD.Instruction ins) => Emedf.Read(ins.ArgData, defs.Get(ins.Bank, ins.ID)!.Args.First(a => a.Name.Contains("Animation ID", StringComparison.Ordinal)));
        var lines = events.First(e => e.Instructions.Count == 3).Instructions;
        Expect(Anim(lines[1]) == 95750 && Anim(lines[2]) == 90900, $"{Anim(lines[1])} {Anim(lines[2])}");
        Expect(events.SelectMany(e => e.Instructions).Where(i => i.Bank == 2000).Select(i => BitConverter.ToInt32(i.ArgData, i.ArgData.Length - 4)).SequenceEqual([95300, 90900]), "what is passed in moves too");
    }
}
