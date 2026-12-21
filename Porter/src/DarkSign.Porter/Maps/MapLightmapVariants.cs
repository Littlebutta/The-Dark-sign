using System.Collections.Concurrent;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's baked light on models it places more than once (a tunnel section, a wall block, a floor tile): each placement
/// is lit from its own corner of a shared lightmap atlas. The material names the model's lightmap
/// ("40000000_m000110_gi_0000_00_dol_00"), the map's .btab gives each placement (by part name) an atlas number and a
/// corner (UV scale and offset), and the atlas is that name with "_atlasNNN" in the area's gi_env binder. Elden Ring
/// has no lightmaps, so the port bakes DS3's light into the model's vertex colours (<see cref="MapModelPort"/>'s
/// "lightmap" kind), and a model placed many times needs one copy per lighting: this plans those copies.
/// <para>
/// <b>Why (measured on Devin's DS3, 2026-12-21, Work\loop\tools\gidump lmshare / lmvariants):</b> on Firelink 3,555
/// of 4,057 map pieces are placements of 37 such models (one tunnel piece 1,678 times), and every one of them was
/// drawn without DS3's light (the 12-20 build lit only models placed once). Placements of one model differ a lot in
/// light (High Wall: a piece's mean light 0.15 in one placement, 0.73 in another), but many are alike: placements are
/// grouped by how close their baked light is (mean difference per vertex at most <see cref="Tolerances"/>[0]) and each
/// group becomes one model, lit from its first placement's atlas corner. The group with the most placements keeps the
/// DS3 model number; the others get new numbers (<see cref="FirstNumber"/> up). A map's copies may add at most
/// <see cref="ExtraVertexBudget"/> vertices: past it the tolerance rises step by step, and past the last step the
/// largest models keep one lighting.
/// </para>
/// </summary>
public sealed class MapLightmapVariants
{
    /// <summary>How close two placements' light must be to share a model, tried in order until the map fits its budget.</summary>
    public static readonly float[] Tolerances = [0.06f, 0.08f, 0.10f, 0.14f, 0.20f, 0.30f];

    /// <summary>At most this many lightings of one model.</summary>
    public const int MaxVariantsPerModel = 32;

    /// <summary>At most this many vertices added to one map by copies (Firelink needs about 0.5 million).</summary>
    public const long ExtraVertexBudget = 4_000_000;

    /// <summary>New model numbers start here (DS3 uses up to 9xxxxx for stand-ins, so free numbers are searched).</summary>
    public const int FirstNumber = 700_000;

    /// <summary>One lighting of a model: the DS3 model it is a copy of and the atlas corner it is lit from.</summary>
    public sealed class Variant(string ds3Model, int atlasId, Vector2 offset, Vector2 scale, Func<string, int, MapLightmaps.Image?> atlas)
    {
        public string Ds3Model { get; } = ds3Model;
        public int AtlasId { get; } = atlasId;
        public Vector2 Offset { get; } = offset;
        public Vector2 Scale { get; } = scale;

        /// <summary>The atlas lightmap this lighting reads for a material's lightmap path, or null.</summary>
        public MapLightmaps.Image? Atlas(string texturePath) => atlas(texturePath, AtlasId);

        /// <summary>Where a vertex's DS3 lightmap UV falls in the atlas.</summary>
        public Vector2 Place(Vector2 uv) => uv * Scale + Offset;
    }

    /// <summary>Elden Ring model number ("000110", "700003") -> its lighting.</summary>
    public IReadOnlyDictionary<string, Variant> Models => _models;

    /// <summary>DS3 part name -> the model number it now uses, for the parts that moved to a copy.</summary>
    public IReadOnlyDictionary<string, string> MovedParts => _moved;

    public string Summary { get; private set; } = "lightmap atlases: none";

    private readonly Dictionary<string, Variant> _models = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _moved = new(StringComparer.Ordinal);

    public static MapLightmapVariants None => new();

    /// <summary>For the self-tests: a plan with these lightings and moved parts.</summary>
    internal static MapLightmapVariants ForTests(Dictionary<string, Variant> models, Dictionary<string, string> moved)
    {
        var plan = new MapLightmapVariants();
        foreach (var (k, v) in models)
            plan._models[k] = v;
        foreach (var (k, v) in moved)
            plan._moved[k] = v;
        return plan;
    }

    /// <summary>
    /// Plans the lightings of one DS3 map's models placed more than once. <paramref name="atlas"/> reads an atlas by a
    /// material's lightmap path and atlas number (<see cref="MapLightmaps.FindAtlas"/>).
    /// </summary>
    public static MapLightmapVariants Plan(GameArchives ds3, MapId ds3Id, MSB3 ds3Msb, Func<string, int, MapLightmaps.Image?> atlas)
    {
        var plan = new MapLightmapVariants();
        var btabPath = $"/map/{ds3Id}/{ds3Id}_0000.btab.dcx";
        if (!ds3.Contains(btabPath))
            return plan;
        var btab = BTAB.Read(ds3.Read(btabPath));
        var corners = btab.Entries.GroupBy(e => e.PartName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var groups = ds3Msb.Parts.MapPieces.GroupBy(p => MapPorter.ModelNumber(p.ModelName), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 && g.Any(p => corners.ContainsKey(p.Name)))
            .OrderBy(g => g.Key, StringComparer.Ordinal).ToList();

        // Each placement's baked light per vertex of the model's lightmapped meshes, side by side per model.
        var light = new (string Model, long Vertices, List<MSB3.Part.MapPiece> Parts, List<float[]> Mixes)?[groups.Count];
        Parallel.For(0, groups.Count, Parallelism.Options, i =>
        {
            var g = groups[i];
            var path = MapPorter.Ds3MapBndPath(ds3Id, g.Key);
            if (!ds3.Contains(path))
                return;
            List<FLVER2> flvers;
            try
            {
                flvers = BND4.Read(ds3.Read(path)).Files.Where(f => FLVER2.Is(f.Bytes)).Select(f => FLVER2.Read(f.Bytes)).ToList();
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
            {
                return;
            }
            var lit = flvers.SelectMany(f => f.Meshes.Select(m => (Mesh: m, Material: f.Materials[m.MaterialIndex])))
                .Where(x => x.Mesh.Vertices.Count > 0 && x.Mesh.Vertices.All(v => v.UVs.Count >= 2))
                .Select(x => (x.Mesh, Dol1: Dol(x.Material, "g_DOLTexture1"), Dol2: Dol(x.Material, "g_DOLTexture2")))
                .Where(x => x.Dol1 is not null).ToList();
            if (lit.Count == 0)
                return;
            var parts = g.Where(p => corners.ContainsKey(p.Name)).ToList();
            var mixes = new List<float[]>();
            var kept = new List<MSB3.Part.MapPiece>();
            foreach (var part in parts)
            {
                var c = corners[part.Name];
                var v = new Variant(g.Key, c.AtlasID, c.UVOffset, c.UVScale, atlas);
                var mix = new float[lit.Sum(x => x.Mesh.Vertices.Count)];
                int k = 0;
                bool found = true;
                foreach (var (mesh, dol1, dol2) in lit)
                {
                    if (v.Atlas(dol1!) is not { } first)
                    {
                        found = false;
                        break;
                    }
                    var second = dol2 is null ? null : v.Atlas(dol2);
                    foreach (var vertex in mesh.Vertices)
                        mix[k++] = MapLightmaps.Mix(first, second, v.Place(new Vector2(vertex.UVs[1].X, vertex.UVs[1].Y)));
                }
                if (!found)
                    continue;
                mixes.Add(mix);
                kept.Add(part);
            }
            if (kept.Count > 0)
                light[i] = (g.Key, flvers.Sum(f => f.Meshes.Sum(m => (long)m.Vertices.Count)), kept, mixes);
        });
        var models = light.Where(x => x is not null).Select(x => x!.Value).ToList();
        if (models.Count == 0)
        {
            plan.Summary = $"lightmap atlases: no model placed more than once is lit from one ({btab.Entries.Count} atlas corners in the map's .btab)";
            return plan;
        }

        // The tightest tolerance that keeps the copies inside the budget; past the last, the largest models keep one.
        float tolerance = Tolerances[^1];
        List<int[]> groupsOf = [];
        long extra = 0;
        foreach (var t in Tolerances)
        {
            groupsOf = models.Select(m => Cluster(m.Mixes, t, MaxVariantsPerModel)).ToList();
            extra = models.Select((m, i) => groupsOf[i].Max() * m.Vertices).Sum();
            tolerance = t;
            if (extra <= ExtraVertexBudget)
                break;
        }
        int collapsed = 0;
        foreach (var i in Enumerable.Range(0, models.Count).OrderByDescending(i => models[i].Vertices * groupsOf[i].Max()).ThenBy(i => models[i].Model, StringComparer.Ordinal))
        {
            if (extra <= ExtraVertexBudget)
                break;
            extra -= groupsOf[i].Max() * models[i].Vertices;
            groupsOf[i] = new int[groupsOf[i].Length];
            collapsed++;
        }

        // Numbers: the largest group keeps the DS3 model; the others take free numbers in model order.
        var used = ds3Msb.Models.MapPieces.Select(m => MapPorter.ModelNumber(m.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int next = FirstNumber;
        string NewNumber()
        {
            while (used.Contains(next.ToString("D6")))
                next++;
            used.Add(next.ToString("D6"));
            return (next++).ToString("D6");
        }
        int copies = 0, moved = 0, placements = 0;
        for (int i = 0; i < models.Count; i++)
        {
            var (model, vertices, parts, _) = models[i];
            var assign = groupsOf[i];
            int count = assign.Max() + 1;
            var largest = Enumerable.Range(0, count).OrderByDescending(g => assign.Count(a => a == g)).ThenBy(g => g).First();
            placements += parts.Count;
            for (int g = 0; g < count; g++)
            {
                // The group's lighting is its first placement's.
                var first = parts[Array.IndexOf(assign, g)];
                var c = corners[first.Name];
                var number = g == largest ? model : NewNumber();
                plan._models[number] = new Variant(model, c.AtlasID, c.UVOffset, c.UVScale, atlas);
                if (g == largest)
                    continue;
                copies++;
                for (int p = 0; p < parts.Count; p++)
                    if (assign[p] == g)
                    {
                        plan._moved[parts[p].Name] = number;
                        moved++;
                    }
            }
        }
        plan.Summary = $"lightmap atlases: {placements} placements of {models.Count} models placed more than once lit per placement from DS3's atlases, "
                       + $"as {models.Count + copies} models ({copies} copies, {extra:N0} more vertices; {moved} placements moved to a copy; "
                       + $"tolerance {tolerance:0.00}{(collapsed > 0 ? $", {collapsed} largest models kept one lighting to stay inside {ExtraVertexBudget:N0} vertices" : "")})";
        return plan;
    }

    private static string? Dol(FLVER2.Material m, string slot) =>
        m.Textures.FirstOrDefault(t => t.ParamName == slot && t.Path.Length > 0) is { } t
        && MapLightmaps.IsPieceLightmap(Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path))) ? t.Path : null;

    /// <summary>
    /// Groups placements by their light (in order: a placement joins the first group whose first placement is within
    /// <paramref name="tolerance"/> mean difference per vertex, or starts a new one; past <paramref name="cap"/> groups,
    /// the closest). Returns each placement's group, numbered from 0 in order of first use.
    /// </summary>
    public static int[] Cluster(IReadOnlyList<float[]> mixes, float tolerance, int cap)
    {
        var groups = new int[mixes.Count];
        var heads = new List<float[]>();
        for (int p = 0; p < mixes.Count; p++)
        {
            int best = -1;
            double bestDistance = double.MaxValue;
            for (int h = 0; h < heads.Count; h++)
            {
                var d = Distance(mixes[p], heads[h]);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = h;
                }
            }
            if (best < 0 || (bestDistance > tolerance && heads.Count < cap))
            {
                heads.Add(mixes[p]);
                best = heads.Count - 1;
            }
            groups[p] = best;
        }
        return groups;
    }

    private static double Distance(float[] a, float[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++)
            sum += Math.Abs(a[i] - b[i]);
        return a.Length == 0 ? 0 : sum / a.Length;
    }

    /// <summary>
    /// Points the moved parts of the ported map at their copies and lists the copies as models (each a copy of its DS3
    /// model's entry, named for the copy).
    /// </summary>
    public void Apply(MSBE msb, MapId erId)
    {
        if (_moved.Count == 0)
            return;
        var entries = msb.Models.MapPieces.ToDictionary(m => MapPorter.ModelNumber(m.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var part in msb.Parts.MapPieces)
        {
            if (!_moved.TryGetValue(part.Name, out var number) || !_models.TryGetValue(number, out var variant))
                continue;
            var name = "m" + number;
            if (!entries.ContainsKey(number))
            {
                entries.TryGetValue(variant.Ds3Model, out var template);
                MsbPort.AddModel(msb.Models.MapPieces, name, template, erId);
                entries[number] = msb.Models.MapPieces[^1];
            }
            part.ModelName = name;
        }
    }

    /// <summary>A per-map cache of atlas lightmaps for <see cref="Plan"/> and the conversion, dropped with the map.</summary>
    public static Func<string, int, MapLightmaps.Image?> AtlasCache(MapLightmaps lightmaps, MapId ds3Id)
    {
        var cache = new ConcurrentDictionary<(string, int), Lazy<MapLightmaps.Image?>>();
        return (path, id) => cache.GetOrAdd((path, id), k => new Lazy<MapLightmaps.Image?>(() => lightmaps.LoadAtlas(k.Item1, k.Item2, ds3Id))).Value;
    }
}
