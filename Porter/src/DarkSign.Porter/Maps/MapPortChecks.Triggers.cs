using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> TriggerChecks()
    {
        yield return ("safe drops: DS3's no-fall-damage floors give Elden Ring's no-fall-damage SpEffect (stateInfo 266) for DS3's 0.3 s, in every NG+ column", SafeDropFloors);
        yield return ("toxic floors: DS3's toxic pools (37, 38, 39) give DS3's toxic as Elden Ring's poison; its floors 41 and 42 have rows", ToxicFloors);
        yield return ("safe drops: DS3's fog-wall drop line (2004[59], Midir's fog room) gives the player the no-fall-damage effect; it was left out and the drop killed", FogWallDropLine);
    }

    /// <summary>The fields of HitMtrlParam and SpEffectParam the safe-drop rows touch (Elden Ring's names).</summary>
    private static (PARAM Hit, PARAM Sp) SafeDropParams()
    {
        var hitDef = new PARAMDEF { ParamType = "HIT_MTRL_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s32, "spEffectIdOnHit0") { Default = -1 });
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s32, "spEffectIdOnHit1") { Default = -1 });
        hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.u8, "disableFallDamage"));
        foreach (var slot in new[] { 0, 1 })
            for (int cycle = 2; cycle <= 8; cycle++)
                hitDef.Fields.Add(new PARAMDEF.Field(hitDef, PARAMDEF.DefType.s32, $"spEffectIdOnHit{slot}_ClearCount_{cycle}") { Default = -1 });
        var hit = new PARAM { ParamType = hitDef.ParamType, Rows = [] };
        hit.ApplyParamdef(hitDef);
        foreach (var id in new[] { 1, 2, 47, 49 })
            hit.Rows.Add(new PARAM.Row(id, $"hit {id}", hitDef));
        hit[47]!["spEffectIdOnHit0"].Value = 4101;

        var spDef = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        spDef.Fields.Add(new PARAMDEF.Field(spDef, PARAMDEF.DefType.f32, "effectEndurance"));
        spDef.Fields.Add(new PARAMDEF.Field(spDef, PARAMDEF.DefType.u16, "stateInfo"));
        var sp = new PARAM { ParamType = spDef.ParamType, Rows = [] };
        sp.ApplyParamdef(spDef);
        var er4080 = new PARAM.Row(4080, "", spDef);
        er4080["effectEndurance"].Value = 180f;
        er4080["stateInfo"].Value = (ushort)266;
        sp.Rows.Add(er4080);
        return (hit, sp);
    }

    private static void SafeDropFloors()
    {
        var (hit, sp) = SafeDropParams();
        var line = HitMaterials.AddRows(hit, sp);
        int Effect(int row, string field) => Convert.ToInt32(hit[row]![field].Value);
        Expect(sp[HitMaterials.NoFallDamageEffect] is { } e && Convert.ToInt32(e["stateInfo"].Value) == 266
               && Math.Abs(Convert.ToSingle(e["effectEndurance"].Value) - 0.3f) < 1e-4f, "our SpEffect is Elden Ring's 4080 for 0.3 s: " + line);
        Expect(Convert.ToSingle(sp[4080]!["effectEndurance"].Value) == 180f, "Elden Ring's own 4080 is left as it is");
        Expect(sp[HitMaterials.ScriptedDropEffect] is { } drop && Convert.ToInt32(drop["stateInfo"].Value) == 266
               && Convert.ToSingle(drop["effectEndurance"].Value) == HitMaterials.ScriptedDropSeconds, "the fog-wall drop effect is 4080 for 20 s");
        Expect(Effect(HitMaterials.NoFallDamage, "spEffectIdOnHit0") == HitMaterials.NoFallDamageEffect
               && Effect(HitMaterials.NoFallDamage, "spEffectIdOnHit0_ClearCount_8") == HitMaterials.NoFallDamageEffect
               && Effect(HitMaterials.NoFallDamage, "spEffectIdOnHit1") == -1
               && Effect(HitMaterials.NoFallDamage, "disableFallDamage") == 1, "the plain floor (DS3 47/49) gives it in slot 0 and every NG+ column");
        Expect(Effect(HitMaterials.NoFallDamagePoison, "spEffectIdOnHit0") == 4001
               && Effect(HitMaterials.NoFallDamagePoison, "spEffectIdOnHit1") == HitMaterials.NoFallDamageEffect
               && Effect(HitMaterials.NoFallDamagePoison, "spEffectIdOnHit1_ClearCount_5") == HitMaterials.NoFallDamageEffect,
            "the poison floor (DS3 48) poisons in slot 0 and saves the fall in slot 1, as DS3's row does");
        Expect(Effect(47, "spEffectIdOnHit0") == 4101, "Elden Ring's own rows are untouched");
        // A second run replaces our rows instead of adding more.
        HitMaterials.AddRows(hit, sp);
        Expect(hit.Rows.Count(r => r.ID == HitMaterials.NoFallDamage) == 1 && sp.Rows.Count(r => r.ID == HitMaterials.NoFallDamageEffect) == 1
               && sp.Rows.Count(r => r.ID == HitMaterials.ScriptedDropEffect) == 1, "a rerun keeps one of each");
    }

    private static void ToxicFloors()
    {
        var (hit, _) = SafeDropParams();
        foreach (var id in new[] { 36, 37, 38, 39, 40 })
            hit.Rows.Add(new PARAM.Row(id, "", hit.AppliedParamdef));
        hit[39]!["spEffectIdOnHit0"].Value = 4101;
        var def = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.f32, "effectEndurance"), (PARAMDEF.DefType.u16, "stateInfo"), (PARAMDEF.DefType.s32, "cycleOccurrenceSpEffectId"),
                     (PARAMDEF.DefType.f32, "changeHpRate"), (PARAMDEF.DefType.s32, "changeHpPoint"), (PARAMDEF.DefType.s32, "staminaRecoverChangeSpeed"), (PARAMDEF.DefType.s32, "poizonAttackPower") })
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        var sp = new PARAM { ParamType = def.ParamType, Rows = [] };
        sp.ApplyParamdef(def);
        foreach (var (id, state, gives, health) in new[] { (4001, 0, 4002, 0), (4002, 2, 505, 7), (4080, 266, -1, 0) })
        {
            var row = new PARAM.Row(id, "", def);
            row["stateInfo"].Value = (ushort)state;
            row["cycleOccurrenceSpEffectId"].Value = gives;
            row["changeHpPoint"].Value = health;
            sp.Rows.Add(row);
        }
        HitMaterials.AddRows(hit, sp);
        var line = HitMaterials.AddRows(hit, sp); // a second build
        int Effect(int row, string field) => Convert.ToInt32(hit[row]![field].Value);
        int Sp(int row, string field) => Convert.ToInt32(sp[row]![field].Value);
        Expect(!line.Contains("FAIL") && Effect(37, "spEffectIdOnHit1") == 700_004_012 && Effect(38, "spEffectIdOnHit1") == 700_004_010
               && Effect(39, "spEffectIdOnHit1_ClearCount_8") == 700_004_010 && Effect(39, "spEffectIdOnHit0") == 4101, "the toxic floors give it in every NG+ column and keep their slow: " + line);
        Expect(Sp(700_004_010, "cycleOccurrenceSpEffectId") == 700_004_011 && Sp(700_004_011, "stateInfo") == 2 && Sp(700_004_011, "changeHpPoint") == 13
               && Sp(700_004_011, "poizonAttackPower") == 3 && Sp(700_004_013, "poizonAttackPower") == 2 && Convert.ToSingle(sp[700_004_013]!["effectEndurance"].Value) == 300f
               && Sp(4002, "changeHpPoint") == 7, "it is Elden Ring's poison with DS3's numbers, its own poison left alone");
        Expect(Effect(41, "spEffectIdOnHit0") == 4101 && Effect(41, "spEffectIdOnHit1") == -1 && Effect(42, "spEffectIdOnHit0") == -1
               && hit.Rows.Count(r => r.ID == 41) == 1 && sp.Rows.Count(r => r.ID == 700_004_011) == 1, "41 only slows, 42 does nothing, one of each after a second build");
        Expect(hit[36] is not null && Effect(36, "spEffectIdOnHit1") == -1, "the harmless swamp DS3's 46 becomes stays harmless");
    }

    private const string DropDs3Defs = """
    { "main_classes": [ { "index": 2004, "instrs": [
        { "name": "UNKNOWN 2004[59]", "index": 59, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "Disabled/Enabled", "type": 0 } ] } ] } ] }
    """;

    private const string DropErDefs = """
    { "main_classes": [ { "index": 2004, "instrs": [
        { "name": "Set SpEffect", "index": 8, "args": [ { "name": "Entity ID", "type": 5 }, { "name": "SpEffect ID", "type": 5 } ] } ] } ] }
    """;

    private static void FogWallDropLine()
    {
        // common_func 20005840 / 20005841 (read 2026-12-05): 2004[59] 10000 0 within 5 m of the fog, 1 at 5-8 m.
        var script = new EMEVD();
        var e = new EMEVD.Event(20005840, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(RunEvents.Make(2004, 59, 10000, (byte)0));
        e.Instructions.Add(RunEvents.Make(2004, 59, 10000, (byte)1));
        e.Instructions.Add(RunEvents.Make(2004, 59, 0, (byte)0));
        e.Parameters.Add(new EMEVD.Parameter(2, 0, 0, 4));
        script.Events.Add(e);
        var port = new EventPort(Emedf.Parse(DropDs3Defs), Emedf.Parse(DropErDefs), [(Ds3Id, ErId)], new FlagMap());
        var lines = port.Convert(EMEVD.Read(script.Write()), EMEVD.Game.Sekiro, id => id).Events[0].Instructions;
        Expect(lines[0] is { Bank: 2004, ID: 8 } && BitConverter.ToInt32(lines[0].ArgData, 0) == 10000
               && BitConverter.ToInt32(lines[0].ArgData, 4) == HitMaterials.ScriptedDropEffect,
            $"the 0 line sets the effect on the player: {lines[0].Bank}[{lines[0].ID}] {Convert.ToHexString(lines[0].ArgData)}");
        Expect(EventPort.IsNoOp(lines[1]), "the 1 line (5-8 m, mid-fall) stays a no-op so the effect lasts to the landing");
        Expect(EventPort.IsNoOp(lines[2]), "a line whose entity is passed in stays a no-op");
        Expect(port.Stats.ScriptedDrops == 1 && port.Stats.ToString().Contains("fog-wall drops made safe"), port.Stats.ToString());
    }
}
