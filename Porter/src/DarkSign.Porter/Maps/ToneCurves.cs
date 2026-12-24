namespace DarkSign.Porter.Maps;

/// <summary>
/// How each game turns a scene's light into the picture, so a brightness DS3 shows can be asked for in the port's own
/// light. x is the light after exposure, y the picture's light (0 to 1, before the display curve). Read from both
/// games' shaders, draw params and frames by the PC loop (reports/tone-curve on claude/blue-shade-ab-reports, 2026-12-24).
/// </summary>
public static class ToneCurves
{
    /// <summary>
    /// DS3's film curve for a map's Yebis-FilmicContrast: (1 - e^(-a x)) * (1 - b e^(-a x))^2. Read from DS3's own frames
    /// (PC loop, 2026-12-24): a 2.11 and b 0.380 at contrast 0.15 (High Wall), 2.3985 and 0.514 at 0.30 (snowfield). The contrasts
    /// between, and the two maps outside (0 and 0.10), are taken on the line through those two.
    /// </summary>
    public static double Ds3(double x, double filmicContrast)
    {
        double t = (filmicContrast - 0.15) / 0.15, a = 2.11 + t * (2.3985 - 2.11), b = 0.380 + t * (0.514 - 0.380);
        double left = Math.Exp(-a * Math.Max(0, x)), toe = 1 - b * left;
        return (1 - left) * toe * toe;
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
    /// light after exposure (<see cref="Ds3Fog.PortExposure"/>), 1 giving half the picture's light.</summary>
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

    /// <summary>
    /// A fog colour channel of Elden Ring's draw params as the light its shader gets: rounded to 8 bits, then to the power
    /// 2.2. Read from the port's own High Wall frame (PC loop, 2026-12-24): 1 0.932394 0.814085 at strength 1.6 arrives as 1.6
    /// 1.37468 1.02205. A channel holds no more than 1; brighter colours go into the strength, which is a plain factor. DS3 squares
    /// its colours instead (<see cref="Ds3Fog.LightOf"/>).
    /// </summary>
    public static double Decode(double channel) => Math.Pow(Math.Round(Math.Clamp(channel, 0, 1) * 255) / 255, 2.2);

    /// <summary>The channel that Elden Ring reads as a light of 0 to 1 (<see cref="Decode"/>).</summary>
    public static double Encode(double light) => Math.Pow(Math.Clamp(light, 0, 1), 1 / 2.2);
}
