using System.Numerics;
using BCnEncoder.Shared;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The embers that crawl over DS3's Lords of Cinder: thin orange cracks at the edges of the Soul of Cinder (always), of the
/// Abyss Watchers, Yhorm, Aldrich and Friede (in their later phases). Up to 1.0.111x the port left them out.
/// <para>What DS3 draws (C_ARSN_cinder.spx and C_ARSN_cinder_em.spx, read from their compiled shaders 2026-12-24), added to
/// a material's own look: <c>ramp(noise + 0.03 * time) * 2 * amount * max(0, 1 - (saturate(N.V) + 0.6)^2) * (1 - the
/// reflectance map's brightness)</c>. The ramp (SYSTEX_DummyBurn_em) is black but for one narrow orange band, so the noise
/// (SYSTEX_DummyBurn_m) shows as one of its contour lines, which wanders through it in 33 seconds. Every number is the same
/// in all of DS3's ember materials. The amount is value 287 of the model's GXMD item (1 on the Soul of Cinder, 0 on the
/// others), and a SpEffect's CinderIntensityScale takes its place while it lasts.</para>
/// <para>Elden Ring has no such shader for a solid body, but C[c2200]_Body.spx, the Elden Beast's wings, draws the
/// same product: <c>a drifting map * a still map * color_1 * 4.55 * float_11</c>, with an alpha of <c>(float_2 - float_1) *
/// (1 - saturate(N.V - float_3))^float_4 + float_1</c>. So every ember mesh gets a see-through copy of itself, a
/// millimetre above it, that draws the embers and nothing else. Its alpha is next to nothing and its colour as many times
/// brighter (<see cref="Thin"/>), so it only adds light. float_11 carries the label "c2200_RuneEmissive_Int"
/// (MaterialExParam <see cref="LiveParam"/>), so a SpEffect can light the embers as DS3's do (<see cref="VfxPort"/>,
/// <see cref="Ds3Glow"/> has how).</para>
/// <para>Two things differ from DS3: the lines drift over the body instead of opening and closing, as fast as DS3's move on
/// average, and their brightness follows the body's own shape: what each dent of its normal map adds or takes is spread
/// evenly (<see cref="Edge"/>).</para>
/// </summary>
public static class ChrEmber
{
    /// <summary>A material's embers: the glowing lines, the map of where they show, and DS3's own amount.</summary>
    public sealed record Look(string Cracks, string Cover, float Amount)
    {
        /// <summary>The white texture for the shader's maps DS3 has nothing for.</summary>
        public string? White { get; init; }
    }

    /// <summary>The vanilla material the copies are made from.</summary>
    public const string Matbin = "C[c2200]_AlphaWing";

    /// <summary>The MaterialExParam row whose label is on the embers' amount.</summary>
    public const int LiveParam = 1050;

    // The amount's ID in a DS3 model's GXMD item.
    private const int AmountId = 287;

    private const string Prefix = "C_c2200__Body_snp_";
    private const string Noise = Prefix + "Texture2D_1_AlphaNoise", Still = Prefix + "Texture2D_4_EmissiveMap", Drifting = Prefix + "Texture2D_9__Emissive__Noise";
    private static readonly string[] Slots =
    [
        Noise, Prefix + "Texture2D_3__DistortionDepth", Still, Prefix + "Texture2D_5_AlphaWing", Drifting,
        Prefix + "Texture2D_2_AlbedoMap_0", Prefix + "Texture2D_0_MetallicMap_0", Prefix + "Texture2D_7_NormalMap_4",
    ];

    // DS3's edge, 1 - (N.V + 0.6)^2 down to 0 at N.V = 0.4, uses the normal map; the wings' alpha uses the vertex normal. On
    // these rough bodies that is a wide difference: seen from the front (N.V = 0.5) the bare shape glows 0, the dents of
    // the Soul of Cinder, Yhorm and Friede 0.09 to 0.12 on average. So this is that average over their meshes and all
    // directions, as the shader's curve: 0.482 * (0.975 * (1 - saturate(N.V - 0.1))^3.4 + 0.025), 0.01 off on average.
    private const float Start = 0.1f, Power = 3.4f, Low = 0.025f, Height = 0.482f;
    private const float Strength = 2f, ShaderGlow = 4.55f;
    // The copy's alpha at the very edge: what is behind the brightest line loses a 32nd of its own light.
    private const float Thin = 1 / 32f;
    // The noise's contour lines cross this share of its width in a second: 0.03 over its median slope of 4.
    private const float Drift = 0.0075f;
    // The row of the ramp every one of these bodies draws with: they carry no vertex colour, which stands for 0.9.
    private const float RampRow = 0.9f;
    private const float Above = 0.001f;

    private static FLVER2.Texture? Slot(FLVER2.Material material, string ending) =>
        material.Textures.FirstOrDefault(t => t.Path.Length > 0 && t.ParamName.EndsWith(ending, StringComparison.Ordinal));

    /// <summary>A DS3 material's own amount of embers, or null for one without them.</summary>
    public static float? Amount(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists) =>
        Slot(material, "_EmissiveMap_0") is not null && Slot(material, "_BlendMask") is not null
        && ChrFlow.Values(gxLists, material.GXIndex).TryGetValue(AmountId, out var amount) ? amount : null;

    /// <summary>
    /// Draws the maps of every ember material of <paramref name="flver"/> into <paramref name="made"/>: the lines, one for
    /// all of a character's materials, and for each material where they show. Returns how many materials have them.
    /// </summary>
    /// <param name="shared">DS3's textures of these paths from outside the character (the ramp and the noise).</param>
    /// <param name="texture">A texture of the character by its DS3 name, or null.</param>
    public static int Bake(FLVER2 flver, IReadOnlyDictionary<string, ChrBlend.Ds3Draw> ds3Mtds, Func<IEnumerable<string>, IEnumerable<TPF.Texture>> shared,
        Func<string, TPF.Texture?> texture, List<TPF.Texture> made)
    {
        var embers = flver.Materials.Where(m => Amount(m, flver.GXLists) is not null).ToList();
        int count = 0;
        foreach (var group in embers.GroupBy(m => (Ramp: Slot(m, "_EmissiveMap_0")!.Path, Noise: Slot(m, "_BlendMask")!.Path)))
        {
            var maps = shared([group.Key.Ramp, group.Key.Noise]).ToList();
            TPF.Texture? Named(string path) => maps.FirstOrDefault(t => t.Name.Equals(ChrSharedTextures.NameOf(path), StringComparison.OrdinalIgnoreCase));
            // The mantle of the Soul of Cinder names a ramp no DS3 file has, at an amount of 0.
            if (Named(group.Key.Ramp) is not { } ramp || Named(group.Key.Noise) is not { } noise)
                continue;
            if (!made.Any(t => t.Name == CracksName))
                made.Add(Cracks(ramp.Bytes, noise.Bytes));
            foreach (var m in group)
            {
                if (CoverName(m) is not { } name)
                    continue;
                count++;
                if (made.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    continue;
                TPF.Texture? Own(string ending) => Slot(m, ending) is { } slot ? texture(ChrSharedTextures.NameOf(slot.Path)) : null;
                bool cut = ds3Mtds.TryGetValue(ChrBlend.Key(m.MTD), out var draw) ? draw.AlphaTested : ChrModel.IsAlphaTested(m.MTD);
                made.Add(Cover(name, Own("_ReflectanceMap_0")?.Bytes, cut ? Own("_AlbedoMap_0")?.Bytes : null, draw.Cut.Ref));
            }
        }
        return count;
    }

    private const string CracksName = "ember_cracks_em";

    // Where a material's embers show depends on its colour map's cut and its reflectance map.
    private static string? CoverName(FLVER2.Material material) =>
        Slot(material, "_AlbedoMap_0") is { } colour && ChrSharedTextures.NameOf(colour.Path) is var name
            ? (name.EndsWith("_a", StringComparison.OrdinalIgnoreCase) ? name[..^2] : name) + "_ember_em" : null;

    /// <summary>
    /// The lines as one picture: the noise through the ramp, at the moment of DS3's cycle whose light is nearest to the
    /// cycle's mean.
    /// </summary>
    internal static TPF.Texture Cracks(byte[] rampDds, byte[] noiseDds)
    {
        var (ramp, width, height) = WeaponTextures.Decode(rampDds);
        var (noise, w, h) = WeaponTextures.Decode(noiseDds);
        int row = (int)(RampRow * height) * width;
        // How often each of the noise's 256 values occurs, for the light of a moment without drawing it.
        var often = new int[256];
        foreach (var texel in noise)
            often[texel.r]++;
        int At(int value, int phase) => row + (int)(value / 255f * width + phase * width / 32f) % width;
        var light = Enumerable.Range(0, 32).Select(phase => Enumerable.Range(0, 256).Sum(v => (double)often[v] * ramp[At(v, phase)].r)).ToArray();
        double mean = light.Average();
        int moment = Enumerable.Range(0, 32).MinBy(phase => Math.Abs(light[phase] - mean));
        var pixels = new byte[w * h * 4];
        for (int i = 0; i < noise.Length; i++)
        {
            var c = ramp[At(noise[i].r, moment)];
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = (c.r, c.g, c.b, 255);
        }
        return new TPF.Texture(CracksName, 0, 0, WeaponTextures.Encode(pixels, w, h, CompressionFormat.Bc1, 71), TPF.TPFPlatform.PC);
    }

    /// <summary>Where a material's embers show: 1 less the brightness of its reflectance, and nothing where its colour map is cut out.</summary>
    internal static TPF.Texture Cover(string name, byte[]? reflectanceDds, byte[]? cutDds, int cutAt)
    {
        static (ColorRgba32[] Pixels, int Width, int Height)? Small(byte[]? dds, int largest)
        {
            if (dds is null)
                return null;
            int drop = 0;
            for (int width = BitConverter.ToInt32(dds, 16); width >> drop > largest; drop++) { }
            return WeaponTextures.Decode(ChrModel.DropMips(dds, drop));
        }
        var shine = Small(reflectanceDds, 256);
        var cut = Small(cutDds, 1024);
        var (w, h) = (Math.Max(4, Math.Max(shine?.Width ?? 4, cut?.Width ?? 4)), Math.Max(4, Math.Max(shine?.Height ?? 4, cut?.Height ?? 4)));
        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                ColorRgba32 At((ColorRgba32[] Pixels, int Width, int Height) map) => map.Pixels[y * map.Height / h * map.Width + x * map.Width / w];
                float cover = shine is { } s && At(s) is var r ? 1 - Math.Min(1, (0.29891f * r.r + 0.58661f * r.g + 0.11448f * r.b) / 255) : 1;
                if (cut is { } c && At(c).a < cutAt)
                    cover = 0;
                int i = (y * w + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = Ds3Surface.ToByte(cover);
                pixels[i + 3] = 255;
            }
        return new TPF.Texture(name, 0, 0, WeaponTextures.Encode(pixels, w, h, CompressionFormat.Bc1, 71), TPF.TPFPlatform.PC);
    }

    /// <summary>A DS3 material's embers, or null without them. Read before its GX list and textures are replaced.</summary>
    /// <param name="held">Whether the character has a texture of that new name (<see cref="Bake"/> made it).</param>
    public static Look? Of(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, Func<string, string> rename, Func<string, bool> held) =>
        Amount(material, gxLists) is { } amount && CoverName(material) is { } cover && rename(cover) is var where && held(where) && rename(CracksName) is var cracks && held(cracks)
            ? new Look(cracks, where, amount) : null;

    /// <summary>
    /// Adds the copies: for each ember material (by index) one of its own named after it, so that a body part that is hidden
    /// hides its embers, and for each mesh with it a copy just above, with the vertices the wings' shader reads.
    /// </summary>
    /// <param name="embers">The new material (its name in the material files) of each ember material.</param>
    public static int Shells(FLVER2 flver, IReadOnlyDictionary<int, string> embers)
    {
        if (embers.Count == 0)
            return 0;
        int layout = flver.BufferLayouts.Count;
        flver.BufferLayouts.Add(
        [
            new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
            new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 2),
        ]);
        var copies = new List<FLVER2.Mesh>();
        foreach (var (index, name) in embers.OrderBy(e => e.Key))
        {
            var own = flver.Materials[index];
            int material = flver.Materials.Count;
            flver.Materials.Add(new FLVER2.Material
            {
                Name = own.Name + "_ember", MTD = $@"N:\GR\data\Material\mtd\Chr\matxml\{name}.matxml", GXIndex = 0,
                Textures = [.. Slots.Select(slot => new FLVER2.Texture(slot, "", Vector2.One, 0, 0, 0, 0, 0))],
            });
            foreach (var mesh in flver.Meshes.Where(mesh => mesh.MaterialIndex == index))
                copies.Add(new FLVER2.Mesh
                {
                    MaterialIndex = material, NodeIndex = mesh.NodeIndex, UseBoneWeights = mesh.UseBoneWeights, BoneIndices = [.. mesh.BoneIndices], BoundingBox = mesh.BoundingBox,
                    FaceSets = [.. mesh.FaceSets.Select(f => new FLVER2.FaceSet(f.Flags, f.TriangleStrip, f.CullBackfaces, f.Unk06, [.. f.Indices]))],
                    VertexBuffers = [new FLVER2.VertexBuffer(layout)], Vertices = [.. mesh.Vertices.Select(Copy)],
                });
        }
        flver.Meshes.AddRange(copies);
        return copies.Count;
    }

    private static FLVER.Vertex Copy(FLVER.Vertex own)
    {
        var vertex = new FLVER.Vertex(own);
        if (vertex.Normals.Count > 0)
            vertex.Positions[0] += vertex.Normals[0] * Above;
        var uv = own.UVs.Count > 0 ? own.UVs[0] : Vector3.Zero;
        // The second UV set is the glow maps'; then the glow's tint, the alpha, and a share of the colour map this draws black.
        (vertex.UVs, vertex.Tangents, vertex.Colors) = ([uv, uv, Vector3.One, Vector3.One, Vector3.UnitX, Vector3.Zero],
            [own.Tangents.Count > 0 ? own.Tangents[0] : new Vector4(1, 0, 0, 1)], [new FLVER.VertexColor(1f, 1f, 0f, 0f)]);
        return vertex;
    }

    /// <summary>Fills a copy of <see cref="Matbin"/> with a material's embers, and returns how many samplers name a texture.</summary>
    public static int Apply(MATBIN matbin, ChrMaterial material, Look look)
    {
        foreach (var sampler in matbin.Samplers)
        {
            var texture = sampler.Type switch { Drifting => look.Cracks, Still => look.Cover, _ => look.White };
            sampler.Path = texture is null ? "" : $"{material.TextureFolder}{texture}.tif";
            sampler.Unk14 = Vector2.One;
        }
        foreach (var p in matbin.Params)
            p.Value = p.Name switch
            {
                "g_BlendMode" => 2,
                "g_AlphaRef" => new[] { 0, 0 },
                "g_GX_bDisableDepthWrite" or "g_GX_bDisableShadowCasting" => true,
                // Every ember material of DS3's blooms in full.
                "g_GlowScale" => new[] { 1f, 1f, 1f, 1f },
                // The alpha by viewing angle, not the wings' picture.
                Prefix + "0_bool_0" => false,
                // The colour map's light, lit and unlit: none.
                Prefix + "0_color_0" => new[] { 0f, 0f, 0f, 1f, 1f },
                Prefix + "0_float_14" => 0f,
                Prefix + "0_color_1" => new[] { 1f, 1f, 1f, 1f, Strength * Height * MapUnlitLight.Scale(null) / ShaderGlow / Thin },
                Prefix + "0_float_11" => look.Amount,
                Prefix + "0_float_1" => Low * Thin,
                Prefix + "0_float_2" => Thin,
                Prefix + "0_float_3" => Start,
                Prefix + "0_float_4" => Power,
                // The wings' second edge: 1 everywhere.
                Prefix + "0_float_20" or Prefix + "0_float_21" or Prefix + "0_float_22" => 1f,
                Prefix + "0_float_23" => 0f,
                Prefix + "0_float2_1" or Prefix + "0_float2_2" or Prefix + "0_float2_3" => new[] { 0f, 0f },
                Prefix + "0_float2_5" => new[] { 0f, Drift },
                _ when p.Name.EndsWith("CommonUV-UVParam", StringComparison.Ordinal) => new[] { 1f, 1f },
                _ => p.Value,
            };
        return 2;
    }

    /// <summary>The embers' strength where the body's own shape faces the camera by <paramref name="facing"/> (N.V), at the shader's numbers above.</summary>
    internal static float Edge(float facing) => ((1 - Low) * MathF.Pow(1 - Math.Clamp(facing - Start, 0, 1), Power) + Low) * Height;
}
