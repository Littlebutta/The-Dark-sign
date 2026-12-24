using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's surfaces with real depth in their pattern (joints between bricks and flagstones that open and close as the view
/// moves), and its layered carpets with cut-out edges, on DS3's own shaders: Elden Ring still ships them.
/// <para>
/// Elden Ring's files hold DS3's MultiBlend shaders and an empty material for each of them, M[ARSN]_2m_pom and its like,
/// which no vanilla map piece is known to use. The compiled shaders were read in both games on 2026-12-24: the numbers have
/// the same places, the mixing curve is the same, the vertex inputs are M[AMSN_V][Mb2]'s, and Elden Ring's versions read
/// DS3's reflectance maps as they are and turn them into metal themselves. So these materials get DS3's own textures and
/// numbers, and need no fitting:
/// <list type="bullet">
/// <item><b>Depth</b> (MultiBlend2_et1_p): the normal map's alpha is a height. The shader walks the view ray through it in 8
/// to 32 steps (DS3: 8 to 64) and moves every texture by where it hits: height scale x tangent of the view angle, in tiles of the
/// normal map. DS3's one-layer and mask-mixed brick materials (M[ARSN]_p, _p_m and their _l_ twins: the GXFlver Pom
/// shaders) use the same formula with their numbers in GX02 and GX12; Elden Ring has no shader of that name, so they go on the
/// two-layer one, a single layer with nothing over it.</item>
/// <item><b>Cut-out edges</b> (MultiBlend2_et1_e, MultiBlend3_et1_e): the mixed albedo's alpha is cut at 10 of 255.</item>
/// </list>
/// Up to 2026-12-24 the depth was dropped (the pattern looked painted on), and the carpets were cut into one mesh per layer.
/// </para>
/// </summary>
public static class MapDs3Blends
{
    public const string Depth = "ds3-depth", Edge2 = "ds3-edge2", Edge3 = "ds3-edge3";

    /// <summary>
    /// Per template kind: Elden Ring's material, its shader, how many layers it mixes, and the number a GXMD item for it
    /// carries (the shader's own, from its metaparam header; DS3's pieces carry the same).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, (string Matbin, string Shader, int Layers, int Gxmd)> Shaders = new Dictionary<string, (string, string, int, int)>
    {
        [Depth] = ("M[ARSN]_2m_pom", "MultiBlend2_et1_p", 2, 194),
        [Edge2] = ("M[ARSN]_2m_edg", "MultiBlend2_et1_e", 2, 171),
        [Edge3] = ("M[ARSN]_3m_edg", "MultiBlend3_et1_e", 3, 163),
    };

    public static readonly string[] Kinds = [Depth, Edge2, Edge3];

    public static bool Is(string kind) => Shaders.ContainsKey(kind);

    public static bool CutOut(string kind) => kind is Edge2 or Edge3;

    /// <summary>
    /// What a material on one of these shaders holds besides its layers and the mix's three numbers
    /// (<see cref="MapLayeredMaterials.Spec"/>): each layer's height scale and the steps of the walk, least and most.
    /// </summary>
    public sealed record Look(string Kind, float Height0 = 0, float Height1 = 0, float Least = 8, float Most = 64)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{Height0:R},{Height1:R},{Least:R},{Most:R}");
    }

    /// <summary>What <see cref="Apply"/> and the layer steps put on these shaders, for the port log.</summary>
    public sealed class Stats
    {
        public int Deep, DeepVertices, Cut, Shallow;

        internal void Took(Look look, int vertices)
        {
            Interlocked.Increment(ref CutOut(look.Kind) ? ref Cut : ref Deep);
            if (!CutOut(look.Kind))
                Interlocked.Add(ref DeepVertices, vertices);
        }

        public string Summary =>
            $"DS3's own shaders: {Deep} meshes ({DeepVertices:N0} vertices) with real depth in their bricks and stones, {Cut} layered meshes with cut-out edges"
            + (Shallow > 0 ? $"; {Shallow} meshes drawn without DS3's depth (no template, or no normal map to read it from)" : "");
    }

    // ---- DS3's side ----

    // "M[ARSN]_p", "M[ARSN]_l_p", "M[ARSN]_l_p_env", "M[ARSN]_p_m": the GXFlver Pom shaders, one layer and two by a mask.
    private static readonly Regex Plain = new(@"^M\[ARSN\](_l)?_p(_env)?(_m)?$", RegexOptions.IgnoreCase);
    private static readonly Regex Layered = new(@"^M\[ARSN\]_(\d)m_(pom|edg)(_l)?$", RegexOptions.IgnoreCase);

    private static string Mtd(FLVER2.Material m) => Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? ""));

    /// <summary>Whether DS3 draws a material with depth by one of its GXFlver shaders (one layer, or two mixed by a mask).</summary>
    public static bool IsDeep(FLVER2.Material m) => Plain.IsMatch(Mtd(m));

    /// <summary>What a terrain blend ("M[ARSN]_2m_pom_l", "M[ARSN]_3m_edg_l") is on these shaders, or null for one they don't draw.</summary>
    public static Look? OfTerrain(FLVER2 flver, FLVER2.Material m)
    {
        if (Layered.Match(Mtd(m)) is not { Success: true } name)
            return null;
        bool edge = name.Groups[2].Value.Equals("edg", StringComparison.OrdinalIgnoreCase);
        switch (name.Groups[1].Value)
        {
            case "2" when edge: return new Look(Edge2);
            case "3" when edge: return new Look(Edge3);
            case "2":
                var values = MapUnlitLight.ParamsOf(flver.GXLists, m);
                float F(int id, float missing) => values.FirstOrDefault(p => p.Id == id && p.Type == 1) is { Values: { } v } && float.IsFinite(v[0]) ? v[0] : missing;
                return new Look(Depth, F(86, Usual), F(134, Usual), F(140, 8), F(139, 64));
            default: return null;
        }
    }

    // What most DS3 pieces hold, for a list that can't be read.
    private const float Usual = 0.03f;

    /// <summary>The same for a GXFlver Pom material: its first layer's height scale and steps are in GX02, its second layer's in GX12.</summary>
    public static Look OfPlain(FLVER2 flver, FLVER2.Material m)
    {
        float F(string id, int at, float missing) =>
            MapLayeredMaterials.Item(flver, m, id) is { } data && data.Length >= 4 * at + 4 && BitConverter.ToSingle(data, 4 * at) is var v && float.IsFinite(v) && v >= 0 ? v : missing;
        // The steps are whole numbers there.
        int Steps(int at, int missing) =>
            MapLayeredMaterials.Item(flver, m, "GX02") is { } data && data.Length >= 4 * at + 4 && BitConverter.ToInt32(data, 4 * at) is > 0 and <= 1024 and var v ? v : missing;
        float first = F("GX02", 0, Usual);
        return new Look(Depth, first, F("GX12", 0, first), Steps(3, 8), Steps(4, 64));
    }

    /// <summary>
    /// Puts what is left of DS3's Pom materials on the depth shader: the one-layer ones, and the two-layer meshes that show
    /// one layer alone (<see cref="MapOverlays"/> has mixed the others). The second layer has no weight, and a flat map as its
    /// height, which ends its walk at the first step.
    /// </summary>
    public static void Apply(FLVER2 flver, Stats stats, MapLayeredMaterials.Plan plan)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || mesh.Vertices.Count == 0)
                continue;
            var m = flver.Materials[mesh.MaterialIndex];
            if (plan.Materials.ContainsKey(m) || !IsDeep(m))
                continue;
            if (!plan.Takes(Depth) || MapModelPort.Ds3Kind(m) != "opaque" || MapModelPort.Ds3Texture(m, "albedo") is not { } albedo || MapModelPort.Ds3Texture(m, "normal") is not { } normal)
            {
                Interlocked.Increment(ref stats.Shallow);
                continue;
            }
            var look = OfPlain(flver, m);
            var layer = new MapLayeredMaterials.Layer(MapLayeredMaterials.Name(albedo), MapLayeredMaterials.Name(normal), MapLayeredMaterials.Tiling(albedo),
                MapLayeredMaterials.Tiling(normal), "DKS_tint_green", MapSurfaces.Reflectance(m) is { } r ? MapLayeredMaterials.Name(r) : null);
            float height = m.Name.EndsWith(MapOverlays.SecondLayerSuffix, StringComparison.Ordinal) && MapOverlays.IsTwoLayerMtd(Mtd(m)) ? look.Height1 : look.Height0;
            Keep(flver, mesh, new([layer, layer with { Normal = null }], null, Vector2.One, 1, 1, 1), look with { Height0 = height, Height1 = 0 },
                new(new Vector3[mesh.Vertices.Count], null), plan, stats);
        }
    }

    /// <summary>Keeps a mesh whole on one of these shaders, its layers' DS3 textures replaced by the copies these read (<see cref="Recipes"/>).</summary>
    internal static void Keep(FLVER2 flver, FLVER2.Mesh mesh, MapLayeredMaterials.Spec spec, Look look, MapLayeredMaterials.Weights weights, MapLayeredMaterials.Plan plan, Stats? stats)
    {
        stats?.Took(look, mesh.Vertices.Count);
        plan.Keep(flver, mesh, spec with
        {
            Ds3 = look,
            Layers = spec.Layers.Select(l => l with
            {
                Normal = l.Normal is null || CutOut(look.Kind) ? l.Normal : Register(new Recipe(l.Normal, true)),
                Metal = Register(new Recipe(l.Reflectance ?? "", false)),
            }).ToList(),
        }, weights);
    }

    // ---- Elden Ring's side ----

    /// <summary>What a sampler holds: Elden Ring's file names a layer's maps "AlbedoMap_1", "ReflectanceMap_1" and so on. The shininess maps are read by neither game.</summary>
    public static (string Role, int Layer)? SlotOf(string sampler)
    {
        if (sampler.EndsWith("_GSBlendMap_BlendEdgeTexture", StringComparison.OrdinalIgnoreCase))
            return ("edge", 0);
        return Regex.Match(sampler, @"_GSBlendMap_(Albedo|Normal|Reflectance|Shininess)Map_(\d)$", RegexOptions.IgnoreCase) is { Success: true } m
            ? (m.Groups[1].Value.ToLowerInvariant() switch { "reflectance" => "metallic", "shininess" => "unread", var role => role }, m.Groups[2].Value[0] - '0') : null;
    }

    /// <summary>The templates these MATBINs have, laid out as the shaders' inputs ask.</summary>
    public static IEnumerable<MapModelPort.MaterialTemplate> Templates(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var kind in Kinds)
        {
            var name = Shaders[kind].Matbin;
            if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(kind, matbin))
                continue;
            var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
            gx.Add(new FLVER2.GXItem("GXMD", Shaders[kind].Gxmd, Gxmd(new(kind), 1, 1, 1)));
            gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
            yield return new MapModelPort.MaterialTemplate(kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx, MapLayeredMaterials.Layout(kind));
        }
    }

    private static bool Usable(string kind, MATBIN matbin)
    {
        var (_, shader, layers, _) = Shaders[kind];
        var slots = matbin.Samplers.Select(s => SlotOf(s.Type)).ToList();
        return Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(shader, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrEmpty(matbin.SourcePath) && slots.All(s => s is not null)
            && slots.Where(s => s!.Value.Role != "unread").Select(s => s!.Value).ToHashSet()
                .SetEquals(Enumerable.Range(0, layers).SelectMany(k => new[] { ("albedo", k), ("normal", k), ("metallic", k) }).Append(("edge", 0)));
    }

    /// <summary>The GXMD data of a material: the mix's three numbers, and the walk's four.</summary>
    public static byte[] Gxmd(Look look, float k, float sharpness, float edgeScale)
    {
        (int, float[])[] mix = [(27, [k]), (28, [sharpness]), (53, [edgeScale])];
        return MapLayeredMaterials.Gxmd(CutOut(look.Kind) ? mix : [.. mix, (86, [look.Height0]), (134, [look.Height1]), (139, [look.Most]), (140, [look.Least])]);
    }

    // ---- The textures ----

    /// <summary>
    /// A DS3 texture under a name of its own: a normal map that keeps its height in alpha (every other one the port
    /// writes solid, <see cref="MapTextures.OpaqueNormal"/>, and one DS3 map can be drawn both ways), or a reflectance map, which
    /// must never be the grey stand-in a missing texture gets: that would be half a mirror.
    /// </summary>
    public sealed record Recipe(string Source, bool Height);

    /// <summary>Every such texture some ported material reads, by name.</summary>
    public static readonly ConcurrentDictionary<string, Recipe> Recipes = new(StringComparer.OrdinalIgnoreCase);

    private static string Register(Recipe recipe)
    {
        var name = "DKSp_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{recipe.Source}|{recipe.Height}".ToLowerInvariant())), 0, 6).ToLowerInvariant()
            + (recipe.Height ? "_n" : "_r");
        Recipes.TryAdd(name, recipe);
        return name;
    }

    /// <summary>The DS3 texture a recipe copies, under every name it can have.</summary>
    public static IEnumerable<string> SourceNames(Recipe recipe, MapId map) =>
        recipe.Source.Length == 0 || Ds3Surface.FlatColour(recipe.Source) is not null ? [] : MapSurfaces.SourceNames(recipe.Source, map);

    /// <summary>
    /// Makes a recipe's texture. A reflectance map DS3 doesn't have is the colour in its name, or a plain stone's 0.04. A
    /// normal map that isn't there gives null (it gets the flat stand-in every missing texture does).
    /// </summary>
    public static TPF.Texture? Build(string name, Recipe recipe, TPF.Texture? source)
    {
        if (source is not null)
            return new TPF.Texture(name, source.Format, source.Flags1, source.Bytes, TPF.TPFPlatform.PC) { Type = source.Type, Mipmaps = source.Mipmaps };
        if (recipe.Height)
            return null;
        var c = Ds3Surface.FlatColour(recipe.Source) ?? new ColorRgba32(PlainStone, PlainStone, PlainStone, 255);
        return new TPF.Texture(name, 0, 0, WeaponTextures.Encode([.. Enumerable.Repeat(new[] { c.r, c.g, c.b, (byte)255 }, 16).SelectMany(p => p)], 4, 4,
            CompressionFormat.Bc1, Bc1Srgb), TPF.TPFPlatform.PC);
    }

    // Reflectance 0.04 as DS3 writes it (sRGB), and the DXGI format of DS3's own reflectance maps.
    private const byte PlainStone = 56;
    private const int Bc1Srgb = 72;
}
