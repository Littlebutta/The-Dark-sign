using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// What a fall costs the player. Both games work it out the same way (DS3 1.15.2 +0x634bc0, Elden Ring 2.7.2 +0x688030): four
/// curves of CalcCorrectGraph, rows 210-213, give a share of all health by the height, and what the equipment load, one
/// attribute and dexterity make of it. The curves differ, and so does the height below which a fall hurts nobody:
/// <list type="table">
/// <item>DS3: from 5 m on; 8% at 5 m, 15% at 8 m, 50% at 12 m, 90% at 16 m, death at 20 m. A light load, vitality and dexterity
/// soften it.</item>
/// <item>Elden Ring: from 16 m on; 30% at 16 m, death at 20 m. Only a heavy load and dexterity count.</item>
/// </list>
/// <para>Enemies have a rule of their own in both: (height / 15 m)^1.8 of their health in DS3 (+0x634b30), (height / 30 m)^1.8 in
/// Elden Ring (+0x687fa0), less what their NpcParam row takes off (three quarters for most; carried over by the enemy port), and in
/// Elden Ring nothing below its 16 m either. So an enemy led off a 16 m ledge lost 28% of its health in DS3 and none in the port.</para>
/// <para>Elden Ring's own worlds keep its curves: DS3's go in under numbers of their own, and the test menu's DLL has the program
/// use them, DS3's two heights, and endurance for DS3's vitality while a DS3 run is on (TestMenu/src/engineeffects.c).</para>
/// </summary>
public static class FallCurves
{
    /// <summary>The param both games keep the curves in, and the first of the four rows.</summary>
    public const string Table = "CalcCorrectGraph";
    private const int First = 210, Count = 4;

    /// <summary>DS3's first row in Elden Ring's param; the DLL reads it from the list.</summary>
    internal const int Ported = 900_210;

    private static readonly string[] Names = ["by height", "by equipment load", "by vitality (endurance)", "by dexterity"];

    /// <summary>The line of the DLL's list (<see cref="ProgramEffects.FileName"/>).</summary>
    public static string ListLine => $"falls\t{Ported}";

    /// <summary>Adds DS3's curves (an earlier build's replaced). True when all four are in; the log line either way.</summary>
    public static (bool Added, string Log) AddRows(PARAM? er, PARAM? ds3)
    {
        const string kept = "falls hurt as in Elden Ring, from 16 m on";
        if (er is null || ds3 is null)
            return (false, $"FAIL falls: {(er is null ? "Elden Ring" : "DS3")} has no {Table}; {kept}");
        er.Rows.RemoveAll(r => r.ID is >= Ported and < Ported + Count);
        if (Enumerable.Range(First, Count).Where(id => ds3[id] is null).ToList() is { Count: > 0 } missing)
            return (false, $"FAIL falls: DS3's {Table} has no row {string.Join(", ", missing)}; {kept}");
        var points = Enumerable.Range(0, 5).SelectMany(i => new[] { $"stageMaxVal{i}", $"stageMaxGrowVal{i}", $"adjPt_maxGrowVal{i}" }).ToList();
        for (int i = 0; i < Count; i++)
        {
            var row = new PARAM.Row(Ported + i, $"[DS3] Fall damage {Names[i]}", er.AppliedParamdef);
            foreach (var field in points)
                ParamDefaults.Copy(ds3[First + i]!, field, row, field);
            er.Rows.Add(row);
        }
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return (true, $"falls: in a DS3 run they hurt from 5 m on, as in DS3 ({Table} {Ported}-{Ported + Count - 1}); Elden Ring's own worlds keep its 16 m");
    }
}
