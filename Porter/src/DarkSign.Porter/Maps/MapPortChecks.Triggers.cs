using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> TriggerChecks()
    {
        yield return ("safe drops: DS3's no-fall-damage floors give Elden Ring's no-fall-damage SpEffect (stateInfo 266) for DS3's 0.3 s, in every NG+ column", SafeDropFloors);
        yield return ("floors: DS3's water, swamps, toxic pools and fire have rows of their own with what DS3's do; Elden Ring's stay as they are", Ds3Floors);
        yield return ("floors: DS3's own have the sounds and sparks of the Elden Ring floor they start from", FloorSounds);
        yield return ("safe drops: DS3's fog-wall drop line (2004[59], Midir's fog room) gives the player the no-fall-damage effect; it was left out and the drop killed", FogWallDropLine);
    }

    /// <summary>The fields of HitMtrlParam and SpEffectParam our floors touch (Elden Ring's names), with its rows of them.</summary>
    private static (PARAM Hit, PARAM Sp) FloorParams()
    {
        var hitDef = new PARAMDEF { ParamType = "HIT_MTRL_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s32, "spEffectIdOnHit0") { Default = -1 });
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s32, "spEffectIdOnHit1") { Default = -1 });
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.u8, "disableFallDamage"));
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.f32, "aiVolumeRate") { Default = 1f });
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s16, "replaceMateiralId_Rain") { Default = (short)-1 });
        for (int i = 0; i < 5; i++)
            hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s32, $"spEffectId_forWet0{i}") { Default = -1 });
        foreach (var slot in new[] { 0, 1 })
            for (int cycle = 2; cycle <= 8; cycle++)
                hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s32, $"spEffectIdOnHit{slot}_ClearCount_{cycle}") { Default = -1 });
        var hit = new PARAM { ParamType = hitDef.ParamType, Rows = [] };
        hit.ApplyParamdef(hitDef);
        // Elden Ring's rows as its regulation has them (2.7.2): what each gives on contact, then its five wet columns.
        foreach (var (id, hearing, on0, on1, wet) in new (int, float, int, int, int[])[]
                 {
                     (1, 1, -1, -1, []), (2, 1, -1, -1, []), (7, 1, -1, 4101, [4040]), (20, 1.75f, -1, 4190, [4010]), (21, 1.75f, -1, 4190, [4010, 4500, 4510, 4511]),
                     (22, 1, 4100, 4190, [4010, 4500, 4510, 4511]), (23, 1, -1, -1, [4003, 4500, 4520, 4521]), (24, 1, 4101, -1, [4001, 4501, 4520, 4522]),
                     (25, 1, 4100, -1, [4003, 4500, 4520, 4521]), (26, 1, -1, -1, [4003]), (27, 1, 4101, 4190, [4010, 4501, 4510, 4512]), (30, 1, 4200, -1, []), (31, 1, -1, -1, []), (32, 1, -1, -1, []), (33, 1, -1, -1, []), (34, 1, -1, -1, []), (35, 1, -1, -1, []),
                     (36, 1.75f, -1, -1, []), (37, 1.75f, -1, -1, []), (38, 1, 4100, -1, []), (39, 1, 4101, -1, []), (40, 1, -1, -1, []), (44, 1.75f, -1, -1, []),
                     (47, 1, 4101, -1, [4050, 4501, 4550, 4552]), (49, 1, -1, -1, [4054, 4500, 4550, 4551]),
                 })
        {
            var row = new PARAM.Row(id, $"hit {id}", hitDef);
            row["aiVolumeRate"].Value = hearing;
            row["spEffectIdOnHit0"].Value = on0;
            row["spEffectIdOnHit1"].Value = on1;
            for (int i = 0; i < wet.Length; i++)
                row[$"spEffectId_forWet0{i}"].Value = wet[i];
            hit.Rows.Add(row);
        }

        var def = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.f32, "effectEndurance"), (PARAMDEF.DefType.f32, "motionInterval"), (PARAMDEF.DefType.u16, "stateInfo"),
                     (PARAMDEF.DefType.s32, "cycleOccurrenceSpEffectId"), (PARAMDEF.DefType.f32, "changeHpRate"), (PARAMDEF.DefType.s32, "changeHpPoint"),
                     (PARAMDEF.DefType.s32, "staminaRecoverChangeSpeed"), (PARAMDEF.DefType.s32, "poizonAttackPower"), (PARAMDEF.DefType.f32, "fireDamageCutRate"),
                     (PARAMDEF.DefType.f32, "thunderDamageCutRate"), (PARAMDEF.DefType.s32, "vfxId"), (PARAMDEF.DefType.s32, "wetConditionDepth") })
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        var sp = new PARAM { ParamType = def.ParamType, Rows = [] };
        sp.ApplyParamdef(def);
        void Sp(int id, float seconds, float interval, ushort state, int gives, float cut = 1, float thunder = 1, int look = 0, int depth = 0)
        {
            var row = new PARAM.Row(id, "", def);
            foreach (var (field, value) in new (string, object)[] { ("effectEndurance", seconds), ("motionInterval", interval), ("stateInfo", state), ("cycleOccurrenceSpEffectId", gives),
                         ("fireDamageCutRate", cut), ("thunderDamageCutRate", thunder), ("vfxId", look), ("wetConditionDepth", depth) })
                row[field].Value = value;
            sp.Rows.Add(row);
        }
        Sp(4001, 0.06f, 0.1f, 0, 4002);
        Sp(4002, 180, 0, 2, 505, look: 2);
        sp[4002]!["changeHpPoint"].Value = 7;
        Sp(4040, 2, 2.1f, 142, -1);
        Sp(4080, 180, 0, 266, -1);
        Sp(8540, 6, 0, 47, -1);
        foreach (int id in new[] { 4100, 4101, 4190, 4500, 4501, 4510, 4520 })
            Sp(id, 1, 0, 0, -1);
        Sp(4511, 30, 0, 0, -1, 0.9f, 1.1f, 100001);
        Sp(4512, 30, 0, 0, -1, 0.9f, 1.1f, 100001, 2);
        Sp(4521, 30, 0.1f, 0, 4525, look: 100011);
        Sp(4522, 30, 0.1f, 0, 4525, look: 100011, depth: 2);
        return (hit, sp);
    }

    private static void SafeDropFloors()
    {
        var (hit, sp) = FloorParams();
        var line = HitMaterials.AddRows(hit, sp);
        int Effect(int row, string field) => Convert.ToInt32(hit[row]![field].Value);
        Expect(sp[HitMaterials.NoFallDamageEffect] is { } e && Convert.ToInt32(e["stateInfo"].Value) == 266
               && Math.Abs(Convert.ToSingle(e["effectEndurance"].Value) - 0.3f) < 1e-4f, "our SpEffect is Elden Ring's 4080 for 0.3 s: " + line);
        Expect(Convert.ToSingle(sp[4080]!["effectEndurance"].Value) == 180f, "Elden Ring's own 4080 is left as it is");
        Expect(HitMaterials.ScriptedDropEffects.Select(id => sp[id]!).Select(r => (Convert.ToInt32(r["stateInfo"].Value), Convert.ToSingle(r["effectEndurance"].Value)))
               .SequenceEqual([(266, HitMaterials.ScriptedDropSeconds), (47, HitMaterials.ScriptedDropSeconds)]), "the fog-wall drop's effects are 4080 and 8540 for 20 s: " + line);
        Expect(Effect(HitMaterials.NoFallDamage, "spEffectIdOnHit0") == HitMaterials.NoFallDamageEffect
               && Effect(HitMaterials.NoFallDamage, "spEffectIdOnHit0_ClearCount_8") == HitMaterials.NoFallDamageEffect
               && Effect(HitMaterials.NoFallDamage, "spEffectIdOnHit1") == -1
               && Effect(HitMaterials.NoFallDamage, "disableFallDamage") == 1, "the plain floor (DS3 47/49) gives it in slot 0 and every NG+ column");
        Expect(Effect(HitMaterials.NoFallDamagePoison, "spEffectId_forWet00") == 700_004_001
               && Effect(HitMaterials.NoFallDamagePoison, "spEffectIdOnHit0") == HitMaterials.NoFallDamageEffect
               && Effect(HitMaterials.NoFallDamagePoison, "spEffectIdOnHit0_ClearCount_5") == HitMaterials.NoFallDamageEffect,
            "the poison floor (DS3 48) poisons and saves the fall, as DS3's row does");
        // DS3's HitMtrlParam (bit 6 of byte 0xC): 31-35, 40, 42 and 47-49 have it, the last three alone give 4080 too.
        Expect(Enumerable.Range(1, 49).Where(ds3 => hit[(int)HitMaterials.Map((uint)ds3)] is { } row && Convert.ToInt32(row["disableFallDamage"].Value) == 1)
                   .SequenceEqual([31, 32, 33, 34, 35, 40, 42, 47, 48, 49])
               && new uint[] { 31, 40, 42 }.All(ds3 => Effect((int)HitMaterials.Map(ds3), "spEffectIdOnHit0") == -1), "DS3's floors that spare a fall do, without the effect against death by height");
        Expect(Effect(47, "spEffectIdOnHit0") == 4101, "Elden Ring's own rows are untouched");
        // A second run replaces our rows instead of adding more.
        HitMaterials.AddRows(hit, sp);
        Expect(hit.Rows.Count(r => r.ID == HitMaterials.NoFallDamage) == 1 && sp.Rows.Count(r => r.ID == HitMaterials.NoFallDamageEffect) == 1
               && HitMaterials.ScriptedDropEffects.All(id => sp.Rows.Count(r => r.ID == id) == 1), "a rerun keeps one of each");
    }

    private static void Ds3Floors()
    {
        var (hit, sp) = FloorParams();
        static string Text(PARAM.Row row) => string.Join(",", row.Cells.Select(c => c.Value));
        var before = hit.Rows.Concat(sp.Rows).ToDictionary(r => r, Text);
        HitMaterials.AddRows(hit, sp);
        var line = HitMaterials.AddRows(hit, sp); // a second build
        Expect(!line.Contains("FAIL") && before.All(b => (b.Key.ID < 50 ? hit : sp).Rows.Contains(b.Key) && Text(b.Key) == b.Value)
               && hit.Rows.Count == before.Keys.Count(r => r.ID < 50) + HitMaterials.Floors.Length && sp.Rows.GroupBy(r => r.ID).All(g => g.Count() == 1),
            "Elden Ring's own floors and effects are untouched, ours are there once: " + line);

        PARAM.Row Floor(uint ds3) => hit[(int)HitMaterials.Map(ds3)]!;
        int Int(PARAM.Row row, string field) => Convert.ToInt32(row[field].Value);
        float Number(PARAM.Row row, string field) => Convert.ToSingle(row[field].Value);
        PARAM.Row? Given(uint ds3, int slot) => sp[Int(Floor(ds3), $"spEffectId_forWet0{slot}")];

        foreach (uint water in new uint[] { 20, 21, 22, 27, 41 })
            for (int slot = 0; slot < 5; slot++)
                Expect(Given(water, slot) is not { } e || Number(e, "fireDamageCutRate") == 1 && Number(e, "thunderDamageCutRate") == 1, $"DS3's water {water} changes no damage");
        Expect(Int(Given(21, 3)!, "vfxId") == 100001 && Number(Given(21, 3)!, "effectEndurance") == 30 && Int(Given(27, 3)!, "wetConditionDepth") == 2
               && Int(Floor(27), "spEffectId_forWet01") == 4501 && Given(20, 3) is null, "it wets you for 30 s, as deep as Elden Ring's; a puddle doesn't");
        Expect(Number(Floor(22), "aiVolumeRate") == 1.75f && Number(Floor(27), "aiVolumeRate") == 1.75f && Number(Floor(36), "aiVolumeRate") == 1 && Number(Floor(37), "aiVolumeRate") == 1,
            "enemies hear deep water and not the harmless swamp, as in DS3");

        foreach (var (swamp, ailment, health, buildUp, slow) in new (uint, int, int, int, int)[]
                 { (23, 700_004_004, 3, 2, -1), (24, 700_004_002, 3, 3, 4101), (25, 700_004_002, 3, 3, 4100), (26, 700_004_004, 3, 2, -1), (30, 700_004_011, 13, 3, -1),
                   (37, 700_004_013, 13, 2, -1), (38, 700_004_011, 13, 3, 4100), (39, 700_004_011, 13, 3, 4101) })
        {
            var gives = sp[Int(Given(swamp, 0)!, "cycleOccurrenceSpEffectId")]!;
            Expect(gives.ID == ailment && Int(gives, "stateInfo") == 2 && Int(gives, "changeHpPoint") == health && Int(gives, "poizonAttackPower") == buildUp
                   && Int(Floor(swamp), "spEffectIdOnHit0") == slow && Int(Floor(swamp), "spEffectIdOnHit0_ClearCount_8") == slow, $"DS3's floor {swamp} gives its own ailment and slow");
            Expect(Given(swamp, 3) is not { } after || Int(after, "cycleOccurrenceSpEffectId") == -1 && Number(after, "motionInterval") == 0 && Int(after, "vfxId") == 100011,
                $"nothing builds up after leaving DS3's floor {swamp}, the mud stays");
        }
        Expect(Number(sp[700_004_013]!, "effectEndurance") == 300 && Int(sp[700_004_013]!, "staminaRecoverChangeSpeed") == -15 && Int(sp[4002]!, "changeHpPoint") == 7,
            "toxic lasts DS3's 300 s, Elden Ring's own poison is left alone");

        Expect(Number(Given(7, 0)!, "motionInterval") == 0.5f && Number(Given(7, 0)!, "effectEndurance") == 0.2f && Int(Floor(7), "spEffectIdOnHit1") == -1, "DS3's fire burns every 0.5 s and lets you run");
        foreach (uint harmless in new uint[] { 36, 46, 42, 44 })
            Expect(Enumerable.Range(0, 5).All(i => Given(harmless, i) is null) && Int(Floor(harmless), "spEffectIdOnHit0") == -1, $"DS3's floor {harmless} does nothing");

        // Elden Ring's poison or lava changed by a patch: the floors stay, harm nobody, and the log says so.
        var (other, effects) = FloorParams();
        effects.Rows.RemoveAll(r => r.ID is 4001 or 4040);
        line = HitMaterials.AddRows(other, effects);
        Expect(line.StartsWith("FAIL") && Convert.ToInt32(other[76]!["spEffectId_forWet00"].Value) == -1 && Convert.ToInt32(other[76]!["spEffectIdOnHit0"].Value) == 4101, "a missing effect is reported: " + line);
    }

    private static void FloorSounds()
    {
        // As ParamStore.GetPlain reads a table Paramdex has no def for: a row is one run of bytes.
        var def = new PARAMDEF { ParamType = "WWISE_VALUE_TO_STR_CONVERT_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.dummy8, "row") { ArrayLength = 8 });
        var sounds = new PARAM { ParamType = def.ParamType, Rows = [] };
        sounds.ApplyParamdef(def);
        foreach (var (id, text) in new[] { (2, "stone\0\0\0"), (21, "water\0\0\0"), (23, "swamp\0\0\0") })
            sounds.Rows.Add(new PARAM.Row(id, "", def) { Cells = { [0] = { Value = System.Text.Encoding.ASCII.GetBytes(text) } } });
        HitMaterials.AddSounds(_ => sounds);
        var line = HitMaterials.AddSounds(name => name == HitMaterials.SoundTables[0] ? sounds : null);
        string Sound(uint ds3) => System.Text.Encoding.ASCII.GetString((byte[])sounds[(int)HitMaterials.Map(ds3)]!.Cells[0].Value!).TrimEnd('\0');
        Expect(Sound(47) == "stone" && Sound(48) == "swamp" && Sound(21) == "water" && Sound(23) == "swamp" && sounds.Rows.Count == 7 && line.Contains("FAIL"),
            "our floors sound like the floors they start from, once each; a missing table is reported: " + line);
    }

    private const string DropDs3Defs = """
    { "main_classes": [ { "index": 2004, "instrs": [
        { "name": "UNKNOWN 2004[59]", "index": 59, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "Disabled/Enabled", "type": 0 } ] } ] },
      { "index": 1000, "instrs": [
        { "name": "SKIP Unconditionally", "index": 3, "args": [ { "name": "Number Of Skipped Lines", "type": 0 } ] } ] } ] }
    """;

    private const string DropErDefs = """
    { "main_classes": [ { "index": 2004, "instrs": [
        { "name": "Set SpEffect", "index": 8, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "SpEffect ID", "type": 5 } ] } ] },
      { "index": 1000, "instrs": [
        { "name": "SKIP Unconditionally", "index": 3, "args": [ { "name": "Number Of Skipped Lines", "type": 0 } ] } ] } ] }
    """;

    private static void FogWallDropLine()
    {
        // common_func 20005840 / 20005841 (read 2026-12-05): 2004[59] 10000 0 within 5 m of the fog, 1 at 5-8 m.
        var script = new EMEVD();
        var e = new EMEVD.Event(20005840, EMEVD.Event.RestBehaviorType.Default);
        foreach (byte skipped in new byte[] { 3, 1, 0 }) // past the 0 line, up to it, and none
            e.Instructions.Add(RunEvents.Make(1000, 3, skipped, (byte)0, (byte)0, (byte)0));
        e.Instructions.Add(RunEvents.Make(2004, 59, 10000, (byte)0));
        e.Instructions.Add(RunEvents.Make(2004, 59, 10000, (byte)1));
        e.Instructions.Add(RunEvents.Make(2004, 59, 0, (byte)0));
        e.Instructions.Add(RunEvents.Make(2000, 0, 0, 1050, 0));
        e.Parameters.Add(new EMEVD.Parameter(5, 0, 0, 4));
        e.Parameters.Add(new EMEVD.Parameter(6, 8, 4, 4));
        script.Events.Add(e);
        var port = new EventPort(Emedf.Parse(DropDs3Defs), Emedf.Parse(DropErDefs), [(Ds3Id, ErId)], new FlagMap());
        var converted = port.Convert(EMEVD.Read(script.Write()), EMEVD.Game.Sekiro, id => id).Events[0];
        var lines = converted.Instructions;
        Expect(lines.Count == 8 && lines.Skip(3).Take(2).Zip(HitMaterials.ScriptedDropEffects, (line, effect) => line is { Bank: 2004, ID: 8 }
               && BitConverter.ToInt32(line.ArgData, 0) == 10000 && BitConverter.ToInt32(line.ArgData, 4) == effect).All(ok => ok),
            $"the 0 line sets both effects on the player: {string.Join(" ", lines.Skip(3).Take(2).Select(l => $"{l.Bank}[{l.ID}] {Convert.ToHexString(l.ArgData)}"))}");
        Expect(lines.Take(3).Select(l => (int)l.ArgData[0]).SequenceEqual([4, 1, 0]), $"a skip over the drop skips both lines, no other changes: {string.Join(" ", lines.Take(3).Select(l => l.ArgData[0]))}");
        Expect(EventPort.IsNoOp(lines[5]), "the 1 line (5-8 m, mid-fall) stays a no-op so the effect lasts to the landing");
        Expect(EventPort.IsNoOp(lines[6]), "a line whose entity is passed in stays a no-op");
        Expect(converted.Parameters is [{ InstructionIndex: 7, TargetStartByte: 8, SourceStartByte: 4 }], $"a value passed to a later line moves with it: {string.Join(" ", converted.Parameters.Select(p => p.InstructionIndex))}");
        Expect(port.Stats.ScriptedDrops == 1 && port.Stats.ToString().Contains("fog-wall drops made safe"), port.Stats.ToString());
    }
}
