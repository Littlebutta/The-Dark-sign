namespace DarkSign.Porter.Maps;

/// <summary>
/// How each game turns a scene's light into the picture, so a brightness DS3 shows can be asked for in the port's own
/// light. x is the light after exposure, y the picture's light (0 to 1, before the display curve). Read from both
/// games' shaders, draw params and frames by the PC loop (reports/tone-curve on claude/blue-shade-ab-reports, 2026-12-24).
/// </summary>
public static class ToneCurves
{
    /// <summary>
    /// DS3's film curve by Yebis-FilmicContrast, and the Elden Ring curve closest to it. A and B are read from DS3's own frames
    /// (PC loop, 2026-12-24: Lothric Castle 0.12, High Wall 0.15, the Painted World 0.30). Contrast and Gain are least squares on
    /// screen from black to white (reports/tone-curve on claude/blue-shade-ab-reports has the same). Contrasts between lie on the
    /// line. NOT MEASURED: 0, the Undead Settlement's, is the line of the first two carried on; another guess at it moves the
    /// picture by 4 of 255 at most, in bright parts.
    /// </summary>
    private static readonly (double Filmic, double A, double B, double Contrast, double Gain)[] Film =
    [
        (0, 1.710, 0.220, 0.15, 1.23),
        (0.12, 2.030, 0.348, 0.28, 1.23),
        (0.15, 2.110, 0.380, 0.32, 1.22),
        (0.30, 2.399, 0.514, 0.48, 1.18),
    ];

    /// <summary>A map's row of <see cref="Film"/>. The contrast is kept to the range of DS3's maps.</summary>
    private static (double A, double B, double Contrast, double Gain) FilmOf(double filmicContrast)
    {
        double f = Math.Clamp(filmicContrast, Film[0].Filmic, Film[^1].Filmic);
        int i = 0;
        while (i < Film.Length - 2 && f > Film[i + 1].Filmic)
            i++;
        var (p, q) = (Film[i], Film[i + 1]);
        double t = (f - p.Filmic) / (q.Filmic - p.Filmic);
        return (p.A + t * (q.A - p.A), p.B + t * (q.B - p.B), p.Contrast + t * (q.Contrast - p.Contrast), p.Gain + t * (q.Gain - p.Gain));
    }

    /// <summary>
    /// DS3's film curve (Yebis) for a map's Yebis-FilmicContrast: (1 - e^(-a x)) * (1 - b e^(-a x))^2, read from its shader.
    /// </summary>
    public static double Ds3(double x, double filmicContrast)
    {
        var (a, b, _, _) = FilmOf(filmicContrast);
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

    /// <summary>
    /// The port's curve: Elden Ring's sensitometric one (ToneMapMode <see cref="PortMode"/>), which is DS3's kind of film curve
    /// with other numbers. x is the light after exposure (<see cref="Ds3Fog.PortExposure"/>), and the contrast is ToneMap-Contrast.
    /// Read from Elden Ring's shader (ToneMap_WriteSensitometricToneMappingTablePS) and found again in game: with contrast
    /// 0.32 set, the picture is within 0.6 of 255 of this (PC loop, 2026-12-24).
    /// </summary>
    public static double Port(double x, double contrast)
    {
        x = Math.Max(0, x);
        return (1 - contrast) * (1 - Math.Pow(2, -1.4427 * x)) + contrast * Math.Pow(1 - Math.Pow(2, -4.45667 * x), 3);
    }

    /// <summary>The value of GS Presents ToneMap-ToneMapMode that draws <see cref="Port"/>. Of the others 8 is Reinhard with a
    /// contrast (Elden Ring's own maps, and the port up to 2026-12-24), 0 another film curve, and 4, 5, 9, 10 and 11 draw black.</summary>
    public const int PortMode = 7;

    /// <summary>What makes Elden Ring's film curve DS3's: its contrast, and what the light is multiplied by before it.</summary>
    public readonly record struct Fit(double Contrast, double Gain);

    /// <summary>
    /// The fit for a map's Yebis-FilmicContrast. The two games' formulas differ a little, so it is the closest one: the picture is
    /// within about 2 of 255 of DS3's up to 145, and within 5 above, where only skies and flames are.
    /// </summary>
    public static Fit FitOf(double filmicContrast)
    {
        var (_, _, contrast, gain) = FilmOf(filmicContrast);
        return new(contrast, gain);
    }

    /// <summary>The High Wall's Yebis-FilmicContrast, the map that <see cref="MapAtmosphere.FixedExposure"/> is given for; a map
    /// without one takes it.</summary>
    public const float ReferenceContrast = 0.15f;

    /// <summary>The High Wall's gain. A map's own difference from it is in its exposure (<see cref="MapAtmosphere.ExposureOf"/>), so
    /// this one alone is what a light written for DS3's brightness has to count with (<see cref="MapUnlitLight.Scale"/>).</summary>
    public static readonly double ReferenceGain = FitOf(ReferenceContrast).Gain;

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
