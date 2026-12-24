using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's lamps with the numbers Elden Ring needs to light a wall the same way. Both games' lamp formulas are read from
/// their own shaders (GXRend_TileBasedLighting in /shader/gxrenderershader, 2026-12-24; the formulas are written up in
/// reports/ds3-shaders on the reports branch):
/// <code>
/// DS3         colour * N.L * (1 - d / R)^2                                   d the distance, R the lamp's reach
/// Elden Ring  colour * N.L * (1 - d^2 / R^2) / (1 + 0.7 * (d / S)^2)          S the light file's Sharpness
/// </code>
/// <list type="number">
/// <item><b>The falloff.</b> In DS3 Sharpness only limits the highlight. In Elden Ring it is the size of the light source in
/// metres, and with it the falloff. The port copied DS3's number, so a lamp DS3 gives 20 kept its full strength to the edge
/// of its reach (Lothric Castle's hall and Irithyll's church, flooded once #513 drew the lamps), and one DS3 gives 0.5
/// had 1% of its light left at half of a 12 m reach, where DS3 has 25% (Firelink's and Farron Keep's blue lamps, which
/// hardly showed). DS3's curve depends on d / R alone, so the source has to grow with the reach: <see cref="SourceSize"/>.</item>
/// <item><b>The strength.</b> Elden Ring's shaders divide the sun and the other directional lights by pi and the lamps not;
/// DS3's divide neither. The port's light scale (<see cref="MapLightScale"/>) is set on the sun, so a lamp takes it over pi
/// (<see cref="LampShare"/>). Without it the lamps had DS3's shapes and colours but were 2 to 3 times too bright.</item>
/// </list>
/// In game against DS3's shots (2026-12-24, 13 bonfires on 9 maps, 4 views each): the mean gap in median brightness went
/// from 19.0 to 12.9, in red/green from 0.076 to 0.067, in blue/green from 0.082 to 0.071. Lothric Castle's hall went from
/// 95 to 53 (DS3 40). Firelink's bonfire is the one place that got worse, 27 to 34 (DS3 16).
/// <para>
/// From 1.0.492 on, strong lamps were also turned down to what Elden Ring's own lamps do (the white light outside the
/// Dancer's chapel and at Vordt's gate: DS3's statue spots of strength 20 to 40, and a 240 m spot on Vordt's door). Those
/// limits were measured with a falloff neither game uses, and the flood they held back came from the copied Sharpness. With
/// DS3's own curve the lamps keep DS3's strength.
/// </para>
/// </summary>
public static class MapLampStrength
{
    /// <summary>
    /// Elden Ring's Sharpness for a DS3 lamp, as a share of its reach. 0.28 is the closest fit of Elden Ring's curve to DS3's
    /// over the lit area: at a quarter, half and three quarters of the reach 0.60, 0.23 and 0.07 against 0.56, 0.25 and 0.06.
    /// </summary>
    public const float SourceSize = 0.28f;

    /// <summary>A lamp's share of the light scale: Elden Ring divides directional light by pi and lamps not, DS3 neither.</summary>
    public const float LampShare = 1 / MathF.PI;

    /// <summary>The sun scale is kept inside this range: a DS3 map with a very weak sun (an interior) shouldn't
    /// multiply its lamps.</summary>
    public const float MinSunScale = 0.1f, MaxSunScale = 1.5f;

    /// <summary>How much of a lamp's light DS3 leaves at a distance (its shader).</summary>
    public static float Ds3Falloff(float distance, float reach)
    {
        float left = MathF.Max(0, 1 - distance / reach);
        return left * left;
    }

    /// <summary>How much of a lamp's light Elden Ring leaves at a distance (its shader).</summary>
    public static float ErFalloff(float distance, float reach, float sharpness)
    {
        float x = distance / reach, u = distance / MathF.Max(sharpness, 0.001f);
        return Math.Clamp(1 - x * x, 0, 1) / (1 + 0.7f * u * u);
    }

    /// <summary>The host's sun strength over DS3's (light set 0's fourth value in both draw param files), kept inside
    /// <see cref="MinSunScale"/> to <see cref="MaxSunScale"/>; 1 when either isn't there.</summary>
    public static float SunScale(GPARAM? host, GPARAM? ds3)
    {
        float? Sun(GPARAM? g) => g is null ? null : MapAtmosphere.Value<Vector4>(MapAtmosphere.Group(g, "LightSet"), "Directional Light DiffColor0")?.W;
        return Sun(host) is { } h && Sun(ds3) is { } d && h > 0 && d > 0 ? Math.Clamp(h / d, MinSunScale, MaxSunScale) : 1;
    }

    /// <summary>Gives a DS3 lamp the strength and the source size it needs in Elden Ring. Its reach and colours stay DS3's.</summary>
    /// <param name="lightScale">The one DS3 light scale (<see cref="MapLightScale.Scale.Light"/>).</param>
    public static void Fit(BTL.Light light, float lightScale)
    {
        light.DiffusePower *= lightScale * LampShare;
        light.SpecularPower *= lightScale * LampShare;
        light.Sharpness = SourceSize * light.Radius;
    }

    /// <summary>For the log.</summary>
    public static string Describe(float lightScale) => string.Create(CultureInfo.InvariantCulture,
        $"strengths times {lightScale * LampShare:0.###} (the one DS3 light scale {lightScale:0.###}, set by the High Wall's sun, over pi), falloff as DS3's (source size {SourceSize:0.##} x reach)");
}
