using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Which DS3 map materials the port draws fully, in part, or doesn't know, per map, in every build's log and in
/// Work\reports\map-material-coverage.tsv (RULE 4).
/// <para>
/// Why it exists (2026-12-24): the port takes every opaque material it has no rule for as a plain one-layer surface.
/// Nothing said so, and most of the Ringed City's stone and Gael's whole desert (RockBlend and SandBlend, 4,000 placed
/// pieces) had been drawn without their second layer since the first build of those maps, as had every water surface
/// (one Elden Ring pool material for all) and every glowing one.
/// </para>
/// <para>
/// The judgement is by DS3's shader, which the material file (MTD) names, not by the material's own name. A shader
/// missing from <see cref="Known"/> is reported as unknown, with the texture maps it names that no part of the port read:
/// that is what the picture lacks. A new shader gets its line there together with the code that draws it.
/// </para>
/// </summary>
public static class MapMaterialCoverage
{
    public const string ReportFile = "map-material-coverage.tsv";

    public enum Verdict { Full, Part, Unknown, LeftOut }

    /// <summary>
    /// DS3's map shaders the port has a rule for, by family (<see cref="Family"/>), and what of their look is still
    /// missing (null: nothing but the baked lightmap, which the lighting port owns).
    /// </summary>
    private static readonly (Regex Family, string? Missing)[] Known =
    [
        (new(@"^GXFlver_(Col|ColDif|ColDifSpcBump|ColDifSpcBumpMulMask|Grass|GrassSpcBump)$"), null),
        // "Env" says only which reflection cube such a surface asks for: DS3 compiled the same program for it as for the
        // plain one, with the same numbers.
        (new(@"^GXFlver_ColDifSpcBump(MulMask)?Env$"), null),
        (new(@"^MultiBlend[234]_et1$"), null),
        (new(@"^RockBlend$"), null),
        (new(@"^SandBlend(_2)?$"), null),
        (new(@"^Rotten$"), "the breathing edge of its rot"),
        (new(@"^(MultiBlend2_et1_nolight_MuitiBlendMask|Fujir_Nolight_OpacityBlend)$"), null),
        (new(@"^GXFlver_ColDifSpcBump(MulMask)?_SnowLt$"), "the snow on top"),
        (new(@"^(GXFlver_ColDifSpcPom(MulMask)?(Env)?|MultiBlend2_et1_p|MultiBlend[23]_et1_e)$"), null),
        (new(@"^(MultiBlend[34]_et1_p|pom|Shininess_B_Height_A_pom)$"), "the depth of its pattern"),
        (new(@"^(GXFlver_\w*EmiGlow|GXFlver_\w*Emi|MultiBlend2_et1_em)$"), null),
        (new(@"^MultiBlend2_et1_em_Mask$"), "the hues of its embers (one for all)"),
        (new(@"^MultiBlend2_et1_em_Mask2$"), "the hues of its embers (one for all), and the change from one of their patterns to the other"),
        (new(@"^MultiBlend[234]_et1_(e|mt1|mp1)$"), "soft edges between its layers"),
        // The plain shader, and the light it lets through (MapTranslucency), which the see-through ones (_tr_al, 99 of 110
        // placed pieces: windows) never write.
        (new(@"^GXFlver_ColDifSpcBumpTr$"), null),
        (new(@"^(GXFlver_SSS|SSSLightmap)$"), "light spreading under the surface"),
        (new(@"^Fur_FDP$"), "the coat's own pattern (its mean colour)"),
        (new(@"^BloodBlend$"), "the pool of blood on it"),
        (new(@"^Interior$"), null),
        (new(@"^Veill$"), "the paler colour of a thin cloth seen from the side"),
        (new(@"^FlowmapVertexOffset_em$"), "the flow of its picture (the glow alone drifts)"),
        (new(@"^GXFlver_Water\w*$"), "the picture on the water (its mean colour) and its third ripples"),
    ];

    // Drawn into shadow maps only, so nothing of it is ever seen.
    private static readonly Regex Unseen = new(@"^GXFlver_ShadowA?$");

    /// <summary>
    /// A DS3 shader's name without what says how it is lit or skinned: "GXFlver_ColDifSpcBumpDOL" and
    /// "GXFlver_ColDifSpcBumpIbl_Bloody_Cloth" are both "GXFlver_ColDifSpcBump", "RockBlend_lightmap" is "RockBlend".
    /// </summary>
    public static string Family(string shader)
    {
        var name = Path.GetFileNameWithoutExtension(ItemText.Leaf(shader.Replace('/', '\\')));
        name = Regex.Replace(name, @"_lightmap$|(_Bloody)?(_Cloth)?$", "", RegexOptions.IgnoreCase);
        return Regex.Replace(name, @"(Ibl|DOL)(?=$|_|Glow)", "");
    }

    /// <summary>What the port does with a shader, and what of its look is missing.</summary>
    public static (Verdict Verdict, string Missing) Judge(string? shader)
    {
        if (string.IsNullOrEmpty(shader))
            return (Verdict.Unknown, "DS3's material files don't have it");
        var family = Family(shader);
        if (Unseen.IsMatch(family))
            return (Verdict.LeftOut, "a shadow caster, never seen");
        foreach (var (rule, missing) in Known)
            if (rule.IsMatch(family))
                return missing is null ? (Verdict.Full, "") : (Verdict.Part, missing);
        return (Verdict.Unknown, "everything but one layer");
    }

    // ---- What a build saw ----

    /// <summary>One DS3 mesh of a model: its material, the template kind it was drawn with ("none": left out), and the texture maps nothing read.</summary>
    public sealed record Use(string Mtd, string Drawn, int Vertices, IReadOnlyList<string> Unread);

    /// <summary>Every model's meshes, as they were in DS3, filled while the models convert (side by side).</summary>
    public sealed class Seen
    {
        internal readonly ConcurrentDictionary<string, ConcurrentQueue<Use>> Models = new(StringComparer.OrdinalIgnoreCase);

        internal void Add(string model, IEnumerable<Use> uses)
        {
            var list = Models.GetOrAdd(model, _ => new());
            foreach (var use in uses)
                list.Enqueue(use);
        }
    }

    /// <summary>A model's meshes and the texture maps their materials name, taken before the conversion replaces them.</summary>
    internal sealed class Before
    {
        private readonly List<(FLVER2.Mesh Mesh, string Mtd, int Vertices, List<(string Slot, string Texture)> Maps)> _meshes = [];

        internal Before(FLVER2 flver)
        {
            var maps = new Dictionary<int, List<(string, string)>>();
            foreach (var mesh in flver.Meshes)
            {
                if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count)
                    continue;
                var m = flver.Materials[mesh.MaterialIndex];
                if (!maps.TryGetValue(mesh.MaterialIndex, out var named))
                    maps[mesh.MaterialIndex] = named = m.Textures
                        .Where(t => t.Path.Length > 0 && Picture.IsMatch(t.ParamName))
                        .Select(t => (Slot(t.ParamName), Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path))))
                        .Where(t => !t.Item2.StartsWith("SYSTEX", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                _meshes.Add((mesh, Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? "")), mesh.Vertices.Count, named));
            }
        }

        /// <param name="drawn">The kind each mesh is drawn with; a mesh that isn't there was left out.</param>
        /// <param name="read">The DS3 textures the model's new materials read.</param>
        internal IEnumerable<Use> After(Func<FLVER2.Mesh, string?> drawn, IReadOnlySet<string> read) =>
            _meshes.Select(x => new Use(x.Mtd, drawn(x.Mesh) ?? "none", x.Vertices,
                Unlit(drawn(x.Mesh)) ? [] : x.Maps.Where(t => !read.Contains(t.Texture)).Select(t => t.Slot).Distinct().ToList()));

        // A sky's fades are baked into textures of the port's own (MapSkyFades), so its maps don't show up by name.
        private static bool Unlit(string? kind) => kind is not null && MapUnlitLight.Applies(kind);
    }

    /// <summary>Notes a texture a new material reads: DS3's own, or the DS3 ones a baked texture was made from.</summary>
    internal static void Read(ISet<string> read, string? name)
    {
        if (name is null)
            return;
        read.Add(name);
        if (MapSurfaces.Recipes.TryGetValue(name, out var pair))
            read.Add(pair.Colour);
        if (MapBlendEdges.Recipes.TryGetValue(name, out var edge) && edge.Source is { } source)
            read.Add(source);
        if (MapSlopeBlends.Recipes.TryGetValue(name, out var detail))
            read.UnionWith(new[] { detail.Normal, detail.Gloss }.OfType<string>());
        if (MapSandBlends.Recipes.TryGetValue(name, out var sand))
            read.UnionWith(sand.Maps.Select(m => m.Name));
        if (MapDs3Blends.Recipes.TryGetValue(name, out var own))
            read.Add(own.Source);
    }

    // The maps a look is made of. Gloss and reflectance follow their colour map (MapSurfaces), lightmaps are the
    // lighting port's, and blood is only seen on characters.
    private static readonly Regex Picture = new(@"Diffuse|Albedo|Bump|Normal|Emissive|Flow|Snow|BlendMask|BlendEdge|Opacity", RegexOptions.IgnoreCase);

    // "RockBlend_snp_Texture2D_2_GSBlendMap_AlbedoMap_1" -> "AlbedoMap_1", "g_DiffuseTexture2" -> "DiffuseTexture2".
    private static string Slot(string name) => Regex.Replace(name, @"^.*_Texture2D_\d+_(GSBlendMap_)?|^g_", "");

    // ---- The report ----

    private const int ModelsNamed = 8;

    /// <summary>One DS3 material on one map: how often it is placed and what became of it.</summary>
    public sealed record Row(string Where, string Mtd, string Shader, Verdict Verdict, string Missing, string Drawn, int Pieces, long Vertices, string Unread)
    {
        /// <summary>The models that wear it, those with the most of it first, a few at most: where to look, and which file to take.</summary>
        public string Models { get; init; } = "";
    }

    /// <param name="placed">How many times a model stands in the map.</param>
    /// <param name="shader">The DS3 shader of a material (by its MTD name), or null when DS3's material files don't have it.</param>
    public static List<Row> Rows(string where, Seen seen, Func<string, int> placed, Func<string, string?> shader)
    {
        var uses = seen.Models.Select(m => (Model: m.Key, Times: placed(m.Key), Uses: m.Value.ToList())).Where(m => m.Times > 0)
            .SelectMany(m => m.Uses.GroupBy(u => u.Mtd, StringComparer.OrdinalIgnoreCase)
                .Select(g => (Mtd: g.Key, m.Model, m.Times, Vertices: g.Sum(u => (long)u.Vertices) * m.Times, Uses: g.ToList())));
        var rows = new List<Row>();
        foreach (var g in uses.GroupBy(u => u.Mtd, StringComparer.OrdinalIgnoreCase))
        {
            var name = shader(g.Key);
            var (verdict, missing) = Judge(name);
            var kinds = g.SelectMany(u => u.Uses.Select(x => x.Drawn)).Distinct().Order(StringComparer.Ordinal).ToList();
            // A material nothing draws is left out, whatever a rule says of its shader.
            if (kinds is ["none"] && verdict is Verdict.Full or Verdict.Part)
                (verdict, missing) = (Verdict.LeftOut, "all of it: the port can't draw it yet");
            double times = g.Sum(u => (double)u.Times * u.Uses.Count);
            var unread = g.SelectMany(u => u.Uses.SelectMany(x => x.Unread.Select(s => (Slot: s, u.Times)))).GroupBy(x => x.Slot)
                .Select(x => (Slot: x.Key, Share: x.Sum(y => (double)y.Times) / times)).OrderByDescending(x => x.Share).ThenBy(x => x.Slot, StringComparer.Ordinal);
            rows.Add(new Row(where, g.Key, name is null ? "" : Family(name), verdict, missing, string.Join(",", kinds), g.Sum(u => u.Times), g.Sum(u => u.Vertices),
                string.Join(", ", unread.Select(x => x.Slot + " " + Math.Ceiling(100 * x.Share).ToString("F0", CultureInfo.InvariantCulture) + "%")))
            {
                Models = string.Join(", ", g.OrderByDescending(u => u.Vertices).ThenBy(u => u.Model, StringComparer.Ordinal).Take(ModelsNamed)
                    .Select(u => string.Create(CultureInfo.InvariantCulture, $"{u.Model} x{u.Times}"))) + (g.Count() > ModelsNamed ? $" and {g.Count() - ModelsNamed} more" : ""),
            });
        }
        return rows.OrderBy(r => r.Verdict switch { Verdict.Unknown => 0, Verdict.LeftOut => 1, Verdict.Part => 2, _ => 3 })
            .ThenByDescending(r => r.Vertices).ThenBy(r => r.Mtd, StringComparer.Ordinal).ToList();
    }

    /// <summary>The table, every map after the other.</summary>
    public static string Tsv(IEnumerable<Row> rows)
    {
        var sb = new StringBuilder("map\tDS3 material\tDS3 shader\tport\tmissing\tdrawn as\tplaced pieces\tvertices\ttexture maps never read (share of its meshes)\tmodels\n");
        foreach (var r in rows)
            sb.AppendJoin('\t', r.Where, r.Mtd, r.Shader, r.Verdict switch { Verdict.Unknown => "UNKNOWN", Verdict.LeftOut => "left out", Verdict.Part => "in part", _ => "full" },
                r.Missing, r.Drawn, r.Pieces.ToString(CultureInfo.InvariantCulture), r.Vertices.ToString(CultureInfo.InvariantCulture), r.Unread, r.Models).Append('\n');
        return sb.ToString();
    }

    /// <summary>The unknown shaders of some rows, one text each: name, materials, pieces, vertices and what was never read.</summary>
    public static List<string> Unknown(IEnumerable<Row> rows) => rows.Where(r => r.Verdict == Verdict.Unknown)
        .GroupBy(r => r.Shader.Length > 0 ? r.Shader : r.Mtd).OrderByDescending(g => g.Sum(r => r.Vertices))
        .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} ({string.Join(", ", g.Select(r => r.Mtd).Distinct())}): {g.Sum(r => r.Pieces):N0} placed, {g.Sum(r => r.Vertices):N0} vertices")
                     + (string.Join(", ", g.Select(r => r.Unread).Where(u => u.Length > 0).Distinct()) is { Length: > 0 } unread ? $", never read: {unread}" : ""))
        .ToList();

    /// <summary>A map's lines for the port log: what is unknown, then what is drawn in part.</summary>
    public static IEnumerable<string> Summary(IReadOnlyList<Row> rows)
    {
        yield return $"DS3 materials: {rows.Count} types, {rows.Count(r => r.Verdict == Verdict.Full)} drawn fully, {rows.Count(r => r.Verdict == Verdict.Part)} in part, "
                     + $"{rows.Count(r => r.Verdict == Verdict.LeftOut)} left out, {rows.Count(r => r.Verdict == Verdict.Unknown)} unknown to the port";
        foreach (var line in Unknown(rows))
            yield return "UNKNOWN DS3 material, drawn as a plain surface: " + line;
        var part = rows.Where(r => r.Verdict is Verdict.Part || r.Verdict == Verdict.LeftOut && !Unseen.IsMatch(r.Shader)).GroupBy(r => r.Missing).OrderByDescending(g => g.Sum(r => r.Pieces)).ToList();
        if (part.Count > 0)
            yield return "drawn without " + string.Join("; ", part.Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}: {g.Sum(r => r.Pieces):N0} placed")));
    }
}
