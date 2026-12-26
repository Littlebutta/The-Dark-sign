namespace DarkSign.Porter;

/// <summary>
/// Effects the program itself plays, by a number written in its code: no param, move or script names them, so nothing ported
/// can ask for DS3's. Both games play number 50 when an enemy's souls fly to the player who killed it (DS3 1.15.2 +0x87ed9d, Elden
/// Ring 2.7.2 +0x49bdb0: 50, or 51 where the souls are given by a script; 51 only plays 50), and both turn it from the
/// player towards the body the same way (DS3 +0x87edb0, Elden Ring +0x4b0890). DS3's is pale blue wisps, Elden Ring's golden.
/// <para>Elden Ring's own worlds keep theirs: DS3's are converted under numbers of their own, listed here for the test menu's
/// DLL, which has the program use them while a DS3 run is on (TestMenu/src/engineeffects.c). The list also tells it to look up
/// DS3's colours of wet bodies (<see cref="WetLook"/>) and DS3's curves of what a fall costs (<see cref="FallCurves"/>).</para>
/// </summary>
public static class ProgramEffects
{
    /// <summary>The list the DLL reads: one line for each, "name, tab, number".</summary>
    public const string FileName = "darksign_engine_effects.tsv";

    /// <summary>DS3's souls flying to the player: the plain one and the one a script's reward plays, next to each other in both
    /// games, so the DLL needs only the first.</summary>
    internal const int Souls = 50, ScriptedSouls = 51;

    /// <summary>The DS3 effects to convert.</summary>
    public static IEnumerable<int> Wanted => [Souls, ScriptedSouls];

    /// <summary>The list's lines: the souls when both their effects were converted, the wet look and the falls when their rows
    /// are in.</summary>
    public static IReadOnlyList<string> Lines(IReadOnlyDictionary<int, int> converted, bool wetLook, bool falls)
    {
        var lines = new List<string>();
        if (HasSouls(converted))
            lines.Add($"souls\t{converted[Souls]}");
        if (wetLook)
            lines.Add(WetLook.ListLine);
        if (falls)
            lines.Add(FallCurves.ListLine);
        return lines;
    }

    private static bool HasSouls(IReadOnlyDictionary<int, int> converted) =>
        converted.TryGetValue(Souls, out var souls) && converted.TryGetValue(ScriptedSouls, out var scripted) && scripted == souls + 1;

    /// <summary>Writes the list, or removes an earlier build's when nothing goes in; returns the line for the build log.</summary>
    public static string Write(string path, IReadOnlyDictionary<int, int> converted, bool wetLook, bool falls)
    {
        var lines = Lines(converted, wetLook, falls);
        if (lines.Count == 0)
            File.Delete(path);
        else
            File.WriteAllLines(path, lines);
        return HasSouls(converted) ? $"effects: in a DS3 run souls fly to the player as DS3's pale wisps (f{converted[Souls]})"
            : "effects: DS3's souls flying to the player weren't converted; a DS3 run shows Elden Ring's golden ones";
    }
}
