using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's colour grading (lighting audit gap 8, 2026-12-21). Both games grade the picture through a 16x16x16 colour
/// lookup table (a 16 x 256 RGBA DDS, TPF format 105) that the draw params pick by number: ColorGrading group,
/// Yebis-LutSourceId N = texture "mAA_BB_CGradingNNNN" in the area's file, /map/mAA/mAA_cgrading.tpf.dcx in DS3
/// (Firelink m40_00_0000.gparam: LUT 3, m40_00_CGrading0003) and /map/mAA/common/mAA_cgrading.tpf.dcx in Elden Ring
/// (Stormveil m10_00_0000.gparam: LUT 0, m10_00_CGrading0000). The port used to switch grading off (the host
/// colosseum's LUT tinted DS3's colours), so every DS3 map lost its own grading. Now each slot's draw params keep
/// DS3's LUT number, and DS3's LUT is written into the slot's area file under the slot's name.
/// <para>Elden Ring has no grading file for the colosseum areas (m19, m38, m45; m11 has one): one is written; an
/// area that has one keeps every vanilla table. Unproven until seen in game: that Elden Ring loads an area file the
/// base game does not ship, and that a DS3 table means the same in Elden Ring's pipeline (both are Yebis).</para>
/// </summary>
public static class MapColourGrading
{
    private static readonly object Lock = new();
    // ER area -> texture name -> DDS
    private static readonly Dictionary<int, SortedDictionary<string, byte[]>> Tables = [];
    private static readonly Dictionary<int, TPF?> Ds3Files = [];

    public static string Ds3File(int area) => $"/map/m{area:D2}/m{area:D2}_cgrading.tpf.dcx";
    public static string ErFile(int area) => $"/map/m{area:D2}/common/m{area:D2}_cgrading.tpf.dcx";
    public static string TableName(MapId id, int lut) => $"m{id.Area:D2}_{id.Block:D2}_CGrading{lut:D4}";

    /// <summary>Forgets an earlier port's tables (port-maps start).</summary>
    public static void Clear()
    {
        lock (Lock)
        {
            Tables.Clear();
            Ds3Files.Clear();
        }
    }

    /// <summary>DS3's LUT number in a draw params file, or null when grading is off or not set.</summary>
    public static int? Ds3Lut(GPARAM ds3)
    {
        var g = MapAtmosphere.Group(ds3, "ColorGrading");
        if (g is null || MapAtmosphere.Value<int>(g, "Yebis-ColorGrading-Enable") is not 1)
            return null;
        return MapAtmosphere.Value<int>(g, "Yebis-LutSourceId") is { } id && id >= 0 ? id : null;
    }

    /// <summary>
    /// Registers DS3 map <paramref name="ds3Id"/>'s LUT <paramref name="lut"/> for slot <paramref name="erId"/>.
    /// Returns the LUT number for the slot's draw params, or null when DS3's table isn't found (grading then goes off).
    /// </summary>
    public static int? Take(GameArchives ds3, MapId ds3Id, MapId erId, int? lut)
    {
        if (lut is not { } n)
            return null;
        byte[]? dds;
        lock (Lock)
        {
            if (!Ds3Files.TryGetValue(ds3Id.Area, out var tpf))
            {
                var path = Ds3File(ds3Id.Area);
                tpf = ds3.Contains(path) ? TPF.Read(ds3.Read(path)) : null;
                Ds3Files[ds3Id.Area] = tpf;
            }
            dds = tpf?.Textures.FirstOrDefault(t => t.Name.Equals(TableName(ds3Id, n), StringComparison.OrdinalIgnoreCase))?.Bytes;
            if (dds is null)
                return null;
            if (!Tables.TryGetValue(erId.Area, out var area))
                Tables[erId.Area] = area = new SortedDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            area[TableName(erId, n)] = dds;
        }
        return n;
    }

    /// <summary>port-maps step, after every map: writes each slot area's grading file. Returns a line for the log.</summary>
    public static string Write(PorterContext ctx, GameArchives er)
    {
        Dictionary<int, SortedDictionary<string, byte[]>> tables;
        lock (Lock)
            tables = Tables.ToDictionary(kv => kv.Key, kv => new SortedDictionary<string, byte[]>(kv.Value, StringComparer.OrdinalIgnoreCase));
        if (tables.Count == 0)
            return "colour grading: no DS3 table carried";
        // Any vanilla grading file gives the compression and the TPF settings the game reads.
        var template = er.Contains(ErFile(10)) ? ErFile(10) : null;
        var parts = new List<string>();
        foreach (var (area, mine) in tables.OrderBy(kv => kv.Key))
        {
            var path = ErFile(area);
            var own = er.Contains(path);
            var source = own ? path : template;
            if (source is null)
            {
                parts.Add($"m{area:D2}: no Elden Ring grading file to copy the format from; skipped");
                continue;
            }
            var (bytes, compression) = er.ReadWithCompression(source);
            var tpf = TPF.Read(bytes);
            var like = tpf.Textures.FirstOrDefault();
            if (!own)
                tpf.Textures.Clear();
            // An earlier --only run's tables for other slots of the area stay.
            var target = ctx.ModPath(MapPorter.ModParts(path));
            if (File.Exists(target))
                foreach (var t in TPF.Read(File.ReadAllBytes(target)).Textures)
                    if (!mine.ContainsKey(t.Name) && !tpf.Textures.Any(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase)))
                        tpf.Textures.Add(t);
            foreach (var (name, dds) in mine)
            {
                tpf.Textures.RemoveAll(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                tpf.Textures.Add(new TPF.Texture(name, like?.Format ?? 105, like?.Flags1 ?? 0, dds, TPF.TPFPlatform.PC) { Type = TPF.TexType.Texture, Mipmaps = like?.Mipmaps ?? 1 });
            }
            tpf.Textures.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, DcxPack.Compress(tpf.Write(), compression));
            parts.Add($"m{area:D2}: {string.Join(", ", mine.Keys)}{(own ? " (added to Elden Ring's own tables)" : "")}");
        }
        return "colour grading: DS3's tables for " + string.Join("; ", parts);
    }
}
