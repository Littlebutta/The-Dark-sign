using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's surfaces that let light through: wax, thin cloth, and the ash-covered tiles round the bonfire of Firelink Shrine. Up
/// to 1.0.112x the port drew them as dense stone, so a lamp above them shone on them half as strongly again as in DS3.
/// <para>
/// <b>DS3</b> (read from its shaders 2026-12-24): each vertex says how much light it lets through, in the green of its colour,
/// times a scale of the material (GX05, 1 unless it says otherwise). Only the lightmapped shaders (_l) and the see-through ones
/// (_tr, _Cloth_Decal) write it, and those are the ones that carry a GX05. With t that number, a lamp gives
/// <code>max(N.L + t, 0) / (1 + 2 t)</code>
/// of its light: at t = 1 two thirds where it falls straight on, and still a third where it only grazes the surface. A little of
/// the light also comes through toward an eye that looks at the lamp. A frame of Firelink Shrine agrees: the
/// blue lamp and the fill light of its floor come to more blue than the frame has, unless the lamp is weakened as t = 1 says.
/// </para>
/// <para>
/// <b>Elden Ring</b> keeps the same number in the same place and reads it by the same formula, but softens its lamps by their own
/// size as well (D = 1 - (1.4 / (1.4 + distance / source))^2 is .6 to .9 at the port's lamps):
/// <code>max(D N.L + (1 - D) + t D^2, 0) / (1 + 2 t D^2)</code>
/// so <see cref="PerDs3"/> times DS3's number gives DS3's light where it is seen most, on surfaces that face the lamp. Its map
/// shader for it, M[AMSN_V][Ov_N][Translucency], takes one number for the whole material (float_3 in the MATBIN). So a DS3 mesh is
/// cut by triangles into a few steps of it (<see cref="Steps"/>), each about 6% off at most in the light it takes.
/// </para>
/// <para>
/// <b>What is not there:</b> Elden Ring's sun is softened the same way and DS3's is not, which flattens such a surface in the
/// open; nearly all of DS3's stand indoors. Elden Ring has no such shader with a metal map, for glowing or layered surfaces, or
/// for meshes that bend with bones: those stay as they are and are counted.
/// </para>
/// </summary>
public static class MapTranslucency
{
    /// <summary>The template kinds: a whole surface, and one with cut-out edges.</summary>
    public const string Kind = "translucent", EdgeKind = "translucent-edge";

    /// <summary>Vanilla materials on the two shaders, tried in order.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Matbins = new Dictionary<string, string[]>
    {
        [Kind] = ["AEG813_010", "AEG813_030", "AEG813_040", "AEG813_050", "m16_00_775"],
        [EdgeKind] = ["m10_00_655", "m39_12_806", "m39_12_809", "m39_12_810"],
    };

    private static readonly IReadOnlyDictionary<string, string> Shaders = new Dictionary<string, string>
    {
        [Kind] = "M[AMSN_V][Ov_N][Translucency]",
        [EdgeKind] = "M[AMSN_V][Ov_N][Translucency]_Edge",
    };

    public static bool Is(string kind) => Matbins.ContainsKey(kind);

    /// <summary>The kind that lets light through in place of a plain one, or null when there is none.</summary>
    public static string? For(string kind) => kind switch { "opaque" => Kind, "edge" => EdgeKind, _ => null };

    // ---- DS3's side ----

    /// <summary>The steps a mesh is cut into, as DS3's number; under <see cref="Least"/> a surface is dense.</summary>
    public static readonly float[] Steps = [0, 0.12f, 0.3f, 0.65f, 1, 1.5f, 2.2f, 3.5f];

    private const float Least = 0.06f;

    // A step with fewer of a mesh's triangles than this joins the nearest one that has more.
    private const float FewestShare = 0.04f;

    /// <summary>GX05: what a material multiplies its vertices' numbers with; null when its shader doesn't have it.</summary>
    public static float? Scale(IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material m) =>
        m.GXIndex >= 0 && m.GXIndex < gxLists.Count && gxLists[m.GXIndex].FirstOrDefault(x => x.ID == "GX05") is { Data.Length: >= 4 } item
            ? BitConverter.ToSingle(item.Data, 0) is >= 0 and < 100 and var scale ? scale : 1
            : null;

    /// <summary>The step nearest to a number, as light: by what a lamp straight above leaves, (1 + t) / (1 + 2 t).</summary>
    public static int StepOf(float t)
    {
        if (!(t >= Least))
            return 0;
        static float Lit(float t) => (1 + t) / (1 + 2 * t);
        return Enumerable.Range(1, Steps.Length - 1).MinBy(i => MathF.Abs(Lit(Steps[i]) - Lit(t)));
    }

    /// <summary>
    /// Cuts every mesh that lets light through into its steps, each on a copy of its material, while DS3's vertex colours and GX
    /// lists are still there. Returns DS3's number for each of those copies.
    /// </summary>
    /// <param name="takes">Whether a mesh with this material is drawn on a shader that has a twin here.</param>
    /// <param name="gxLists">DS3's GX lists (the model holds Elden Ring's by now).</param>
    internal static Dictionary<FLVER2.Material, float> Apply(FLVER2 flver, Func<FLVER2.Mesh, FLVER2.Material, bool> takes, IReadOnlyList<FLVER2.GXList> gxLists, Stats stats)
    {
        var through = new Dictionary<FLVER2.Material, float>(ReferenceEqualityComparer.Instance);
        var copies = new Dictionary<(int Material, int Step), int>();
        foreach (var mesh in flver.Meshes.ToList())
        {
            int index = mesh.MaterialIndex;
            if (index < 0 || index >= flver.Materials.Count || Scale(gxLists, flver.Materials[index]) is not { } scale)
                continue;
            float Of(FLVER.Vertex v) => v.Colors.Count > 0 ? v.Colors[0].G * scale : 0;
            if (!mesh.Vertices.Any(v => Of(v) >= Least))
                continue;
            int Step(int[] tri) => StepOf((Of(mesh.Vertices[tri[0]]) + Of(mesh.Vertices[tri[1]]) + Of(mesh.Vertices[tri[2]])) / 3);
            var counts = new int[Steps.Length];
            foreach (var tri in Triangles(mesh))
                counts[Step(tri)]++;
            if (counts.Skip(1).Sum() == 0)
                continue;
            if (!takes(mesh, flver.Materials[index]))
            {
                Interlocked.Increment(ref stats.Dense);
                continue;
            }
            var joins = Join(counts);
            var steps = joins.Where((_, i) => counts[i] > 0).Distinct().Order().ToList();
            if (steps is [0])
                continue;
            // The mesh itself becomes its first step, so what is known of it stays with it.
            var parts = steps.Select((s, i) => (Step: s, Mesh: i == 0 ? mesh : MapOverlays.Copy(mesh))).ToList();
            var levels = mesh.Vertices.Select(Of).ToArray();
            foreach (var (step, part) in parts)
            {
                if (parts.Count > 1)
                    MapOverlays.Keep(part, tri => joins[StepOf((levels[tri[0]] + levels[tri[1]] + levels[tri[2]]) / 3)] == step);
                if (!ReferenceEquals(part, mesh))
                    flver.Meshes.Add(part);
                if (step == 0)
                    continue;
                if (!copies.TryGetValue((index, step), out int copy))
                {
                    var m = flver.Materials[index];
                    copies[(index, step)] = copy = flver.Materials.Count;
                    flver.Materials.Add(new FLVER2.Material { Name = string.Create(CultureInfo.InvariantCulture, $"{m.Name}#through{Steps[step]}"), MTD = m.MTD, GXIndex = m.GXIndex, Index = m.Index,
                        Textures = m.Textures.Select(t => MapOverlays.Clone(t, t.ParamName)).ToList() });
                    through[flver.Materials[copy]] = Steps[step];
                }
                part.MaterialIndex = copy;
                stats.Took(Steps[step]);
            }
        }
        return through;
    }

    // The full detail triangles.
    private static IEnumerable<int[]> Triangles(FLVER2.Mesh mesh)
    {
        foreach (var set in mesh.FaceSets.Where(f => f.Flags == FLVER2.FaceSet.FSFlags.None))
        {
            var tris = set.Triangulate(mesh.Vertices.Count < 0xFFFF);
            for (int i = 0; i + 2 < tris.Count; i += 3)
                if (Enumerable.Range(i, 3).All(k => tris[k] >= 0 && tris[k] < mesh.Vertices.Count))
                    yield return [tris[i], tris[i + 1], tris[i + 2]];
        }
    }

    // Which step each step is drawn as: a step of a few triangles is not worth a mesh of its own.
    private static int[] Join(int[] counts)
    {
        float least = FewestShare * counts.Sum();
        var kept = Enumerable.Range(0, counts.Length).Where(i => counts[i] > 0 && counts[i] >= least).ToList();
        if (kept.Count == 0)
            kept.Add(Array.IndexOf(counts, counts.Max()));
        return [.. Enumerable.Range(0, counts.Length).Select(i => kept.MinBy(k => Math.Abs(k - i)))];
    }

    // ---- Elden Ring's side ----

    /// <summary>Elden Ring's number for DS3's (see above; at D = .8 a lamp straight above is 2% too strong and one at 60 degrees 7%, a dense surface there 20%).</summary>
    public const float PerDs3 = 1.4f;

    /// <summary>The templates these MATBINs have, laid out as the shaders' inputs ask.</summary>
    public static IEnumerable<MapModelPort.MaterialTemplate> Templates(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var (kind, names) in Matbins)
            foreach (var name in names)
            {
                if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(kind, matbin))
                    continue;
                // Its numbers are in the MATBIN, so its GX list has no GXMD.
                var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
                gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
                yield return new MapModelPort.MaterialTemplate(kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx, MapSurfaces.Layout());
                break;
            }
    }

    // A second normal map (a weave, say) over the surface's own, and how strongly it shows; how much light comes through.
    private const string OverlaySlot = "_Texture2D_0_NormalMap", OverlayStrength = "float_1", Amount = "float_3";

    private static bool Usable(string kind, MATBIN matbin) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shaders[kind], StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(matbin.SourcePath)
        && matbin.Samplers.Count == 3 && matbin.Samplers.Count(IsOverlay) == 1
        && matbin.Samplers.Where(s => !IsOverlay(s)).Select(s => MapModelPort.Role(s.Type)).ToHashSet().SetEquals([("albedo", 0), ("normal", 0)])
        && new[] { OverlayStrength, Amount }.All(n => matbin.Params.Any(p => IsParam(p, n) && p.Value is float));

    private static bool IsOverlay(MATBIN.Sampler s) => s.Type.EndsWith(OverlaySlot, StringComparison.OrdinalIgnoreCase);

    private static bool IsParam(MATBIN.Param p, string name) => p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes DS3's number into a copy of the template's MATBIN (its colour and normal map are written as every plain material's).</summary>
    public static void Fill(string kind, MATBIN matbin, float through)
    {
        foreach (var sampler in matbin.Samplers.Where(IsOverlay))
            (sampler.Path, sampler.Unk14) = ("", Vector2.Zero);
        foreach (var param in matbin.Params)
            if (IsParam(param, OverlayStrength))
                param.Value = 0f;
            else if (IsParam(param, Amount))
                param.Value = through * PerDs3;
            // Cut where Elden Ring's plain cut-out materials are.
            else if (kind == EdgeKind && param.Name == "g_AlphaRef" && param.Value is int[] { Length: 2 })
                param.Value = new[] { 128, 0 };
    }

    /// <summary>What lets light through in one map, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>Meshes left dense, since Elden Ring has no such shader for them.</summary>
        public int Dense;

        /// <summary>Meshes by DS3's number.</summary>
        public readonly ConcurrentDictionary<float, int> Meshes = new();

        internal void Took(float step) => Meshes.AddOrUpdate(step, 1, (_, n) => n + 1);

        public string Summary => string.Create(CultureInfo.InvariantCulture, $"light through surfaces: {Meshes.Values.Sum()} meshes on Elden Ring's {Shaders[Kind]} (")
            + string.Join(", ", Meshes.OrderBy(m => m.Key).Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.Value} at {m.Key:0.##}")))
            + $"), {Dense} left dense (metal, glowing, layered or bending ones)";
    }
}
