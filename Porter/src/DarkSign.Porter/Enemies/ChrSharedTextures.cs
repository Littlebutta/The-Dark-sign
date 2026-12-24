using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3 textures a character's model names that no character binder holds: an object's (the wyvern riders' o302595), a
/// map's (m30_ground_06), an armour part's, or one of the game's shared ones (/other). DS3 has them loaded when the
/// character is drawn; Elden Ring looks in the character's own file. Up to 1.0.1110 about twenty characters lacked one
/// or more ("FAIL textures: ... in no DS3 binder" in enemy-port.tsv) and those meshes drew blank.
/// </summary>
public static class ChrSharedTextures
{
    /// <summary>The binders a texture path or name points at, most likely first (no character's: <see cref="ChrModel.TextureOwners"/> has those).</summary>
    public static IEnumerable<string> Sources(string texturePath, Func<string, bool> exists)
    {
        var path = texturePath.Replace('\\', '/').ToLowerInvariant();
        var name = Path.GetFileNameWithoutExtension(path);
        static System.Text.RegularExpressions.MatchCollection All(string text, string pattern) => System.Text.RegularExpressions.Regex.Matches(text, pattern);
        var found = new List<string>();
        foreach (System.Text.RegularExpressions.Match m in All(path, @"(?:^|[/_])o(\d{4,6})(?=[/_])"))
            found.Add(ObjectPort.ObjBndPath("o" + m.Groups[1].Value.PadLeft(6, '0')));
        foreach (System.Text.RegularExpressions.Match m in All(path, @"/((?:am|bd|fc|fg|hd|hr|lg|wp)_[amfw]_\d{4})(?=/)"))
            found.Add($"/parts/{m.Groups[1].Value}.partsbnd.dcx");
        foreach (System.Text.RegularExpressions.Match m in All(name, @"^((?:am|bd|fc|fg|hd|hr|lg|wp)_[amfw]_\d{4})(?=_)"))
            found.Add($"/parts/{m.Groups[1].Value}.partsbnd.dcx");
        foreach (System.Text.RegularExpressions.Match m in All(path, @"(?:/|^)m(\d\d)(?=[/_])"))
            found.AddRange(Enumerable.Range(0, 10).Select(n => $"/map/m{m.Groups[1].Value}/m{m.Groups[1].Value}_{n:D4}.tpfbhd"));
        return found.Distinct().Where(exists);
    }

    /// <summary>DS3's shared texture files: everything under /other and the parts' common ones.</summary>
    public static IEnumerable<string> Common(IEnumerable<string> paths) =>
        paths.Where(p => p.EndsWith(".tpf.dcx", StringComparison.OrdinalIgnoreCase)
                         && (p.StartsWith("/other/", StringComparison.OrdinalIgnoreCase) || p.StartsWith("/parts/", StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// The textures of <paramref name="texturePaths"/> (as the model of <paramref name="chr"/> names them) found outside
    /// the character binders, each with the DS3 file it came from. The object is new: the caller may rename it.
    /// </summary>
    public static List<(TPF.Texture Texture, string From)> Find(GameArchives ds3, IEnumerable<string> texturePaths, int chr = 0)
    {
        var found = new List<(TPF.Texture, string)>();
        foreach (var path in texturePaths.DistinctBy(NameOf, StringComparer.OrdinalIgnoreCase))
        {
            var name = NameOf(path);
            var hit = CommonOf(ds3).Select(source => (Texture: Held(ds3, source).GetValueOrDefault(name), Source: source)).FirstOrDefault(h => h.Texture is not null);
            if (hit.Texture is null)
                hit = Sources(path, ds3.Contains).Select(source => (Texture: One(ds3, source, name), Source: source)).FirstOrDefault(h => h.Texture is not null);
            if (hit.Texture is null && chr > 0)
                hit = MapObjects(ds3, chr).Where(source => Names(ds3, source).Contains(name)).Select(source => (Texture: One(ds3, source, name), Source: source)).FirstOrDefault(h => h.Texture is not null);
            if (hit.Texture is { } t)
                found.Add((new TPF.Texture(t.Name, t.Format, t.Flags1, t.Bytes, t.Platform), hit.Source));
        }
        return found;
    }

    public static string NameOf(string texturePath) => Path.GetFileNameWithoutExtension(ItemText.Leaf(texturePath));

    /// <summary>
    /// The shared objects (numbered below o010000) DS3 places on the maps a character stands on. DS3 loads their textures
    /// with the map and a character there can draw with them: the Ancient Wyvern's skin (c3140 and c3141, o302595_c3140_*)
    /// is only in o009990, an object placed on m30_00, m30_01 and m32_00, the three maps with a wyvern, 6 km under the
    /// ground on the last. Up to 1.0.111x those bodies drew blank.
    /// </summary>
    internal static Dictionary<int, SortedSet<string>> SharedObjects(IEnumerable<MSB3> maps)
    {
        var byChr = new Dictionary<int, SortedSet<string>>();
        foreach (var map in maps)
        {
            var objects = map.Parts.Objects.Select(o => o.ModelName.ToLowerInvariant()).Where(o => o.Length == 7 && o.StartsWith("o00", StringComparison.Ordinal)).ToHashSet();
            foreach (int chr in map.Parts.Enemies.Select(e => ChrPort.ChrId(e.ModelName)).Distinct())
            {
                if (!byChr.TryGetValue(chr, out var known))
                    byChr[chr] = known = new(StringComparer.Ordinal);
                known.UnionWith(objects);
            }
        }
        return byChr;
    }

    private static readonly object MapsLock = new();
    private static Dictionary<int, SortedSet<string>>? _sharedObjects;

    private static IEnumerable<string> MapObjects(GameArchives ds3, int chr)
    {
        lock (MapsLock)
            _sharedObjects ??= SharedObjects(MapSlots.Ds3Maps.Select(m => MapPorter.MsbPath(MapId.Parse(m.Id))).Where(ds3.Contains).Select(path =>
            {
                try { return MSB3.Read(ds3.Read(path)); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Console.Error.WriteLine($"warning: {path} not read ({ex.GetType().Name}: {ex.Message})");
                    return new MSB3();
                }
            }));
        return _sharedObjects.TryGetValue(chr, out var objects) ? objects.Select(ObjectPort.ObjBndPath).Where(ds3.Contains) : [];
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<HashSet<string>>> ObjectNames = new(StringComparer.OrdinalIgnoreCase);

    // The names of an object's textures: several characters ask for the same objects.
    private static HashSet<string> Names(GameArchives ds3, string path) => ObjectNames.GetOrAdd(path, p => new(() =>
    {
        try { return Textures(ds3, p).Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"warning: {p}: textures not read ({ex.GetType().Name}: {ex.Message})");
            return [];
        }
    })).Value;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Dictionary<string, TPF.Texture>>> Read = new(StringComparer.OrdinalIgnoreCase);
    private static List<string>? _common;

    private static List<string> CommonOf(GameArchives ds3) => _common ??= Common(ds3.Entries.Select(e => e.Path).OfType<string>()).Order(StringComparer.Ordinal).ToList();

    // Characters are ported side by side and all of them look here: the shared files are read once and kept.
    private static Dictionary<string, TPF.Texture> Held(GameArchives ds3, string path) => Read.GetOrAdd(path, p => new(() =>
    {
        var held = new Dictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var t in Textures(ds3, p))
                held.TryAdd(t.Name, t);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"warning: {p}: textures not read ({ex.GetType().Name}: {ex.Message})");
        }
        return held;
    })).Value;

    // One texture of an object, part or map: few characters need these, and a map's file is too large to keep.
    private static TPF.Texture? One(GameArchives ds3, string path, string name)
    {
        try
        {
            return Textures(ds3, path, name).FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"warning: {path}: {name} not read ({ex.GetType().Name}: {ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// Every texture of a DS3 file: a texture file, a binder with texture files in it, or a map's tpfbhd (one file per
    /// texture, by its name: only <paramref name="name"/>'s is unpacked when given).
    /// </summary>
    public static IEnumerable<TPF.Texture> Textures(GameArchives ds3, string path, string? name = null)
    {
        if (path.EndsWith(".tpfbhd", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var f in BXF4.Read(ds3.Read(path), ds3.Read(path[..^3] + "bdt")).Files
                         .Where(f => name is null || ItemText.Leaf(f.Name).StartsWith(name, StringComparison.OrdinalIgnoreCase)))
                foreach (var t in Of(f.Bytes))
                    yield return t;
            yield break;
        }
        var bytes = ds3.Read(path);
        if (TPF.Is(bytes))
        {
            foreach (var t in TPF.Read(bytes).Textures)
                yield return t;
            yield break;
        }
        foreach (var f in BND4.Read(bytes).Files)
            foreach (var t in Of(f.Bytes))
                yield return t;

        static IEnumerable<TPF.Texture> Of(byte[] bytes)
        {
            if (DCX.Is(bytes))
                bytes = DCX.Decompress(bytes);
            return TPF.Is(bytes) ? TPF.Read(bytes).Textures : [];
        }
    }
}
