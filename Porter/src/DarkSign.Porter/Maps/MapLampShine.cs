using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The shine of DS3's lamps on wet stone and metal: each lamp becomes two, one that lights and a small one that shines.
/// <para>
/// Elden Ring has one number for two things, a lamp's Sharpness: the size of the light source, which sets how fast the light
/// falls off and how far its highlight is smeared out. To fall off as DS3's do, the ported lamps are metres wide
/// (<see cref="MapLampStrength.SourceSize"/>, 2.2 m on Farron Keep's 8 m lamps), and nothing they light can show a highlight
/// narrower than that. Both formulas as their shaders have them (GXRend_TileBasedLighting, read 2026-12-24), for a lamp at
/// distance d with reach R, gloss g and Sharpness S, F the reflectance:
/// <code>
/// DS3         F * (N.H)^p * (p + 2) / 8 * (N.L)^0.1 * (1 - d / R)^2      p = n * S / (0.01 n + S), n = 2^(13 g)
/// Elden Ring  F * a^2 / (1 + (N.H)^2 (a^2 - 1))^2 * visibility * (1 - d^2 / R^2) / (1 + 0.7 (d / S)^2)
///             a = 1 - (1 - roughness) * (1 - 1 / sqrt(5 + 3.5 (d / S)^2))
/// </code>
/// With the numbers of the lamp by Farron Keep's bonfire, DS3's bright band on a column is three times as strong as the
/// port's was, and the rest of the column got a grey-green veil instead: the stone looked dull where DS3's looks wet.
/// </para>
/// <para>
/// A small source keeps the highlight narrow but falls off too fast, so it has to be stronger. <see cref="SourceSize"/> and
/// <see cref="Strength"/> are fitted over floors, walls and columns up to 6 m from lamps of 4 to 12 m reach, gloss 0.25 to
/// 0.65 and DS3's Sharpness 0.5 to 20: DS3's brightness between a third and all of a lamp's reach, twice to three times as
/// much right beside the lamp. With a Sharpness of 1 the difference to DS3 (after the tone curve) falls from 0.065 to
/// 0.040 on dark wet stone and from 0.20 to 0.10 on metal. One lamp with a weaker highlight gets to 0.057 and 0.13 at best,
/// and shows none.
/// </para>
/// <para>
/// DS3's Sharpness caps the power of a highlight at 100 times its value, so a lamp with a very small one shines softly on
/// everything, however smooth. Half of DS3's effect lights have 0.01, which makes even a mirror dull; the map lamps read so
/// far start at 0.3. Below <see cref="SoftBelow"/> the wide lamp is the closer one, at <see cref="SoftStrength"/> of the
/// strength, and gets no small one.
/// </para>
/// </summary>
public static class MapLampShine
{
    /// <summary>The source size of the lamp that only shines, as a share of its reach.</summary>
    public const float SourceSize = 0.03f;

    /// <summary>How much stronger the lamp that only shines is than DS3's number (in Elden Ring's scale) says.</summary>
    public const float Strength = 34;

    /// <summary>A lamp whose DS3 Sharpness is below this keeps its highlight: DS3 caps it to a soft one.</summary>
    public const float SoftBelow = 0.15f;

    /// <summary>What a soft lamp's highlight counts: Elden Ring smears it wider than DS3 does, so there is more of it.</summary>
    public const float SoftStrength = 0.6f;

    /// <summary>
    /// How far off, in metres of view depth beyond the lamp's own reach, the shine is drawn (<see cref="MapLighting.NoViewLimit"/>
    /// has the rule). A highlight that far off is a few pixels, and the count of lamps doesn't double across a whole map.
    /// 40 is what most of Elden Ring's own live lamps have (46 of 79 in m39_20).
    /// </summary>
    public const float ViewDistance = 40;

    /// <summary>The end of the name of a lamp that only shines.</summary>
    public const string Suffix = "_shine";

    private static readonly PropertyInfo IdBytes = typeof(BTL.Light).GetProperty(nameof(BTL.Light.Unk00))!;

    /// <summary>
    /// Gives each lamp that has a highlight a second one in the same place that only shines, and takes the highlight off the
    /// first. To be called once the lamps have Elden Ring's strengths (<see cref="MapLampStrength.Fit"/>).
    /// </summary>
    /// <param name="ds3Sharpness">Each lamp's Sharpness as DS3 has it (Fit puts the source size in its place).</param>
    /// <returns>How many lamps shine, and how many keep a soft highlight of their own.</returns>
    public static (int Shines, int Soft) Split(BTL btl, IReadOnlyList<float> ds3Sharpness)
    {
        var shines = new List<BTL.Light>();
        int soft = 0;
        foreach (var (light, sharpness) in btl.Lights.Zip(ds3Sharpness).Where(l => l.First.SpecularPower > 0 && l.First.Radius > 0))
        {
            if (sharpness < SoftBelow)
            {
                light.SpecularPower *= SoftStrength;
                soft++;
                continue;
            }
            var shine = light.Clone();
            shine.Name = light.Name + Suffix;
            shine.DiffusePower = 0;
            shine.SpecularPower = light.SpecularPower * Strength;
            shine.Sharpness = SourceSize * light.Radius;
            shine.UnkC4 = ViewDistance;
            // Every lamp of both games carries 16 bytes of its own; the library only lets a read set them.
            IdBytes.SetValue(shine, MD5.HashData([.. light.Unk00 ?? [], .. Encoding.UTF8.GetBytes(shine.Name)]));
            light.SpecularPower = 0;
            shines.Add(shine);
        }
        btl.Lights.AddRange(shines);
        return (shines.Count, soft);
    }

    /// <summary>For the log.</summary>
    public static string Describe((int Shines, int Soft) lamps) => string.Create(CultureInfo.InvariantCulture,
        $"{lamps.Shines} more lamps in the same places that only shine (source {SourceSize:0.##} x reach, {Strength:0.#} times as strong, up to {ViewDistance:0} m off), so DS3's highlights stay narrow; {lamps.Soft} with a soft highlight in DS3 keep it");
}
