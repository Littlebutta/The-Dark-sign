using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// How tightly the sun, the second light and the two local lights of a light set shine on a surface.
/// <para>
/// Both games keep a number per light for it, the light set's Sharpness, and use it differently (read from both games'
/// GXLightAcc_DDirLight1). DS3 caps the power of the highlight; Elden Ring takes some gloss off the surface:
/// </para>
/// <code>
/// DS3         n = 2^(13 gloss), power = max(n S / (0.01 n + S), 1)       S 0.1: at most 10, S 1: at most 100, S 50: no cap to speak of
/// Elden Ring  roughness = 1 - 0.95 sqrt(gloss (1 - 0.075 / S))           S 0.1: a quarter of the gloss, S 0.3: three quarters
/// </code>
/// <para>
/// DS3 writes 0.1 to 50, most often 1 for the sun outdoors; Elden Ring's maps 0.1 to 0.3. The port's sets had the
/// light reference's 0.3, 0.1, 0.3 and 0.25 whatever DS3 has: stone under a soft sun (0.6 to 1: the Undead Settlement,
/// Cathedral, Smouldering Lake, Ringed City) glistened up to half as much again too brightly, and the second light, tight
/// in a fifth of DS3's sets (50), had no highlight left.
/// </para>
/// <para>
/// DS3's number can't be copied, so each light takes the Elden Ring one that comes closest to DS3's picture
/// (<see cref="Points"/>: 60,000 views of rough ground under a light 15 to 60 degrees up, gloss 0.2 to 0.6, light on the
/// colour plus shine compared as the eye sees them). The error falls by a tenth at DS3's 0.6 to 1, by half at 0.1 and
/// 0.2, and by a fifth for the second light at 50.
/// The highlights' strength needs nothing: both games' are the same for the same width, as the light on the colour is.
/// </para>
/// </summary>
public static class MapSunShine
{
    /// <summary>The lights' params, in the order of <see cref="MapLightSets.SetLightParams"/>.</summary>
    public static readonly string[] Params =
        ["Directional Light Sharpness0", "Directional Light Sharpness1", "Directional LocalLight Light Sharpness1", "Directional LocalLight Light Sharpness2"];

    /// <summary>DS3's Sharpness and the Elden Ring one nearest to it, rising.</summary>
    private static readonly (float Ds3, float Er)[] Points =
        [(0.1f, 0.088f), (0.2f, 0.106f), (0.4f, 0.127f), (0.6f, 0.153f), (1f, 0.17f), (2f, 0.222f), (5f, 0.268f), (10f, 0.322f), (30f, 0.354f)];

    /// <summary>Elden Ring's Sharpness for DS3's. Never at or under 0.075, where its formula has no answer (a black surface).</summary>
    public static float Sharpness(float ds3)
    {
        if (!(ds3 > Points[0].Ds3))
            return Points[0].Er;
        for (int i = 1; i < Points.Length; i++)
            if (ds3 < Points[i].Ds3)
            {
                var (a, b) = (Points[i - 1], Points[i]);
                return a.Er + (b.Er - a.Er) * MathF.Log(ds3 / a.Ds3) / MathF.Log(b.Ds3 / a.Ds3);
            }
        return Points[^1].Er;
    }

    /// <summary>Set <paramref name="id"/>'s four lights shine as tightly as those of DS3's set <paramref name="ds3Id"/>. Returns a note, or null when DS3 has no numbers for it.</summary>
    public static string? Take(GPARAM.Group light, GPARAM.Group ds3Light, int id, int ds3Id)
    {
        var taken = new List<string>();
        foreach (var name in Params)
            if (MapLightSets.ValueOf(ds3Light, name, ds3Id) is float ds3 && MapLightSets.SetValue(light, name, id, Sharpness(ds3)))
                taken.Add(string.Create(CultureInfo.InvariantCulture, $"{ds3:0.##}->{Sharpness(ds3):0.###}"));
        return taken.Count > 0 ? "sharpness " + string.Join(" ", taken) : null;
    }
}
