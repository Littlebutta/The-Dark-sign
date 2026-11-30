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
        // Twice on the same (fresh) script gives the same IDs: the porter reads the DS3 scripts again for each use.
        var again = new EMEVD(EMEVD.Game.DarkSouls3);
        again.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        again.Events.Add(new EMEVD.Event(15005800, EMEVD.Event.RestBehaviorType.Default) { Instructions = [.. fight.Instructions] });
        again.Events.Add(new EMEVD.Event(15005813, EMEVD.Event.RestBehaviorType.Default) { Instructions = [.. oneHp.Instructions] });
        rules.AddTo(again, msb, map, row => npc.GetValueOrDefault(row) ?? []);
        Expect(again.Events.Select(e => e.ID).SequenceEqual(script.Events.Select(e => e.ID)), "the same IDs on every read");
    }
}
