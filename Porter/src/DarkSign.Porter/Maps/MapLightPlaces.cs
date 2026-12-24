using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Where DS3 reads its baked light with a place's settings instead of the map's. DS3 switches to a place's draw params
/// (mAA_BB_0N00) while the player stands on a collision that names it (<see cref="MapAtmosphere.WriteScenes"/>), and
/// four of those files hold "Dominant Light" values of their own: a place of the High Wall (lightmaps 0.9 x 0.9, 0.8, 0.5
/// with offset 0, the map 0.5 with 0.55), of Lothric Castle (1 with 0.7 and the probes at 0.01, the map 0.5 with 1 and
/// probes at 1), of Archdragon Peak (0.1 with 0.01, the map 0.9 with 0.85) and of Irithyll Dungeon (0.2 with 0.8, the map
/// 1 with 0). Elden Ring's light volumes are one per map, so each surface and each probe takes the settings of the place
/// whose floor it stands over: the ones DS3 has while the player is there to see it.
/// </summary>
public sealed class MapLightPlaces
{
    /// <summary>A place's baked light: how it reads lightmaps, its light scale and its probes' against the map's.</summary>
    public readonly record struct Place(int Sub, MapSurfaceLight.Decode Decode, float Light, float Probes);

    private readonly Dictionary<int, Place> _places;
    private readonly Dictionary<(int X, int Z), List<(float Y, int Sub)>> _floors = [];

    /// <summary>Where a floor that names a place lies on one that names none (DS3's floor copies), the place's is the nearer.</summary>
    private const float Tie = 0.25f;

    /// <summary>The width of a floor cell, and how far sideways a floor is looked for (metres).</summary>
    public const float Cell = 1.5f, Reach = 6;

    /// <param name="floors">Collision triangles with the place the player is in on them (0 for the map's own).</param>
    public MapLightPlaces(IEnumerable<Place> places, IEnumerable<(int Sub, IReadOnlyList<(Vector3 A, Vector3 B, Vector3 C)> Triangles)> floors)
    {
        _places = places.ToDictionary(p => p.Sub);
        foreach (var (sub, triangles) in floors)
            foreach (var (a, b, c) in triangles)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (!(MathF.Abs(n.Y) > 0.5f * n.Length()))
                    continue;
                // A small triangle may hold no cell's middle: its own middle stands for it.
                Add((a + b + c) / 3, sub);
                int x1 = Index(MathF.Max(a.X, MathF.Max(b.X, c.X))), z1 = Index(MathF.Max(a.Z, MathF.Max(b.Z, c.Z)));
                for (int x = Index(MathF.Min(a.X, MathF.Min(b.X, c.X))); x <= x1; x++)
                    for (int z = Index(MathF.Min(a.Z, MathF.Min(b.Z, c.Z))); z <= z1; z++)
                        if (MapGround.HeightAt(a, b, c, (x + 0.5f) * Cell, (z + 0.5f) * Cell) is { } y)
                            Add(new Vector3((x + 0.5f) * Cell, y, (z + 0.5f) * Cell), sub);
            }
    }

    public IReadOnlyCollection<Place> Places => _places.Values;

    private static int Index(float v) => (int)MathF.Floor(v / Cell);

    private void Add(Vector3 at, int sub)
    {
        var key = (Index(at.X), Index(at.Z));
        if (!_floors.TryGetValue(key, out var list))
            _floors[key] = list = [];
        if (!list.Any(f => f.Sub == sub && MathF.Abs(f.Y - at.Y) < 0.5f))
            list.Add((at.Y, sub));
    }

    // Cells by distance from the middle one, to the reach.
    private static readonly (int X, int Z, float Away)[] Around = [.. Enumerable.Range(-(int)(Reach / Cell), 2 * (int)(Reach / Cell) + 1)
        .SelectMany(x => Enumerable.Range(-(int)(Reach / Cell), 2 * (int)(Reach / Cell) + 1).Select(z => (x, z, MathF.Sqrt(x * x + z * z) * Cell)))
        .Where(c => c.Item3 <= Reach).OrderBy(c => c.Item3)];

    /// <summary>
    /// The place whose floor a spot belongs to: the nearest floor under it, a metre up counting as half a metre sideways
    /// (a high wall belongs to the floor at its foot). A surface is asked for from a metre in front of it
    /// (<paramref name="normal"/>), in the room it faces. Null for the map's own.
    /// </summary>
    public Place? At(Vector3 position, Vector3 normal = default)
    {
        var from = position + normal;
        int cx = Index(from.X), cz = Index(from.Z), best = 0;
        float nearest = float.MaxValue;
        foreach (var (x, z, away) in Around)
        {
            if (away - Tie >= nearest)
                break;
            if (!_floors.TryGetValue((cx + x, cz + z), out var list))
                continue;
            foreach (var (y, sub) in list)
                if (y <= from.Y + 0.5f && away + MathF.Max(from.Y - y, 0) / 2 - (sub != 0 ? Tie : 0) is var far && far < nearest)
                    (nearest, best) = (far, sub);
        }
        return _places.TryGetValue(best, out var place) ? place : null;
    }

    /// <summary>The place a collision switches to: the last it names that DS3 has a file for, or 0.</summary>
    public static int Named(MSB3.Part.Collision c, IReadOnlySet<int> available) => MapAtmosphere.SceneSubs(c).LastOrDefault(available.Contains);

    /// <summary>
    /// The map's places with baked-light settings of their own and the floors they hold for, or null when none has any
    /// (then every surface reads the map's). A line for the log beside it.
    /// </summary>
    public static (MapLightPlaces? Places, string? Line) Read(GameArchives ds3, MapId id, MSB3 msb)
    {
        var baseFile = MapLightScale.ReadDs3(ds3, id);
        if (baseFile is null)
            return (null, null);
        var files = msb.Parts.Collisions.SelectMany(MapAtmosphere.SceneSubs).Where(n => n <= 99).Distinct().Order()
            .Select(n => (Sub: n, Path: MapAtmosphere.Ds3GparamPaths(id, n).FirstOrDefault(ds3.Contains))).Where(f => f.Path is not null).ToList();
        var ds3Reference = MapLightScale.ReadDs3(ds3, MapLightScale.Ds3Reference);
        var own = files.Select(f => Of(f.Sub, baseFile, MapAtmosphere.MergePlace(MapLightScale.ReadDs3(ds3, id)!, GPARAM.Read(ds3.Read(f.Path!))), ds3Reference))
            .OfType<Place>().ToList();
        if (own.Count == 0 || !MapGround.ReadBinders(ds3, id).TryGetValue("h", out var binder))
            return (null, null);
        var available = files.Select(f => f.Sub).ToHashSet();
        var floors = msb.Parts.Collisions.GroupBy(c => Named(c, available))
            .SelectMany(g => MapGround.Place(msb, binder, g.ToHashSet().Contains).Select(s => (g.Key, (IReadOnlyList<(Vector3, Vector3, Vector3)>)s.Triangles)));
        return (new MapLightPlaces(own, floors), "places with baked light of their own: " + string.Join(", ", own.Select(p => string.Create(CultureInfo.InvariantCulture,
            $"{p.Sub} (scale {p.Decode.Scale.X:0.##}/{p.Decode.Scale.Y:0.##}/{p.Decode.Scale.Z:0.##}, offset {p.Decode.Offset:0.##}, light x{p.Light:0.##}, probes x{p.Probes:0.###}, {msb.Parts.Collisions.Count(c => Named(c, available) == p.Sub)} floors)"))));
    }

    /// <summary>A place's settings against its map's, or null when they are the same.</summary>
    /// <param name="merged">The place's file laid over the map's (<see cref="MapAtmosphere.MergePlace"/>).</param>
    public static Place? Of(int sub, GPARAM baseFile, GPARAM merged, GPARAM? ds3Reference)
    {
        var decode = MapSurfaceLight.DecodeOf(merged);
        var (here, map) = (MapLightScale.For(null, ds3Reference, merged), MapLightScale.For(null, ds3Reference, baseFile));
        return decode == MapSurfaceLight.DecodeOf(baseFile) && here.Light == map.Light && here.Sky == map.Sky
            ? null : new Place(sub, decode, here.Light / map.Light, here.Sky / map.Sky);
    }
}
