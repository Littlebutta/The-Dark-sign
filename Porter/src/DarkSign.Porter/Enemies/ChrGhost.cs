using System.Numerics;
using BCnEncoder.Shared;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's ghosts (c1480_Ghost_FDP.mtd: the Irithyll Knights' and the Dancer's phantoms) on Elden Ring's ghost material.
/// <para>What DS3 draws (GXFlver_ColDifSpcBumpEmiMulIblGhost.spx, read from its compiled shaders 2026-12-24): next to
/// nothing but an outline. The surface is black; its alpha is a smoke pattern (BD_Ghost_Scroll) that covers a twentieth
/// of it and drifts along the UVs; and where the surface turns away from the camera its colour goes to the material
/// file's g_GhostEdgeColor (3 3 4, a bright blue white): <c>rim = saturate((1 - N.V - start) * slope)</c>. The vertex
/// colour's alpha picks one of two such layers, each on its own UV set; on every ghost mesh it is the second.</para>
/// <para>Elden Ring's materials C[Ghost] still name that shader, but the game no longer has it. Its own ghost shader
/// (C[c2050]_Ghost.spx) draws <c>colour * (glow + base)</c> with the alpha <c>glow * pattern + base</c>, where
/// <c>base = 0.5 + 0.5 * F</c>, <c>F = (1 - saturate(N.V - bias)) ^ power * (rim - floor) + floor</c>, plus two noises.
/// The rim is in the colour and in the alpha there; with a very small rim and a colour as many times larger, what is
/// left of it in the alpha is nothing, and the product is DS3's: pattern * edge colour * rim (<see cref="Apply"/>).</para>
/// <para>Up to 1.0.1110 the port drew them on the glowing material with the first layer's smoke as colour and glow, and
/// no outline at all.</para>
/// </summary>
public static class ChrGhost
{
    /// <summary>A DS3 material file's outline: its colour, the <c>1 - N.V</c> it starts at, how steeply it rises, and how much of it blooms.</summary>
    public readonly record struct Edge(Vector3 Colour, float Start, float Slope, float Bloom);

    /// <summary>A ghost's smoke (the texture whose alpha it is, by its new name), its UV set, how often it repeats, how fast it drifts, and its outline.</summary>
    public sealed record Look(string Smoke, int UvSet, Vector2 Scale, Vector2 Drift, Edge Edge)
    {
        /// <summary>The white texture that takes the place of the shader's glow map (<see cref="Maps"/>).</summary>
        public string? White { get; init; }
    }

    /// <summary>The vanilla material it is copied from.</summary>
    public const string Matbin = "C[c2050]_FC_Ghost";

    private const string Prefix = "C_c2050__Ghost_snp_";
    private const string Glow = Prefix + "Texture2D_4_EmissiveMap", Pattern = Prefix + "Texture2D_8_AlbedoMap";
    private static readonly string[] Noises = [Prefix + "Texture2D_3_AlbedoMap", Prefix + "Texture2D_6_AlbedoMap"];

    // How large the rim is in the shader's alpha: 0.0025 where DS3's smoke is 0.05 on average.
    private const float Rim = 1f / 400f;

    /// <summary>The outline a DS3 material file names, or null for one of another shader.</summary>
    public static Edge? Read(MTD mtd)
    {
        float[]? Values(string name) => mtd.Params.FirstOrDefault(p => p.Name == name)?.Value as float[];
        if (Values("g_GhostEdgeColor") is not { Length: >= 3 } colour || Values("g_GhostEdgeParam") is not { Length: >= 2 } edge || edge[1] <= 0)
            return null;
        return new Edge(new Vector3(colour[0], colour[1], colour[2]), edge[0], edge[1], Values("g_GlowScale") is { Length: 4 } bloom ? bloom[3] : 0);
    }

    /// <summary>The look of a DS3 ghost, or null for another material. Read before its GX list and textures are replaced.</summary>
    /// <param name="second">Whether the meshes draw the second of its two layers (their vertex colour's alpha).</param>
    /// <param name="held">Whether the character has a texture of that new name.</param>
    public static Look? Of(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, ChrBlend.Ds3Draw? draw, bool second,
        Func<string, string> rename, Func<string, bool> held)
    {
        if (draw is not { Blended: true, Ghost: { } edge }
            || material.Textures.FirstOrDefault(t => t.Path.Length > 0 && t.ParamName == (second ? "g_DiffuseTexture2" : "g_DiffuseTexture")) is not { } smoke
            || rename(ChrSharedTextures.NameOf(smoke.Path)) is not { } name || !held(name))
            return null;
        // GX32 and GX33: how far the textures of the first and the second UV set drift in a second (0.05 and -0.07 on both ghosts).
        var drift = material.GXIndex >= 0 && material.GXIndex < gxLists.Count
            && gxLists[material.GXIndex].FirstOrDefault(g => g.ID == (second ? "GX33" : "GX32"))?.Data is { Length: >= 8 } data
            ? new Vector2(BitConverter.ToSingle(data, 0), BitConverter.ToSingle(data, 4)) : Vector2.Zero;
        return new Look(name, second ? 1 : 0, smoke.TilingScale is { X: > 0, Y: > 0 } scale ? scale : Vector2.One, drift, edge);
    }

    /// <summary>The FLVER textures of a ghost, in its MATBIN's order.</summary>
    public static List<FLVER2.Texture> Textures() =>
        [.. new[] { Noises[0], Glow, Noises[1], Pattern }.Select(name => new FLVER2.Texture(name, "", Vector2.One, 0, 0, 0, 0, 0))];

    /// <summary>
    /// Gives a ghost's meshes the vertices Elden Ring's ghost shader reads: the smoke's UVs first, one tangent, the
    /// vertex colour of every character, and one more number per vertex (0) that scales its noises.
    /// </summary>
    /// <param name="ghosts">The ghost materials, by index.</param>
    public static void Vertices(FLVER2 flver, IReadOnlyDictionary<int, Look> ghosts)
    {
        int layout = -1;
        foreach (var mesh in flver.Meshes)
        {
            if (!ghosts.TryGetValue(mesh.MaterialIndex, out var look))
                continue;
            foreach (var vertex in mesh.Vertices)
            {
                var uv = vertex.UVs.Count > look.UvSet ? vertex.UVs[look.UvSet] : Vector3.Zero;
                Refill(vertex.UVs, uv, uv, Vector3.Zero, Vector3.Zero);
                Refill(vertex.Tangents, vertex.Tangents.Count > 0 ? vertex.Tangents[0] : new Vector4(1, 0, 0, 1));
                Refill(vertex.Colors, new FLVER.VertexColor(1f, 1f, 0f, 0f));
            }
            if (layout < 0)
            {
                layout = flver.BufferLayouts.Count;
                flver.BufferLayouts.Add(
                [
                    new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
                    new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
                    new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
                    new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1),
                ]);
            }
            mesh.VertexBuffers = [new FLVER2.VertexBuffer(layout)];
        }

        static void Refill<T>(List<T> list, params T[] values)
        {
            list.Clear();
            list.AddRange(values);
        }
    }

    /// <summary>
    /// The maps the ghost draws with, added to <paramref name="textures"/>: the smoke's alpha as a colour (Elden Ring's
    /// shader reads its pattern's red), and white for the glow map the pattern is multiplied by.
    /// </summary>
    public static Look Maps(TPF textures, Look look, string tag)
    {
        TPF.Texture? Held(string name) => textures.Textures.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (Held(look.Smoke) is not { } smoke)
            return look;
        string pattern = $"{(look.Smoke.EndsWith("_a", StringComparison.OrdinalIgnoreCase) ? look.Smoke[..^2] : look.Smoke)}_ghost_m", white = $"{tag}_ghost_white_m";
        if (Held(pattern) is null)
        {
            var map = WeaponTextures.Decode(smoke.Bytes);
            var grey = map.Pixels.SelectMany(p => new[] { p.a, p.a, p.a, byte.MaxValue }).ToArray();
            textures.Textures.Add(new TPF.Texture(pattern, 103, 0, WeaponTextures.Encode(grey, map.Width, map.Height, CompressionFormat.Bc4, 80), TPF.TPFPlatform.PC));
        }
        if (Held(white) is null)
            textures.Textures.Add(new TPF.Texture(white, 0, 0, ModelPort.SolidDxt1(0xFFFF), TPF.TPFPlatform.PC));
        return look with { Smoke = pattern, White = white };
    }

    /// <summary>Fills a copy of <see cref="Matbin"/> with a DS3 ghost's smoke and outline, and returns how many samplers name a DS3 texture.</summary>
    public static int Apply(MATBIN matbin, ChrMaterial material, Look look)
    {
        foreach (var sampler in matbin.Samplers)
            if ((sampler.Type switch { Glow => look.White, Pattern => look.Smoke, _ => null }) is { } texture)
            {
                sampler.Path = $"{material.TextureFolder}{texture}.tif";
                sampler.Unk14 = sampler.Type == Pattern ? look.Scale : Vector2.One;
            }
        var (power, bias) = Curve(look.Edge.Start, look.Edge.Slope);
        // The curve's value where the surface faces the camera is taken off, so the rim is 0 there and 1 at the outline.
        float facing = MathF.Pow(bias, power), floor = -1 - 2 * Rim * facing / (1 - facing), rim = floor + 2 * Rim / (1 - facing);
        var edge = look.Edge.Colour;
        foreach (var p in matbin.Params)
            p.Value = p.Name switch
            {
                "g_BlendMode" => material.BlendMode,
                "g_AlphaRef" => new[] { material.AlphaRef, material.AlphaSpread },
                "g_GlowScale" => new[] { 1f, 1f, 1f, look.Edge.Bloom },
                "group_3_CommonUV-UVParam" => new[] { 1f, 1f },
                // The glow map counts in the alpha, and the pattern is multiplied into it.
                Prefix + "0_bool_3" or Prefix + "0_bool_4" => true,
                Prefix + "0_color_1" => new[] { edge.X, edge.Y, edge.Z, 1f, Brightness },
                Prefix + "0_float_1" => power,
                Prefix + "0_float_2" => bias,
                Prefix + "0_float_3" or Prefix + "0_float_22" => rim,
                Prefix + "0_float_4" => floor,
                // The two noises, and the glow map in the colour: DS3's smoke is black (0.006).
                Prefix + "0_float_17" or Prefix + "0_float_18" or Prefix + "0_float_20" => 0f,
                Prefix + "0_float_24" => 1f,
                Prefix + "0_float2_4" => new[] { look.Drift.X, look.Drift.Y },
                _ => p.Value,
            };
        return 1;
    }

    // An outline is unlit: as bright as in DS3 at the same share of its light as the skies and glow maps.
    private static float Brightness => MapUnlitLight.Scale(null) / Rim;

    /// <summary>
    /// The power and bias with which Elden Ring's smooth rim comes nearest to DS3's straight one, over the width of a
    /// limb seen from the front (0.04 off on average for the 0.3 and 3 of the ghosts: power 7, bias 0.42).
    /// </summary>
    public static (float Power, float Bias) Curve(float start, float slope)
    {
        var facing = Enumerable.Range(0, 100).Select(i => MathF.Sqrt(1 - MathF.Pow((i + 0.5f) / 100, 2))).ToArray();
        var ds3 = facing.Select(f => Math.Clamp((1 - f - start) * slope, 0, 1)).ToArray();
        (float Power, float Bias) best = default;
        float least = float.MaxValue;
        for (float bias = 0; bias < 0.95f; bias += 0.02f)
            for (float power = 0.5f; power <= 12; power += 0.25f)
            {
                float low = MathF.Pow(bias, power), off = 0;
                for (int i = 0; i < facing.Length && off < least; i++)
                    off += MathF.Pow((MathF.Pow(1 - Math.Clamp(facing[i] - bias, 0, 1), power) - low) / (1 - low) - ds3[i], 2);
                if (off < least)
                    (best, least) = ((power, bias), off);
            }
        return best;
    }
}
