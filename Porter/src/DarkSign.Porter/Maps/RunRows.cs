using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Param rows Elden Ring's program picks by a number in its code, so no ported script, map or character can name DS3's
/// instead (compared 2026-12-25, Elden Ring 2.7.2 and DS3 1.15.2):
/// <list type="bullet">
/// <item>the camera that follows the player (LockCamParam 0): 3.8 m back with a view of 48 degrees, DS3's 4 m and 43 degrees,
/// so the same room looks smaller and further away in Elden Ring; and row 1, the camera while a place for a summon is
/// picked;</item>
/// <item>how far a blow pushes the player (KnockBackParam 1, "For PC"): Elden Ring keeps the push for 0.09 s after any blow
/// and brakes it over 0.99 s after a middle one, DS3 over 0.59 s;</item>
/// <item>how long an enemy walks to a noise, or to where it lost its target, before it begins to forget (EnemyCommonParam 0): 30
/// seconds, where DS3's begins at once (<see cref="AiPort.SecondsOnTheWay"/>);</item>
/// <item>what the prompts at a bonfire, at the player's lost souls and at a summon sign say (ActionButtonParam 6100, 6101,
/// 1000, 2000 and 2001; the other prompts both games have say the same or belong to a map) and what stands over the picture when one is lit
/// (FeTextEffectParam 11): "LOST GRACE DISCOVERED";</item>
/// <item>what the player's vigor, mind and endurance give (CalcCorrectGraph 100, 101 and 104): 652 health for 20 vigor and 1,450 for 40,
/// where DS3 has 764 and 1,214, and 121 focus for 20 attunement where DS3 has 150;</item>
/// <item>the player's resistances to ailments, by the sum of all levels 15 lower than DS3's (92 for 107 at the start, so what DS3's
/// enemies build up poisoned, bled and froze after a seventh less), and the defence against magic and dark (curves 110 to 113, 116, 126,
/// 132 and 135), by intelligence and arcane up to 27 points higher than DS3's by intelligence and faith. The defence by the sum of all
/// levels (102) stays: DS3's is lower past level 80, but counts vitality and endurance too, which Elden Ring's player lacks or has no
/// defence from;</item>
/// <item>what a gulp from a flask gives (<see cref="Flasks"/>);</item>
/// <item>how fast poison, bleeding and frost drain again, how long poise takes to come back, what a weapon too heavy for its owner costs
/// (<see cref="FixedRules"/>, from files of DS3 that aren't in its param tables).</item>
/// </list>
/// The rest are rows that other steps give two versions of, some thousand (<see cref="Pairs"/>): what the ported weapons gain by
/// attributes and upgrades, and what DS3's people need changed because of it. Up to PR #713 a DS3 run had Elden Ring's numbers for all of
/// it: a weapon at +10 with 40 points hit an eighth harder than in DS3, one with 60 a fifth.
/// Elden Ring's own worlds keep theirs. DS3's values go into the same params under numbers of their own, and both numbers into
/// a list for the test menu's DLL, which lays the one row over the other while a DS3 run is on (TestMenu/src/runrows.c).
/// </summary>
public static class RunRows
{
    /// <summary>The list the DLL reads, one line a row: the param's type, Elden Ring's row, the row with DS3's values, what it is.</summary>
    public const string FileName = "darksign_run_rows.tsv";

    /// <summary>DS3's version of a row is this far from it.</summary>
    public const int Base = LockCams.Base;

    /// <summary>A row with DS3's values; Words: Elden Ring's row with these words of DS3's instead of all of DS3's values;
    /// Values: Elden Ring's row with these; From: the number of DS3's row, where it is another.</summary>
    public sealed record Swap(string Param, int Row, string What, string? Words = null, string? TextFile = null, IReadOnlyDictionary<string, double>? Values = null, int From = -1)
    {
        public int Source => Base + Row;
        public int Ds3Row => From >= 0 ? From : Row;
        public int TextId => MapText.Base + Row;
    }

    private const string Prompts = "ActionButtonText", Prompt = "ActionButtonParam";

    public static readonly IReadOnlyList<Swap> All =
    [
        new("LockCamParam", 0, "camera"),
        new("LockCamParam", 1, "camera for a summon's place"),
        new("KnockBackParam", 1, "how far a blow pushes the player"),
        // Rules for all enemies. Elden Ring's third (searchTargetTryApproachTime) is for its search, which DS3's enemies don't do.
        new("EnemyCommonParam", 0, "how long an enemy goes after a noise", Values: new Dictionary<string, double>
            { ["soundTargetTryApproachTime"] = AiPort.SecondsOnTheWay, ["memoryTargetTryApproachTime"] = AiPort.SecondsOnTheWay }),
        new(Prompt, 1000, "prompt at lost souls", "Recover lost souls", Prompts),
        new(Prompt, 2000, "prompt at a summon sign", "Touch summon sign", Prompts),
        new(Prompt, 2001, "prompt at a red summon sign", "Touch summon sign", Prompts),
        new(Prompt, 6100, "prompt at an unlit bonfire", "Light bonfire", Prompts),
        new(Prompt, 6101, "prompt at a lit bonfire", "Rest at bonfire", Prompts),
        new(Ds3Banners.ParamName, 11, "banner of a lit bonfire", "BONFIRE LIT", Ds3Banners.TextFile),
        new(Graphs, PeopleStats.HealthGraph, "health by vigor"),
        new(Graphs, 101, "focus by mind"),
        // DS3 has this one in its program, not in a table.
        new(Graphs, 104, "stamina by endurance", Values: PeopleLevels.Ds3StaminaCurve),
        new(Graphs, 132, "magic defence"),
        new(Graphs, 135, "dark defence"),
        new(Graphs, 110, "resistance to poison"),
        new(Graphs, 111, "resistance to toxic"),
        new(Graphs, 112, "resistance to bleeding"),
        new(Graphs, 113, "resistance to frost", From: 114),
        new(Graphs, 116, "resistance to curse", From: 113),
        new(Graphs, 126, "resistance to curse by luck", From: 123),
    ];

    private const string Graphs = "CalcCorrectGraph";

    /// <summary>Where the rows are that another step wrote together with DS3's version of them: a range of numbers of a param, and
    /// what they are. A row counts when the param has <see cref="Base"/> + its number too.</summary>
    public static readonly IReadOnlyList<(string Param, int First, int Last, string What)> Pairs =
    [
        (Graphs, WeaponCurves.First, WeaponCurves.Last, "weapons by attributes"),
        ("ReinforceParamWeapon", WeaponUpgrades.FirstType, short.MaxValue, "weapons by upgrades"),
        ("SpEffectParam", PeopleStats.LevelsBase, PeopleStats.LevelsBase + 999_999, "people's levels"),
        ("CharaInitParam", PeopleArmour.CharaInitBase, PeopleArmour.CharaInitBase + 999_999, "people's weapons"),
    ];

    /// <summary>Writes the rows with DS3's values (a second run writes the same) and returns the list's lines; a row that can't
    /// be made is left out with a note.</summary>
    public static List<string> AddRows(Func<string, PARAM?> er, Func<string, PARAM?> ds3, List<string> notes)
    {
        var lines = new List<string>();
        foreach (var swap in All)
        {
            bool ds3Row = swap.Words is null && swap.Values is null;
            var (param, from) = (er(swap.Param), ds3Row ? ds3(swap.Param) : null);
            var own = param?[swap.Row];
            var other = from?[swap.Ds3Row];
            if (param is null || own is null || ds3Row && other is null)
            {
                notes.Add($"{swap.What} stays Elden Ring's ({(own is null ? "Elden Ring" : "DS3")} has no {swap.Param} {(own is null ? swap.Row : swap.Ds3Row)})");
                continue;
            }
            var row = Version(param, own, other, swap, swap.Source);
            param.Rows.RemoveAll(r => r.ID == swap.Source);
            param.Rows.Add(row);
            param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            lines.Add(Line(param, swap.Row, swap.What));
        }
        int before = lines.Count;
        foreach (var (effect, field, value, what) in Flasks.Swaps(er, ds3))
            if (er("SpEffectParam") is { } effects && effects[effect] is { } own)
            {
                var row = MapSoundPlace.Copy(effects, own, Base + effect, $"[DS3] {what}");
                ParamDefaults.Set(row, field, value);
                effects.Rows.RemoveAll(r => r.ID == row.ID);
                effects.Rows.Add(row);
                effects.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
                lines.Add(Line(effects, effect, what));
            }
        if (lines.Count == before)
            notes.Add("what a flask gives stays Elden Ring's (one game's flasks weren't found)");
        foreach (var (name, first, last, what) in Pairs)
        {
            if (er(name) is not { } param)
                continue;
            var known = param.Rows.Select(r => r.ID).ToHashSet();
            var pairs = known.Where(id => id >= first && id <= last && known.Contains(Base + id)).Order().ToList();
            if (pairs.Count == 0)
                notes.Add($"{what} stay Elden Ring's (no {name} row has a version for a DS3 run)");
            lines.AddRange(pairs.Select(id => Line(param, id, what)));
        }
        return lines;
    }

    /// <summary>Elden Ring's row as a DS3 run has it, under this number.</summary>
    private static PARAM.Row Version(PARAM param, PARAM.Row own, PARAM.Row? other, Swap swap, int id)
    {
        var row = MapSoundPlace.Copy(param, own, id, $"[DS3] {swap.What}");
        if (other is not null)
            LockCams.TakeValues(row, other);
        else if (swap.Values is { } values)
            foreach (var (field, value) in values)
                ParamDefaults.Set(row, field, value);
        else
            row["textId"].Value = swap.TextId;
        return row;
    }

    /// <summary>Elden Ring's CalcCorrectGraph as the menu makes it in a DS3 run, for steps that work with what it says.</summary>
    public static PARAM CurvesInRun(PARAM er, PARAM? ds3)
    {
        var run = new PARAM { ParamType = er.ParamType, Rows = [] };
        run.ApplyParamdef(er.AppliedParamdef);
        foreach (var own in er.Rows)
            run.Rows.Add(All.FirstOrDefault(s => s.Param == Graphs && s.Row == own.ID) is { } swap && (swap.Values is not null || ds3?[swap.Ds3Row] is not null)
                ? Version(er, own, swap.Values is null ? ds3![swap.Ds3Row] : null, swap, own.ID) : own);
        return run;
    }

    private static string Line(PARAM param, int row, string what) => $"{param.ParamType}\t{row}\t{Base + row}\t{what}";

    /// <summary>The port-maps step, after everything else that writes these params.</summary>
    public static string Apply(PorterContext ctx, GameArchives er, GameArchives ds3Files)
    {
        var regulation = ActionButtons.LoadRegulation(ctx);
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3);
        var notes = new List<string>();
        var lines = AddRows(regulation.Get, ds3.Get, notes);
        List<string> told = [];
        var rules = FixedRules.AddRows(regulation.GetPlain,
            FixedRules.Files(FixedRules.Binders.Where(ds3Files.Contains).Select(b => BND4.Read(ds3Files.Read(b)))), told, notes);
        lines.AddRange(rules);
        regulation.Save(ctx.ModPath("regulation.bin"));
        foreach (var file in All.Where(s => s.TextFile is not null).GroupBy(s => s.TextFile!))
            MapText.AddTo(ctx, er, ActionButtons.ModMenu, file.Key, file.ToDictionary(s => s.TextId, s => s.Words!));
        File.WriteAllLines(ctx.ModPath(FileName), lines);
        return $"DS3 run rows: {lines.Count} rows hold DS3's values in a DS3 run ({string.Join(", ", lines.GroupBy(l => l.Split('\t')[3]).Select(g => g.Count() > 1 ? $"{g.Key}: {g.Count()}" : g.Key))})"
               + (rules.Count == 0 ? "" : $"{Environment.NewLine}  fixed rules, DS3's where the games differ: {(told.Count == 0 ? "nowhere" : string.Join(", ", told))}")
               + string.Concat(notes.Select(n => $"{Environment.NewLine}  FAIL {n}"));
    }
}
