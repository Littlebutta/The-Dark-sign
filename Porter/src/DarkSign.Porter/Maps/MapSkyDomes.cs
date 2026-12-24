using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's two-layer sky domes ("M[A]_2m_NoLight_scroll": 12 domes on 11 maps, among them the Undead Settlement, Farron,
/// Irithyll, the Cathedral, the Painted World, Firelink, the Kiln and the Ringed City) drawn as DS3 draws them: clouds
/// masked over a sky, both always there.
/// <para>
/// <b>DS3's shader</b> (MultiBlend2_et1_nolight_MuitiBlendMask, read 2026-12-24), with S and E its two mask textures:
/// <code>
/// m   = (S + E + 0.01) * maskShare
/// w   = saturate((1 + vertexAlpha * fadeShare) * (c0 - m * (1 - c0)))         c0 the vertex's blend value
/// out = lerp(texture 0, texture 1, w) * colour * power
/// </code>
/// Every texture has a tiling of its own; the second takes the vertex's second texture coordinates. So the sky shows
/// between the clouds, unevenly, as the masks say. The port drew one of the two pictures over the whole dome
/// (<see cref="MapTerrainBlends.ApplySky"/>): Irithyll lost its moon and stars to a flat grey cloud, Farron showed a
/// bare bright sky.
/// </para>
/// <para>
/// <b>Elden Ring ships that very shader</b>, as Fujir_SkyWithLerpClouds, with a material for it (map\MultiBlend\matxml\
/// M[A]_2m_NoLight_scroll, the DS3 material's name): the same formula, term for term, with the same parameter numbers,
/// then Elden Ring's own fog. None of its maps uses it, so its vertex layout is read off its vertex shader's inputs and
/// close relatives' layouts, and its parameters off its metaparam. UNPROVEN in game until a dome is seen drawn by it.
/// </para>
/// <para>
/// The colour goes into the material's g_DiffuseMapColor (<see cref="MapUnlitLight.Write"/>), which the shader multiplies in
/// for certain. The two shares sit in the model's GX list, as in DS3; were they not read, the shader's own (1 and 3.15,
/// also DS3's usual) stand in.
/// </para>
/// </summary>
public static class MapSkyDomes
{
    /// <summary>The template kind of a two-layer dome.</summary>
    public const string Kind = "nolight-dome";

    /// <summary>Elden Ring's material for DS3's two-layer domes, and its shader.</summary>
    public const string Matbin = "M[A]_2m_NoLight_scroll", Shader = "Fujir_SkyWithLerpClouds";

    /// <summary>The number of the shader's GX item in a model's GX list (its metaparam's).</summary>
    public const int GxNumber = 188;

    /// <summary>A dome's textures besides its first picture (which is the material's albedo), each with its tiling.</summary>
    public sealed record Layers(string Second, Vector2 SecondScale, string Mask, Vector2 MaskScale, string Edge, Vector2 EdgeScale)
    {
        public IEnumerable<string> Names => [Second, Mask, Edge];
        public string Key => string.Join("/", Second, SecondScale, Mask, MaskScale, Edge, EdgeScale);
    }

    /// <summary>
    /// The dome template, or null when Elden Ring's materials don't have it on its shader. <paramref name="gxFrom"/> is a
    /// vanilla unlit map material's GX list: its items besides GXMD and its end mark are taken over.
    /// </summary>
    public static MapModelPort.MaterialTemplate? Template(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList gxFrom)
    {
        if (!matbins.TryGetValue(Matbin, out var file))
            return null;
        MATBIN matbin;
        try { matbin = MATBIN.Read(file.Bytes); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        if (!Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shader, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(matbin.SourcePath)
            || matbin.Samplers.Select(s => Role(s.Type)).OfType<string>().Distinct().Count() != 4)
            return null;
        var gx = new FLVER2.GXList { TerminatorID = gxFrom.TerminatorID, TerminatorLength = gxFrom.TerminatorLength };
        gx.Add(new FLVER2.GXItem("GXMD", GxNumber, MapUnlitLight.WriteGxmd(Parameters([]))));
        gx.AddRange(gxFrom.Where(i => i.ID != "GXMD"));
        var material = new FLVER2.Material
        {
            Name = Matbin, MTD = matbin.SourcePath, GXIndex = 0, Index = 0,
            Textures = matbin.Samplers.Select(x => new FLVER2.Texture { ParamName = x.Type, Path = "" }).ToList(),
        };
        // The vertex shader's inputs: position, normal, tangent, two colours, both texture coordinates in one entry
        // and the blend value (c0) as the first of four bytes.
        var layout = new FLVER2.BufferLayout
        {
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
            new FLVER.LayoutMember(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1),
        };
        return new MapModelPort.MaterialTemplate(Kind, Matbin, file, material, gx, layout);
    }

    /// <summary>What a dome's sampler holds: "first" and "second" picture, "mask" (S) or "edge" (E); null for anything else.
    /// DS3 and Elden Ring name them alike but for the shader's name in front.</summary>
    public static string? Role(string? sampler) =>
        sampler is null ? null
        : sampler.EndsWith("GSBlendMap_AlbedoMap_0", StringComparison.OrdinalIgnoreCase) ? "first"
        : sampler.EndsWith("GSBlendMap_AlbedoMap_1", StringComparison.OrdinalIgnoreCase) ? "second"
        : sampler.EndsWith("GSBlendMap_ShininessMap_0", StringComparison.OrdinalIgnoreCase) ? "mask"
        : sampler.EndsWith("GSBlendMap_BlendEdgeTexture", StringComparison.OrdinalIgnoreCase) ? "edge" : null;

    private static FLVER2.Texture? Slot(FLVER2.Material m, string role) => m.Textures.FirstOrDefault(t => Role(t.ParamName) == role && t.Path.Length > 0);

    /// <summary>Whether a DS3 material is a two-layer dome with all four of its textures.</summary>
    public static bool Is(FLVER2.Material m) =>
        MapTerrainBlends.IsSkyBlend(m.MTD) && new[] { "first", "second", "mask", "edge" }.All(r => Slot(m, r) is not null);

    /// <summary>A dome material's further textures.</summary>
    public static Layers LayersOf(FLVER2.Material m)
    {
        static string Name(FLVER2.Texture t) => Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path));
        static Vector2 Scale(FLVER2.Texture t) => t.TilingScale.X > 0 && t.TilingScale.Y > 0 ? t.TilingScale : Vector2.One;
        var (second, mask, edge) = (Slot(m, "second")!, Slot(m, "mask")!, Slot(m, "edge")!);
        return new Layers(Name(second), Scale(second), Name(mask), Scale(mask), Name(edge), Scale(edge));
    }

    /// <summary>The shader's parameters for a dome: DS3's own shares (and scrolling, which the shader's metaparam also
    /// numbers as DS3's did), the colour plain (<see cref="MapUnlitLight.Write"/> has it). DS3's usual shares when it has none.</summary>
    public static List<MapUnlitLight.Param> Parameters(IReadOnlyList<MapUnlitLight.Param> ds3)
    {
        var list = new List<MapUnlitLight.Param> { new(MapUnlitLight.ColourId, 11, [1, 1, 1, 1, 1]) };
        foreach (var (id, usual) in new[] { (MapUnlitLight.MaskShareId, 1f), (MapUnlitLight.FadeShareId, 3.15f) })
            list.Add(ds3.FirstOrDefault(p => p.Id == id && p.Type == 1) is { Values: { } } own ? own : new(id, 1, [usual]));
        list.AddRange(ds3.Where(p => p.Type == 2));
        return list;
    }

    /// <summary>The template's GX list with a dome's own parameters.</summary>
    public static FLVER2.GXList GxList(FLVER2.GXList template, IReadOnlyList<MapUnlitLight.Param> ds3)
    {
        var list = new FLVER2.GXList { TerminatorID = template.TerminatorID, TerminatorLength = template.TerminatorLength };
        foreach (var item in template)
            list.Add(item.ID == "GXMD" ? new FLVER2.GXItem(item.ID, item.Unk04, MapUnlitLight.WriteGxmd(Parameters(ds3))) : item);
        return list;
    }

    /// <summary>
    /// Rebuilds a dome mesh's vertices for the template's layout, keeping what the shader reads: the position, both texture
    /// coordinates, the blend value (at <paramref name="weightEntry"/> in the DS3 vertex's UV list) and the vertex
    /// colour's alpha.
    /// </summary>
    public static void Conform(FLVER2.Mesh mesh, int layoutIndex, int weightEntry)
    {
        // Whole tiles are taken off coordinates past a short's reach, per texture coordinate and mesh.
        var shift = new Vector2[2];
        for (int k = 0; k < 2 && mesh.Vertices.Count > 0; k++)
        {
            float x0 = mesh.Vertices.Min(v => Uv(v, k).X), x1 = mesh.Vertices.Max(v => Uv(v, k).X);
            float y0 = mesh.Vertices.Min(v => Uv(v, k).Y), y1 = mesh.Vertices.Max(v => Uv(v, k).Y);
            if (MathF.Max(MathF.Max(-x0, x1), MathF.Max(-y0, y1)) > MapModelPort.ShortUvLimit)
                shift[k] = new Vector2(MathF.Round((x0 + x1) / 2), MathF.Round((y0 + y1) / 2));
        }
        foreach (var v in mesh.Vertices)
        {
            float alpha = Math.Clamp(MapOverlays.Alpha(v), 0f, 1f), c0 = weightEntry >= 0 && v.UVs.Count > weightEntry ? v.UVs[weightEntry].X : 0;
            Vector2 a = Uv(v, 0) - shift[0], b = Uv(v, 1) - shift[1];
            var normal = v.Normals.Count > 0 ? v.Normals[0] : Vector3.UnitY;
            v.Normals = [normal];
            v.NormalWs = [0];
            var across = Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
            v.Tangents = [v.Tangents.Count > 0 ? v.Tangents[0]
                : new Vector4(across.LengthSquared() > 1e-8f ? Vector3.Normalize(across) : Vector3.UnitX, 1)];
            v.Colors.Clear();
            v.Colors.Add(new FLVER.VertexColor(alpha, 1f, 1f, 1f));
            v.Colors.Add(new FLVER.VertexColor(1f, 1f, 0f, 0f));
            v.UVs = [new Vector3(a, 0), new Vector3(b, 0), new Vector3(c0, c0, 0), new Vector3(c0, 0, 0)];
        }
        mesh.VertexBuffers = [new FLVER2.VertexBuffer(layoutIndex)];
    }

    private static Vector2 Uv(FLVER.Vertex v, int k) => v.UVs.Count > k ? new Vector2(v.UVs[k].X, v.UVs[k].Y) : Vector2.Zero;

    /// <summary>Points the samplers of a dome's MATBIN at its textures and tilings, takes its model's parameters
    /// (g_GX_bOverrideCAParam off) and sets nothing else. Returns the roles the MATBIN has no sampler for.</summary>
    public static List<string> Write(MATBIN matbin, string first, Vector2 firstScale, Layers layers)
    {
        var missing = new List<string> { "first", "second", "mask", "edge" };
        foreach (var sampler in matbin.Samplers)
        {
            if (Role(sampler.Type) is not { } role)
                continue;
            (sampler.Path, sampler.Unk14) = role switch
            {
                "first" => (first, firstScale),
                "second" => (layers.Second, layers.SecondScale),
                "mask" => (layers.Mask, layers.MaskScale),
                _ => (layers.Edge, layers.EdgeScale),
            };
            missing.Remove(role);
        }
        if (matbin.Params.FirstOrDefault(p => p.Name == "g_GX_bOverrideCAParam") is { Value: bool } own)
            own.Value = false;
        return missing;
    }
}
