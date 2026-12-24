using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The noise an attack makes that enemies hear (AiSoundParam), named by the attack row: one for the swing
/// (DS3 spawnAiSoundId, Elden Ring AppearAiSoundId) and one for the hit (HitAiSoundId). Both games ship the table with
/// other distances under the same numbers:
/// <list type="table">
/// <item>DS3: every weapon swings with 2030 (8 m) and hits with 2130 (10 m), an arrow 2200 (2 m) and 2300 (4 m).</item>
/// <item>Elden Ring: weapons swing with 2100 (4 m) and hit with 2010 (12 m); 2030 is what a spell's hit makes, 20 m, and
/// 2130 is 15 m. It has no 2300.</item>
/// </list>
/// DS3's attacks kept their numbers, so every swing of a ported weapon was heard 20 m away, two and a half times as far
/// as in DS3, and a fight drew in everyone around. They now name rows of their own with DS3's distances.
/// </summary>
public static class AttackNoise
{
    /// <summary>DS3's rows are this + their DS3 ID in Elden Ring's table.</summary>
    public const int FirstNewId = 2_000_000;
    public const string Param = "AiSoundParam";
    /// <summary>DS3 InterestCategory and Elden Ring rank, the same numbers in both games' ai_define.lua: 0 normal, 1 important.</summary>
    private const int Important = 1;

    /// <summary>
    /// The Elden Ring row for a DS3 noise, made on first use; 0 (no noise) for none, or for one neither table has. The
    /// lures (rank 2 and up: a thrown skull, an illusion) keep their number: Elden Ring has them with the same reach, and
    /// tells apart whom each one draws.
    /// </summary>
    public static int Port(PARAM? er, PARAM? ds3, int ds3Id)
    {
        if (ds3Id <= 0)
            return 0;
        if (er is null)
            return ds3Id;
        var same = er[ds3Id];
        if (ds3?[ds3Id] is not { } source || Ds3(source, "InterestCategory") is not { } rank || Convert.ToInt32(rank) > Important)
            return same is null ? 0 : ds3Id;
        int id = FirstNewId + ds3Id;
        if (er[id] is not null)
            return id;
        // What DS3 has no field for (how loud it is, how long it is remembered, which of two noises wins) as in Elden
        // Ring's row of that number, or in its row 0, which holds the usual values.
        var row = new PARAM.Row(id, $"[DS3] {source.Name}", er.AppliedParamdef);
        if ((same ?? er[0]) is { } usual)
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = usual.Cells[i].Value is byte[] b ? b.Clone() : usual.Cells[i].Value;
        foreach (var (from, to) in new[] { ("Radius", "radius"), ("lifeFrame", "lifeFrame"), ("bSpEffectEnable", "bSpEffectEnable"), ("Type", "type"), ("InterestCategory", "rank") })
            if (Ds3(source, from) is { } value)
                ParamDefaults.Set(row, to, Convert.ToDouble(value));
        // Who hears it: DS3 has one number (1 the other side, 2 its own, 3 both), Elden Ring a bit for each.
        int who = Convert.ToInt32(Ds3(source, "fakeTargetType") ?? 1);
        ParamDefaults.Set(row, "opposeTarget", who & 1);
        ParamDefaults.Set(row, "friendlyTarget", who >> 1 & 1);
        er.Rows.Add(row);
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return id;
    }

    // Paramdex's DS3 def writes the enum behind the name: "Type [AI_SOUND_RATE_TYPE]".
    private static object? Ds3(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Split(' ')[0].Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}
