using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How much of a weapon's scaling an attribute gives, point by point. For each kind of damage and for poison and bleed a weapon
/// names a curve by a bare number of one byte (its correctType fields), a row of CalcCorrectGraph in both programs (DS3 1.15.2
/// +0x6420c0, Elden Ring 2.7.2 +0x691b70). The numbers look alike and the curves don't: number 0, most weapons', gives 75 % at 40
/// points in DS3 and 54 % in Elden Ring, whose attributes go on giving to 80; number 4 (elements) 85 % and 67 %. DS3's catalysts
/// name five curves, a different one for dark, their Elden Ring template one.
/// <para>
/// A ported weapon has Elden Ring's curves as long as Elden Ring's worlds are played, and DS3's in a DS3 run: each pair gets a
/// number of its own (<see cref="First"/> up) that holds Elden Ring's curve, and DS3's stands at <see cref="RunRows.Base"/> + it,
/// which the menu lays over it for the run (<see cref="RunRows"/>). Only together with the upgrades' strength
/// (<see cref="WeaponUpgrades"/>), which makes up for the slower curves in Elden Ring.
/// </para>
/// </summary>
public sealed class WeaponCurves(PARAM? ds3, PARAM? er)
{
    /// <summary>Free numbers in Elden Ring's CalcCorrectGraph that fit the byte.</summary>
    public const int First = 230, Last = 255;

    /// <summary>A weapon's fields that name a curve: five kinds of damage in the order of <see cref="ScalingStats"/>, then poison
    /// and bleed. DS3's row is Elden Ring's four bytes earlier, so its fields without a name are named by their place.</summary>
    internal static readonly (string Ds3, string Er)[] Fields =
    [
        ("correctType", "correctType_Physics"), ("Unk21", "correctType_Magic"), ("Unk22", "correctType_Fire"), ("Unk23", "correctType_Thunder"),
        ("Unk26", "correctType_Dark"), ("AtkThrowEscapeA", "correctType_Poison"), ("AtkThrowEscapeB", "correctType_Blood"),
    ];

    /// <summary>Elden Ring's curve on an affinity -> DS3's for the same gem: 0 none, 1 heavy, 2 keen or sharp, 4 the elements,
    /// 8 quality or refined; 7 is a second one for heavy weapons, 6 what poison and bleed rise by.</summary>
    private static readonly Dictionary<int, int> Gems = new() { [0] = 0, [1] = 1, [2] = 2, [4] = 4, [6] = 7, [7] = 1, [8] = 8 };

    private static readonly string[] Points = [.. new[] { "stageMaxVal", "stageMaxGrowVal", "adjPt_maxGrowVal" }.SelectMany(f => Enumerable.Range(0, 5).Select(i => f + i))];

    /// <summary>Curves with a number of their own, and those that found none free.</summary>
    public int Added { get; private set; }
    public int NoRoom { get; private set; }

    /// <summary>The number for a weapon that has Elden Ring's curve <paramref name="erType"/> and in a DS3 run DS3's
    /// <paramref name="ds3Type"/>: Elden Ring's own where both are the same, or where one is missing.</summary>
    public int Pair(int erType, int ds3Type)
    {
        if (er?[erType] is not { } own || ds3?[ds3Type] is not { } other || Same(own, other))
            return erType;
        for (int id = First; id <= Last; id++)
        {
            if (er[id] is { } taken)
            {
                if (Same(taken, own) && er[RunRows.Base + id] is { } run && Same(run, other))
                    return id;
                continue;
            }
            er.Rows.Add(PeopleArmour.CopyRow(er, own, id, $"[DS3 port] Elden Ring's curve {erType}, DS3's {ds3Type} in a DS3 run"));
            var twin = PeopleArmour.CopyRow(er, own, RunRows.Base + id, $"[DS3] curve {ds3Type}");
            foreach (var point in Points)
                ParamDefaults.Copy(other, point, twin, point);
            er.Rows.Add(twin);
            er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            Added++;
            return id;
        }
        NoRoom++;
        return erType;
    }

    /// <summary>The curves of a ported weapon's standard row. <paramref name="kinds"/>: which of DS3's kinds of damage each of the
    /// five goes by (<see cref="ScalingStats.KindsOf"/>).</summary>
    public void Standard(PARAM.Row ds3Weapon, PARAM.Row weapon, IReadOnlyList<int>? kinds = null)
    {
        for (int i = 0; i < Fields.Length; i++)
            Put(weapon, Fields[i].Er, ParamDefaults.Int(ds3Weapon, Fields[kinds is not null && i < kinds.Count ? kinds[i] : i].Ds3));
    }

    /// <summary>The curves of an affinity's row: DS3's for the gem that does the same.</summary>
    public void Affinity(PARAM.Row weapon)
    {
        foreach (var (_, field) in Fields)
            if (Gems.TryGetValue(ParamDefaults.Int(weapon, field), out var ds3Type))
                Put(weapon, field, ds3Type);
    }

    private void Put(PARAM.Row weapon, string field, int ds3Type)
    {
        int had = ParamDefaults.Int(weapon, field), id = Pair(had, ds3Type);
        if (id != had)
            ParamDefaults.Set(weapon, field, id);
    }

    private static bool Same(PARAM.Row a, PARAM.Row b) =>
        Points.All(p => Math.Abs(Convert.ToDouble(ParamDefaults.Cell(a, p)?.Value ?? 0) - Convert.ToDouble(ParamDefaults.Cell(b, p)?.Value ?? 0)) < 1e-3);

    /// <summary>Offline checks (part of effects-selftest).</summary>
    public static void SelfTest(Action<bool, string> check)
    {
        static PARAM Param(params (string Name, PARAMDEF.DefType Type)[] fields)
        {
            var def = new PARAMDEF();
            foreach (var (name, type) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, type, name));
            var param = new PARAM { Rows = [] };
            param.ApplyParamdef(def);
            return param;
        }
        static PARAM Graphs(params (int Id, double At40)[] curves)
        {
            var param = Param([.. Points.Select(p => (p, PARAMDEF.DefType.f32))]);
            foreach (var (id, at40) in curves)
            {
                var row = new PARAM.Row(id, "", param.AppliedParamdef);
                row["stageMaxVal1"].Value = 40f;
                row["stageMaxGrowVal1"].Value = (float)at40;
                param.Rows.Add(row);
            }
            return param;
        }
        var ds3Graphs = Graphs((0, 75), (4, 85), (7, 70), (12, 80), (16, 53));
        var erGraphs = Graphs((0, 54), (4, 67), (6, 59), (12, 80));
        var curves = new WeaponCurves(ds3Graphs, erGraphs);
        int first = curves.Pair(0, 0);
        check(first == First && curves.Pair(0, 0) == first && curves.Pair(0, 16) == First + 1 && curves.Added == 2
              && (float)erGraphs[first]!["stageMaxGrowVal1"].Value == 54 && (float)erGraphs[RunRows.Base + first]!["stageMaxGrowVal1"].Value == 75,
            "weapon curves: a pair gets one number, Elden Ring's curve under it and DS3's as its version for a DS3 run");
        check(curves.Pair(12, 12) == 12 && curves.Pair(0, 99) == 0, "weapon curves: a curve both games have, or one DS3 lacks, keeps Elden Ring's number");
        check(new WeaponCurves(ds3Graphs, erGraphs).Pair(0, 16) == First + 1, "weapon curves: a later step finds the numbers an earlier one gave");
        var weapons = Param([.. Fields.Select(f => (f.Er, PARAMDEF.DefType.u8))]);
        var ds3Weapons = Param([.. Fields.Select(f => (f.Ds3, PARAMDEF.DefType.u8))]);
        var from = new PARAM.Row(1, "", ds3Weapons.AppliedParamdef);
        (from["correctType"].Value, from["Unk21"].Value, from["Unk26"].Value, from["AtkThrowEscapeA"].Value) = ((byte)0, (byte)16, (byte)4, (byte)7);
        PARAM.Row Weapon() { var row = new PARAM.Row(2, "", weapons.AppliedParamdef); row["correctType_Poison"].Value = (byte)6; return row; }
        int Curve(PARAM.Row row, string field) => (int)(float)erGraphs[RunRows.Base + ParamDefaults.Int(row, field)]!["stageMaxGrowVal1"].Value;
        var staff = Weapon();
        curves.Standard(from, staff, [1, 1, 1, 1, 4]);
        check(Curve(staff, "correctType_Physics") == 53 && Curve(staff, "correctType_Thunder") == 53 && Curve(staff, "correctType_Dark") == 85 && Curve(staff, "correctType_Poison") == 70,
            "weapon curves: a catalyst goes by DS3's curve for its own kind of spell throughout, but for dark, and poison by DS3's");
        var gem = Weapon();
        gem["correctType_Fire"].Value = (byte)4;
        curves.Affinity(gem);
        check(Curve(gem, "correctType_Fire") == 85 && Curve(gem, "correctType_Physics") == 75 && Curve(gem, "correctType_Poison") == 70, "weapon curves: an affinity goes by DS3's curve for that gem");
        for (int i = First; i <= Last; i++)
            curves.Pair(i % 2 == 0 ? 0 : 4, 7);
        var full = new WeaponCurves(Graphs([.. Enumerable.Range(0, 40).Select(i => (i, 100d + i))]), erGraphs);
        for (int i = 0; i < 40; i++)
            full.Pair(0, i);
        check(full.NoRoom > 0 && full.Pair(0, 39) == 0, "weapon curves: with no number left a weapon keeps Elden Ring's curve and it is counted");
    }
}
