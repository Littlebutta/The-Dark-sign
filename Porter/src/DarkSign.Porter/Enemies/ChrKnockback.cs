using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// How long a hit slides a character back. NpcParam's knockbackParamId names a row of KnockBackParam in both games, which
/// holds, per kind of blow and of guarded blow, how long the character keeps its speed and how long it takes to stop.
/// <para>Every DS3 character uses DS3's row 0 ("Generic") and every Elden Ring one uses Elden Ring's row 0, but the two rows
/// differ: Elden Ring holds the speed for 0.06 s after any blow, DS3 for 0.01 to 0.05 s by the blow's size, and a middle blow
/// brakes over 0.69 s in DS3 and 0.42 s in Elden Ring. Copying the number gave ported enemies Elden Ring's slides.</para>
/// <para>Elden Ring still ships DS3's generic values under another number (21), so the row is found by its values.</para>
/// </summary>
public static class ChrKnockback
{
    public const string ParamName = "KnockBackParam";
    private const string Field = "knockbackParamId";

    /// <summary>DS3's row number to the Elden Ring row with the same values; a number missing here has none.</summary>
    public static IReadOnlyDictionary<int, int> Match(PARAM? er, PARAM? ds3)
    {
        var rows = new Dictionary<int, int>();
        foreach (var from in ds3?.Rows ?? [])
            // NpcParam holds the number in one byte.
            if (er?.Rows.Where(r => r.ID is >= 0 and <= byte.MaxValue && Same(from, r)).OrderBy(r => r.ID != from.ID).ThenBy(r => r.ID).FirstOrDefault() is { } row)
                rows[from.ID] = row.ID;
        return rows;
    }

    /// <summary>The line for the build log.</summary>
    public static string Report(PARAM? er, PARAM? ds3, IReadOnlyDictionary<int, int> rows) =>
        er is null || ds3 is null ? $"FAIL knockback: no {ParamName} in {(er is null ? "Elden Ring" : "DS3")}'s params; hits slide ported characters as they slide Elden Ring's"
        : !rows.ContainsKey(0) ? $"FAIL knockback: no Elden Ring {ParamName} row has the values of DS3's row 0; hits slide ported characters as they slide Elden Ring's"
        : $"knockback: DS3's {ParamName} rows are Elden Ring's {string.Join(", ", rows.OrderBy(p => p.Key).Select(p => $"{p.Value} (DS3 {p.Key})"))}";

    /// <summary>Gives a ported character the row with DS3's values. True when there is one.</summary>
    public static bool Point(IReadOnlyDictionary<int, int>? rows, PARAM.Row ds3Npc, PARAM.Row npc)
    {
        if (rows is null || !rows.TryGetValue(ParamDefaults.Int(ds3Npc, Field), out int row))
            return false;
        ParamDefaults.Set(npc, Field, row);
        return true;
    }

    /// <summary>Whether both rows have the same times. The names differ in upper and lower case only.</summary>
    private static bool Same(PARAM.Row ds3, PARAM.Row er)
    {
        var times = ds3.Cells.Where(c => c.Value is float).ToList();
        return times.Count > 0 && times.All(c => er.Cells.FirstOrDefault(e => string.Equals(e.Def.InternalName, c.Def.InternalName, StringComparison.OrdinalIgnoreCase))
            is { Value: float value } && Math.Abs(value - (float)c.Value) < 0.0005f);
    }
}
