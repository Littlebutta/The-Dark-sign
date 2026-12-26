using System.Collections.Concurrent;
using System.Numerics;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's own reflection cubes for the ported map's rooms. Up to now every room reflected one even grey (the host arena's
/// mean, dimmed by the room's share of open sky), so metal, wet stone and polished floors showed nothing of the room they are in.
/// <para>What the two games do (PC loop, 2026-12-24, claude/blue-shade-ab-reports, reports/ds3-shaders "Reflection cubes" and
/// reports/cubes):</para>
/// <list type="bullet">
/// <item>DS3 has 493 cubes, in /map/mXX/mXX_envmap.tpf.dcx, named mXX_YY_GILMnnnn after their environment point (BC6H, 128 or
/// 256 texels, 7 or 8 levels). The draw params' "Env Map" group names each environment box's cube (EnvMapId: m40's boxes
/// 203 to 209 all take cube 202) and a strength (ColorScale: 0.5 in Firelink Shrine's hall, 1 nearly everywhere else).</item>
/// <item>Both shaders read the cube along the reflected ray and pick the level by gloss g: DS3 min(6.5 (1 - g), 6), Elden Ring
/// M (1 - g), M being the cube's last level (5 on the arenas' 6-level cubes, read in a frame capture). So Elden Ring's level l
/// of n takes DS3's level min(6.5 l / (n - 1), 6) (<see cref="SourceLevel"/>).</item>
/// <item>Elden Ring multiplies the cube by the light volume's brightness at the spot over the brightness it had where the cube
/// was taken (g_ivShLuminance0, the point's volume info entry), DS3 doesn't. The step is off when the entry's fourth number
/// is 0, as in the vanilla m45_02 (<see cref="NoLightRatio"/>). In the port every room had the arena's entry, so each
/// reflection was scaled by the room's light over the arena's.</item>
/// </list>
/// A cube holds light the room sends back, so it goes on the scale of all of DS3's light in the port: times the map's
/// light scale over pi (<see cref="MapLampStrength.LampShare"/>), times ColorScale.
/// <para>Cubes are written the size Stormveil's rooms have (128 texels, 5 levels in the high detail binder, 64 in the others),
/// which is DS3's own size, and their points say so (UnkT24, UnkT28). Not yet seen in game: that those two fields follow the size.</para>
/// </summary>
public static class MapReflections
{
    /// <summary>Stormveil's room cubes: 128 texels wide in the high detail binder, 64 in the other two, 5 levels each.</summary>
    public const int HighSize = 128, LowSize = 64, Levels = 5;

    /// <summary>One DS3 cube as a ported point's: whose, how bright, and written once per size (seven times of day share it).</summary>
    public sealed class Reflection(int number, EnvironmentCube cube, float scale, float degrees, Vector3? position)
    {
        private readonly ConcurrentDictionary<(int Size, int Levels), byte[]> _written = new();

        public int Number { get; } = number;
        public float Scale { get; } = scale;
        /// <summary>Where DS3 took the cube, in the layout's space: the shader corrects the reflection for the room from there.</summary>
        public Vector3? Position { get; } = position;

        /// <summary>The cube as a DDS file with <paramref name="host"/>'s header at the given size.</summary>
        public byte[] Write(byte[] host, int size, int levels) =>
            _written.GetOrAdd((size, levels), _ => cube.WriteAs(EnvironmentCube.Shaped(host, size, levels), degrees, new Vector3(Scale), l => SourceLevel(l, levels)));
    }

    /// <summary>The DS3 level that shows on the same surfaces as Elden Ring's level <paramref name="level"/> of <paramref name="levels"/>.</summary>
    public static float SourceLevel(int level, int levels) => levels < 2 ? 0 : MathF.Min(6.5f * level / (levels - 1), 6);

    /// <summary>DS3's cubes of a map by environment point.</summary>
    public static Dictionary<int, EnvironmentCube> Read(GameArchives ds3, MapId map)
    {
        var cubes = new Dictionary<int, EnvironmentCube>();
        var path = $"/map/{map.AreaFolder}/{map.AreaFolder}_envmap.tpf.dcx";
        if (!ds3.Contains(path))
            return cubes;
        var raw = ds3.Read(path);
        foreach (var t in TPF.Read(DCX.Is(raw) ? DCX.Decompress(raw) : raw).Textures)
        {
            var m = Regex.Match(t.Name ?? "", @"^(m\d\d_\d\d)_GILM(\d{4})$", RegexOptions.IgnoreCase);
            if (m.Success && map.ToString().StartsWith(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase) && EnvironmentCube.Read(t.Bytes, out _) is { } cube)
                cubes[int.Parse(m.Groups[2].Value)] = cube;
        }
        return cubes;
    }

    /// <summary>The draw params' "Env Map" rows: each environment box's cube and its strength.</summary>
    public static Dictionary<int, (int Cube, float Scale)> Rows(GPARAM? gparam)
    {
        var rows = new Dictionary<int, (int Cube, float Scale)>();
        if (gparam is null || MapAtmosphere.Group(gparam, "Env Map") is not { } group)
            return rows;
        GPARAM.Param? Named(string end) => group.Params.FirstOrDefault(p => p.Name1.EndsWith(end, StringComparison.OrdinalIgnoreCase));
        var scales = Named("ColorScale") is { } s ? s.ValueIDs.Zip(s.Values).GroupBy(v => v.First).ToDictionary(g => g.Key, g => Convert.ToSingle(g.First().Second)) : [];
        if (Named("EnvMapId") is { } ids)
            foreach (var (row, cube) in ids.ValueIDs.Zip(ids.Values))
                rows.TryAdd(row, (Convert.ToInt32(cube), scales.GetValueOrDefault(row, 1)));
        return rows;
    }

    /// <summary>
    /// Gives every volume's point the cube DS3 shows in the box of the same number, and the map-wide volume (open ground no
    /// DS3 box covers) the cube of the map's largest box. Returns a line for the log.
    /// </summary>
    /// <param name="lightScale">DS3's light on the port's scale (<see cref="MapLightScale.Scale.Light"/>).</param>
    /// <param name="degrees">How far the cubes are turned with the map.</param>
    public static string Give(IReadOnlyList<MapBakedLight.Volume> volumes, MSBE msb, MSB3 ds3, IReadOnlyDictionary<int, EnvironmentCube> cubes,
        IReadOnlyDictionary<int, (int Cube, float Scale)> rows, float lightScale, float degrees)
    {
        if (cubes.Count == 0 || volumes.Count == 0)
            return cubes.Count == 0 ? "reflections: DS3 has no reflection cubes for this map; the even grey ones stay" : "reflections: no light volumes to go with";
        var places = new Dictionary<int, Vector3>();
        foreach (var p in ds3.Regions.EnvironmentMapPoints)
            places.TryAdd(MapLightAreas.NumberOf(p.Name), p.Position);
        var written = new Dictionary<(int Cube, float Scale), Reflection>();
        Reflection? For(int box)
        {
            var (number, scale) = rows.TryGetValue(box, out var row) ? row : (box, 1f);
            if (!cubes.TryGetValue(number, out var cube))
                return null;
            if (!written.TryGetValue((number, scale), out var r))
                written[(number, scale)] = r = new Reflection(number, cube, lightScale * MapLampStrength.LampShare * scale, degrees,
                    places.TryGetValue(number, out var at) ? at : null);
            return r;
        }

        var open = MapLightAreas.Read(ds3).OrderByDescending(a => a.Size.X * a.Size.Y * a.Size.Z).Select(a => For(a.SharesPoint >= 0 ? a.SharesPoint : a.Number)).FirstOrDefault(r => r is not null);
        var without = new List<int>();
        int given = 0;
        foreach (var volume in volumes)
        {
            bool mapWide = volume.Number == MapBakedLight.PointNumber;
            volume.Reflection = mapWide ? open : For(volume.Number) ?? open;
            if (volume.Reflection is not { } reflection)
                continue;
            given++;
            if (!mapWide && reflection == open && For(volume.Number) is null)
                without.Add(volume.Number);
            if (msb.Regions.EnvironmentMapPoints.FirstOrDefault(p => MapLightAreas.NumberOf(p.Name) == volume.Number) is not { } point)
                continue;
            (point.UnkT24, point.UnkT28) = (LowSize, Levels);
            if (!mapWide && reflection.Position is { } place)
                point.Position = place;
        }
        var scales = written.Values.Select(r => r.Scale).Order().ToArray();
        return FormattableString.Invariant($"reflections: {given} of {volumes.Count} light volumes got DS3's own cubes ({written.Count} of the map's {cubes.Count}), ")
               + (scales.Length == 0 ? "none written" : FormattableString.Invariant($"at {scales[0]:0.###} to {scales[^1]:0.###} of DS3's strength (its light scale over pi, times Env Map ColorScale)"))
               + (open is null ? "" : $", cube {open.Number} for open ground")
               + (without.Count > 0 ? $"; DS3 names no cube for {string.Join(", ", without.Take(8))}: open ground's" : "");
    }

    /// <summary>port-maps step, after <see cref="MapBakedLight.Build"/> and before the binders are written.</summary>
    public static string Port(GameArchives ds3, GameArchives er, MapId ds3Id, MSBE msb, MSB3? ds3Msb, IReadOnlyList<MapBakedLight.Volume> volumes) =>
        ds3Msb is null ? "reflections: no DS3 layout" :
        Give(volumes, msb, ds3Msb, Read(ds3, ds3Id), Rows(MapLightScale.ReadDs3(ds3, ds3Id)), MapLightScale.For(ds3, er, ds3Id).Light, 0);

    /// <summary>
    /// A volume info entry with the light at the cube's place taken out: <c>int 1, int 0, x, y, z, w, float 1</c>, the four in the
    /// middle being the volume's directional light and mean brightness there (measured over Stormveil's 124 points: w is
    /// 0.98 in step with the volume's). At 0, as in the vanilla m45_02, a cube shows as it is.
    /// </summary>
    public static byte[] NoLightRatio(byte[] entry)
    {
        var bytes = (byte[])entry.Clone();
        if (bytes.Length == 28)
            bytes.AsSpan(8, 16).Clear();
        return bytes;
    }
}
