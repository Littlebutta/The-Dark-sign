using System.Numerics;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// What DS3 keeps in a map piece's vertex colour alpha, and how a ported mesh keeps it. Up to 1.0.340 every ported
/// vertex was written fully solid and every two-layer material showed its first layer, which drew dark brick shards
/// across the ash around Firelink Shrine (map 1, Iudex Gundyr's circle and the steps up to the shrine).
/// <para>
/// Measured on m40's pieces (m000052, m000071, m000079, m000080; 2026-11-12):
/// <list type="bullet">
/// <item><b>Overlays.</b> One-layer map materials (M[ARSN]_l and the like) draw solid geometry with alpha 1 on every
/// vertex (cliffs, rocks). A paving or rubble layer laid over the ground is a separate mesh whose alpha fades it into
/// what lies under it: m000079's brick meshes have 37% of their vertices under 0.1 and a mean of 0.28. Elden Ring's
/// own map pieces keep the same channel (alpha alone varies, fading edges out), so the alpha is passed on, and the
/// triangles whose three corners are all under <see cref="OverlayCut"/> (at most half visible in DS3) are left out,
/// so an overlay can't stand solid where DS3 shows the ground under it even if the Elden Ring shader ignores the
/// channel.</item>
/// <item><b>Two-layer materials</b> (M[ARSN]_m, _l_m, _l_p_m, _p_m: GXFlver_ColDifSpcBumpMulMask): alpha is the
/// weight of the second layer (g_DiffuseTexture2 on UV 2, its own tiling) over the first (g_DiffuseTexture on UV 1),
/// pushed up or down per pixel by a blend mask texture. This is the formula of DS3's compiled shader
/// (<see cref="MapBlendEdges.SecondLayer"/>, read 2026-12-24): <b>alpha 0 is the first layer alone, alpha 1 the second
/// alone, whatever the mask says</b>. From 1.0.341 to 1.0.11xx the port had it the other way round (first alpha alone,
/// then mask x (1 - alpha)), reasoned from pictures: the walls of the Road of Sacrifices wore moss DS3 doesn't show there,
/// Firelink's brick was drawn as ash, and the far hills of the High Wall and the Painted World were bare rock.
/// <para>A mesh with one layer in sight is drawn with it. One that mixes stays whole on Elden Ring's two-layer map
/// shader ([Mb2], <see cref="MapLayeredMaterials"/>), its weight the alpha and its edge texture made from the mask
/// (<see cref="MapBlendEdges.MaskFit"/>). That shader reads one UV set, and DS3 three: the second layer's and the mask's
/// are written as tilings of the first (<see cref="UvScale"/>). A mask too large to repeat over the mesh is read at the
/// vertices instead. Only what has no such template (alpha-tested types) is still cut in two along the line where the
/// second layer's weight passes one half (<see cref="MapLayerContours"/>).</para></item>
/// </list>
/// Terrain blends (_2m/_3m/_4m, GSBlendMap: alpha 1 everywhere) are drawn by layer in <see cref="MapTerrainBlends"/>; grass (vertex colour sways it), snow, water and
/// scrolling materials keep their alpha meaning to themselves and are not touched.
/// </para>
/// </summary>
public static class MapOverlays
{
    /// <summary>A triangle whose three corners are all below this alpha is left out of an overlay mesh.</summary>
    public const float OverlayCut = 0.5f;

    /// <summary>Where a two-layer mesh has to be cut, the second layer covers the first from this weight.</summary>
    public const float SecondLayerFrom = 0.5f;

    public enum Kind { None, Overlay, TwoLayer }

    /// <summary>The name suffix of a two-layer material's second-layer copy.</summary>
    public const string SecondLayerSuffix = "_2";

    /// <summary>True for a DS3 two-layer map material type ("M[ARSN]_l_m").</summary>
    public static bool IsTwoLayerMtd(string mtd) => TwoLayerMtd.IsMatch(mtd);

    // DS3's two-layer shaders (ColDifSpcBumpMulMask): "M[ARSN]_m", "M[ARSN]_l_m", "M[ARSN]_l_p_m", "M[ARSN]_l_m_snow".
    private static readonly Regex TwoLayerMtd = new(@"_m(?![a-z0-9])", RegexOptions.IgnoreCase);
    // Alpha means something else (terrain blends 2m/3m/4m, grass sway, snow, water, scrolling, parallax, translucency).
    private static readonly Regex OtherAlpha = new(@"\dm|grass|snow|water|scroll|_p(?![a-z])|_tr(?![a-z])|NoLight", RegexOptions.IgnoreCase);

    /// <summary>What a DS3 map material keeps in vertex alpha.</summary>
    public static Kind KindOf(FLVER2.Material material)
    {
        var mtd = Path.GetFileNameWithoutExtension(ItemText.Leaf(material.MTD ?? ""));
        if (TwoLayerMtd.IsMatch(mtd))
            return material.Textures.Any(t => t.ParamName == "g_DiffuseTexture2" && t.Path.Length > 0) ? Kind.TwoLayer : Kind.None;
        if (OtherAlpha.IsMatch(mtd) || !mtd.StartsWith("M[", StringComparison.OrdinalIgnoreCase))
            return Kind.None;
        return Kind.Overlay;
    }

    /// <summary>What <see cref="Apply"/> did to one model, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>Two-layer meshes, and how each was drawn: with one layer, mixed by Elden Ring's shader, or cut in two.</summary>
        public int TwoLayerMeshes, FirstLayerMeshes, SecondLayerMeshes, MixedMeshes, CutMeshes;
        /// <summary>Of the mixed ones: how the second layer's and the mask's UV sets were written as tilings of the first.</summary>
        public int AlignedSecond, AlignedMask, VertexMask;
        /// <summary>Mixing two-layer meshes whose material names no blend mask.</summary>
        public int NoMaskMeshes;
        /// <summary>Triangles of the cut meshes, and of them the second layer's.</summary>
        public int SecondLayerTriangles, TwoLayerTriangles;
        /// <summary>Triangles added so the vertices can follow a mask (<see cref="Refine"/>).</summary>
        public int RefinedTriangles;
        /// <summary>One-layer meshes with vertex alpha under 1 drawn solid.</summary>
        public int SolidOverlayMeshes;

        public void Add(Stats other)
        {
            Interlocked.Add(ref TwoLayerMeshes, other.TwoLayerMeshes);
            Interlocked.Add(ref FirstLayerMeshes, other.FirstLayerMeshes);
            Interlocked.Add(ref SecondLayerMeshes, other.SecondLayerMeshes);
            Interlocked.Add(ref MixedMeshes, other.MixedMeshes);
            Interlocked.Add(ref CutMeshes, other.CutMeshes);
            Interlocked.Add(ref AlignedSecond, other.AlignedSecond);
            Interlocked.Add(ref AlignedMask, other.AlignedMask);
            Interlocked.Add(ref VertexMask, other.VertexMask);
            Interlocked.Add(ref NoMaskMeshes, other.NoMaskMeshes);
            Interlocked.Add(ref SecondLayerTriangles, other.SecondLayerTriangles);
            Interlocked.Add(ref TwoLayerTriangles, other.TwoLayerTriangles);
            Interlocked.Add(ref RefinedTriangles, other.RefinedTriangles);
            Interlocked.Add(ref SolidOverlayMeshes, other.SolidOverlayMeshes);
        }

        public string Summary =>
            $"vertex alpha: {SolidOverlayMeshes} one-layer meshes with vertex alpha under 1 drawn solid (DS3 draws them); "
            + $"{TwoLayerMeshes} two-layer meshes: {FirstLayerMeshes} show the first layer alone (alpha 0), {SecondLayerMeshes} the second alone (alpha 1), "
            + $"{MixedMeshes} mixed softly by Elden Ring's two-layer material (second layer in line with the first on {AlignedSecond}, mask on {AlignedMask}, "
            + $"mask read at the vertices on {VertexMask}, no mask named on {NoMaskMeshes}), {CutMeshes} cut in two "
            + $"({SecondLayerTriangles:N0} of {TwoLayerTriangles:N0} triangles show the second layer); {RefinedTriangles:N0} triangles added so vertices follow the masks";
    }

    /// <summary>
    /// Rewrites a DS3 FLVER's two-layer meshes in place (before the materials are converted): each is drawn with the one
    /// layer it shows, kept whole on a layered material (<paramref name="plan"/>), or cut in two. One-layer meshes are
    /// left as they are, drawn solid: their vertex alpha is not a fade (Firelink Shrine's tunnel walls, Undead
    /// Settlement's houses). Returns the meshes whose vertex alpha the converted vertices should keep (none here).
    /// </summary>
    public static HashSet<FLVER2.Mesh> Apply(FLVER2 flver, Stats stats, Func<string, MapMasks.Mask?>? masks = null, MapLayeredMaterials.Plan? plan = null)
    {
        var keepAlpha = new HashSet<FLVER2.Mesh>();
        var secondLayer = new Dictionary<int, int>();   // material index -> its second-layer copy
        foreach (var mesh in flver.Meshes.ToList())
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || mesh.Vertices.Count == 0)
                continue;
            var material = flver.Materials[mesh.MaterialIndex];
            var kind = KindOf(material);
            if (kind == Kind.Overlay && mesh.Vertices.Any(v => Alpha(v) < 0.999f))
                stats.SolidOverlayMeshes++;
            if (kind != Kind.TwoLayer)
                continue;

            stats.TwoLayerMeshes++;
            if (mesh.Vertices.Max(Alpha) <= 1.5f / 255)
            {
                stats.FirstLayerMeshes++;
                continue;
            }
            int Second()
            {
                if (!secondLayer.TryGetValue(mesh.MaterialIndex, out var second))
                {
                    flver.Materials.Add(SecondLayer(material));
                    secondLayer[mesh.MaterialIndex] = second = flver.Materials.Count - 1;
                }
                return second;
            }
            if (mesh.Vertices.Min(Alpha) >= 1 - 1.5f / 255)
            {
                mesh.MaterialIndex = Second();
                UseSecondUv(mesh);
                stats.SecondLayerMeshes++;
                continue;
            }
            var maskTexture = material.Textures.FirstOrDefault(t => t.ParamName == MaskParam && t.Path.Length > 0);
            if (maskTexture is null)
                stats.NoMaskMeshes++;
            float contrast = MapLayeredMaterials.MaskContrast(flver, material);
            if (plan is not null && plan.Has(2) && MapLayeredMaterials.Fits(material) && MapModelPort.Ds3Texture(material, "albedo") is not null)
            {
                Mix(flver, mesh, material, maskTexture, contrast, stats, masks, plan);
                stats.MixedMeshes++;
                continue;
            }

            // Cut in two: part 1 is the second layer, part 0 the first.
            var weight = SecondLayerWeight(mesh, maskTexture, contrast, stats, masks);
            var split = MapLayerContours.Split(mesh, 2, (v, _) => weight(v), _ => true, SecondLayerFrom, true, out _);
            int toSecond = MapLayerContours.Triangles(mesh, split[1]);
            var copy = Copy(mesh);
            stats.CutMeshes++;
            stats.SecondLayerTriangles += toSecond;
            stats.TwoLayerTriangles += toSecond + MapLayerContours.Triangles(mesh, split[0]);
            Use(mesh, split[0]);
            Use(copy, split[1]);
            if (copy.FaceSets.Any(f => f.Indices.Count > 0))
            {
                copy.MaterialIndex = Second();
                UseSecondUv(copy);
                flver.Meshes.Insert(flver.Meshes.IndexOf(mesh) + 1, copy);
            }
            if (mesh.FaceSets.All(f => f.Indices.Count == 0))
                flver.Meshes.Remove(mesh);
        }
        return keepAlpha;
    }

    /// <summary>The second layer's UV (DS3's UV 2) and tangent take the first's place.</summary>
    private static void UseSecondUv(FLVER2.Mesh mesh)
    {
        foreach (var v in mesh.Vertices)
        {
            if (v.UVs.Count > 1)
                v.UVs[0] = v.UVs[1];
            if (v.Tangents.Count > 1)
                v.Tangents[0] = v.Tangents[1];
        }
    }

    /// <summary>
    /// DS3's weight of the second layer at a mesh's vertices, the mask read at the detail the mesh can carry (its sides
    /// are halved first where the mask could change along them).
    /// </summary>
    private static Func<FLVER.Vertex, float> SecondLayerWeight(FLVER2.Mesh mesh, FLVER2.Texture? maskTexture, float contrast, Stats stats, Func<string, MapMasks.Mask?>? masks)
    {
        if (maskTexture is null || masks?.Invoke(maskTexture.Path) is not { } mask)
            return v => MapBlendEdges.SecondLayer(0.5f, Alpha(v), contrast);
        stats.RefinedTriangles += Refine(mesh, MaskSide);
        var tiling = MapLayeredMaterials.Tiling(maskTexture);
        int level = mask.LevelFor(MaskStep(mesh) * MathF.Max(tiling.X, tiling.Y));
        return v => MapBlendEdges.SecondLayer(mask.Sample(MaskUv(v) * tiling, level), Alpha(v), contrast);
    }

    /// <summary>A mask that repeats at least this often over a mesh has its place taken by its pattern (see <see cref="Mix"/>).</summary>
    public const float MaskRepeats = 1.5f;

    /// <summary>
    /// Keeps a two-layer mesh whole on Elden Ring's two-layer material. Its shader puts both layers and the edge texture on
    /// one UV set, each with a tiling. DS3's second layer and mask have UV sets of their own, which are often the first
    /// one scaled: then the tiling is exact. Where they are not, a texture that repeats over the mesh keeps DS3's size of
    /// pattern (not its place); a mask that hardly repeats says where the second layer lies, so its weight is worked out
    /// at the vertices and the edge texture is flat.
    /// </summary>
    private static void Mix(FLVER2 flver, FLVER2.Mesh mesh, FLVER2.Material material, FLVER2.Texture? maskTexture, float contrast, Stats stats,
        Func<string, MapMasks.Mask?>? masks, MapLayeredMaterials.Plan plan)
    {
        FLVER2.Texture? Texture(string param) => material.Textures.FirstOrDefault(t => t.ParamName == param && t.Path.Length > 0);
        static Vector2 First(FLVER.Vertex v) => v.UVs.Count > 0 ? new Vector2(v.UVs[0].X, v.UVs[0].Y) : default;
        static Vector2 Second(FLVER.Vertex v) => v.UVs.Count > 1 ? new Vector2(v.UVs[1].X, v.UVs[1].Y) : First(v);
        MapLayeredMaterials.Layer Layer(string albedo, string normal, string reflectance, Vector2 scale, string tint)
        {
            var a = Texture(albedo)!;
            var n = Texture(normal);
            return new(MapLayeredMaterials.Name(a), n is null ? null : MapLayeredMaterials.Name(n),
                MapLayeredMaterials.Tiling(a) * scale, MapLayeredMaterials.Tiling(n) * scale, tint,
                Texture(reflectance) is { } r ? MapLayeredMaterials.Name(r) : null);
        }
        var second = UvScale(mesh, First, Second, out bool aligned);
        if (aligned)
            stats.AlignedSecond++;
        MapLayeredMaterials.Layer[] layers =
        [
            Layer("g_DiffuseTexture", "g_BumpmapTexture", "g_SpecularTexture", Vector2.One, "DKS_tint_red"),
            Layer("g_DiffuseTexture2", "g_BumpmapTexture2", "g_SpecularTexture2", second, "DKS_tint_magenta"),
        ];

        // Bricks and stones with depth keep it: DS3's own shader mixes by the same curve (MapDs3Blends).
        void Keep(MapLayeredMaterials.Spec spec, float[] secondLayer)
        {
            var weights = new MapLayeredMaterials.Weights(secondLayer.Select(w => new Vector3(w, 0, 0)).ToArray(), null);
            if (MapDs3Blends.IsDeep(material) && plan.Takes(MapDs3Blends.Depth))
                MapDs3Blends.Keep(flver, mesh, spec, MapDs3Blends.OfPlain(flver, material), weights, plan, plan.Ds3Stats);
            else
                plan.Keep(flver, mesh, spec, weights);
        }

        var maskScale = maskTexture is null ? Vector2.One : UvScale(mesh, First, MaskUv, out aligned);
        var maskTiling = MapLayeredMaterials.Tiling(maskTexture);
        var span = Span(mesh, MaskUv) * maskTiling;
        if (maskTexture is null || aligned || MathF.Max(span.X, span.Y) >= MaskRepeats || masks?.Invoke(maskTexture.Path) is null)
        {
            if (maskTexture is not null && aligned)
                stats.AlignedMask++;
            var fit = MapBlendEdges.MaskFit(contrast);
            var edge = MapBlendEdges.Register(maskTexture is null ? null : MapLayeredMaterials.Name(maskTexture), fit.Table);
            Keep(new(layers, edge, maskTiling * maskScale, fit.K, fit.Sharpness, 1), mesh.Vertices.Select(Alpha).ToArray());
            return;
        }
        stats.VertexMask++;
        var weight = SecondLayerWeight(mesh, maskTexture, contrast, stats, masks);
        Keep(new(layers, null, Vector2.One, 0, 0, 1), mesh.Vertices.Select(weight).ToArray());
    }

    /// <summary>How far a UV set runs over a mesh.</summary>
    private static Vector2 Span(FLVER2.Mesh mesh, Func<FLVER.Vertex, Vector2> uv)
    {
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var v in mesh.Vertices)
            (min, max) = (Vector2.Min(min, uv(v)), Vector2.Max(max, uv(v)));
        return max - min;
    }

    /// <summary>
    /// The tiling of a mesh's first UV set that stands for another: the slope of one over the other per axis where they
    /// run in step (<paramref name="aligned"/>: over 98% of the variation explained on both axes), else the ratio of
    /// their density over the mesh's triangles, the same on both axes.
    /// </summary>
    public static Vector2 UvScale(FLVER2.Mesh mesh, Func<FLVER.Vertex, Vector2> first, Func<FLVER.Vertex, Vector2> other, out bool aligned)
    {
        double n = mesh.Vertices.Count;
        (double Slope, double Fit) Axis(Func<Vector2, double> of)
        {
            double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
            foreach (var v in mesh.Vertices)
            {
                double x = of(first(v)), y = of(other(v));
                sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y;
            }
            double xx = sxx - sx * sx / n, yy = syy - sy * sy / n, xy = sxy - sx * sy / n;
            return xx > 1e-9 && yy > 1e-9 ? (xy / xx, xy * xy / (xx * yy)) : (0, 0);
        }
        var u = Axis(p => p.X);
        var w = Axis(p => p.Y);
        aligned = u.Fit > 0.98 && w.Fit > 0.98;
        if (aligned)
            return new Vector2(MathF.Abs((float)u.Slope), MathF.Abs((float)w.Slope));
        double a = 0, b = 0;
        foreach (var (i, j, k) in FullTriangles(mesh, 20000))
            foreach (var (p, q) in new[] { (i, j), (j, k), (k, i) })
            {
                a += Vector2.DistanceSquared(first(mesh.Vertices[p]), first(mesh.Vertices[q]));
                b += Vector2.DistanceSquared(other(mesh.Vertices[p]), other(mesh.Vertices[q]));
            }
        return a > 1e-12 && b > 1e-12 ? new Vector2((float)Math.Clamp(Math.Sqrt(b / a), 1e-3, 1e3)) : Vector2.One;
    }

    /// <summary>The texture slot of a two-layer material's blend mask.</summary>
    public const string MaskParam = "g_BlendMaskTexture";

    /// <summary>
    /// The UV a two-layer vertex reads its blend mask at: the last set (after both layers' and, on _l_ materials, the
    /// lightmap's), or the first when the vertex has no set to itself.
    /// </summary>
    public static Vector2 MaskUv(FLVER.Vertex v)
    {
        if (v.UVs.Count == 0)
            return default;
        var uv = v.UVs[v.UVs.Count >= 3 ? v.UVs.Count - 1 : 0];
        return new Vector2(uv.X, uv.Y);
    }

    /// <summary>The full-detail triangles of a mesh, every one or an even spread of about <paramref name="most"/>.</summary>
    private static IEnumerable<(int A, int B, int C)> FullTriangles(FLVER2.Mesh mesh, int most)
    {
        foreach (var set in mesh.FaceSets.Where(f => f.Flags == FLVER2.FaceSet.FSFlags.None))
        {
            var tris = set.Triangulate(mesh.Vertices.Count < 0xFFFF);
            int count = tris.Count / 3, stride = Math.Max(1, count / Math.Max(1, most));
            for (int t = 0; t < count; t += stride)
            {
                int a = tris[3 * t], b = tris[3 * t + 1], c = tris[3 * t + 2];
                if (a >= 0 && b >= 0 && c >= 0 && a < mesh.Vertices.Count && b < mesh.Vertices.Count && c < mesh.Vertices.Count && a != b && b != c && a != c)
                    yield return (a, b, c);
            }
        }
    }

    /// <summary>
    /// The detail a mesh can carry of its blend mask: half the median length of its triangles' sides, in mask UV.
    /// </summary>
    public static float MaskStep(FLVER2.Mesh mesh)
    {
        var set = mesh.FaceSets.FirstOrDefault(f => f.Flags == FLVER2.FaceSet.FSFlags.None) ?? mesh.FaceSets.FirstOrDefault();
        if (set is null)
            return 0;
        var tris = set.Triangulate(mesh.Vertices.Count < 0xFFFF);
        var lengths = new List<float>();
        int stride = Math.Max(1, tris.Count / 3 / 2000) * 3;
        for (int i = 0; i + 2 < tris.Count; i += stride)
            for (int e = 0; e < 3; e++)
            {
                int a = tris[i + e], b = tris[i + (e + 1) % 3];
                if (a < 0 || b < 0 || a >= mesh.Vertices.Count || b >= mesh.Vertices.Count || a == b)
                    continue;
                lengths.Add(Vector2.Distance(MaskUv(mesh.Vertices[a]), MaskUv(mesh.Vertices[b])));
            }
        if (lengths.Count == 0)
            return 0;
        lengths.Sort();
        return lengths[lengths.Count / 2] / 2;
    }

    /// <summary>A masked two-layer triangle's sides are halved until none is longer than this (metres).</summary>
    public const float MaskSide = 0.5f;

    /// <summary>
    /// Halves every triangle side longer than <paramref name="side"/>, in every face set, until none is left (at
    /// most four times, and not past four times the triangles of a large mesh). Whether a side is halved depends on its length
    /// alone, so the triangles on both sides of it agree and no gap opens. Returns the full-detail triangles added.
    /// </summary>
    public static int Refine(FLVER2.Mesh mesh, float side)
    {
        bool restarts = mesh.Vertices.Count < 0xFFFF;
        var lists = mesh.FaceSets.Select(f => f.Triangulate(restarts).ToList()).ToList();
        int valid = mesh.Vertices.Count;
        for (int s = 0; s < lists.Count; s++)
        {
            var clean = new List<int>(lists[s].Count);
            for (int i = 0; i + 2 < lists[s].Count; i += 3)
                if (lists[s][i] >= 0 && lists[s][i + 1] >= 0 && lists[s][i + 2] >= 0 && lists[s][i] < valid && lists[s][i + 1] < valid && lists[s][i + 2] < valid)
                    clean.AddRange([lists[s][i], lists[s][i + 1], lists[s][i + 2]]);
            lists[s] = clean;
        }
        int Full() => mesh.FaceSets.Select((f, s) => f.Flags == FLVER2.FaceSet.FSFlags.None ? lists[s].Count / 3 : 0).Sum();
        int before = Full(), limit = Math.Max(before * 4, 4096);
        var mids = new Dictionary<(int, int), int>();
        float sq = side * side;
        int Mid(int a, int b)
        {
            if (Vector3.DistanceSquared(mesh.Vertices[a].Position, mesh.Vertices[b].Position) <= sq)
                return -1;
            var key = a < b ? (a, b) : (b, a);
            if (!mids.TryGetValue(key, out int at))
            {
                mids[key] = at = mesh.Vertices.Count;
                mesh.Vertices.Add(MapLayerContours.Lerp(mesh.Vertices[key.Item1], mesh.Vertices[key.Item2], 0.5f));
            }
            return at;
        }
        bool changed = false;
        for (int pass = 0; pass < 4 && Full() < limit; pass++)
        {
            bool any = false;
            for (int s = 0; s < lists.Count; s++)
            {
                var tris = lists[s];
                var next = new List<int>(tris.Count * 2);
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    int n = (ab >= 0 ? 1 : 0) + (bc >= 0 ? 1 : 0) + (ca >= 0 ? 1 : 0);
                    if (n == 0)
                    {
                        next.AddRange([a, b, c]);
                        continue;
                    }
                    any = true;
                    // Turn the triangle so the halved sides come first.
                    if (n == 1 && bc >= 0 || n == 2 && ab < 0)
                        (a, b, c, ab, bc, ca) = (b, c, a, bc, ca, ab);
                    else if (n == 1 && ca >= 0 || n == 2 && bc < 0)
                        (a, b, c, ab, bc, ca) = (c, a, b, ca, ab, bc);
                    if (n == 3)
                        next.AddRange([a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca]);
                    else if (n == 2)
                        next.AddRange([ab, b, bc, a, ab, bc, a, bc, c]);
                    else
                        next.AddRange([a, ab, c, ab, b, c]);
                }
                lists[s] = next;
            }
            if (!any)
                break;
            changed = true;
        }
        if (!changed)
            return 0;
        for (int s = 0; s < lists.Count; s++)
        {
            mesh.FaceSets[s].Indices = lists[s];
            mesh.FaceSets[s].TriangleStrip = false;
        }
        return Full() - before;
    }

    public static float Alpha(FLVER.Vertex v) => v.Colors.Count > 0 ? v.Colors[0].A : 1f;

    /// <summary>A copy of a two-layer material that shows its second layer through the first layer's texture slots.</summary>
    public static FLVER2.Material SecondLayer(FLVER2.Material m)
    {
        var copy = new FLVER2.Material { Name = m.Name + SecondLayerSuffix, MTD = m.MTD, GXIndex = m.GXIndex, Index = m.Index };
        foreach (var t in m.Textures)
        {
            // "g_DiffuseTexture2" is now the first slot; "g_DOLTexture2" has no "g_DOLTexture" and stays as it is.
            if (t.ParamName.EndsWith('2') && m.Textures.Any(o => o.ParamName == t.ParamName[..^1]))
                continue;
            var second = m.Textures.FirstOrDefault(o => o.ParamName == t.ParamName + "2" && o.Path.Length > 0);
            copy.Textures.Add(Clone(second ?? t, t.ParamName));
        }
        return copy;
    }

    internal static FLVER2.Texture Clone(FLVER2.Texture t, string param) =>
        new(param, t.Path, t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C);

    /// <summary>
    /// Keeps only the triangles <paramref name="keep"/> accepts in every face set (as triangle lists) and drops the
    /// vertices no face set uses any more. Returns (triangles left out, triangles before) for the full detail sets.
    /// </summary>
    internal static (int Cut, int Total) Keep(FLVER2.Mesh mesh, Func<int[], bool> keep)
    {
        int cut = 0, total = 0;
        bool restarts = mesh.Vertices.Count < 0xFFFF;
        foreach (var set in mesh.FaceSets)
        {
            var tris = set.Triangulate(restarts);
            var kept = new List<int>(tris.Count);
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                int[] tri = [tris[i], tris[i + 1], tris[i + 2]];
                if (tri.Any(x => x < 0 || x >= mesh.Vertices.Count))
                    continue;
                bool ok = keep(tri);
                if (set.Flags == FLVER2.FaceSet.FSFlags.None)
                {
                    total++;
                    if (!ok)
                        cut++;
                }
                if (ok)
                    kept.AddRange(tri);
            }
            set.Indices = kept;
            set.TriangleStrip = false;
        }
        Compact(mesh);
        return (cut, total);
    }

    /// <summary>Gives each face set its new triangle list and drops the vertices none of them uses.</summary>
    internal static void Use(FLVER2.Mesh mesh, List<int>[] triangles)
    {
        for (int s = 0; s < mesh.FaceSets.Count; s++)
        {
            mesh.FaceSets[s].Indices = [.. triangles[s]];
            mesh.FaceSets[s].TriangleStrip = false;
        }
        Compact(mesh);
    }

    /// <summary>Drops vertices no face set names and renumbers the indices.</summary>
    private static void Compact(FLVER2.Mesh mesh)
    {
        var map = new int[mesh.Vertices.Count];
        Array.Fill(map, -1);
        var vertices = new List<FLVER.Vertex>();
        foreach (var set in mesh.FaceSets)
            for (int i = 0; i < set.Indices.Count; i++)
            {
                int old = set.Indices[i];
                if (map[old] < 0)
                {
                    map[old] = vertices.Count;
                    vertices.Add(mesh.Vertices[old]);
                }
                set.Indices[i] = map[old];
            }
        mesh.Vertices = vertices;
    }

    internal static FLVER2.Mesh Copy(FLVER2.Mesh mesh) => new()
    {
        UseBoneWeights = mesh.UseBoneWeights,
        MaterialIndex = mesh.MaterialIndex,
        NodeIndex = mesh.NodeIndex,
        BoneIndices = [.. mesh.BoneIndices],
        BoundingBox = mesh.BoundingBox,
        VertexBuffers = mesh.VertexBuffers.Select(b => new FLVER2.VertexBuffer(b.LayoutIndex)).ToList(),
        FaceSets = mesh.FaceSets.Select(f => new FLVER2.FaceSet(f.Flags, f.TriangleStrip, f.CullBackfaces, f.Unk06, [.. f.Indices])).ToList(),
        Vertices = mesh.Vertices.Select(CopyVertex).ToList(),
    };

    /// <summary>A copy of a vertex that stays on its source's node (an object that keeps its nodes, <see cref="MapModelPort.CarryNode"/>).</summary>
    private static FLVER.Vertex CopyVertex(FLVER.Vertex v)
    {
        var copy = new FLVER.Vertex(v);
        MapModelPort.CarryNode(v, copy);
        return copy;
    }
}
