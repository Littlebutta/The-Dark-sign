using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// In-game item names from a game's English text (msg/engus), falling back to Paramdex row names when the text
/// archives can't be read (e.g. when only the archive headers are present).
/// </summary>
public static class ItemText
{
    // DS3 names its FMGs in Japanese inside the binder ("武器名" = weapon name); Elden Ring uses English names.
    private static readonly Dictionary<string, string[]> FmgNames = new()
    {
        ["WeaponName"] = ["武器名", "WeaponName"],
        ["WeaponInfo"] = ["武器説明", "WeaponInfo"],
        ["WeaponCaption"] = ["武器うんちく", "WeaponCaption"],
        ["ProtectorName"] = ["防具名", "ProtectorName"],
        ["AccessoryName"] = ["アクセサリ名", "AccessoryName"],
        ["GoodsName"] = ["アイテム名", "GoodsName"],
        ["GoodsInfo"] = ["アイテム説明", "GoodsInfo"],
        ["GoodsCaption"] = ["アイテムうんちく", "GoodsCaption"],
        ["ProtectorInfo"] = ["防具説明", "ProtectorInfo"],
        ["ProtectorCaption"] = ["防具うんちく", "ProtectorCaption"],
        ["AccessoryInfo"] = ["アクセサリ説明", "AccessoryInfo"],
        ["AccessoryCaption"] = ["アクセサリうんちく", "AccessoryCaption"],
        // DS3's spells have text of their own (Elden Ring files its spells as goods).
        ["MagicName"] = ["魔法名", "MagicName"],
        ["MagicInfo"] = ["魔法説明", "MagicInfo"],
        ["MagicCaption"] = ["魔法うんちく", "MagicCaption"],
        ["GemName"] = ["GemName"],
        // Elden Ring: Sites of Grace and region names (the randomizer's area lookup).
        ["PlaceName"] = ["PlaceName"],
        // Character names (boss health bars): the boss rush's Elden Ring boss names (ErBossArenas).
        ["NpcName"] = ["NPC名", "NpcName"],
    };

    // Text kinds that may live in the menu binders rather than the item ones.
    private static readonly string[] MenuBinders =
        ["/msg/engus/menu.msgbnd.dcx", "/msg/engus/menu_dlc01.msgbnd.dcx", "/msg/engus/menu_dlc02.msgbnd.dcx"];

    private static readonly Dictionary<PorterGame, string[]> ItemBinders = new()
    {
        [PorterGame.DarkSouls3] = ["/msg/engus/item_dlc2.msgbnd.dcx"],
        [PorterGame.EldenRing] = ["/msg/engus/item.msgbnd.dcx", "/msg/engus/item_dlc01.msgbnd.dcx", "/msg/engus/item_dlc02.msgbnd.dcx"],
    };

    /// <summary>ID to text for one kind of text (e.g. "WeaponName"), merged across a game's base and DLC files.</summary>
    public static Dictionary<int, string> Load(GameArchives archives, string kind)
    {
        var result = new Dictionary<int, string>();
        var binders = kind == "PlaceName" ? [.. ItemBinders[archives.Game], .. MenuBinders] : ItemBinders[archives.Game];
        foreach (var path in binders)
        {
            if (!archives.Contains(path))
                continue;
            var bnd = BND4.Read(archives.Read(path));
            foreach (var file in bnd.Files.Where(f => FmgNames[kind].Any(n => Leaf(f.Name).StartsWith(n, StringComparison.Ordinal))))
                foreach (var e in FMG.Read(file.Bytes).Entries)
                    if (!string.IsNullOrWhiteSpace(e.Text))
                        result[e.ID] = e.Text;
        }
        return result;
    }

    /// <summary>Like <see cref="Load"/>, but returns Paramdex row names if the text can't be read.</summary>
    public static Dictionary<int, string> LoadNamesOrRowNames(GameArchives archives, PARAM param)
    {
        try
        {
            return Load(archives, "WeaponName");
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"warning: {archives.Game.ShortName} text unreadable ({ex.Message}); using Paramdex row names");
        }
        return param.Rows.Where(r => !string.IsNullOrWhiteSpace(r.Name)).ToDictionary(r => r.ID, r => r.Name);
    }

    /// <summary>Lower-case letters and digits only, so "Long Sword" and "Longsword" compare equal.</summary>
    public static string Normalize(string name) =>
        new string(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public static string Leaf(string path) => path.Replace('\\', '/').Split('/')[^1];
}
