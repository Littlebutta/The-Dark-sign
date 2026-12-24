namespace DarkSign.Porter.Maps;

/// <summary>
/// How each game turns a scene's light into the picture, so a brightness DS3 shows can be asked for in the port's own
/// light. x is the light after exposure, y the picture's light (0 to 1, before the display curve). Read from both
/// games' shaders and draw params by the PC loop (reports/tone-curve on claude/blue-shade-ab-reports, 2026-12-24).
/// </summary>
public static class ToneCurves
{
    /// <summary>DS3's film curve for a map's Yebis-FilmicContrast. "Probably" in the PC loop's words: DS3 draws the step
    /// with the Yebis library, and this is the formula of its own fallback shader (WriteSensitometric).</summary>
    public static double Ds3(double x, double filmicContrast)
    {
        double main = 1 - Math.Pow(2, -1.4427 * x), toe = 1 - Math.Pow(2, -4.45667 * x);
        return (1 - filmicContrast) * main + filmicContrast * toe * toe * toe;
    }

    /// <summary>The light DS3 shows as <paramref name="y"/>.</summary>
    public static double Ds3Light(double y, double filmicContrast)
    {
        double lo = 0, hi = 60;
        for (int i = 0; i < 80; i++)
        {
            double mid = (lo + hi) / 2;
            if (Ds3(mid, filmicContrast) < y)
                lo = mid;
            else
                hi = mid;
        }
        return (lo + hi) / 2;
    }

    /// <summary>The port's curve: Elden Ring's ReinhardContrast at <see cref="MapAtmosphere.ToneContrast"/>. x is the
    /// light in the curve's own unit, 1 showing as half the picture's range.</summary>
    public static double Port(double x, double contrast = MapAtmosphere.ToneContrast)
    {
        double p = Math.Pow(Math.Max(0, x), contrast);
        return p / (1 + p);
    }

    /// <summary>The light the port shows as <paramref name="y"/>.</summary>
    public static double PortLight(double y, double contrast = MapAtmosphere.ToneContrast)
    {
        y = Math.Clamp(y, 0, 0.995);
        return Math.Pow(y / (1 - y), 1 / contrast);
    }

    /// <summary>A screen value (0 to 1) as picture light and back: both games end on a 2.2 gamma.</summary>
    public static double FromScreen(double screen) => Math.Pow(Math.Max(0, screen), 2.2);

    /// <inheritdoc cref="FromScreen"/>
    public static double ToScreen(double y) => Math.Pow(Math.Max(0, y), 1 / 2.2);

    /// <summary>An sRGB colour channel as light and back: how Elden Ring reads the colours in its draw params (DS3 squares them:
    /// <see cref="Ds3Fog.LightOf"/>).</summary>
    public static double Decode(double srgb) => srgb <= 0.04045 ? Math.Max(0, srgb) / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);

    /// <inheritdoc cref="Decode"/>
    public static double Encode(double light) => light <= 0.0031308 ? Math.Max(0, light) * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
}
