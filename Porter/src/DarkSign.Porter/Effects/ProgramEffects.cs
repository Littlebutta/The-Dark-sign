namespace DarkSign.Porter;

/// <summary>
/// Effects the program itself plays, by a number written in its code: no param, move or script names them, so nothing ported
/// can ask for DS3's. Both games play number 50 when an enemy's souls fly to the player who killed it (DS3 1.15.2 +0x87ed9d, Elden
/// Ring 2.7.2 +0x49bdb0: 50, or 51 where the souls are given by a script; 51 only plays 50), and both turn it from the
/// player towards the body the same way (DS3 +0x87edb0, Elden Ring +0x4b0890). DS3's is pale blue wisps, Elden Ring's golden.
/// <para>Both play number 300 on the player, and nobody else, for as long as they can be seen: a light without a flame that
/// goes along with them (DS3 +0x8755c7, Elden Ring +0x4a6e40). Both reach 2.5 m. DS3's hangs 1.3 m above the ground, 0.4 m
/// in front of the player, white with a touch of green, 0.3 strong with a highlight of 0.1: a DS3 frame of the Cathedral
/// has just that light there (2026-12-24, reports/effect-light-units). Elden Ring's is 0.2 strong, five times DS3's 0.3 by the
/// rule of the maps' lamps (<see cref="EffectStrength.LightOf"/>), less what the exposure takes off it (adaptation 1), sits
/// inside the body and glows in the air. No clock and no map changes either.</para>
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

    /// <summary>The light that goes along with the player.</summary>
    internal const int PlayerLight = 300;

    /// <summary>Where the player's light has to hang, over DS3's own place, in metres right, up and forward. Both games play it on
    /// dummy poly 203 of the player's body, turned the same way, but at rest DS3's is 0.5 m high and 0.5 m in front of the
    /// body, Elden Ring's 1.347 m high in the middle of it. DS3's effect hangs 0.75 m above and 0.1 m behind its own.</summary>
    private static readonly float[] PlayerLightMove = [0, 0.5f - 1.347f, 0.5f];

    /// <summary>What fxr-port.js moves (its map.move), by DS3 number.</summary>
    public static IReadOnlyDictionary<string, float[]> Moves { get; } = new Dictionary<string, float[]> { [$"{PlayerLight}"] = PlayerLightMove };

    /// <summary>The DS3 effects to convert.</summary>
    public static IEnumerable<int> Wanted => [Souls, ScriptedSouls, PlayerLight];

    /// <summary>The list's lines: the souls when both their effects were converted, the player's light when its effect was, the
    /// wet look and the falls when their rows are in.</summary>
    public static IReadOnlyList<string> Lines(IReadOnlyDictionary<int, int> converted, bool wetLook, bool falls)
    {
        var lines = new List<string>();
        if (HasSouls(converted))
            lines.Add($"souls\t{converted[Souls]}");
        if (converted.TryGetValue(PlayerLight, out int light))
            lines.Add($"player light\t{light}");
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
        return (HasSouls(converted) ? $"effects: in a DS3 run souls fly to the player as DS3's pale wisps (f{converted[Souls]})"
                : "effects: DS3's souls flying to the player weren't converted; a DS3 run shows Elden Ring's golden ones")
            + (converted.TryGetValue(PlayerLight, out int light) ? $"; the light that goes along with the player is DS3's (f{light})"
                : "; DS3's light that goes along with the player wasn't converted, Elden Ring's stays");
    }
}
