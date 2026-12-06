using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's floor materials in Elden Ring. Every collision triangle names a hit material (fsnp primitive data
/// m_materialNameData: the HitMtrlParam row, plus a multiple of 100 for a variant: 143 is material 43), and both
/// games read it from their own HitMtrlParam: the footstep sound family, what the floor does to whoever stands on
/// it (a SpEffect), and whether a fall onto it hurts. The numbers were copied as they were, but the two tables part
/// ways for the rows that do something (both games' HitMtrlParam dumped 2026-11-22):
/// <list type="bullet">
/// <item>DS3 47 and 49 "No Fall Damage" (the floors under DS3's designed drops: the pit into the Demon Prince's arena)
/// are Elden Ring's 47 (forced slow walk, 4101) and 49 "Lake of Rot": a drop DS3 lets the player survive became deadly,
/// or slowed or rotted them. They become a row of our own (<see cref="NoFallDamage"/>).</item>
/// <item>DS3 48 "No Fall Damage - Poison" (DS3's poison swamp effect 4001, which Elden Ring has as "Poison Swamp")
/// becomes <see cref="NoFallDamagePoison"/>, the same with that effect on contact.</item>
/// <item>DS3 30 "Toxic" (no effect) is Elden Ring's 30 (SpEffect 4200); it becomes 37, which both games have as a
/// toxic floor with no effect of its own.</item>
/// </list>
/// How a DS3 floor saves a fall (DS3's HitMtrlParam, read from Data0.bdt 2026-11-30): rows 47, 48 and 49 give
/// whoever lands on them SpEffect 4080 for 0.3 s (stateInfo 266, "no fall damage"), in every NG+ cycle column too, as
/// well as setting disableFallDamage. Up to 1.0.792 our rows only set disableFallDamage, and Elden Ring reads nothing
/// from that flag: none of its own 53 rows sets it, and the player still died jumping into the Demon Prince's pit
/// (Devin, 2026-11-30). Elden Ring has stateInfo 266 itself (its SpEffect 4080, 180 s, and 8541, 6 s), so our rows
/// now give <see cref="NoFallDamageEffect"/>: a copy of Elden Ring's 4080 that lasts DS3's 0.3 s, so a fall after
/// leaving the floor hurts again. (DS3 also gives 4085, stateInfo 221, which Elden Ring has no row with; left out.)
/// The other rows keep their numbers: footsteps sound by the same families in both (stone, wood, soil, water depths),
/// and the water and poison swamp depths apply the same slow effects (4100, 4101) in both.
/// </summary>
public static class HitMaterials
{
    /// <summary>New HitMtrlParam rows (Elden Ring's end at 62).</summary>
    public const int NoFallDamage = 70, NoFallDamagePoison = 71;

    /// <summary>Our SpEffect row the no-fall-damage floors give: ported-SpEffect numbering (700,000,000 + DS3's 4080).</summary>
    public const int NoFallDamageEffect = 700_004_080;

    /// <summary>Elden Ring's own "no fall damage" SpEffect (stateInfo 266) the row of ours copies, and DS3's duration.</summary>
    private const int ErNoFallDamageEffect = 4080, NoFallDamageStateInfo = 266;
    private const float Ds3NoFallDamageSeconds = 0.3f;

    /// <summary>
    /// Our SpEffect row DS3's fog-wall drop lines give the player (<see cref="EventPort"/> 2004[59]): the same copy of
    /// 4080, long enough for the longest scripted drop (Midir's, about 190 m, some 7 s of falling) plus the walk from
    /// the 5 m line through the fog. Outside the ported-SpEffect ranges (700M + DS3 ID, rings 690M, 689,990,000).
    /// </summary>
    public const int ScriptedDropEffect = 689_980_000;
    public const float ScriptedDropSeconds = 20f;

    /// <summary>Elden Ring's row the new ones copy (Rock: a hard floor's footsteps) and DS3's poison floor effect.</summary>
    private const int TemplateRow = 2, PoisonSwampEffect = 4001;

    /// <summary>A DS3 triangle's hit material as Elden Ring's (the variant hundreds kept).</summary>
    public static uint Map(uint ds3)
    {
        uint variant = ds3 / 100 * 100, material = ds3 % 100;
        uint er = material switch
        {
            47 or 49 => NoFallDamage,
            48 => NoFallDamagePoison,
            30 => 37,
            _ => material,
        };
        return variant + er;
    }

    /// <summary>
    /// Adds the rows of our own to Elden Ring's HitMtrlParam and SpEffectParam (ours from an earlier run replaced);
    /// returns a log line.
    /// </summary>
    public static string AddRows(PARAM hitMtrl, PARAM spEffect)
    {
        string effectNote = AddNoFallDamageEffect(spEffect, NoFallDamageEffect, "[DS3] No Fall Damage (floor)", Ds3NoFallDamageSeconds);
        AddNoFallDamageEffect(spEffect, ScriptedDropEffect, "[DS3] No Fall Damage (fog-wall drop)", ScriptedDropSeconds);
        hitMtrl.Rows.RemoveAll(r => r.ID is NoFallDamage or NoFallDamagePoison);
        var template = hitMtrl[TemplateRow] ?? throw new InvalidDataException($"HitMtrlParam has no row {TemplateRow}");
        PARAM.Row Copy(int id, string name)
        {
            var row = new PARAM.Row(id, name, hitMtrl.AppliedParamdef);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
            Set(row, "disableFallDamage", 1);
            return row;
        }
        // DS3's columns: 47/49 give 4080 in slot 0, 48 gives its poison in slot 0 and 4080 in slot 1.
        var plain = Copy(NoFallDamage, "[DS3] No Fall Damage");
        SetEffect(plain, 0, NoFallDamageEffect);
        var poison = Copy(NoFallDamagePoison, "[DS3] No Fall Damage - Poison");
        SetEffect(poison, 0, PoisonSwampEffect);
        SetEffect(poison, 1, NoFallDamageEffect);
        hitMtrl.Rows.Add(plain);
        hitMtrl.Rows.Add(poison);
        hitMtrl.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"hit materials: DS3's no-fall-damage floors (47, 49) as row {NoFallDamage}, its poison one (48) as {NoFallDamagePoison}, " +
               $"both giving SpEffect {NoFallDamageEffect} on landing ({effectNote}); its toxic 30 as 37; " +
               $"fog-wall drops (2004[59]) give {ScriptedDropEffect}, the same lasting {ScriptedDropSeconds} s";
    }

    /// <summary>A hit-material effect slot (0 or 1), in its base column and every NG+ cycle column (ClearCount_2..8).</summary>
    private static void SetEffect(PARAM.Row row, int slot, int effect)
    {
        foreach (var cell in row.Cells)
        {
            var name = cell.Def.InternalName;
            if (name == $"spEffectIdOnHit{slot}" || name.StartsWith($"spEffectIdOnHit{slot}_ClearCount_", StringComparison.Ordinal))
                cell.Value = Convert.ChangeType(effect, cell.Value!.GetType());
        }
    }

    /// <summary>A copy of Elden Ring's no-fall-damage SpEffect lasting <paramref name="seconds"/> (replaced on every run).</summary>
    private static string AddNoFallDamageEffect(PARAM spEffect, int id, string name, float seconds)
    {
        var er = spEffect[ErNoFallDamageEffect] ?? throw new InvalidDataException($"SpEffectParam has no row {ErNoFallDamageEffect}");
        if (Convert.ToInt32(er["stateInfo"].Value) != NoFallDamageStateInfo)
            throw new InvalidDataException($"Elden Ring's SpEffect {ErNoFallDamageEffect} is no longer stateInfo {NoFallDamageStateInfo} (no fall damage)");
        spEffect.Rows.RemoveAll(r => r.ID == id);
        var row = new PARAM.Row(id, name, spEffect.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = er.Cells[i].Value is byte[] b ? b.Clone() : er.Cells[i].Value;
        row["effectEndurance"].Value = seconds;
        spEffect.Rows.Add(row);
        spEffect.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"a copy of Elden Ring's {ErNoFallDamageEffect} (stateInfo {NoFallDamageStateInfo}) lasting {seconds} s";
    }

    private static void Set(PARAM.Row row, string field, int value)
    {
        if (row.Cells.FirstOrDefault(c => c.Def.InternalName == field) is { Value: { } v } cell)
            cell.Value = Convert.ChangeType(value, v.GetType());
    }
}
