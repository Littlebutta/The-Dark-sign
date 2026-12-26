using DarkSign.Porter.Havok;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> GestureChecks()
    {
        yield return ("gestures: every DS3 gesture teaches one of Elden Ring's or a row of its own, Path of the Dragon first", GestureTable);
        yield return ("gestures: rows are only added while a save has places for them and the gesture has a name", GestureRows);
        yield return ("gestures: the player's graph gets a child per move in both copies of each blender, in order, on DS3's own clip", GestureGraph);
        yield return ("gestures: DS3's scripts teach them, named in the line (from 0 up) or handed to the event", GestureEvents);
        yield return ("gestures: DS3's talk scripts teach them, named in the command or handed to a state group", GestureTalk);
        yield return ("gestures: a move keeps DS3's marks and sounds, and Elden Ring's move for the same gesture casts the marks too", GestureMarks);
    }

    private static void WithGestures(IReadOnlyDictionary<int, int>? taught, Action test)
    {
        var before = Gestures.Current;
        Gestures.Current = taught;
        try { test(); }
        finally { Gestures.Current = before; }
    }

    private static void GestureTable()
    {
        Expect(Gestures.Ds3.Count == 33 && Gestures.Ds3.Select(g => g.Index).SequenceEqual(Enumerable.Range(0, 35).Except([20, 21])), "DS3 has 33 gestures, 0 to 34 without 20 and 21");
        foreach (var g in Gestures.Ds3)
            Expect(Gestures.Same.ContainsKey(g.Index) != Gestures.Alike.ContainsKey(g.Index), $"{g.Name} has one Elden Ring gesture to fall back on");
        Expect(Gestures.Own[0].Index == Gestures.PathOfTheDragon, "Path of the Dragon, which opens Archdragon Peak, gets its row first");
        Expect(Gestures.Own.Select(o => o.Row).Distinct().Count() == Gestures.Own.Count && Gestures.Own.All(o => o.Row is > 116 and < 128 && Gestures.Alike.ContainsKey(o.Index)),
            "rows of their own come after Elden Ring's last (116) and only for gestures it hasn't got");
        var taught = Gestures.Own.ToDictionary(o => o.Index, o => o.Row);
        var clips = Gestures.Clips(taught);
        Expect(clips.Take(3).Select(c => (c.Id, c.Ds3Id, c.Part)).SequenceEqual([(81170, 85100, 0), (81171, 85101, 1), (81172, 85102, 2)]), "a held gesture brings its start, loop and end");
        Expect(clips.Count == 17 && clips.Count(c => !c.Held) == 2, $"{clips.Count} clips, two gestures play once");
        Expect(Gestures.Clips(new Dictionary<int, int> { [Gestures.PathOfTheDragon] = 93 }).Count == 0 && Gestures.Clips(null).Count == 0, "a gesture without a row of its own brings nothing");
    }

    private static void GestureRows()
    {
        PARAM Table(int rows)
        {
            var def = new PARAMDEF();
            foreach (var (type, name) in new[] { (PARAMDEF.DefType.s32, "itemId"), (PARAMDEF.DefType.s32, "msgAnimId"), (PARAMDEF.DefType.u8, "cannotUseRiding") })
                def.Fields.Add(new PARAMDEF.Field(def, type, name));
            var param = new PARAM { Rows = [] };
            param.ApplyParamdef(def);
            // Elden Ring's rows this port names, filled up with others.
            foreach (int id in Gestures.Same.Values.Concat(Gestures.Alike.Values).Append(91).Concat(Enumerable.Range(0, 117)).Distinct().Take(rows).Order())
            {
                var row = new PARAM.Row(id, "", def);
                MapDrawParams.Set(row, "cannotUseRiding", 1);
                param.Rows.Add(row);
            }
            return param;
        }
        var lines = new List<string>();
        var table = Table(57);
        var map = Gestures.AddRows(table, g => 4_000_000 + g, lines);
        Expect(lines.Count == 0 && map.Count == 33 && table.Rows.Count == 64 && Gestures.Own.All(o => map[o.Index] == o.Row), $"57 rows leave room for all seven ({string.Join(" | ", lines)})");
        var dragon = table.Rows.Single(r => r.ID == 117);
        Expect((int)dragon["itemId"].Value == 4_009_030 && (int)dragon["msgAnimId"].Value == 81170 && (byte)dragon["cannotUseRiding"].Value == 1 && table.Rows.Select(r => r.ID).SequenceEqual(table.Rows.Select(r => r.ID).Order()),
            "Path of the Dragon's row has its goods row's name and icon and its own move, in order");
        Expect(Gestures.AddRows(table, g => 4_000_000 + g, lines).Values.Order().SequenceEqual(map.Values.Order()) && table.Rows.Count == 64, "a second run changes nothing");

        table = Table(62);
        map = Gestures.AddRows(table, g => 4_000_000 + g, lines = []);
        Expect(table.Rows.Count == 64 && map[29] == 117 && map[1] == 118 && map[33] == Gestures.Alike[33] && lines.Count == 5, "with two places left, the first two get them and the rest teach Elden Ring's nearest");
        map = Gestures.AddRows(Table(57), g => g == 9030 ? null : 4_000_000 + g, lines = []);
        Expect(map[29] == 93 && map[1] == 118 && lines.Single().Contains("9030", StringComparison.Ordinal), "a gesture with no name to show teaches the nearest, said so");
    }

    private static void GestureGraph()
    {
        var strings = new hkbBehaviorGraphStringData();
        short number = 0;
        var numbers = new Dictionary<int, short>();
        hkbBlenderGenerator Blend(string name, int part, bool active, params int[] rows) => new()
        {
            m_name = name,
            m_children = rows.Select(row =>
            {
                int id = Gestures.Move(row) + part;
                if (!numbers.TryGetValue(id, out short n))
                {
                    numbers[id] = n = number++;
                    strings.m_animationNames.Add($@"..\Model\chr\c0000\hkx\a000\a000_{id:D6}.hkx");
                }
                return (hkbBlenderGeneratorChild?)new hkbBlenderGeneratorChild
                {
                    m_weight = row,
                    m_worldFromModelWeight = 1,
                    m_generator = new CustomManualSelectorGenerator
                    {
                        m_name = $"Gesture_{row:D3}_Part{part}", m_animId = id, m_enableTae = active, m_checkAnimEndSlotNo = active ? 1 : -1,
                        m_offsetType = row == 93 ? CustomManualSelectorGenerator.OffsetType.OffsetNone : CustomManualSelectorGenerator.OffsetType.IdleCategory,
                        m_generators = [new hkbClipGenerator
                        {
                            m_name = $"a000_{id:D6}.hkx", m_animationName = $"a000_{id:D6}", m_animationInternalId = n,
                            m_mode = part == 1 ? hkbClipGenerator.PlaybackMode.MODE_LOOPING : hkbClipGenerator.PlaybackMode.MODE_SINGLE_PLAY,
                        }],
                    },
                };
            }).ToList(),
        };
        int[] held = [90, 93, 115], once = [0, 111];
        var blends = new List<hkbBlenderGenerator>();
        foreach (bool active in new[] { true, false })
            blends.AddRange([Blend("start", 0, active, held), Blend("loop", 1, active, held), Blend("end", 2, active, held), Blend("once", 0, active, once)]);
        // Another blender that has nothing to do with gestures stays as it is.
        var walk = new hkbBlenderGenerator { m_name = "walk", m_children = [new hkbBlenderGeneratorChild { m_weight = 0 }, new hkbBlenderGeneratorChild { m_weight = 1 }] };
        var all = new hkbManualSelectorGenerator { m_generators = [.. blends, walk] };
        var root = new hkbBehaviorGraph { m_rootGenerator = all, m_data = new hkbBehaviorGraphData { m_stringData = strings } };

        var clips = Gestures.Clips(new Dictionary<int, int> { [Gestures.PathOfTheDragon] = 117, [1] = 118 });
        var lines = new List<string>();
        Expect(Gestures.AddToGraph(root, clips, lines) == 4 && lines.Count == 0, $"four clips go in ({string.Join(" | ", lines)})");
        static (float Weight, CustomManualSelectorGenerator S, hkbClipGenerator C) Last(hkbBlenderGenerator b) =>
            (b.m_children[^1]!.m_weight, (CustomManualSelectorGenerator)b.m_children[^1]!.m_generator!, (hkbClipGenerator)((CustomManualSelectorGenerator)b.m_children[^1]!.m_generator!).m_generators[0]!);
        for (int i = 0; i < blends.Count; i++)
        {
            var (weight, selector, clip) = Last(blends[i]);
            int id = (i % 4) switch { 0 => 81170, 1 => 81171, 2 => 81172, _ => 81180 };
            Expect(weight == (id == 81180 ? 118 : 117) && selector.m_animId == id && clip.m_animationName == $"a000_{id:D6}", $"{blends[i].m_name}: {weight} plays {selector.m_animId}");
            Expect(selector.m_enableTae == i < 4 && selector.m_offsetType == CustomManualSelectorGenerator.OffsetType.OffsetNone, "each copy keeps its part (one runs the events), and the clip is found by its own number");
            Expect((clip.m_mode == hkbClipGenerator.PlaybackMode.MODE_LOOPING) == (id == 81171), "only the loop loops");
            Expect(clip.m_animationInternalId == Last(blends[(i + 4) % 8]).C.m_animationInternalId && strings.m_animationNames[clip.m_animationInternalId]!.EndsWith($@"\a000\a000_{id:D6}.hkx", StringComparison.Ordinal),
                "both copies name the clip by one number, its place in the animation list");
            Expect(blends[i].m_children.Count == (i % 4 == 3 ? 3 : 4) && blends[i].m_children[1]!.m_weight == (i % 4 == 3 ? 111 : 93), "Elden Ring's own children stay");
        }
        Expect(Last(blends[0]).S.m_name == "Gesture_117_Part0" && walk.m_children.Count == 2, "names follow, other blenders are left alone");
        Expect(clips.All(c => Gestures.Has(HavokGraph.All(root), c)) && Gestures.AddToGraph(root, clips, lines) == 0, "a second run adds nothing");
        Expect(Gestures.AddToGraph(new hkbBehaviorGraph { m_rootGenerator = walk, m_data = root.m_data }, clips, lines) == 0 && lines[^1].Contains("FAIL", StringComparison.Ordinal), "a graph without gesture blenders is said so");
    }

    private static void GestureEvents()
    {
        const string Ds3Defs = """
            { "main_classes": [ { "index": 2003, "instrs": [
                { "name": "Award Gesture Item", "index": 77, "args": [ { "name": "Gesture Index", "type": 1 }, { "name": "Item Type", "type": 1 }, { "name": "Item ID", "type": 5 } ] } ] } ] }
            """;
        const string ErDefs = """
            { "main_classes": [ { "index": 2003, "instrs": [ { "name": "Award Gesture", "index": 71, "args": [ { "name": "Gesture Param ID", "type": 5 } ] } ] } ] }
            """;
        EMEVD Script()
        {
            var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
            var start = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            start.Instructions.Add(Ins(2000, 0, 0, 9520u, 4410, 0, 9000, 6050)); // hands on gesture 0, Beckon
            var named = new EMEVD.Event(13900900, EMEVD.Event.RestBehaviorType.Default);
            named.Instructions.Add(Ins(2003, 77, (short)29, (short)3, 9030));
            named.Instructions.Add(Ins(2003, 77, (short)0, (short)3, 9000));
            var handed = new EMEVD.Event(9520, EMEVD.Event.RestBehaviorType.Default);
            handed.Instructions.Add(Ins(2003, 77, (short)0, (short)3, 0));
            handed.Parameters.Add(new EMEVD.Parameter(0, 0, 4, 2));
            handed.Parameters.Add(new EMEVD.Parameter(0, 4, 8, 4));
            ds3.Events.AddRange([start, named, handed]);
            return ds3;
        }
        EventPort Port(EMEVD ds3)
        {
            var port = new EventPort(Emedf.Parse(Ds3Defs), Emedf.Parse(ErDefs), [(Ds3Id, ErId)], new FlagMap());
            port.Learn(ds3, common: true);
            return port;
        }
        WithGestures(new Dictionary<int, int> { [29] = 117, [0] = 23 }, () =>
        {
            var ds3 = Script();
            var port = Port(ds3);
            var events = port.Convert(ds3, EMEVD.Game.Sekiro, id => id).Events;
            var named = events.Single(e => e.Instructions.Count == 2).Instructions;
            Expect(named.All(l => l is { Bank: 2003, ID: 71, ArgData.Length: 4 }) && BitConverter.ToInt32(named[0].ArgData) == 117 && BitConverter.ToInt32(named[1].ArgData) == 23,
                "a gesture named in the line is Elden Ring's row, the first one (0) too");
            var handed = events.Single(e => e.Parameters.Count > 0);
            Expect(handed.Instructions[0] is { Bank: 2003, ID: 71 } line && BitConverter.ToInt32(line.ArgData) == 0
                   && handed.Parameters.Single() is { TargetStartByte: 0, SourceStartByte: 4, ByteCount: 2 }, "a gesture handed to the event stays handed on, without its item");
            var start = events[0].Instructions[0].ArgData;
            Expect(BitConverter.ToInt32(start, 8) == 4410 && BitConverter.ToInt32(start, 12) == 23, "and the line that starts the event hands on Elden Ring's row");
            Expect(port.Stats.GesturesTaught == 3 && port.Stats.ToString().Contains("3 lines teach a gesture", StringComparison.Ordinal), port.Stats.ToString());
        });
        WithGestures(null, () =>
        {
            var ds3 = Script();
            Expect(!Port(ds3).Convert(ds3, EMEVD.Game.Sekiro, id => id).Events.SelectMany(e => e.Instructions).Any(l => l is { Bank: 2003, ID: 71 }), "without the rows no script teaches a gesture of the same number");
        });
    }

    private static void GestureTalk()
    {
        var er = new ESD(true, 3) { StateGroups = new() { [1] = new() { [0] = new ESD.State() } } };
        er.StateGroups[1][0].EntryCommands.Add(new ESD.CommandCall(1, 31));
        er.StateGroups[1][0].EntryCommands.Add(new ESD.CommandCall(1, 66, TalkInt(5), TalkInt(6))); // another command in Elden Ring
        var vocabulary = new TalkPort.Vocabulary();
        vocabulary.Add(er);
        ESD Script()
        {
            // DS3's: a group teaches the gesture it is handed and shows it (1:65); one line teaches a gesture straight.
            var esd = new ESD(false, 1) { StateGroups = new() { [0x7FFFFFFF] = new() { [0] = new ESD.State() }, [0x7FFFFFF0] = new() { [0] = new ESD.State() } } };
            var top = esd.StateGroups[0x7FFFFFFF][0].EntryCommands;
            top.Add(new ESD.CommandCall(6, 0x7FFFFFF0, TalkInt(0), TalkInt(9000)));
            top.Add(new ESD.CommandCall(6, 0x7FFFFFF0, TalkInt(29), TalkInt(9030)));
            top.Add(new ESD.CommandCall(1, 66, TalkInt(19)));
            var teach = esd.StateGroups[0x7FFFFFF0][0].EntryCommands;
            teach.Add(new ESD.CommandCall(1, 66, TalkArg(0)));
            teach.Add(new ESD.CommandCall(1, 65, TalkInt(3), TalkArg(1), TalkInt(1)));
            return esd;
        }
        long Literal(byte[] arg) => TalkPort.Parse(arg).SelectMany(Walk).OfType<TalkPort.Lit>().First().Value;
        WithGestures(new Dictionary<int, int> { [0] = 23, [19] = 10, [29] = 117 }, () =>
        {
            var esd = Script();
            var stats = TalkPort.Convert(esd, vocabulary, f => f, _ => true, new TalkPort.Needs());
            var top = esd.StateGroups[0x7FFFFFFF][0].EntryCommands;
            Expect(Literal(top[0].Arguments[0]) == 23 && Literal(top[1].Arguments[0]) == 117 && Literal(top[0].Arguments[1]) == 9000, $"a gesture handed to the group that teaches it moves, the first one (0) too: {Literal(top[0].Arguments[0])}, {Literal(top[1].Arguments[0])}, {Literal(top[0].Arguments[1])}");
            Expect(top[2] is { CommandBank: 1, CommandID: 131, Arguments.Count: 1 } && Literal(top[2].Arguments[0]) == 10, "a gesture taught straight is Elden Ring's command and row");
            Expect(esd.StateGroups[0x7FFFFFF0][0].EntryCommands is [{ CommandID: 131 } taught] && taught.Arguments.Single().SequenceEqual(Script().StateGroups[0x7FFFFFF0][0].EntryCommands[0].Arguments[0]),
                "the group teaches what it is handed; DS3's own \"gesture learned\" message goes, Elden Ring shows one itself");
            Expect(stats.Gestures == 3 && stats.LeftOutCommands.Keys.SequenceEqual(["c1_65"]), $"{stats.Gestures} gestures; left out {string.Join(" ", stats.LeftOutCommands.Keys)}");
        });
        WithGestures(null, () =>
        {
            var esd = Script();
            TalkPort.Convert(esd, vocabulary, f => f, _ => true, new TalkPort.Needs());
            Expect(esd.StateGroups.Values.SelectMany(g => g.Values).SelectMany(s => s.EntryCommands).All(c => c.CommandBank == 6), "without the rows the command is left out, although Elden Ring has another of its number");
        });
    }

    private static void GestureMarks()
    {
        static int First(TAE.Event e) => BitConverter.ToInt32(e.GetParameterBytes(false), 0);
        var lengths = new Dictionary<int, HashSet<int>> { [0] = [16], [66] = [16], [67] = [16], [129] = [32], [227] = [16] };
        var none = new Dictionary<int, TAE.EventGroup>();
        Func<long, long?> rows = id => id is 4400 or 12502 ? 700_000_000 + id : null;
        // Elden Ring's own sound events, one of them in two forms.
        var samples = PlayerEventAnims.SoundSamples(Ds3Entry(80930,
            (129, 0f, 0.1f, [15, 0, -1, -1, 0, 0, 0, 7]), (129, 1f, 1.1f, [15, 0, -1, -1, 0, 0, 0, 0]), (129, 2f, 2.1f, [15, 0, -1, -1, 0, 0, 0, 0]),
            (129, 0f, 0.1f, [15, 100, -1, -1, 0, 0, 0, 0]), (129, 0f, 0.1f, [8, 1001, -1, -1, 0, 0, 0, 0]), (128, 0f, 0.1f, [1, 8000, 0, 0])).Events);
        Expect(samples.Count == 3 && samples[(15, 0)][28] == 0, "a sound's commonest form is the one to copy");
        var ds3 = Ds3Entry(85101, (0, 0f, 3.83f, [7, 0, -1, 6]), (0, 0f, 3.83f, [25, 0, -1, 6]), (67, 0f, 3.83f, [100200, 0, 0, 0]), (227, 0f, 3.83f, [0, 0, 0, 0]),
            (67, 0f, 1.9f, [4400, 0, 0, 0]), (66, 0f, 3.83f, [12502, 0, 0, 0]), (128, 0.1f, 0.2f, [9, 400, 0, 0]), (128, 0.3f, 0.4f, [9, 100, 0, 0]),
            (128, 0.5f, 0.6f, [8, 1001, 0, 0]), (128, 0.7f, 0.8f, [8, 6101, 0, 0]));
        var dropped = new Dictionary<string, int>();
        var made = PlayerEventAnims.ConvertEvents(ds3, lengths, none, rows, [], dropped, samples, gesture: true);
        Expect(made.Select(e => (e.Type, First(e))).SequenceEqual([(0, 7), (0, 25), (67, 100200), (227, 0), (67, 700_004_400), (66, 700_012_502), (129, 15), (129, 15), (129, 8)]),
            string.Join(" ", made.Select(e => $"{e.Type}:{First(e)}")));
        Expect(BitConverter.ToInt32(made[6].GetParameterBytes(false), 4) == 0 && BitConverter.ToInt32(made[7].GetParameterBytes(false), 4) == 100 && made[6].StartTime == 0.1f && made[6].GetParameterBytes(false).Length == 32,
            "DS3's steps are Elden Ring's (kind 15), a scuff a plain one, at DS3's times");
        Expect(dropped.Keys.SequenceEqual(["sound 8:6101"]), "a sound Elden Ring's player never makes stays out: " + string.Join(" ", dropped.Keys));
        Expect(PlayerEventAnims.ConvertEvents(ds3, lengths, none, rows, [], [], samples).Select(e => e.Type).SequenceEqual([0, 227, 67, 66, 129, 129, 129]), "a scripted animation has the sounds, not the flag only gestures hold");

        // The nearest Elden Ring gesture (93) stands in for Path of the Dragon: its loop tells the scripts so.
        TAE Tae(params TAE.Animation[] entries) => new() { Animations = [.. entries] };
        var er = Tae(Ds3Entry(80930, (0, 0f, 5f, [7, 0, -1, 6])), Ds3Entry(80931, (67, 0f, 3f, [100200, 0, 0, 0])), Ds3Entry(80932));
        var from = Tae(Ds3Entry(85100, (66, 1.1f, 2f, [12502, 0, 0, 0])), ds3, Ds3Entry(85102, (67, 0f, 1f, [100200, 0, 0, 0])));
        var taught = new Dictionary<int, int> { [Gestures.PathOfTheDragon] = 93, [1] = 118 };
        Expect(Gestures.MarkOwn(er, from, taught, lengths, none, rows) == 2, "the start and the loop get DS3's marks");
        Expect(er.Animations[1].Events.Select(e => (e.Type, First(e))).SequenceEqual([(67, 100200), (67, 700_004_400), (66, 700_012_502)]) && er.Animations[0].Events[^1].StartTime == 1.1f
               && er.Animations[1].Events.Skip(1).All(e => e.Group is not null && er.Animations[1].EventGroups.Contains(e.Group)), "at DS3's times, beside its own events, in groups of the entry's own");
        Expect(Gestures.MarkOwn(er, from, taught, lengths, none, rows) == 0, "a second run adds nothing");
    }
}
