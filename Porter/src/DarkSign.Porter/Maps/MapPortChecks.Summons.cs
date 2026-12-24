using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> SummonChecks()
    {
        yield return ("summons: DS3's summons and invaders its scripts switch stand at DS3's spot, ones no script switches are left out", SummonsPlaced);
        yield return ("summons: a DS3 sign or invasion line asks for Elden Ring's NPC sign of that kind, without its multiplayer areas", SignLines);
        yield return ("embered: an Ember or a boss's end holds DS3's effect on the player until death", EmberEvents);
    }

    private static void SummonsPlaced()
    {
        // DS3 m31: Eygon's white phantom (shared event 20005720 switches it), and Creighton's red one in m37 (nothing does).
        var ds3 = SyntheticDs3();
        var collision = ds3.Parts.Collisions[0].Name;
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0000" });
        foreach (var (name, entity, npc) in new[] { ("c0000_0001", 4000190, 25820), ("c0000_0002", 4000161, 29340) })
            ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = name, ModelName = "c0000", EntityID = entity, NPCParamID = npc, CharaInitID = npc, CollisionName = collision });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "walks to", EntityID = 4004190, Position = new System.Numerics.Vector3(50, 0, 50) });
        var people = new EnemyPort.People([], [new("c0000", 100, 101, "Fighter", false, "m10_00_00_00", new MSBE.Part.Enemy { ModelName = "c0000", CharaInitID = 23000 })]);
        var looks = PeopleArmour.WithModels();
        foreach (var row in new[] { 25820, 29340 })
            looks.AddLook(new PeopleArmour.Look(row, "phantom", 1, [null, null, null, null]));
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var seats = new Dictionary<string, EnemyPort.Seat> { ["c0000_0001"] = new(new(50, 0, 50), default, collision) };
        var placed = EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null),
            e => new(e.ModelName, e.NPCParamID, e.NPCParamID == 25820 ? "Eygon of Carim - White Phantom" : "Creighton the Wanderer - Red Phantom - Irithyll", false, true),
            null, null, null, people, seats, looks, scriptToggled: new HashSet<int> { 4000190 });
        var stands = layout.Msb.Parts.Enemies.Where(e => e.ModelName == "c0000").ToList();
        Expect(stands.Count == 1 && stands[0].EntityID == 45000190, $"the switched summon alone is placed ({string.Join(", ", stands.Select(e => e.EntityID))}; {string.Join(" | ", placed.Notes)})");
        Expect(stands[0].Position != new System.Numerics.Vector3(50, 0, 50), "at DS3's spot, not where a script warps it after the summon");
        Expect(placed.Notes.Any(n => n.Contains("1 DS3 summons and invaders placed")) && placed.Notes.Any(n => n.Contains("1 DS3 summons and invaders") && n.Contains("left out")),
            $"the report counts both: {string.Join(" | ", placed.Notes)}");
    }

    private static void SignLines()
    {
        const string sign = """
            { "name": "Sign Type", "type": 0 }, { "name": "Summoned NPC Entity ID", "type": 2 }, { "name": "Spawn {0} Entity ID", "type": 2 },
            { "name": "Summon Event Flag ID", "type": 2 }, { "name": "Dismissal Event Flag ID", "type": 2 }
            """;
        string ds3Args = sign.Replace("{0}", "Point"), erArgs = sign.Replace("{0}", "Area") + """, { "name": "Should Multiplayer Restrictions Apply", "type": 0, "default": 1 }""";
        var ds3Defs = Emedf.Parse($$"""
            { "main_classes": [ { "index": 2003, "instrs": [
              { "name": "Place NPC Summon Sign", "index": 25, "args": [ {{ds3Args}} ] },
              { "name": "Place NPC Summon Sign (Works For Non-Embered Players)", "index": 81, "args": [ {{ds3Args}} ] } ] } ] }
            """);
        var erDefs = Emedf.Parse($$"""{ "main_classes": [ { "index": 2003, "instrs": [ { "name": "Place NPC Summon Sign", "index": 25, "args": [ {{erArgs}} ] } ] } ] }""");
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var signs = new EMEVD.Event(14005000, EMEVD.Event.RestBehaviorType.Default);
        signs.Instructions.Add(RunEvents.Make(2003, 25, (byte)0, 4000190u, 4002190u, 14005150u, 14005160u));
        signs.Instructions.Add(RunEvents.Make(2003, 25, (byte)1, 4000191u, 4002191u, 14005151u, 14005161u));
        signs.Instructions.Add(RunEvents.Make(2003, 81, (byte)0, 4000192u, 4002192u, 14005152u, 14005162u));
        script.Events.Add(signs);
        var flags = new FlagMap();
        var port = new EventPort(ds3Defs, erDefs, [(Ds3Id, ErId)], flags);
        var lines = port.Convert(script, EMEVD.Game.Sekiro, flags.Event).Events.Single().Instructions;
        Expect(lines.All(l => l is { Bank: 2003, ID: 25 } && l.ArgData.Length >= 21), "all three lines are Elden Ring's Place NPC Summon Sign");
        Expect(lines.Select(l => l.ArgData[0]).SequenceEqual(new byte[] { 20, 21, 20 }), $"DS3's white sign is kind 20, its invasion 21 ({string.Join(", ", lines.Select(l => l.ArgData[0]))})");
        Expect(lines.All(l => l.ArgData[20] == 0), "Elden Ring's summoning-pool areas aren't asked for");
        Expect(BitConverter.ToUInt32(lines[1].ArgData, 4) == 45000191 && BitConverter.ToUInt32(lines[1].ArgData, 8) == 45002191, "the summon and its spot keep their part and region");
    }

    private static void EmberEvents()
    {
        var goodsDef = new PARAMDEF { ParamType = "EQUIP_PARAM_GOODS_ST", DataVersion = 1, Fields = [] };
        goodsDef.Fields.Add(new PARAMDEF.Field(goodsDef, PARAMDEF.DefType.s32, "refId_default"));
        var effectDef = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", DataVersion = 1, Fields = [] };
        effectDef.Fields.Add(new PARAMDEF.Field(effectDef, PARAMDEF.DefType.s32, "replaceSpEffectId"));
        var goods = new PARAM { ParamType = goodsDef.ParamType, Rows = [new PARAM.Row(4000500, "[DS3] Ember", goodsDef)] };
        goods.Rows[0]["refId_default"].Value = 690008100;
        var effects = new PARAM { ParamType = effectDef.ParamType, Rows = [] };
        foreach (var (id, next) in new[] { (690008100, 690008200), (690008200, 690008300), (690008300, -1) })
        {
            effects.Rows.Add(new PARAM.Row(id, "", effectDef));
            effects.Rows[^1]["replaceSpEffectId"].Value = next;
        }
        var chain = EmberState.Chain(goods, effects, 4000500);
        Expect(chain.SequenceEqual(new[] { 690008100, 690008200, 690008300 }), $"the Ember's effects in order ({string.Join(" ", chain)})");
        effects.Rows[^1]["replaceSpEffectId"].Value = 690008100;
        Expect(EmberState.Chain(goods, effects, 4000500).Count == 3 && EmberState.Chain(goods, effects, 5).Count == 0, "a ring of effects ends; no item, no effects");

        var common = new EMEVD(EMEVD.Game.Sekiro);
        common.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        common.Events[0].Instructions.Add(RunEvents.Make(2000, 0, 0, 1234u, 0u)); // the game's own start line
        EmberState.AddTo(common, chain, 700000490, [45000800u, 45000850u, 0u, 45000800u]);
        var note = EmberState.AddTo(common, chain, 700000490, [45000800u, 45000850u, 0u, 45000800u]); // a second build replaces, never doubles
        var starts = common.Events[0].Instructions;
        Expect(common.Events.Count == 6 && starts.Count == 1 + 4 + 2, $"five events, one start each and one per boss ({common.Events.Count - 1} events, {starts.Count - 1} starts)");
        var bosses = starts.Where(i => BitConverter.ToUInt32(i.ArgData, 4) == EmberState.BossEvent).ToList();
        Expect(bosses.Select(i => BitConverter.ToInt32(i.ArgData, 0)).SequenceEqual(new[] { 0, 1 })
               && bosses.Select(i => BitConverter.ToUInt32(i.ArgData, 8)).SequenceEqual(new[] { 45000800u, 45000850u }), "one slot per boss, with its defeated flag");
        EMEVD.Event E(uint id) => common.Events.Single(e => e.ID == id);
        Expect(E(EmberState.BossEvent).Parameters.Count == 2, "the boss's flag goes into both of its lines");
        Expect(E(EmberState.HoldEvent).Instructions.Any(i => i is { Bank: 2004, ID: 8 } && BitConverter.ToInt32(i.ArgData, 4) == 700000490), "the effect is put on while the flag is on");
        Expect(E(EmberState.ClearEvent).Instructions.Any(i => i is { Bank: 2004, ID: 21 } && BitConverter.ToInt32(i.ArgData, 4) == 700000490), "and taken off when it isn't");
        Expect(E(EmberState.DeathEvent).Instructions[0] is { Bank: 4, ID: 0 }, "death ends it");
        Expect(EMEVD.Read(common.Write()).Events.Count == 6 && note.Contains("2 bosses"), note);
        Expect(EmberState.AddTo(common, chain, null, [45000800u]).Contains("only heals") && common.Events.Count == 1 && starts.Count == 1, "without DS3's effect nothing is added");
    }
}
