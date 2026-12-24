using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's shine on map surfaces: how much light a wall, a floor or a bronze door reflects, and how tightly.
/// <para>
/// Both games keep a surface's gloss in its normal map's blue channel, but read it by different curves, and DS3 names the
/// reflected light in a map of its own (g_SpecularTexture, "..._GSBlendMap_ReflectanceMap_k"), which Elden Ring has as
/// a metal share over the colour (<see cref="Ds3Surface"/>, read from both games' shaders). Up to 1.0.112x the map port
/// copied DS3's gloss as it was, so stone got highlights up to three times too tight and bright, and left the
/// reflectance maps behind: iron, bronze, wet mud, glazed tile and gold thread were all drawn as dull stone.
/// </para>
/// <para>
/// Now every normal map a ported map material reads has its gloss converted (<see cref="MapTextures"/>). A material whose
/// reflectance goes above what Elden Ring gives any non-metal (<see cref="Shines(byte[])"/>) also takes the version of
/// its Elden Ring shader that reads a metal map (M[AMSN], M[AMSN]_Edge, M[AMSN][Mb2] for the port's M[AMSN_V] ones), with
/// a colour and a metal map solved from DS3's two (<see cref="Register"/>). Most of DS3's stone and earth reflects 0.04
/// to 0.05, which is Elden Ring's fixed 0.04 to the eye: that keeps the plain shader and DS3's own colour texture.
/// </para>
/// <para>
/// What the metal shaders read was taken from vanilla map pieces and allmaterial on 2026-12-24: the vertex layout is their
/// plain twin's, and the GX list holds a tint of five ones and a metal offset of 0 (m14_00_245, m11_00_130), in GXMD.
/// </para>
/// </summary>
public static class MapSurfaces
{
    /// <summary>What a template kind's name ends in when its shader reads a metal map ("opaque-metal", "blend2-metal").</summary>
    public const string MetalSuffix = "-metal";

    /// <summary>The reflectance (linear) from which a texel needs a metal map: half as much again as Elden Ring's 0.04.</summary>
    public const float MetalFrom = 0.06f;

    /// <summary>The share of a reflectance map's texels that must reach <see cref="MetalFrom"/>.</summary>
    private const float ShinyShare = 0.01f;

    /// <summary>Vanilla materials on the metal shaders, tried in order, taken by name from allmaterial.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Matbins = new Dictionary<string, string[]>
    {
        ["opaque-metal"] = ["m14_00_245", "m10_00_067", "m10_00_203", "m10_00_204", "m10_00_205"],
        ["edge-metal"] = ["m11_00_130", "m10_00_367", "m10_00_373", "m10_00_375", "m10_00_387"],
    };

    private static readonly IReadOnlyDictionary<string, (string Shader, int Tint, int GxmdVersion)> Shaders = new Dictionary<string, (string, int, int)>
    {
        ["opaque-metal"] = ("M[AMSN]", 243, 133),
        ["edge-metal"] = ("M[AMSN]_Edge", 244, 131),
    };

    /// <summary>GXMD's number for the metal offset of M[AMSN] and M[AMSN]_Edge.</summary>
    private const int MetalOffset = 239;

    /// <summary>The one-layer metal templates these MATBINs have, laid out as Elden Ring's map pieces are.</summary>
    public static IEnumerable<MapModelPort.MaterialTemplate> Templates(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var (kind, names) in Matbins)
            foreach (var name in names)
            {
                if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(kind, matbin))
                    continue;
                var (_, tint, version) = Shaders[kind];
                var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
                gx.Add(new FLVER2.GXItem("GXMD", version, MapLayeredMaterials.Gxmd((tint, [1, 1, 1, 1, 1]), (MetalOffset, [0]))));
                gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
                yield return new MapModelPort.MaterialTemplate(kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx, Layout());
                break;
            }
    }

    private static bool Usable(string kind, MATBIN matbin) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shaders[kind].Shader, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(matbin.SourcePath)
        && matbin.Samplers.Select(s => MapModelPort.Role(s.Type)).ToHashSet().SetEquals([("albedo", 0), ("normal", 0), ("metallic", 0)]);

    // Position, normal, tangent, vertex colour 1, short UV: M[AMSN], M[AMSN]_Edge, their plain twins and M[Rock][m12] alike.
    internal static FLVER2.BufferLayout Layout() =>
    [
        new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0),
        new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
        new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0),
        new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
        new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0),
    ];

    /// <summary>
    /// A DS3 material's reflectance map: g_SpecularTexture, or a terrain blend's first layer's (the port's copies of a
    /// material for another layer hold that layer's in the same place).
    /// </summary>
    public static FLVER2.Texture? Reflectance(FLVER2.Material m) =>
        m.Textures.FirstOrDefault(t => t.ParamName == "g_SpecularTexture" && t.Path.Length > 0)
        ?? m.Textures.FirstOrDefault(t => t.ParamName.EndsWith("ReflectanceMap_0", StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0);

    /// <summary>Whether a reflectance map reflects more than Elden Ring's non-metals do on a visible part of it.</summary>
    public static bool Shines(byte[] dds)
    {
        // DS3's own smaller mip levels are enough to tell, and read hundreds of times faster than a 2048 texture.
        int levels = DdsMips.Read(dds) is { } info ? Math.Max(0, (int)MathF.Ceiling(MathF.Log2(Math.Max(info.Width, info.Height) / 128f))) : 0;
        var (pixels, w, h) = MapSkyFades.Decode(DdsMips.Drop(dds, levels));
        if (pixels is null || w <= 0 || h <= 0 || pixels.Length < w * h)
            return false;
        int shiny = 0;
        for (int i = 0; i < w * h; i++)
            if (Shiny(pixels[i]))
                shiny++;
        return shiny > 0 && shiny >= ShinyShare * w * h;
    }

    /// <summary>The same for a flat reflectance map, which says its colour in its name; null for any other name.</summary>
    public static bool? Shines(string name) => Ds3Surface.FlatColour(name) is { } c ? Shiny(c) : null;

    // MetalFrom as an 8-bit sRGB value.
    private static readonly int ShinyByte = (int)MathF.Ceiling(255 * (1.055f * MathF.Pow(MetalFrom, 1 / 2.4f) - 0.055f));

    private static bool Shiny(ColorRgba32 c) => Math.Max(c.r, Math.Max(c.g, c.b)) >= ShinyByte;

    /// <summary>A colour texture and a metal map (<paramref name="ColourName"/>, <paramref name="MetalName"/>) made from a DS3 colour texture and the reflectance map drawn over it.</summary>
    public sealed record Recipe(string Colour, string Reflectance, string ColourName, string MetalName);

    /// <summary>Every such pair some ported material reads, by both of its names (which say what they are made from, so maps can share them).</summary>
    public static readonly ConcurrentDictionary<string, Recipe> Recipes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of the pair for two DS3 textures, which <see cref="MapTextures"/> bakes where a map needs it.</summary>
    public static Recipe Register(string colour, string reflectance)
    {
        var stem = "DKSm_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{colour}|{reflectance}".ToLowerInvariant())), 0, 6).ToLowerInvariant();
        var recipe = new Recipe(colour, reflectance, stem + "_a", stem + "_m");
        Recipes.TryAdd(recipe.MetalName, recipe);
        return Recipes.GetOrAdd(recipe.ColourName, recipe);
    }

    /// <summary>
    /// Bakes a pair, at the DS3 textures' own sizes. A colour texture that is missing gives null (its material then shows the
    /// stand-in every missing texture gets); a reflectance map that is missing or can't be read leaves DS3's colour and no
    /// metal, and <paramref name="plain"/> says so.
    /// </summary>
    public static (TPF.Texture Colour, TPF.Texture Metal)? Build(Recipe recipe, TPF.Texture? colour, TPF.Texture? reflectance, out bool plain)
    {
        plain = true;
        if (colour is null)
            return null;
        (byte[] Metal, byte[] Colour)? made = null;
        try
        {
            made = Ds3Surface.Pair(colour.Bytes, reflectance?.Bytes, recipe.Reflectance);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"warning: {recipe.Colour} over {recipe.Reflectance}: drawn as a non-metal ({ex.GetType().Name}: {ex.Message})");
        }
        plain = made is null;
        // A colour map DS3 keeps uncompressed was written as BC7, which the TPF has to say.
        byte format = made is not null && WeaponTextures.AlbedoFormat(colour.Bytes) is null ? MapSkyFades.TpfAlphaFormat : colour.Format;
        return (new TPF.Texture(recipe.ColourName, format, colour.Flags1, made?.Colour ?? colour.Bytes, TPF.TPFPlatform.PC),
            new TPF.Texture(recipe.MetalName, MapBlendEdges.TpfOneChannel, 0, made?.Metal ?? ModelPort.BlackBc4Dds(), TPF.TPFPlatform.PC));
    }

    /// <summary>What the materials of one map (or of the objects) took, for the port log.</summary>
    public sealed class Stats
    {
        private readonly ConcurrentDictionary<string, byte> _pairs = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Materials on a metal shader; materials whose shiny layer sits on a shader with no metal version (three and four layers).</summary>
        public int Metal, LeftOut;

        internal void Pair(Recipe recipe) => _pairs.TryAdd(recipe.ColourName, 0);

        public string Summary =>
            $"shine: {Metal} material uses reflect as DS3's metal and wet surfaces do ({_pairs.Count} colour and metal maps made from DS3's)"
            + (LeftOut > 0 ? $"; {LeftOut} blends of three or four layers with a shiny one keep a plain shader (Elden Ring has no metal version)" : "");
    }

    /// <summary>
    /// A layered material with its shiny layers' colour and metal maps in place, when there is a metal shader for as many
    /// layers; the layers that need none keep DS3's colour texture and take a black metal map.
    /// </summary>
    public static MapLayeredMaterials.Spec Shine(MapLayeredMaterials.Spec spec, Func<string, bool> shines, bool hasMetalTemplate, Stats stats)
    {
        if (!spec.Layers.Any(l => l.Reflectance is not null && shines(l.Reflectance)))
            return spec;
        if (!hasMetalTemplate)
        {
            Interlocked.Increment(ref stats.LeftOut);
            return spec;
        }
        Interlocked.Increment(ref stats.Metal);
        return spec with
        {
            Layers = spec.Layers.Select(l =>
            {
                if (l.Reflectance is null || !shines(l.Reflectance))
                    return l;
                var recipe = Register(l.Albedo, l.Reflectance);
                stats.Pair(recipe);
                return l with { Albedo = recipe.ColourName, Metal = recipe.MetalName };
            }).ToList(),
        };
    }

    /// <summary>The names a DS3 texture a recipe is made from can have (see <see cref="MapBlendEdges.SourceNames"/>).</summary>
    public static IEnumerable<string> SourceNames(string name, MapId map) => [name, map.ToString()[..6] + "_" + name];
}
