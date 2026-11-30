using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> TriggerChecks()
    {
        yield return ("safe drops: DS3's no-fall-damage floors give Elden Ring's no-fall-damage SpEffect (stateInfo 266) for DS3's 0.3 s, in every NG+ column", SafeDropFloors);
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
        Expect(hit.Rows.Count(r => r.ID == HitMaterials.NoFallDamage) == 1 && sp.Rows.Count(r => r.ID == HitMaterials.NoFallDamageEffect) == 1, "a rerun keeps one of each");
    }
}
