namespace DarkSign.Core;

/// <summary>
/// Gets a save out of a Dark Souls III map that crashes on load. Elden Ring keeps the player's last map in the save
/// and loads it before any event script runs, so a save left in a ported map (the colosseum slots m45_00-02, or the
/// spare-ID slots of map-slots B) crashes on every load until that map loads again. "Rescue save" starts the game once with
/// the ported maps hidden (moved out of the mod folder): the save then loads the game's own colosseum arena under
/// the same map ID, and Ctrl+Shift+F2 (Leave DS3 run) warps the player to Roundtable Hold (falling to their death gets
/// them to an Elden Ring grace only if they last rested at one: DS3 bonfires are sites of grace now). The next normal PLAY or rebuild puts the files back first (<see cref="Restore"/>).
///
/// Only the slot layouts (msb) and the map folders (models, textures, collision, navmesh) are moved. The slots' event
/// scripts stay: port-maps writes an empty script for each slot so the game's own colosseum events never run, and
/// with the ported script hidden the vanilla arena script ran instead and put the player in the colosseum's lobby
/// state, where Elden Ring's enemies ignored the player and took no damage until the game was restarted (Devin's
/// 1.0.221 test). common.emevd stays too, so the run's leave warp still works, and so do the weapons and enemies.
/// The spare map IDs (m19_70 for the Painted World, and m11_70, m11_72, m19_70 under map-slots B) are small maps the
/// game ships too, so hiding the ported files falls back to the game's own map there in the same way.
/// </summary>
public static class SaveRescue
{
    public const string HiddenFolderName = "rescue-hidden-maps";

    /// <summary>
    /// The ported map IDs: colosseum slots, the Painted World's m19_70, the spare-ID slots of map-slots B (Porter
/// MapSlots.NewIdSlots) and the
    /// m50-m52 IDs builds up to 1.0.238 used, so an older build's leftovers are hidden too.
    /// </summary>
    public static readonly string[] MapIds =
        ["m45_00_00_00", "m45_01_00_00", "m45_02_00_00", "m45_03_00_00", "m45_04_00_00", "m45_05_00_00", "m38_10_00_00", "m38_11_00_00", "m38_12_00_00", "m38_13_00_00", "m38_14_00_00", "m38_15_00_00", "m11_70_00_00", "m11_72_00_00", "m11_73_00_00", "m19_70_00_00", "m50_00_00_00", "m51_00_00_00", "m52_00_00_00"];

    /// <summary>Where the hidden files wait: TheDarkSign\Work\rescue-hidden-maps, mirroring the mod folder.</summary>
    public static string HiddenDir(string root) => Path.Combine(root, "TheDarkSign", "Work", HiddenFolderName);

    /// <summary>Mod-relative paths (files or folders) of everything a rescue hides: the slot layouts and map folders.</summary>
    public static IEnumerable<string> RelativePaths()
    {
        foreach (var id in MapIds)
            yield return Path.Combine("map", "mapstudio", $"{id}.msb.dcx");
        foreach (var area in MapIds.Select(id => id[..3]).Distinct())
            yield return Path.Combine("map", area);
    }

    /// <summary>Moves the ported maps out of the mod folder; returns what was moved (mod-relative).</summary>
    public static List<string> Hide(string modDir, string hiddenDir)
    {
        var moved = new List<string>();
        foreach (var rel in RelativePaths())
        {
            var from = Path.Combine(modDir, rel);
            var to = Path.Combine(hiddenDir, rel);
            if (Directory.Exists(from))
            {
                if (Directory.Exists(to))
                    MergeInto(to, from); // an older rescue's copy: bring it back first so nothing is lost
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                Directory.Move(from, to);
                moved.Add(rel);
            }
            else if (File.Exists(from))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(from, to, overwrite: true);
                moved.Add(rel);
            }
        }
        return moved;
    }

    /// <summary>
    /// Puts every hidden file back (whatever an earlier launcher version hid); returns what came back (mod-relative
    /// files). A file a rebuild wrote meanwhile wins over the hidden copy. Nothing hidden: nothing happens.
    /// </summary>
    public static List<string> Restore(string modDir, string hiddenDir)
    {
        var restored = new List<string>();
        if (!Directory.Exists(hiddenDir))
            return restored;
        foreach (var file in Directory.EnumerateFiles(hiddenDir, "*", SearchOption.AllDirectories).ToList())
        {
            var rel = Path.GetRelativePath(hiddenDir, file);
            var to = Path.Combine(modDir, rel);
            if (File.Exists(to))
                File.Delete(file);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(file, to);
            }
            restored.Add(rel);
        }
        Directory.Delete(hiddenDir, recursive: true);
        return restored;
    }

    /// <summary>True while a rescue has the maps hidden (the next PLAY restores them).</summary>
    public static bool IsHidden(string hiddenDir) =>
        Directory.Exists(hiddenDir) && Directory.EnumerateFiles(hiddenDir, "*", SearchOption.AllDirectories).Any();

    /// <summary>
    /// Moves every file under <paramref name="source"/> into <paramref name="target"/>, keeping the target's own
    /// copy of a file both hold, then removes the source.
    /// </summary>
    private static void MergeInto(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).ToList())
        {
            var rel = Path.GetRelativePath(source, file);
            var dest = Path.Combine(target, rel);
            if (File.Exists(dest))
                File.Delete(file);
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Move(file, dest);
            }
        }
        Directory.Delete(source, recursive: true);
    }
}
