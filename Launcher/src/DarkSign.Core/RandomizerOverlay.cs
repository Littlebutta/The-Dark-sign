using System.Text.Json;

namespace DarkSign.Core;

/// <summary>
/// Run mode's overlay: the files one randomized world changes (regulation.bin with the item shuffle, the map files
/// whose enemies and bosses moved), written by the porter's "randomize --apply" into TheDarkSign\Mods\ER-Rando\&lt;world&gt;
/// in seconds. me3 loads it as a second package after the content mod, so a new run never needs a content rebuild.
/// </summary>
public static class RandomizerOverlay
{
    /// <summary>The porter's stamp file (DarkSign.Porter.Rando.RandoApply.StampFile).</summary>
    public const string StampFile = "darksign_rando.json";

    /// <summary>TheDarkSign\Mods\ER-Rando\&lt;world&gt; (same folder-name rule as the world's own folder).</summary>
    public static string Dir(string root, string worldName)
    {
        var name = Path.GetFileName(RandomizerSettings.ProfileDir(root, worldName));
        var dir = Path.Combine(root, "TheDarkSign", "Mods", "ER-Rando", name);
        PathGuard.EnsureInsideRoot(dir, root);
        return dir;
    }

    /// <summary>The content regulation's identity as the porter stamps it: size and last write time (UTC ticks).</summary>
    public static string ContentStamp(string regulationPath)
    {
        var info = new FileInfo(regulationPath);
        return info.Exists ? $"{info.Length}:{info.LastWriteTimeUtc.Ticks}" : "missing";
    }

    /// <summary>
    /// Null when the world's overlay is ready to load; otherwise why it has to be made again: never made, made from
    /// another plan (new seed or settings), or made from an older content build (its regulation.bin would hide the
    /// rebuilt content mod's).
    /// </summary>
    public static string? WhyStale(string root, string worldName, string modDir)
    {
        var path = Path.Combine(Dir(root, worldName), StampFile);
        if (!File.Exists(path))
            return "not made yet";
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var stamp = doc.RootElement;
            string? Str(string name) => stamp.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (Str("WorldId") != RandomizerCoop.ReadWorldId(root, worldName))
                return "the world changed (new seed or settings)";
            if (Str("ContentRegulation") != ContentStamp(Path.Combine(modDir, "regulation.bin")))
                return "the content mod was rebuilt";
            return null;
        }
        catch (JsonException)
        {
            return "its stamp can't be read";
        }
    }
}
