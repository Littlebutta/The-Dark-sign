using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// How far away a character is drawn, casts its shadow and keeps its full detail. NpcParam's defaultLodParamId names a size
/// class in both games: 10 small, 11 medium, 12 large, 13 oversized, and in DS3 19 "never switch to a simpler model" (Wolnir,
/// Father Ariandel, the Greatwolf, Midir). DS3 reads its distances from LodParam, Elden Ring from PartsDrawParam (2.7.2
/// +0xcf1800, param 0x44), which also has the draw and shadow distance of the class.
/// <para>Up to the 24 December 2026 build a ported enemy kept the class of the Elden Ring enemy its row was copied from: 195 of
/// the 514 rows compared there had another one than DS3's. Vordt, Gundyr, the Crystal Sage and the Abyss Watchers dropped to
/// their simplest model at 20 m (DS3: 50 m) and lost their shadow at 60 m, and Midir changed models at 40 m.</para>
/// <para>The classes' distances differ a little too (large: 30 and 50 m in DS3, 20 and 40 m in Elden Ring), so DS3's get rows of
/// their own: Elden Ring's row of that size with DS3's distances, and never drawn less far than DS3 does.</para>
/// </summary>
public static class ChrDetail
{
    public const string ParamName = "PartsDrawParam", Ds3ParamName = "LodParam";
    private const string Field = "defaultLodParamId";

    /// <summary>
    /// DS3's class, our row and Elden Ring's row of the same size. NpcParam holds the number in one signed byte, and up to 127
    /// Elden Ring leaves 91 to 99 free (its other rows are its own classes and map pieces). 71 is the tree women of Ariandel,
    /// 88 the Judicators; 15 is Elden Ring's biggest class.
    /// </summary>
    private static readonly (int Ds3, int Row, int Like)[] Classes = [(10, 91, 10), (11, 92, 11), (12, 93, 12), (13, 94, 13), (19, 95, 15), (71, 96, 11), (88, 97, 13)];

    private static readonly string[] Borders = ["lv01_BorderDist", "lv12_BorderDist"];

    /// <summary>Adds the rows (an earlier build's replaced); returns the line for the build log.</summary>
    public static string AddRows(PARAM? er, PARAM? ds3)
    {
        if (er is null || ds3 is null)
            return $"detail distances: no {(er is null ? ParamName : $"DS3 {Ds3ParamName}")}; ported characters keep their template's";
        if (Classes.Where(c => er[c.Row] is { } taken && !Ours(taken)).Select(c => c.Row).ToList() is { Count: > 0 } used)
            return $"FAIL detail distances: Elden Ring uses {ParamName} {string.Join(", ", used)} itself now; ported characters keep their template's";
        er.Rows.RemoveAll(r => Classes.Any(c => c.Row == r.ID));
        var added = new List<string>();
        foreach (var (id, rowId, likeId) in Classes)
        {
            if (ds3[id] is not { } from || er[likeId] is not { } like)
                continue;
            var row = new PARAM.Row(rowId, $"[DS3] detail {id}", er.AppliedParamdef);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = like.Cells[i].Value is byte[] b ? b.Clone() : like.Cells[i].Value;
            foreach (var border in Borders)
                ParamDefaults.Set(row, border, Metres(from, border));
            // DS3's last border is where the character is gone.
            ParamDefaults.Set(row, "drawDist", Math.Max(Metres(like, "drawDist"), Metres(from, "lv23_BorderDist")));
            er.Rows.Add(row);
            added.Add($"{rowId} ({Metres(from, Borders[0]):0} and {Metres(from, Borders[1]):0} m)");
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"detail distances: DS3's size classes as {ParamName} {string.Join(", ", added)}";
    }

    /// <summary>
    /// Gives a ported character DS3's class. DS3's -1 (its people, helpers that show nothing, Gael and some of the Ringed
    /// City's enemies) says no size, so the template's stays; where that is -1 too it gets the medium one, because Elden Ring
    /// then takes its row 8, whose shadow is gone at 1 m (Havel in Archdragon Peak). True when it was set.
    /// </summary>
    public static bool Point(PARAM? er, PARAM.Row ds3Npc, PARAM.Row npc)
    {
        int size = ParamDefaults.Int(ds3Npc, Field);
        if (size == -1 && ParamDefaults.Int(npc, Field) == -1)
            size = 11;
        if (Classes.FirstOrDefault(c => c.Ds3 == size) is not { Row: > 0 } own || er?[own.Row] is not { } row || !Ours(row))
            return false;
        ParamDefaults.Set(npc, Field, own.Row);
        return true;
    }

    private static bool Ours(PARAM.Row row) => row.Name?.StartsWith("[DS3]", StringComparison.Ordinal) == true;

    private static double Metres(PARAM.Row row, string field) => Convert.ToDouble(ParamDefaults.Cell(row, field)?.Value ?? 0f);
}
