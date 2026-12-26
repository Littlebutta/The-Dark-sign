using System.Numerics;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Converts Dark Souls III map piece models (mapbnd FLVERs) into Elden Ring ones. Built on the weapon model port
/// (<see cref="ModelPort"/>), which already runs in game: Elden Ring's FLVER header, GX list and material slots come
/// from a vanilla Elden Ring model of the same kind (a legacy dungeon's map pieces, or a plain asset), geometry from
/// DS3, and each DS3 material becomes a copy of a vanilla Elden Ring MATBIN whose texture samplers name the DS3
/// textures (by bare name, as JortPob does; <see cref="MapTextures"/> puts them where Elden Ring loads them).
/// </summary>
public sealed class MapModelPort
{
    /// <summary>One new MATBIN: a copy of <see cref="Template"/> with its own textures.</summary>
    public sealed record NewMaterial(string Name, MaterialTemplate Template, string Albedo, string Normal, string? Albedo2,
        string? Normal2, Vector2 Scale = default, bool TemplateTextures = false, MapLayeredMaterials.Spec? Layers = null, string? Metal = null)
    {
        /// <summary>DS3's colour and power of an unlit material (<see cref="MapUnlitLight"/>); null leaves the template's.</summary>
        public MapUnlitLight.Look? Look { get; init; }

        /// <summary>The strength its <see cref="Look"/> is written with (<see cref="UnlitScale"/>).</summary>
        public float LookScale { get; init; } = 1;

        /// <summary>A two-layer sky dome's further textures (<see cref="MapSkyDomes"/>).</summary>
        public MapSkyDomes.Layers? Dome { get; init; }

        /// <summary>A water surface's numbers and ripples (<see cref="MapWaters"/>).</summary>
        public MapWaters.Spec? Water { get; init; }

        /// <summary>The light a one-layer surface gives off (<see cref="MapGlow"/>); its strength is in the GX list.</summary>
        public MapGlow.Map? Glow { get; init; }

        /// <summary>A window with a lit room behind it (<see cref="MapWindows"/>).</summary>
        public MapWindows.Spec? Window { get; init; }

        /// <summary>Lava (<see cref="MapLava"/>).</summary>
        public MapLava.Spec? Lava { get; init; }

        /// <summary>What the picture is multiplied with (<see cref="Enemies.ChrFur.OneColour"/>), linear.</summary>
        public Vector3? Tint { get; init; }

        /// <summary>How often DS3 repeats the normal map, where that isn't as often as the picture; null: as <see cref="Scale"/>.</summary>
        public Vector2? NormalScale { get; init; }

        /// <summary>DS3's number for the light a surface lets through (<see cref="MapTranslucency"/>).</summary>
        public float? Through { get; init; }
    }

    /// <summary>
    /// A vanilla Elden Ring map material used as a pattern, with an example of it in a FLVER: the material slot, its
    /// GX list and the vertex layout of a vanilla static mesh drawn with it. Elden Ring only draws a mesh whose
    /// vertex layout is one its material's shader accepts (JortPob ships the accepted layouts of every material as
    /// MaterialInfo.xml and builds each mesh in its material's layout), so every ported mesh is rebuilt in
    /// <see cref="Layout"/>.
    /// </summary>
    public sealed record MaterialTemplate(string Kind, string Matbin, BinderFile File, FLVER2.Material Material, FLVER2.GXList GxList,
        FLVER2.BufferLayout Layout, int Rank = 0, bool Legacy = false);

    /// <summary>The kinds of template, in the order their GX lists and layouts are written.</summary>
    public static readonly string[] Kinds = ["opaque", "edge", "alpha", "nolight", "water", "nolight-blend", "nolight-edge", "nolight-add", "nolight-opacity", "edge-plain", "plain", "lightmap",
        .. MapSurfaces.Matbins.Keys, .. MapGlow.Matbins.Keys, .. MapLayeredMaterials.Kinds, MapSlopeBlends.Kind, MapSandBlends.Kind, MapEmbers.Kind, .. MapDs3Blends.Kinds, MapWindows.Kind, MapLava.Kind, .. MapTranslucency.Matbins.Keys, MapWind.Kind, MapWind.PlainKind, MapSkyDomes.Kind, MapFarFog.TakeOffKind];

    /// <summary>The kinds the template search looks for in the template maps (water comes from <see cref="WaterBinders"/>).</summary>
    public static readonly string[] SearchedKinds = ["opaque", "edge", "alpha", "nolight"];

    /// <summary>
    /// Elden Ring map binders holding a plain water surface, tried in order for the "water" template. Elden Ring's
    /// small still water, DS3's water shader grown on (<see cref="MapWaters"/>; M[MuddyWater]: m35_00_400 in the Shunning-Grounds' 000007, a base game material, then
    /// m22_00_110 in 900004, whose MATBIN is in the DLC's allmaterial_dlc02) takes the same vertex layout as the port's other materials (position, normal, tangent, colour, UV0
    /// short, UV1) and no textures of its own (JortPob's MaterialInfo.xml); M_Water_Cheap (m12_03's 000004) is the
    /// fallback. The sea shaders (Field_sea_05, JortPob's choice for Morrowind's ocean) need eight UV channels laid
    /// out as a shoreline ring, which DS3's pools don't have.
    /// </summary>
    public static readonly (MapId Map, string Model)[] WaterBinders =
        [(new MapId(35, 0, 0, 0), "000007"), (new MapId(22, 0, 0, 0), "900004"), (new MapId(12, 3, 0, 0), "000004")];

    /// <summary>Elden Ring water shaders a DS3 water surface can be drawn with (the MATBIN's shader file name).</summary>
    /// Elden Ring writes them in brackets, as its other shaders ("M[MuddyWater]", "M[Water_Cheap]", read from the
    /// vanilla m35_00_400 and m12_00_932 MATBINs 2026-11-20). Up to the 1.0.52x build the porter looked for
    /// "M_MuddyWater", found no water template, and left every DS3 water surface out (the swamp in Farron Keep).
    private static readonly Regex WaterShader = new(@"^M(?:_|\[)(MuddyWater|Water_Cheap)\]?$", RegexOptions.IgnoreCase);

    /// <summary>
    /// What a see-through unlit material ("nolight-blend") sets in its copy of the unlit template's MATBIN: blended
    /// (g_BlendMode 2), no depth write and alpha 1/255 cut, as vanilla Elden Ring's own blended unlit map material
    /// m15_00_865 (shader M[A]_NoLight, the same as the unlit template m10_00_003; read from allmaterial 2026-11-20).
    /// </summary>
    public static readonly (string Name, object Value)[] UnlitBlendParams =
        [("g_BlendMode", 2), ("g_GX_bDisableDepthWrite", true), ("g_AlphaRef", new[] { 1, 0 })];

    /// <summary>
    /// What an alpha-tested unlit material ("nolight-edge") sets in its copy of the unlit template's MATBIN: alpha cut
    /// at 160 of 255, opaque blend and depth written, as vanilla Elden Ring's own alpha-tested unlit asset material
    /// AEG007_145 (shader M[A]_NoLight, g_BlendMode 0, g_AlphaRef [160 0]; the same cut as its _Edge foliage such as
    /// AEG001_344_leaves; read from allmaterial 2026-11-20). The unlit template m10_00_003 has g_AlphaRef [0 0]: no
    /// cut, so up to 1.0.53x every DS3 M[A]_NoLight_e card stood as a solid rectangle. DS3's far tree atlases are BC1
    /// with one-bit alpha, copied byte for byte, so the cut-out reaches the game.
    /// </summary>
    public static readonly (string Name, object Value)[] UnlitEdgeParams =
        [("g_BlendMode", 0), ("g_GX_bDisableDepthWrite", false), ("g_AlphaRef", new[] { 160, 0 })];

    /// <summary>
    /// What an additive unlit glow ("nolight-add": DS3's M[A]_add sun glow, M[A]_Add_NoLight shafts) sets in its copy of
    /// the unlit template's MATBIN: added (g_BlendMode 4), no depth write and alpha 1/255 cut, as vanilla Elden Ring's
    /// additive unlit light shafts (m11_00_900, M[LightShaft]_NoLight_Alpha: g_BlendMode 4, g_AlphaRef [1 0]) and its own
    /// legacy M[A]_add matbin (g_BlendMode 4); read from allmaterial 2026-11-25.
    /// </summary>
    public static readonly (string Name, object Value)[] UnlitAddParams =
        [("g_BlendMode", 4), ("g_GX_bDisableDepthWrite", true), ("g_AlphaRef", new[] { 1, 0 })];

    /// <summary>Sets <see cref="UnlitAddParams"/> in a MATBIN; returns the names it doesn't have.</summary>
    public static List<string> SetUnlitAdd(MATBIN matbin) => SetParams(matbin, UnlitAddParams);

    /// <summary>Sets <see cref="UnlitEdgeParams"/> in a MATBIN; returns the names it doesn't have.</summary>
    public static List<string> SetUnlitEdge(MATBIN matbin) => SetParams(matbin, UnlitEdgeParams);

    /// <summary>Sets <see cref="UnlitBlendParams"/> in a MATBIN; returns the names it doesn't have.</summary>
    public static List<string> SetUnlitBlend(MATBIN matbin) => SetParams(matbin, UnlitBlendParams);

    private static List<string> SetParams(MATBIN matbin, (string Name, object Value)[] values)
    {
        var missing = new List<string>();
        foreach (var (param, value) in values)
        {
            if (matbin.Params.FirstOrDefault(p => p.Name == param) is { } found)
                found.Value = value;
            else
                missing.Add(param);
        }
        return missing;
    }

    /// <summary>
    /// Elden Ring's own DS3-style see-through unlit material, the template for DS3's see-through sky layers
    /// (nolight-blend, nolight-add, nolight-opacity) when allmaterial ships it.
    /// <para>
    /// <b>Why (measured 2026-11-25 on 1.0.636 and Elden Ring's allmaterial, sfx and map binders):</b> up to the 1.0.63x
    /// builds those layers took the unlit map template (m10_00_003, shader M[A]_NoLight) with g_BlendMode 2 or 4, and
    /// High Wall still showed its sky_02 ring, sun glow and horizon haze as hard solid shapes, with the fade baked into
    /// the texture's alpha (#284) and with that texture as BC7 under Elden Ring's alpha format byte (#287). No vanilla
    /// model draws M[A]_NoLight blended: its one blended matbin, m15_00_865, is used by no map piece. The GX list and
    /// vertex layout were ruled out: vanilla blended unlit map materials use the same GX00 list and layout as the port
    /// (JortPob's MaterialInfo.xml, a whole-game dump of every material's GX list and layout). Elden Ring does ship
    /// DS3's own sky shader: map\matxml\M[A]_al_NoLight (shader GXFlver_Col, g_BlendMode 2, no depth write, sampler
    /// g_DiffuseTexture, the DS3 name and shader of these layers). The shader is compiled and used: vanilla effect model
    /// s83200 (S[A]_add_GXFlver, the same GXFlver_Col shader) draws with exactly DS3's sky vertex layout (position,
    /// normal, vertex colour, one short UV) and GX list (GX14 then GX20), and Eclipsesun_M[A]_al_NoLight is the same
    /// shader for Elden Ring's own eclipse sun. GXFlver_Col is DS3's "vertex colour" shader: DS3 fades these layers by
    /// the vertex colour's alpha.
    /// </para>
    /// <para>
    /// <b>What it does:</b> those kinds are written with this matbin (renamed per material), GX14/GX20 as s83200 and
    /// DS3's sky models have them (DS3's colour, power and drift: <see cref="MapUnlitLight"/>,
    /// <see cref="MapTextureDrift"/>), and DS3's layout. Cloud bands, haze and glows keep DS3's own texture, UVs and fade
    /// (vertex colour white, alpha = DS3's fade; see <see cref="MapSkyFades"/>); the soft cloud cards keep their baked
    /// texture, whose alpha holds their UV fade and masks. Without the matbin the old M[A]_NoLight path is used and the
    /// template summary in the port log says so.
    /// </para>
    /// </summary>
    public const string LegacyBlendMatbin = "M[A]_al_NoLight";

    /// <summary>The albedo sampler of Elden Ring's legacy GXFlver matbins (<see cref="LegacyBlendMatbin"/>).</summary>
    public const string LegacyAlbedoSampler = "g_DiffuseTexture";

    /// <summary>GX14 of vanilla s83200 and of DS3's m30 sky models: colour 1, 1, 1, power 1, then three zeros.</summary>
    public static byte[] LegacyGx14()
    {
        var data = new byte[28];
        for (int i = 0; i < 4; i++)
            BitConverter.GetBytes(1f).CopyTo(data, i * 4);
        return data;
    }

    /// <summary>
    /// The <see cref="LegacyBlendMatbin"/> template, or null when the matbins don't have it on GXFlver_Col with its
    /// <see cref="LegacyAlbedoSampler"/>. <paramref name="terminatorFrom"/> gives the GX list terminator (a vanilla map
    /// material's).
    /// </summary>
    public static MaterialTemplate? LegacyTemplate(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        if (!matbins.TryGetValue(LegacyBlendMatbin, out var file))
            return null;
        MATBIN matbin;
        try { matbin = MATBIN.Read(file.Bytes); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        if (!Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals("GXFlver_Col", StringComparison.OrdinalIgnoreCase)
            || !matbin.Samplers.Any(x => x.Type == LegacyAlbedoSampler) || string.IsNullOrEmpty(matbin.SourcePath))
            return null;
        var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
        gx.Add(new FLVER2.GXItem("GX14", 101, LegacyGx14()));
        gx.Add(new FLVER2.GXItem("GX20", 100, new byte[12]));
        var material = new FLVER2.Material
        {
            Name = LegacyBlendMatbin, MTD = matbin.SourcePath, GXIndex = 0, Index = 0,
            Textures = matbin.Samplers.Select(x => new FLVER2.Texture { ParamName = x.Type, Path = "" }).ToList(),
        };
        var layout = new FLVER2.BufferLayout
        {
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
            new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0),
        };
        return new MaterialTemplate("nolight-blend", LegacyBlendMatbin, file, material, gx, layout, 0, Legacy: true);
    }

    /// <summary>True when a kind keeps DS3's fade in the vertex colour alpha (drawn by <see cref="LegacyBlendMatbin"/>).</summary>
    public bool VertexFade(string kind) =>
        kind is "nolight-blend" or "nolight-add" && _templates.TryGetValue(kind, out var t) && t.Legacy;

    /// <summary>Whether DS3's soft cloud cards are drawn by the material that can move them (<see cref="MapCloudDrift"/>).</summary>
    public bool CardsDrift => _templates.TryGetValue("nolight-opacity", out var t) && t.Legacy;

    /// <summary>Whether a layer's texture may move: it is DS3's own, or one made to repeat. A baked one holds DS3's fade,
    /// which must stay where it is.</summary>
    private bool MayDrift(string kind, string? albedo) => VertexFade(kind) || kind == "nolight-opacity" && CardsDrift && MapSkyFades.Repeats(albedo);

    /// <summary>True when a water template was found.</summary>
    public bool HasWater => _templates.ContainsKey("water");

    public const string BlackMetallic = "DKS_black_m";

    /// <summary>The flat normal map a ported material uses when its DS3 material had none.</summary>
    public const string FlatNormal = "DKS_flat_n";

    private readonly Dictionary<string, MaterialTemplate> _templates;
    private readonly FLVER2 _templateFlver;
    private readonly Dictionary<string, NewMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every DS3 texture (by name) some converted material uses.</summary>
    public HashSet<string> Textures { get; } = new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<NewMaterial> Materials => _materials.Values;
    public List<string> Notes { get; } = [];

    private MapModelPort(Dictionary<string, MaterialTemplate> templates, FLVER2 templateFlver)
    {
        _templates = templates;
        _templateFlver = templateFlver;
    }

    /// <summary>
    /// The normal maps the converted materials read, with the reflectance map each is drawn with ("" = none), which
    /// decides how its gloss is converted (<see cref="Ds3Surface.Normal"/>). Of several, the first by name.
    /// </summary>
    public Dictionary<string, string> Normals { get; } = new(StringComparer.OrdinalIgnoreCase);

    private void NoteNormal(string normal, string? reflectance) => NoteNormal(Normals, normal, reflectance ?? "");

    internal static void NoteNormal(Dictionary<string, string> normals, string normal, string reflectance)
    {
        if (!normals.TryGetValue(normal, out var known) || known.Length == 0
            || (reflectance.Length > 0 && string.Compare(reflectance, known, StringComparison.OrdinalIgnoreCase) < 0))
            normals[normal] = reflectance;
    }

    /// <summary>
    /// Whether a DS3 reflectance map, by its texture path, needs a metal map in Elden Ring (<see cref="MapMasks.Shines"/>).
    /// Not set: every material keeps the plain shaders.
    /// </summary>
    public Func<string, bool>? Shines { get; set; }

    /// <summary>
    /// A DS3 texture's mean, by its path (<see cref="MapMasks.Look"/>), and the map's light: what the colour of DS3's
    /// water is made of (<see cref="MapWaters"/>).
    /// </summary>
    public Func<string, MapWaters.Texel?>? TextureLook { get; set; }
    public MapWaters.Light WaterLight { get; set; } = MapWaters.Light.Usual;

    /// <summary>What became of this port's water, for the port log.</summary>
    public MapWaters.Stats Waters { get; } = new();

    /// <summary>What <see cref="MapSurfaces"/> did to this port's materials, for the port log.</summary>
    public MapSurfaces.Stats Shine { get; } = new();

    /// <summary>What <see cref="MapGlow"/> did to this port's materials, for the port log.</summary>
    public MapGlow.Stats Glows { get; } = new();

    /// <summary>Every converted model's DS3 materials and what became of them (<see cref="MapMaterialCoverage"/>).</summary>
    public MapMaterialCoverage.Seen Seen { get; } = new();

    /// <summary>A new port with the same templates and none of this one's materials (one per map).</summary>
    public MapModelPort Fresh() => new(_templates, _templateFlver)
        { VanillaMaterials = VanillaMaterials, TemplateTextures = TemplateTextures, TintMaterials = TintMaterials, TintPlain = TintPlain, Masks = Masks, Shines = Shines,
          Lightmaps = Lightmaps, SingleUseModels = SingleUseModels, UnlitScale = UnlitScale,
          TextureLook = TextureLook, WaterLight = WaterLight };

    /// <summary>
    /// The strength of this map's unlit surfaces over DS3's light (<see cref="MapUnlitLight.Scale"/>, from the DS3 map's
    /// exposure). The High Wall's until a map sets its own: models placed on many maps (objects) keep that.
    /// </summary>
    public float UnlitScale { get; set; } = MapUnlitLight.Scale(null);

    /// <summary>The models whose parts name a fog row of their own, by model number (<see cref="MapFarFog.Pieces"/>).</summary>
    public IReadOnlyDictionary<string, MapFarFog.Piece>? FarFog { get; set; }

    /// <summary>What was done for them, for the port log.</summary>
    public MapFarFog.Stats FarFogs { get; } = new();

    /// <summary>Whether a model was drawn in a fog row of its own (its name in <see cref="FarFogs"/>).</summary>
    public bool InOwnFog(string name)
    {
        lock (_materials)
            return FarFogs.Drawn.ContainsKey(name);
    }

    /// <summary>The colours and powers DS3 draws this port's unlit materials with, for the port log.</summary>
    public MapUnlitLight.Stats Unlit { get; } = new();

    /// <summary>Which textures drift as DS3's do, for the port log.</summary>
    public MapTextureDrift.Stats Drift { get; } = new();

    /// <summary>
    /// Finds a DS3 baked lightmap by its texture path (<see cref="MapLightmaps.Find"/>), for the "lightmap" kind: a plain
    /// lit DS3 material with a per-piece lightmap is drawn with Elden Ring's two-layer blend shader (M[AMSN_V][Mb2]),
    /// its own albedo as the first layer and a near-black one (<see cref="LightmapDark"/>) as the second, mixed per
    /// vertex by how lit DS3 baked that vertex (<see cref="MapLightmaps.Mix"/>, in vertex colour 0's red, green and
    /// blue: the one channel vanilla Mb2 meshes vary, 148 meshes surveyed). Firelink's tunnel walls were flat grey
    /// without it (see <see cref="MapLightmaps"/>).
    /// </summary>
    public Func<string, MapLightmaps.Image?>? Lightmaps { get; set; }

    /// <summary>
    /// DS3 models (as <see cref="MapPorter.ModelNumber"/>) placed by exactly one map piece of the map: only their
    /// lightmap is the model's own, so only they take the "lightmap" kind (a model placed twice shares one FLVER).
    /// </summary>
    public IReadOnlySet<string>? SingleUseModels { get; set; }

    /// <summary>The second layer of a "lightmap" material: DS3's albedo where the lightmap is dark, near black.</summary>
    public const string LightmapDark = "DKS_lightmap_dark";

    /// <summary>The blend edge texture of a "lightmap" material: flat mid grey, so the mix follows the vertex value as it is.</summary>
    public const string LightmapEdge = "DKS_lightmap_edge";

    /// <summary>R5G6B5 of <see cref="LightmapDark"/>: about 0.15 of DS3's light grey wall albedo (20, 20, 20).</summary>
    public const ushort LightmapDarkRgb565 = 0x10A2;

    /// <summary>Meshes and vertices drawn with DS3's baked light (the "lightmap" kind), for the port log.</summary>
    public int LightmapMeshes, LightmapVertices, LightmapSkippedShared;

    /// <summary>Finds a DS3 blend mask by its texture path (<see cref="MapMasks.Find"/>), for two-layer materials.</summary>
    public Func<string, MapMasks.Mask?>? Masks { get; set; }

    /// <summary>
    /// Diagnostic "--tint-materials": the albedo of each DS3 material family that keeps something in vertex alpha is a
    /// colour checkerboard (<see cref="Tints"/>, <see cref="ModelPort.CheckerDxt1"/>), so one screenshot tells which
    /// family a wrong surface belongs to and whether its texture coordinates vary across it. Every other material keeps
    /// its real texture, unless <see cref="TintPlain"/>.
    /// </summary>
    public bool TintMaterials { get; set; }

    /// <summary>Diagnostic "--tint-plain" (with <see cref="TintMaterials"/>): every other DS3 material gets the teal checker too.</summary>
    public bool TintPlain { get; set; }

    /// <summary>The tint textures: name, what they mark, colour (R5G6B5).</summary>
    public static readonly (string Name, string Marks, ushort Rgb565)[] Tints =
    [
        ("DKS_tint_red", "two-layer material (_m), first layer", 0xF800),
        ("DKS_tint_magenta", "two-layer material (_m), second layer", 0xF81F),
        ("DKS_tint_green", "overlay that keeps DS3's vertex alpha fade", 0x07E0),
        ("DKS_tint_blue", "terrain blend (2m/3m/4m), first layer", 0x001F),
        ("DKS_tint_orange", "terrain blend, second layer", 0xFC00),
        ("DKS_tint_white", "terrain blend, third layer", 0xFFFF),
        ("DKS_tint_purple", "terrain blend, fourth layer", 0x801F),
        ("DKS_tint_cyan", "snow material", 0x07FF),
        ("DKS_tint_yellow", "one-layer material with vertex alpha the port ignores (grass, water, parallax...)", 0xFFE0),
        ("DKS_tint_teal", "any other material (only with --tint-plain)", 0x0410),
    ];

    /// <summary>The tint a converted DS3 material gets under <see cref="TintMaterials"/>, or null to keep its texture.</summary>
    public static string? TintFor(FLVER2.Material m, bool plain = false) => FamilyTint(m) ?? (plain ? "DKS_tint_teal" : null);

    private static string? FamilyTint(FLVER2.Material m)
    {
        var mtd = Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? ""));
        if (MapOverlays.IsTwoLayerMtd(mtd))
            return m.Name.EndsWith(MapOverlays.SecondLayerSuffix, StringComparison.Ordinal) ? "DKS_tint_magenta" : "DKS_tint_red";
        if (m.Name.EndsWith(FadeSuffix, StringComparison.Ordinal))
            return "DKS_tint_green";
        if (MapTerrainBlends.LayerCount(mtd) > 0)
            return MapTerrainBlends.LayerOf(m) switch { 1 => "DKS_tint_orange", 2 => "DKS_tint_white", 3 => "DKS_tint_purple", _ => "DKS_tint_blue" };
        if (mtd.Contains("snow", StringComparison.OrdinalIgnoreCase))
            return "DKS_tint_cyan";
        if (Regex.IsMatch(mtd, @"grass|water|_p(?![a-z])|_tr(?![a-z])", RegexOptions.IgnoreCase))
            return "DKS_tint_yellow";
        return null;
    }

    private const string FadeSuffix = "_fade";

    /// <summary>What <see cref="Ds3HalfNormals"/> did to this port's models, for the port log.</summary>
    public Ds3HalfNormals.Stats HalfNormalStats { get; } = new();

    /// <summary>
    /// FLVERs left out of a binder that kept another, drawable FLVER: they held only meshes the port can't draw
    /// (shadow casters, water, effects). For the port log.
    /// </summary>
    public int EmptyFlvers { get; private set; }

    /// <summary>What <see cref="MapTerrainBlends"/> did to this port's models, for the port log.</summary>
    public MapTerrainBlends.Stats Blends { get; } = new();

    /// <summary>What <see cref="MapSlopeBlends.Apply"/> did to this port's models, for the port log.</summary>
    public MapSlopeBlends.Stats Slopes { get; } = new();

    /// <summary>What DS3's own shaders draw: bricks and stones with depth, carpets with cut-out edges (<see cref="MapDs3Blends"/>).</summary>
    public MapDs3Blends.Stats Ds3Blends { get; } = new();

    /// <summary>What <see cref="MapSandBlends.Apply"/> did to this port's models, for the port log.</summary>
    public MapSandBlends.Stats Sands { get; } = new();

    /// <summary>What became of DS3's lit windows (<see cref="MapWindows"/>), for the port log.</summary>
    public MapWindows.Stats Windows { get; } = new();

    /// <summary>What became of DS3's embers (<see cref="MapEmbers"/>), for the port log.</summary>
    public MapEmbers.Stats Embers { get; } = new();

    /// <summary>What became of DS3's lava (<see cref="MapLava"/>), for the port log.</summary>
    public MapLava.Stats Lavas { get; } = new();

    /// <summary>What lets light through (<see cref="MapTranslucency"/>), for the port log.</summary>
    public MapTranslucency.Stats Translucent { get; } = new();

    /// <summary>What the wind bends in this port's models (<see cref="MapWind"/>), for the port log.</summary>
    public MapWind.Stats Plants { get; } = new();

    /// <summary>What <see cref="MapTerrainBlends.ApplySky"/> did to this port's models, for the port log.</summary>
    public MapTerrainBlends.SkyStats Skies { get; } = new();

    /// <summary>What <see cref="MapUnlitBlends"/> did to this port's models, for the port log.</summary>
    public MapUnlitBlends.Stats UnlitBlends { get; } = new();

    /// <summary>What <see cref="MapSkyFades"/> did to this port's models, for the port log.</summary>
    public MapSkyFades.Stats SkyFades { get; } = new();

    /// <summary>What <see cref="MapOverlays"/> did to this port's models, for the port log.</summary>
    public MapOverlays.Stats Overlays { get; } = new();

    /// <summary>
    /// Piece test "vanilla-material" (see MapPorter.PieceTest): every converted mesh keeps its template's own vanilla
    /// material, untouched (name, MATBIN and textures are Elden Ring's), so the model depends on nothing the port
    /// writes but its geometry. No MATBIN or texture is added for such a model.
    /// </summary>
    public bool VanillaMaterials { get; private init; }

    /// <summary>This port's templates with <see cref="VanillaMaterials"/> on.</summary>
    public MapModelPort WithVanillaMaterials() => new(_templates, _templateFlver) { VanillaMaterials = true, Masks = Masks };

    /// <summary>
    /// Piece test "ported-material" (see MapPorter.PieceTest): every DS3 material still becomes a MATBIN of its own
    /// (a renamed copy of its template, added to the material binder), but the copy keeps the template's vanilla
    /// textures. The model then depends on the port's MATBINs and on none of its textures.
    /// </summary>
    public bool TemplateTextures { get; private init; }

    /// <summary>This port's templates with <see cref="TemplateTextures"/> on.</summary>
    public MapModelPort WithTemplateTextures() => new(_templates, _templateFlver) { TemplateTextures = true, Masks = Masks };

    /// <summary>The MATBIN switch that keeps a material's meshes out of the shadow maps.</summary>
    public const string NoShadowParam = "g_GX_bDisableShadowCasting";

    /// <summary>"Position0:Float3 Normal0:UByte4 ..." for a vertex layout.</summary>
    public static string LayoutText(IEnumerable<FLVER.LayoutMember> layout) =>
        string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}:{m.Type}"));

    /// <summary>The vertex layouts the ported meshes are written in (one per template), as <see cref="LayoutText"/>.</summary>
    public HashSet<string> TemplateLayouts() => _templates.Values.Select(t => LayoutText(t.Layout)).ToHashSet();

    public string TemplateSummary => string.Join(", ", _templates.Select(t => $"{t.Key}={t.Value.Matbin}"));

    /// <summary>
    /// Picks material templates from vanilla Elden Ring models, earlier ones first, one per kind: "opaque" (lit, one
    /// layer), "edge" (alpha tested: foliage, grates), "alpha" (blended) and "nolight" (unlit: DS3's sky domes). Only
    /// "opaque" is required. A candidate needs a vanilla static mesh drawn with it, whose vertex layout the ported
    /// meshes take. Within a kind the lowest <see cref="Rank"/> wins (a normal-mapped shader over an albedo-only one).
    /// <paramref name="plain"/> (the piece tests' vanilla-material pieces) only takes the albedo-only opaque shader JortPob uses.
    /// <paramref name="headerFlver"/> gives the FLVER header (a map piece); the first model when null.
    /// </summary>
    public static MapModelPort Create(IReadOnlyList<FLVER2> flvers, IReadOnlyDictionary<string, BinderFile> matbins,
        FLVER2? headerFlver = null, bool plain = false)
    {
        if (flvers.Count == 0)
            throw new InvalidDataException("no Elden Ring model to copy materials from");
        var templates = new Dictionary<string, MaterialTemplate>();
        var rejected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var flver in flvers)
            foreach (var mesh in flver.Meshes)
            {
                if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count)
                    continue;
                var material = flver.Materials[mesh.MaterialIndex];
                var name = ModelPort.MatbinName(material.MTD);
                if (rejected.Contains(name) || templates.Values.Any(t => t.Matbin.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (!matbins.TryGetValue(name, out var file) || material.GXIndex < 0 || material.GXIndex >= flver.GXLists.Count
                    || StaticLayout(flver, mesh) is not { } layout)
                    continue;
                MATBIN matbin;
                try { matbin = MATBIN.Read(file.Bytes); }
                catch (Exception) { rejected.Add(name); continue; }
                if (!plain && IsLightmapTemplate(matbin, layout))
                {
                    templates.TryAdd("lightmap", new MaterialTemplate("lightmap", name, file, material, flver.GXLists[material.GXIndex], CopyLayout(layout)));
                    continue;
                }
                if (ClassifyRanked(matbin) is not { } c || (plain && (c.Kind != "opaque" || c.Rank < PlainRank)))
                {
                    rejected.Add(name);
                    continue;
                }
                // Elden Ring's albedo-only shaders (M[A]_Edge: m10_00_275; M[A]) for DS3 materials that have no normal map
                // either (M[A]_e: most tree and bush leaf cards). On the normal-mapped template with a flat stand-in normal
                // map they shone like wet glass in the sun (Devin, 2026-11-26: "trees too shiny" on every map).
                if (!plain && c.Rank == PlainRank && c.Kind is "opaque" or "edge" && PlainKind(c.Kind) is var plainKind
                    && !templates.ContainsKey(plainKind))
                {
                    templates[plainKind] = new MaterialTemplate(plainKind, name, file, material, flver.GXLists[material.GXIndex], CopyLayout(layout), c.Rank);
                }
                if (templates.TryGetValue(c.Kind, out var known) && known.Rank <= c.Rank)
                    continue;
                templates[c.Kind] = new MaterialTemplate(c.Kind, name, file, material, flver.GXLists[material.GXIndex],
                    CopyLayout(layout), c.Rank);
            }
        if (!templates.ContainsKey("opaque"))
            throw new InvalidDataException("no plain one-layer material among these models to use as a template");
        // DS3's see-through unlit layers take the unlit template with Elden Ring's blend switches (UnlitBlendParams).
        if (templates.TryGetValue("nolight", out var unlit))
        {
            templates["nolight-blend"] = unlit with { Kind = "nolight-blend" };
            // DS3's alpha-tested unlit cards: see below (they take a cut-out template, not the unlit one).
            templates["nolight-edge"] = unlit with { Kind = "nolight-edge" };
            // DS3's additive sun glows and soft cloud cards, their fade baked into a texture (MapSkyFades).
            templates["nolight-add"] = unlit with { Kind = "nolight-add" };
            templates["nolight-opacity"] = unlit with { Kind = "nolight-opacity" };
        }
        // DS3's alpha-tested unlit cards (M[A]_NoLight_e: far forest rings) take Elden Ring's cut-out template, the
        // albedo-only one (M[A]_Edge) when found. Elden Ring's M[A]_NoLight shader does not cut: with g_AlphaRef 160 set
        // in a copy of the unlit template (#246, after the one vanilla matbin that has it, AEG007_145, which no survey
        // shows cutting anything) every card still stood as a rectangle with its black cut texels showing, on 1.0.863
        // (Painted World: hundreds of boxed trees across the valley). _Edge is the shader the port's near foliage is cut
        // with on every map. The cards are lit by the map's sun and sky instead of unlit.
        if ((templates.GetValueOrDefault("edge-plain") ?? templates.GetValueOrDefault("edge")) is { } cut)
            templates["nolight-edge"] = cut with { Kind = "nolight-edge" };
        // ... unless Elden Ring ships DS3's own see-through sky material (LegacyBlendMatbin), which they then take.
        if (LegacyTemplate(matbins, templates["opaque"].GxList) is { } legacy)
        {
            templates["nolight-blend"] = legacy with { Kind = "nolight-blend" };
            templates["nolight-add"] = legacy with { Kind = "nolight-add" };
            templates["nolight-opacity"] = legacy with { Kind = "nolight-opacity" };
            templates[MapFarFog.TakeOffKind] = legacy with { Kind = MapFarFog.TakeOffKind };
        }
        // DS3's two-layer domes take DS3's own dome shader, which Elden Ring still ships (MapSkyDomes).
        if (MapSkyDomes.Template(matbins, (unlit ?? templates["opaque"]).GxList) is { } dome)
            templates[MapSkyDomes.Kind] = dome;
        // DS3's layered ground, walls and moss: Elden Ring's own two, three and four layer map materials. Its metal and wet
        // surfaces: the shaders with a metal map. What gives off light: the glowing shaders.
        if (!plain)
            foreach (var byName in MapLayeredMaterials.Templates(matbins, templates["opaque"].GxList).Concat(MapSurfaces.Templates(matbins, templates["opaque"].GxList))
                         .Concat(MapGlow.Templates(matbins, templates["opaque"].GxList)))
                templates[byName.Kind] = byName;
        // DS3's stone whose floors and ledges wear another texture (RockBlend).
        if (!plain && MapSlopeBlends.Template(matbins, templates["opaque"].GxList) is { } slope)
            templates[slope.Kind] = slope;
        // Gael's desert (SandBlend).
        if (!plain && MapSandBlends.Template(matbins, templates["opaque"].GxList) is { } sand)
            templates[sand.Kind] = sand;
        // The glowing floors and roots of the Demon Ruins (MultiBlend2_et1_em_Mask).
        if (!plain && MapEmbers.Template(matbins, templates["opaque"].GxList) is { } fire)
            templates[fire.Kind] = fire;
        // Bricks with depth and carpets with cut-out edges: DS3's own shaders, which Elden Ring still ships.
        if (!plain)
            foreach (var own in MapDs3Blends.Templates(matbins, templates["opaque"].GxList))
                templates[own.Kind] = own;
        // Irithyll's windows (Interior).
        if (!plain && MapWindows.Template(matbins, templates["opaque"].GxList) is { } window)
            templates[window.Kind] = window;
        // The lava of the Demon Ruins (FlowVertexOffset_em).
        if (!plain && MapLava.Template(matbins, templates["opaque"].GxList) is { } lava)
            templates[lava.Kind] = lava;
        // Wax, thin cloth and ash that let light through (GX05).
        if (!plain)
            foreach (var through in MapTranslucency.Templates(matbins, templates["opaque"].GxList))
                templates[through.Kind] = through;
        // What the wind bends (DS3's _grass materials).
        if (!plain)
            foreach (var plant in MapWind.Templates(matbins, templates["opaque"].GxList))
                templates[plant.Kind] = plant;
        return new MapModelPort(templates, headerFlver ?? flvers[0]);
    }

    /// <summary>True when every kind has its best template (nothing more to look for in further maps).</summary>
    public bool Complete(bool plain) =>
        plain ? _templates["opaque"].Rank == PlainRank
              : SearchedKinds.All(_templates.ContainsKey) && _templates["opaque"].Rank == 0 && _templates.ContainsKey("edge-plain")
                && _templates.ContainsKey("lightmap");

    /// <summary>
    /// Elden Ring's two-layer blend map material (shader M[AMSN_V][Mb2]: albedo and normal for layers 0 and 1, a blend
    /// edge texture, the mix in vertex colour 0) on a mesh with two vertex colours and the 8-bit blend UV, as vanilla
    /// m10_00_201 has it: the template of the "lightmap" kind.
    /// </summary>
    public static bool IsLightmapTemplate(MATBIN matbin, FLVER2.BufferLayout layout)
    {
        var shader = Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? ""));
        if (!shader.Equals("M[AMSN_V][Mb2]", StringComparison.OrdinalIgnoreCase))
            return false;
        var roles = matbin.Samplers.Select(x => LayerRole(x.Type)).Where(r => r is not null).Select(r => r!.Value).ToHashSet();
        return roles.SetEquals([("albedo", 0), ("albedo", 1), ("normal", 0), ("normal", 1)])
               && matbin.Samplers.Any(x => x.Type.EndsWith("_BlendEdge", StringComparison.OrdinalIgnoreCase))
               && layout.Count(m => m.Semantic == FLVER.LayoutSemantic.VertexColor) == 2
               && layout.Any(m => m.Semantic == FLVER.LayoutSemantic.UV && m.Type == FLVER.LayoutType.UByte4Norm);
    }

    private const int PlainRank = 2;

    /// <summary>
    /// The layout of a vanilla mesh a ported static mesh can take: one vertex buffer holding only position, normal,
    /// tangents, bitangent, colours and UVs (no bone members). Null for anything else.
    /// </summary>
    public static FLVER2.BufferLayout? StaticLayout(FLVER2 flver, FLVER2.Mesh mesh)
    {
        if (mesh.VertexBuffers.Count != 1 || mesh.VertexBuffers[0].LayoutIndex < 0 || mesh.VertexBuffers[0].LayoutIndex >= flver.BufferLayouts.Count)
            return null;
        var layout = flver.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex];
        bool ok = layout.Count > 0 && layout.All(m => m.Semantic is FLVER.LayoutSemantic.Position or FLVER.LayoutSemantic.Normal
            or FLVER.LayoutSemantic.Tangent or FLVER.LayoutSemantic.Bitangent or FLVER.LayoutSemantic.VertexColor or FLVER.LayoutSemantic.UV)
            && layout.Count(m => m.Semantic == FLVER.LayoutSemantic.Position) == 1
            && layout.Count(m => m.Semantic == FLVER.LayoutSemantic.Normal) == 1;
        return ok ? layout : null;
    }

    private static readonly Regex SamplerRole = new(@"(GSBlendMap_)?(Albedo|Normal|Metallic)Map(?:_(\d))?$", RegexOptions.IgnoreCase);

    /// <summary>
    /// What an Elden Ring sampler holds: ("albedo"|"normal"|"metallic", layer), or ("blend", n) for a terrain blend
    /// layer (GSBlendMap), null for anything else. "M_A__snp_Texture2D_0_AlbedoMap_0" is ("albedo", 0).
    /// </summary>
    public static (string Role, int Layer)? Role(string samplerType)
    {
        var m = SamplerRole.Match(samplerType ?? "");
        if (!m.Success)
            return null;
        var layer = m.Groups[3].Success ? m.Groups[3].Value[0] - '0' : 0;
        return m.Groups[1].Success ? ("blend", layer) : (m.Groups[2].Value.ToLowerInvariant(), layer);
    }

    /// <summary>
    /// <see cref="Role"/> for a two-layer material, whose layers are GSBlendMap samplers: the vanilla Mb2 template
    /// m10_00_201 names them "M_AMSN_V_Mb2__snp_Texture2D_1_GSBlendMap_AlbedoMap_0" and so on (read from
    /// m10_00_00_00_000004 on Devin's PC, reports/grey-tunnels mb2/build.log). With <see cref="Role"/> they all read as
    /// "blend", so 1.0.931 found no lightmap template on any map and carried no DS3 lightmap.
    /// </summary>
    public static (string Role, int Layer)? LayerRole(string samplerType) =>
        Role(samplerType) is { } r && r.Role == "blend" && SamplerRole.Match(samplerType ?? "") is { Success: true } m
            ? (m.Groups[2].Value.ToLowerInvariant(), r.Layer)
            : Role(samplerType);

    // Elden Ring's plain one-layer map shaders: M[A] (albedo), M[AMSN] / M[AMSN_V] (albedo, normal, with or without a
    // metallic map), each also as _Edge (alpha test), _Alpha (blend) and _NoLight. Everything else (terrain blends,
    // overlays, snow, water, grass sway, flags...) reads extra vertex channels or masks DS3 has nothing for.
    private static readonly Regex PlainShader = new(@"^M\[(A|AMSN|AMSN_V|ARSN)\](_Edge|_Alpha|_NoLight)?$", RegexOptions.IgnoreCase);

    /// <summary>"opaque", "edge", "alpha" or "nolight" for a usable Elden Ring MATBIN, null for anything else.</summary>
    public static string? Classify(MATBIN matbin) => ClassifyRanked(matbin)?.Kind;

    /// <summary>The kind and how good a template it is: 0 normal-mapped, 1 with a metallic map too, 2 albedo only.</summary>
    public static (string Kind, int Rank)? ClassifyRanked(MATBIN matbin)
    {
        // Water: its textures live in the MATBIN, so the material is used as it is (no samplers to fill).
        if (WaterShader.Match(Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? ""))) is { Success: true } w)
            return ("water", w.Groups[1].Value.Equals("MuddyWater", StringComparison.OrdinalIgnoreCase) ? 0 : 1);
        var roles = matbin.Samplers.Select(x => Role(x.Type)).Where(r => r is not null).Select(r => r!.Value).ToList();
        // Terrain blend materials (most of Elden Ring's legacy dungeon pieces) mix layers through a mask: not usable.
        if (roles.Any(r => r.Role == "blend" || r.Layer > 0) || roles.Count(r => r == ("albedo", 0)) != 1
            || roles.Count(r => r == ("normal", 0)) > 1)
            return null;
        var shader = Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? ""));
        var m = PlainShader.Match(shader);
        if (!m.Success)
            return null;
        var kind = m.Groups[2].Value.ToLowerInvariant() switch { "_edge" => "edge", "_alpha" => "alpha", "_nolight" => "nolight", _ => "opaque" };
        int rank = !roles.Contains(("normal", 0)) ? PlainRank : roles.Any(r => r.Role == "metallic") ? 1 : 0;
        return (kind, kind == "nolight" ? 0 : rank);
    }

    /// <summary>
    /// The kind of Elden Ring material a DS3 material maps to, from its MTD name: "opaque", "edge" (alpha tested:
    /// _e, _Alp, Edge), "alpha" (blended: _al), "nolight" (unlit: sky domes), or "none" for what an opaque surface
    /// can't stand in for (additive glows, fog cards, shadow-only casters, water, multiply layers), or
    /// "nolight-blend" for an unlit see-through layer (M[A]_al_NoLight: the cloud bands, haze and far mountain rings
    /// around DS3's skies, see <see cref="MapUnlitBlends"/>). "none" meshes are left out of the model until those
    /// materials are ported. Unlit layers whose shape comes from opacity masks (M[A]_al_m_NoLight_Opacity: a cloud
    /// card's albedo is a solid square, two scrolling mask textures cut the cloud out of it) stay "none": Elden Ring's
    /// unlit map shader reads one albedo texture, so they would stand in the sky as solid squares.
    /// </summary>
    public static string Ds3Kind(FLVER2.Material material)
    {
        // "_Decal" at the end of a DS3 name is no decal lying on another surface: it says this surface can take blood
        // (all 25 such materials are the plain shaders' "_Bloody" versions, whose g_BloodMaskTexture only a fight fills).
        // Up to 12-24 the port took the word for what it says and left them out: the hanging cloths of the Painted World,
        // banners, and objects made of nothing else.
        var mtd = Regex.Replace(Path.GetFileNameWithoutExtension(ItemText.Leaf(material.MTD ?? "")), "_Decal$", "", RegexOptions.IgnoreCase);
        bool noLight = mtd.Contains("NoLight", StringComparison.OrdinalIgnoreCase);
        // A water surface (M[ARSN]_Water_3normaltet in Firelink, M[ARSN]_Water_DL on the High Wall); not waterfalls,
        // which are flowing cards with their own textures.
        if (Regex.IsMatch(mtd, @"water(?!fall)", RegexOptions.IgnoreCase) && !Regex.IsMatch(mtd, @"_add|_mul|sfx", RegexOptions.IgnoreCase))
            return "water";
        // DS3's unlit additive glows (M[A]_add: High Wall's and Lothric Castle's sun glow m30_00_sky_06_a in the sky
        // piece m009000; M[A]_Add_NoLight light shafts): added, with their vertex fade baked in (MapSkyFades).
        if (Regex.IsMatch(mtd, @"^M\[A\]_add$|^M\[A\]_Add_NoLight$", RegexOptions.IgnoreCase))
            return "nolight-add";
        // DS3's moon (M[A]_al_Moon: the Cathedral's, a flat disc glowing red at 31 times its colour): the same unlit shader
        // as M[A]_al_NoLight (GXFlver_Col, blended), though its name doesn't say so. Lit, it was a dark disc.
        if (Regex.IsMatch(mtd, @"^M\[A\]_al_Moon$", RegexOptions.IgnoreCase))
            return "nolight-blend";
        // DS3's lit rooms behind glass (M[Interior]: 37 materials on 594 placed pieces in Irithyll): the picture is the
        // material's emissive map, it has no albedo. They take Elden Ring's own shader of that name (MapWindows, KindFor);
        // without it, the picture unlit and flat (see Ds3Texture). Up to 12-21 they were "opaque" and kept the lit
        // template's albedo, AET210_040_a, which no map's binder holds.
        if (IsInterior(mtd))
            return "nolight";
        // The gauze curtains of a bed in Irithyll (M[Veil]_Add_cloth, o373015): a lit, thin cloth that DS3 adds to what is
        // behind it. Elden Ring's lit map materials can't add; blended by its own alpha it is as thin, and hides a little.
        if (Regex.IsMatch(mtd, @"^M\[Veil\]", RegexOptions.IgnoreCase))
            return "alpha";
        if (Regex.IsMatch(mtd, @"_add|fog|shadow|_mul|water|sfx|ghost", RegexOptions.IgnoreCase))
            return "none";
        if (Regex.IsMatch(mtd, @"_al(?![a-z])", RegexOptions.IgnoreCase))
            return !noLight ? "alpha"
                : !mtd.Contains("Opacity", StringComparison.OrdinalIgnoreCase) ? "nolight-blend"
                : "nolight-opacity";
        // An alpha-tested unlit card (M[A]_NoLight_e: the far forest rings of the Painted World, Irithyll and the Ringed
        // City, a tree atlas whose one-bit alpha cuts the trees out). Up to 1.0.53x it was "nolight" (no cut) and each
        // card stood as a grey rectangle: the Painted World's "cloud tower" (m002110, enkei_70).
        if (noLight && Regex.IsMatch(mtd, @"_e(?![a-z])|_alp|edge", RegexOptions.IgnoreCase))
            return "nolight-edge";
        if (noLight)
            return "nolight";
        // Fur (C[Fur], 17 of DS3's objects) is cards of strands their picture cuts out, though the name doesn't say so.
        if (Regex.IsMatch(mtd, @"_e(?![a-z])|_alp|edge", RegexOptions.IgnoreCase) || Enemies.ChrModel.IsFur(mtd))
            return "edge";
        return "opaque";
    }

    /// <summary>The albedo-only counterpart of a lit kind: "edge" -> "edge-plain", "opaque" -> "plain".</summary>
    public static string PlainKind(string kind) => kind == "edge" ? "edge-plain" : "plain";

    /// <summary>
    /// <see cref="Ds3Kind"/>, but a lit DS3 material with no normal map takes Elden Ring's albedo-only template of
    /// its kind when one was found (see <see cref="Create"/>).
    /// </summary>
    public string KindFor(FLVER2.Material material)
    {
        var kind = Ds3Kind(material);
        if (kind == "nolight" && _templates.ContainsKey(MapSkyDomes.Kind) && MapSkyDomes.Is(material))
            return MapSkyDomes.Kind;
        if (kind == "nolight" && _templates.ContainsKey(MapWindows.Kind) && MapWindows.Is(material))
            return MapWindows.Kind;
        if (kind == "opaque" && _templates.ContainsKey(MapLava.Kind) && MapLava.Is(material))
            return MapLava.Kind;
        if (kind == "edge" && MapWind.Is(material.MTD) && Ds3Texture(material, "albedo") is not null
            && (Ds3Texture(material, "normal") is null ? MapWind.PlainKind : MapWind.Kind) is var plant && _templates.ContainsKey(plant))
            return plant;
        return kind is "opaque" or "edge" && Ds3Texture(material, "normal") is null && _templates.ContainsKey(PlainKind(kind))
            ? PlainKind(kind) : kind;
    }

    /// <summary>
    /// <see cref="KindFor(FLVER2.Material)"/>, on the shader with a metal map when the material shines
    /// (<see cref="MapSurfaces"/>): bronze, iron, wet mud, glazed tile; on a glowing one, metal map or not, when it gives off
    /// light (<see cref="MapGlow"/>).
    /// </summary>
    private string KindFor(FLVER2.Material material, Func<string, bool>? shines, MapGlow.Map? glow)
    {
        var kind = KindFor(material);
        if (glow is not null && kind is "opaque" or "plain" && Ds3Texture(material, "albedo") is not null)
        {
            if (glow.Blooms && _templates.ContainsKey(MapGlow.BloomKind))
                return MapGlow.BloomKind;
            if (_templates.ContainsKey(MapGlow.Kind))
                return MapGlow.Kind;
        }
        return shines is not null && _templates.ContainsKey(kind + MapSurfaces.MetalSuffix) && Ds3Texture(material, "albedo") is not null
               && MapSurfaces.Reflectance(material) is { } r && shines(r.Path) ? kind + MapSurfaces.MetalSuffix : kind;
    }

    /// <summary>The kind that lets light through (<see cref="MapTranslucency"/>) for a plain one, when Elden Ring's materials have it.</summary>
    private string? TranslucentKind(string kind) => MapTranslucency.For(kind) is { } own && _templates.ContainsKey(own) ? own : null;

    /// <summary>The template a DS3 kind is drawn with: its own, else opaque; a blended one with no template is left out.</summary>
    private MaterialTemplate? TemplateFor(string kind) =>
        kind == "none" ? null
        : _templates.TryGetValue(kind, out var t) ? t
        : kind is "alpha" or "water" or "nolight-blend" or "nolight-edge" or "nolight-add" or "nolight-opacity" ? null
        : _templates["opaque"];

    /// <summary>
    /// A DS3 material's texture for a role. Plain materials name them g_DiffuseTexture / g_BumpmapTexture; multi-layer
    /// ones (M[ARSN]_2m/3m/4m: most ground and walls) name them "..._GSBlendMap_AlbedoMap_0" / "..._NormalMap_0", and
    /// their first layer is what the one-layer Elden Ring material shows.
    /// </summary>
    public static FLVER2.Texture? Ds3Texture(FLVER2.Material m, string role)
    {
        // A painted window view's picture is its emissive map; its normal map shapes a lit surface it is not drawn as.
        if (IsInterior(Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? ""))))
            return role == "albedo"
                ? m.Textures.FirstOrDefault(t => t.ParamName.EndsWith("EmissiveMap_0", StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0)
                : null;
        var (plain, layered) = role == "albedo" ? ("g_DiffuseTexture", "AlbedoMap_0") : ("g_BumpmapTexture", "NormalMap_0");
        return m.Textures.FirstOrDefault(t => t.ParamName == plain && t.Path.Length > 0)
               ?? m.Textures.FirstOrDefault(t => t.ParamName.EndsWith(layered, StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0);
    }

    /// <summary>DS3's window view shader (M[Interior].mtd), by the MTD's name without folder or extension.</summary>
    private static bool IsInterior(string mtd) => mtd.StartsWith("M[Interior]", StringComparison.OrdinalIgnoreCase);

    // What the converted models of this map hold, for the report's "load:" line (see LoadSummary).
    private long _models, _meshes, _vertices, _triangles, _lodFaceSets, _modelBytes;

    /// <summary>
    /// What the game has to hold and draw for this map's pieces: models, meshes, vertices, full detail triangles,
    /// and how many lower detail triangle lists DS3 shipped inside the models (drawn where the PartsDrawParam row
    /// switches detail by distance, <see cref="MapDrawParams.LodRow"/>; see <see cref="Lods"/>).
    /// </summary>
    public string LoadSummary =>
        $"{_models} models, {_meshes} meshes, {_vertices:N0} vertices, {_triangles:N0} triangles at full detail "
        + $"({_lodFaceSets} lower detail triangle lists from DS3), {_modelBytes / 1048576.0:F0} MB of model data";

    private void Count(FLVER2 flver, int bytes)
    {
        long vertices = 0, triangles = 0, lods = 0;
        foreach (var mesh in flver.Meshes)
        {
            vertices += mesh.Vertices.Count;
            foreach (var set in mesh.FaceSets)
            {
                if (set.Flags == FLVER2.FaceSet.FSFlags.None)
                    triangles += set.TriangleStrip ? Math.Max(0, set.Indices.Count - 2) : set.Indices.Count / 3;
                else if ((set.Flags & (FLVER2.FaceSet.FSFlags.LodLevel1 | FLVER2.FaceSet.FSFlags.LodLevel2)) != 0)
                    lods++;
            }
        }
        Interlocked.Increment(ref _models);
        Interlocked.Add(ref _meshes, flver.Meshes.Count);
        Interlocked.Add(ref _vertices, vertices);
        Interlocked.Add(ref _triangles, triangles);
        Interlocked.Add(ref _lodFaceSets, lods);
        Interlocked.Add(ref _modelBytes, bytes);
    }

    /// <summary>Models (DS3 model numbers) whose every FLVER carries DS3's lower detail lists in every mesh (<see cref="MapLod"/>).</summary>
    public HashSet<string> LodModels { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What <see cref="MapLod.Complete"/> found in this map's models.</summary>
    public MapLod.Stats Lods { get; } = new();

    /// <summary>Meshes left out of the converted models, by DS3 material type ("M[A]_Add_NoLight" -> 12).</summary>
    public Dictionary<string, int> LeftOut { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// One mesh of a DS3 map piece model, for the piece report: its DS3 material type, the kind it was drawn as
    /// ("none" when left out), its size and the albedo texture it shows. Min and Max are its box in the model's own
    /// space (zero for a mesh with no vertices), which <see cref="MapStandIns"/> places in the map.
    /// </summary>
    public sealed record MeshInfo(string Mtd, string Kind, int Vertices, Vector3 Size, string Albedo)
    {
        public Vector3 Min { get; init; }
        public Vector3 Max { get; init; }
    }

    /// <summary>Every converted model's meshes by model number ("000052"), left-out meshes included.</summary>
    public Dictionary<string, List<MeshInfo>> ModelMeshes { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal static List<MeshInfo> Describe(FLVER2 flver)
    {
        var list = new List<MeshInfo>();
        foreach (var mesh in flver.Meshes)
        {
            var m = mesh.MaterialIndex >= 0 && mesh.MaterialIndex < flver.Materials.Count ? flver.Materials[mesh.MaterialIndex] : null;
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            foreach (var v in mesh.Vertices)
            {
                min = Vector3.Min(min, v.Position);
                max = Vector3.Max(max, v.Position);
            }
            var albedo = m is null ? null : Ds3Texture(m, "albedo");
            list.Add(new MeshInfo(
                m is null ? "(no material)" : Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? "")),
                m is null ? "none" : Ds3Kind(m), mesh.Vertices.Count, mesh.Vertices.Count == 0 ? Vector3.Zero : max - min,
                albedo is null ? "" : Path.GetFileNameWithoutExtension(ItemText.Leaf(albedo.Path)))
            {
                Min = mesh.Vertices.Count == 0 ? Vector3.Zero : min,
                Max = mesh.Vertices.Count == 0 ? Vector3.Zero : max,
            });
        }
        return list;
    }

    /// <summary>Converts every FLVER in a DS3 mapbnd; the binder layout comes from the host's template binder.</summary>
    /// <param name="parsed">The binder's FLVERs already read, in binder order (so they aren't read twice).</param>
    public BND4 ConvertBinder(BND4 ds3, BND4 hostTemplate, MapId ds3Id, MapId erId, string modelNumber, MapId? hostId = null,
                              IReadOnlyList<FLVER2>? parsed = null)
    {
        var templateFile = hostTemplate.Files.First(f => FLVER2.Is(f.Bytes));
        var folder = ModelFolder(templateFile, erId, modelNumber, hostId);

        var files = new List<BinderFile>();
        var emptyFlvers = new List<string>();
        bool allLod = true;
        int index = 0;
        foreach (var file in ds3.Files.Where(f => FLVER2.Is(f.Bytes)))
        {
            var flver = parsed is not null && index < parsed.Count ? parsed[index] : FLVER2.Read(file.Bytes);
            index++;
            var described = Describe(flver);
            lock (ModelMeshes)
            {
                if (!ModelMeshes.TryGetValue(modelNumber, out var known))
                    ModelMeshes[modelNumber] = known = [];
                known.AddRange(described);
            }
            var ds3Leaf = ItemText.Leaf(file.Name);
            var leaf = ds3Leaf.Replace(ds3Id.ToString(), erId.ToString(), StringComparison.OrdinalIgnoreCase);
            ConvertFlver(flver, ds3Id, modelNumber);
            if (flver.Meshes.Count == 0)
            {
                // A FLVER of its own that holds only what the port can't draw (DS3 gives many trees, cages and
                // hanging corpses a second FLVER with just their M[Shadow] caster): that FLVER is left out, not the
                // whole binder. Up to 1.0.383 it took the drawable FLVER with it (354 trees in Undead Settlement).
                emptyFlvers.Add(ds3Leaf);
                continue;
            }
            // As vanilla map pieces have them: the one node named after the model under its Elden Ring map ID, and
            // the materials numbered as Elden Ring numbers them (a repeated material keeps its first number).
            if (flver.Nodes.Count == 1)
                flver.Nodes[0].Name = leaf[..leaf.IndexOf('.')];
            FlverMaterialNumbers.Apply(flver);
            // DS3's lower detail lists, completed so the model can switch to them (MapLod).
            var lod = MapLod.Complete(flver);
            Lods.Add(lod.HasLod, lod);
            allLod &= lod.HasLod;
            // The template's file ID (200 in every vanilla map piece binder), not a count from 0.
            // One vertex buffer per mesh: DS3's two-buffer meshes made Elden Ring's ray tracing flicker (ChrModel.OneVertexBuffer).
            Enemies.ChrModel.OneVertexBuffer(flver);
            // A sky's see-through layers, in a model of their own that is drawn after it (MapSkyLayers).
            if (MapSkyDraw.IsDome(described, RadiusOf(described) ?? 0) && MapSkyLayers.TakeOut(flver, KindOf) is { } skyLayers)
                lock (SkyLayers)
                {
                    if (!SkyLayers.TryGetValue(modelNumber, out var taken))
                        SkyLayers[modelNumber] = taken = [];
                    taken.Add(skyLayers);
                }
            var written = flver.Write();
            Count(flver, written.Length);
            files.Add(new BinderFile(templateFile.Flags, templateFile.ID + files.Count, folder + leaf, written));
        }
        if (files.Count == 0)
            throw new InvalidDataException("only effect, water or shadow meshes, which have no Elden Ring material yet");
        if (allLod)
            lock (LodModels)
                LodModels.Add(modelNumber);
        if (emptyFlvers.Count > 0)
            lock (_materials)
                EmptyFlvers += emptyFlvers.Count;
        return LikeTemplate(hostTemplate, files);
    }

    /// <summary>The see-through layers taken out of each sky (<see cref="MapSkyLayers"/>), by the sky's model number.</summary>
    public Dictionary<string, List<FLVER2>> SkyLayers { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The binder of a sky's layers (<see cref="SkyLayers"/>) under their own model number.</summary>
    public BND4 SkyLayerBinder(string sky, string modelNumber, BND4 hostTemplate, MapId erId, MapId? hostId = null)
    {
        var templateFile = hostTemplate.Files.First(f => FLVER2.Is(f.Bytes));
        var folder = ModelFolder(templateFile, erId, modelNumber, hostId);
        return LikeTemplate(hostTemplate, SkyLayers[sky].Select((flver, i) =>
        {
            var name = $"{erId}_{modelNumber}" + (i == 0 ? "" : $"_{i}");
            if (flver.Nodes.Count == 1)
                flver.Nodes[0].Name = name;
            return new BinderFile(templateFile.Flags, templateFile.ID + i, folder + name + ".flver", flver.Write());
        }).ToList());
    }

    /// <summary>The template kind a converted mesh was written with, told by its vertex layout (one per kind).</summary>
    public string KindOf(FLVER2.Mesh converted) => Kinds.Where(_templates.ContainsKey).ElementAt(converted.VertexBuffers[0].LayoutIndex);

    /// <summary>Half the diagonal of the box round a model's meshes, or null for a model with none.</summary>
    public static float? RadiusOf(IEnumerable<MeshInfo> meshes)
    {
        var drawn = meshes.Where(m => m.Vertices > 0).ToList();
        return drawn.Count == 0 ? null : Vector3.Distance(drawn.Select(m => m.Min).Aggregate(Vector3.Min), drawn.Select(m => m.Max).Aggregate(Vector3.Max)) / 2;
    }

    /// <summary>A binder with these files and everything else as the host's template binder has it.</summary>
    private static BND4 LikeTemplate(BND4 hostTemplate, List<BinderFile> files) => new()
    {
        Version = hostTemplate.Version,
        Format = hostTemplate.Format,
        BigEndian = hostTemplate.BigEndian,
        BitBigEndian = hostTemplate.BitBigEndian,
        Unicode = hostTemplate.Unicode,
        Extended = hostTemplate.Extended,
        Unk04 = hostTemplate.Unk04,
        Unk05 = hostTemplate.Unk05,
        Files = files,
    };

    /// <summary>
    /// Converts a DS3 object model (obj/oNNNNNN.objbnd) in place into a model an Elden Ring asset can draw, with the
    /// same materials, textures and vertex layouts as the ported map pieces. Objects differ from map pieces in one
    /// way: their meshes hang off several nodes (a chandelier's arms, a door's leaves). A DS3 mesh that isn't
    /// skinned keeps each vertex in the space of the node its NormalW names, so every vertex is first moved into
    /// model space (<see cref="BakeNodes"/>) and the mesh then sits on the root like a map piece's. Skinned meshes
    /// (cloth, chains) are already in model space; on a still object they are drawn in their rest pose, on a moving
    /// one each vertex follows its heaviest bone (<see cref="KeepNodes"/>). Nodes and dummy points stay, so
    /// effects, prompts and ladders still find their dummy polys.
    /// </summary>
    /// <param name="keepNodes">For an object that moves (a door, a lift, a lever, see <see cref="ObjectPort"/>): its
    /// meshes stay on DS3's nodes, so each part follows the bone of the same name when the object's animation plays
    /// (<see cref="KeepNodes"/>), instead of being baked into one rigid model.</param>
    /// <param name="shines">As <see cref="Shines"/>, for this object: DS3's objects carry their own reflectance maps.</param>
    /// <param name="view">How the maps it stands in show it (<see cref="MapObjectViews"/>): the strength of its unlit
    /// surfaces, and for far scenery the fog row DS3 gives it.</param>
    /// <returns>A note when <paramref name="keepNodes"/> could not keep every vertex on its node, else null.</returns>
    /// <param name="name">What <see cref="Seen"/> knows the object by; null leaves it out.</param>
    public string? ConvertObject(FLVER2 flver, MapId ds3Id, bool keepNodes = false, Func<string, bool>? shines = null, MapObjectViews.View? view = null, string? name = null)
    {
        int riding = 0;
        Dictionary<FLVER.Vertex, int>? nodes = keepNodes ? KeepNodes(flver, out riding) : null;
        if (!keepNodes)
            BakeNodes(flver);
        // The vertices now stand in the root's space (BakeNodes), whose own place comes before the part's. Those of an
        // object that moves stand in many nodes' spaces: no far scenery does.
        if (view?.Fog is { } fog)
            view = view with { Fog = keepNodes ? null : flver.Nodes.Count == 0 ? fog : fog with { Place = WorldTransforms(flver)[0] * fog.Place } };
        var mtds = flver.Materials.Select(m => Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? ""))).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        ConvertFlver(flver, ds3Id, shines: shines, view: view, seenAs: name);
        if (flver.Meshes.Count == 0)
            throw new InvalidDataException(mtds.Count == 0 ? "no mesh at all: DS3 shows only their effects or moves other things by them"
                : $"only meshes no Elden Ring material fits yet ({string.Join(", ", mtds)})");
        for (int i = 0; i < flver.Materials.Count; i++)
            flver.Materials[i].Index = i;
        if (nodes is null)
            return null;
        var note = RestoreNodes(flver, nodes);
        if (riding > 0)
            note = (note is null ? "" : note + "; ") + $"{riding} skinned vertices follow the bone they are weighted to most";
        return note;
    }

    /// <summary>
    /// The node each vertex was on before the conversion (<see cref="KeepNodes"/>), kept beside the vertex itself so a
    /// copy made on the way (a two-layer mesh's second layer, a vertex cut in on a layer boundary) can be given its
    /// source's node (<see cref="CarryNode"/>). Up to 1.0.877 such vertices fell to node 0: on DS3's drifting Dreg Heap
    /// buildings (o502080) 268,397 of them, drawn as streaks hundreds of metres long (2026-12-01).
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FLVER.Vertex, System.Runtime.CompilerServices.StrongBox<int>> VertexNodes = new();

    /// <summary>Gives a copy of a vertex the node its source was recorded on, when it was.</summary>
    public static void CarryNode(FLVER.Vertex from, FLVER.Vertex to)
    {
        if (!ReferenceEquals(from, to) && VertexNodes.TryGetValue(from, out var node))
            VertexNodes.AddOrUpdate(to, new System.Runtime.CompilerServices.StrongBox<int>(node.Value));
    }

    /// <summary>
    /// Makes NormalW a plain node number on meshes whose normal is stored as Half4 (DS3's layered materials, _2m and
    /// _3m): there W is a half float (raw 16384 = node 2, 18560 = node 9) which SoulsFormats hands over as the raw 16
    /// bits. Read raw it named no node, so the vertex fell back to its mesh's node: 96,400 vertices of o502080 stood
    /// on the wrong building (2026-12-01; decoded, the model's box equals its header box). Safe to call twice.
    /// </summary>
    public static int DecodeHalfNodes(FLVER2 flver)
    {
        int decoded = 0;
        foreach (var mesh in flver.Meshes)
        {
            bool half = mesh.VertexBuffers.Any(b => b.LayoutIndex >= 0 && b.LayoutIndex < flver.BufferLayouts.Count
                && flver.BufferLayouts[b.LayoutIndex].Any(m => m.Semantic == FLVER.LayoutSemantic.Normal && m.Type == FLVER.LayoutType.Half4));
            if (!half)
                continue;
            foreach (var v in mesh.Vertices)
                for (int i = 0; i < v.NormalWs.Count; i++)
                {
                    int raw = v.NormalWs[i];
                    if (raw is >= 0 and <= 255)
                        continue;
                    float value = (float)BitConverter.UInt16BitsToHalf(unchecked((ushort)raw));
                    if (float.IsFinite(value) && value >= 0 && value <= 255 && value == MathF.Round(value))
                    {
                        v.NormalWs[i] = (int)value;
                        decoded++;
                    }
                }
        }
        return decoded;
    }

    /// <summary>
    /// The node each vertex of an object hangs off, before the conversion flattens the meshes. A DS3 object mesh that
    /// isn't skinned keeps each vertex in the space of the node its NormalW names (through the mesh's bone list when
    /// it has one), and Elden Ring's own moving assets do the same: the door AEG219_000 is one mesh with no bone list
    /// whose leaf's 5,600 vertices carry NormalW 1, its node "Model_AEG219_000_01", the skeleton bone the open/close
    /// animation turns. So every mesh becomes a plain one on node 0 with NormalW = the vertex's node, which
    /// <see cref="RestoreNodes"/> writes back after the vertex layouts are rebuilt.
    /// <para>A skinned mesh is in model space, its vertices weighted to bones. Until 2026-11-20 it stayed on the root
    /// in its rest pose, so a lift whose platform is skinned (the Undead Settlement tower's) had its floor rise while
    /// the platform stayed on screen where it started. Now each skinned vertex rides the bone it is weighted to most:
    /// it is moved into that node's rest space and named by it, like an unskinned vertex. A platform, a cage or a
    /// counterweight weighted wholly to one bone moves exactly; a vertex shared between bones (a chain link) follows
    /// its heaviest one. <paramref name="riding"/> counts the skinned vertices that now follow a bone.</para>
    /// </summary>
    public static Dictionary<FLVER.Vertex, int> KeepNodes(FLVER2 flver) => KeepNodes(flver, out _);

    public static Dictionary<FLVER.Vertex, int> KeepNodes(FLVER2 flver, out int riding)
    {
        riding = 0;
        DecodeHalfNodes(flver);
        var result = new Dictionary<FLVER.Vertex, int>(ReferenceEqualityComparer.Instance);
        var world = WorldTransforms(flver);
        var inverse = new Matrix4x4?[world.Length];
        Matrix4x4 Inverse(int node)
        {
            if (inverse[node] is { } known)
                return known;
            var m = Matrix4x4.Invert(world[node], out var inv) ? inv : Matrix4x4.Identity;
            inverse[node] = m;
            return m;
        }
        foreach (var mesh in flver.Meshes)
        {
            foreach (var v in mesh.Vertices)
            {
                int node = 0;
                if (mesh.UseBoneWeights)
                {
                    node = HeaviestNode(mesh, v, flver.Nodes.Count);
                    if (node < 0)
                        node = 0;
                    else
                        riding++;
                    var m = node < world.Length ? Inverse(node) : Matrix4x4.Identity;
                    if (!m.IsIdentity)
                    {
                        v.Position = Vector3.Transform(v.Position, m);
                        v.Normal = SafeNormal(Vector3.TransformNormal(v.Normal, m), v.Normal);
                        for (int t = 0; t < v.Tangents.Count; t++)
                        {
                            var tangent = v.Tangents[t];
                            var xyz = new Vector3(tangent.X, tangent.Y, tangent.Z);
                            v.Tangents[t] = new Vector4(SafeNormal(Vector3.TransformNormal(xyz, m), xyz), tangent.W);
                        }
                    }
                    // The weights are spent: the vertex now hangs off one node, as an unskinned one does.
                    for (int i = 0; i < 4; i++)
                    {
                        v.BoneIndices[i] = 0;
                        v.BoneWeights[i] = 0;
                    }
                }
                else
                {
                    int index = v.NormalWs.Count > 0 ? v.NormalWs[0] : 0;
                    node = index >= 0 && index < mesh.BoneIndices.Count ? mesh.BoneIndices[index] : index;
                    if (node < 0 || node >= flver.Nodes.Count)
                        node = mesh.NodeIndex >= 0 && mesh.NodeIndex < flver.Nodes.Count ? mesh.NodeIndex : 0;
                }
                result[v] = node;
                VertexNodes.AddOrUpdate(v, new System.Runtime.CompilerServices.StrongBox<int>(node));
            }
            mesh.UseBoneWeights = false;
            mesh.NodeIndex = 0;
            mesh.BoneIndices = [];
        }
        return result;
    }

    /// <summary>
    /// The node a skinned vertex is weighted to most: its bone slot through the mesh's bone list when it has one, else
    /// the node itself (DS3 FLVERs, 0x20014). -1 when no weight names a node of the model.
    /// </summary>
    public static int HeaviestNode(FLVER2.Mesh mesh, FLVER.Vertex v, int nodeCount)
    {
        int best = -1;
        float weight = 0;
        for (int i = 0; i < 4; i++)
        {
            float w = v.BoneWeights[i];
            int slot = v.BoneIndices[i];
            int node = mesh.BoneIndices.Count > 0 ? (slot >= 0 && slot < mesh.BoneIndices.Count ? mesh.BoneIndices[slot] : -1) : slot;
            if (w > weight && node >= 0 && node < nodeCount)
            {
                weight = w;
                best = node;
            }
        }
        return best;
    }

    /// <summary>
    /// Puts back the node <see cref="KeepNodes"/> recorded on every vertex and sizes each mesh's culling box from the
    /// rest pose (the vertices are in their nodes' spaces, not the model's). Returns a note when a vertex was lost
    /// track of (a mesh split into copies) or the layout can't hold the node number.
    /// </summary>
    public static string? RestoreNodes(FLVER2 flver, Dictionary<FLVER.Vertex, int> nodes)
    {
        int lost = 0;
        var world = WorldTransforms(flver);
        foreach (var mesh in flver.Meshes)
        {
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            foreach (var v in mesh.Vertices)
            {
                if (!nodes.TryGetValue(v, out var node))
                {
                    // A copy made during the conversion carries its source's node (CarryNode).
                    if (VertexNodes.TryGetValue(v, out var carried))
                        node = carried.Value;
                    else
                    {
                        lost++;
                        node = 0;
                    }
                }
                if (node > 255)
                    throw new InvalidDataException($"node {node}: a vertex can only name nodes 0-255");
                if (v.NormalWs.Count == 0)
                    v.NormalWs.Add(node);
                else
                    v.NormalWs[0] = node;
                var p = node < world.Length ? Vector3.Transform(v.Positions[0], world[node]) : v.Positions[0];
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            if (mesh.Vertices.Count > 0)
                mesh.BoundingBox = flver.Header.Version >= 0x2001A
                    ? new FLVER2.Mesh.BoundingBoxes { Min = (max - min) / 2, Max = Vector3.Zero, Unk = (max + min) / 2 }
                    : new FLVER2.Mesh.BoundingBoxes { Min = min, Max = max };
        }
        return lost == 0 ? null : $"{lost} vertices lost their node (made new during the conversion); they stay on the root";
    }

    /// <summary>Each node's rest transform in model space.</summary>
    public static Matrix4x4[] WorldTransforms(FLVER2 flver)
    {
        var world = new Matrix4x4[flver.Nodes.Count];
        var done = new bool[flver.Nodes.Count];
        Matrix4x4 World(int i, int depth)
        {
            if (i < 0 || i >= world.Length || depth > 64)
                return Matrix4x4.Identity;
            if (done[i])
                return world[i];
            var local = flver.Nodes[i].ComputeLocalTransform();
            var parent = flver.Nodes[i].ParentIndex;
            world[i] = parent >= 0 && parent < world.Length && parent != i ? local * World(parent, depth + 1) : local;
            done[i] = true;
            return world[i];
        }
        for (int i = 0; i < world.Length; i++)
            World(i, 0);
        return world;
    }

    /// <summary>
    /// Moves every vertex of the model into model space and makes every mesh a plain unskinned one. Returns how many
    /// meshes had vertices on a node other than an untransformed one.
    /// </summary>
    public static int BakeNodes(FLVER2 flver)
    {
        DecodeHalfNodes(flver);
        var world = new Matrix4x4[flver.Nodes.Count];
        var done = new bool[flver.Nodes.Count];
        Matrix4x4 World(int i, int depth = 0)
        {
            if (i < 0 || i >= world.Length || depth > 64)
                return Matrix4x4.Identity;
            if (done[i])
                return world[i];
            var local = flver.Nodes[i].ComputeLocalTransform();
            var parent = flver.Nodes[i].ParentIndex;
            world[i] = parent >= 0 && parent < world.Length && parent != i ? local * World(parent, depth + 1) : local;
            done[i] = true;
            return world[i];
        }
        // The root is where an unskinned mesh ends up; were it transformed, everything is expressed relative to it.
        var rootInverse = Matrix4x4.Identity;
        if (flver.Nodes.Count > 0 && !World(0).IsIdentity && !Matrix4x4.Invert(World(0), out rootInverse))
            rootInverse = Matrix4x4.Identity;

        int moved = 0;
        foreach (var mesh in flver.Meshes)
        {
            if (!mesh.UseBoneWeights)
            {
                bool any = false;
                foreach (var v in mesh.Vertices)
                {
                    int index = v.NormalWs.Count > 0 ? v.NormalWs[0] : 0;
                    int node = index >= 0 && index < mesh.BoneIndices.Count ? mesh.BoneIndices[index] : index;
                    if (node < 0 || node >= flver.Nodes.Count)
                        node = mesh.NodeIndex;
                    var m = World(node) * rootInverse;
                    if (m.IsIdentity)
                        continue;
                    any = true;
                    v.Position = Vector3.Transform(v.Position, m);
                    v.Normal = SafeNormal(Vector3.TransformNormal(v.Normal, m), v.Normal);
                    for (int t = 0; t < v.Tangents.Count; t++)
                    {
                        var tangent = v.Tangents[t];
                        var xyz = SafeNormal(Vector3.TransformNormal(new Vector3(tangent.X, tangent.Y, tangent.Z), m), new Vector3(tangent.X, tangent.Y, tangent.Z));
                        v.Tangents[t] = new Vector4(xyz, tangent.W);
                    }
                    var b = SafeNormal(Vector3.TransformNormal(new Vector3(v.Bitangent.X, v.Bitangent.Y, v.Bitangent.Z), m), new Vector3(v.Bitangent.X, v.Bitangent.Y, v.Bitangent.Z));
                    v.Bitangent = new Vector4(b, v.Bitangent.W);
                }
                if (any)
                    moved++;
            }
            // Either way the mesh is now a rigid one on the root (MakeStatic then clears its node references).
            mesh.UseBoneWeights = false;
            mesh.NodeIndex = 0;
            mesh.BoneIndices = [];
            foreach (var v in mesh.Vertices)
                for (int i = 0; i < v.NormalWs.Count; i++)
                    v.NormalWs[i] = 0;
        }
        return moved;
    }

    private static Vector3 SafeNormal(Vector3 v, Vector3 fallback)
    {
        var length = v.Length();
        return length > 1e-6f && float.IsFinite(length) ? v / length : fallback;
    }

    /// <summary>The folder a model's FLVER sits in inside its binder: the template's, renamed to the new model.</summary>
    private static string ModelFolder(BinderFile templateFile, MapId erId, string modelNumber, MapId? hostId)
    {
        var templateLeaf = ItemText.Leaf(templateFile.Name);
        var folder = templateFile.Name[..^templateLeaf.Length];
        var templateStem = templateLeaf[..templateLeaf.IndexOf('.')];
        // The folder can itself name the template model ("...\m45_00_00_00_000100\sib\").
        folder = folder.Replace(templateStem, $"{erId}_{modelNumber}", StringComparison.OrdinalIgnoreCase);
        if (hostId is { } host && host != erId)
            folder = folder.Replace(host.ToString(), erId.ToString(), StringComparison.OrdinalIgnoreCase);
        return folder;
    }

    /// <summary>
    /// Piece test "vanilla-model" (see MapPorter.PieceTest): the host's own vanilla map piece binder under another
    /// model's name. The FLVER's bytes are Elden Ring's, untouched; only the file's name inside the binder changes.
    /// </summary>
    public static BND4 VanillaBinder(BND4 hostTemplate, MapId erId, string modelNumber, MapId? hostId = null)
    {
        var templateFile = hostTemplate.Files.First(f => FLVER2.Is(f.Bytes));
        var name = ModelFolder(templateFile, erId, modelNumber, hostId) + $"{erId}_{modelNumber}.flver";
        return LikeTemplate(hostTemplate, [new BinderFile(templateFile.Flags, templateFile.ID, name, templateFile.Bytes)]);
    }

    /// <summary>
    /// A copy of the template's header with the model's own bounding box: sharing the object would give every model the
    /// last one's.
    /// </summary>
    private void TakeErHeader(FLVER2 flver)
    {
        var h = _templateFlver.Header;
        flver.Header = new FLVER2.FLVERHeader
        {
            BigEndian = h.BigEndian, Version = h.Version, Unicode = h.Unicode, Unk4A = h.Unk4A, Unk4B = h.Unk4B,
            Unk4C = h.Unk4C, Unk5C = h.Unk5C, Unk5D = h.Unk5D, Unk68 = h.Unk68, SpecialModifier = h.SpecialModifier,
            Unk74 = h.Unk74, BoundingBoxMin = flver.Header.BoundingBoxMin, BoundingBoxMax = flver.Header.BoundingBoxMax,
        };
    }

    /// <summary>
    /// A model with nothing to draw, as Elden Ring's own fog walls are (AEG099_001: no mesh, only dummy points): DS3's
    /// nodes and dummy points in Elden Ring's file version, with a bounding box round the points where DS3 gives none.
    /// </summary>
    public void ConvertInvisible(FLVER2 flver)
    {
        flver.Meshes.Clear();
        flver.Materials.Clear();
        flver.GXLists.Clear();
        flver.BufferLayouts.Clear();
        TakeErHeader(flver);
        MakeStatic(flver);
        flver.Skeletons = new FLVER2.SkeletonSet { BaseSkeleton = Bones(flver), AllSkeletons = Bones(flver) };
        var (min, max) = (flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax);
        bool Sane(float a, float b) => a < b && Math.Max(Math.Abs(a), Math.Abs(b)) < 100_000;
        if (Sane(min.X, max.X) && Sane(min.Y, max.Y) && Sane(min.Z, max.Z))
            return;
        var world = WorldTransforms(flver);
        var points = flver.Dummies.Select(d => d.ParentBoneIndex >= 0 && d.ParentBoneIndex < world.Length ? Vector3.Transform(d.Position, world[d.ParentBoneIndex]) : d.Position)
            .DefaultIfEmpty(Vector3.Zero).ToList();
        flver.Header.BoundingBoxMin = points.Aggregate(Vector3.Min) - Vector3.One;
        flver.Header.BoundingBoxMax = points.Aggregate(Vector3.Max) + Vector3.One;
    }

    /// <summary>
    /// Whether a model was refused (<see cref="ConvertObject(FLVER2, MapId, bool, Func{string, bool}, MapObjectViews.View)"/>)
    /// because it has no mesh, or none in a material Elden Ring has.
    /// </summary>
    public static bool NothingToDraw(Exception ex) => ex is InvalidDataException
        && (ex.Message.StartsWith("only ", StringComparison.Ordinal) || ex.Message.StartsWith("no mesh at all", StringComparison.Ordinal));

    /// <param name="model">The map piece's model number ("000080"), to find its placements in <see cref="OverlayBacking"/>; null for objects.</param>
    /// <param name="shines">As <see cref="Shines"/>, for this model alone.</param>
    /// <param name="view">An object's own look (<see cref="ConvertObject"/>); null takes this map's.</param>
    /// <param name="seenAs">What <see cref="Seen"/> knows the model by, when not by <paramref name="model"/>.</param>
    private void ConvertFlver(FLVER2 flver, MapId ds3Id, string? model = null, Func<string, bool>? shines = null, MapObjectViews.View? view = null, string? seenAs = null)
    {
        seenAs ??= model;
        var before = seenAs is null ? null : new MapMaterialCoverage.Before(flver);
        var read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The piece tests and the tints write no texture of their own over DS3's.
        shines = VanillaMaterials || TemplateTextures || TintMaterials ? null : shines ?? Shines;
        TakeErHeader(flver);
        MakeStatic(flver);
        // Terrain blends' half-float normals, while the DS3 vertex layouts still say which meshes have them.
        {
            var stats = new Ds3HalfNormals.Stats();
            Ds3HalfNormals.Fix(flver, stats);
            HalfNormalStats.Add(stats);
        }
        // Layered materials that stay whole on Elden Ring's layered shaders (MapLayeredMaterials). The piece tests that
        // write no material of their own keep one layer per mesh.
        var layered = new MapLayeredMaterials.Plan(VanillaMaterials || TemplateTextures ? [] : _templates.Keys)
            { GlowScale = TintMaterials ? 0 : view?.UnlitScale ?? UnlitScale, TextureLook = TextureLook, Ds3Stats = Ds3Blends };
        // Two-layer materials, while the DS3 materials and vertex colours are still there.
        HashSet<FLVER2.Mesh> keepAlpha;
        {
            var stats = new MapOverlays.Stats();
            keepAlpha = MapOverlays.Apply(flver, stats, Masks, layered);
            Overlays.Add(stats);
        }
        // DS3's mirror floors and faded shores, while DS3's vertex colours are still there.
        MapWaters.Prepare(flver, keepAlpha);
        if (!VanillaMaterials && !TemplateTextures)
            MapWindows.Prepare(flver, m => KindFor(m) == MapWindows.Kind);
        // Terrain blends: whole, or one mesh per layer it shows (the weights are still in DS3's vertex layout here).
        {
            var stats = new MapTerrainBlends.Stats();
            MapTerrainBlends.Apply(flver, stats, layered);
            Blends.Add(stats);
        }
        MapSlopeBlends.Apply(flver, Slopes, layered);
        MapSandBlends.Apply(flver, Sands, layered);
        MapDs3Blends.Apply(flver, Ds3Blends, layered);
        // Sky domes: both layers under DS3's own dome shader (MapSkyDomes). Without it in Elden Ring's materials, the
        // layer that covers most of each dome mesh (the weights are still in DS3's vertex layout here).
        var domeWeights = new Dictionary<FLVER2.Mesh, int>();
        {
            var stats = new MapTerrainBlends.SkyStats();
            foreach (var mesh in flver.Meshes.Where(x => x.MaterialIndex >= 0 && x.MaterialIndex < flver.Materials.Count
                                                         && KindFor(flver.Materials[x.MaterialIndex]) == MapSkyDomes.Kind))
                domeWeights[mesh] = MapTerrainBlends.WeightEntry(flver, mesh);
            stats.Blended = domeWeights.Count;
            MapTerrainBlends.ApplySky(flver, stats, domeWeights.ContainsKey);
            Skies.Add(stats);
        }
        // DS3's see-through sky layers, while DS3's colours and UVs are here: under Elden Ring's legacy sky material
        // the cloud bands and glows keep DS3's vertex fade; the rest get their fade baked into a texture (MapSkyFades).
        // A layer too wide to bake keeps the old half-visible cut (MapUnlitBlends).
        {
            var fadeStats = new MapSkyFades.Stats();
            var tooWide = MapSkyFades.Apply(flver, fadeStats, VertexFade, keepAlpha, CardsDrift, Masks);
            SkyFades.Add(fadeStats);
            var stats = new MapUnlitBlends.Stats();
            keepAlpha.UnionWith(MapUnlitBlends.Apply(flver, stats, tooWide));
            UnlitBlends.Add(stats);
        }
        if (TintMaterials)
            // A material shared by a faded overlay and a solid mesh: the overlay gets its own copy, so it can be told apart.
            foreach (var mesh in keepAlpha)
            {
                var m = flver.Materials[mesh.MaterialIndex];
                var name = m.Name + FadeSuffix;
                int index = flver.Materials.FindIndex(x => x.Name == name);
                if (index < 0)
                {
                    flver.Materials.Add(new FLVER2.Material { Name = name, MTD = m.MTD, GXIndex = m.GXIndex, Index = m.Index,
                        Textures = m.Textures.Select(t => new FLVER2.Texture(t.ParamName, t.Path, t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C)).ToList() });
                    index = flver.Materials.Count - 1;
                }
                mesh.MaterialIndex = index;
            }
        var ds3Layouts = flver.BufferLayouts.ToList();
        flver.Skeletons = new FLVER2.SkeletonSet { BaseSkeleton = Bones(flver), AllSkeletons = Bones(flver) };

        // One GX list and one vertex layout per template kind, in a fixed order.
        // An unlit material adds a GX list of its own, with its colour (MapUnlitLight), further down.
        var kinds = Kinds.Where(_templates.ContainsKey).ToList();
        var ds3GxLists = flver.GXLists;
        flver.GXLists = kinds.Select(k => _templates[k].GxList).ToList();
        flver.BufferLayouts = kinds.Select(k => CopyLayout(_templates[k].Layout)).ToList();

        // What gives off light by itself (the layered materials have theirs in their spec).
        var glows = new Dictionary<FLVER2.Material, MapGlow.Map>(ReferenceEqualityComparer.Instance);
        if (!VanillaMaterials && !TemplateTextures && !TintMaterials)
            foreach (var m in flver.Materials.Where(m => !layered.Materials.ContainsKey(m)))
                if (MapGlow.Of(m, ds3GxLists, TextureLook) is { } glow)
                    glows[m] = glow;

        if (shines is not null)
            foreach (var (m, spec) in layered.Materials.ToList())
                if (spec.Ds3 is not null)
                    continue; // Its shader makes metal from DS3's reflectance maps itself.
                else if (!spec.Glows)
                    layered.Materials[m] = MapSurfaces.Shine(spec, shines, _templates.ContainsKey("blend" + spec.Layers.Count + MapSurfaces.MetalSuffix), Shine);
                else if (spec.Layers.Any(l => l.Reflectance is not null && shines(l.Reflectance)))
                    Interlocked.Increment(ref Glows.Dull);

        // What lets light through, while DS3's vertex colours and GX lists are still there. DS3's distant copies of a map (9xxxxx)
        // stand where no lamp reaches, and most hold no more than their exporter's white.
        string KindOf(FLVER2.Material m) => KindFor(m, shines, glows.GetValueOrDefault(m));
        var through = VanillaMaterials || TemplateTextures || TintMaterials || model?.StartsWith('9') == true ? [] : MapTranslucency.Apply(flver,
            (mesh, m) => !mesh.UseBoneWeights && !keepAlpha.Contains(mesh) && !layered.Materials.ContainsKey(m) && TranslucentKind(KindOf(m)) is not null, ds3GxLists, Translucent);
        MaterialTemplate? TemplateOf(FLVER2.Material m) => through.ContainsKey(m) ? _templates[TranslucentKind(KindOf(m))!] : TemplateFor(KindOf(m));

        // Meshes whose DS3 material nothing here can draw are left out (see Ds3Kind).
        var meshTemplates = new Dictionary<FLVER2.Mesh, MaterialTemplate>();
        var dropped = new List<string>();
        foreach (var mesh in flver.Meshes.ToList())
        {
            var m = mesh.MaterialIndex >= 0 && mesh.MaterialIndex < flver.Materials.Count ? flver.Materials[mesh.MaterialIndex] : null;
            if (m is not null && layered.Materials.TryGetValue(m, out var mixed))
                meshTemplates[mesh] = _templates[mixed.Kind];
            else if (m is not null && TemplateOf(m) is { } t)
                meshTemplates[mesh] = t;
            else
            {
                flver.Meshes.Remove(mesh);
                dropped.Add(m is null ? "(no material)" : Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? "")));
            }
        }

        // Only the materials a remaining mesh uses are kept, so a left-out mesh adds no MATBIN and no texture.
        var used = flver.Meshes.Select(mesh => mesh.MaterialIndex).Distinct().OrderBy(i => i).ToList();
        flver.Materials = used.Select(i => flver.Materials[i]).ToList();
        foreach (var mesh in flver.Meshes)
            mesh.MaterialIndex = used.IndexOf(mesh.MaterialIndex);

        // DS3's baked light, while the DS3 materials and the lightmap UVs are still there (see Lightmaps).
        var lightmapped = LightmapMixes(flver, meshTemplates, ds3Id, model);
        foreach (var mesh in lightmapped.Mixes.Keys)
            meshTemplates[mesh] = _templates["lightmap"];

        // Far scenery in a fog row of its own (MapFarFog): an unlit piece is made stronger by what Elden Ring's fog hides.
        MapFarFog.Plan? farFog = null;
        var fogName = view?.Name ?? model;
        if (fogName is not null && (view is not null ? view.Fog : FarFog?.GetValueOrDefault(fogName)) is { } farPiece && !VanillaMaterials && !TemplateTextures && _templates.ContainsKey(MapFarFog.TakeOffKind))
        {
            farFog = MapFarFog.Of(farPiece, flver.Meshes.SelectMany(x => x.Vertices).Select(v => v.Position).ToList(),
                lit: !meshTemplates.Values.Any(t => MapUnlitLight.Applies(t.Kind)));
            if (farFog is null && farPiece.RowId > 0)
                lock (_materials)
                    FarFogs.Kept.Add(fogName);
        }
        float ownScale = view?.UnlitScale ?? UnlitScale, unlitScale = ownScale * (farFog?.Lift ?? 1);
        var made = new Dictionary<FLVER2.Material, NewMaterial>(ReferenceEqualityComparer.Instance);

        // Binders convert in parallel; the shared material table, texture list and notes are changed under a lock.
        lock (_materials)
        {
        foreach (var d in dropped)
            LeftOut[d] = LeftOut.GetValueOrDefault(d) + 1;
        foreach (var m in flver.Materials)
        {
            if (layered.Materials.TryGetValue(m, out var spec))
            {
                foreach (var name in spec.Embers is { } fire ? MapEmbers.Reads(fire) : [])
                    MapMaterialCoverage.Read(read, name);
                foreach (var name in spec.Layers.SelectMany(l => new[] { l.Albedo, l.Normal, l.Glow?.Texture }).Append(spec.Edge).Append(spec.Sand?.Detail.Name).Append(spec.Sand?.Shape.Name).Concat(spec.Ds3 is null ? [] : spec.Layers.Select(l => l.Metal)))
                    MapMaterialCoverage.Read(read, name);
                ConvertLayered(flver, m, spec, ds3Id);
                continue;
            }
            var template = lightmapped.Materials.Contains(m) ? _templates["lightmap"] : TemplateOf(m) ?? _templates["opaque"];
            var kind = template.Kind;
            if (kind == MapWaters.Kind && !VanillaMaterials && !TemplateTextures && ConvertWater(flver, m, template, ds3GxLists, ds3Id, kinds.IndexOf(kind), read) is { } wet)
            {
                made[m] = wet;
                continue;
            }
            if (kind == MapWindows.Kind && !VanillaMaterials && !TemplateTextures)
            {
                made[m] = ConvertWindow(m, template, ds3GxLists, ds3Id, kinds.IndexOf(kind), ownScale, read);
                continue;
            }
            if (kind == MapLava.Kind && !VanillaMaterials && !TemplateTextures)
            {
                made[m] = ConvertLava(m, template, ds3GxLists, ds3Id, kinds.IndexOf(kind), ownScale, read);
                continue;
            }
            // Water whose DS3 numbers can't be read is Elden Ring's own material as it is.
            if (VanillaMaterials || kind == MapWaters.Kind)
            {
                if (kind == MapWaters.Kind)
                    Interlocked.Increment(ref Waters.AsVanilla);
                var vanilla = template.Material;
                m.Name = vanilla.Name;
                m.MTD = vanilla.MTD;
                m.GXIndex = kinds.IndexOf(kind);
                m.Textures = vanilla.Textures
                    .Select(t => new FLVER2.Texture(t.ParamName, t.Path, t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C))
                    .ToList();
                continue;
            }

            static string? NameOf(FLVER2.Texture? t) => t is null ? null : Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path));
            var albedoTexture = Ds3Texture(m, "albedo");
            var albedo = NameOf(albedoTexture);
            if (TintMaterials && TintFor(m, TintPlain) is { } tint)
                albedo = tint;
            var normal = NameOf(Ds3Texture(m, "normal"));
            MapMaterialCoverage.Read(read, albedo);
            MapMaterialCoverage.Read(read, normal);
            var reflectance = NameOf(MapSurfaces.Reflectance(m));
            string? metal = null;
            var glow = glows.GetValueOrDefault(m);
            if (glow is not null && !MapGlow.Is(kind))
            {
                Glows.Without.AddOrUpdate(kind, 1, (_, n) => n + 1);
                glow = null;
            }
            else if (glow is not null)
            {
                Glows.Took(kind, glow);
                MapMaterialCoverage.Read(read, glow.Texture);
            }
            if (kind.EndsWith(MapSurfaces.MetalSuffix, StringComparison.Ordinal)
                || kind == MapGlow.Kind && shines is not null && MapSurfaces.Reflectance(m) is { } shine && shines(shine.Path))
            {
                var recipe = MapSurfaces.Register(albedo!, reflectance!);
                Shine.Pair(recipe);
                Interlocked.Increment(ref Shine.Metal);
                (albedo, metal) = (recipe.ColourName, recipe.MetalName);
            }
            var scale = albedoTexture?.TilingScale ?? Vector2.One;
            if (scale.X <= 0 || scale.Y <= 0)
                scale = Vector2.One;
            // The grain of a floor board can repeat more often than its picture (g_BumpmapTexture has a tiling of its own).
            Vector2? normalScale = kind is not "lightmap" && Ds3Texture(m, "normal")?.TilingScale is { X: > 0, Y: > 0 } tiles && tiles != scale ? tiles : null;
            var tinted = Enemies.ChrFur.OneColour(m, ds3GxLists, path => TextureLook?.Invoke(path)?.Colour);
            if (albedo is null)
                Notes.Add($"{ItemText.Leaf(m.MTD)} ({m.Name}) has no albedo texture; it keeps the template's");
            if (!TemplateTextures)
                foreach (var t in new[] { albedo, normal, metal, glow?.Texture })
                    if (t is not null)
                        Textures.Add(t);
            if (!TemplateTextures && normal is not null)
                NoteNormal(normal, reflectance);

            // DS3's colour and power of an unlit surface, and a dome's further textures.
            MapUnlitLight.Look? look = null;
            if (MapUnlitLight.Applies(kind))
            {
                look = MapUnlitLight.Read(ds3GxLists, m);
                if (look is null)
                    Unlit.Without.Add(albedo ?? m.Name);
                else
                    Unlit.Looks[$"{albedo ?? m.Name} ({kind})"] = look.Value;
                look ??= MapUnlitLight.Look.Plain;
            }
            var layers = kind == MapSkyDomes.Kind ? MapSkyDomes.LayersOf(m) : null;
            if (layers is not null && !TemplateTextures)
                foreach (var t in layers.Names)
                    Textures.Add(t);

            float? light = MapTranslucency.Is(kind) ? through[m] : null;
            // The unlit kinds share one template MATBIN; a cut-out card is its own material even on a shared texture.
            var key = string.Join("|", template.Kind is "nolight-edge" ? template.Matbin + "#edge"
                : template.Kind is "nolight-blend" or "nolight-add" or "nolight-opacity" ? template.Matbin + "#" + template.Kind : template.Matbin, albedo, normal, scale.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                scale.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                      + (look is { } l ? $"|{l.Key}*{unlitScale.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}" : "") + (layers is null ? "" : "|" + layers.Key) + (glow is null ? "" : $"|{glow.Key}|{metal}")
                      + (light is { } lets ? "|through" + lets.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "")
                      + (normalScale is { } grain ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"|normal*{grain.X:R},{grain.Y:R}") : "")
                      + (tinted is { } coat ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"|tint{coat.X:R},{coat.Y:R},{coat.Z:R}") : "");
            if (!_materials.TryGetValue(key, out var material))
            {
                // Named from what it holds, not from the order binders converted in, so every build names it the same.
                // A DS3 material with no normal map (sky domes, some foliage) gets a flat one, not the template's own.
                material = new NewMaterial($"DKS_{ds3Id.Digits}_{StableHash(key)}", template, albedo ?? "", normal ?? FlatNormal,
                    kind == "lightmap" ? LightmapDark : null, kind == "lightmap" ? normal ?? FlatNormal : null, scale, TemplateTextures, Metal: metal)
                    { Look = look, LookScale = unlitScale, Dome = layers, Glow = glow, Through = light, NormalScale = normalScale, Tint = tinted };
                _materials[key] = material;
            }

            made[m] = material;
            var tm = template.Material;
            var drift = MapTextureDrift.Of(ds3GxLists, m);
            bool cardStands = kind == "nolight-opacity" && !MayDrift(kind, albedo) && MapTextureDrift.CardDrifts(MapUnlitLight.ParamsOf(ds3GxLists, m));
            m.Name = material.Name;
            m.MTD = ReplaceStem(tm.MTD, template.Matbin, material.Name);
            if (look is { } own)
            {
                var list = kind == MapSkyDomes.Kind
                    ? MapSkyDomes.GxList(template.GxList, MapUnlitLight.ParamsOf(ds3GxLists, m))
                    : MapUnlitLight.GxList(template.GxList, own, unlitScale);
                if (drift != Vector2.Zero && MayDrift(kind, albedo) && MapTextureDrift.Write(list, drift))
                {
                    Drift.Drifts[$"{albedo ?? m.Name} ({kind})"] = drift;
                    drift = Vector2.Zero;
                }
                flver.GXLists.Add(list);
                m.GXIndex = flver.GXLists.Count - 1;
            }
            else if (glow is not null)
            {
                flver.GXLists.Add(MapGlow.GxList(template, glow, ownScale));
                m.GXIndex = flver.GXLists.Count - 1;
            }
            else
                m.GXIndex = kinds.IndexOf(kind);
            if (drift != Vector2.Zero || cardStands)
                Drift.Still[kind] = Drift.Still.GetValueOrDefault(kind) + 1;
            m.Textures = tm.Textures
                .Select(t => new FLVER2.Texture(t.ParamName, "", t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C))
                .ToList();
        }
        }

        if (before is not null)
            Seen.Add(seenAs!, before.After(mesh => meshTemplates.GetValueOrDefault(mesh)?.Kind, read));

        // Every mesh in its material's vertex layout, with the culling box Elden Ring reads.
        foreach (var mesh in flver.Meshes)
        {
            var template = meshTemplates[mesh];
            if (template.Kind == MapSkyDomes.Kind)
            {
                MapSkyDomes.Conform(mesh, kinds.IndexOf(template.Kind), domeWeights.GetValueOrDefault(mesh, -1));
                SetBoundingBox(mesh, flver.Header.Version);
                continue;
            }
            // How far the wind bends each vertex, from DS3's second UV. Far scenery stands still: its fog copies would not follow.
            var levers = !MapWind.IsKind(template.Kind) ? null : farFog is null ? MapWind.Levers(mesh, flver.Header.BoundingBoxMax.Y - flver.Header.BoundingBoxMin.Y) : new float[mesh.Vertices.Count];
            var lavaShares = template.Kind == MapLava.Kind ? MapLava.Shares(mesh) : null;
            var sourceLayouts = mesh.VertexBuffers.Where(b => b.LayoutIndex >= 0 && b.LayoutIndex < ds3Layouts.Count)
                .SelectMany(b => ds3Layouts[b.LayoutIndex]).ToList();
            Conform(mesh, template.Layout, kinds.IndexOf(template.Kind), sourceLayouts, keepAlpha.Contains(mesh), template.Legacy,
                lightmapped.Mixes.GetValueOrDefault(mesh));
            if (template.Kind == MapWaters.Kind && made.GetValueOrDefault(flver.Materials[mesh.MaterialIndex])?.Water is { } water)
                MapWaters.HoldBack(mesh, water.Fit.Hold);
            if (layered.Meshes.TryGetValue(mesh, out var weights))
                MapLayeredMaterials.WriteWeights(mesh, template.Kind, weights);
            if (levers is not null)
            {
                MapWind.Write(mesh, levers);
                Plants.Took(levers, MapWind.BackSides(mesh));
            }
            if (lavaShares is not null)
                MapLava.Write(mesh, lavaShares);
            SetBoundingBox(mesh, flver.Header.Version);
        }
        if (farFog is not null)
            AddFogCopies(flver, farFog, meshTemplates, made, kinds, ds3Id, fogName!, ownScale);
    }

    /// <summary>
    /// The copies of each mesh that draw DS3's own fog row on it (<see cref="MapFarFog"/>): DS3's two fogs, then the black one
    /// that takes Elden Ring's off. A see-through mesh gets the take-off alone, through its own texture and fade.
    /// </summary>
    private void AddFogCopies(FLVER2 flver, MapFarFog.Plan plan, Dictionary<FLVER2.Mesh, MaterialTemplate> templates,
        Dictionary<FLVER2.Material, NewMaterial> made, List<string> kinds, MapId ds3Id, string model, float unlitScale)
    {
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        int Slot(string kind, string albedo, Vector2 scale, MapUnlitLight.Look look, Vector2 drift = default)
        {
            var template = _templates[kind];
            var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{template.Matbin}#{kind}|{albedo}|{scale.X:R}|{scale.Y:R}|{look.Key}*{unlitScale:R}");
            var slotKey = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{key}|{drift.X:R}|{drift.Y:R}");
            if (slots.TryGetValue(slotKey, out int slot))
                return slot;
            NewMaterial? material;
            lock (_materials)
            {
                if (!_materials.TryGetValue(key, out material))
                    _materials[key] = material = new NewMaterial($"DKS_{ds3Id.Digits}_{StableHash(key)}", template, albedo, FlatNormal, null, null, scale)
                        { Look = look, LookScale = unlitScale };
                if (albedo != MapFarFog.White)
                    Textures.Add(albedo);
            }
            var list = MapUnlitLight.GxList(template.GxList, look, unlitScale);
            if (drift != Vector2.Zero)
                MapTextureDrift.Write(list, drift);
            flver.GXLists.Add(list);
            flver.Materials.Add(new FLVER2.Material
            {
                Name = material.Name, MTD = ReplaceStem(template.Material.MTD, template.Matbin, material.Name), GXIndex = flver.GXLists.Count - 1,
                Textures = template.Material.Textures.Select(t => new FLVER2.Texture(t.ParamName, "", t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C)).ToList(),
            });
            return slots[slotKey] = flver.Materials.Count - 1;
        }

        Matrix4x4.Invert(plan.Piece.Place, out var toModel);
        var eye = Vector3.Transform(plan.Piece.Eye, toModel);
        int added = 0;
        void Copy(FLVER2.Mesh mesh, string kind, int slot, int step, Func<int, float> alpha)
        {
            var copy = MapOverlays.Copy(mesh);
            for (int i = 0; i < copy.Vertices.Count; i++)
            {
                var v = copy.Vertices[i];
                v.Positions = [Vector3.Lerp(v.Position, eye, MapFarFog.Closer * step)];
                v.Colors = [new FLVER.VertexColor(alpha(i), 1f, 1f, 1f)];
                v.UVs = [v.UVs.Count > 0 ? v.UVs[0] : Vector3.Zero];
                v.Tangents.Clear();
            }
            copy.MaterialIndex = slot;
            copy.VertexBuffers = [new FLVER2.VertexBuffer(kinds.IndexOf(kind))];
            SetBoundingBox(copy, flver.Header.Version);
            flver.Meshes.Add(copy);
            added++;
        }

        foreach (var mesh in flver.Meshes.ToList())
        {
            var template = templates[mesh];
            if (template.Kind == "water")
                continue;
            bool seeThrough = template.Kind is "nolight-blend" or "nolight-add" or "nolight-opacity" or "alpha" or "edge" or "edge-plain" or "nolight-edge" or MapTranslucency.EdgeKind || MapWind.IsKind(template.Kind) || MapDs3Blends.CutOut(template.Kind);
            int step = 0;
            foreach (var cover in seeThrough ? [] : plan.Covers(mesh.Vertices.Select(v => v.Position).ToList(), lit: !MapUnlitLight.Applies(template.Kind)))
            {
                float strongest = Math.Max(cover.Colour.X, Math.Max(cover.Colour.Y, cover.Colour.Z));
                // Three digits of colour: meshes of one piece share a material.
                static float Short(float v) => MathF.Round(v, 3);
                var c = strongest > 0 ? cover.Colour / strongest : Vector3.Zero;
                Copy(mesh, "nolight-blend", Slot("nolight-blend", MapFarFog.White, Vector2.One, new MapUnlitLight.Look(new Vector3(Short(c.X), Short(c.Y), Short(c.Z)), Short(strongest))),
                    ++step, i => cover.Shares[i]);
            }
            var own = made.GetValueOrDefault(flver.Materials[mesh.MaterialIndex]);
            if (seeThrough && own is null)
                continue;
            var fades = seeThrough ? mesh.Vertices.Select(MapOverlays.Alpha).ToArray() : null;
            // A drifting layer's take-off drifts with it.
            Copy(mesh, MapFarFog.TakeOffKind, Slot(MapFarFog.TakeOffKind, seeThrough ? own!.Albedo : MapFarFog.White,
                seeThrough && own!.Scale != default ? own.Scale : Vector2.One, new MapUnlitLight.Look(Vector3.Zero, 0),
                seeThrough && MayDrift(template.Kind, own!.Albedo) ? MapTextureDrift.Of(flver.GXLists, flver.Materials[mesh.MaterialIndex]) : default), Math.Max(2, step + 1), i => fades?[i] ?? 1);
        }
        lock (_materials)
            FarFogs.Add(model, plan, added);
    }

    /// <summary>
    /// Turns a DS3 material into its layered Elden Ring one (called under the material lock): the shared MATBIN entry, every
    /// texture it reads, and a GX list of its own, which is where the two-layer shader reads DS3's blend numbers.
    /// </summary>
    private void ConvertLayered(FLVER2 flver, FLVER2.Material m, MapLayeredMaterials.Spec spec, MapId ds3Id)
    {
        if (TintMaterials)
            spec = spec with { Layers = spec.Layers.Select(l => l with { Albedo = l.Tint }).ToList() };
        var template = _templates[spec.Kind];
        foreach (var layer in spec.Layers)
        {
            Textures.Add(layer.Albedo);
            if (layer.Metal is not null)
                Textures.Add(layer.Metal);
            if (layer.Glow is { } glow)
                Textures.Add(glow.Texture);
            if (layer.Normal is null)
                continue;
            Textures.Add(layer.Normal);
            // The sand's own have no gloss to convert.
            if (!MapSandBlends.Recipes.ContainsKey(layer.Normal))
                NoteNormal(layer.Normal, layer.Reflectance);
        }
        if (spec.Glows)
            Glows.Took(spec.Kind, [.. spec.Layers.Select(l => l.Glow)]);
        if (spec.Embers is { } embers)
        {
            Textures.Add(embers.Texture);
            Embers.Took(embers, spec.GlowScale);
        }
        // Told now: two materials that differ in a reflectance map alone, which the plain shaders don't read, are one.
        spec = spec with { Layers = spec.Layers.Select(l => l with { Reflectance = null }).ToList() };
        if (spec.Edge is not null)
            Textures.Add(spec.Edge);
        if (spec.Sand is { } sand)
        {
            Textures.UnionWith([sand.Shape.Name, sand.Detail.Name]);
            if (!MapSandBlends.Recipes.ContainsKey(sand.Detail.Name))
                NoteNormal(sand.Detail.Name, null);
        }
        var key = template.Matbin + "|" + spec.Key;
        if (!_materials.TryGetValue(key, out var material))
            _materials[key] = material = new NewMaterial($"DKS_{ds3Id.Digits}_{StableHash(key)}", template, spec.Layers[0].Albedo,
                spec.Layers[0].Normal ?? FlatNormal, spec.Layers[1].Albedo, spec.Layers[1].Normal ?? FlatNormal, Layers: spec);
        m.Name = material.Name;
        m.MTD = ReplaceStem(template.Material.MTD, template.Matbin, material.Name);
        flver.GXLists.Add(MapLayeredMaterials.GxList(template, spec));
        m.GXIndex = flver.GXLists.Count - 1;
        m.Textures = template.Material.Textures.Select(t => new FLVER2.Texture { ParamName = t.ParamName, Path = "" }).ToList();
    }

    /// <summary>
    /// Turns a DS3 water material into the port's own (called under the material lock), or null when its numbers can't be
    /// read or the template can't take them.
    /// </summary>
    private NewMaterial? ConvertWater(FLVER2 flver, FLVER2.Material m, MaterialTemplate template, List<FLVER2.GXList> ds3GxLists, MapId ds3Id, int gxIndex, HashSet<string> read)
    {
        if (!(_waterFits ??= MapWaters.Fits(template)) || MapWaters.SpecOf(flver, ds3GxLists, m, TextureLook, WaterLight) is not { } spec)
            return null;
        if (TintMaterials)
            spec = spec with { Fit = spec.Fit with { Colour = new Vector3(0, 0, 1), Share = 1, FadeIn = 50 } };
        foreach (var normal in new[] { spec.First.Normal, spec.Second.Normal })
        {
            Textures.Add(normal);
            NoteNormal(normal, null);
        }
        foreach (var t in m.Textures.Where(t => t.Path.Length > 0))
            MapMaterialCoverage.Read(read, MapLayeredMaterials.Name(t));
        var key = template.Matbin + "|" + spec.Key;
        if (!_materials.TryGetValue(key, out var material))
            _materials[key] = material = new NewMaterial($"DKS_{ds3Id.Digits}_{StableHash(key)}", template, "", spec.First.Normal, null, spec.Second.Normal) { Water = spec };
        Interlocked.Increment(ref Waters.Surfaces);
        var c = spec.Fit.Colour;
        Waters.Looks.TryAdd(m.Name + " " + material.Name, string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"colour {c.X:0.000} {c.Y:0.000} {c.Z:0.000} x{spec.Fit.Share:0.##}, murk {spec.Fit.Absorb.Y:0.##}/m, reflects x{spec.Fit.Hold:0.##}"));
        m.Name = material.Name;
        m.MTD = ReplaceStem(template.Material.MTD, template.Matbin, material.Name);
        m.GXIndex = gxIndex;
        m.Textures = template.Material.Textures.Select(t => new FLVER2.Texture { ParamName = t.ParamName, Path = "" }).ToList();
        return material;
    }

    private bool? _waterFits;

    /// <summary>Turns a DS3 window with a lit room behind it into Elden Ring's (called under the material lock).</summary>
    private NewMaterial ConvertWindow(FLVER2.Material m, MaterialTemplate template, List<FLVER2.GXList> ds3GxLists, MapId ds3Id, int gxIndex, float scale, HashSet<string> read)
    {
        var spec = MapWindows.Of(m, ds3GxLists, TextureLook) with { Scale = scale };
        if (TintMaterials && TintFor(m, TintPlain) is { } tint)
            spec = spec with { Room = tint };
        foreach (var name in new[] { spec.Room, spec.Normal, spec.Reflectance }.OfType<string>())
        {
            Textures.Add(name);
            MapMaterialCoverage.Read(read, name);
        }
        if (spec.Normal is not null)
            NoteNormal(spec.Normal, null);
        var key = template.Matbin + "|" + spec.Key;
        if (!_materials.TryGetValue(key, out var material))
            _materials[key] = material = new NewMaterial($"DKS_{ds3Id.Digits}_{StableHash(key)}", template, spec.Room, spec.Normal ?? FlatNormal, null, null) { Window = spec };
        Windows.Took(spec);
        m.Name = material.Name;
        m.MTD = ReplaceStem(template.Material.MTD, template.Matbin, material.Name);
        m.GXIndex = gxIndex;
        m.Textures = template.Material.Textures.Select(t => new FLVER2.Texture { ParamName = t.ParamName, Path = "" }).ToList();
        return material;
    }

    /// <summary>Turns a DS3 lava into Elden Ring's (called under the material lock).</summary>
    private NewMaterial ConvertLava(FLVER2.Material m, MaterialTemplate template, List<FLVER2.GXList> ds3GxLists, MapId ds3Id, int gxIndex, float scale, HashSet<string> read)
    {
        var spec = MapLava.Of(m, ds3GxLists, TextureLook) with { Scale = scale };
        if (TintMaterials && TintFor(m, TintPlain) is { } tint)
            spec = spec with { Albedo = tint };
        foreach (var name in new[] { spec.Albedo, spec.Normal, spec.Glow }.OfType<string>())
            Textures.Add(name);
        foreach (var name in new[] { spec.Albedo, spec.Normal, MapLava.Recipes[spec.Glow] }.OfType<string>())
            MapMaterialCoverage.Read(read, name);
        if (spec.Normal is not null)
            NoteNormal(spec.Normal, null);
        var key = template.Matbin + "|" + spec.Key;
        if (!_materials.TryGetValue(key, out var material))
            _materials[key] = material = new NewMaterial($"DKS_{ds3Id.Digits}_{StableHash(key)}", template, spec.Albedo, spec.Normal ?? FlatNormal, null, null) { Lava = spec };
        Lavas.Took(spec);
        m.Name = material.Name;
        m.MTD = ReplaceStem(template.Material.MTD, template.Matbin, material.Name);
        m.GXIndex = gxIndex;
        m.Textures = template.Material.Textures.Select(t => new FLVER2.Texture { ParamName = t.ParamName, Path = "" }).ToList();
        return material;
    }

    /// <summary>
    /// The meshes of a converted model drawn with DS3's baked light (the "lightmap" kind) and how lit each of their
    /// vertices is, with the DS3 materials they use. A mesh qualifies when the template exists, its model is placed
    /// once (<see cref="SingleUseModels"/>), it would be drawn on the plain lit template ("opaque"), and its DS3
    /// material names a per-piece lightmap the map's texture binders hold, read on DS3's second UV.
    /// </summary>
    private (Dictionary<FLVER2.Mesh, float[]> Mixes, HashSet<FLVER2.Material> Materials) LightmapMixes(FLVER2 flver,
        Dictionary<FLVER2.Mesh, MaterialTemplate> meshTemplates, MapId ds3Id, string? model)
    {
        var mixes = new Dictionary<FLVER2.Mesh, float[]>();
        var materials = new HashSet<FLVER2.Material>();
        if (Lightmaps is null || VanillaMaterials || TemplateTextures || !_templates.ContainsKey("lightmap") || model is null)
            return (mixes, materials);
        bool single = SingleUseModels?.Contains(model) == true;
        // A material is lightmapped for all its meshes or none (they share one MATBIN).
        var candidates = new Dictionary<FLVER2.Material, (MapLightmaps.Image First, MapLightmaps.Image? Second)?>();
        foreach (var mesh in flver.Meshes)
        {
            if (!meshTemplates.TryGetValue(mesh, out var t) || t.Kind != "opaque")
                continue;
            var m = flver.Materials[mesh.MaterialIndex];
            if (!candidates.TryGetValue(m, out var maps))
            {
                maps = null;
                var dol1 = m.Textures.FirstOrDefault(x => x.ParamName == "g_DOLTexture1" && x.Path.Length > 0);
                if (dol1 is not null && MapLightmaps.IsPieceLightmap(Path.GetFileNameWithoutExtension(ItemText.Leaf(dol1.Path))))
                {
                    if (!single)
                        Interlocked.Increment(ref LightmapSkippedShared);
                    else if (Lightmaps(dol1.Path) is { } first)
                    {
                        var dol2 = m.Textures.FirstOrDefault(x => x.ParamName == "g_DOLTexture2" && x.Path.Length > 0);
                        maps = (first, dol2 is null ? null : Lightmaps(dol2.Path));
                    }
                }
                candidates[m] = maps;
            }
            if (maps is not { } found || mesh.Vertices.Count == 0 || mesh.Vertices.Any(v => v.UVs.Count < 2))
                continue;
            var mix = new float[mesh.Vertices.Count];
            for (int i = 0; i < mix.Length; i++)
            {
                var uv = mesh.Vertices[i].UVs[1];
                mix[i] = MapLightmaps.Mix(found.First, found.Second, new Vector2(uv.X, uv.Y));
            }
            mixes[mesh] = mix;
            materials.Add(m);
        }
        // A material with one mesh that could not be read (no second UV) keeps the plain template for every mesh.
        foreach (var mesh in mixes.Keys.ToList())
            if (flver.Meshes.Any(other => other.MaterialIndex == mesh.MaterialIndex && !mixes.ContainsKey(other)))
            {
                materials.Remove(flver.Materials[mesh.MaterialIndex]);
                mixes.Remove(mesh);
            }
        Interlocked.Add(ref LightmapMeshes, mixes.Count);
        Interlocked.Add(ref LightmapVertices, mixes.Values.Sum(x => x.Length));
        return (mixes, materials);
    }

    private static FLVER2.BufferLayout CopyLayout(IEnumerable<FLVER.LayoutMember> members)
    {
        var layout = new FLVER2.BufferLayout();
        layout.AddRange(members.Select(m => new FLVER.LayoutMember(m.Type, m.Semantic, m.Index, 0, 0)));
        return layout;
    }

    /// <summary>How many UVs of a vertex one layout member holds (SoulsFormats writes two for the four-component types).</summary>
    public static int UvCount(FLVER.LayoutType type) =>
        type is FLVER.LayoutType.Float4 or FLVER.LayoutType.Short4 or FLVER.LayoutType.Half4 or FLVER.LayoutType.UByte4Norm ? 2 : 1;

    // Short UVs hold +-16 (32768 / 2048) in Elden Ring's FLVER version.
    public const float ShortUvLimit = 15.99f;

    /// <summary>
    /// Rebuilds a mesh's vertices for one vertex buffer in <paramref name="layout"/>: the tangent, colour and UV
    /// counts the layout's members write, vertex colours white (the way JortPob writes them; DS3 keeps blend weights
    /// there, which Elden Ring's one-layer shaders would read as a tint), and the first UV channel brought into the
    /// range a short UV holds. DS3's float UVs on multi-layer ground are in short units (divided by 2048 here); a
    /// channel still out of range is moved by whole tiles, which a tiling texture doesn't show.
    /// </summary>
    /// <param name="keepAlpha">Keep the vertex's own colour alpha (a DS3 overlay's fade, see <see cref="MapOverlays"/>).</param>
    /// <param name="white">Colour white (red, green and blue 1), for <see cref="LegacyBlendMatbin"/>, whose shader
    /// multiplies the vertex colour in as DS3's did; Elden Ring's map pieces' red 1, green and blue 0 would tint it.</param>
    public static void Conform(FLVER2.Mesh mesh, FLVER2.BufferLayout layout, int layoutIndex, IReadOnlyList<FLVER.LayoutMember>? source = null,
        bool keepAlpha = false, bool white = false, float[]? lightmap = null)
    {
        int uvs = layout.Where(m => m.Semantic == FLVER.LayoutSemantic.UV).Sum(m => UvCount(m.Type));
        int tangents = layout.Count(m => m.Semantic == FLVER.LayoutSemantic.Tangent);
        int colors = layout.Count(m => m.Semantic == FLVER.LayoutSemantic.VertexColor);
        bool shortUv = layout.Any(m => m.Semantic == FLVER.LayoutSemantic.UV && m.Type is not (FLVER.LayoutType.Float2 or FLVER.LayoutType.Float3 or FLVER.LayoutType.Float4));
        bool floatSource = source?.FirstOrDefault(m => m.Semantic == FLVER.LayoutSemantic.UV)?.Type
            is FLVER.LayoutType.Float2 or FLVER.LayoutType.Float3 or FLVER.LayoutType.Float4;

        int vertexIndex = -1;
        foreach (var v in mesh.Vertices)
        {
            vertexIndex++;
            if (v.Positions.Count == 0)
                v.Positions.Add(Vector3.Zero);
            if (v.Positions.Count > 1)
                v.Positions.RemoveRange(1, v.Positions.Count - 1);
            if (v.Normals.Count == 0)
                v.Normals.Add(Vector3.UnitY);
            if (v.Normals.Count > 1)
                v.Normals.RemoveRange(1, v.Normals.Count - 1);
            v.NormalWs.Clear();
            v.NormalWs.Add(0);
            if (v.Tangents.Count == 0)
            {
                // Any unit vector across the normal: the meshes that lack one in DS3 are unlit (sky domes).
                var n = v.Normals[0];
                var t = Vector3.Cross(n, MathF.Abs(n.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
                t = t.LengthSquared() > 1e-8f ? Vector3.Normalize(t) : Vector3.UnitX;
                v.Tangents.Add(new Vector4(t, 1));
            }
            while (v.Tangents.Count < tangents)
                v.Tangents.Add(v.Tangents[0]);
            if (v.Tangents.Count > tangents)
                v.Tangents.RemoveRange(tangents, v.Tangents.Count - tangents);
            float alpha = keepAlpha ? Math.Clamp(MapOverlays.Alpha(v), 0f, 1f) : 1f;
            v.Colors.Clear();
            if (lightmap is not null && colors == 2)
            {
                // The "lightmap" kind (Mb2): colour 0 grey = how lit (1 = its own albedo, 0 = the dark second layer);
                // colour 1 as vanilla Mb2 meshes keep it (red 1, alpha 1).
                float lit = vertexIndex < lightmap.Length ? lightmap[vertexIndex] : 1f;
                v.Colors.Add(new FLVER.VertexColor(1f, lit, lit, lit));
                v.Colors.Add(new FLVER.VertexColor(1f, 1f, 0f, 0f));
            }
            else
            for (int i = 0; i < colors; i++)
                // What vanilla map piece vertices hold in this channel: red 1, green and blue 0, alpha 1 (all 67,000
                // vertices of two Stormveil pieces and the colosseum's; alpha alone varies, fading edges out).
                v.Colors.Add(white ? new FLVER.VertexColor(alpha, 1f, 1f, 1f) : new FLVER.VertexColor(alpha, 1f, 0f, 0f));
            if (v.UVs.Count == 0)
                v.UVs.Add(Vector3.Zero);
            // Only the first channel means the same in both games (DS3's others are lightmap and blend channels).
            if (v.UVs.Count > 1)
                v.UVs.RemoveRange(1, v.UVs.Count - 1);
            while (v.UVs.Count < uvs)
                v.UVs.Add(Vector3.Zero);
        }
        float Max() => mesh.Vertices.Max(v => MathF.Max(MathF.Abs(v.UVs[0].X), MathF.Abs(v.UVs[0].Y)));
        // DS3's float UVs in short units (SAT blend shaders: M[BloodBlend], the floor Friede lies on in the Painted
        // World, uv0 -10240..4096) are divided by 2048 whatever the template stores. Up to 1.0.973 only a short-UV
        // template got them divided; a float one drew the texture 2048 times per tile, a flat smear of its average
        // colour ("bricks way too bright", Devin 2026-12-08).
        if (floatSource && mesh.Vertices.Count > 0 && Max() > ShortUvLimit)
            foreach (var v in mesh.Vertices)
                v.UVs[0] = new Vector3(v.UVs[0].X / 2048f, v.UVs[0].Y / 2048f, 0);
        if (shortUv && mesh.Vertices.Count > 0)
        {
            if (Max() > ShortUvLimit)
            {
                var shift = new Vector2(
                    MathF.Round((mesh.Vertices.Min(v => v.UVs[0].X) + mesh.Vertices.Max(v => v.UVs[0].X)) / 2),
                    MathF.Round((mesh.Vertices.Min(v => v.UVs[0].Y) + mesh.Vertices.Max(v => v.UVs[0].Y)) / 2));
                foreach (var v in mesh.Vertices)
                    v.UVs[0] = new Vector3(
                        Math.Clamp(v.UVs[0].X - shift.X, -ShortUvLimit, ShortUvLimit),
                        Math.Clamp(v.UVs[0].Y - shift.Y, -ShortUvLimit, ShortUvLimit), 0);
            }
        }
        mesh.VertexBuffers = [new FLVER2.VertexBuffer(layoutIndex)];
    }

    /// <summary>
    /// The mesh's culling box. DS3 stores a mesh's minimum and maximum corner; Elden Ring's FLVERs (version 0x2001A)
    /// store half the box's size, its rotation and its centre in the same place (read off vanilla map pieces: the
    /// colosseum's and Stormveil's meshes all hold extent, ~0, centre). SoulsFormats names the three Min, Max, Unk.
    /// </summary>
    public static void SetBoundingBox(FLVER2.Mesh mesh, int version)
    {
        if (mesh.Vertices.Count == 0)
            return;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var v in mesh.Vertices)
        {
            min = Vector3.Min(min, v.Positions[0]);
            max = Vector3.Max(max, v.Positions[0]);
        }
        mesh.BoundingBox = version >= 0x2001A
            ? new FLVER2.Mesh.BoundingBoxes { Min = (max - min) / 2, Max = Vector3.Zero, Unk = (max + min) / 2 }
            : new FLVER2.Mesh.BoundingBoxes { Min = min, Max = max };
    }

    /// <summary>
    /// Puts every unskinned mesh on the model's one root node, the way JortPob builds Elden Ring map pieces
    /// (NIFToFLVER.cs: NodeIndex 0, no per-mesh bone list, NormalW 0). DS3's exporter left map piece meshes pointing
    /// at Maya nodes the FLVER never held (mesh.NodeIndex up to 12 in one-node files: 6530 meshes, 2098 of the first
    /// build's 14,000 models), which Dark Souls III ignores but Elden Ring reads past its node table for. Dummies on a
    /// missing node lose their parent the same way. Returns how many meshes pointed past the node table.
    /// </summary>
    public static int MakeStatic(FLVER2 flver)
    {
        if (flver.Nodes.Count == 0)
            flver.Nodes.Add(new FLVER.Node { Name = "root", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        int past = 0;
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.UseBoneWeights)
                continue;
            if (mesh.NodeIndex < 0 || mesh.NodeIndex >= flver.Nodes.Count)
                past++;
            mesh.NodeIndex = 0;
            mesh.BoneIndices = [];
            foreach (var vertex in mesh.Vertices)
                for (int i = 0; i < vertex.NormalWs.Count; i++)
                    vertex.NormalWs[i] = 0;
        }
        foreach (var dummy in flver.Dummies)
        {
            if (dummy.ParentBoneIndex >= flver.Nodes.Count)
                dummy.ParentBoneIndex = (short)-1;
            if (dummy.AttachBoneIndex >= flver.Nodes.Count)
                dummy.AttachBoneIndex = (short)-1;
        }
        return past;
    }

    // Eight hex digits of SHA-1: two different materials of one map sharing them is a one in billions chance.
    private static string StableHash(string key) =>
        Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(key.ToLowerInvariant())))[..8];

    private static List<FLVER2.SkeletonSet.Bone> Bones(FLVER2 flver) =>
        flver.Nodes.Select((n, i) => new FLVER2.SkeletonSet.Bone(i)
        {
            ParentIndex = n.ParentIndex,
            FirstChildIndex = n.FirstChildIndex,
            NextSiblingIndex = n.NextSiblingIndex,
            PreviousSiblingIndex = n.PreviousSiblingIndex,
        }).ToList();

    private static string ReplaceStem(string path, string oldStem, string newStem)
    {
        var leaf = ItemText.Leaf(path);
        var newLeaf = leaf.Replace(oldStem, newStem, StringComparison.OrdinalIgnoreCase);
        return path[..^leaf.Length] + newLeaf;
    }

    /// <summary>
    /// The MATBIN files for every new material: copies of their templates with the albedo and normal samplers
    /// (both layers) pointed at the DS3 textures and the metallic sampler at a black texture (DS3 has none; its
    /// reflectance maps don't mean the same thing).
    /// </summary>
    public IEnumerable<BinderFile> MatbinFiles(int firstId)
    {
        var id = firstId;
        foreach (var material in _materials.Values.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            var matbin = MATBIN.Read(material.Template.File.Bytes);
            if (material.Layers is not null)
                MapLayeredMaterials.Fill(matbin, material.Layers);
            if (material.Water is { } water)
                MapWaters.Fill(matbin, water);
            if (material.Window is { } window)
                MapWindows.Fill(matbin, window);
            if (material.Lava is { } lava)
                MapLava.Fill(matbin, lava);
            foreach (var sampler in material.TemplateTextures || material.Layers is not null || material.Water is not null || material.Window is not null || material.Lava is not null ? [] : matbin.Samplers)
            {
                var role = material.Template.Legacy && sampler.Type == LegacyAlbedoSampler ? ("albedo", 0)
                    : material.Template.Kind == "lightmap" ? LayerRole(sampler.Type) : Role(sampler.Type);
                var texture = role switch
                {
                    ("albedo", 0) => material.Albedo,
                    ("normal", 0) => material.Normal,
                    ("albedo", 1) => material.Albedo2 ?? material.Albedo,
                    ("normal", 1) => material.Normal2 ?? material.Normal,
                    ("metallic", _) => material.Metal ?? BlackMetallic,
                    _ when material.Template.Kind == "lightmap" && sampler.Type.EndsWith("_BlendEdge", StringComparison.OrdinalIgnoreCase) => LightmapEdge,
                    _ => null,
                };
                // The bare texture name, the way JortPob's materials name the textures it adds.
                if (!string.IsNullOrEmpty(texture))
                    sampler.Path = texture;
                // DS3 tiles a texture per material (a sky dome's 3 x 1); Elden Ring's sampler carries the same scale
                // (JortPob sets it for its terrain). Left alone at 1 x 1, as vanilla materials have it.
                if (material.Template.Kind == "lightmap")
                    // Both layers on the DS3 texture's tiling; the vanilla template's own tiling (its textures') dropped.
                    sampler.Unk14 = material.Scale != default && material.Scale != Vector2.One ? material.Scale : Vector2.Zero;
                else if (role is ("normal", 0) && material.NormalScale is { } grain)
                    sampler.Unk14 = grain;
                else if (role is ("albedo" or "normal" or "metallic", 0) && material.Scale != default && (material.Scale != Vector2.One || material.Metal is not null || material.Glow is not null || material.Through is not null))
                    sampler.Unk14 = material.Scale;
            }
            if (material.Dome is { } dome && !material.TemplateTextures)
                foreach (var role in MapSkyDomes.Write(matbin, material.Albedo, material.Scale == default ? Vector2.One : material.Scale, dome))
                    Notes.Add($"{material.Template.Matbin} has no sampler for a dome's {role} texture: {material.Name} shows it without");
            if (material.Look is { } look && !MapUnlitLight.Write(matbin, look, material.LookScale))
                Notes.Add($"{material.Template.Matbin} has no colour to set: {material.Name} (unlit) is drawn in its texture's own, not DS3's {look}");
            if (material.Glow is { } glow)
                MapGlow.Fill(matbin, glow);
            if (material.Through is { } through)
                MapTranslucency.Fill(material.Template.Kind, matbin, through);
            if (material.Template.Kind == "lightmap" || material.Metal is not null || material.Glow is not null || material.Through is not null)
                foreach (var param in matbin.Params)
                {
                    // Every texture on UV 0 at scale 1 and no tint: both layers of the lightmap kind (as the swap test
                    // set them, mb2/tool on reports/grey-tunnels), and a metal, glowing or translucent template, which is taken by its name.
                    if (param.Name.StartsWith("group_", StringComparison.Ordinal) && param.Name.EndsWith("CommonUV-UVParam", StringComparison.Ordinal)
                        && param.Value is float[] { Length: 2 })
                        param.Value = new[] { 1f, 1f };
                    if (param.Name == "g_DiffuseMapColor" && param.Value is float[] { Length: 3 })
                        param.Value = new[] { 1f, 1f, 1f };
                }
            if (material.Tint is { } coat && matbin.Params.FirstOrDefault(p => p.Name == "g_DiffuseMapColor" && p.Value is float[] { Length: 3 }) is { } colour)
                colour.Value = new[] { coat.X, coat.Y, coat.Z };
            if (material.Template.Kind is "nolight-blend" or "nolight-opacity")
                foreach (var param in SetUnlitBlend(matbin))
                    Notes.Add($"{material.Template.Matbin} has no {param}: {material.Name} (a see-through unlit sky layer) may draw solid");
            if (material.Template.Kind == "nolight-edge")
                foreach (var param in SetUnlitEdge(matbin))
                    Notes.Add($"{material.Template.Matbin} has no {param}: {material.Name} (an alpha-tested unlit far card) may draw as a solid rectangle");
            if (material.Template.Kind == "nolight-add")
                foreach (var param in SetUnlitAdd(matbin))
                    Notes.Add($"{material.Template.Matbin} has no {param}: {material.Name} (an additive unlit sky glow) may draw solid");
            if (material.Template.Kind == MapFarFog.TakeOffKind)
                foreach (var param in SetParams(matbin, MapFarFog.TakeOffParams))
                    Notes.Add($"{material.Template.Matbin} has no {param}: {material.Name} (takes Elden Ring's fog off far scenery) may draw black");
            // The legacy sky material has no shadow switch: it is blended and unlit, which casts none.
            if (material.Template.Kind is "nolight" or "nolight-blend" or "nolight-edge" or "nolight-add" or "nolight-opacity" or MapSkyDomes.Kind && !material.Template.Legacy)
            {
                if (matbin.Params.FirstOrDefault(p => p.Name == NoShadowParam && p.Value is bool) is { } noShadow)
                    noShadow.Value = true;
                else
                    Notes.Add($"{material.Template.Matbin} has no {NoShadowParam} switch: {material.Name} (unlit, a sky dome) still casts shadows");
            }
            matbin.SourcePath = ReplaceStem(matbin.SourcePath, material.Template.Matbin, material.Name);
            var name = ReplaceStem(material.Template.File.Name, material.Template.Matbin, material.Name);
            yield return new BinderFile(material.Template.File.Flags, id++, name, matbin.Write());
        }
    }
}
