using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's baked lightmaps (g_DOLTexture1/2, "40000000_m004511_gi_0000_00_dol_00/01"), read as brightness, so a ported
/// map piece can carry DS3's baked light per vertex (<see cref="MapModelPort"/>'s "lightmap" kind).
/// <para>
/// <b>Why (measured on Devin's PC, 2026-11-30, branch reports/grey-tunnels B-materials.md):</b> Firelink's side
/// tunnels drew as flat grey sheets. Their albedo textures are byte-identical to DS3's and DS3's own are flat light
/// grey (mean 120-145, standard deviation 11-14); a checkerboard test build (--tint-plain) showed the textures bound
/// and the texture coordinates varying. In DS3 the walls look dark and earthy because every lit map material
/// multiplies in a per-piece lightmap on its second UV set (on the tunnel walls it runs 0 to 140-185, mean 27-54; on
/// the floor 9-15, which is why floors looked right). Elden Ring has no shader that draws DS3's lightmaps (no
/// lightmap or occlusion sampler on any map material, no second real UV set: C-er-shaders.md), so the port dropped
/// them on every map.
/// </para>
/// <para>
/// Pieces DS3 draws through a lightmap atlas (one model placed many times, each placement lit in its own corner of a
/// shared texture through the map's .btab) are lit per placement by <see cref="MapLightmapVariants"/>, which reads the
/// atlases with <see cref="LoadAtlas"/>.
/// </para>
/// </summary>
public sealed class MapLightmaps
{
    private static readonly ConditionalWeakTable<GameArchives, MapLightmaps> PerGame = new();

    /// <summary>The lightmaps of one DS3 install (shared by every map of a port).</summary>
    public static MapLightmaps For(GameArchives ds3) => PerGame.GetValue(ds3, g => new MapLightmaps(g));

    private readonly GameArchives _ds3;
    // Each area's lightmaps as stored, per piece and atlases (only those: up to 1.0.1074 every texture of the area was
    // kept, 6.6 GB for the whole port, held to the end of port-maps).
    private readonly Dictionary<string, Dictionary<string, BinderFile>> _areas = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Lazy<Image?>> _images = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Lets go of what has been read (the maps are converted): a later <see cref="Find"/> reads it again.
    /// </summary>
    public static void Release(GameArchives ds3)
    {
        if (!PerGame.TryGetValue(ds3, out var lightmaps))
            return;
        lock (lightmaps._areas)
            lightmaps._areas.Clear();
        lightmaps._images.Clear();
    }

    private MapLightmaps(GameArchives ds3) => _ds3 = ds3;

    /// <summary>
    /// Where DS3 keeps an area's lightmaps: /map/mXX/gi_env_mXX.tpfbhd (every "_gi_..._dol_" texture of the area, the
    /// per-piece ones and the atlases). Read from Devin's DS3 on 2026-12-20 (Work\loop\tools\gidump): gi_env_m40 holds
    /// 1176 lightmaps, the area binders m40_0000-0003 none. Until then this looked in the area binders only, so
    /// <see cref="Find"/> found nothing and the 2026-12-09 build drew DS3's lightmap on 0 meshes of every map.
    /// </summary>
    public static IEnumerable<string> LightmapBinders(GameArchives ds3, string areaFolder)
    {
        var gi = $"/map/{areaFolder}/gi_env_{areaFolder}.tpfbhd";
        return ds3.Contains(gi) ? [gi] : [];
    }

    /// <summary>Whether the store keeps a DS3 texture: a baked lightmap ("_dol_"), per piece (<see cref="Find"/>) or an atlas (<see cref="LoadAtlas"/>).</summary>
    public static bool Kept(string name) => name.Contains("_dol_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a DS3 texture name is a per-piece lightmap the port can read (not an atlas).</summary>
    public static bool IsPieceLightmap(string name) =>
        name.Contains("_dol_", StringComparison.OrdinalIgnoreCase) && !name.Contains("atlas", StringComparison.OrdinalIgnoreCase);

    /// <summary>A DS3 lightmap of one map (by texture path), or null when the map's texture binders don't hold it.</summary>
    public Image? Find(string texturePath, MapId map)
    {
        var name = Path.GetFileNameWithoutExtension(ItemText.Leaf(texturePath));
        if (name.Length == 0 || !IsPieceLightmap(name))
            return null;
        var folder = map.ToString()[..3];
        return _images.GetOrAdd(folder + "/" + name, _ => new Lazy<Image?>(() => Load(folder, name))).Value;
    }

    /// <summary>
    /// An atlas lightmap (<see cref="MapLightmapVariants"/>): a material's own lightmap name with "_atlasNNN", the atlas
    /// number from the map's .btab ("40000000_m000110_gi_0000_00_dol_00_atlas000"). Not kept here: the caller keeps
    /// what one map needs (<see cref="MapLightmapVariants.AtlasCache"/>), as a map's atlases are large.
    /// </summary>
    public Image? LoadAtlas(string texturePath, int atlasId, MapId map)
    {
        var name = Path.GetFileNameWithoutExtension(ItemText.Leaf(texturePath));
        if (name.Length == 0 || !IsPieceLightmap(name) || atlasId is < 0 or > 999)
            return null;
        return Load(map.ToString()[..3], $"{name}_atlas{atlasId:000}");
    }

    private Image? Load(string folder, string name)
    {
        Dictionary<string, BinderFile> area;
        lock (_areas)
        {
            if (!_areas.TryGetValue(folder, out area!))
            {
                area = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
                foreach (var bhd in LightmapBinders(_ds3, folder))
                    foreach (var f in BXF4.Read(_ds3.Read(bhd), _ds3.Read(bhd[..^3] + "bdt")).Files)
                        if (MapTextures.TextureNameOf(f.Name) is var n && Kept(n))
                            area.TryAdd(n, f);
                _areas[folder] = area;
            }
        }
        if (!area.TryGetValue(name, out var file))
            return null;
        try
        {
            var tex = TPF.Read(DCX.Is(file.Bytes) ? DCX.Decompress(file.Bytes) : file.Bytes).Textures.FirstOrDefault();
            if (tex is null)
                return null;
            var (pixels, w, h) = MapSkyFades.Decode(tex.Bytes);
            if (pixels is null || w <= 0 || h <= 0)
                return null;
            // Brightness only: DS3's second lightmap is not a colour image (read as RGB it is green and purple).
            var lum = new float[w * h];
            for (int i = 0; i < lum.Length; i++)
                lum[i] = (0.299f * pixels[i].r + 0.587f * pixels[i].g + 0.114f * pixels[i].b) / 255f;
            return new Image(lum, w, h);
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or ArgumentException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>One lightmap's brightness, 0..1 per texel.</summary>
    public sealed class Image(float[] lum, int width, int height)
    {
        /// <summary>The brightness at a UV (bilinear, tiling).</summary>
        public float Sample(Vector2 uv)
        {
            float fx = (uv.X - MathF.Floor(uv.X)) * width - 0.5f, fy = (uv.Y - MathF.Floor(uv.Y)) * height - 0.5f;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
            float tx = fx - x0, ty = fy - y0;
            float At(int x, int y) => lum[(((y % height) + height) % height) * width + (((x % width) + width) % width)];
            return float.Lerp(float.Lerp(At(x0, y0), At(x0 + 1, y0), tx), float.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx), ty);
        }
    }

    /// <summary>
    /// How lit a vertex is, 0 (dark) to 1 (fully lit): the two lightmaps' brightness at its DS3 lightmap UV, summed and
    /// scaled by <see cref="Gain"/> (2, the swap test's value), clamped.
    /// </summary>
    public static float Mix(Image first, Image? second, Vector2 uv) =>
        Math.Clamp((first.Sample(uv) + (second?.Sample(uv) ?? 0)) * Gain, 0f, 1f);

    public const float Gain = 2f;
}
