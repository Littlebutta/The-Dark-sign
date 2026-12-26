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
/// <item>what the prompts at a bonfire, at the player's lost souls and at a summon sign say (ActionButtonParam 6100, 6101,
/// 1000, 2000 and 2001; the other prompts both games have say the same or belong to a map) and what stands over the picture when one is lit
/// (FeTextEffectParam 11): "LOST GRACE DISCOVERED".</item>
/// </list>
/// Elden Ring's own worlds keep theirs. DS3's values go into the same params under numbers of their own, and both numbers into
/// a list for the test menu's DLL, which lays the one row over the other while a DS3 run is on (TestMenu/src/runrows.c).
/// </summary>
public static class RunRows
{
    /// <summary>The list the DLL reads, one line a row: the param's type, Elden Ring's row, the row with DS3's values, what it is.</summary>
    public const string FileName = "darksign_run_rows.tsv";

    /// <summary>DS3's version of a row is this far from it.</summary>
    public const int Base = LockCams.Base;

    /// <summary>A row with DS3's values; Words: Elden Ring's row with these words of DS3's instead of all of DS3's values.</summary>
    public sealed record Swap(string Param, int Row, string What, string? Words = null, string? TextFile = null)
    {
        public int Source => Base + Row;
        public int TextId => MapText.Base + Row;
    }

    private const string Prompts = "ActionButtonText", Prompt = "ActionButtonParam";

    public static readonly IReadOnlyList<Swap> All =
    [
        new("LockCamParam", 0, "camera"),
        new("LockCamParam", 1, "camera for a summon's place"),
        new("KnockBackParam", 1, "how far a blow pushes the player"),
        new(Prompt, 1000, "prompt at lost souls", "Recover lost souls", Prompts),
        new(Prompt, 2000, "prompt at a summon sign", "Touch summon sign", Prompts),
        new(Prompt, 2001, "prompt at a red summon sign", "Touch summon sign", Prompts),
        new(Prompt, 6100, "prompt at an unlit bonfire", "Light bonfire", Prompts),
        new(Prompt, 6101, "prompt at a lit bonfire", "Rest at bonfire", Prompts),
        new(Ds3Banners.ParamName, 11, "banner of a lit bonfire", "BONFIRE LIT", Ds3Banners.TextFile),
    ];

    /// <summary>Writes the rows with DS3's values (a second run writes the same) and returns the list's lines; a row that can't
    /// be made is left out with a note.</summary>
    public static List<string> AddRows(Func<string, PARAM?> er, Func<string, PARAM?> ds3, List<string> notes)
    {
        var lines = new List<string>();
        foreach (var swap in All)
        {
            var (param, from) = (er(swap.Param), swap.Words is null ? ds3(swap.Param) : null);
            var own = param?[swap.Row];
            var other = from?[swap.Row];
            if (param is null || own is null || swap.Words is null && other is null)
            {
                notes.Add($"{swap.What} stays Elden Ring's ({(own is null ? "Elden Ring" : "DS3")} has no {swap.Param} {swap.Row})");
                continue;
            }
            var row = MapSoundPlace.Copy(param, own, swap.Source, $"[DS3] {swap.What}");
            if (other is not null)
                LockCams.TakeValues(row, other);
            else
                row["textId"].Value = swap.TextId;
            param.Rows.RemoveAll(r => r.ID == swap.Source);
            param.Rows.Add(row);
            param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            lines.Add($"{param.ParamType}\t{swap.Row}\t{swap.Source}\t{swap.What}");
        }
        return lines;
    }

    /// <summary>The port-maps step, after everything else that writes these params.</summary>
    public static string Apply(PorterContext ctx, GameArchives er)
    {
        var regulation = ActionButtons.LoadRegulation(ctx);
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3);
        var notes = new List<string>();
        var lines = AddRows(regulation.Get, ds3.Get, notes);
        regulation.Save(ctx.ModPath("regulation.bin"));
        foreach (var file in All.Where(s => s.TextFile is not null).GroupBy(s => s.TextFile!))
            MapText.AddTo(ctx, er, ActionButtons.ModMenu, file.Key, file.ToDictionary(s => s.TextId, s => s.Words!));
        File.WriteAllLines(ctx.ModPath(FileName), lines);
        return $"DS3 run rows: {lines.Count} of {All.Count} rows the program picks hold DS3's values in a DS3 run ({string.Join(", ", All.Select(s => s.What))})"
               + string.Concat(notes.Select(n => $"{Environment.NewLine}  FAIL {n}"));
    }
}
