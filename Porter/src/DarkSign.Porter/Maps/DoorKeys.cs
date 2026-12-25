using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's locked doors ask for their keys. A door's ObjActParam row names the goods the player has to hold
/// (spQualifiedType 1), the same in both games: DS3 +0x4b4a00 and Elden Ring 2.7.2 +0x5bbc20 are the same check. Up to
/// b1224c every key requirement was dropped ("keys aren't ported"), from the time before DS3's goods were ported, so the
/// Grand Archives, the cells of Irithyll Dungeon, the tower behind Firelink and the other locked doors stood open.
/// <para>A door is locked only when its key is ported and some item lot or shop in the game holds it; else it opens without
/// one, as before, and the log names it. A row's two requirements are "either of them", so a door that also opens from its
/// other side (SpEffect 4150) still does.</para>
/// </summary>
public static class DoorKeys
{
    /// <summary>ItemLotParam's category and ShopLineupParam's equipType of goods.</summary>
    private const int LotGoods = 1, ShopGoods = 3;

    /// <param name="er">Elden Ring's tables by name; ObjActParam is changed.</param>
    /// <param name="ds3">DS3's tables by name.</param>
    /// <param name="goods">A DS3 goods row's ported row, or null.</param>
    /// <param name="unplacedLots">ItemLotParam_map rows whose treasure has no part to lie on (<see cref="MapTreasure"/>): nobody finds them.</param>
    public static List<string> Apply(Func<string, PARAM?> er, Func<string, PARAM?> ds3, Func<int, int?> goods, IReadOnlyCollection<int>? unplacedLots = null)
    {
        if (er("ObjActParam") is not { } doors || ds3("ObjActParam") is not { } ds3Doors)
            return ["door keys: ObjActParam unreadable; locked doors open without a key"];
        var found = Obtainable(er, unplacedLots ?? []);
        var names = ds3("EquipParamGoods")?.Rows.GroupBy(r => r.ID).ToDictionary(g => g.Key, g => g.First().Name);
        string Key(int id) => names?.GetValueOrDefault(id) is { Length: > 0 } name ? $"{name} ({id})" : $"{id}";
        var locked = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        var open = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var source in ds3Doors.Rows)
        {
            if (doors[(int)ObjectPort.ObjActRow(source.ID)] is not { } door)
                continue;
            var asks = ObjectPort.Requirements.Select(r => (Type: PeopleArmour.Cell(source, r.Type), Id: PeopleArmour.Cell(source, r.Id))).ToArray();
            if (!asks.Any(a => a.Type == ObjectPort.KeyQualified))
                continue;
            var kept = new List<(int Type, int Id)>();
            foreach (var (type, id) in asks.Where(a => a.Type != 0))
            {
                if (type != ObjectPort.KeyQualified)
                {
                    kept.Add((type, id));
                    continue;
                }
                bool there = goods(id) is { } key && found.Contains(key);
                var list = there ? locked : open;
                var label = there ? Key(id) : $"{Key(id)}, {(goods(id) is null ? "not ported" : "in no lot or shop the player finds")}";
                (list.TryGetValue(label, out var rows) ? rows : list[label] = []).Add(source.ID);
                if (there)
                    kept.Add((type, goods(id)!.Value));
            }
            // Without any key left the door asks for nothing: a requirement in the second place alone counts for nothing.
            if (!kept.Any(k => k.Type == ObjectPort.KeyQualified))
                continue;
            for (int slot = 0; slot < asks.Length; slot++)
                ObjectPort.SetRequirement(door, slot, slot < kept.Count ? kept[slot].Type : 0, slot < kept.Count ? kept[slot].Id : 0);
        }
        static string List(SortedDictionary<string, List<int>> doors) => string.Join("; ", doors.Select(d => $"{d.Key}: {string.Join(" ", d.Value)}"));
        var lines = new List<string> { $"door keys: {locked.Values.Sum(l => l.Count)} DS3 door rows ask for their key again ({List(locked)})" };
        if (open.Count > 0)
            lines.Add($"  door keys: {open.Values.Sum(l => l.Count)} requirements left out, because the player couldn't get the key: the door opens with its other key, or without one ({List(open)})");
        return lines;
    }

    /// <summary>The goods some item lot or shop row holds, but for the lots nobody finds (a lot goes on through the rows after it).</summary>
    private static HashSet<int> Obtainable(Func<string, PARAM?> er, IReadOnlyCollection<int> unplacedLots)
    {
        var found = new HashSet<int>();
        var lost = new HashSet<int>();
        var lots = er("ItemLotParam_map");
        foreach (var first in unplacedLots)
            for (int id = first; lots?[id] is not null && lost.Add(id); id++) { }
        foreach (var table in new[] { lots, er("ItemLotParam_enemy") })
            foreach (var row in table?.Rows.Where(r => table != lots || !lost.Contains(r.ID)) ?? [])
                for (int s = 1; s <= DropPort.Slots; s++)
                    if (PeopleArmour.Cell(row, $"lotItemCategory{s:D2}") == LotGoods && PeopleArmour.Cell(row, $"lotItemId{s:D2}") is > 0 and var id)
                        found.Add(id);
        foreach (var row in er("ShopLineupParam")?.Rows ?? [])
            if (PeopleArmour.Cell(row, "equipType") == ShopGoods)
                found.Add(PeopleArmour.Cell(row, "equipId"));
        return found;
    }
}
