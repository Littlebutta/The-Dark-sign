using System.Numerics;
using HKLib.hk2018;
using SoulsFormats;
using Ds3 = HKX2;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The floor of a map, read from its own collision (the h and l binders, every collision part placed): where a
/// character put down at a point would stand, or that it would fall. A DS3 map (<see cref="LoadDs3"/>) or an Elden Ring
/// one (<see cref="LoadEr"/>). Shared by <see cref="MapCollisionDiag"/> (the report) and the porter's placements
/// (<see cref="WaveRosters"/>: co-op wave enemies stood on a ring that left 6 of Vordt's 19 spots over no floor or only
/// the low-detail one; they fell to their death at every wave and Elden Ring handed their drops to the player, in game
/// 2026-12-22).
/// </summary>
public sealed class MapGround
{
    /// <summary>One collision file's triangles for one part, in map coordinates, with their bounds.</summary>
    public sealed record Surface(string File, Vector3 Min, Vector3 Max, List<(Vector3 A, Vector3 B, Vector3 C)> Triangles);

    /// <summary>Surfaces per binder kind ("h", "l"); a kind the map has no binder for is missing.</summary>
    public IReadOnlyDictionary<string, List<Surface>> Surfaces { get; }

    public MapGround(IReadOnlyDictionary<string, List<Surface>> surfaces) => Surfaces = surfaces;

    /// <summary>What the read left out, for the diag: "kind: what (count)" (shapes it can't decode, files no part uses).</summary>
    public SortedDictionary<string, int> Skipped { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether there is collision to answer from (a map with no h binder has none: callers then don't check).</summary>
    public bool Known => Surfaces.TryGetValue("h", out var h) && h.Count > 0;

    /// <summary>A DS3 map: both binders read, every file placed by the collision parts that use it.</summary>
    public static MapGround LoadDs3(GameArchives ds3, MapId map, MSB3 msb)
    {
        var surfaces = new Dictionary<string, List<Surface>>();
        foreach (var (kind, files) in ReadBinders(ds3, map))
            surfaces[kind] = Place(msb, files);
        return new MapGround(surfaces);
    }

    /// <summary>
    /// An Elden Ring map (its own collision, as the game has it), placed by its layout's collision parts, and the
    /// collision of its assets for which <paramref name="assetNear"/> holds (by position; all with null). Elden Ring
    /// builds catacombs, caves, tunnels and many field arenas from assets whose floor is in the asset's own
    /// /asset/aeg/aegNNN/aegNNN_MMM_[hl].geomhkxbnd binder, not the map's: with the map's alone, 27 of the 50 wave rooms
    /// had no floor anywhere near the boss (12-22 build: every roster copy went on the boss's spot).
    /// </summary>
    public static MapGround LoadEr(GameArchives er, MapId map, MSBE msb, Func<Vector3, bool>? assetNear = null)
    {
        var surfaces = new Dictionary<string, List<Surface>>();
        var skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Skip(string what) => skipped[what] = skipped.GetValueOrDefault(what) + 1;
        foreach (var kind in new[] { "h", "l" })
        {
            var path = MapCollisions.ErBinderPath(map, kind);
            if (!er.Contains(path))
                continue;
            var bxf = BXF4.Read(er.Read(path), er.Read(path[..^3] + "bdt"));
            var compendiumFile = bxf.Files.FirstOrDefault(f => f.Name.Contains(".compendium", StringComparison.OrdinalIgnoreCase));
            var compendium = compendiumFile is null ? null : DCX.Is(compendiumFile.Bytes) ? DCX.Decompress(compendiumFile.Bytes) : compendiumFile.Bytes;
            var list = new List<Surface>();
            foreach (var f in bxf.Files.Where(f => f != compendiumFile && f.Name.Contains(".hkx", StringComparison.OrdinalIgnoreCase)))
            {
                var leaf = ItemText.Leaf(f.Name);
                var number = MapCollisions.ModelNumberOf(leaf);
                var parts = msb.Parts.Collisions.Where(c => MapPorter.ModelNumber(c.ModelName ?? "") == number)
                    .Select(c => new PartPlace(c.Name, c.Position, c.Rotation, c.Scale)).ToList();
                if (parts.Count == 0)
                {
                    Skip($"{kind}: file no collision part uses");
                    continue;
                }
                var root = CollisionPort.Read(DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes, compendium);
                var bodies = root.m_namedVariants.Select(v => v.m_variant).OfType<hknpPhysicsSceneData>()
                    .SelectMany(s => s.m_systemDatas).SelectMany(s => s?.m_bodyCinfos ?? []).ToList();
                foreach (var b in bodies)
                    Skip($"{kind}: body shape {b.m_shape?.GetType().Name ?? "none"}");
                list.AddRange(PlaceFile(leaf, parts, CollisionPort.Decode(root),
                    (name, b) => (bodies.FirstOrDefault(x => x.m_name == name) ?? (b < bodies.Count ? bodies[b] : null)) is { } body
                        ? (body.m_position, body.m_orientation, body.m_name, (int)body.m_materialId) : null));
            }
            // The assets' own collision, one binder per asset model and kind, read once and placed by each asset part.
            foreach (var byModel in msb.Parts.Assets.Where(a => !string.IsNullOrEmpty(a.ModelName) && (assetNear?.Invoke(a.Position) ?? true))
                         .GroupBy(a => a.ModelName.ToLowerInvariant()))
            {
                var model = byModel.Key;
                if (model.Length < 7 || !model.StartsWith("aeg", StringComparison.Ordinal))
                    continue;
                var assetPath = $"/asset/aeg/{model[..6]}/{model}_{kind}.geomhkxbnd.dcx";
                if (!er.Contains(assetPath))
                {
                    Skip($"{kind}: asset model with no collision binder");
                    continue;
                }
                var parts = byModel.Select(a => new PartPlace(a.Name, a.Position, a.Rotation, a.Scale)).ToList();
                try
                {
                    var bnd = BND4.Read(er.Read(assetPath));
                    var assetCompendium = bnd.Files.FirstOrDefault(f => f.Name.Contains(".compendium", StringComparison.OrdinalIgnoreCase)) is { } c
                        ? (DCX.Is(c.Bytes) ? DCX.Decompress(c.Bytes) : c.Bytes) : null;
                    foreach (var f in bnd.Files.Where(f => f.Name.Contains(".hkx", StringComparison.OrdinalIgnoreCase)))
                    {
                        var root = CollisionPort.Read(DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes, assetCompendium);
                        var bodies = root.m_namedVariants.Select(v => v.m_variant).OfType<hknpPhysicsSceneData>()
                            .SelectMany(s => s.m_systemDatas).SelectMany(s => s?.m_bodyCinfos ?? []).ToList();
                        foreach (var b in bodies)
                            Skip($"{kind}: asset body shape {b.m_shape?.GetType().Name ?? "none"}");
                        list.AddRange(PlaceFile(ItemText.Leaf(f.Name), parts, CollisionPort.Decode(root),
                            (name, b) => (bodies.FirstOrDefault(x => x.m_name == name) ?? (b < bodies.Count ? bodies[b] : null)) is { } body
                                ? (body.m_position, body.m_orientation, body.m_name, (int)body.m_materialId) : null));
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Skip($"{kind}: asset collision that didn't read ({ex.GetType().Name})");
                }
            }
            surfaces[kind] = list;
        }
        var ground = new MapGround(surfaces);
        foreach (var (k, v) in skipped)
            ground.Skipped[k] = v;
        return ground;
    }

    /// <summary>Where a collision part puts its model (either game's layout).</summary>
    public sealed record PartPlace(string Name, Vector3 Position, Vector3 Rotation, Vector3 Scale);

    /// <summary>The DS3 h and l collision files of a map, read (kinds the map has no binder for are left out).</summary>
    public static Dictionary<string, List<(string Leaf, Ds3.hkRootLevelContainer Root)>> ReadBinders(GameArchives ds3, MapId map)
    {
        var result = new Dictionary<string, List<(string, Ds3.hkRootLevelContainer)>>();
        foreach (var kind in new[] { "h", "l" })
        {
            var path = MapCollisions.Ds3BinderPath(map, kind);
            if (!ds3.Contains(path))
                continue;
            var bxf = BXF4.Read(ds3.Read(path), ds3.Read(path[..^3] + "bdt"));
            result[kind] = bxf.Files.Where(f => f.Name.EndsWith(".hkx.dcx", StringComparison.OrdinalIgnoreCase))
                .Select(f => (ItemText.Leaf(f.Name), CollisionPort.ReadDs3(DCX.Decompress(f.Bytes)))).ToList();
        }
        return result;
    }

    /// <summary>
    /// Where a character put down at the point stands: the highest h surface from <paramref name="up"/> above to
    /// <paramref name="down"/> below it, when the l collision also has a surface there (within the same window, give or
    /// take a metre: the two are made separately). Null: it would fall (or the map has no h binder).
    /// </summary>
    public float? Floor(Vector3 p, float up = 1.5f, float down = 2.5f)
    {
        if (Ground(Surfaces.GetValueOrDefault("h"), p, up, down) is not { } h)
            return null;
        if (Surfaces.ContainsKey("l") && Ground(Surfaces["l"], p, up + 1, down + 1) is null)
            return null;
        return h.Y;
    }

    internal static IEnumerable<Ds3.hknpBodyCinfo> Bodies(Ds3.hkRootLevelContainer root) =>
        (root.m_namedVariants ?? []).Select(v => v.m_variant).OfType<Ds3.hknpPhysicsSceneData>()
        .SelectMany(s => s.m_systemDatas ?? []).SelectMany(s => s.m_bodyCinfos ?? []);

    /// <summary>Every DS3 file's triangles in map coordinates: body transform, then each collision part that uses the model.</summary>
    /// <param name="which">Only the collision parts this holds for (null: all).</param>
    public static List<Surface> Place(MSB3 msb, List<(string Leaf, Ds3.hkRootLevelContainer Root)> files, Func<MSB3.Part.Collision, bool>? which = null)
    {
        var result = new List<Surface>();
        foreach (var (leaf, root) in files)
        {
            var number = MapCollisions.ModelNumberOf(leaf);
            var parts = msb.Parts.Collisions.Where(c => MapPorter.ModelNumber(c.ModelName) == number && which?.Invoke(c) != false)
                .Select(c => new PartPlace(c.Name, c.Position, c.Rotation, c.Scale)).ToList();
            if (parts.Count == 0)
                continue;
            var bodies = Bodies(root).ToList();
            result.AddRange(PlaceFile(leaf, parts, CollisionPort.Decode(root),
                (name, b) => (bodies.FirstOrDefault(x => x.m_name == name) ?? (b < bodies.Count ? bodies[b] : null)) is { } body
                    ? (body.m_position, body.m_orientation, body.m_name, (int)body.m_materialId) : null));
        }
        return result;
    }

    /// <summary>One file's bodies placed by each part (the body's own transform first). <paramref name="body"/>: the
    /// body record for a decoded body (its name, its index), or null when there is none.</summary>
    private static IEnumerable<Surface> PlaceFile(string leaf, List<PartPlace> parts, List<CollisionPort.BodyTriangles> decoded,
        Func<string?, int, (Vector4 Position, Quaternion Orientation, string? Name, int Material)?> body)
    {
        foreach (var part in parts)
        {
            const float rad = MathF.PI / 180;
            var r = part.Rotation;
            var scale = part.Scale == Vector3.Zero ? Vector3.One : part.Scale;
            var partM = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationX(r.X * rad) * Matrix4x4.CreateRotationZ(r.Z * rad)
                        * Matrix4x4.CreateRotationY(r.Y * rad) * Matrix4x4.CreateTranslation(part.Position);
            for (int b = 0; b < decoded.Count; b++)
            {
                var info = body(decoded[b].Name, b);
                var bodyM = info is not { } i ? Matrix4x4.Identity
                    : Matrix4x4.CreateFromQuaternion(i.Orientation == default ? Quaternion.Identity : i.Orientation)
                      * Matrix4x4.CreateTranslation(i.Position.X, i.Position.Y, i.Position.Z);
                var m = bodyM * partM;
                var tris = new List<(Vector3, Vector3, Vector3)>();
                foreach (var (a, bb, c) in decoded[b].Triangles)
                    tris.Add((Vector3.Transform(a, m), Vector3.Transform(bb, m), Vector3.Transform(c, m)));
                if (tris.Count == 0)
                    continue;
                var lo = new Vector3(float.MaxValue);
                var hi = new Vector3(float.MinValue);
                foreach (var (a, bb, c) in tris)
                {
                    lo = Vector3.Min(lo, Vector3.Min(a, Vector3.Min(bb, c)));
                    hi = Vector3.Max(hi, Vector3.Max(a, Vector3.Max(bb, c)));
                }
                yield return new Surface($"{leaf} ({part.Name}) body {b}/{decoded.Count} '{info?.Name}' material {info?.Material}", lo, hi, tris);
            }
        }
    }

    /// <summary>The highest surface from <paramref name="up"/> above the point to <paramref name="down"/> below it.</summary>
    public static (float Y, string File)? Ground(List<Surface>? surfaces, Vector3 p, float up = 2, float down = 30)
    {
        if (surfaces is null)
            return null;
        (float Y, string File)? best = null;
        foreach (var s in surfaces)
        {
            if (p.X < s.Min.X || p.X > s.Max.X || p.Z < s.Min.Z || p.Z > s.Max.Z || p.Y - down > s.Max.Y || p.Y + up < s.Min.Y)
                continue;
            foreach (var (a, b, c) in s.Triangles)
                if (HeightAt(a, b, c, p.X, p.Z) is { } y && y <= p.Y + up && y >= p.Y - down && (best is null || y > best.Value.Y))
                    best = (y, s.File);
        }
        return best;
    }

    /// <summary>Every surface crossing the vertical line through the point, within the range above and below it.</summary>
    public static List<(float Y, string File)> Column(List<Surface> surfaces, Vector3 p, float range)
    {
        var hits = new List<(float, string)>();
        foreach (var s in surfaces)
        {
            if (p.X < s.Min.X || p.X > s.Max.X || p.Z < s.Min.Z || p.Z > s.Max.Z || p.Y - range > s.Max.Y || p.Y + range < s.Min.Y)
                continue;
            foreach (var (a, b, c) in s.Triangles)
                if (HeightAt(a, b, c, p.X, p.Z) is { } y && MathF.Abs(y - p.Y) <= range)
                    hits.Add((y, s.File));
        }
        return hits.OrderByDescending(h => h.Item1).ToList();
    }

    /// <summary>The height of the triangle at (x, z), seen from above; null when (x, z) is outside it.</summary>
    public static float? HeightAt(Vector3 a, Vector3 b, Vector3 c, float x, float z)
    {
        var d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
        if (MathF.Abs(d) < 1e-9f)
            return null;
        var u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
        var v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
        var w = 1 - u - v;
        if (u < -1e-4f || v < -1e-4f || w < -1e-4f)
            return null;
        return u * a.Y + v * b.Y + w * c.Y;
    }
}
