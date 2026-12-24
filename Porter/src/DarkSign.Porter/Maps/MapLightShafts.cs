using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The rays that DS3's sun or moon throws past whatever stands before the sky: Irithyll's moonlight between its towers, the yellow
/// beams of the Ringed City. Eleven of DS3's sixteen maps have them; the slots drew none, or their colosseum's.
/// <para>
/// Both games work alike: they keep the picture of what is far away (the sky), darker with the angle from the light, and smear it
/// away from the light. Read from both programs and their shaders on 2026-12-24, and DS3's side checked on a captured frame of Irithyll,
/// whose every constant is this formula's. E is the exposure, L the map's GlareLuminance, d the angle from the light and x the light
/// after exposure:
/// <code>
/// DS3:         mask  = [depth >= DistanceZ] * lerp(E, x, GlareRatio) * noise * (e^-a + 2 e^-2a + 4 e^-4a + 8 e^-8a) / 15
///              a     = AngleAttenuation / 8 * tan(d), two thirds of it sideways
///              rays  = 0.708 * ShaftLength * 0.035 * L * colour * its fourth value * sat(cos(light, view) + 0.3)
///                      * mean of mask(light + (p - light) / (1 + u)), weighted by 2^(-40 tan(21.5) u / ShaftLength)
///              laid over the picture after the tone curve with the glow (<see cref="MapBloom"/>): y + (1 - y) * (glow + rays)
/// Elden Ring:  mask  = [depth >= MaskDepthThreshold] * (x * SkyMultiply + SkyAdd) * sat((cos(d) - cos(size)) / (1 - cos(size)))^power
///              rays  = mean of mask(light + (p - light) * 2^(-log2(BlurRange) q)), weighted by 2^(-FallOff q), q = 0 to 7/8;
///                      once more over an eighth of the way for each further BlurCount
///              added to the light before the tone curve
/// </code>
/// DS3's angles are the world's own, not turned with the map's offset like its light sets': written as they are they point at the moon of
/// Irithyll and the sun of Archdragon Peak in DS3's pictures.
/// </para>
/// </summary>
public static class MapLightShafts
{
    public const string Group = "LightShaft";

    /// <summary>
    /// Elden Ring's strength for a strength of 1 in DS3, whose rays go on after the tone curve: as for the glow
    /// (<see cref="MapBloom.Match"/>). With both formulas worked out on seven of DS3's pictures that have the light in view, 0.65 leaves
    /// 0.3 to 5 of 255 where the rays are 2 to 19. On the captured frame's own sky the rays themselves are within 12 percent of DS3's.
    /// </summary>
    public const double Match = 0.65;

    /// <summary>DS3's rays over an even mask, per unit of ShaftLength: tan(21.5) / 16 * 314 / <see cref="Halvings"/> / ln 2, with
    /// 314 the width of its glow's picture.</summary>
    public const double PerLength = 0.708;

    /// <summary>How fast DS3's rays fade, per ShaftLength: 40 tan(21.5) halvings on the way from a point to twice its distance from
    /// the light. 21.5 degrees is half its lens.</summary>
    public const double Halvings = 40 * 0.39391;

    /// <summary>How far Elden Ring looks along a ray, per ShaftLength: to where DS3's has faded to 1/64.</summary>
    public const double Reach = 6 / Halvings;

    /// <summary>DS3's fall with the angle, per unit of AngleAttenuation, for the tangent of the angle: 1/8 up and down, and two thirds of
    /// that sideways, because it counts on its glow's 314 by 265 picture. Elden Ring's is round, so this is the middle of the two.</summary>
    public const double AngleScale = 0.102;

    /// <summary>DS3 takes its rays away as the view turns from the light, by the cosine + 0.3: none past 107 degrees. Elden Ring's
    /// smooth step between these two angles is within 0.07 of it.</summary>
    public const float FadeBegin = 36 * MathF.PI / 180, FadeEnd = 120 * MathF.PI / 180;

    /// <summary>Elden Ring draws parallel rays when the light is far off the picture. DS3 never does; at 80 to 90 degrees the two are the
    /// same, and beyond it only the parallel ones still have a direction.</summary>
    public const float ParallelBegin = 80 * MathF.PI / 180, ParallelEnd = 90 * MathF.PI / 180;

    /// <summary>One map's rays in Elden Ring's numbers.</summary>
    /// <param name="Angle">Elevation (up is negative) and yaw in radians, like a light set's sun.</param>
    /// <param name="Colour">DS3's colour, 0 to 1.</param>
    /// <param name="Sky">What the sky's own light is multiplied with.</param>
    /// <param name="Constant">What every spot of the sky adds, in light after exposure.</param>
    /// <param name="Power">The power of (1 + cos(angle from the light)) / 2 that the mask fades with; 0 is no fade.</param>
    public readonly record struct Shafts(Vector2 Angle, Vector3 Colour, float Sky, float Constant, float Depth, float Power, float Range, float FallOff);

    /// <summary>A DS3 map's rays, or null when it has none.</summary>
    public static Shafts? For(GPARAM ds3)
    {
        var group = MapAtmosphere.Group(ds3, Group);
        float? F(string name) => MapAtmosphere.Value<float>(group, name);
        if (!Enabled(group) || MapAtmosphere.Value<Vector4>(group, "Yebis-ColorScale") is not { } colour
            || F("Yebis-ShaftLength") is not { } length || length <= 0
            || F("Yebis-LighShaft RadX") is not { } up || F("Yebis-LighShaft RadY") is not { } yaw
            || MapAtmosphere.Value<float>(MapAtmosphere.Group(ds3, "Bloom"), "Yebis-GlareLuminance") is not { } luminance)
            return null;
        double ratio = Math.Clamp(F("Yebis-GlareRatio") ?? 1, 0, 1);
        var (power, middle) = Cone(F("Yebis-AngleAttenuation") ?? 0);
        double strength = Match * PerLength * length * MapBloom.PerLevel * luminance * colour.W * middle * NoiseMean(F("Yebis-NoiseMask") ?? 0);
        // DS3's light 1 in the port: its exposure times the gain that goes with the map's curve (ToneCurves.FitOf).
        double one = (MapLightScale.ExposureOf(ds3) ?? MapLightScale.Ds3ReferenceExposure) * ToneCurves.FitOf(MapAtmosphere.FilmicContrastOf(ds3)).Gain;
        double range = 1 + Reach * length, octaves = Math.Log2(range);
        const float degree = MathF.PI / 180;
        return new(new(-up * degree, MathF.IEEERemainder(yaw * degree, 2 * MathF.PI)), Vector3.Clamp(new(colour.X, colour.Y, colour.Z), Vector3.Zero, Vector3.One),
            (float)(strength * ratio), (float)(strength * (1 - ratio) * one), F("Yebis-LighShaft DistanceZ") ?? 1000, (float)power, (float)range,
            // The same slope as DS3's at the start of the ray.
            (float)Math.Max(0, octaves * (Halvings * Math.Log(2) / length - 1)));
    }

    /// <summary>DS3's fall at an angle from the light (<paramref name="tangent"/>), 1 at the light.</summary>
    public static double Ds3Fade(double attenuation, double tangent)
    {
        double a = attenuation * AngleScale * tangent;
        return (Math.Exp(-a) + 2 * Math.Exp(-2 * a) + 4 * Math.Exp(-4 * a) + 8 * Math.Exp(-8 * a)) / 15;
    }

    /// <summary>
    /// The power and the strength at the light with which Elden Ring's cone (at its widest, a size of 180 degrees) comes closest to DS3's
    /// fall over the 60 degrees round the light, each angle counting by its share of the sky. DS3's has a sharp tip that Elden Ring's
    /// lacks, so the strong ones start at 0.4 to 0.5.
    /// </summary>
    public static (double Power, double Middle) Cone(double attenuation)
    {
        if (attenuation <= 0)
            return (0, 1);
        const int angles = 120, powers = 240;
        var sky = Enumerable.Range(1, angles).Select(i => i * Math.PI / 3 / angles)
            .Select(t => (Fall: Ds3Fade(attenuation, Math.Tan(t)), Log: Math.Log((1 + Math.Cos(t)) / 2), Share: Math.Sin(t))).ToArray();
        (double Gap, double Power, double Middle) best = (double.MaxValue, 0, 1);
        for (int k = 0; k <= powers; k++)
        {
            double power = 0.01 * Math.Pow(100_000, (double)k / powers), both = 0, own = 0, gap = 0;
            foreach (var (fall, log, share) in sky)
            {
                double cone = Math.Exp(power * log);
                both += cone * fall * share;
                own += cone * cone * share;
            }
            double middle = both / own;
            foreach (var (fall, log, share) in sky)
                gap += Math.Pow(middle * Math.Exp(power * log) - fall, 2) * share;
            if (gap < best.Gap)
                best = (gap, power, middle);
        }
        return (best.Power, best.Middle);
    }

    /// <summary>What DS3's noise leaves of the rays on average: they are cut into streaks by four layers of noise n (0 to 1), each
    /// sat(1 - NoiseMask * sat(2 n - 1)). Elden Ring's have no streaks.</summary>
    public static double NoiseMean(double mask) =>
        Math.Pow(0.5 + 0.5 * (mask <= 1 ? 1 - Math.Max(0, mask) / 2 : 1 / (2 * mask)), 4);

    private static bool Enabled(GPARAM.Group? group) =>
        group?.Params.FirstOrDefault(p => p.Name1 == "Yebis-LightShaft Enable")?.Values.FirstOrDefault() is { } value
        && Convert.ToInt32(value, CultureInfo.InvariantCulture) != 0;

    /// <summary>
    /// Writes DS3's rays into a slot's draw params, in place of its colosseum's. Returns a line for the log, or null when there is no
    /// tone curve or no group for them.
    /// </summary>
    public static string? Apply(GPARAM gparam, GPARAM ds3)
    {
        var shafts = For(ds3);
        var s = shafts ?? new(Vector2.Zero, Vector3.One, 0, 0, 1000, 0, 2, 4);
        // Elden Ring keeps both colours in 8 bits a channel, with the fourth value as a factor; it squares the second one.
        var added = Vector3.SquareRoot(s.Colour);
        static MapDrawGroup.Setting Set(string name, GPARAM.ParamType type, object value, bool shaft = true) => new("GS Presents - " + (shaft ? "LightShaft " : "") + name, name, type, value);
        if (!MapDrawGroup.Fill(gparam, Group,
            [
                Set("Enable", GPARAM.ParamType.BoolB, shafts is not null),
                Set("Angle", GPARAM.ParamType.Float2, s.Angle),
                Set("EnableRefLight", GPARAM.ParamType.BoolB, false),
                Set("LightBankId", GPARAM.ParamType.IntB, 0),
                Set("LightId", GPARAM.ParamType.IntB, 0),
                Set("HighQualitySkyMask", GPARAM.ParamType.BoolB, true),
                Set("SkyMaskMode", GPARAM.ParamType.IntA, 0),
                Set("MaskDepthThreshold", GPARAM.ParamType.Float, s.Depth),
                Set("SkyMaskSizeAngle", GPARAM.ParamType.Float, MathF.PI),
                Set("SkyMaskCenterPower", GPARAM.ParamType.Float, s.Power),
                Set("Sky Multiply Color", GPARAM.ParamType.Float4, new Vector4(s.Colour, s.Sky), false),
                Set("Sky Add Color", GPARAM.ParamType.Float4, new Vector4(added, s.Constant), false),
                Set("SkyColorSaturate", GPARAM.ParamType.Float, 0f),
                Set("SkyColorThreshold", GPARAM.ParamType.Float, 0f),
                Set("ExposureInfluenceRate AddColor", GPARAM.ParamType.Float, 0f, false),
                Set("Parallel mode begin ang", GPARAM.ParamType.Float, ParallelBegin, false),
                Set("Parallel mode end ang", GPARAM.ParamType.Float, ParallelEnd, false),
                Set("Fade out begin ang", GPARAM.ParamType.Float, FadeBegin, false),
                Set("Fade out end ang", GPARAM.ParamType.Float, FadeEnd, false),
                Set("ShaftBlurRange", GPARAM.ParamType.Float, s.Range, false),
                // The radial rays of a light far off the picture end up this long.
                Set("ShaftBlurRange for Parallel", GPARAM.ParamType.Float, s.Range - 1),
                Set("ShaftBlurFallOff", GPARAM.ParamType.Float, s.FallOff),
                Set("ShaftBlurCount", GPARAM.ParamType.IntB, 2),
            ]))
            return null;
        if (shafts is null)
            return "sun and moon rays: none, as in DS3";
        const float degrees = 180 / MathF.PI;
        var inv = CultureInfo.InvariantCulture;
        var fall = s.Power >= 0.1f ? string.Create(inv, $"fading with the angle (power {s.Power:0.#})") : "the same at every angle";
        return string.Create(inv, $"sun and moon rays: DS3's from yaw {s.Angle.Y * degrees:0} degrees, {-s.Angle.X * degrees:0} above the horizon, colour {s.Colour.X:0.##} {s.Colour.Y:0.##} {s.Colour.Z:0.##}: {s.Sky:0.###} of the sky's light and {s.Constant:0.###} from {s.Depth:0} m on, range {s.Range:0.##}, falloff {s.FallOff:0.##}, {fall}");
    }
}
