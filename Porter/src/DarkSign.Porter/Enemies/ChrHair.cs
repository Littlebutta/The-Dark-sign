using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's hair, eyebrows and beards of people (parts/hr_a_NNNN, fg_a_2NNN, fg_a_3NNN) on Elden Ring's hair material.
/// <para>What DS3 draws (SAT_HairIbl2.spx, behind every P[ChrCustom_Hair] MTD, read from its compiled shaders
/// 2026-12-24): <c>colour = strand texture * c * c</c>, c being the person's hair colour from FaceParam, and the
/// strand texture's alpha cuts the cards out. Every strand texture is nearly one grey (74 to 88 of 255, at most 132).</para>
/// <para>What Elden Ring draws (P[ChrCustomize][Hair] and [FaceHair], the same formula in both):
/// <c>colour = clamp(z + 1 - rootBlack) * c</c> with z the blue of a mask map and rootBlack from FaceParam, cut out by the
/// normal map's alpha. So the strand texture goes into the mask map's blue, its alpha into the normal map's, and a
/// person's row has rootBlack at 1 (<see cref="ErColour"/> gives its colour).</para>
/// <para>The parts' meshes and their vertex order stay as they are: the eyebrows' and beards' face shape files (.egm, .tri,
/// .flver2tri, the same format in both games) move the vertices by number.</para>
/// </summary>
public static class ChrHair
{
    /// <summary>The colour and normal map of a DS3 hair material, and whether it is blended (its hairline) or cut out.</summary>
    /// <param name="Mask">The mask map's new name.</param>
    /// <param name="Normal">The normal map's new name, the cut-out in its alpha.</param>
    public sealed record Look(string Mask, string Normal, bool Blended, int AlphaRef, int AlphaSpread);

    /// <summary>
    /// How much brighter than DS3's strand texture the mask map is: a map this dark has few steps left. The colour is
    /// divided by it. The brightest texel of any DS3 strand texture, 132 of 255 (0.23 of white), still fits.
    /// </summary>
    public const float Brighter = 4;

    // The mask map's red shades hair the darker the lower it is, which DS3's does not; its green is read by no shader.
    private const float Unshaded = 1;

    private const string DiffuseSlot = "_AlbedoMap_0", NormalSlot = "_NormalMap_0";

    /// <summary>Elden Ring's row value (0 to 1) of a colour channel for DS3's value c, before its own range is applied: its colours are gamma 2.2.</summary>
    public static float ErColour(float ds3) => MathF.Pow(ds3 * ds3 / Brighter, 1 / 2.2f);

    /// <summary>
    /// Turns a DS3 hair part's model into Elden Ring's, in place, and returns its materials. <paramref name="template"/> is an
    /// Elden Ring part of the same kind: it gives the header, the GX lists, and the materials to copy, the one it blends
    /// and the one it cuts out (the same one where it has only one kind).
    /// </summary>
    /// <param name="tag">The new part's name, "HR_A_0200".</param>
    /// <param name="textures">The DS3 part's textures; the new maps take their place.</param>
    /// <param name="mask">The mask number a mesh is shown and hidden by, from DS3's.</param>
    public static List<ChrMaterial> Convert(FLVER2 flver, FLVER2 template, string tag, TPF textures, IReadOnlyDictionary<string, ChrBlend.Ds3Draw> ds3Mtds,
        IReadOnlyDictionary<string, int> erBlendModes, Func<int, int> mask, IReadOnlySet<int>? cloth = null)
    {
        var clothMaterials = (cloth ?? new HashSet<int>()).Select(mesh => flver.Meshes[mesh].MaterialIndex).ToHashSet();
        if (flver.Meshes.Count == 0 || flver.Materials.Count == 0)
            throw new InvalidDataException("the DS3 part has nothing to draw");
        var (min, max) = (flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax);
        flver.Header = template.Header;
        (flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax) = (min, max);
        ChrPort.GlobalBoneIndices(flver);
        ChrModel.SetNodeFlags(flver);
        foreach (var mesh in flver.Meshes)
            Maps.MapModelPort.SetBoundingBox(mesh, flver.Header.Version);
        flver.Skeletons = new FLVER2.SkeletonSet { BaseSkeleton = ChrModel.SkeletonFromNodes(flver), AllSkeletons = ChrModel.SkeletonFromNodes(flver) };
        flver.GXLists = [.. template.GXLists];

        FLVER2.Material Source(bool blended) => template.Materials.FirstOrDefault(m => erBlendModes.TryGetValue(ModelPort.MatbinName(m.MTD), out var mode) && mode > 0 == blended && !IsCloth(m.MTD))
            ?? template.Materials.First(m => erBlendModes.ContainsKey(ModelPort.MatbinName(m.MTD)));
        var held = textures.Textures.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var maps = new Dictionary<(string, string), (string Mask, string Normal)>();
        var made = new List<TPF.Texture>();
        var materials = new List<ChrMaterial>();
        var names = new Dictionary<(Look, bool), string>();
        foreach (var (m, index) in flver.Materials.Select((m, index) => (m, index)))
        {
            string Map(string ending) => m.Textures.FirstOrDefault(t => t.ParamName.EndsWith(ending, StringComparison.Ordinal) && t.Path.Length > 0) is { } slot
                && ChrSharedTextures.NameOf(slot.Path) is var name && held.ContainsKey(name) ? name : throw new InvalidDataException($"no {ending[1..]} for {m.MTD}");
            var (colour, normal) = (Map(DiffuseSlot), Map(NormalSlot));
            if (!maps.TryGetValue((colour, normal), out var map))
            {
                map = ($"{tag}_{maps.Count}_3m", $"{tag}_{maps.Count}_n");
                maps[(colour, normal)] = map;
                var (maskDds, normalDds) = Split(held[colour].Bytes, held[normal].Bytes);
                made.Add(new TPF.Texture(map.Mask, NormalFormat, 0, maskDds, TPF.TPFPlatform.PC));
                made.Add(new TPF.Texture(map.Normal, NormalFormat, 0, normalDds, TPF.TPFPlatform.PC));
            }
            var draw = ds3Mtds.GetValueOrDefault(ChrBlend.Key(m.MTD), new(0, 0, true));
            var (cut, spread) = draw.Blended ? (Math.Max(1, draw.AlphaRef), 0) : draw.Cut;
            var look = new Look(map.Mask, map.Normal, draw.Blended, cut, spread);
            var source = Source(draw.Blended);
            var sourceMatbin = ModelPort.MatbinName(source.MTD);
            bool moving = clothMaterials.Contains(index);
            if (!names.TryGetValue((look, moving), out var name))
            {
                names[(look, moving)] = name = $"P[{tag}]_ds3_{names.Count}";
                materials.Add(new ChrMaterial(sourceMatbin, name, null, map.Normal, null) { Plain = true, Hair = look, Cloth = moving, TextureFolder = $@"N:\GR\data\Model\parts\{tag}\tex\" });
            }
            m.Name = MaskName(m.Name, mask);
            m.MTD = source.MTD.Replace(sourceMatbin, name, StringComparison.OrdinalIgnoreCase);
            m.GXIndex = source.GXIndex;
            m.Textures = [.. source.Textures.Select(t => new FLVER2.Texture(t.ParamName, "", t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C))];
        }
        Vertices(flver);
        ClothPort.ThreeBuffers(flver, cloth ?? new HashSet<int>());
        FlverMaterialNumbers.Apply(flver);
        textures.Textures = made;
        return materials;
    }

    /// <summary>"#66#_cloth" with another number: the mesh is shown and hidden by it.</summary>
    public static string MaskName(string name, Func<int, int> mask) =>
        ChrModel.MaskPrefix(name) is { Length: > 0 } prefix && int.TryParse(prefix.Trim('#'), out var number) ? $"#{mask(number):D2}#{name[prefix.Length..]}" : name;

    // BC7 without a colour space: both maps hold numbers, not colours.
    private const int NumbersBc7 = 98;
    private const byte NormalFormat = 107;

    /// <summary>
    /// The two maps Elden Ring's shader reads, from DS3's strand colour and normal map, at the colour's size (DS3's normal
    /// maps are half its size and the cut-out needs all of it), each smaller level from DS3's own.
    /// </summary>
    public static (byte[] Mask, byte[] Normal) Split(byte[] colour, byte[] normal)
    {
        var shapes = Ds3Surface.Levels(normal).ToList();
        var levels = Ds3Surface.Levels(colour).Select(level =>
        {
            var (strand, width, height) = level;
            // The smallest level of the normal map that is no smaller than this one, or its largest.
            var (shape, w, h) = shapes.FindLast(s => s.Width >= width) is { Width: > 0 } near ? near : shapes[0];
            var mask = new byte[width * height * 4];
            var cut = new byte[width * height * 4];
            Parallel.For(0, height, Parallelism.Options, y =>
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    var c = strand[y * width + x];
                    float z = 0.299f * Ds3Surface.ToLinear(c.r / 255f) + 0.587f * Ds3Surface.ToLinear(c.g / 255f) + 0.114f * Ds3Surface.ToLinear(c.b / 255f);
                    (mask[i], mask[i + 1], mask[i + 2], mask[i + 3]) = (Ds3Surface.ToByte(Unshaded), 128, Ds3Surface.ToByte(z * Brighter), 255);
                    var n = Sample(shape, w, h, (x + 0.5f) / width, (y + 0.5f) / height);
                    (cut[i], cut[i + 1], cut[i + 2], cut[i + 3]) = (Ds3Surface.ToByte(n.X), Ds3Surface.ToByte(n.Y), Ds3Surface.ToByte(n.Z), c.a);
                }
            });
            return (Mask: (mask, width, height), Cut: (cut, width, height));
        }).ToList();
        return (WeaponTextures.Encode(levels.Select(l => l.Mask).ToList(), CompressionFormat.Bc7, NumbersBc7), WeaponTextures.Encode(levels.Select(l => l.Cut).ToList(), CompressionFormat.Bc7, NumbersBc7));
    }

    // The value at a place of a map, between its four nearest texels.
    private static Vector3 Sample(ColorRgba32[] map, int width, int height, float u, float v)
    {
        float x = u * width - 0.5f, y = v * height - 0.5f;
        int left = (int)MathF.Floor(x), top = (int)MathF.Floor(y);
        Vector3 Texel(int tx, int ty) => map[(ty + height) % height * width + (tx + width) % width] is var c ? new Vector3(c.r, c.g, c.b) / 255 : default;
        return Vector3.Lerp(Vector3.Lerp(Texel(left, top), Texel(left + 1, top), x - left), Vector3.Lerp(Texel(left, top + 1), Texel(left + 1, top + 1), x - left), y - top);
    }

    /// <summary>
    /// The vertices Elden Ring's hair shader reads: DS3's, with a white vertex colour, which the shader multiplies the
    /// strands' brightness, cut and shade by. A part whose face shape moves (eyebrows, beards) keeps its positions in a
    /// buffer of their own, as Elden Ring's do.
    /// </summary>
    private static void Vertices(FLVER2 flver)
    {
        bool shaped = flver.Meshes.Any(mesh => mesh.VertexBuffers.Count > 1 && flver.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex] is [{ Semantic: FLVER.LayoutSemantic.Position }]);
        foreach (var vertex in flver.Meshes.SelectMany(mesh => mesh.Vertices))
        {
            vertex.Colors.Clear();
            vertex.Colors.Add(new FLVER.VertexColor(1f, 1f, 1f, 1f));
            if (vertex.Tangents.Count == 0)
                vertex.Tangents.Add(new Vector4(1, 0, 0, 1));
            while (vertex.UVs.Count < 4)
                vertex.UVs.Add(vertex.UVs.Count > 0 ? vertex.UVs[0] : Vector3.Zero);
        }
        var position = new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0);
        FLVER.LayoutMember[] rest =
        [
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
            new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1),
        ];
        flver.BufferLayouts = shaped ? [[position], [.. rest]] : [[position, .. rest]];
        foreach (var mesh in flver.Meshes)
            mesh.VertexBuffers = shaped ? [new FLVER2.VertexBuffer(0), new FLVER2.VertexBuffer(1)] : [new FLVER2.VertexBuffer(0)];
    }

    /// <summary>Fills a copy of an Elden Ring hair material with a DS3 one's maps and cut, and returns how many samplers name a DS3 texture.</summary>
    public static int Apply(MATBIN matbin, ChrMaterial material, Look look)
    {
        int named = 0;
        foreach (var sampler in matbin.Samplers)
        {
            // The third map is a shadow painted for one Elden Ring hair; its beards and eyebrows leave it empty.
            var texture = sampler.Type.EndsWith("_NormalMap", StringComparison.Ordinal) ? look.Normal : sampler.Type.EndsWith("_Mask3Map", StringComparison.Ordinal) ? look.Mask : null;
            sampler.Path = texture is null ? "" : $"{material.TextureFolder}{texture}.tif";
            named += texture is null ? 0 : 1;
        }
        foreach (var p in matbin.Params)
            p.Value = p.Name switch
            {
                "g_BlendMode" => look.Blended ? 2 : 0,
                "g_AlphaRef" => new[] { look.AlphaRef, look.AlphaSpread },
                "group_1_CommonUV-UVParam" => new[] { 1f, 1f },
                _ => p.Value,
            };
        return named;
    }

    private static bool IsCloth(string mtd) => mtd.Contains("cloth", StringComparison.OrdinalIgnoreCase);
}
