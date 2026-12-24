using System.Numerics;
using BCnEncoder.Shared;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's veils (Veill.spx: Yorshka's veil and the Jailers' white hoods; Veill_NoLight.spx: the Dancer's veil, sleeves and
/// waist cloth, and the Murkman Spirits; SAT_Equip_Veill.spx: the veils of DS3's armour) on Elden Ring's materials.
/// <para>What DS3 draws (read from its compiled shaders 2026-12-24): a thin cloth whose colour changes with the angle it
/// is seen at, <c>saturate(map * F + edge colour * (1 - F))</c> with <c>F = (saturate(N.V) + float_2) ^ float_1</c>. F is
/// over 1 where the cloth faces the camera, so it is darker than its map there and goes to the edge colour where it
/// turns away. The alpha is the map's. Veill.spx and SAT_Equip_Veill.spx light that colour; Veill_NoLight.spx draws it as it is.</para>
/// <para>Elden Ring's shader of Rennala's dress (C[c2030]_Fabric.spx, variant 0) mixes the same way:
/// <c>lerp(colour, edge map, float_25 * (1 - saturate(N.V - float_23)) ^ float_24)</c>, lit. A lit veil is drawn with it,
/// from two maps: what DS3's formula gives seen from the front, and at the edge (<see cref="Maps"/>). An unlit one goes on
/// the glowing crystal shader (C[Crystal]_Glow.spx) as a black surface with a glow map and a rim of light, which add up to
/// the same. The Murkman Spirit's file darkens what is behind it (g_BlendMode 3) by a colour that is black in the middle
/// and white at the edge: a black cloth whose alpha falls off at the edge, as Elden Ring's ghost shader has.</para>
/// <para>On the four characters' own maps the result is 0.01 off DS3's colour on average for the lit ones and 0.03 for
/// the Dancer's, from the front to the outline. All of these shaders turn the normal of a back side round.</para>
/// <para>Up to 1.0.1110 the port drew all of them with their map alone, lit, on Elden Ring's plain see-through material:
/// the Dancer's and Yorshka's veils far too bright from the front, and the Murkman Spirits as solid shapes.</para>
/// </summary>
public static class ChrVeil
{
    /// <summary>How a veil is drawn: lit, as its own light, or as a shadow over what is behind it.</summary>
    public enum Kind { Lit, Unlit, Shadow }

    /// <summary>A share that rises where a surface turns away from the camera: <c>Strength * (1 - saturate(N.V - From)) ^ Power</c>.</summary>
    public readonly record struct Rim(float From, float Power, float Strength)
    {
        public float At(float facing) => Strength * MathF.Pow(1 - Math.Clamp(facing - From, 0, 1), Power);
    }

    /// <summary>A DS3 veil: its edge colour, and the power and the summand of its F.</summary>
    public sealed record Look(Kind Kind, Vector3 Edge, float Power, float Bias)
    {
        /// <summary>What <see cref="Maps"/> found: the maps' names, the rim, and the light at it.</summary>
        public string? Front { get; init; }
        public string? Side { get; init; }
        public string? White { get; init; }
        public string? Flat { get; init; }
        public Rim Rim { get; init; }
        public Vector3 RimLight { get; init; }

        /// <summary>DS3's F.</summary>
        public float Share(float facing) => MathF.Pow(MathF.Max(0, facing + Bias), Power);

        /// <summary>DS3's colour of a texel, in linear light, by how much the cloth faces the camera (N.V).</summary>
        public Vector3 Colour(Vector3 map, float facing) => Vector3.Clamp(map * Share(facing) + Edge * (1 - Share(facing)), Vector3.Zero, Vector3.One);
    }

    private const string Fabric = "C_c2030__Fabric_snp_", Crystal = "C_Crystal__Glow_snp_", Ghost = "C_c2050__Ghost_snp_", Map = "Texture2D_";

    // DS3's veil shaders: the slot of the colour map, the IDs of the edge colour, the power and the summand in a model's
    // GXMD item (from the shader's metaparam), and the shader's defaults for them.
    private readonly record struct Shader(string Slot, bool Lit, int EdgeId, int PowerId, int BiasId, Vector3 Edge, float Power, float Bias);
    private static readonly Shader[] Shaders =
    [
        new("Veill_snp_Texture2D_2_AlbedoMap_0", true, 91, 48, 49, new(1, 0.978f, 1), 0.8f, -0.1f),
        new("Veill_NoLight_snp_Texture2D_2_AlbedoMap_0", false, 91, 48, 49, new(1, 0.978f, 1), 0.8f, -0.1f),
        new("SAT_Equip_Veill_snp_Texture2D_5_AlbedoMap_0", true, 333, 336, 334, Vector3.One, 0.65f, 0.4f),
    ];

    // The dress's shader multiplies the cloth's colour by a second, tiled map and this.
    private const float TileBrightness = 4.55f;

    // The angles the two games' curves are compared at (N.V).
    private static readonly float[] Facings = [.. Enumerable.Range(0, 10).Select(i => (i + 0.5f) / 10)];

    /// <summary>The look of a DS3 veil, or null for another material. Read before its GX list and textures are replaced.</summary>
    /// <param name="held">Whether the character has a texture of that new name.</param>
    public static Look? Of(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, ChrBlend.Ds3Draw? draw, Func<string, string> rename, Func<string, bool> held)
    {
        if (draw is not { Blended: true } || material.Textures.FirstOrDefault(t => Shaders.Any(s => s.Slot == t.ParamName)) is not { Path.Length: > 0 } slot
            || rename(ChrSharedTextures.NameOf(slot.Path)) is not { } name || !held(name))
            return null;
        var shader = Shaders.Single(s => s.Slot == slot.ParamName);
        var numbers = ChrFlow.Numbers(gxLists, material.GXIndex);
        float One(int id, float otherwise) => numbers.GetValueOrDefault(id) is { Length: 1 } n ? n[0] : otherwise;
        var edge = numbers.GetValueOrDefault(shader.EdgeId) is { Length: 5 } c ? new Vector3(c[0], c[1], c[2]) * c[4] : shader.Edge;
        var kind = draw is { BlendMode: 3 } ? Kind.Shadow : shader.Lit ? Kind.Lit : Kind.Unlit;
        return new Look(kind, edge, One(shader.PowerId, shader.Power), One(shader.BiasId, shader.Bias));
    }

    /// <summary>The vanilla material a veil is copied from.</summary>
    public static string Matbin(Look look) => look.Kind switch { Kind.Lit => "C[c2030]_BD_Pattern", Kind.Unlit => ChrCrystal.Matbin, _ => ChrGhost.Matbin };

    /// <summary>The FLVER textures of a veil, in its MATBIN's order.</summary>
    public static List<FLVER2.Texture> Textures(Look look) => look.Kind switch
    {
        Kind.Lit => [.. new[] { "2_AlbedoMap", "7_AlbedoMap", "0_NormalMap", "1_AlbedoMap", "13_MetallicMap", "3_MetallicMap", "6_NormalMap", "10_AlbedoMap", "14_AlbedoMap", "12_NormalMap", "16_NormalMap", "9_NormalMap", "8_AlbedoMap", "11_NormalMap" }
            .Select(name => new FLVER2.Texture(Fabric + Map + name, "", Vector2.One, 0, 0, 0, 0, 0))],
        Kind.Unlit => ChrCrystal.Textures(),
        _ => ChrGhost.Textures(),
    };

    /// <summary>Gives a veil's meshes the vertices the three shaders read: DS3's have no vertex colour.</summary>
    /// <param name="veils">The veil materials, by index.</param>
    public static void Vertices(FLVER2 flver, IReadOnlyDictionary<int, Look> veils)
    {
        ChrGhost.Vertices(flver, veils.Where(v => v.Value.Kind == Kind.Shadow).ToDictionary(v => v.Key, _ => new ChrGhost.Look("", 0, Vector2.One, Vector2.Zero, default)));
        ChrCrystal.White(flver, Meshes(Kind.Unlit));
        int layout = -1;
        foreach (var mesh in Meshes(Kind.Lit))
        {
            foreach (var vertex in mesh.Vertices)
            {
                var uv = vertex.UVs.Count > 0 ? vertex.UVs[0] : Vector3.Zero;
                var tangent = vertex.Tangents.Count > 0 ? vertex.Tangents[0] : new Vector4(1, 0, 0, 1);
                vertex.UVs.Clear();
                vertex.UVs.AddRange([uv, uv, uv]);
                vertex.Tangents.Clear();
                vertex.Tangents.AddRange([tangent, tangent]);
                vertex.Colors.Clear();
                vertex.Colors.Add(new FLVER.VertexColor(1f, 1f, 0f, 0f));
            }
            if (layout < 0)
            {
                layout = flver.BufferLayouts.Count;
                flver.BufferLayouts.Add(
                [
                    new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
                    new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 2),
                    new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0),
                    new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1), new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0),
                    new(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 1),
                ]);
            }
            mesh.VertexBuffers = [new FLVER2.VertexBuffer(layout)];
        }

        List<FLVER2.Mesh> Meshes(Kind kind) => [.. flver.Meshes.Where(mesh => veils.TryGetValue(mesh.MaterialIndex, out var look) && look.Kind == kind)];
    }

    /// <summary>
    /// Works out a veil's rim, and the maps it is drawn with, added to <paramref name="textures"/>: per texel, the two
    /// colours with which Elden Ring's mix comes nearest to DS3's over all angles.
    /// </summary>
    /// <param name="before">The character's textures as DS3 made them.</param>
    public static Look Maps(TPF textures, Look look, ChrMaterial material, IReadOnlyDictionary<string, TPF.Texture> before)
    {
        if (material.Albedo is not { } name || !before.TryGetValue(name, out var texture))
            return look;
        var (pixels, width, height) = Ds3Surface.Decode(texture.Bytes);
        // How much of the cloth has each value of the map, per channel.
        var weights = new float[3][];
        for (int c = 0; c < 3; c++)
            weights[c] = new float[256];
        foreach (var p in pixels)
        {
            float seen = p.a / 255f + 1e-6f;
            (weights[0][p.r], weights[1][p.g], weights[2][p.b]) = (weights[0][p.r] + seen, weights[1][p.g] + seen, weights[2][p.b] + seen);
        }
        look = look with { White = ChrMaps.White(textures, material.Character), Flat = ChrMaps.Flat(textures, material.Character) };
        if (look.Kind == Kind.Shadow)
            return look with { Rim = Darkness(look, Mean(weights)) };

        // Several veils may share a map and differ in their numbers.
        var stem = $"{(name.EndsWith("_a", StringComparison.OrdinalIgnoreCase) ? name[..^2] : name)}_veil";
        for (int number = 2; textures.Textures.Any(t => t.Name.Equals(stem + "_a", StringComparison.OrdinalIgnoreCase)); number++)
            stem = $"{stem[..(stem.LastIndexOf("_veil", StringComparison.Ordinal) + 5)]}{number}";
        var (rim, light, front, side) = look.Kind == Kind.Lit ? Mix(look, weights) : Sum(look, weights);
        Add("_a", 5, CompressionFormat.Bc3, 77, front, alpha: true);
        if (side is not null)
            Add("_edge_a", 0, CompressionFormat.Bc1, 71, side, alpha: false);
        return look with { Rim = rim, RimLight = light, Front = stem + "_a", Side = side is null ? null : stem + "_edge_a" };

        void Add(string ending, byte tpfFormat, CompressionFormat format, int dxgi, byte[][] values, bool alpha)
        {
            var drawn = new byte[pixels.Length * 4];
            for (int i = 0; i < pixels.Length; i++)
                (drawn[i * 4], drawn[i * 4 + 1], drawn[i * 4 + 2], drawn[i * 4 + 3]) =
                    (values[0][pixels[i].r], values[1][pixels[i].g], values[2][pixels[i].b], alpha ? pixels[i].a : byte.MaxValue);
            textures.Textures.Add(new TPF.Texture(stem + ending, tpfFormat, 0, WeaponTextures.Encode(drawn, width, height, format, dxgi), TPF.TPFPlatform.PC));
        }
    }

    /// <summary>Fills a copy of the veil's <see cref="Matbin"/>, and returns how many samplers name a texture.</summary>
    public static int Apply(MATBIN matbin, ChrMaterial material, Look look)
    {
        int named = 0;
        foreach (var sampler in matbin.Samplers)
        {
            var texture = look.Kind switch
            {
                Kind.Lit => sampler.Type[(Fabric.Length + Map.Length)..] switch
                {
                    "7_AlbedoMap" => look.Front, "2_AlbedoMap" => look.Side, "0_NormalMap" or "6_NormalMap" => material.Normal ?? look.Flat,
                    "1_AlbedoMap" or "3_MetallicMap" => look.White, _ => null,
                },
                Kind.Unlit => sampler.Type[(Crystal.Length + Map.Length)..] switch { "4_EmissiveMap" or "5_AlbedoMap" => look.Front, "7_NormalMap" => look.Flat, _ => look.White },
                _ => look.White,
            };
            sampler.Path = texture is null ? "" : $"{material.TextureFolder}{texture}.tif";
            sampler.Unk14 = texture is null ? Vector2.Zero : texture == look.White || texture == look.Flat ? Vector2.One : material.UvScale;
            named += texture is null ? 0 : 1;
        }
        // Unlit: as bright as in DS3 at the same share of its light as the skies and glow maps.
        float unlit = MapUnlitLight.Scale(null);
        foreach (var p in matbin.Params)
            p.Value = p.Name switch
            {
                "g_BlendMode" => material.BlendMode,
                "g_GX_bDisableDepthWrite" => material.NoDepth,
                "g_AlphaRef" => new[] { material.AlphaRef, material.AlphaSpread },
                "g_DiffuseMapColor" => new[] { 1f, 1f, 1f },
                "g_GlowScale" => new[] { 1f, 1f, 1f, 0f },
                // Like Elden Ring's own see-through cloth (C[c2100]_Fabric).
                "g_GX_bDisableShadowCasting" => true,
                _ when p.Name.StartsWith("group_", StringComparison.Ordinal) => new[] { material.UvScale.X, material.UvScale.Y },

                "GXFT_SATStaticSwitch" when look.Kind == Kind.Lit => 0,
                Fabric + "0_bool_0" => true,
                Fabric + "0_color_0" => new[] { 1f, 1f, 1f, 1f, 1 / TileBrightness },
                Fabric + "0_color_6" => new[] { 1f, 1f, 1f, 1f, 1f },
                Fabric + "0_float_23" => look.Rim.From,
                Fabric + "0_float_24" => look.Rim.Power,
                Fabric + "0_float_25" => look.Rim.Strength,
                // Limits of the rim's mask, which takes the gloss map too; what is added to that and to the metal map:
                // DS3's veils reflect next to nothing. And the second normal map's strength.
                Fabric + "0_float_20" or Fabric + "0_float_21" => 1f,
                Fabric + "0_float_0" or Fabric + "0_float_2" => -1f,
                Fabric + "0_float_10" => 0f,

                // The glow map and the rim; the surface itself black (metal of no colour mirrors nothing) and not clear.
                Crystal + "0_color_3" => new[] { unlit, unlit, unlit, 1f, 1f },
                Crystal + "0_color_2" => new[] { look.RimLight.X * unlit, look.RimLight.Y * unlit, look.RimLight.Z * unlit, 1f, 1f },
                Crystal + "0_float_5" => look.Rim.From,
                Crystal + "0_float_8" => look.Rim.Power,
                Crystal + "0_color_5" => new[] { 0f, 0f, 0f, 1f, 0f },
                Crystal + "0_float_3" => 1f,
                Crystal + "0_float_4" => -1f,
                Crystal + "0_float_0" or Crystal + "0_float_6" or Crystal + "0_float_7" or Crystal + "0_float_19" or Crystal + "0_float_20" => 0f,

                // Black, the alpha 0.5 + 0.5 * lerp(float_4, float_3, rim) without the glow map, the pattern and the noises.
                Ghost + "0_bool_3" or Ghost + "0_bool_4" => false,
                Ghost + "0_color_1" => new[] { 0f, 0f, 0f, 1f, 0f },
                Ghost + "0_float_1" => look.Rim.Power,
                Ghost + "0_float_2" => look.Rim.From,
                Ghost + "0_float_3" or Ghost + "0_float_22" => 1 - 2 * look.Rim.Strength,
                Ghost + "0_float_4" => 1f,
                Ghost + "0_float_17" or Ghost + "0_float_18" or Ghost + "0_float_20" => 0f,
                _ => p.Value,
            };
        return named;
    }

    private static Vector3 Mean(float[][] weights)
    {
        float Of(float[] channel) => channel.Select((w, v) => w * Ds3Surface.ToLinear(v / 255f)).Sum() / MathF.Max(1e-6f, channel.Sum());
        return new(Of(weights[0]), Of(weights[1]), Of(weights[2]));
    }

    // DS3's colour of one channel at all angles.
    private static float[] Seen(Look look, int channel, float value) => [.. Facings.Select(f => look.Colour(new Vector3(value), f)[channel])];

    // The rims a fit is looked for among, each at most 1.
    private static IEnumerable<Rim> Rims()
    {
        for (int from = -19; from <= 16; from++)
            foreach (float power in new[] { 0.25f, 0.35f, 0.5f, 0.7f, 1, 1.4f, 2, 2.8f, 4, 5.6f, 8 })
                yield return new Rim(from / 20f, power, 1 / MathF.Pow(1 + MathF.Min(0, from / 20f), power));
    }

    // A sixteenth of a channel's values, by their weight and mean.
    private static List<(int Channel, float Value, float Weight)> Steps(float[][] weights) =>
        [.. weights.SelectMany((of, c) => Enumerable.Range(0, 16).Select(s => (Channel: c, From: s * 16, Weight: of.AsSpan(s * 16, 16).ToArray().Sum())).Where(s => s.Weight > 0)
            .Select(s => (s.Channel, Enumerable.Range(s.From, 16).Sum(v => of[v] * Ds3Surface.ToLinear(v / 255f)) / s.Weight, s.Weight)))];

    /// <summary>The rim and the two colours, by the map's value, whose lit mix comes nearest to DS3's.</summary>
    private static (Rim Rim, Vector3 Light, byte[][] Front, byte[][]? Side) Mix(Look look, float[][] weights)
    {
        var steps = Steps(weights).Select(s => (s.Weight, Seen: Seen(look, s.Channel, s.Value))).ToList();
        var rim = Rims().MinBy(r =>
        {
            var at = Facings.Select(r.At).ToArray();
            return steps.Sum(s => s.Weight * Ends(s.Seen, at).Off);
        });
        var shares = Facings.Select(rim.At).ToArray();
        byte[][] front = [new byte[256], new byte[256], new byte[256]], side = [new byte[256], new byte[256], new byte[256]];
        for (int c = 0; c < 3; c++)
            for (int v = 0; v < 256; v++)
            {
                var (from, to, _) = Ends(Seen(look, c, Ds3Surface.ToLinear(v / 255f)), shares);
                (front[c][v], side[c][v]) = (Ds3Surface.ToByte(Ds3Surface.ToSrgb(from)), Ds3Surface.ToByte(Ds3Surface.ToSrgb(to)));
            }
        return (rim, Vector3.Zero, front, side);
    }

    // The two ends, 0 to 1, whose mix by these shares is nearest to these values, and the sum of the squares it is off by.
    private static (float From, float To, float Off) Ends(float[] seen, float[] shares)
    {
        float aa = 0, ab = 0, bb = 0, ay = 0, by = 0;
        for (int i = 0; i < seen.Length; i++)
        {
            float a = 1 - shares[i], b = shares[i];
            (aa, ab, bb, ay, by) = (aa + a * a, ab + a * b, bb + b * b, ay + a * seen[i], by + b * seen[i]);
        }
        float det = aa * bb - ab * ab;
        var ends = new List<(float From, float To)>();
        if (det > 1e-6f)
            ends.Add(((ay * bb - by * ab) / det, (by * aa - ay * ab) / det));
        if (ends.Count == 0 || ends[0].From is < 0 or > 1 || ends[0].To is < 0 or > 1)
        {
            // One of them is at a limit: the other follows from it.
            ends.Clear();
            foreach (float limit in new[] { 0f, 1f })
                ends.AddRange([(limit, Math.Clamp((by - limit * ab) / MathF.Max(bb, 1e-6f), 0, 1)), (Math.Clamp((ay - limit * ab) / MathF.Max(aa, 1e-6f), 0, 1), limit)]);
        }
        return ends.Select(e => (e.From, e.To, Off: seen.Select((s, i) => s - e.From * (1 - shares[i]) - e.To * shares[i]).Sum(d => d * d))).MinBy(e => e.Off);
    }

    /// <summary>The rim, its light and the glow map's colour, by the map's value, whose sum comes nearest to DS3's unlit veil.</summary>
    private static (Rim Rim, Vector3 Light, byte[][] Front, byte[][]? Side) Sum(Look look, float[][] weights)
    {
        var steps = Steps(weights).Select(s => (s.Channel, s.Weight, Seen: Seen(look, s.Channel, s.Value))).ToList();
        var (rim, light, _) = Rims().Select(r =>
        {
            var at = Facings.Select(r.At).ToArray();
            var lights = Enumerable.Range(0, 3).Select(c => Light(at, c)).ToArray();
            return (Rim: r, Light: new Vector3(lights[0], lights[1], lights[2]), Off: steps.Sum(s => s.Weight * Glow(s.Seen, at, lights[s.Channel]).Off));
        }).MinBy(r => r.Off);
        var shares = Facings.Select(rim.At).ToArray();
        byte[][] front = [new byte[256], new byte[256], new byte[256]];
        for (int c = 0; c < 3; c++)
            for (int v = 0; v < 256; v++)
                front[c][v] = Ds3Surface.ToByte(Ds3Surface.ToSrgb(Glow(Seen(look, c, Ds3Surface.ToLinear(v / 255f)), shares, light[c]).Glow));
        return (rim with { Strength = 1 }, light * rim.Strength, front, null);

        // One light for the whole veil: found in turns with what each value glows by itself.
        float Light(float[] at, int channel)
        {
            float best = 0;
            for (int turn = 0; turn < 8; turn++)
            {
                float over = 0, under = 1e-6f;
                foreach (var s in steps.Where(s => s.Channel == channel))
                {
                    float glow = Glow(s.Seen, at, best).Glow;
                    for (int i = 0; i < at.Length; i++)
                        (over, under) = (over + s.Weight * at[i] * (s.Seen[i] - glow), under + s.Weight * at[i] * at[i]);
                }
                best = MathF.Max(0, over / under);
            }
            return best;
        }

        static (float Glow, float Off) Glow(float[] seen, float[] at, float light)
        {
            float glow = Math.Clamp(seen.Select((s, i) => s - light * at[i]).Average(), 0, 1);
            return (glow, seen.Select((s, i) => s - glow - light * at[i]).Sum(d => d * d));
        }
    }

    /// <summary>The rim by which a black cloth's alpha falls off so that it darkens what is behind it as DS3's colour does.</summary>
    private static Rim Darkness(Look look, Vector3 map)
    {
        var through = Facings.Select(f => Vector3.Dot(look.Colour(map, f), new Vector3(0.2126f, 0.7152f, 0.0722f))).ToArray();
        return Rims().SelectMany(r => Enumerable.Range(1, 24).Select(k => r with { Strength = r.Strength * k / 4 }))
            .MinBy(r => Facings.Select((f, i) => MathF.Min(1, r.At(f)) - through[i]).Sum(d => d * d));
    }
}
