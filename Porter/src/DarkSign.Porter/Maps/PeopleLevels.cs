using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The nine attributes DS3 gives a person, and what each game makes of them: health, focus, stamina, defences and resistances
/// to ailments, which are in nobody's NpcParam row. The functions are the same in both programs (DS3 1.15.2 / Elden Ring 2.7.2):
/// <list type="table">
/// <item>health +0x6350c0 / +0x688870: curve 100 of CalcCorrectGraph by vigor. Focus +0x635120 / +0x688940: curve 101 by attunement
/// or mind.</item>
/// <item>stamina +0x635180 / +0x6889d0: DS3 83 and up to 77 more by (endurance / 40)^1.4, 10 more from there to 99, no curve;
/// Elden Ring curve 104 by endurance.</item>
/// <item>defence against five kinds of damage +0x636520 / +0x6896e0: curve 102 by the sum of all nine attributes, and curves 130 to 135
/// by one of them.</item>
/// <item>resistance to ailments +0x636b20 / +0x689e40: curves 110 to 116 by the same sum, and 120 to 126 by one of them.</item>
/// </list>
/// The curves differ and so does which attribute counts for what (<see cref="Ds3"/>, <see cref="EldenRing"/>), and Elden Ring's people
/// have no vitality but still count the field it is in: 50 on most of them, 0 on others (CharaInitParam baseDurability, at 0xCB in both games).
/// Up to PR #708 a DS3 person kept their stand-in's: at DS3's 78 levels and 20 vitality that is 109 or 136 against blows where DS3 has
/// 132, 121 or 148 against magic where DS3 has 116, and 95 focus for 120. Only the health was DS3's (<see cref="PeopleStats"/>).
/// </summary>
public sealed record PeopleLevels(int Vigor, int Attunement, int Endurance, int Vitality, int Strength, int Dexterity, int Intelligence, int Faith, int Luck)
{
    /// <summary>What an effect can multiply, with its Elden Ring field, in the order of <see cref="Ds3"/> and <see cref="EldenRing"/>.</summary>
    public static readonly string[] Fields =
    [
        "maxHpRate", "maxMpRate", "maxStaminaRate",
        "physicsDiffenceRate", "magicDiffenceRate", "fireDiffenceRate", "thunderDiffenceRate", "darkDiffenceRate",
        "registPoizonChangeRate", "registDiseaseChangeRate", "registBloodChangeRate", "registCurseChangeRate", "registFreezeChangeRate",
    ];

    /// <summary>The first ones, health, focus and stamina, come from one attribute and one curve each, the curves DS3's in a DS3 run.</summary>
    public const int ByOneCurve = 3;

    /// <summary>What the levels count for together: every attribute alike in both programs (nine weights of 1).</summary>
    public int Sum => Vigor + Attunement + Endurance + Vitality + Strength + Dexterity + Intelligence + Faith + Luck;

    /// <summary>These levels in DS3, one value per field of <see cref="Fields"/>.</summary>
    public double[] Ds3(PARAM graphs)
    {
        double defence = Curve(graphs, 102, Sum);
        double Resistance(int kind, int attribute) => Math.Floor(Curve(graphs, 120 + kind, attribute) + Curve(graphs, 110 + kind, Sum));
        return
        [
            Math.Floor(Curve(graphs, 100, Vigor)), Math.Floor(Curve(graphs, 101, Attunement)), Ds3Stamina(Endurance),
            Math.Floor(Curve(graphs, 130, Strength) + Curve(graphs, 131, Vitality) + defence), Math.Floor(Curve(graphs, 132, Intelligence) + defence),
            Math.Floor(Curve(graphs, 133, Strength) + defence), Math.Floor(Curve(graphs, 134, Endurance) + defence), Math.Floor(Curve(graphs, 135, Faith) + defence),
            Resistance(0, Vitality), Resistance(1, Vitality), Resistance(2, Endurance), Resistance(3, Luck), Resistance(4, Vigor),
        ];
    }

    /// <summary>The same levels in Elden Ring (attunement is its mind, luck its arcane).</summary>
    public double[] EldenRing(PARAM graphs)
    {
        double defence = Curve(graphs, 102, Sum);
        double Resistance(int kind, int attribute) => Math.Floor(Curve(graphs, 120 + kind, attribute) + Curve(graphs, 110 + kind, Sum));
        return
        [
            Math.Floor(Curve(graphs, 100, Vigor)), Math.Floor(Curve(graphs, 101, Attunement)), Math.Floor(Curve(graphs, 104, Endurance)),
            Math.Floor(Curve(graphs, 130, Strength) + defence), Math.Floor(Curve(graphs, 132, Intelligence) + defence),
            Math.Floor(Curve(graphs, 133, Vigor) + defence), Math.Floor(defence), Math.Floor(Curve(graphs, 135, Luck) + defence),
            Resistance(0, Vigor), Resistance(1, Vigor), Resistance(2, Endurance), Resistance(6, Luck), Resistance(3, Endurance),
        ];
    }

    /// <summary>What DS3 has of each value for one of Elden Ring's; 1 where a curve can't be read.</summary>
    public double[] Rates(PARAM? erGraphs, PARAM? ds3Graphs)
    {
        if (erGraphs is null || ds3Graphs is null)
            return [.. Fields.Select(_ => 1d)];
        return [.. Ds3(ds3Graphs).Zip(EldenRing(erGraphs), (ds3, er) => ds3 > 0 && er > 0 ? ds3 / er : 1)];
    }

    /// <summary>DS3's stamina at an endurance; the numbers stand in its program's data (+0x456ce3c).</summary>
    public static int Ds3Stamina(int endurance) =>
        Math.Clamp((int)(83 + 77 * Math.Pow(Math.Max(0, endurance) / 40d, 1.4)), 83, 160) + (endurance > 40 ? (int)((endurance - 40) / 59d * 10) : 0);

    /// <summary>The same as a curve of CalcCorrectGraph, the way both programs read one (<see cref="Curve"/>).</summary>
    public static readonly IReadOnlyDictionary<string, double> Ds3StaminaCurve = new (double Endurance, double Stamina, double Bend)[]
        { (0, 83, 1.4), (40, 160, 1), (60, 160 + 200 / 59d, 1), (80, 160 + 400 / 59d, 1), (99, 170, 1) }
        .SelectMany((p, i) => new[] { ("stageMaxVal" + i, p.Endurance), ("stageMaxGrowVal" + i, p.Stamina), ("adjPt_maxGrowVal" + i, p.Bend) })
        .ToDictionary(p => p.Item1, p => p.Item2);

    /// <summary>A curve of CalcCorrectGraph at a value, as both programs work it out; NaN when it can't be read.</summary>
    public static double Curve(PARAM? graphs, int id, double at)
    {
        if (graphs?[id] is not { } graph)
            return double.NaN;
        double Value(string field, int i) => ParamDefaults.Cell(graph, field + i)?.Value is { } v and not byte[] ? Convert.ToDouble(v) : double.NaN;
        for (int i = 0; i < 4; i++)
        {
            double from = Value("stageMaxVal", i), to = Value("stageMaxVal", i + 1);
            if (at > to && i < 3)
                continue;
            double low = Value("stageMaxGrowVal", i), high = Value("stageMaxGrowVal", i + 1), bend = Value("adjPt_maxGrowVal", i);
            double t = to > from ? Math.Clamp((at - from) / (to - from), 0, 1) : 1;
            t = bend > 0 ? Math.Pow(t, bend) : 1 - Math.Pow(1 - t, -bend);
            return low + (high - low) * t;
        }
        return double.NaN;
    }
}
