using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline check of <see cref="Ds3DeathRules"/>: deaths DS3's common behaviour script decides, as map events.</summary>
public static partial class MapPortChecks
{
    private static void EventDeathRules()
    {
        // DS3 c9997's Demon rules, as read from the real script: dies at 1 HP with 15200 + 15204 and without 15205 / 15202;
        // revival animation 20002 with HU 15201 + BEAM 15045, else 20003 with HU only.
        var rules = new Ds3DeathRules(
            [new([new(15205, false), new(15202, false), new(15200, true), new(15204, true)], 0)],
            [new([new(5901, true)], 20000),
             new([new(15201, true), new(15202, false), new(15045, true)], 20002),
             new([new(15201, true), new(15202, false)], 20003)]);
        var map = MapId.Parse("m50_00_00_00");
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        script.Events.Add(constructor);
        var fight = new EMEVD.Event(15005800, EMEVD.Event.RestBehaviorType.Default);
        fight.Instructions.Add(Ins(2004, 12, 5000801, (byte)1));   // Demon in Pain immortal
        fight.Instructions.Add(Ins(2004, 12, 5000802, (byte)1));   // Demon from Below immortal
        fight.Instructions.Add(Ins(2004, 12, 5000803, (byte)0));   // not immortal: no rules
        script.Events.Add(fight);
        // DS3 15005813, shortened: at 1 HP the demons get DEAD 15204 (and the survivor HU 15201) from the map script.
        var oneHp = new EMEVD.Event(15005813, EMEVD.Event.RestBehaviorType.Default);
        oneHp.Instructions.Add(Ins(2004, 8, 5000801, 15204));
        oneHp.Instructions.Add(Ins(2004, 8, 5000801, 15201));
        oneHp.Instructions.Add(Ins(2004, 8, 5000802, 15204));
        oneHp.Instructions.Add(Ins(2004, 8, 5000802, 15201));
        oneHp.Instructions.Add(Ins(2004, 8, 5000803, 15204));
        script.Events.Add(oneHp);
        var msb = new MSB3();
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5020_0001", ModelName = "c5020", EntityID = 5000801, NPCParamID = 502001 });
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5020_0002", ModelName = "c5020", EntityID = 5000802, NPCParamID = 502002 });
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5020_0003", ModelName = "c5020", EntityID = 5000803, NPCParamID = 502001 });
        msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1100_0000", ModelName = "c1100", EntityID = 5000810, NPCParamID = 110000 });
        var npc = new Dictionary<int, int[]> { [502001] = [15045, 15200], [502002] = [15046, 15200], [110000] = [] };
        int n = rules.AddTo(script, msb, map, row => npc.GetValueOrDefault(row) ?? []);
        Expect(n == 2, $"{n} characters given death events, want the two immortal Demons");
        var added = script.Events.Where(e => e.ID is not (0 or 15005800 or 15005813)).ToList();
        // Demon in Pain carries BEAM: 20002, 20003 (5901 not carried) + default death = 3; Demon from Below: 20003 + default = 2.
        Expect(added.Count == 5, $"{added.Count} events, want 3 for the Demon in Pain and 2 for the Demon from Below");
        Expect(added.All(e => e.RestBehavior == EMEVD.Event.RestBehaviorType.Restart && e.ID >= map.Ds3FlagBase + 5960 && e.ID < map.Ds3FlagBase + 10000),
            "events restart and use the map's own free IDs");
        var inits = constructor.Instructions.Where(i => i.Bank == 2000 && i.ID == 0).ToList();
        Expect(inits.Count == 5, "event 0 starts every death event");
        // 1.0.839: the starts were built on the layer-mask overload and started event 0 itself (the Dreg Heap hung loading).
        Expect(inits.All(i => i.Layer is null && i.ArgData.Length == 12 && BitConverter.ToInt32(i.ArgData, 0) == 0),
            "each start is slot 0, the event, no arguments, on no layer");
        Expect(inits.Select(i => (long)BitConverter.ToUInt32(i.ArgData, 4)).Order().SequenceEqual(added.Select(e => e.ID).Order()),
            "event 0 starts exactly the added events, not itself");
        Expect(MapValidate.ScriptStartIssues(script).Count == 0, $"the validator finds nothing: {string.Join("; ", MapValidate.ScriptStartIssues(script))}");
        var broken = new EMEVD(EMEVD.Game.DarkSouls3);
        broken.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default) { Instructions = [new EMEVD.Instruction(2000, 0, 0, 15005960u, 0u)] });
        Expect(MapValidate.ScriptStartIssues(broken).Any(m => m.Contains("starts event 0")), "the validator fails a script whose event 0 starts itself");
        // DS3's own Dreg Heap starts common event 20005640 with the map-event line, which starts nothing there or here:
        // reported apart, not as an event the script is missing.
        var slip = new EMEVD(EMEVD.Game.DarkSouls3);
        slip.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default) { Instructions = [RunEvents.Make(2000, 0, 0, 20005640u, 15000580u)] });
        var commonIds = new HashSet<long> { 20005640 };
        Expect(MapValidate.ScriptStartIssues(slip).Any(m => m.Contains("doesn't have")) && MapValidate.ScriptStartIssues(slip, commonIds).Count == 0
               && MapValidate.CommonEventSlips(slip, commonIds).SequenceEqual([20005640L]),
            "a common event started with the map-event line is reported as DS3's slip, not as a missing event");
        static int Entity(EMEVD.Instruction i) => BitConverter.ToInt32(i.ArgData, i.Bank == 2003 || i.Bank == 2004 ? 0 : 4);
        EMEVD.Event Playing(int entity, int anim) => added.Single(e => e.Instructions.Any(i => i.Bank == 2003 && i.ID == 18 && Entity(i) == entity && BitConverter.ToInt32(i.ArgData, 4) == anim));
        var pain20002 = Playing(5000801, 20002);
        Expect(pain20002.Instructions[0].Bank == 4 && pain20002.Instructions[0].ID == 14, "first waits for HP <= 1");
        bool Tests(EMEVD.Event e, int sp, bool has) => e.Instructions.Any(i => i.Bank == 4 && i.ID == 5 && BitConverter.ToInt32(i.ArgData, 8) == sp && i.ArgData[12] == (has ? 1 : 0));
        Expect(Tests(pain20002, 15200, true) && Tests(pain20002, 15204, true) && Tests(pain20002, 15205, false) && Tests(pain20002, 15045, true), "20002 needs the dies-at-1-HP rule and BEAM");
        var pain20003 = Playing(5000801, 20003);
        Expect(pain20003.Instructions.Any(i => i.Bank == 0 && i.ID == 0) && Tests(pain20003, 15045, false), "20003 only when 20002's rule fails (an OR group turned round)");
        var below20003 = Playing(5000802, 20003);
        Expect(below20003 is not null && !added.Any(e => e.Instructions.Any(i => i.Bank == 2003 && Entity(i) == 5000802 && BitConverter.ToInt32(i.ArgData, 4) == 20000)), "5901's rule is left out (not carried)");
        var deaths = added.Where(e => e.Instructions.Any(i => i.Bank == 2004 && i.ID == 4)).ToList();
        Expect(deaths.Count == 2 && deaths.All(e => e.Instructions.Any(i => i.Bank == 2004 && i.ID == 12 && i.ArgData[4] == 0)), "otherwise a plain death: immortality off, then killed");
        Expect(!added.Any(e => e.Instructions.Any(i => (i.Bank is 2003 or 2004) && Entity(i) is 5000803 or 5000810)), "non-immortal characters get nothing");
        // Abyss Watchers (1.0.961: the main sat at an empty bar, no phase 2): ZOMBIE_GUARDIAN 6060 on their own rows, no
        // immortality in the script. DS3's c9997: at 1 HP with 6060 dead, death animation 20002 or 20003 (the rise whose TAE
        // sets 12246 for the phase change and heals with 12245). The script's Force Character Death of an add (and of the
        // adds' group) turns immortality off first.
        var watcherRules = new Ds3DeathRules([new([new(6060, true)], 0)], [new([new(6060, true)], 20002), new([new(6060, true)], 20003)]);
        var m33 = MapId.Parse("m33_00_00_00");
        var watchers = new EMEVD(EMEVD.Game.DarkSouls3);
        var start = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        watchers.Events.Add(start);
        var rise = new EMEVD.Event(13305811, EMEVD.Event.RestBehaviorType.Restart);
        rise.Instructions.Add(Ins(1000, 3, (byte)1));                 // a skip over the kill must still land right
        rise.Instructions.Add(Ins(2004, 4, 3300802, (byte)0));
        rise.Instructions.Add(Ins(2004, 4, 3305801, (byte)0));
        rise.Instructions.Add(Ins(2004, 4, 3300810, (byte)0));        // an unguarded character: left alone
        watchers.Events.Add(rise);
        var layout = new MSB3();
        layout.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c3040_0000", ModelName = "c3040", EntityID = 3300801, NPCParamID = 304000 });
        var add2 = new MSB3.Part.Enemy { Name = "c3040_0001", ModelName = "c3040", EntityID = 3300802, NPCParamID = 304001 };
        add2.EntityGroups[0] = 3305801;
        layout.Parts.Enemies.Add(add2);
        layout.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1100_0000", ModelName = "c1100", EntityID = 3300810, NPCParamID = 110000 });
        var rows = new Dictionary<int, int[]> { [304000] = [6060], [304001] = [6060], [110000] = [] };
        int guardedCount = watcherRules.AddTo(watchers, layout, m33, row => rows.GetValueOrDefault(row) ?? []);
        var newEvents = watchers.Events.Where(e => e.ID is not (0 or 13305811)).ToList();
        Expect(guardedCount == 2, $"{guardedCount} Watchers given death events, want the main and the add");
        var main20002 = newEvents.SingleOrDefault(e => e.Instructions.Any(i => i.Bank == 2003 && i.ID == 18 && Entity(i) == 3300801 && BitConverter.ToInt32(i.ArgData, 4) == 20002));
        Expect(main20002 is not null && main20002.Instructions[^1].Bank == 1000 && main20002.Instructions[^1].ID == 4 && main20002.Instructions[^1].ArgData[0] == 1
               && main20002.Instructions[^2].Bank == 4 && main20002.Instructions[^2].ID == 14 && main20002.Instructions[^2].ArgData[8] == 2,
            "at 1 HP with 6060 the main plays 20002, then waits until it is back above 1 HP and restarts");
        bool Immortal(EMEVD.Event e, int entity, byte on) => e.Instructions.Any(i => i.Bank == 2004 && i.ID == 12 && Entity(i) == entity && i.ArgData[4] == on);
        var mainGuard = newEvents.SingleOrDefault(e => e.Instructions.Count > 0 && Immortal(e, 3300801, 1) && e.Instructions[0].Bank == 2004);
        Expect(mainGuard is not null && Immortal(mainGuard, 3300801, 0) && Tests(mainGuard, 6060, false),
            "the main is immortal until 6060 is cleared, then mortal again");
        // 1.0.973: the main died as the phase 2 cutscene ended. DS3 heals (12245) before clearing 6060; immortality goes
        // off only once HP is back above 1 (or after 5 s), and 6060's revival state is left to the events.
        int off = mainGuard?.Instructions.FindIndex(i => i.Bank == 2004 && i.ID == 12 && i.ArgData[4] == 0) ?? -1;
        Expect(off >= 3 && mainGuard!.Instructions[off - 1].Bank == 0 && mainGuard.Instructions[off - 1].ArgData[2] == unchecked((byte)-2)
               && mainGuard.Instructions.Any(i => i.Bank == 4 && i.ID == 14 && (sbyte)i.ArgData[0] == -2 && i.ArgData[8] == 2)
               && mainGuard.Instructions.Any(i => i.Bank == 1 && i.ID == 0 && (sbyte)i.ArgData[0] == -2),
            "immortality goes off once the main is above 1 HP (or after 5 s), not the moment 6060 is cleared");
        Expect(watcherRules.HeldByEvents.SetEquals([6060]) && rules.HeldByEvents.Count == 0,
            $"6060 is held by the events (its revival state stays off), the Demons' effects are not: {string.Join(",", watcherRules.HeldByEvents)} / {string.Join(",", rules.HeldByEvents)}");
        Expect(rise.Instructions.Count == 4 && rise.Instructions[0].Bank == 1000 && rise.Instructions[3].Bank == 2004 && rise.Instructions[3].ID == 4
               && rise.Instructions[1].Bank == 2000 && rise.Instructions[2].Bank == 2000,
            "the add's and its group's kills became event starts, line for line; the other kill is untouched");
        var killAdd = newEvents.Single(e => e.ID == BitConverter.ToUInt32(rise.Instructions[1].ArgData, 4));
        Expect(killAdd.Instructions.Count == 2 && Immortal(killAdd, 3300802, 0) && killAdd.Instructions[1].Bank == 2004 && killAdd.Instructions[1].ID == 4,
            "the kill event turns immortality off, then kills");
        Expect(MapValidate.ScriptStartIssues(watchers).Count == 0, $"the validator finds nothing: {string.Join("; ", MapValidate.ScriptStartIssues(watchers))}");

        // Twice on the same (fresh) script gives the same IDs: the porter reads the DS3 scripts again for each use.
        var again = new EMEVD(EMEVD.Game.DarkSouls3);
        again.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        again.Events.Add(new EMEVD.Event(15005800, EMEVD.Event.RestBehaviorType.Default) { Instructions = [.. fight.Instructions] });
        again.Events.Add(new EMEVD.Event(15005813, EMEVD.Event.RestBehaviorType.Default) { Instructions = [.. oneHp.Instructions] });
        rules.AddTo(again, msb, map, row => npc.GetValueOrDefault(row) ?? []);
        Expect(again.Events.Select(e => e.ID).SequenceEqual(script.Events.Select(e => e.ID)), "the same IDs on every read");
    }
}
