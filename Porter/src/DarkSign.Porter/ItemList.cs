using System.Text;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The list of every item the F1 test menu (TestMenu/, dksign_testmenu.dll) can give: Elden Ring's own items plus
/// the ported ones, as "hex ID, kind, max upgrade, infusable, name, game" lines in Mods\ER\darksign_items.tsv. The game
/// ("ER", "DS3") is where the item comes from, so the menu can list each game's items separately.
/// </summary>
public static class ItemList
{
    public const string FileName = "darksign_items.tsv";

    private static readonly (string Param, string Text, string Kind, uint Category)[] Kinds =
    [
        ("EquipParamWeapon", "WeaponName", "Weapon", 0x00000000),
        ("EquipParamProtector", "ProtectorName", "Armor", 0x10000000),
        ("EquipParamAccessory", "AccessoryName", "Talisman", 0x20000000),
        ("EquipParamGoods", "GoodsName", "Item", 0x40000000),
        ("EquipParamGem", "GemName", "AshOfWar", 0x80000000),
    ];

    /// <param name="newNames">Names of the ported rows by list kind ("Weapon", "Armor", "Talisman", "Item"): the game's
    /// own text doesn't have them, and they are listed as the new game's.</param>
    public static void Write(PorterContext ctx, ParamStore er, GameArchives erArchives, IReadOnlyDictionary<string, Dictionary<int, string>> newNames,
        string newGame = "DS3")
    {
        var reinforce = er.Get("ReinforceParamWeapon")!.Rows.Select(r => r.ID).ToHashSet();
        var lines = new List<string>();
        foreach (var (paramName, textKind, kind, category) in Kinds)
        {
            var param = er.Get(paramName)!;
            var names = ItemText.Load(erArchives, textKind);
            var added = newNames.GetValueOrDefault(kind) ?? [];
            foreach (var (id, name) in added)
                names[id] = name;
            var ids = param.Rows.Select(r => r.ID).ToHashSet();
            var before = lines.Count;
            foreach (var row in param.Rows)
            {
                // Weapons are listed once per base weapon; the menu adds affinity (+100s) and upgrade level.
                if (kind == "Weapon" && row.ID % 10000 != 0)
                    continue;
                if (!names.TryGetValue(row.ID, out var name) || !IsRealName(name))
                    continue;
                int maxUpgrade = 0;
                bool infusable = false;
                if (kind == "Weapon")
                {
                    int reinforceType = Convert.ToInt32(row["reinforceTypeId"].Value);
                    while (maxUpgrade < 25 && reinforce.Contains(reinforceType + maxUpgrade + 1))
                        maxUpgrade++;
                    infusable = ids.Contains(row.ID + 100);
                }
                lines.Add($"{(uint)row.ID | category:X}\t{kind}\t{maxUpgrade}\t{(infusable ? 1 : 0)}\t{Clean(name)}\t{(added.ContainsKey(row.ID) ? newGame : "ER")}");
            }
            Console.WriteLine($"item list: {lines.Count - before} {kind}");
        }
        var path = ctx.ModPath(FileName);
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
        Console.WriteLine($"item list: {lines.Count} items -> {path}");
    }

    /// <summary>The item list's kind for a ported item kind.</summary>
    public static string ListKind(DarkSign.Porter.Enemies.DropPort.Kind kind) => kind switch
    {
        DarkSign.Porter.Enemies.DropPort.Kind.Weapon => "Weapon",
        DarkSign.Porter.Enemies.DropPort.Kind.Armor => "Armor",
        DarkSign.Porter.Enemies.DropPort.Kind.Ring => "Talisman",
        _ => "Item",
    };

    private static bool IsRealName(string name) =>
        !string.IsNullOrWhiteSpace(name) && !name.Contains("%null%") && !name.StartsWith("[ERROR]", StringComparison.Ordinal);

    private static string Clean(string name) => name.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
}
