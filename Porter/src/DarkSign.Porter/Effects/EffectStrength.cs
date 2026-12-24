using System.Globalization;
using System.Text.RegularExpressions;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How bright the port draws DS3's effects: one rule for every effect (weapons', spells', enemies', maps', cutscenes').
/// <para>
/// Both games draw an effect the same way (their sprite shaders, read 2026-12-24): colour and texture squared, times the
/// effect's own strength, added to or blended over the lit scene. Then the exposure multiplies the whole picture, before
/// the tone curve: DS3's by its draw params' Yebis-ToneMapExposure (2.3 on the High Wall, 1.5 to 2.4 by map), the port's
/// by 2 to the power of <see cref="MapAtmosphere.FixedExposure"/>. So an effect is as bright as in DS3 at
/// <c>DS3's exposure / 2^exposure</c> of its DS3 strength, the rule the skies (<see cref="MapUnlitLight"/>) and the
/// characters' glow (<see cref="Enemies.Ds3Glow"/>) follow: 0.87 at 1.4, 0.22 at 3.4, 0.13 at 4.15.
/// </para>
/// <para>
/// <b>Next to the lit scene.</b> The port lights DS3's maps at 0.407 / pi = 0.13 of DS3's light, whatever the exposure. An
/// effect at 0.13 keeps DS3's balance with the scene around it, and that is this rule's value at the exposure that shows
/// that light at DS3's brightness (4.15). At 1.4 the scene is about 7 times under it and the effects are not, so they
/// stand out: 13 bonfires in game at 1.4 were closer to DS3's shots with every effect at 0.13 than at 1 (brightness gap
/// 12.4 against 15.1; reports/haze, 2026-12-24). A fixed 0.13 would be right at one exposure only, and would dim them
/// twice on top of this rule. The exposure closes that gap; the effects follow it.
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
/// <b>Elden Ring's own effects</b> (the player's vanilla spells, fire and hits) are not touched. They are made for the
/// exposure of Elden Ring's own maps, 3.15 to 3.9 (<see cref="MapAtmosphere.LightReference"/>): on DS3's maps they are
/// drawn at 2^1.4 / 2^3.5, about a quarter of that, today, and as in Elden Ring once the port's exposure is there. A DS3
/// weapon's or spell's effect used in Elden Ring's world is the same file: right there at the same exposures, about 4
/// times too bright today.
/// </para>
/// </summary>
public static partial class EffectStrength
{
    /// <summary>The strength of an effect over DS3's, for a DS3 map's exposure (null: the High Wall's, for an effect that
    /// shows on any map).</summary>
    public static float Of(float? ds3Exposure, float exposure = MapAtmosphere.FixedExposure) => MapUnlitLight.Scale(ds3Exposure, exposure);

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
