using System.Collections.Concurrent;
using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The curves DS3 mixes a layered map material's textures by, and the edge textures that make Elden Ring's layered
/// shaders draw the same curves (<see cref="MapLayeredMaterials"/>).
/// <para>
/// <b>DS3, terrain blends</b> (MultiBlend2/3/4_et1, read from the compiled pixel shaders 2026-12-24): layer j is painted
/// over the layers below it with
/// <code>t = saturate((w - k * (1 - w) * (edge + 0.01)) * (s * colourAlpha + 1))</code>
/// w = the layer's vertex weight, edge = the blend edge texture's red, k and s = the material's GXMD values 27 and 28.
/// Elden Ring's M[AMSN_V][Mb2] holds the same formula and reads the same GXMD values, so two layers need no edge
/// texture of their own.
/// </para>
/// <para>
/// <b>Elden Ring's [Mb3] and [Mb4]</b> mix by t = saturate(1 - 1.4 * K * (1 + edge - 2 * w)): the width of the step is one
/// number for the whole material (K) and the edge texture only moves it. <see cref="TerrainFit"/> finds the K, the weight
/// range and the edge values under which that is DS3's step: its middle where DS3 has it at every edge value, its
/// width DS3's mean width.
/// </para>
/// <para>
/// <b>DS3, two-layer materials</b> (M[ARSN]_m, _l_m, _l_p_m: ColDifSpcBumpMulMask, read the same day; the lightmapped
/// and snow variants share it): the second layer shows with
/// <code>y = (2 * mask - 1) * c;  t = smoothstep(saturate(y > 0 ? a * (1 + y) : a + y * (1 - a)))</code>
/// a = the vertex colour's alpha, c = the material's GX01 value. So a vertex at alpha 0 shows the first layer whatever
/// the mask says, and one at alpha 1 the second. Up to 1.0.11xx the port had it the other way round, as mask x
/// (1 - alpha), a guess made before the shader was read: moss on walls DS3 keeps bare, bare rock on far hills DS3
/// covers with forest. <see cref="MaskFit"/> turns the mask into the edge texture of an [Mb2] material whose weight is a.
/// </para>
/// </summary>
public static class MapBlendEdges
{
    /// <summary>DS3's weight of a two-layer material's second layer, from its mask, vertex alpha and GX01 value.</summary>
    public static float SecondLayer(float mask, float alpha, float contrast)
    {
        float y = (2 * mask - 1) * contrast;
        float x = Math.Clamp(y > 0 ? alpha * (1 + y) : alpha + y * (1 - alpha), 0f, 1f);
        return x * x * (3 - 2 * x);
    }

    /// <summary>DS3's (and Elden Ring's [Mb2]) weight of a terrain blend layer over the ones below it.</summary>
    public static float TerrainLayer(float weight, float edge, float k, float sharpness) =>
        Math.Clamp((weight - k * (1 - weight) * (edge + 0.01f)) * (sharpness + 1), 0f, 1f);

    /// <summary>Elden Ring's [Mb3]/[Mb4] weight of a layer over the ones below it.</summary>
    public static float SlopeLayer(float weight, float edge, float slope) =>
        Math.Clamp(1 - 1.4f * slope * (1 + edge - 2 * weight), 0f, 1f);

    /// <summary>
    /// An [Mb3]/[Mb4] material that steps as a DS3 terrain blend does: the material's slope K, the vertex weight for DS3
    /// weight 0 (weights run from there to 1), and the edge value for each of the 256 values of DS3's edge texture.
    /// </summary>
    public sealed record Terrain(float Slope, float WeightFrom, byte[] Table)
    {
        public float Weight(float ds3) => WeightFrom + (1 - WeightFrom) * Math.Clamp(ds3, 0f, 1f);
    }

    public static Terrain TerrainFit(float k, float sharpness)
    {
        k = Math.Max(k, 0);
        sharpness = Math.Max(sharpness, 0);
        // DS3's step at one edge value: it starts at E / (1 + E) and is 1 / ((s + 1) (1 + E)) wide.
        (float Middle, float Width) Step(float edge)
        {
            float e = k * (edge + 0.01f), width = 1 / ((sharpness + 1) * (1 + e));
            return (e / (1 + e) + width / 2, width);
        }
        float mean = Enumerable.Range(0, 17).Average(i => Step(i / 16f).Width);
        float range = Math.Min(1f, 1 / Math.Max(2 * (1 - Step(0).Middle) - mean, 1e-3f));
        var table = new byte[256];
        for (int i = 0; i < 256; i++)
            table[i] = Byte(1 - 2 * range * (1 - Step(i / 255f).Middle) + range * mean);
        return new Terrain(1 / (2.8f * range * mean), 1 - range, table);
    }

    /// <summary>
    /// An [Mb2] material that mixes as a DS3 two-layer one does, its weight the vertex alpha: the GXMD values 27 and 28
    /// (<paramref name="K"/>, <paramref name="Sharpness"/>) and the edge value for each of the 256 values of the mask.
    /// </summary>
    public sealed record TwoLayer(float K, float Sharpness, byte[] Table);

    private static readonly ConcurrentDictionary<float, TwoLayer> MaskFits = new();

    public static TwoLayer MaskFit(float contrast) => MaskFits.GetOrAdd(contrast, c =>
    {
        // At one mask value DS3's curve in alpha is a smoothstep with its middle at Middle; [Mb2]'s is a straight ramp of
        // slope S (1 + E) that starts at E / (1 + E). E is set so the middles agree; S, one number for the material, by
        // the least error over all masks and alphas.
        static float Middle(float y) => y > 0 ? 0.5f / (1 + y) : (0.5f - y) / (1 - y);
        static float Edge(float y, float s) => Math.Max(0f, (Middle(y) - 0.5f / s) / (1 - Middle(y)));
        float best = 1.5f, least = float.MaxValue;
        for (float s = 1; s <= 12; s += 0.125f)
        {
            float error = 0;
            for (int m = 0; m <= 32; m++)
            {
                float edge = Edge((m / 16f - 1) * c, s);
                for (int a = 0; a <= 32; a++)
                {
                    float d = Math.Clamp((a / 32f * (1 + edge) - edge) * s, 0, 1) - SecondLayer(m / 32f, a / 32f, c);
                    error += d * d;
                }
            }
            if (error < least)
                (least, best) = (error, s);
        }
        var edges = Enumerable.Range(0, 256).Select(i => Edge((i / 127.5f - 1) * c, best)).ToArray();
        float k = edges.Max() / 1.01f;
        return new TwoLayer(k, best - 1, edges.Select(e => k > 0 ? Byte(e / k - 0.01f) : (byte)0).ToArray());
    });

    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);

    /// <summary>An edge texture made from the red of a DS3 one through a 256-entry table; no source: one flat value, the table's middle.</summary>
    public sealed record Recipe(string? Source, byte[] Table);

    /// <summary>Every edge texture some ported material reads, by name (a name says what it is made from, so maps can share one).</summary>
    public static readonly ConcurrentDictionary<string, Recipe> Recipes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The name of the texture made by a recipe, which <see cref="MapTextures"/> bakes where a map needs it.</summary>
    public static string Register(string? source, byte[] table)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes((source ?? "").ToLowerInvariant() + "|").Concat(table).ToArray();
        var name = "DKSe_" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 6).ToLowerInvariant();
        Recipes.TryAdd(name, new Recipe(source, table));
        return name;
    }

    /// <summary>
    /// The names a recipe's source can have: its own, or that with the map's area in front (a model may name a texture
    /// without its area, "o331303_wall_mask_01" for "m33_00_o331303_wall_mask_01", as <see cref="MapMasks"/> finds).
    /// </summary>
    public static IEnumerable<string> SourceNames(Recipe recipe, MapId map) =>
        recipe.Source is not { } source ? [] : [source, map.ToString()[..6] + "_" + source];

    /// <summary>The TPF format byte of a one-channel (BC4) texture, as <see cref="MapModelPort.BlackMetallic"/> has it.</summary>
    public const byte TpfOneChannel = 103;

    /// <summary>
    /// Bakes a recipe at the size of its DS3 texture, or as one flat 4 x 4 block when that is missing or can't be read
    /// (<paramref name="flat"/> then says so): the layers still mix, without the texture's ragged edge.
    /// </summary>
    public static TPF.Texture Build(string name, Recipe recipe, TPF.Texture? source, out bool flat)
    {
        ColorRgba32[]? pixels = null;
        int w = 0, h = 0;
        if (source is not null)
            (pixels, w, h) = MapSkyFades.Decode(source.Bytes);
        flat = pixels is null || w <= 0 || h <= 0 || pixels.Length < w * h;
        if (flat)
            (w, h) = (4, 4);
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            byte v = recipe.Table[flat ? 128 : pixels![i].r];
            rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = v;
            rgba[i * 4 + 3] = 255;
        }
        return new TPF.Texture(name, TpfOneChannel, 0, WeaponTextures.Encode(rgba, w, h, CompressionFormat.Bc4, 80), TPF.TPFPlatform.PC);
    }
}
