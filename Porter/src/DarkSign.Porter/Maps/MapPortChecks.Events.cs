using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of the DS3 event script converter, on small made-up instruction definitions.</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> EventChecks()
    {
        yield return ("event port: instructions match by name and renames, arguments by name, kind and shared words", EventArgMatching);
        yield return ("event port: map entities, map flags and global flags move; warps go to the DS3 map's slot", EventIdMoves);
        yield return ("event port: DS3 names for instructions Elden Ring has under another name convert (enemy generators, collision switches, the backread wait), not no-ops or dropped events", EventSameInstructionRenames);
        yield return ("event port: lines both programs number alike but DarkScript3 names wrongly or not at all convert by place (body collision, dead share, always drawn, parts healed), and an event's own flag line becomes Elden Ring's", EventSameLines);
        yield return ("event port: a character's contact with the map goes off and on where DS3's does (Elden Ring reads the line's value the other way round)", EventMapContact);
        yield return ("event port: \"the enemy sees its target but isn't fighting yet\" asks for a mark its behaviour script puts on (Elden Ring's condition answers no)", EventSeenNotFighting);
        yield return ("event port: DS3's check for a disguised character asks Elden Ring for state 95 (the Ringed City's Show Your Humanity, m51 event 15105520)", EventDisguise);
        yield return ("event port: unknown commands become no-ops, unknown conditions drop the event and its start", EventDrops);
        yield return ("event port: event parameters follow their argument and values passed in move by kind", EventParameters);
        yield return ("event port: a value first compared, then read as a flag, moves as a flag (20005800's first-encounter flag)", EventParameterComparedFirst);
        yield return ("event port: DS3 common events are ported once, under saved IDs, with Elden Ring's slot argument", EventCommon);
        yield return ("event port: flag ranges stay consecutive and the flag table reads back the same", EventFlagTable);
        yield return ("event port: overlapping flag ranges and ranges passed in are placed whole before any flag moves; no line spans blocks (1.0.630 Deacons crash)", EventFlagRangesJoined);
        yield return ("flags: a ported map's own flags and event IDs (run-once flags, slots together) stay in the slot only in blocks the game keeps (m19_70 has none, 450x6 missing)", EventKeptFlagBlocks);
        yield return ("layout: connect collisions point at the neighbouring map's slot; ones to unported maps are left out", ConnectCollisions);
        yield return ("event port: SpEffect IDs go to the enemy port's rows (700,000,000 + DS3 ID) where they exist, written or passed in", EventSpEffects);
        yield return ("event port: DS3 action buttons become IF Action Button in Area with one ActionButtonParam row per prompt", EventActionButtons);
        yield return ("event port: DS3's online checks become Elden Ring's single-player forms (world type, co-op clients, the host check as Elden Ring's own)", EventOnlineChecks);
        yield return ("event port: phantom-count, DLC and network-penalty conditions become fixed single-player answers, not a dropped event (1.0.640 Demon Prince never died)", EventSoloConditions);
        yield return ("event port: a flag only DS3's engine sets from the online session reads as its single-player state (1.0.739 Halflight never arrived: flag 2100)", EventSoloFlags);
        yield return ("death rules: DS3 behaviour-script deaths (the Demons die at 1 HP, the last one revives with its own moveset) become map events for immortal characters carrying the SpEffects (Demon Prince: the last demon killed revives with its own moveset)", EventDeathRules);
        yield return ("event port: the player counts as holding DS3's event poses, so the level-up kneel isn't cancelled (1.0.667 no level-up window)", EventPlayerPoses);
        yield return ("event port: DS3's Yoel level count is the mod's saved drawn count (checks and the setter), so Yoel's and Yuria's Firelink events survive and can move on; dropped events are named", EventYoelLevels);
    }

    private static void EventDisguise()
    {
        var defs = Emedf.Parse("""
            { "main_classes": [ { "index": 4, "instrs": [
                { "name": "IF Character Chameleon", "index": 28, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Target Character Entity ID", "type": 5 },
                  { "name": "Chameleon SFX ID", "type": 5 }, { "name": "Is Transformed", "type": 0 } ] } ] } ] }
            """);
        var er = Emedf.Parse("""
            { "main_classes": [ { "index": 4, "instrs": [
                { "name": "IF Character Has State Info", "index": 34, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
                  { "name": "State Info", "type": 4 }, { "name": "Should Have", "type": 0 }, { "name": "Comparison Type", "type": 3 },
                  { "name": "Number of Target Characters", "type": 6, "default": 1 } ] } ] } ] }
            """);
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(14000520, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(Ins(4, 28, (sbyte)1, 10000, 0, (byte)1)); // the effect number passed in
        e.Parameters.Add(new EMEVD.Parameter(0, 8, 20, 4));
        ds3.Events.Add(e);
        var port = new EventPort(defs, er, [(Ds3Id, ErId)], new FlagMap());
        port.Learn(ds3);
        var made = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot).Events.Single();
        var data = made.Instructions[0].ArgData;
        Expect(port.Stats.EventsDropped == 0 && made.Instructions[0] is { Bank: 4, ID: 34 } && data[0] == 1 && BitConverter.ToInt32(data, 4) == 10000
               && BitConverter.ToUInt16(data, 8) == EventPort.DisguisedState && data[10] == 1 && data[11] == 0 && BitConverter.ToSingle(data, 12) == 1f,
            "the player is disguised: " + Convert.ToHexString(data));
        Expect(made.Parameters.Count == 0, "which disguise can't be asked: the value passed in for it goes nowhere");
    }

    private static void EventSameLines()
    {
        // The names DarkScript3 has for them (DS3's are wrong, Elden Ring's 54 and 57 missing).
        var defs = Emedf.Parse("""
            { "main_classes": [ { "index": 4, "instrs": [
                { "name": "IF Character DrawGroup State", "index": 15, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Target Character Entity ID", "type": 5 },
                  { "name": "Inside DrawGroup", "type": 0 }, { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6, "default": 1 } ] } ] },
              { "index": 2003, "instrs": [
                { "name": "Set Autogenerated Event-Specific Event Flag #1 -- UNKNOWN 2003[73]", "index": 73, "args": [ { "name": "Unknown", "type": 0 }, { "name": "Unknown", "type": 0 } ] },
                { "name": "Set Autogenerated Event-Specific Event Flag #2 -- UNKNOWN 2003[75]", "index": 75, "args": [ { "name": "Unknown", "type": 0 }, { "name": "Unknown", "type": 0 } ] } ] },
              { "index": 2004, "instrs": [
                { "name": "Set Character Animation State", "index": 39, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "Disabled/Enabled", "type": 0 } ] },
                { "name": "'Immediate Activate' -- UNKNOWN 2004[54]", "index": 54, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "Disabled/Enabled", "type": 0 } ] },
                { "name": "Increment Character Game Cycle", "index": 57, "args": [ { "name": "Entity ID", "type": 5 } ] } ] } ] }
            """);
        var er = Emedf.Parse("""
            { "main_classes": [ { "index": 4, "instrs": [
                { "name": "IF Character Ratio Dead/Alive", "index": 15, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
                  { "name": "Desired Life State", "type": 0 }, { "name": "Comparison Type", "type": 3 }, { "name": "Target Ratio", "type": 6, "default": 1 } ] } ] },
              { "index": 2004, "instrs": [
                { "name": "Change Character Collision State", "index": 39, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "Disabled/Enabled", "type": 0 } ] } ] } ] }
            """);
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(14000400, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(Ins(4, 15, (sbyte)2, 4005810, (byte)1, (sbyte)0, 0.5f));
        e.Instructions.Add(Ins(2004, 39, 4000800, (byte)1));
        e.Instructions.Add(Ins(2004, 39, 0, (byte)1)); // the character passed in
        e.Instructions.Add(Ins(2004, 54, 4000801, (byte)1));
        e.Instructions.Add(Ins(2004, 57, 4000802));
        e.Instructions.Add(Ins(2003, 73, (byte)2, (byte)1));
        e.Instructions.Add(Ins(2003, 75, (byte)2, (byte)0));
        e.Parameters.Add(new EMEVD.Parameter(2, 0, 4, 4));
        ds3.Events.Add(e);
        var port = new EventPort(defs, er, [(Ds3Id, ErId)], new FlagMap());
        port.Learn(ds3);
        var made = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot).Events.Single();
        var i = made.Instructions;
        Expect(port.Stats.NoOps == 0 && port.Stats.EventsDropped == 0, $"nothing left out: {port.Stats}");
        Expect(i[0] is { Bank: 4, ID: 15 } && i[0].ArgData[0] == 2 && BitConverter.ToInt32(i[0].ArgData, 4) == 45005810 && i[0].ArgData[8] == 1
               && BitConverter.ToSingle(i[0].ArgData, 12) == 0.5f, "the share of a group that is dead: " + Convert.ToHexString(i[0].ArgData));
        Expect(i[1] is { Bank: 2004, ID: 39 } && BitConverter.ToInt32(i[1].ArgData, 0) == 45000800 && i[1].ArgData[4] == 1, "a character's body collision");
        Expect(made.Parameters.Single() is { InstructionIndex: 2, TargetStartByte: 0, SourceStartByte: 4, ByteCount: 4 }, "a character passed in stays passed in");
        Expect(i[3] is { Bank: 2004, ID: 54 } && BitConverter.ToInt32(i[3].ArgData, 0) == 45000801 && i[3].ArgData[4] == 1, "always drawn");
        Expect(i[4] is { Bank: 2004, ID: 57 } && BitConverter.ToInt32(i[4].ArgData, 0) == 45000802, "parts healed");
        Expect(i[5] is { Bank: 2003, ID: 66 } && i[5].ArgData[0] == 2 && BitConverter.ToInt32(i[5].ArgData, 4) == 0 && i[5].ArgData[8] == 1, "the event's own flag on");
        Expect(i[6] is { Bank: 2003, ID: 69 } && i[6].ArgData[0] == 2 && BitConverter.ToInt32(i[6].ArgData, 4) == 0 && i[6].ArgData[8] == 0, "the event's own flag off, online");
    }

    private static void EventMapContact()
    {
        var defs = Emedf.Parse("""
            { "main_classes": [ { "index": 2004, "instrs": [
                { "name": "Set Character Gravity", "index": 10, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "Disabled/Enabled", "type": 0 } ] },
                { "name": "Set Character MapHit", "index": 31, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "Disabled", "type": 0, "default": 1 } ] } ] } ] }
            """);
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var hang = new EMEVD.Event(14000400, EMEVD.Event.RestBehaviorType.Default);
        hang.Instructions.Add(Ins(2004, 10, 4000800, (byte)0)); // hanging: no gravity, no contact
        hang.Instructions.Add(Ins(2004, 31, 4000800, (byte)1));
        hang.Instructions.Add(Ins(2004, 10, 4000800, (byte)1)); // dropped: both back
        hang.Instructions.Add(Ins(2004, 31, 4000800, (byte)0));
        var passed = new EMEVD.Event(14000401, EMEVD.Event.RestBehaviorType.Default);
        passed.Instructions.Add(Ins(2004, 31, 0, (byte)0));
        passed.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 1));
        ds3.Events.AddRange([hang, passed]);
        var port = new EventPort(defs, defs, [(Ds3Id, ErId)], new FlagMap());
        port.Learn(ds3);
        var i = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions;
        Expect(i.Select(l => (l.ID, (int)l.ArgData[4])).SequenceEqual([(10, 0), (31, 0), (10, 1), (31, 1)]),
            $"off with gravity off, on with gravity on ({string.Join(", ", i.Select(l => $"[{l.ID}] {l.ArgData[4]}"))})");
        Expect(port.Stats.Notes.Count(n => n.StartsWith("FAIL event 14000401")) == 1, $"a value from outside is reported ({string.Join(" | ", port.Stats.Notes)})");
    }

    private static void EventSeenNotFighting()
    {
        const string Asks = """
            { "name": "IF Character AI State", "index": 9, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 5 },
                { "name": "AI State", "type": 0 }, { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6 } ] },
            { "name": "IF Character Has SpEffect", "index": 5, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 5 },
                { "name": "SpEffect ID", "type": 5 }, { "name": "Should Have", "type": 0 }, { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6 } ] }
            """;
        var defs = Emedf.Parse($$"""{ "main_classes": [ { "index": 4, "instrs": [ {{Asks}} ] } ] }""");
        // common_func 20005220: an ambusher wakes once it sees someone (1) or fights (3).
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var ambush = new EMEVD.Event(20005220, EMEVD.Event.RestBehaviorType.Restart);
        ambush.Instructions.Add(Ins(4, 9, (sbyte)-2, 0, (byte)1, (sbyte)0, 1f));
        ambush.Instructions.Add(Ins(4, 9, (sbyte)-2, 4000800, (byte)3, (sbyte)0, 1f));
        ambush.Instructions.Add(Ins(4, 9, (sbyte)-1, 4000800, (byte)1, (sbyte)0, 1f));
        ambush.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        ds3.Events.Add(ambush);
        // The mark is no DS3 effect: it isn't looked up as one.
        var port = new EventPort(defs, defs, [(Ds3Id, ErId)], new FlagMap()) { SpEffects = id => throw new InvalidOperationException($"SpEffect {id} looked up") };
        port.Learn(ds3);
        var made = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot).Events.Single();
        var i = made.Instructions;
        bool Marked(EMEVD.Instruction l, int group, int who) => l is { Bank: 4, ID: 5 } && (sbyte)l.ArgData[0] == group && BitConverter.ToInt32(l.ArgData, 4) == who
            && BitConverter.ToInt32(l.ArgData, 8) == Enemies.ScriptRules.SeenMark && l.ArgData[12] == 1 && l.ArgData[13] == 0 && BitConverter.ToSingle(l.ArgData, 16) == 1f;
        Expect(Marked(i[0], -2, 0), "\"sees its target\" asks for the behaviour script's mark: " + Convert.ToHexString(i[0].ArgData));
        Expect(i[1] is { Bank: 4, ID: 9 } && i[1].ArgData[8] == 3 && BitConverter.ToInt32(i[1].ArgData, 4) == 45000800, "\"fights\" is Elden Ring's own question: " + Convert.ToHexString(i[1].ArgData));
        Expect(Marked(i[2], -1, 45000800), "... of the character in its slot: " + Convert.ToHexString(i[2].ArgData));
        Expect(made.Parameters.Single() is { InstructionIndex: 0, TargetStartByte: 4, SourceStartByte: 0, ByteCount: 4 }, "a character passed in stays passed in");
        Expect(port.Stats.SeenChecks == 2 && port.Stats.ToString().Contains("2 lines ask whether an enemy has seen its target", StringComparison.Ordinal), port.Stats.ToString());

        var (_, sp) = FloorParams();
        Enemies.ScriptRules.AddMarks(sp);
        Enemies.ScriptRules.AddMarks(sp); // a second build
        Expect(sp.Rows.Count(r => r.ID == Enemies.ScriptRules.SeenMark) == 1 && Convert.ToSingle(sp[Enemies.ScriptRules.SeenMark]!["effectEndurance"].Value) == 1f
               && Convert.ToInt32(sp[Enemies.ScriptRules.SeenMark]!["cycleOccurrenceSpEffectId"].Value) == -1, "the mark is a row of its own that lasts a second");
    }

    private static void EventKeptFlagBlocks()
    {
        // The Painted World (DS3 m45_00) in the m19_70 slot: Devin's 1.0.417 flag check had no block 19700-19709.
        var painted = MapId.Parse("m45_00_00_00");
        var slot = MapId.Parse("m19_70_00_00");
        var flags = new FlagMap();
        var port = new EventPort(Emedf.Parse(Ds3Defs), Emedf.Parse(ErDefs), [(painted, slot), (Ds3Id, ErId)], flags);
        long friede = painted.Ds3FlagBase + 800;
        var moved = port.Move(friede, EventPort.Kind.Flag);
        Expect(moved == FlagMap.LocalSlot(0) && DarkSign.Core.Preflight.JortPobLayout(moved) == "saved", $"Painted World flag became {moved}");
        Expect(port.Move(friede, EventPort.Kind.Flag) == moved, "the same flag keeps its number");
        Expect(port.Move(painted.Ds3EntityBase + 800, EventPort.Kind.Entity) == slot.EntityBase + 800, "entities still move to the slot");
        // A colosseum slot keeps its blocks, except each map's 7th (45006).
        Expect(port.Move(Ds3Id.Ds3FlagBase + 800, EventPort.Kind.Flag) == ErId.EntityBase + 800, "block 45000 is kept");
        var seventh = port.Move(Ds3Id.Ds3FlagBase + 6100, EventPort.Kind.Flag);
        Expect(seventh != ErId.EntityBase + 6100 && DarkSign.Core.Preflight.JortPobLayout(seventh) == "temporary", $"block 45006 flag became {seventh}");
        Expect(MapFlags.SlotBlockKept(45029999) && !MapFlags.SlotBlockKept(45016000) && !MapFlags.SlotBlockKept(19700800) && !MapFlags.SlotBlockKept(11700800),
            "kept blocks: the colosseums' but their 7th, no other slot's");

        // A map event's ID is its run-once flag: it moves to the same number as the flag (11-22 flag check: no block of
        // m11_70, m11_72, m19_70 or m38_10-15 is kept, so one-time events there ran again on every load).
        Expect(port.Move(friede, EventPort.Kind.Event) == moved, "an event moves like the flag of the same number");
        Expect(port.Move(Ds3Id.Ds3FlagBase + 800, EventPort.Kind.Event) == ErId.EntityBase + 800, "events stay in kept blocks");
        Expect(port.Move(Ds3Id.Ds3FlagBase + 6100, EventPort.Kind.Event) == seventh, "an event of block 45006 moves with its flag");
        Expect(port.Move(painted.Ds3EntityBase + 801, EventPort.Kind.Event) == slot.EntityBase + 801, "a non-event value passed as an event moves as an entity");
        // An event started in slots 0-3 keeps four consecutive flags, placed before anything else takes them.
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var start = new EMEVD.Event(0);
        foreach (var n in new[] { 0, 3, 1 })
            start.Instructions.Add(RunEvents.Make(2000, 0, n, (uint)(painted.Ds3FlagBase + 5200), 0u));
        script.Events.Add(start);
        var fresh = new FlagMap();
        var slotted = new EventPort(Emedf.Parse(Ds3Defs), Emedf.Parse(ErDefs), [(painted, slot)], fresh);
        fresh.LocalFlag(99_999_999); // something already took the first saved number
        slotted.Learn(script);
        var first = slotted.Move(painted.Ds3FlagBase + 5200, EventPort.Kind.Event);
        // 5200 is one of DS3's reset-on-load numbers (5xxx), so the event and its slot flags stay reset-on-load.
        Expect(DarkSign.Core.Preflight.JortPobLayout(first) == "temporary" && Enumerable.Range(0, 4).All(i => slotted.Move(painted.Ds3FlagBase + 5200 + i, EventPort.Kind.Flag) == first + i),
            $"slot flags of event {painted.Ds3FlagBase + 5200} follow it ({first}); {slotted.Stats.EventSlotRanges} ranges");
        // DS3 clears a map's 5xxx flags on every load (a fight's entry flag, its 5xxx events' run-once flags). In a slot
        // whose blocks the game doesn't keep they took saved numbers up to 1.0.863: a fight's state outlived death and
        // reload, and a 5xxx event that had ended once never ran again. Saved flags (0xxx) of the same map stay saved.
        var temps = new FlagMap();
        long entryFlag = painted.Ds3FlagBase + 5805, defeatedFlag = painted.Ds3FlagBase + 800;
        var seeded = temps.LocalFlag(entryFlag); // an earlier table (the seed) gave it a saved number
        var entryMoved = MapFlags.Move(temps, painted, slot, entryFlag);
        Expect(DarkSign.Core.Preflight.JortPobLayout(seeded) == "saved" && DarkSign.Core.Preflight.JortPobLayout(entryMoved) == "temporary"
               && MapFlags.Move(temps, painted, slot, entryFlag) == entryMoved && FlagMap.IsTempSlot(entryMoved) && temps.TempUsed == 1,
            $"a DS3 reset-on-load flag (5805) of a slot with no kept blocks is reset on load here too ({seeded} -> {entryMoved})");
        Expect(DarkSign.Core.Preflight.JortPobLayout(MapFlags.Move(temps, painted, slot, defeatedFlag)) == "saved", "the defeated flag (0800) stays saved");
        Expect(MapFlags.Move(temps, Ds3Id, ErId, Ds3Id.Ds3FlagBase + 5805) == ErId.EntityBase + 5805, "a kept slot's 5805 stays in the slot's own block");
        // DS3 clears 4xxx as well (Halflight's 15104811 is turned on and never off; saved, he appeared on every visit,
        // 1.0.877). Elden Ring saves a map's 4xxx block, so a kept slot's 4xxx flags and ranges leave the slot too.
        Expect(FlagMap.IsTempSlot(MapFlags.Move(temps, painted, slot, painted.Ds3FlagBase + 4811))
               && FlagMap.IsTempSlot(MapFlags.Move(temps, Ds3Id, ErId, Ds3Id.Ds3FlagBase + 4811))
               && !MapFlags.RangeKept(Ds3Id, ErId, Ds3Id.Ds3FlagBase + 4830, Ds3Id.Ds3FlagBase + 4839)
               && MapFlags.RangeKept(Ds3Id, ErId, Ds3Id.Ds3FlagBase + 5830, Ds3Id.Ds3FlagBase + 5839),
            "DS3's 4xxx flags are reset on load too, in every slot (Elden Ring saves a map's own 4xxx block)");
        // And 6xxx (the Grand Archives' shelves with their hands out), which Elden Ring keeps; 7xxx and the flags of
        // people and items stay saved in both. Elden Ring forgets a map's own 2xxx and 3xxx, which DS3 keeps.
        Expect(FlagMap.IsTempSlot(MapFlags.Move(temps, painted, slot, painted.Ds3FlagBase + 6300))
               && FlagMap.IsTempSlot(MapFlags.Move(temps, Ds3Id, ErId, Ds3Id.Ds3FlagBase + 6300))
               && FlagMap.IsTempSlot(MapFlags.PlaceRange(temps, painted.Ds3FlagBase + 6310, painted.Ds3FlagBase + 6339))
               && !FlagMap.IsDs3Temp(painted.Ds3FlagBase + 7300) && !FlagMap.IsDs3Temp(50006020) && !FlagMap.IsDs3Temp(63505000)
               && new[] { 2100, 3100 }.All(l => DarkSign.Core.Preflight.JortPobLayout(MapFlags.Move(temps, Ds3Id, ErId, Ds3Id.Ds3FlagBase + l)) == "saved"),
            "DS3's 6xxx flags are reset on load, its 2xxx, 3xxx and 7xxx flags and those of people are not");
        // A table read back after the events step hands out no new number (the F1 warps must set what the scripts read).
        var built = new FlagMap { Built = true };
        var keptSaved = built.LocalFlag(painted.Ds3FlagBase + 5990);
        Expect(MapFlags.Move(built, painted, slot, painted.Ds3FlagBase + 5990) == keptSaved, "a built table's numbers are final");
        Expect(Enumerable.Range(0, temps.TempCapacity).Select(FlagMap.TempSlot).All(f => DarkSign.Core.Preflight.JortPobLayout(f) == "temporary")
               && Enumerable.Range(0, temps.TempCapacity).Select(FlagMap.TempSlot).Distinct().Count() == temps.TempCapacity,
            "every reset-on-load slot is unique and in JortPob's reset-on-load ranges (2000-2999, 5000-5999)");
        // A batch the scripts set together: all 5xxx -> consecutive reset-on-load numbers; one that also holds saved flags stays saved.
        var r1 = MapFlags.PlaceRange(temps, painted.Ds3FlagBase + 5820, painted.Ds3FlagBase + 5839);
        var r2 = MapFlags.PlaceRange(temps, painted.Ds3FlagBase + 3990, painted.Ds3FlagBase + 4010);
        Expect(FlagMap.IsTempSlot(r1) && FlagMap.IsTempSlot(r1 + 19) && MapFlags.Move(temps, painted, slot, painted.Ds3FlagBase + 5839) == r1 + 19,
            $"a range of reset-on-load flags stays together in the reset-on-load ranges ({r1})");
        Expect(DarkSign.Core.Preflight.JortPobLayout(r2) == "saved" && MapFlags.Move(temps, painted, slot, painted.Ds3FlagBase + 4010) == r2 + 20,
            $"a range that also holds saved flags keeps its saved numbers ({r2})");
        var converted = slotted.Convert(script, EMEVD.Game.Sekiro, slotted.MapEventId);
        Expect(converted.Events[0].Instructions.All(i => BitConverter.ToUInt32(i.ArgData, 4) == first), "InitializeEvent starts the moved event");

        // An event a map keeps but numbers in another ported map's range (Kiln's 14005829, the Soul of Cinder fight's fog
        // wall and entry, numbered in Cemetery of Ash's) is named as its start line names it, so it runs.
        var kiln = MapId.Parse("m41_00_00_00");
        var kilnPort = new EventPort(Emedf.Parse(Ds3Defs), Emedf.Parse(ErDefs), [(kiln, MapId.Parse("m38_15_00_00")), (Ds3Id, ErId)], new FlagMap());
        var foreign = (uint)(Ds3Id.Ds3FlagBase + 5829);
        var kilnScript = new EMEVD(EMEVD.Game.DarkSouls3);
        var kilnStart = new EMEVD.Event(0);
        kilnStart.Instructions.Add(RunEvents.Make(2000, 0, 0, foreign, 0u));
        kilnScript.Events.Add(kilnStart);
        var fight = new EMEVD.Event(foreign);
        fight.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)(kiln.Ds3FlagBase + 5810), 0u));
        kilnScript.Events.Add(fight);
        kilnScript.Events.Add(new EMEVD.Event(kiln.Ds3FlagBase + 5810));
        kilnPort.Learn(kilnScript);
        var kilnConverted = kilnPort.Convert(kilnScript, EMEVD.Game.Sekiro, kilnPort.MapEventId);
        var defined = kilnConverted.Events.Select(e => e.ID).ToHashSet();
        var started = kilnConverted.Events.SelectMany(e => e.Instructions).Where(i => i.Bank == 2000 && i.ID == 0).Select(i => (long)BitConverter.ToUInt32(i.ArgData, 4)).ToList();
        Expect(started.Count == 2 && started.All(defined.Contains) && defined.Contains(kilnPort.Move(foreign, EventPort.Kind.Event)) && !defined.Contains(foreign),
            $"an event numbered in another map's range is defined under the number its start line uses (started {string.Join(", ", started)}; defined {string.Join(", ", defined.Order())})");
    }

    // Made-up definitions in DarkScript3's format, shaped like the real ones where it matters.
    private const string Ds3Defs = """
    { "main_classes": [
      { "index": 3, "instrs": [
        { "name": "IF Event Flag", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Steam Disconnected", "index": 38, "args": [ { "name": "Result Condition Group", "type": 3 } ] },
        { "name": "IF Friendly Phantom Count Comparison", "index": 39, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Comparison State", "type": 0 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Target Count", "type": 5 } ] },
        { "name": "IF Owns DLC", "index": 21, "args": [ { "name": "Result Condition Group", "type": 3 }, { "name": "Owns DLC", "type": 0, "default": 1 } ] },
        { "name": "IF Player Is Not In Own World (Excludes Arena)", "index": 26, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Is Not In", "type": 0, "default": 1 } ] },
        { "name": "IF Action Button", "index": 5, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity Type", "type": 5 },
          { "name": "Target Entity ID", "type": 5 }, { "name": "Reaction Angle (deg)", "type": 6 },
          { "name": "Dummypoly ID", "type": 4 }, { "name": "Reaction Distance", "type": 6 },
          { "name": "Help Message ID", "type": 5 }, { "name": "Reaction Type", "type": 0 }, { "name": "Pad ID", "type": 5 } ] },
        { "name": "IF Batch Event Flags", "index": 1, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Starting Target Event Flag ID", "type": 2 },
          { "name": "Ending Target Event Flag ID", "type": 2 } ] },
      ] },
      { "index": 4, "instrs": [
        { "name": "IF Player Remaining Yoel Level Count", "index": 26, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Comparison Type", "type": 3 }, { "name": "Target Level Count", "type": 3 } ] },
        { "name": "IF Character Has SpEffect", "index": 5, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 5 }, { "name": "SpEffect ID", "type": 5 },
          { "name": "Should Have", "type": 0 }, { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6, "default": 1.0 } ] },
        { "name": "IF Character Damaged By", "index": 1, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 5 }, { "name": "Attacker Entity ID", "type": 5 } ] },
      ] },
      { "index": 1000, "instrs": [
        { "name": "WAIT For Network Approval", "index": 9, "args": [ { "name": "Timeout (s)", "type": 6, "default": 3.0 } ] },
        { "name": "GOTO IF Comparison", "index": 105, "args": [
          { "name": "Label", "type": 0 }, { "name": "Comparison Type", "type": 0 },
          { "name": "Left-hand Side", "type": 5 }, { "name": "Right-hand Side", "type": 5 } ] },
      ] },
      { "index": 1003, "instrs": [
        { "name": "GOTO IF Player Is Not In Own World (Excludes Arena)", "index": 12, "args": [
          { "name": "Label", "type": 0 }, { "name": "Is Not In", "type": 0, "default": 1 } ] },
        { "name": "END IF Player Is Not In Own World (Excludes Arena)", "index": 13, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Is Not In", "type": 0, "default": 1 } ] },
        { "name": "SKIP IF Number of Clients of Type", "index": 14, "args": [
          { "name": "Number Of Skipped Lines", "type": 0, "default": 1 }, { "name": "Client Type", "type": 0 },
          { "name": "Comparison Type", "type": 0 }, { "name": "Target Number of Clients", "type": 0 } ] },
        { "name": "GOTO IF Number of Clients of Type", "index": 15, "args": [
          { "name": "Label", "type": 0 }, { "name": "Client Type", "type": 0 },
          { "name": "Comparison Type", "type": 0 }, { "name": "Target Number of Clients", "type": 0 } ] },
        { "name": "END IF Number of Clients of Type", "index": 16, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Client Type", "type": 0 },
          { "name": "Comparison Type", "type": 0 }, { "name": "Target Number of Clients", "type": 0 } ] },
      ] },
      { "index": 2003, "instrs": [
        { "name": "Set Event Flag", "index": 2, "args": [ { "name": "Event Flag ID", "type": 2 }, { "name": "Flag State", "type": 0 } ] },
        { "name": "Warp Player", "index": 14, "args": [
          { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Initial Area ID", "type": 5 } ] },
        { "name": "Hellkite Breath Control", "index": 36, "args": [ { "name": "Entity ID", "type": 5 } ] },
        { "name": "Make Enemy Appear Event", "index": 54, "args": [ { "name": "Entity ID", "type": 5 } ] },
      ] },
      { "index": 2004, "instrs": [
        { "name": "Set SpEffect", "index": 8, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "SpEffect ID", "type": 5 } ] },
        { "name": "Set Character Remaining Yoel Levels", "index": 60, "args": [ { "name": "Level Count", "type": 0 } ] },
        { "name": "Rotate Character", "index": 14, "args": [
          { "name": "Entity ID", "type": 5 }, { "name": "Target Entity ID", "type": 5 }, { "name": "Animation ID", "type": 5 },
          { "name": "Wait For Completion", "type": 0 } ] },
      ] },
      { "index": 2005, "instrs": [
        { "name": "(De)activate Object", "index": 3, "args": [ { "name": "Object Entity ID", "type": 5 }, { "name": "State", "type": 3 } ] },
        { "name": "Destroy Object", "index": 19, "args": [ { "name": "Entity ID", "type": 5 } ] },
      ] },
      { "index": 2011, "instrs": [
        { "name": "Activate Hit and Create Navimesh", "index": 4, "args": [ { "name": "Hit Entity ID", "type": 5 }, { "name": "State", "type": 0 } ] },
      ] },
      { "index": 5, "instrs": [
        { "name": "IF Object Backread -- UNKNOWN 5[11]", "index": 11, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 5 }, { "name": "Is Backread", "type": 0, "default": 1 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Objects", "type": 6, "default": 1 } ] },
      ] },
    ] }
    """;

    private const string ErDefs = """
    { "main_classes": [
      { "index": 3, "instrs": [
        // a comment, as in DarkScript3's files
        { "name": "IF Event Flag", "index": 0, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Batch Event Flags", "index": 1, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Desired Flag State", "type": 0 },
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Starting Target Event Flag ID", "type": 2 },
          { "name": "Ending Target Event Flag ID", "type": 2 } ] },
        { "name": "IF Damage Type", "index": 23, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 },
          { "name": "Attacker Entity ID", "type": 2 }, { "name": "Damage Type", "type": 0 } ] },
        { "name": "IF Event Value", "index": 12, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Base Event Flag ID", "type": 2 }, { "name": "Number of Used Flag Bits", "type": 0 },
          { "name": "Comparison Type", "type": 0 }, { "name": "Threshold Value", "type": 2 } ] },
        { "name": "IF Game Cycle", "index": 17, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Comparison Type", "type": 0 },
          { "name": "Completed Game Cycles Threshold", "type": 0 } ] },
        { "name": "IF Player Is In World Type", "index": 26, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "World Type", "type": 0, "default": 1 } ] },
        { "name": "IF Action Button in Area", "index": 24, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Action Button Parameter ID", "type": 5, "default": -1 },
          { "name": "Target Entity ID", "type": 2 } ] },
      ] },
      { "index": 4, "instrs": [
        { "name": "IF Character Has SpEffect", "index": 5, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 5 }, { "name": "SpEffect ID", "type": 5 },
          { "name": "Should Have", "type": 0 }, { "name": "Comparison Type", "type": 3 }, { "name": "Number of Target Characters", "type": 6, "default": 1.0 } ] },
      ] },
      { "index": 1000, "instrs": [
        { "name": "SKIP Unconditionally", "index": 3, "args": [ { "name": "Number Of Skipped Lines", "type": 0, "default": 1 } ] },
        { "name": "END Unconditionally", "index": 4, "args": [ { "name": "Execution End Type", "type": 0 } ] },
        { "name": "GOTO Unconditionally", "index": 103, "args": [ { "name": "Label", "type": 0 } ] },
        { "name": "GOTO IF Comparison", "index": 105, "args": [
          { "name": "Label", "type": 0 }, { "name": "Comparison Type", "type": 0 },
          { "name": "Left-hand Side", "type": 5 }, { "name": "Right-hand Side", "type": 5 } ] },
      ] },
      { "index": 1003, "instrs": [
        { "name": "SKIP IF Number of Co-op Clients", "index": 9, "args": [
          { "name": "Number Of Skipped Lines", "type": 0, "default": 1 }, { "name": "Comparison Type", "type": 0 },
          { "name": "Target Number of Clients", "type": 0 } ] },
        { "name": "END IF Number of Co-op Clients", "index": 10, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "Comparison Type", "type": 0 }, { "name": "Target Number of Clients", "type": 0 } ] },
        { "name": "GOTO IF Player Is In World Type", "index": 13, "args": [
          { "name": "Label", "type": 0 }, { "name": "World Type", "type": 0, "default": 1 } ] },
        { "name": "END IF Player Is In World Type", "index": 14, "args": [
          { "name": "Execution End Type", "type": 0 }, { "name": "World Type", "type": 0, "default": 1 } ] },
        { "name": "GOTO IF Number of Co-op Clients", "index": 109, "args": [
          { "name": "Label", "type": 0 }, { "name": "Comparison Type", "type": 0 }, { "name": "Target Number of Clients", "type": 0 } ] },
        { "name": "SKIP IF Map Has Permission To Update", "index": 203, "args": [
          { "name": "Number Of Skipped Lines", "type": 0, "default": 1 }, { "name": "Has Permission", "type": 0, "default": 1 },
          { "name": "Unknown", "type": 0 }, { "name": "Area ID", "type": 3, "default": -1 }, { "name": "Block ID", "type": 3, "default": -1 },
          { "name": "Region ID", "type": 3, "default": -1 }, { "name": "Index ID", "type": 3, "default": -1 } ] },
        { "name": "GOTO IF Map Has Permission To Update", "index": 204, "args": [
          { "name": "Label", "type": 0 }, { "name": "Has Permission", "type": 0, "default": 1 },
          { "name": "Unknown", "type": 0 }, { "name": "Area ID", "type": 3, "default": -1 }, { "name": "Block ID", "type": 3, "default": -1 },
          { "name": "Region ID", "type": 3, "default": -1 }, { "name": "Index ID", "type": 3, "default": -1 } ] },
      ] },
      { "index": 2003, "instrs": [
        { "name": "Set Event Flag", "index": 66, "args": [
          { "name": "Target Event Flag Type", "type": 0 }, { "name": "Target Event Flag ID", "type": 2 },
          { "name": "Desired Flag State", "type": 0 } ] },
        { "name": "Warp Player", "index": 14, "args": [
          { "name": "Area ID", "type": 0 }, { "name": "Block ID", "type": 0 }, { "name": "Region ID", "type": 0 },
          { "name": "Index ID", "type": 0 }, { "name": "Initial Area Entity ID", "type": 2 },
          { "name": "Subarea Name Popup Message ID", "type": 5, "default": -1 } ] },
        { "name": "Event Value Operation", "index": 41, "args": [
          { "name": "Base Event Flag ID", "type": 2 }, { "name": "Number of Used Flag Bits", "type": 2 }, { "name": "Operand", "type": 5 },
          { "name": "Base Event Flag ID (Operand)", "type": 2 }, { "name": "Number of Used Event Flag Bits (Operand)", "type": 2 },
          { "name": "Calculation Type", "type": 3 } ] },
        { "name": "Invoke Enemy Generator", "index": 54, "args": [ { "name": "Generator Entity ID", "type": 2 } ] },
      ] },
      { "index": 2004, "instrs": [
        { "name": "Set SpEffect", "index": 8, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "SpEffect ID", "type": 5 } ] },
        { "name": "Rotate Character", "index": 14, "args": [
          { "name": "Entity ID", "type": 5 }, { "name": "Target Entity ID", "type": 5 }, { "name": "Animation ID", "type": 5 },
          { "name": "Wait For Completion", "type": 0 } ] },
      ] },
      { "index": 2005, "instrs": [
        { "name": "Change Asset Enable State", "index": 3, "args": [
          { "name": "State", "type": 3, "default": 1 }, { "name": "Target Asset Entity ID", "type": 5 } ] },
        { "name": "Request Asset Destruction", "index": 1, "args": [ { "name": "Entity ID", "type": 2 }, { "name": "Slot Number", "type": 3 } ] },
      ] },
      { "index": 2011, "instrs": [
        { "name": "Activate Hit", "index": 1, "args": [ { "name": "Hit Entity ID", "type": 2 }, { "name": "State", "type": 0 } ] },
      ] },
      { "index": 5, "instrs": [
        { "name": "IF Asset Ratio Backread", "index": 11, "args": [
          { "name": "Result Condition Group", "type": 3 }, { "name": "Target Entity ID", "type": 2 }, { "name": "Is Backread", "type": 0, "default": 1 },
          { "name": "Comparison Type", "type": 3 }, { "name": "Target Ratio", "type": 6, "default": 1 } ] },
      ] },
    ] }
    """;

    private static readonly MapId Ds3High = MapId.Parse("m30_00_00_00"), ErHigh = MapId.Parse("m45_01_00_00");

    private static EventPort NewEventPort(FlagMap? flags = null) =>
        new(Emedf.Parse(Ds3Defs), Emedf.Parse(ErDefs), [(Ds3Id, ErId), (Ds3High, ErHigh)], flags ?? new FlagMap());

    private static EMEVD.Instruction Ins(int bank, int id, params object[] args) => RunEvents.Make(bank, id, args);

    private static long Arg(EMEVD.Instruction ins, string name, Emedf defs)
    {
        var def = defs.Get(ins.Bank, ins.ID) ?? throw new Exception($"no definition for {ins.Bank}[{ins.ID}]");
        return Emedf.Read(ins.ArgData, def.Args.First(a => a.Name == name));
    }

    private static EMEVD OneEvent(long id, params EMEVD.Instruction[] instructions)
    {
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.AddRange(instructions);
        script.Events.Add(e);
        return script;
    }

    private static Func<long, long> MoveToSlot => id => id is 0 or 50 || !Ds3Id.OwnsDs3Id(id) ? id : Ds3Id.MoveEntity((int)id, ErId);

    private static void EventArgMatching()
    {
        var er = Emedf.Parse(ErDefs);
        var ds3 = OneEvent(14000109,
            Ins(2005, 3, 4000100, (sbyte)0),        // (De)activate Object -> Change Asset Enable State, arguments swapped
            Ins(2003, 2, 14000500u, (byte)1));      // Set Event Flag: flag type stays 0, state goes to Desired Flag State
        var port = NewEventPort();
        var result = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        var ins = result.Events[0].Instructions;
        Expect(ins[0].Bank == 2005 && ins[0].ID == 3, $"(De)activate Object became {ins[0].Bank}[{ins[0].ID}]");
        Expect(Arg(ins[0], "State", er) == 0, "Change Asset Enable State lost the DS3 state");
        Expect(Arg(ins[0], "Target Asset Entity ID", er) == 45000100, $"asset entity {Arg(ins[0], "Target Asset Entity ID", er)}, expected 45000100");
        Expect(ins[1].Bank == 2003 && ins[1].ID == 66, $"Set Event Flag became {ins[1].Bank}[{ins[1].ID}]");
        Expect(Arg(ins[1], "Target Event Flag Type", er) == 0, "Set Event Flag's flag type took the DS3 flag state");
        Expect(Arg(ins[1], "Desired Flag State", er) == 1, "Set Event Flag lost the DS3 flag state");
        Expect(result.Events[0].ID == 45000109, $"event ID {result.Events[0].ID}, expected 45000109");
        result.Write(); // writes in Elden Ring's format
    }

    private static void EventSameInstructionRenames()
    {
        var er = Emedf.Parse(ErDefs);
        var ds3 = OneEvent(14000102,
            Ins(5, 11, (sbyte)0, 4000100, (byte)1, (sbyte)0, 1f),  // IF Object Backread 5[11] -> IF Asset Ratio Backread
            Ins(2003, 54, 4000200),                                 // Make Enemy Appear Event -> Invoke Enemy Generator
            Ins(2011, 4, 4000300, (byte)0),                         // Activate Hit and Create Navimesh -> Activate Hit
            Ins(2005, 19, 4000400));                                // Destroy Object -> Request Asset Destruction, slot 1
        var port = NewEventPort();
        var result = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(result.Events.Count == 1 && port.Stats.EventsDropped == 0 && port.Stats.NoOps == 0, $"report: {port.Stats}");
        var ins = result.Events[0].Instructions;
        Expect(ins[0].Bank == 5 && ins[0].ID == 11 && Arg(ins[0], "Target Entity ID", er) == 45000100 && Arg(ins[0], "Is Backread", er) == 1
               && BitConverter.ToSingle(ins[0].ArgData, 12) == 1f, "the backread wait lost its asset, state or count");
        Expect(ins[1].Bank == 2003 && ins[1].ID == 54 && Arg(ins[1], "Generator Entity ID", er) == 45000200, $"generator line became {ins[1].Bank}[{ins[1].ID}]");
        Expect(ins[2].Bank == 2011 && ins[2].ID == 1 && Arg(ins[2], "Hit Entity ID", er) == 45000300 && Arg(ins[2], "State", er) == 0,
            $"collision switch became {ins[2].Bank}[{ins[2].ID}]");
        // 1.0.863: the Dreg Heap's ledge and stained glass never broke under the player (no fall into the church).
        Expect(ins[3].Bank == 2005 && ins[3].ID == 1 && Arg(ins[3], "Entity ID", er) == 45000400 && Arg(ins[3], "Slot Number", er) == 1,
            $"breaking an object became {ins[3].Bank}[{ins[3].ID}]");
    }

    private static void EventIdMoves()
    {
        var er = Emedf.Parse(ErDefs);
        var flags = new FlagMap();
        var ds3 = OneEvent(14000101,
            Ins(2003, 2, 14000500u, (byte)1),       // this map's flag
            Ins(2003, 2, 13000800u, (byte)1),       // High Wall's flag: moves to its slot
            Ins(2003, 2, 50000u, (byte)1),          // a global flag: gets an Elden Ring flag of its own
            Ins(2003, 14, (byte)30, (byte)0, 3000990), // warp to High Wall -> its slot
            Ins(2003, 14, (byte)35, (byte)0, 3500990)); // warp to a map with no slot: left out
        var result = NewEventPort(flags).Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        var ins = result.Events[0].Instructions;
        Expect(Arg(ins[0], "Target Event Flag ID", er) == 45000500, $"map flag became {Arg(ins[0], "Target Event Flag ID", er)}");
        Expect(Arg(ins[1], "Target Event Flag ID", er) == 45010800, $"other map's flag became {Arg(ins[1], "Target Event Flag ID", er)}");
        Expect(Arg(ins[2], "Target Event Flag ID", er) == FlagMap.FlagSlot(0), $"global flag became {Arg(ins[2], "Target Event Flag ID", er)}");
        Expect(flags.Flags.GetValueOrDefault(50000) == FlagMap.FlagSlot(0), "the global flag wasn't recorded in the flag table");
        Expect(ins[3].Bank == 2003 && ins[3].ID == 14, "the warp didn't convert");
        Expect(Arg(ins[3], "Area ID", er) == 45 && Arg(ins[3], "Block ID", er) == 1, "the warp doesn't go to High Wall's slot");
        Expect(Arg(ins[3], "Initial Area Entity ID", er) == 45010990, $"warp point {Arg(ins[3], "Initial Area Entity ID", er)}, expected 45010990");
        Expect(Arg(ins[3], "Subarea Name Popup Message ID", er) == -1, "Elden Ring-only argument lost its default");
        Expect(EventPort.IsNoOp(ins[4]), "a warp to an unported map should be a no-op");
    }

    private static void EventDrops()
    {
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        constructor.Instructions.Add(Ins(2000, 0, 0, 14000300u, 0));
        constructor.Instructions.Add(Ins(2000, 0, 0, 14000301u, 0));
        ds3.Events.Add(constructor);
        var unknownCommand = new EMEVD.Event(14000300, EMEVD.Event.RestBehaviorType.Default);
        unknownCommand.Instructions.Add(Ins(2003, 36, 4000100));        // no Elden Ring form: a no-op
        unknownCommand.Instructions.Add(Ins(2003, 2, 14000500u, (byte)1));
        ds3.Events.Add(unknownCommand);
        var unknownCondition = new EMEVD.Event(14000301, EMEVD.Event.RestBehaviorType.Default);
        unknownCondition.Instructions.Add(Ins(3, 38, (sbyte)0));        // a condition with no Elden Ring form
        ds3.Events.Add(unknownCondition);

        var port = NewEventPort();
        var result = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(result.Events.Select(e => e.ID).SequenceEqual(new long[] { 0, 45000300 }), $"events {string.Join(",", result.Events.Select(e => e.ID))}");
        var c = result.Events[0].Instructions;
        Expect(c[0].Bank == 2000 && BitConverter.ToUInt32(c[0].ArgData, 4) == 45000300, "the kept event's start lost its new ID");
        Expect(EventPort.IsNoOp(c[1]), "the dropped event is still started");
        var kept = result.Events[1].Instructions;
        Expect(kept.Count == 2 && EventPort.IsNoOp(kept[0]) && kept[1].Bank == 2003, "the unknown command isn't a no-op on the same line");
        Expect(port.Stats.EventsDropped == 1 && port.Stats.NoOps == 1, $"report: {port.Stats}");
    }

    private static void EventSpEffects()
    {
        var er = Emedf.Parse(ErDefs);
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        constructor.Instructions.Add(Ins(2000, 0, 0, 14000210u, 4000310, 10641));   // the effect passed in
        constructor.Instructions.Add(Ins(2004, 8, 4000300, 10640));                // written: has a ported row
        constructor.Instructions.Add(Ins(2004, 8, 10000, 4800));                   // written: no ported row
        ds3.Events.Add(constructor);
        var e = new EMEVD.Event(14000210, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(Ins(2004, 8, 0, 0));
        e.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        e.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 4));
        ds3.Events.Add(e);

        var rows = new HashSet<long> { Enemies.ChrEffects.SpEffectId(10640), Enemies.ChrEffects.SpEffectId(10641) };
        var port = new EventPort(Emedf.Parse(Ds3Defs), er, [(Ds3Id, ErId)], new FlagMap())
        {
            SpEffects = id => Enemies.ChrEffects.SpEffectId((int)id) is > 0 and var n && rows.Contains(n) ? n : null,
        };
        port.Learn(ds3);
        var wanted = port.ScriptSpEffects([ds3]);
        Expect(wanted.SetEquals([10640, 10641, 4800]), $"script SpEffects read as {string.Join(" ", wanted)}, expected 4800 10640 10641");
        var result = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        var ins = result.Events[0].Instructions;
        Expect(BitConverter.ToInt32(ins[0].ArgData, 12) == 700_010_641, $"SpEffect passed in became {BitConverter.ToInt32(ins[0].ArgData, 12)}");
        Expect(BitConverter.ToInt32(ins[0].ArgData, 8) == 45000310, "the entity passed in still moves");
        Expect(Arg(ins[1], "SpEffect ID", er) == 700_010_640 && Arg(ins[1], "Entity ID", er) == 45000300,
            $"Set SpEffect wrote {Arg(ins[1], "SpEffect ID", er)} on {Arg(ins[1], "Entity ID", er)}");
        Expect(Arg(ins[2], "SpEffect ID", er) == 4800, "an effect with no ported row keeps its DS3 ID");
        Expect(port.Stats.SpEffectsMoved == 2 && port.Stats.SpEffectsKept == 1 && port.Stats.ToString().Contains("SpEffects: 2 to ported rows, 1 kept (4800)"),
            $"report: {port.Stats}");
        var ps = result.Events[1].Parameters;
        Expect(ps.Count == 2, "the event's SpEffect parameter was lost");
        // No regulation: every ID stays.
        var plain = NewEventPort();
        Expect(plain.Move(10640, EventPort.Kind.SpEffect) == 10640, "without a regulation SpEffect IDs stay");
    }

    private static void EventParameters()
    {
        var er = Emedf.Parse(ErDefs);
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        constructor.Instructions.Add(Ins(2000, 0, 0, 14000200u, 4000300, 14000600u));
        ds3.Events.Add(constructor);
        var e = new EMEVD.Event(14000200, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(Ins(2005, 3, 0, (sbyte)1));   // entity from parameter X0_4
        e.Instructions.Add(Ins(2003, 2, 0u, (byte)1));   // flag from parameter X4_4
        e.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        e.Parameters.Add(new EMEVD.Parameter(1, 0, 4, 4));
        ds3.Events.Add(e);

        var port = NewEventPort();
        port.Learn(ds3);
        var result = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        var init = result.Events[0].Instructions[0];
        Expect(BitConverter.ToUInt32(init.ArgData, 4) == 45000200, "the started event's ID didn't move");
        Expect(BitConverter.ToInt32(init.ArgData, 8) == 45000300, $"entity passed in became {BitConverter.ToInt32(init.ArgData, 8)}");
        Expect(BitConverter.ToInt32(init.ArgData, 12) == 45000600, $"flag passed in became {BitConverter.ToInt32(init.ArgData, 12)}");
        var ps = result.Events[1].Parameters;
        var assetArg = er.Get(2005, 3)!.Args.First(a => a.Name == "Target Asset Entity ID");
        Expect(ps.Count == 2 && ps[0].TargetStartByte == assetArg.Offset, $"entity parameter targets byte {ps.FirstOrDefault()?.TargetStartByte}, expected {assetArg.Offset}");
        var flagArg = er.Get(2003, 66)!.Args.First(a => a.Name == "Target Event Flag ID");
        Expect(ps[1].TargetStartByte == flagArg.Offset && ps[1].SourceStartByte == 4, "flag parameter didn't follow its argument");
    }

    /// <summary>
    /// DS3's 20005800 (every boss fight's entry) first asks "X24 == 0?" (1000[105], a comparison: no kind) and only
    /// then reads X24 as the first-encounter flag. Up to 1.0.640 the first use decided, so the flag was passed on in
    /// DS3's numbering (Darkeater Midir's 15105851) and the entry flag the boss music waits for never turned on.
    /// </summary>
    private static void EventParameterComparedFirst()
    {
        var ds3Defs = Emedf.Parse(Ds3Defs);
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        constructor.Instructions.Add(Ins(2000, 0, 0, 14000200u, 14000801u));
        ds3.Events.Add(constructor);
        var e = new EMEVD.Event(14000200, EMEVD.Event.RestBehaviorType.Default);
        var compare = ds3Defs.Get(1000, 105)!;
        e.Instructions.Add(new EMEVD.Instruction(1000, 105, Emedf.Defaults(compare)));
        e.Parameters.Add(new EMEVD.Parameter(0, compare.Args.First(a => a.Name == "Left-hand Side").Offset, 0, 4));
        e.Instructions.Add(Ins(3, 0, (sbyte)0, (byte)1, (byte)0, 0u)); // IF Event Flag X0 on
        e.Parameters.Add(new EMEVD.Parameter(1, ds3Defs.Get(3, 0)!.Args.First(a => a.Name == "Target Event Flag ID").Offset, 0, 4));
        ds3.Events.Add(e);

        var port = NewEventPort();
        port.Learn(ds3);
        var init = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions[0];
        Expect(BitConverter.ToInt32(init.ArgData, 8) == 45000801, $"flag passed in became {BitConverter.ToInt32(init.ArgData, 8)}, not the moved 45000801");
    }

    private static void EventCommon()
    {
        var ds3Defs = Emedf.Parse(Ds3Defs);
        var erDefs = Emedf.Parse(ErDefs);
        var flags = new FlagMap();
        var mapScript = OneEvent(0, Ins(2000, 6, 20005000u, 4000400));
        var common = new EMEVD(EMEVD.Game.DarkSouls3);
        var c1 = new EMEVD.Event(20005000, EMEVD.Event.RestBehaviorType.Default);
        c1.Instructions.Add(Ins(2005, 3, 0, (sbyte)1));
        c1.Instructions.Add(Ins(2000, 6, 20005001u, 0));
        c1.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        common.Events.Add(c1);
        var c2 = new EMEVD.Event(20005001, EMEVD.Event.RestBehaviorType.Default);
        c2.Instructions.Add(Ins(3, 38, (sbyte)0)); // can't convert: dropped, and what starts it disabled
        common.Events.Add(c2);
        common.Events.Add(new EMEVD.Event(20009999, EMEVD.Event.RestBehaviorType.Default)); // never started: not ported

        var erCommon = new EMEVD(EMEVD.Game.Sekiro);
        erCommon.Events.Add(new EMEVD.Event(90005000, EMEVD.Event.RestBehaviorType.Default));
        erCommon.Events.Add(new EMEVD.Event(FlagMap.EventSlot(5), EMEVD.Event.RestBehaviorType.Default)); // from an earlier run
        var template = new EMEVD(EMEVD.Game.Sekiro) { LinkedFileOffsets = [0], StringData = [1, 2, 3, 4] };
        var slot = MapSlots.All.First(s => s.Ds3 == Ds3Id && !s.Probe);

        var result = MapEvents.Convert(ds3Defs, erDefs, flags, [slot], new Dictionary<MapId, EMEVD> { [Ds3Id] = mapScript },
            common, _ => template, erCommon);
        var script = result.Scripts[ErId];
        Expect(script.LinkedFileOffsets.Count == 1 && script.StringData.Length == 4, "the slot script lost its link to common_func");
        Expect(script.Events.Any(e => e.ID == 50), "event 50 is missing");
        var start = script.Events.First(e => e.ID == 0).Instructions[0];
        var id1 = flags.Events[20005000];
        Expect(start.Bank == 2000 && start.ID == 6 && BitConverter.ToInt32(start.ArgData, 0) == 0, "InitializeCommonEvent has no slot argument");
        Expect(BitConverter.ToUInt32(start.ArgData, 4) == id1 && FlagMap.IsEventSlot(id1), $"common event started as {BitConverter.ToUInt32(start.ArgData, 4)}");
        Expect(BitConverter.ToInt32(start.ArgData, 8) == 45000400, "the entity passed to the common event didn't move");
        var ids = result.CommonFunc.Events.Select(e => e.ID).ToList();
        Expect(ids.Contains(90005000), "Elden Ring's own common event was lost");
        Expect(!ids.Contains(FlagMap.EventSlot(5)), "an earlier run's ported event was kept");
        Expect(ids.Contains(id1) && !ids.Contains(flags.Events.GetValueOrDefault(20005001)), "common events: wrong ones ported");
        Expect(!flags.Events.ContainsKey(20009999), "a common event nothing starts was ported");
        var ported = result.CommonFunc.Events.First(e => e.ID == id1);
        Expect(EventPort.IsNoOp(ported.Instructions[1]), "the start of the dropped common event wasn't disabled");
        var assetArg = erDefs.Get(2005, 3)!.Args.First(a => a.Name == "Target Asset Entity ID");
        Expect(ported.Parameters.Count == 1 && ported.Parameters[0].TargetStartByte == assetArg.Offset, "the common event's parameter didn't follow its argument");
        result.CommonFunc.Write();
    }

    private static void EventFlagTable()
    {
        var flags = new FlagMap();
        var ds3 = OneEvent(14000102, Ins(3, 1, (sbyte)0, (byte)1, (byte)0, 60000u, 60009u));
        var port = NewEventPort(flags);
        port.Learn(ds3);
        port.PlaceRanges();
        flags.Flag(70000);
        var start = flags.Flags[60000];
        Expect(Enumerable.Range(0, 10).All(i => flags.Flags[60000 + i] == start + i), "the batch flag range isn't consecutive");
        var result = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        var er = Emedf.Parse(ErDefs);
        var ins = result.Events[0].Instructions[0];
        Expect(Arg(ins, "Ending Target Event Flag ID", er) - Arg(ins, "Starting Target Event Flag ID", er) == 9, "the converted range lost its length");
        flags.Event(20005000);

        var path = Path.Combine(Path.GetTempPath(), $"darksign-flags-{Guid.NewGuid():N}.tsv");
        try
        {
            flags.Save(path);
            var back = FlagMap.Load(path);
            Expect(back.Flags.Count == flags.Flags.Count && back.Flags.All(f => flags.Flags[f.Key] == f.Value), "flags don't read back the same");
            Expect(back.Events.GetValueOrDefault(20005000) == flags.Events[20005000], "events don't read back the same");
            Expect(back.Flag(80000) != back.Flags[70000] && back.Flags.Values.Distinct().Count() == back.Flags.Count, "a new flag reused a saved number");
            Expect(back.Event(20005001) != back.Events[20005000], "a new event reused a saved number");
            // A build with no table of its own starts from the seed: asked in another order, with flags the seed
            // doesn't know first, every seeded flag keeps its number (a save's bits keep their meaning).
            var missing = path + ".none";
            var seedWas = FlagMap.SeedPath;
            try
            {
                FlagMap.SeedPath = path;
                var seeded = FlagMap.Load(missing);
                long fresh = seeded.Flag(90001);
                Expect(seeded.Seeded == flags.Flags.Count + flags.Events.Count, "the seed table wasn't read");
                Expect(seeded.Range(90010, 90019) > 0 && seeded.Flag(70000) == flags.Flags[70000]
                       && Enumerable.Range(0, 10).All(i => seeded.Flag(60000 + i) == flags.Flags[60000 + i]), "a seeded flag changed its number");
                Expect(!flags.Flags.Values.Contains(fresh) && seeded.Flags.Values.Distinct().Count() == seeded.Flags.Count, "a new flag took a seeded number");
                Expect(seeded.Event(20005000) == flags.Events[20005000], "a seeded event changed its number");
                FlagMap.SeedPath = missing;
                Expect(FlagMap.Load(missing).Flags.Count == 0, "no seed and no table should start empty");
            }
            finally
            {
                FlagMap.SeedPath = seedWas;
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void EventFlagRangesJoined()
    {
        var er = Emedf.Parse(ErDefs);
        // DS3's common_func 20005491 checks 1460-1461 and 1475-1477; the Cathedral's NPC event then checks 1475-1479.
        // Placed one script at a time, 1478-1479 went a block away and 1.0.630 set a million flags in one line.
        var common = OneEvent(20005491, Ins(3, 1, (sbyte)0, (byte)1, (byte)0, 1460u, 1461u), Ins(3, 1, (sbyte)0, (byte)1, (byte)0, 1475u, 1477u));
        var painted = MapId.Parse("m45_00_00_00");
        var slot = MapId.Parse("m19_70_00_00"); // keeps no map flags: the map's own ranges go to the saved ranges
        long crowd = painted.Ds3FlagBase + 4810;
        var map = new EMEVD(EMEVD.Game.DarkSouls3);
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        constructor.Instructions.Add(Ins(2000, 0, 0, (uint)(painted.Ds3FlagBase + 5812), (uint)crowd, (uint)(crowd + 32)));
        map.Events.Add(constructor);
        var npc = new EMEVD.Event(painted.Ds3FlagBase + 5700, EMEVD.Event.RestBehaviorType.Default);
        npc.Instructions.Add(Ins(3, 1, (sbyte)0, (byte)1, (byte)0, 1475u, 1479u));
        npc.Instructions.Add(Ins(3, 1, (sbyte)0, (byte)1, (byte)0, 1460u, 1474u));
        map.Events.Add(npc);
        var deacons = new EMEVD.Event(painted.Ds3FlagBase + 5812, EMEVD.Event.RestBehaviorType.Default);
        deacons.Instructions.Add(Ins(3, 1, (sbyte)0, (byte)1, (byte)0, 0u, 0u)); // start and end passed in
        deacons.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        deacons.Parameters.Add(new EMEVD.Parameter(0, 8, 4, 4));
        map.Events.Add(deacons);

        var flags = new FlagMap();
        var port = new EventPort(Emedf.Parse(Ds3Defs), er, [(painted, slot)], flags);
        port.Learn(common, common: true);
        port.Learn(map);
        port.Move(1476, EventPort.Kind.Flag); // the first move places every range
        bool Consecutive(long s, long e) => Enumerable.Range(0, (int)(e - s + 1)).All(i => flags.Flags.GetValueOrDefault(s + i) == flags.Flags.GetValueOrDefault(s) + i);
        Expect(Consecutive(1460, 1479), "1460-1479 (joined from 1460-1461, 1460-1474, 1475-1477, 1475-1479) isn't consecutive");
        Expect(Consecutive(crowd, crowd + 32) && flags.Flags.ContainsKey(crowd), "the range passed in (Deacons' crowd) isn't consecutive");
        var result = port.Convert(map, EMEVD.Game.Sekiro, id => id is 0 or 50 || !painted.OwnsDs3Id(id) ? id : port.Move(id, EventPort.Kind.Event));
        foreach (var ins in result.Events.SelectMany(e => e.Instructions).Where(i => i.Bank == 3 && i.ID == 1))
        {
            long span = Arg(ins, "Ending Target Event Flag ID", er) - Arg(ins, "Starting Target Event Flag ID", er);
            Expect(span is 4 or 14 or 0, $"a converted range spans {span}");
        }
        var init = result.Events[0].Instructions[0];
        Expect(BitConverter.ToUInt32(init.ArgData, 12) - BitConverter.ToUInt32(init.ArgData, 8) == 32, "the range passed in lost its length");
        Expect(port.Stats.BrokenRanges == 0, $"{port.Stats.BrokenRanges} broken range lines");

        // A flag table from an older build with the range already split: the line is cut to its length, never a block wide.
        var split = new FlagMap();
        split.Flag(1475);
        split.Flag(1476);
        split.Flag(1477);
        for (int i = 0; i < FlagMap.PerTile; i++)
            split.Flag(900_000 + i); // fills the rest of the first block
        var old = new EventPort(Emedf.Parse(Ds3Defs), er, [], split);
        var only = OneEvent(13505700, Ins(3, 1, (sbyte)0, (byte)1, (byte)0, 1475u, 1479u));
        old.Learn(only);
        var cut = old.Convert(only, EMEVD.Game.Sekiro, id => id).Events[0].Instructions[0];
        long s0 = Arg(cut, "Starting Target Event Flag ID", er), e0 = Arg(cut, "Ending Target Event Flag ID", er);
        Expect(split.Flags[1479] - split.Flags[1475] >= FlagMap.PerTile, "the test table should split the range across blocks");
        Expect(e0 - s0 == 4 && old.Stats.BrokenRanges == 1, $"a split range became {s0}-{e0} ({old.Stats.BrokenRanges} broken)");
    }

    private static void EventActionButtons()
    {
        var er = Emedf.Parse(ErDefs);
        // A lever twice with the same prompt, and a door with another: two rows. The second lever's entity is a parameter.
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var e = new EMEVD.Event(14000400, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(Ins(3, 5, (sbyte)0, 1, 4001100, 60f, (short)100, 1.5f, 10010400, (byte)0, 0));
        e.Instructions.Add(Ins(3, 5, (sbyte)-1, 1, 0, 60f, (short)100, 1.5f, 10010400, (byte)0, 0));
        e.Instructions.Add(Ins(3, 5, (sbyte)1, 1, 4001200, 180f, (short)-1, 2f, 10010401, (byte)0, 0));
        e.Parameters.Add(new EMEVD.Parameter(1, 8, 0, 4)); // Target Entity ID is at byte 8 (after the s8 group and the s32 type)
        ds3.Events.Add(e);

        var taken = new HashSet<int> { ActionButtons.FirstRow };
        var buttons = new ActionButtons(taken.Contains);
        var port = new EventPort(Emedf.Parse(Ds3Defs), er, [(Ds3Id, ErId)], new FlagMap()) { Buttons = buttons };
        port.Learn(ds3);
        var result = port.Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(result.Events.Count == 1, "the event with action buttons was left out");
        var ins = result.Events[0].Instructions;
        Expect(ins.All(i => i.Bank == 3 && i.ID == 24), "not every action button became IF Action Button in Area");
        Expect(Arg(ins[0], "Target Entity ID", er) == 45001100, $"button entity {Arg(ins[0], "Target Entity ID", er)}, expected 45001100");
        Expect(Arg(ins[1], "Result Condition Group", er) == -1, "condition group lost");
        long row0 = Arg(ins[0], "Action Button Parameter ID", er), row1 = Arg(ins[1], "Action Button Parameter ID", er),
            row2 = Arg(ins[2], "Action Button Parameter ID", er);
        Expect(row0 == row1 && row0 != row2, "the same prompt should share one row and another prompt get its own");
        Expect(row0 == ActionButtons.FirstRow + 1, $"row {row0} doesn't skip an ID Elden Ring already uses");
        Expect(buttons.Rows.Count == 2 && buttons.Rows.Keys.Any(b => b.DummyPoly == 100 && b.Angle == 60 && b.Distance == 1.5f && b.HelpMessage == 10010400),
            "the prompt's shape wasn't read from the DS3 instruction");
        var p = result.Events[0].Parameters;
        var entityArg = er.Get(3, 24)!.Args[2];
        Expect(p.Count == 1 && p[0].InstructionIndex == 1 && p[0].TargetStartByte == entityArg.Offset, "the entity parameter didn't follow its argument");

        // Without rows to point at, the event is left out as before.
        var without = NewEventPort().Convert(ds3, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(without.Events.Count == 0, "action buttons converted with nowhere to put their rows");
    }

    private static void ConnectCollisions()
    {
        var ds3 = SyntheticDs3();
        ds3.Parts.ConnectCollisions.Add(new MSB3.Part.ConnectCollision
        {
            Name = "h000100_0001", ModelName = "h000100", CollisionName = "h000100_0000",
        });
        ds3.Parts.ConnectCollisions[0].MapID[0] = 30; // High Wall: ported to m45_01
        var unported = new MSB3.Part.ConnectCollision { Name = "h000100_0002", ModelName = "h000100", CollisionName = "h000100_0000" };
        unported.MapID[0] = 35;
        ds3.Parts.ConnectCollisions.Add(unported);
        var template = new MSBE.Part.ConnectCollision { Name = "h000000_0000", ModelName = "h000000", CollisionName = "x" };

        var result = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId, [(Ds3Id, ErId), (Ds3High, ErHigh)], template);
        var connects = result.Msb.Parts.ConnectCollisions;
        Expect(connects.Count == 1, $"{connects.Count} connect collisions, expected 1");
        Expect(connects[0].MapID.SequenceEqual(new byte[] { 45, 1, 0, 0 }), $"connect collision points at {string.Join(",", connects[0].MapID)}");
        Expect(connects[0].CollisionName == "h000100_0000", "connect collision lost its collision");
        var bytes = result.Msb.Write();
        var back = MSBE.Read(bytes);
        Expect(back.Parts.ConnectCollisions.Count == 1 && back.Parts.ConnectCollisions[0].CollisionName == "h000100_0000", "connect collision doesn't read back");

        var none = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        Expect(none.Msb.Parts.ConnectCollisions.Count == 0, "connect collisions ported without knowing the slots");
    }

    private static void EventOnlineChecks()
    {
        var er = Emedf.Parse(ErDefs);
        var script = OneEvent(14000800,
            Ins(3, 26, (sbyte)1, (byte)0),                     // IF in own world (Is Not In = 0)
            Ins(1003, 12, (byte)2, (byte)1),                   // GOTO 2 IF in another world
            Ins(1003, 13, (byte)0, (byte)1),                   // END IF in another world
            Ins(4, 1, (sbyte)2, 4000800, 10000),               // IF the boss is damaged by the player
            Ins(1003, 14, (byte)3, (byte)0, (byte)3, (byte)0), // SKIP 3 IF co-op clients > 0
            Ins(1003, 15, (byte)1, (byte)2, (byte)0, (byte)0), // GOTO 1 IF type 2 == 0: always, with none
            Ins(1003, 16, (byte)0, (byte)2, (byte)3, (byte)0), // END IF type 2 > 0: never
            Ins(1000, 9, 3f),                                  // WAIT For Network Approval
            Ins(1003, 14, (byte)1, (byte)1, (byte)0, (byte)0), // SKIP 1 IF hosts == 0 (Gundyr's sword pull, m40 14005811): never
            Ins(2003, 2, 14000802u, (byte)1),                  // the flag the fight waits on
            Ins(2003, 2, 14000500u, (byte)1));
        var result = NewEventPort().Convert(script, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(result.Events.Count == 1, "the event must survive: its online checks have single-player forms");
        var ins = result.Events[0].Instructions;
        Expect(ins.Count == 11, $"{ins.Count} instructions, want one per DS3 line");
        Expect(ins[0].Bank == 3 && ins[0].ID == 26 && Arg(ins[0], "World Type", er) == 0, "own world -> IF Player Is In World Type 0 (own world)");
        Expect(ins[1].Bank == 1003 && ins[1].ID == 13 && Arg(ins[1], "World Type", er) == 1 && Arg(ins[1], "Label", er) == 2, "GOTO IF in another world keeps its label and world type 1");
        Expect(ins[2].Bank == 1003 && ins[2].ID == 14 && Arg(ins[2], "World Type", er) == 1, "END IF in another world");
        Expect(ins[3].Bank == 3 && ins[3].ID == 23 && Arg(ins[3], "Target Entity ID", er) == ErId.EntityBase + 800
               && Arg(ins[3], "Attacker Entity ID", er) == 10000 && Arg(ins[3], "Damage Type", er) == 0,
            "Damaged By -> IF Damage Type (any type), the boss moved to the slot");
        Expect(ins[4].Bank == 1003 && ins[4].ID == 9 && Arg(ins[4], "Number Of Skipped Lines", er) == 3 && Arg(ins[4], "Comparison Type", er) == 3,
            "co-op client count -> SKIP IF Number of Co-op Clients");
        Expect(ins[5].Bank == 1000 && ins[5].ID == 103 && ins[5].ArgData[0] == 1, "GOTO IF no type-2 clients -> GOTO unconditionally (there are none)");
        Expect(IsNoOp(ins[6]), "END IF type-2 clients > 0 -> no-op (never true)");
        Expect(IsNoOp(ins[7]), "WAIT For Network Approval -> no-op");
        Expect(ins[8].Bank == 1003 && ins[8].ID == 203 && ins[8].ArgData.Length == 8 && ins[8].ArgData[0] == 1 && ins[8].ArgData.Skip(1).All(b => b == 0),
            $"SKIP IF no host -> SKIP IF Map Has Permission To Update(1, 0), as Elden Ring's own lever lift (90005500): the owner runs the flag set behind it, joined players don't (got {ins[8].Bank}[{ins[8].ID}])");
        Expect(ins[9].Bank == 2003, "the flag set behind the host check stays");
    }

    private static void EventPlayerPoses()
    {
        var er = Emedf.Parse(ErDefs);
        // DS3 common_func 20006005 (the level-up kneel), shortened: cancel when the player lacks 150, go on when the
        // player has 155; and 20006006's check of the Fire Keeper herself (her closing animation plays only while she
        // "has 150": asked for real, she never had it and stayed in her gesture, 1.0.913).
        var script = OneEvent(14005610,
            Ins(4, 5, (sbyte)2, 10000, 150, (byte)0, (sbyte)0, 1f),     // IF player lacks 150: never
            Ins(4, 5, (sbyte)-4, 10000, 155, (byte)1, (sbyte)0, 1f),    // IF player has 155: always
            Ins(4, 5, (sbyte)1, 4000700, 155, (byte)1, (sbyte)0, 1f),   // IF the Fire Keeper has 155: always
            Ins(4, 5, (sbyte)3, 10000, 4800, (byte)1, (sbyte)0, 1f));   // IF player has another effect: asked
        var port = new EventPort(Emedf.Parse(Ds3Defs), er, [(Ds3Id, ErId)], new FlagMap()) { PlayerPoses = new HashSet<long> { 150, 155 } };
        var ins = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions;
        Expect(ins.Count == 4 && port.PlayerPoseChecks == 3, $"{ins.Count} lines, {port.PlayerPoseChecks} pose checks answered");
        Expect(ins[0].Bank == 3 && ins[0].ID == 17 && Arg(ins[0], "Result Condition Group", er) == 2 && Arg(ins[0], "Comparison Type", er) == 3,
            "player lacks a pose effect -> never (cycles < 0), same condition group");
        Expect(ins[1].Bank == 3 && ins[1].ID == 17 && (sbyte)Arg(ins[1], "Result Condition Group", er) == -4 && Arg(ins[1], "Comparison Type", er) == 4,
            "player has a pose effect -> always (cycles >= 0), same condition group");
        Expect(ins[2].Bank == 3 && ins[2].ID == 17 && Arg(ins[2], "Result Condition Group", er) == 1 && Arg(ins[2], "Comparison Type", er) == 4,
            "the Fire Keeper has a pose effect -> always (her closing animation plays)");
        Expect(ins[3].Bank == 4 && ins[3].ID == 5, "the player's other effects are still asked");
        var plain = new EventPort(Emedf.Parse(Ds3Defs), er, [(Ds3Id, ErId)], new FlagMap());
        Expect(plain.Convert(script, EMEVD.Game.Sekiro, MoveToSlot).Events[0].Instructions.All(i => i.Bank == 4), "without the pose list nothing changes");

        // The stand-up's wait (20006005 line 36): "player has X28", with X28 passed in. m40 passes 155 (three kneels)
        // or -1 (two that skip the line); an event also passed a non-pose effect keeps its check.
        var common = new EMEVD();
        var kneel = new EMEVD.Event(20006005, EMEVD.Event.RestBehaviorType.Default);
        kneel.Instructions.Add(Ins(4, 5, (sbyte)-4, 10000, 0, (byte)1, (sbyte)0, 1f));
        kneel.Parameters.Add(new EMEVD.Parameter(0, 8, 28, 4));
        common.Events.Add(kneel);
        // 20006006 line 13: "X0 has 150" with the character passed in (the Fire Keeper, 4000700).
        var gesture = new EMEVD.Event(20006006, EMEVD.Event.RestBehaviorType.Default);
        gesture.Instructions.Add(Ins(4, 5, (sbyte)-2, 0, 150, (byte)1, (sbyte)0, 1f));
        gesture.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        common.Events.Add(gesture);
        // 20006006 as DS3 wrote it: she is turned to the player playing her gesture X12 first, then the event waits
        // for "she has 155" (gesture loop, talk over: closing animation) or "she has 150" (back in her talk pose: stop).
        // Once the event posed her she holds the gesture's 155 and not the talk pose's 150 (1.0.931: "has" to both
        // stopped the event before her closing animation every time).
        var posed = new EMEVD.Event(20006009, EMEVD.Event.RestBehaviorType.Default);
        posed.Instructions.Add(Ins(2004, 14, 0, 10000, 0, (byte)1));
        posed.Instructions.Add(Ins(4, 5, (sbyte)1, 0, 155, (byte)1, (sbyte)0, 1f));
        posed.Instructions.Add(Ins(4, 5, (sbyte)-2, 0, 150, (byte)1, (sbyte)0, 1f));
        posed.Instructions.Add(Ins(4, 5, (sbyte)-3, 10000, 150, (byte)1, (sbyte)0, 1f));
        posed.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        posed.Parameters.Add(new EMEVD.Parameter(0, 8, 12, 4));
        posed.Parameters.Add(new EMEVD.Parameter(1, 4, 0, 4));
        posed.Parameters.Add(new EMEVD.Parameter(2, 4, 0, 4));
        common.Events.Add(posed);
        var other = new EMEVD.Event(20006007, EMEVD.Event.RestBehaviorType.Default);
        other.Instructions.Add(Ins(4, 5, (sbyte)-4, 10000, 0, (byte)1, (sbyte)0, 1f));
        other.Parameters.Add(new EMEVD.Parameter(0, 8, 0, 4));
        common.Events.Add(other);
        var map = new EMEVD();
        var start = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        start.Instructions.Add(Ins(2000, 6, 20006005, 4000700, 74000135, 74000137, 0, 1.2f, 90250, 90260, 155));
        start.Instructions.Add(Ins(2000, 6, 20006005, 4000725, 74000383, 74000384, 0, 1f, 90280, 90291, -1));
        start.Instructions.Add(Ins(2000, 6, 20006006, 4000700, 74000136, 74000138, 20000, 20001, 1, 0));
        start.Instructions.Add(Ins(2000, 6, 20006007, 155));
        start.Instructions.Add(Ins(2000, 6, 20006007, 4800));
        map.Events.Add(start);
        var passed = new EventPort(Emedf.Parse(Ds3Defs), er, [(Ds3Id, ErId)], new FlagMap()) { PlayerPoses = new HashSet<long> { 150, 155 } };
        passed.Learn(common, common: true);
        passed.Learn(map);
        Expect(passed.PassedValues(20006005, 28).SetEquals([155, -1]), $"values passed at X28: {string.Join(", ", passed.PassedValues(20006005, 28))}");
        var converted = passed.Convert(common, EMEVD.Game.Sekiro, MoveToSlot).Events;
        Expect(converted.Count == 4, $"all four events survive ({converted.Count}: {string.Join("; ", converted.Select(e => $"{e.ID}: {string.Join(" ", e.Instructions.Select(i => $"{i.Bank}[{i.ID}]"))} p{e.Parameters.Count}"))})");
        var held = converted.Single(e => e.ID == 20006006).Instructions[0];
        Expect(held.Bank == 3 && held.ID == 17 && (sbyte)Arg(held, "Result Condition Group", er) == -2 && Arg(held, "Comparison Type", er) == 4,
            "a passed-in character's pose effect -> always, so the Fire Keeper's closing animation plays when the talk ends");
        Expect(converted.Single(e => e.ID == 20006006).Parameters.Count == 0, "the passed-in character isn't written into the answer");
        var gestured = converted.Single(e => e.ID == 20006009).Instructions;
        Expect(gestured.Count == 4 && gestured.Skip(1).All(i => i.Bank == 3 && i.ID == 17), $"the posed checks are answered ({string.Join(" ", gestured.Select(i => $"{i.Bank}[{i.ID}]"))})");
        Expect(Arg(gestured[1], "Comparison Type", er) == 4, "after her gesture she has the gesture loop's 155 -> always (closing animation plays)");
        Expect(Arg(gestured[2], "Comparison Type", er) == 3, "after her gesture she lacks the talk pose's 150 -> never (the event no longer stops first)");
        Expect(Arg(gestured[3], "Comparison Type", er) == 4, "the player's own 150 is still held (the level-up kneel isn't cancelled)");
        var stand = converted.Single(e => e.ID == 20006005);
        Expect(stand.Instructions[0].Bank == 3 && stand.Instructions[0].ID == 17 && Arg(stand.Instructions[0], "Comparison Type", er) == 4,
            "player has a passed-in pose effect (every caller passes 155 or -1) -> always, so the stand-up plays once the menu closes");
        Expect(stand.Parameters.Count == 0, "the fixed answer takes no passed-in value (it would be written into the answer's bytes)");
        Expect(converted.Count(e => e.Instructions.Any(i => i.Bank == 4 && i.ID == 5)) == 1, "an event also passed another effect still asks");
    }

    private static void EventYoelLevels()
    {
        var er = Emedf.Parse(ErDefs);
        // DS3 m40 14005740 line 18-19, shortened: Yoel dies (1062) once he has drawn out every level; the count is the mod's.
        var script = OneEvent(14005740,
            Ins(4, 26, (sbyte)3, (sbyte)5, (sbyte)0),     // IF remaining Yoel levels <= 0
            Ins(4, 26, (sbyte)-1, (sbyte)2, (sbyte)0));   // IF remaining > 0
        script.Events[0].Instructions.AddRange([
            Ins(4, 26, (sbyte)2, (sbyte)0, (sbyte)9),     // IF remaining == 9: never, for any count
            Ins(2004, 60, (byte)2)]);                     // three drawn already
        var port = new EventPort(Emedf.Parse(Ds3Defs), er, [(Ds3Id, ErId)], new FlagMap());
        var converted = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(converted.Events.Count == 1 && port.YoelLevelChecks == 3, $"the event survives ({converted.Events.Count} events, {port.YoelLevelChecks} checks converted)");
        var ins = converted.Events[0].Instructions;
        bool Value(EMEVD.Instruction i, sbyte group, int comparison, long threshold) =>
            i is { Bank: 3, ID: 12 } && Arg(i, "Result Condition Group", er) == group && Arg(i, "Base Event Flag ID", er) == EventPort.YoelDrawnFlag
            && Arg(i, "Number of Used Flag Bits", er) == EventPort.YoelDrawnBits && Arg(i, "Comparison Type", er) == comparison && Arg(i, "Threshold Value", er) == threshold;
        Expect(Value(ins[0], 3, 4, 5), "remaining <= 0 -> drawn >= 5, same group");
        Expect(Value(ins[1], -1, 3, 5), "remaining > 0 -> drawn < 5");
        Expect(ins[2] is { Bank: 3, ID: 17 } && Arg(ins[2], "Comparison Type", er) == 3 && Arg(ins[2], "Result Condition Group", er) == 2, "remaining == 9 -> never");
        Expect(ins[3] is { Bank: 2003, ID: 41 } && Arg(ins[3], "Base Event Flag ID", er) == EventPort.YoelDrawnFlag && Arg(ins[3], "Operand", er) == 3
               && Arg(ins[3], "Calculation Type", er) == 5, "set remaining 2 -> drawn = 3");
        // A condition that can't be answered (its count passed in) still drops its event, and the report names it.
        var dropping = OneEvent(14005999, Ins(4, 26, (sbyte)3, (sbyte)5, (sbyte)0));
        dropping.Events[0].Parameters.Add(new EMEVD.Parameter(0, 2, 0, 1));
        var plain = new EventPort(Emedf.Parse(Ds3Defs), Emedf.Parse(ErDefs), [(Ds3Id, ErId)], new FlagMap());
        plain.Convert(dropping, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(plain.Stats.DroppedEvents.ContainsKey(14005999) && plain.Stats.ToString().Contains("14005999"), $"the dropped event is named: {plain.Stats}");
    }

    private static void EventSoloConditions()
    {
        var er = Emedf.Parse(ErDefs);
        // DS3 m50 15005812 (Demon Prince's phase 2: the only event that turns the demons' immortality off) and m51
        // 15105812 (Halflight's start), shortened.
        var script = OneEvent(15005812,
            Ins(3, 39, (sbyte)11, (byte)1, (sbyte)4, 2),   // IF phantoms >= 2: never
            Ins(3, 39, (sbyte)2, (byte)1, (sbyte)0, 1),    // IF phantoms == 1: never
            Ins(3, 39, (sbyte)3, (byte)0, (sbyte)0, 1),    // IF NOT phantoms == 1: always
            Ins(3, 39, (sbyte)4, (byte)1, (sbyte)0, 0),    // IF phantoms == 0: always
            Ins(3, 21, (sbyte)5, (byte)1),                 // IF owns the DLC: always
            Ins(2004, 8, 5000801, 15150));
        var port = NewEventPort();
        var result = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(result.Events.Count == 1, "the event must survive: its phantom count has a single-player answer");
        var ins = result.Events[0].Instructions;
        Expect(ins.Count == 6, $"{ins.Count} instructions, want one per DS3 line");
        void Fixed(int i, sbyte group, bool holds)
        {
            Expect(ins[i].Bank == 3 && ins[i].ID == 17, $"line {i}: IF Game Cycle, got {ins[i].Bank}[{ins[i].ID}]");
            Expect(Arg(ins[i], "Result Condition Group", er) == group, $"line {i}: keeps its condition group {group}");
            Expect(Arg(ins[i], "Comparison Type", er) == (holds ? 4 : 3) && Arg(ins[i], "Completed Game Cycles Threshold", er) == 0,
                $"line {i}: cycles {(holds ? ">= 0 (always)" : "< 0 (never)")}");
        }
        Fixed(0, 11, false);
        Fixed(1, 2, false);
        Fixed(2, 3, true);
        Fixed(3, 4, true);
        Fixed(4, 5, true);
        Expect(EventPort.Compare(0, 4, 2) == false && EventPort.Compare(0, 5, 0) && EventPort.Compare(0, 1, 3), "comparison types");
    }

    private static void EventSoloFlags()
    {
        var er = Emedf.Parse(ErDefs);
        // DS3 m51 15105812 (Halflight arrives), 15105800 (the fight ends), 15105813 and 15105814, shortened: every form
        // DS3 reads flag 2100 in, then the same forms on an ordinary flag and with the flag passed in.
        var script = OneEvent(15105812,
            Ins(3, 0, (sbyte)1, (byte)1, (byte)0, (byte)0, 2100u),      // IF 2100 on: always
            Ins(3, 0, (sbyte)2, (byte)0, (byte)0, (byte)0, 2100u),      // IF 2100 off: never
            Ins(1003, 2, (byte)0, (byte)1, (byte)0, (byte)0, 2100u),    // END IF 2100 on: end
            Ins(1003, 1, (byte)2, (byte)1, (byte)0, (byte)0, 2100u),    // SKIP 2 IF 2100 on: skip 2
            Ins(1003, 101, (byte)3, (byte)0, (byte)0, (byte)0, 2100u),  // GOTO 3 IF 2100 off: nothing
            Ins(3, 0, (sbyte)1, (byte)1, (byte)0, (byte)0, 15104811u),  // an ordinary flag: still asked
            Ins(3, 0, (sbyte)1, (byte)1, (byte)0, (byte)0, 2100u));     // the flag passed in: still asked
        script.Events[0].Parameters.Add(new EMEVD.Parameter(6, 4, 0, 4));
        var port = NewEventPort();
        var result = port.Convert(script, EMEVD.Game.Sekiro, MoveToSlot);
        Expect(result.Events.Count == 1 && result.Events[0].Instructions.Count == 7, "one line per DS3 line");
        var ins = result.Events[0].Instructions;
        Expect(port.SoloFlagChecks == 5, $"{port.SoloFlagChecks} checks answered, want 5");
        Expect(ins[0] is { Bank: 3, ID: 17 } && Arg(ins[0], "Result Condition Group", er) == 1 && Arg(ins[0], "Comparison Type", er) == 4, "IF on -> always, same group");
        Expect(ins[1] is { Bank: 3, ID: 17 } && Arg(ins[1], "Result Condition Group", er) == 2 && Arg(ins[1], "Comparison Type", er) == 3, "IF off -> never, same group");
        Expect(ins[2] is { Bank: 1000, ID: 4 } && ins[2].ArgData[0] == 0, "END IF on -> END Unconditionally, same end type");
        Expect(ins[3] is { Bank: 1000, ID: 3 } && ins[3].ArgData[0] == 2, "SKIP IF on -> SKIP Unconditionally, same line count");
        Expect(IsNoOp(ins[4]), "GOTO IF off -> nothing");
        Expect(ins[5] is { Bank: 3, ID: 0 } && ins[6] is { Bank: 3, ID: 0 }, "an ordinary flag and a flag passed in are still asked");
    }

    // EventPort's no-op: WAIT 0 seconds.
    private static bool IsNoOp(EMEVD.Instruction ins) => EventPort.IsNoOp(ins);
}
