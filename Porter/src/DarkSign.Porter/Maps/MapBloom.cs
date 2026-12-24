using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The glow round bright things: skies, snow, flames, lit windows. DS3 lays a wide, strong one over the whole picture, which
/// also lifts what is dark in front of a bright sky. The slots name no glow of their own (their Bloom group is empty), so they
/// got the one all of Elden Ring's worlds share (mapbase.gparam: from a light of 1 on, strength 0.25, 5 narrow levels): 2 to 5
/// percent of DS3's on the maps with a bright sky or snow.
/// <para>
/// Both games' glows, read from their programs, shaders and captured frames on 2026-12-24. x is the light after exposure,
/// T the threshold, and both blur what is left over T on ever coarser copies (levels) and add the copies up:
/// <code>
/// DS3:         r = max(mean(x) - T, 0), light = x / mean(x) * (r + sqrt(r (r + 14) + 1) - 1) / 8
///              0.035 * GlareLuminance per level, laid over the picture after the tone curve: y + (1 - y) * glow
/// Elden Ring:  light = x / lum(x) * max(lum(x) - T, 0)
///              luminance * alpha / levels per level (at smooth 1), added to the light before the tone curve
/// </code>
/// The blurs are the same widths when Elden Ring has DS3's radius scale: its level n + 1 is as wide as DS3's level n, its first
/// one is narrower than any of DS3's. It has eight at most, so eight stand for DS3's six or eight.
/// </para>
/// </summary>
public static class MapBloom
{
    /// <summary>Elden Ring's most levels.</summary>
    public const int Levels = 8;

    /// <summary>What DS3 multiplies one level with, per unit of GlareLuminance: 2.24 / 64.</summary>
    public const double PerLevel = 2.24 / 64;

    /// <summary>
    /// Elden Ring's strength for a strength of 1 in DS3, for the two differences left. 0.65: DS3's light grows ever slower over
    /// the threshold and goes on after the tone curve. Both glows were worked out for DS3's own pictures of 15 maps, and 0.6 to 0.7 is
    /// the closest on 14 of them; it leaves 0.5 to 4 of 255 on screen, where the glow itself is 2 to 18. 0.85: the player's black
    /// legs before the snow of the Painted World, which show the glow and little else, are that much darker in DS3's pictures than
    /// the formula gives.
    /// </summary>
    public const double Match = 0.65 * 0.85;

    /// <summary>One map's glow in Elden Ring's numbers.</summary>
    /// <param name="Threshold">In light after exposure, so it holds for any exposure of the port.</param>
    public readonly record struct Glow(float Strength, float Threshold, float Radius);

    /// <summary>A DS3 map's glow, or null when its draw params have none.</summary>
    public static Glow? For(GPARAM ds3)
    {
        var bloom = MapAtmosphere.Group(ds3, "Bloom");
        if (MapAtmosphere.Value<float>(bloom, "Yebis-GlareLuminance") is not { } luminance
            || MapAtmosphere.Value<float>(bloom, "Yebis-GlareThreshold") is not { } threshold)
            return null;
        int levels = LevelsOf(bloom);
        float radius = MapAtmosphere.Value<float>(bloom, "Yebis-GlareBloomGaussianRadiusScale") ?? 2;
        // The port's light is DS3's times the gain that goes with the map's curve (ToneCurves.FitOf).
        double gain = ToneCurves.FitOf(MapAtmosphere.FilmicContrastOf(ds3)).Gain;
        return new((float)(Match * PerLevel * luminance * levels), (float)(gain * threshold), radius);
    }

    private static int LevelsOf(GPARAM.Group? bloom)
    {
        object? value = bloom?.Params.FirstOrDefault(p => p.Name1 == "Yebis-GlareNumLevels" || p.Name2 == "Yebis-GlareNumLevels")?.Values.FirstOrDefault();
        return value is null ? Levels : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Writes DS3's glow into a slot's draw params, in place of whatever its Bloom group holds, for the same value IDs and times of
    /// day as its tone curve. Returns a line for the log, or null when there is no tone curve or no Bloom group to write to.
    /// </summary>
    public static string? Apply(GPARAM gparam, GPARAM ds3)
    {
        if (MapAtmosphere.Group(gparam, "Bloom") is not { } bloom
            || MapAtmosphere.Group(gparam, "Tone Map")?.Params.FirstOrDefault(p => p.ValueIDs.Count > 0) is not { } tone)
            return null;
        var glow = For(ds3);
        bloom.Params.Clear();
        void Add(string name, string shortName, GPARAM.ParamType type, object value)
        {
            var p = new GPARAM.Param(name, shortName, type) { TimeOfDay = tone.TimeOfDay is null ? null : [.. tone.TimeOfDay] };
            p.ValueIDs.AddRange(tone.ValueIDs);
            p.Values.AddRange(tone.ValueIDs.Select(_ => value));
            bloom.Params.Add(p);
        }
        Add("Gs Presents【Bloom】 Enable", "Enable", GPARAM.ParamType.IntA, glow is null ? 0 : 1);
        Add("Gs Presents-GlareNumLevels", "GlareNumLevels", GPARAM.ParamType.IntB, Levels);
        Add("Gs Presents-Glare Luminance", "Glare Luminance", GPARAM.ParamType.Float, glow?.Strength ?? 0f);
        Add("Gs Presents-Glare Threshold", "Glare Threshold", GPARAM.ParamType.Float, glow?.Threshold ?? 1f);
        Add("Gs Presents-GlareBloom Alpha", "GlareBloom Alpha", GPARAM.ParamType.Float, 1f);
        Add("Gs Presents-GlareBloom GaussianRadiusScale", "GlareBloom GaussianRadiusScale", GPARAM.ParamType.Float, glow?.Radius ?? 1f);
        Add("Gs Presents-GlareBloom Sturate Ctrl", "GlareBloom Saturate Ctrl", GPARAM.ParamType.Float, 0f);
        Add("Gs Presents-GlareBloom Smooth", "GlareBloom Smooth", GPARAM.ParamType.Float, 1f);
        // How much of the last frame's glow stays: Elden Ring's own, against flicker.
        Add("Gs Presents-GlareBloom FeedbackWeight", "GlareBloom FeedbackWeight", GPARAM.ParamType.Float, 0.8f);
        int at = gparam.Groups.IndexOf(bloom);
        var ids = gparam.Unk3s.FirstOrDefault(u => u.GroupIndex == at);
        if (ids is null)
            gparam.Unk3s.Add(ids = new GPARAM.Unk3(at));
        ids.ValueIDs = [.. tone.ValueIDs];
        return glow is not { } g ? "glow: none, as in DS3" : string.Create(CultureInfo.InvariantCulture,
            $"glow: DS3's (luminance {MapAtmosphere.Value<float>(MapAtmosphere.Group(ds3, "Bloom"), "Yebis-GlareLuminance"):0.##} on {LevelsOf(MapAtmosphere.Group(ds3, "Bloom"))} levels) as strength {g.Strength:0.###} from a light of {g.Threshold:0.###} on, {Levels} levels of radius {g.Radius:0.##} (Elden Ring's worlds: 0.25 from 1 on)");
    }
}
