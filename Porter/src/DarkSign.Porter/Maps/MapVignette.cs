using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The darker edges of DS3's picture. 14 of its 16 maps have them (Yebis-Vignette Power 0.2 to 0.4; Archdragon Peak and
/// Irithyll none): the side edges get 70 to 92 percent of the light, the corners 62 to 89. The port had none on any map: it
/// kept the light reference's four numbers, whose darkening starts outside the screen (a screen of even fog, FOG3 run O,
/// is as bright in its corners as in its middle).
/// <para>
/// With r the distance from the middle of the screen (1 at the top edge, 1.78 at the side edges), read from both games'
/// programs and shaders on 2026-12-24:
/// <code>
/// DS3:         (1 - d^2)^4, d = power * tan(22.5 degrees) * r                 on the light, before the tone curve
/// Elden Ring:  smooth(1 - t)^4, t = r * power / range - (1 - range / 2) / range     on the picture, after it
///              smooth(x) = 3x^2 - 2x^3; "shape" stretches r sideways or up, "fov dependence" scales it with the lens
/// </code>
/// At range 2 the second part of t is gone and smooth(1 - t) = 1 - smooth(t), so both are the same curve where
/// smooth(t) = d^2. <see cref="PowerFor"/> takes the power that makes them equal at the side edges; the rest of the screen is
/// then within 0.7 percent. DS3's tone curve passes a small change of light on nearly one to one (0.97 to 1.08 times up to
/// two fifths of full brightness, 0.7 near white), so before or after it makes little difference.
/// </para>
/// </summary>
public static class MapVignette
{
    /// <summary>The range at which Elden Ring's darkening starts in the middle of the screen, as DS3's does.</summary>
    public const float Range = 2;

    /// <summary>How far the side edges are from the middle of a 16:9 screen, the top edge being 1.</summary>
    public const double Side = 16.0 / 9;

    private static readonly double Lens = Math.Tan(Math.PI / 8);

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>The share of the light DS3 leaves at a distance from the middle.</summary>
    public static double Ds3(double power, double r)
    {
        double d = power * Lens * r;
        return Math.Pow(Math.Max(0, 1 - d * d), 4);
    }

    /// <summary>The share of the picture's light Elden Ring leaves there (shape and fov dependence 0).</summary>
    public static double EldenRing(double power, double range, double r) =>
        Math.Pow(Smooth(1 - Math.Clamp(r * power / range - (1 - range / 2) / range, 0, 1)), 4);

    /// <summary>Elden Ring's power, at <see cref="Range"/>, for a DS3 power.</summary>
    public static float PowerFor(float ds3Power)
    {
        double d = Math.Max(0, ds3Power) * Lens * Side, lo = 0, hi = 1;
        for (int i = 0; i < 50; i++)
        {
            double mid = (lo + hi) / 2;
            if (Smooth(mid) < d * d)
                lo = mid;
            else
                hi = mid;
        }
        return (float)(lo * Range / Side);
    }

    /// <summary>Gives a slot's draw params DS3's darkening. Returns a line for the log, or null when they have no place for it.</summary>
    public static string? Apply(GPARAM gparam, GPARAM ds3)
    {
        if (MapAtmosphere.Group(gparam, "Tone Map") is not { } tone)
            return null;
        float ds3Power = MapAtmosphere.Value<float>(MapAtmosphere.Group(ds3, "Tone Map"), "Yebis-Vignette Power") ?? 0;
        float power = PowerFor(ds3Power);
        int set = 0;
        foreach (var (name, value) in new[] { ("Power", power), ("Range", Range), ("Shape", 0f), ("Fov Dependence", 0f) })
            set += MapAtmosphere.SetAll(tone, "GS Presents - Vignetting " + name, v => v is float ? value : v);
        return set == 0 ? null : power == 0 ? "picture edges: as bright as the middle, as in DS3" : string.Create(CultureInfo.InvariantCulture,
            $"picture edges: DS3's darkening (power {ds3Power:0.##}, Elden Ring's {power:0.###} at range {Range}): side edges {Ds3(ds3Power, Side):P0}, corners {Ds3(ds3Power, Math.Sqrt(1 + Side * Side)):P0} of the light");
    }
}
