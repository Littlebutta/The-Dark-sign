using System.Globalization;
using System.Text.RegularExpressions;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How bright the port draws DS3's effects: one rule for every effect (weapons', spells', enemies', maps', cutscenes').
/// <para>
/// <b>The strength.</b> Both games draw an effect the same way (their sprite shaders, read 2026-12-24): colour and texture
/// squared, times the effect's own strength, added to or blended over the lit scene. DS3 then multiplies the whole picture
/// by its draw params' Yebis-ToneMapExposure (2.3 on the High Wall, 1.5 to 2.4 by map), so an effect of a brighter map is
/// drawn stronger in the port too: <c>DS3's exposure / 2^<see cref="DrawnExposure"/></c>, 0.87 of DS3's on the High Wall.
/// </para>
/// <para>
/// <b>It does not follow the port's exposure</b> (<see cref="MapAtmosphere.FixedExposure"/>), unlike the skies
/// (<see cref="MapUnlitLight"/>), the characters' glow (<see cref="Enemies.Ds3Glow"/>) and the fog. In game Elden Ring's
/// exposure does not reach effects: from 1.4 to 4.44 stops the same effect files draw the bonfires' and candles' flames no
/// brighter, while the stone round them gets 4 to 5 times as bright (reports/tone-curve, T44 and E44 against M, 24 Dec
/// 2026). The full build of that day divided them by 2^4.44 (0.129) and lost the Cathedral's haze, the High Wall's smoke,
/// the Painted World's snow and most flames; the lights the effects carry were cut the same and lit nothing.
/// So 0.87 is the strength seen to work at both exposures, not yet the one that is proven to be DS3's: if no exposure at
/// all reaches them, DS3's is its exposure times the film curve's gain (2.8). Elden Ring's frames of an effect's draw will
/// tell which. An earlier test had 13 bonfires closer to DS3 with every effect at 0.13 than at 1 (reports/haze), at 1.4
/// stops, where the scene round them was 7 times too dark.
/// </para>
/// <para>
/// <b>What takes it</b> (fxr-port.js, all 2,704 of DS3's common, DLC and map effects read): everything an effect draws in
/// its own light, that is every sprite, trail, line and particle, and effect models with an unlit or glowing material.
/// Not a heat shimmer or a blur (they draw the scene itself; dimmed, a shimmer is a black square), not a Multiply layer
/// (a filter over the scene), and not a model with lit materials only (S[ARSN]: rubble, bones, 117 of the 146 materials
/// of DS3's effect models), which the scene's light lights already.
/// </para>
/// <para>
/// <b>The lights an effect carries</b> light the scene as a map's lamps do, so they take the lamps' strength and not
/// this one (<see cref="LightOf"/>).
/// </para>
/// <para>
/// <b>Elden Ring's own effects</b> (the player's vanilla spells, fire and hits) are not touched.
/// </para>
/// </summary>
public static partial class EffectStrength
{
    /// <summary>The exposure, in stops, that effects are written for: the port's when their strength was set and seen in game.
    /// Not the map's (class summary).</summary>
    public const float DrawnExposure = 1.4f;

    /// <summary>The strength of an effect over DS3's, for a DS3 map's exposure (null: the High Wall's, for an effect that
    /// shows on any map).</summary>
    public static float Of(float? ds3Exposure) =>
        (ds3Exposure is > 0 and var e ? e : MapLightScale.Ds3ReferenceExposure) / MathF.Pow(2, DrawnExposure);

    /// <summary>
    /// The strength of a light a DS3 effect carries (a torch, a candle, a spell) over DS3's: the port's light scale over pi,
    /// as for a lamp of the map (<see cref="MapLampStrength.Fit"/>). It lights the scene, whose light does not depend on the
    /// port's exposure.
    /// </summary>
    public static float LightOf(float? ds3Exposure) => MapLightScale.At(ds3Exposure) * MapLampStrength.LampShare;

    [GeneratedRegex(@"_m(\d\d)_", RegexOptions.IgnoreCase)]
    private static partial Regex AreaInName();

    /// <summary>The DS3 map area whose effect binder this is (/sfx/frpg_sfxbnd_m35_effect.ffxbnd.dcx: 35), or null for a
    /// common, DLC or character one.</summary>
    public static int? AreaOf(string binder) =>
        AreaInName().Match(ItemText.Leaf(binder)) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>DS3's exposure by map area, for the effects of its own binder: the mean of the area's ported maps.</summary>
    public static Dictionary<int, float> Exposures(GameArchives ds3) =>
        MapSlots.All.Where(s => !s.Probe).Select(s => s.Ds3).Distinct()
            .Select(id => (id.Area, Exposure: MapLightScale.ExposureOf(MapLightScale.ReadDs3(ds3, id))))
            .Where(x => x.Exposure is > 0)
            .GroupBy(x => x.Area).ToDictionary(g => g.Key, g => g.Average(x => x.Exposure!.Value));
}
