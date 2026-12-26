using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Which map pieces and objects cast a shadow from the sun and from lamps, placement by placement, as DS3 has it.
///
/// DS3 keeps two switches on every placement and reads nothing else for it (its program copies both straight into the
/// part's draw flags, for pieces and objects alike): ShadowSource (the sun) and PointLightShadowSource (lamps). Nearly
/// everything has both off, because DS3's walls and floors carry their shade baked: of its 54,960 map pieces 479 cast
/// a sun shadow while the game runs and 111 a lamp shadow, of its 18,069 objects 2,169 and 14. Up to 24 Dec 2026 every
/// ported piece and object cast a sun shadow, so trees and gates shaded walls that DS3 keeps in the sun, and none a
/// lamp shadow. The baked shade itself comes over separately; without it the walls behind a cliff stand in the sun.
///
/// Elden Ring decides the same per placement in pairs of bytes, read from its program: the first says whether the
/// placement decides at all, the second how; with the first at 0 the part's PartsDrawParam row decides
/// (isDirLightShadowSrc, isPointLightShadowSrc). The layout library's names for these bytes are guesses that don't fit:
/// <list type="bullet">
/// <item>lamps: IsShadowSrc, then IsStaticShadowSrc (66 of Stormveil's assets and 7 of its pieces: 1, 1);</item>
/// <item>the sun: IsCascade3ShadowSrc, then UnkE0F (10,000 assets and every piece of the sunless Siofra: 1, 0);</item>
/// <item>takes shadows: UnkE10, then IsShadowDest;</item>
/// <item>drawn into shadows alone: DrawOnlyReflectCam, then EnableOnAboveShadow (the colosseums' one map piece).</item>
/// </list>
/// DS3's third switch, ShadowDest (off on every piece of the Painted World), is not carried: those walls still show
/// their baked shade in DS3, and in Elden Ring shade can only reach a wall that takes shadows.
/// </summary>
public static class PartShadows
{
    /// <summary>
    /// Writes DS3's two switches of <paramref name="src"/> on its ported part. Parts wider than
    /// <see cref="MapDrawParams.NoSunShadowRadius"/> cast nothing whatever DS3 says (a sky or a mountain ring would
    /// shade the whole map); <paramref name="radius"/> is the placed model's, 0 when it isn't known yet.
    /// </summary>
    public static void Carry(MSB3.Part src, MSBE.Part part, float radius = 0) =>
        Set(part, src.ShadowSource && !TooWide(radius), src.PointLightShadowSource && !TooWide(radius));

    public static bool TooWide(float radius) => radius > MapDrawParams.NoSunShadowRadius;

    /// <summary>The placement itself decides both: whether it casts a shadow from the sun and from lamps.</summary>
    public static void Set(MSBE.Part part, bool sun, bool lamps)
    {
        part.IsCascade3ShadowSrc = 1;
        part.UnkE0F = (byte)(sun ? 1 : 0);
        part.IsShadowSrc = true;
        part.IsStaticShadowSrc = (byte)(lamps ? 1 : 0);
    }

    /// <summary>Whether the placement casts a sun shadow; null when it leaves that to its draw settings row.</summary>
    public static bool? Sun(MSBE.Part part) => part.IsCascade3ShadowSrc == 0 ? null : part.UnkE0F != 0;

    /// <summary>Whether the placement casts shadows from lamps; null when it leaves that to its draw settings row.</summary>
    public static bool? Lamps(MSBE.Part part) => part.IsShadowSrc ? part.IsStaticShadowSrc != 0 : null;

    /// <summary>Drawn into shadows and nowhere else, as the cards that carry DS3's baked shade are: no scenery.</summary>
    public static bool ShadowOnly(MSBE.Part part) => part.DrawOnlyReflectCam && part.EnableOnAboveShadow != 0;

    /// <summary>The port log's line for a layout: what casts shadows, and what DS3 lets cast but is too wide here.</summary>
    public static string Line(MSB3 ds3, MSBE msb)
    {
        string Of(string what, IReadOnlyCollection<MSBE.Part> parts)
        {
            int left = parts.Count(p => Sun(p) is null);
            return $"{parts.Count(p => Sun(p) == true)} of {parts.Count} {what} from the sun and {parts.Count(p => Lamps(p) == true)} from lamps"
                   + (left > 0 ? $" ({left} go by their draw row)" : "");
        }
        var pieces = msb.Parts.MapPieces.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var wide = ds3.Parts.MapPieces.Where(p => p.ShadowSource && pieces.TryGetValue(p.Name, out var placed) && Sun(placed) == false).Select(p => p.Name).ToList();
        return $"shadows as DS3 casts them: {Of("pieces", msb.Parts.MapPieces.Where(p => !ShadowOnly(p)).ToList())}, {Of("objects", msb.Parts.Assets)}"
               + (wide.Count > 0 ? $"; {wide.Count} pieces DS3 lets cast are wider than {MapDrawParams.NoSunShadowRadius * 2:0} m and don't ({string.Join(", ", wide.Take(8))}{(wide.Count > 8 ? ", ..." : "")})" : "");
    }
}
