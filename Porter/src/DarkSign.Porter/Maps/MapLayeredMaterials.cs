using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Draws DS3's layered map materials on Elden Ring's own layered map shaders, M[AMSN_V][Mb2], [Mb3] and [Mb4]: two to
/// four albedo and normal maps on one mesh, mixed per pixel by vertex weights and an edge texture.
/// <para>
/// From 1.0.354 the port cut each such mesh into one mesh per layer along the line where a weight passes one half
/// (<see cref="MapLayerContours"/>), because no use of the layered shaders was known: every place where DS3 fades snow
/// into rock, moss into brick or sand into earth had a hard, straight edge. Elden Ring does use them (over 200 materials
/// of its legacy dungeons), and they are the shaders DS3's MultiBlend ones grew into; what they read was taken from both
/// games' compiled shaders and Elden Ring's map pieces on 2026-12-24:
/// <list type="bullet">
/// <item><b>Vertex layout</b>: position, normal, tangent, vertex colour 1 (white pieces hold red 1, alpha 1), one short
/// UV that every layer tiles by itself, and four normalized bytes as UV 1: the weights of layers 2, 3 and 4. [Mb2] also
/// has a vertex colour 0, whose alpha scales the sharpness of the step.</item>
/// <item><b>GX list</b>: [Mb2] reads DS3's three blend numbers from GXMD (27 edge strength, 28 sharpness, 53 edge
/// scale); [Mb3] and [Mb4] have GX00 alone, and one slope per layer in the MATBIN (float_6, float_4, float_2).</item>
/// <item><b>Samplers</b>: [Mb3] and [Mb4] are told apart by texture number, not by the layer number in their names (see
/// <see cref="SlopeSlots"/>).</item>
/// </list>
/// The mixing curves are in <see cref="MapBlendEdges"/>.
/// </para>
/// </summary>
public static class MapLayeredMaterials
{
    /// <summary>The template kinds: two, three and four layers, and two with a metal map each (<see cref="MapSurfaces"/>).</summary>
    public static readonly string[] Kinds = ["blend2", "blend3", "blend4", "blend2" + MapSurfaces.MetalSuffix];

    public static bool IsLayered(string kind) => kind.StartsWith("blend", StringComparison.Ordinal) || kind == MapSlopeBlends.Kind || kind == MapSandBlends.Kind || MapDs3Blends.Is(kind);

    // [Mb2] and its metal version; the glowing ones (MapGlow, MapEmbers) are laid out and numbered as [Mb3].
    private static bool TwoLayers(string kind) => kind.StartsWith("blend2", StringComparison.Ordinal) && kind is not (MapGlow.LayeredKind or MapEmbers.Kind);

    /// <summary>
    /// One texture layer. <paramref name="Tint"/> is its colour under --tint-materials, <paramref name="Reflectance"/>
    /// DS3's reflectance map, <paramref name="Metal"/> the metal map made from it when the layer shines
    /// (<see cref="MapSurfaces.Shine"/>), <paramref name="Glow"/> the light it gives off in DS3 (<see cref="MapGlow"/>).
    /// </summary>
    public sealed record Layer(string Albedo, string? Normal, Vector2 AlbedoTiling, Vector2 NormalTiling, string Tint, string? Reflectance = null, string? Metal = null,
        MapGlow.Map? Glow = null);

    /// <summary>
    /// What one ported layered material holds. <paramref name="Edge"/> is the edge texture (DS3's, or one of
    /// <see cref="MapBlendEdges.Recipes"/>), null for a flat one. Two layers: <paramref name="K"/>,
    /// <paramref name="Sharpness"/> and <paramref name="EdgeScale"/> are GXMD 27, 28 and 53. Three and four, and two that glow:
    /// <paramref name="K"/> is the MATBIN's slope. <paramref name="Slope"/>: the second layer lies where the surface faces
    /// a direction instead (<see cref="MapSlopeBlends"/>); its normal map is the detail laid over both. <paramref name="GlowScale"/>: the strength of the port's glow over DS3's.
    /// <paramref name="Sand"/>: what the desert holds besides (<see cref="MapSandBlends"/>); its edge texture is the mask that mixes its layers.
    /// <paramref name="Ds3"/>: drawn by one of DS3's own shaders (<see cref="MapDs3Blends"/>), whose layers' "metal" is DS3's reflectance map.
    /// <paramref name="Embers"/>: the light it gives off through a moving mask (<see cref="MapEmbers"/>), instead of its layers' glow.
    /// </summary>
    public sealed record Spec(IReadOnlyList<Layer> Layers, string? Edge, Vector2 EdgeTiling, float K, float Sharpness, float EdgeScale, MapSlopeBlends.Step? Slope = null, float GlowScale = 1,
        MapSandBlends.Sand? Sand = null, MapDs3Blends.Look? Ds3 = null, MapEmbers.Spec? Embers = null)
    {
        public string Kind => Embers is not null ? MapEmbers.Kind : Ds3 is not null ? Ds3.Kind : Sand is not null ? MapSandBlends.Kind : Slope is not null ? MapSlopeBlends.Kind : Glows ? MapGlow.LayeredKind : "blend" + Layers.Count + (Layers.Any(l => l.Metal is not null) ? MapSurfaces.MetalSuffix : "");

        public bool Glows => Layers.Any(l => l.Glow is not null);

        /// <summary>Everything the material is made from, as text (equal text: one MATBIN).</summary>
        public string Key
        {
            get
            {
                static string N(float v) => v.ToString("R", CultureInfo.InvariantCulture);
                static string V(Vector2 v) => N(v.X) + "," + N(v.Y);
                return string.Join("|", Layers.Select(l => $"{l.Albedo}|{l.Normal}|{l.Reflectance}|{V(l.AlbedoTiling)}|{V(l.NormalTiling)}")
                    .Append($"{Kind}|{Edge}|{V(EdgeTiling)}|{N(K)}|{N(Sharpness)}|{N(EdgeScale)}" + (Slope is null ? "" : "|" + Slope.Key) + (Sand is null ? "" : "|" + Sand.Key)
                        + (Ds3 is null ? "" : $"|{Ds3.Key}|" + string.Join("|", Layers.Select(l => l.Metal)))
                        + (Glows ? $"|{N(GlowScale)}|" + string.Join("|", Layers.Select(l => l.Glow is null ? "" : l.Glow.Key + "*" + N(l.Glow.Strength))) : "")
                        + (Embers is null ? "" : $"|{N(GlowScale)}|{Embers.Key}")));
            }
        }
    }

    /// <summary>Per vertex: the weights of layers 2 to 4, and the alpha that scales the step's sharpness ([Mb2]; null = 1).</summary>
    public sealed record Weights(Vector3[] Layers, float[]? Alpha);

    /// <summary>The meshes of one model that stay whole on a layered material, found before the materials are converted.</summary>
    public sealed class Plan
    {
        private readonly IReadOnlySet<string> _kinds;
        private readonly Dictionary<string, int> _copies = new(StringComparer.Ordinal);

        /// <param name="kinds">The template kinds there are (<see cref="Kinds"/>).</param>
        public Plan(IEnumerable<string> kinds) => _kinds = kinds.Where(IsLayered).ToHashSet();

        public Dictionary<FLVER2.Mesh, Weights> Meshes { get; } = new(ReferenceEqualityComparer.Instance);
        public Dictionary<FLVER2.Material, Spec> Materials { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>The strength of the port's glow over DS3's (<see cref="MapModelPort.UnlitScale"/>), and how a texture's mean is read (<see cref="MapGlow"/>).</summary>
        public float GlowScale { get; init; } = 1;
        public Func<string, MapWaters.Texel?>? TextureLook { get; init; }

        /// <summary>Counts what goes on DS3's own shaders.</summary>
        public MapDs3Blends.Stats? Ds3Stats { get; init; }

        public bool Has(int layers) => Takes("blend" + layers);

        public bool Takes(string kind) => _kinds.Contains(kind);

        /// <summary>
        /// Gives a mesh its own copy of its material (shared by meshes with an equal spec), drawn as <paramref name="spec"/>,
        /// with its vertices' weights (null: its shader reads none).
        /// </summary>
        public void Keep(FLVER2 flver, FLVER2.Mesh mesh, Spec spec, Weights? weights)
        {
            if (!_copies.TryGetValue(spec.Key, out int index))
            {
                var m = flver.Materials[mesh.MaterialIndex];
                var copy = new FLVER2.Material
                {
                    Name = m.Name + "_mix", MTD = m.MTD, GXIndex = m.GXIndex, Index = m.Index,
                    Textures = m.Textures.Select(t => MapOverlays.Clone(t, t.ParamName)).ToList(),
                };
                flver.Materials.Add(copy);
                _copies[spec.Key] = index = flver.Materials.Count - 1;
                Materials[copy] = spec;
            }
            mesh.MaterialIndex = index;
            if (weights is not null)
                Meshes[mesh] = weights;
        }
    }

    /// <summary>
    /// Whether a DS3 layered material can go on the layered shaders: an opaque surface (they have no alpha test) whose
    /// layers are mixed by vertex weights and an edge texture alone. DS3's _mt1 types mix by a second mask texture.
    /// </summary>
    public static bool Fits(FLVER2.Material material)
    {
        var mtd = Path.GetFileNameWithoutExtension(ItemText.Leaf(material.MTD ?? ""));
        return MapModelPort.Ds3Kind(material) == "opaque" && !Regex.IsMatch(mtd, @"_edg(?![a-z])|mt1", RegexOptions.IgnoreCase);
    }

    // ---- Elden Ring's side: the templates ----

    /// <summary>
    /// Vanilla materials on each shader, tried in order (read from allmaterial and the legacy dungeons' map pieces
    /// 2026-12-24). They are taken by name: which map pieces hold one depends on the map, their vertex layout and GX list
    /// don't.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Matbins = new Dictionary<string, string[]>
    {
        ["blend2"] = ["m10_00_046", "m10_00_201"],
        ["blend3"] = ["m10_00_859", "m10_00_860", "m10_00_861"],
        ["blend4"] = ["m11_00_395", "m11_00_798", "m12_00_419", "m39_10_120", "m39_10_798", "m39_10_860"],
        ["blend2-metal"] = ["m12_00_773", "m16_00_516", "m35_00_076", "m11_00_302"],
    };

    /// <summary>
    /// Which layer each texture of [Mb3] and [Mb4] is, by its number ("..._Texture2D_8_GSBlendMap_AlbedoMap_1"), from the
    /// shaders' own code: the numbers at the end of the names repeat and start at 1.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, (string Role, int Layer)> SlopeSlots = new Dictionary<int, (string, int)>
    {
        [8] = ("albedo", 0), [4] = ("albedo", 1), [0] = ("albedo", 2), [7] = ("albedo", 3),
        [2] = ("normal", 0), [1] = ("normal", 1), [6] = ("normal", 2), [5] = ("normal", 3),
        [3] = ("edge", 0),
    };

    private static readonly Regex TextureNumber = new(@"_Texture2D_(\d+)_");

    /// <summary>What a sampler of a layered material holds, or null for one the port doesn't know.</summary>
    public static (string Role, int Layer)? SlotOf(string kind, string sampler)
    {
        if (TwoLayers(kind))
            return sampler.EndsWith("_BlendEdge", StringComparison.OrdinalIgnoreCase) ? ("edge", 0)
                // Both metal maps of M[AMSN][Mb2] are named "..._MetallicMap_0": texture 3 is the first layer's, 4 the second's.
                : MapModelPort.LayerRole(sampler) is ("metallic", _) ? ("metallic", sampler.Contains("_Texture2D_4_", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                : MapModelPort.LayerRole(sampler);
        return TextureNumber.Match(sampler) is { Success: true } m && SlopeSlots.TryGetValue(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), out var slot)
            ? slot : null;
    }

    /// <summary>The slope parameters of [Mb3] and [Mb4]: float_6 for layer 2, float_4 for layer 3, float_2 for layer 4.</summary>
    private static readonly Regex Slope = new(@"_float_[246]$");

    /// <summary>
    /// The number a GXMD item carries is its shader's own: the 15th number of the shader's metaparam (after two and a zero).
    /// It agrees with every vanilla piece read so far (M[AMSN] 133, M[AMSN]_Edge 131, M[AMSN_V][Mb2] 192). M[AMSN][Mb2]'s
    /// list was written with the plain shader's number until 2026-12-24.
    /// </summary>
    private const int PlainGxmdNumber = 192, MetalGxmdNumber = 195;

    /// <summary>The templates of every layered kind these MATBINs have, laid out as Elden Ring's map pieces are.</summary>
    public static IEnumerable<MapModelPort.MaterialTemplate> Templates(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var kind in Kinds)
            foreach (var name in Matbins[kind])
            {
                if (!matbins.TryGetValue(name, out var file) || Read(file) is not { } matbin || !Usable(kind, matbin))
                    continue;
                var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
                if (TwoLayers(kind))
                    gx.Add(new FLVER2.GXItem("GXMD", kind == "blend2" ? PlainGxmdNumber : MetalGxmdNumber, BlendGxmd(1, 1, 1, kind != "blend2")));
                gx.Add(new FLVER2.GXItem("GX00", 102, Gx00()));
                yield return new MapModelPort.MaterialTemplate(kind, name, file, Slot(name, matbin), gx, Layout(kind));
                break;
            }
    }

    /// <summary>A FLVER material slot for a vanilla material taken by name, with every texture its MATBIN has.</summary>
    internal static FLVER2.Material Slot(string name, MATBIN matbin) => new()
    {
        Name = name, MTD = matbin.SourcePath, GXIndex = 0, Index = 0,
        Textures = matbin.Samplers.Select(x => new FLVER2.Texture { ParamName = x.Type, Path = "" }).ToList(),
    };

    internal static MATBIN? Read(BinderFile file)
    {
        try { return MATBIN.Read(file.Bytes); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    private static bool Usable(string kind, MATBIN matbin)
    {
        var shader = Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? ""));
        int layers = kind["blend".Length] - '0';
        bool metal = kind.EndsWith(MapSurfaces.MetalSuffix, StringComparison.Ordinal);
        if (!shader.Equals($"M[{(metal ? "AMSN" : "AMSN_V")}][Mb{layers}]", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(matbin.SourcePath))
            return false;
        var slots = matbin.Samplers.Select(s => SlotOf(kind, s.Type)).ToList();
        var wanted = Enumerable.Range(0, layers).SelectMany(k => new[] { ("albedo", k), ("normal", k) }.Concat(metal ? [("metallic", k)] : [])).Append(("edge", 0)).ToHashSet();
        return slots.All(s => s is not null) && slots.Count == wanted.Count && wanted.SetEquals(slots.Select(s => s!.Value))
               && (TwoLayers(kind) || matbin.Params.Count(p => Slope.IsMatch(p.Name) && p.Value is float) == layers - 1);
    }

    internal static FLVER2.BufferLayout Layout(string kind)
    {
        var layout = new FLVER2.BufferLayout
        {
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0),
        };
        if (TwoLayers(kind) || MapDs3Blends.Is(kind))
            layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 0));
        layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1));
        layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0));
        layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1));
        return layout;
    }

    // GX00 of every plain and layered map material of Stormveil: three zeros, -1, six zeros.
    internal static byte[] Gx00()
    {
        var data = new byte[40];
        BitConverter.GetBytes(-1).CopyTo(data, 12);
        return data;
    }

    /// <summary>A GXMD item's data: a count, then per value its number, its type and its floats (type 1: one, 11: five).</summary>
    internal static byte[] Gxmd(params (int Id, float[] Value)[] values)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(values.Length);
        foreach (var (id, value) in values)
        {
            w.Write(id);
            w.Write(value.Length == 5 ? 11 : value.Length);
            foreach (float v in value)
                w.Write(v);
        }
        return ms.ToArray();
    }

    /// <summary>
    /// The GXMD of vanilla [Mb2] pieces: a tint of five ones per layer and the three blend numbers. With metal maps, the
    /// shader's own list (its metaparam) goes on with a metal offset per layer, 0 as in every vanilla metal material.
    /// </summary>
    public static byte[] BlendGxmd(float k, float sharpness, float edgeScale, bool metal = false)
    {
        (int, float[])[] values = [(101, [1, 1, 1, 1, 1]), (103, [1, 1, 1, 1, 1]), (27, [k]), (28, [sharpness]), (53, [edgeScale])];
        return Gxmd(metal ? [.. values, (127, [0]), (130, [0])] : values);
    }

    /// <summary>The GX list of one material: the template's, with this material's blend numbers.</summary>
    public static FLVER2.GXList GxList(MapModelPort.MaterialTemplate template, Spec spec)
    {
        if (!TwoLayers(template.Kind) && spec.Ds3 is null)
            return template.GxList;
        var list = new FLVER2.GXList { TerminatorID = template.GxList.TerminatorID, TerminatorLength = template.GxList.TerminatorLength };
        foreach (var item in template.GxList)
            list.Add(new FLVER2.GXItem(item.ID, item.Unk04, item.ID != "GXMD" ? (byte[])item.Data.Clone()
                : spec.Ds3 is { } look ? MapDs3Blends.Gxmd(look, spec.K, spec.Sharpness, spec.EdgeScale) : BlendGxmd(spec.K, spec.Sharpness, spec.EdgeScale, template.Kind != "blend2")));
        return list;
    }

    /// <summary>Points a copy of a template's MATBIN at a material's textures, tilings and slopes.</summary>
    public static void Fill(MATBIN matbin, Spec spec)
    {
        foreach (var sampler in matbin.Samplers)
        {
            var (path, tiling) = (spec.Embers is not null ? MapEmbers.SlotOf(sampler.Type) : spec.Ds3 is not null ? MapDs3Blends.SlotOf(sampler.Type) : spec.Sand is not null ? MapSandBlends.SlotOf(sampler.Type) : spec.Slope is not null ? MapSlopeBlends.SlotOf(sampler.Type) : spec.Glows ? MapGlow.SlotOf(sampler.Type) : SlotOf(spec.Kind, sampler.Type)) switch
            {
                ("albedo", var k) => (spec.Layers[k].Albedo, spec.Layers[k].AlbedoTiling),
                ("normal", var k) => (spec.Layers[k].Normal ?? MapModelPort.FlatNormal, spec.Layers[k].NormalTiling),
                ("metallic", var k) => (spec.Layers[k].Metal ?? MapModelPort.BlackMetallic, spec.Layers[k].AlbedoTiling),
                ("glow", var k) => spec.Layers.ElementAtOrDefault(k)?.Glow is { Texture: { } light } glow ? (light, glow.Tiling) : (MapModelPort.BlackMetallic, Vector2.One),
                ("unread", _) => (MapModelPort.BlackMetallic, Vector2.One),
                ("flat", _) => (MapModelPort.FlatNormal, Vector2.One),
                ("embers", _) => (spec.Embers!.Texture, spec.Embers.Tiling),
                _ => (spec.Edge ?? MapModelPort.LightmapEdge, spec.EdgeTiling),
            };
            sampler.Path = path;
            sampler.Unk14 = tiling;
        }
        foreach (var param in matbin.Params)
        {
            // Every layer on the mesh's UV as it is and untinted; the vanilla material's own numbers belong to its textures.
            if (param.Name.StartsWith("group_", StringComparison.Ordinal) && param.Name.EndsWith("CommonUV-UVParam", StringComparison.Ordinal) && param.Value is float[] { Length: 2 })
                param.Value = new[] { 1f, 1f };
            else if (param.Name == "g_DiffuseMapColor" && param.Value is float[] { Length: 3 })
                param.Value = new[] { 1f, 1f, 1f };
            else if (param.Name == "g_GX_bEnableSSR" && param.Value is bool)
                param.Value = false;
            else if (spec.Slope is null && spec.Sand is null && spec.Ds3 is null && spec.Embers is null && !spec.Glows && !TwoLayers(spec.Kind) && Slope.IsMatch(param.Name) && param.Value is float)
                param.Value = spec.K;
        }
        if (spec.Embers is { } embers)
            MapEmbers.Fill(matbin, embers, spec.K, spec.GlowScale);
        else if (spec.Sand is { } sand)
            MapSandBlends.Fill(matbin, sand);
        else if (spec.Slope is { } step)
            MapSlopeBlends.Fill(matbin, step);
        else if (spec.Glows)
            MapGlow.Fill(matbin, spec);
    }

    /// <summary>
    /// Writes a mesh's weights into vertices already in a layered template's layout (<see cref="MapModelPort.Conform"/>):
    /// UV 1's bytes, and vertex colour 0's alpha on two layers and on DS3's own shaders.
    /// </summary>
    public static void WriteWeights(FLVER2.Mesh mesh, string kind, Weights weights)
    {
        static float C(float v) => Math.Clamp(v, 0f, 1f);
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            var v = mesh.Vertices[i];
            var w = weights.Layers[i];
            v.UVs[1] = new Vector3(C(w.X), C(w.Y), 0);
            v.UVs[2] = new Vector3(C(w.Z), 0, 0);
            if (TwoLayers(kind) || MapDs3Blends.Is(kind))
                v.Colors[0] = new FLVER.VertexColor(C(weights.Alpha?[i] ?? 1f), 1f, 0f, 0f);
        }
    }

    // ---- DS3's side: what a material's GX list says ----

    /// <summary>
    /// A DS3 terrain blend's edge strength, sharpness and edge scale: values 27, 28 and 53 of its GXMD (a count, then per
    /// value its number, its type and its data). Every DS3 blend piece read so far has all three; most hold 1, 3.15 and 1,
    /// which stand in for a list that can't be read.
    /// </summary>
    public static (float K, float Sharpness, float EdgeScale) TerrainNumbers(FLVER2 flver, FLVER2.Material material)
    {
        float k = 1, s = 3.15f, scale = 1;
        if (Item(flver, material, "GXMD") is { Length: >= 4 } data)
        {
            int at = 4;
            for (int n = BitConverter.ToInt32(data, 0); n > 0 && at + 12 <= data.Length; n--)
            {
                int id = BitConverter.ToInt32(data, at), type = BitConverter.ToInt32(data, at + 4);
                float value = BitConverter.ToSingle(data, at + 8);
                if (type == 1 && float.IsFinite(value))
                    switch (id)
                    {
                        case 27: k = value; break;
                        case 28: s = value; break;
                        case 53: scale = value; break;
                    }
                // Types 0 to 5 hold that many floats (0 = one whole number), 11 holds five.
                int floats = type switch { 0 or 1 => 1, >= 2 and <= 5 => type, 11 => 5, _ => 0 };
                if (floats == 0)
                    break;
                at += 8 + 4 * floats;
            }
        }
        return (Math.Max(k, 0), Math.Max(s, 0), scale > 0 ? scale : 1);
    }

    /// <summary>How hard a DS3 two-layer material's mask pushes the mix: the first number of its GX01, 1 when it has none.</summary>
    public static float MaskContrast(FLVER2 flver, FLVER2.Material material) =>
        Item(flver, material, "GX01") is { Length: >= 4 } data && BitConverter.ToSingle(data, 0) is var c && float.IsFinite(c) && c is > 0 and <= 100 ? c : 1;

    internal static byte[]? Item(FLVER2 flver, FLVER2.Material material, string id) =>
        material.GXIndex >= 0 && material.GXIndex < flver.GXLists.Count ? flver.GXLists[material.GXIndex].FirstOrDefault(x => x.ID == id)?.Data : null;

    /// <summary>A DS3 texture path's bare name, and a tiling that is never zero.</summary>
    internal static string Name(FLVER2.Texture t) => Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path));

    internal static Vector2 Tiling(FLVER2.Texture? t) => t is { TilingScale: { X: > 0, Y: > 0 } s } ? s : Vector2.One;
}
