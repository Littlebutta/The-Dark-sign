using System.Text;
using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The item audit, run by every port-weapons after the item steps: every DS3 item that a DS3 item lot (map pickups,
/// enemy drops, script and NPC gifts: all of ItemLotParam) or a DS3 shop (ShopLineupParam) names, and the Elden Ring
/// item it now gives by the drops' rule (<see cref="DropPort.ItemMap"/>: ported weapon, ported item, Elden Ring item of
/// the same name), or nothing. Up to now this was a one-off survey (port audit 2026-11-29: 717 of 1,014 pickups gave
/// nothing); now each build log carries the line and Work\reports\item-audit.tsv the list of what still gives nothing.
/// </summary>
public static class ItemAudit
{
    public const string ReportFile = "item-audit.tsv";

    /// <summary>One DS3 item a lot or shop names: how many lot slots and shop rows name it, and what it maps to.</summary>
    public sealed record Entry(DropPort.Kind Kind, int Ds3Id, string Name, int LotSlots, int ShopRows, int ErId, string How);

    /// <summary>DS3 ShopLineupParam equipType -> kind (0 weapon, 1 armour, 2 ring, 3 goods; spells are goods).</summary>
    private static readonly DropPort.Kind[] ShopKinds = [DropPort.Kind.Weapon, DropPort.Kind.Armor, DropPort.Kind.Ring, DropPort.Kind.Goods];

    /// <summary>The audit on the regulation being built (port-weapons, after ItemPorts.WritePorted).</summary>
    public static void Run(ItemPortRun run)
    {
        var notes = new List<string>();
        var items = new DropPort.ItemMap(DropPort.PortedWeapons(run.Ctx, notes), DropPort.PortedItems(run.Ctx, notes));
        var names = DropPort.Names.Load(run.ErArchives, run.Ds3Archives, notes);
        foreach (var (kind, param) in Params)
        {
            PARAM? ds3 = run.Ds3.Get(param), er = run.Er.Get(param);
            items.Add(kind,
                names.Ds3.GetValueOrDefault(kind) is { Count: > 0 } d ? d : DropPort.RowNames(ds3),
                names.Er.GetValueOrDefault(kind) is { Count: > 0 } e ? e : DropPort.RowNames(er),
                er?.Rows.Select(r => r.ID));
        }
        var entries = Audit(run.Ds3.Get("ItemLotParam"), run.Ds3.Get("ShopLineupParam"), items);
        var lines = new List<string>
        {
            "# " + Summary(entries),
            "kind\tDS3 ID\tname\tlot slots\tshop rows\tElden Ring ID\thow",
        };
        lines.AddRange(entries.OrderBy(e => e.ErId > 0).ThenBy(e => e.Kind).ThenBy(e => e.Ds3Id)
            .Select(e => string.Join('\t', DropPort.Label(e.Kind), e.Ds3Id, e.Name.Replace('\t', ' '), e.LotSlots, e.ShopRows, e.ErId, e.How)));
        lines.AddRange(notes.Select(n => "# note: " + n));
        File.WriteAllLines(run.Ctx.WorkPath("reports", ReportFile), lines, new UTF8Encoding(false));
        Console.WriteLine($"item audit: {Summary(entries)} (list: Work\\reports\\{ReportFile})");
    }

    private static readonly (DropPort.Kind Kind, string Param)[] Params =
    [
        (DropPort.Kind.Weapon, "EquipParamWeapon"), (DropPort.Kind.Armor, "EquipParamProtector"),
        (DropPort.Kind.Ring, "EquipParamAccessory"), (DropPort.Kind.Goods, "EquipParamGoods"),
    ];

    /// <summary>Every distinct DS3 item the lots and shops name, mapped. Either param may be null (left out).</summary>
    public static List<Entry> Audit(PARAM? ds3Lots, PARAM? ds3Shops, DropPort.ItemMap items)
    {
        var lots = new Dictionary<(DropPort.Kind, int), int>();
        var shops = new Dictionary<(DropPort.Kind, int), int>();
        foreach (var row in ds3Lots?.Rows ?? [])
            for (int s = 1; s <= DropPort.Slots; s++)
            {
                int item = ParamDefaults.Int(row, $"ItemLotId{s}");
                var kind = ParamDefaults.Cell(row, $"LotItemCategory{s:D2}")?.Value is { } c and not byte[] ? DropPort.KindOf(Convert.ToInt64(c)) : null;
                if (item <= 0 || kind is null || ParamDefaults.Int(row, $"LotItemNum{s}") <= 0)
                    continue;
                var key = (kind.Value, Key(kind.Value, item));
                lots[key] = lots.GetValueOrDefault(key) + 1;
            }
        foreach (var row in ds3Shops?.Rows ?? [])
        {
            int item = ParamDefaults.Int(row, "equipId"), type = ParamDefaults.Int(row, "equipType");
            if (item <= 0 || type < 0 || type >= ShopKinds.Length)
                continue;
            var key = (ShopKinds[type], Key(ShopKinds[type], item));
            shops[key] = shops.GetValueOrDefault(key) + 1;
        }
        return lots.Keys.Union(shops.Keys).Distinct().Select(k =>
        {
            var er = items.Map(k.Item1, k.Item2);
            return new Entry(k.Item1, k.Item2, items.Ds3Name(k.Item1, k.Item2), lots.GetValueOrDefault(k), shops.GetValueOrDefault(k), er?.Id ?? -1, er?.How ?? "nothing (not ported, no Elden Ring item of the name)");
        }).ToList();
    }

    // A weapon is counted once whatever its level or infusion (the drops give the plain weapon).
    private static int Key(DropPort.Kind kind, int id) => kind == DropPort.Kind.Weapon ? DropPort.ItemMap.BaseWeapon(id) : id;

    public static string Summary(IReadOnlyCollection<Entry> entries)
    {
        var parts = entries.GroupBy(e => e.Kind).OrderBy(g => g.Key)
            .Select(g => $"{DropPort.Label(g.Key)} {g.Count(e => e.ErId > 0)}/{g.Count()}");
        int slots = entries.Sum(e => e.LotSlots), slotsOk = entries.Where(e => e.ErId > 0).Sum(e => e.LotSlots);
        int shopRows = entries.Sum(e => e.ShopRows), shopOk = entries.Where(e => e.ErId > 0).Sum(e => e.ShopRows);
        return $"{entries.Count(e => e.ErId > 0)} of {entries.Count} DS3 items named by lots and shops give an Elden Ring item ({string.Join(", ", parts)}); " +
               $"lot slots {slotsOk}/{slots}, shop rows {shopOk}/{shopRows}";
    }

    // ---- Self-test (part of enemy-selftest) ----

    public static void SelfTest(Action<string, bool> check)
    {
        static PARAM Param(params (string Name, PARAMDEF.DefType Type)[] fields)
        {
            var def = new PARAMDEF();
            foreach (var (n, t) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, t, n));
            var param = new PARAM { Rows = [] };
            param.ApplyParamdef(def);
            return param;
        }
        var lotFields = new List<(string, PARAMDEF.DefType)>();
        for (int s = 1; s <= DropPort.Slots; s++)
            lotFields.AddRange([($"ItemLotId{s}", PARAMDEF.DefType.s32), ($"LotItemCategory{s:D2}", PARAMDEF.DefType.u32), ($"LotItemNum{s}", PARAMDEF.DefType.u8)]);
        var lots = Param([.. lotFields]);
        var shops = Param(("equipId", PARAMDEF.DefType.s32), ("equipType", PARAMDEF.DefType.u8));
        void Lot(int id, params (int Item, uint Category)[] slots)
        {
            var row = new PARAM.Row(id, "", lots.AppliedParamdef);
            for (int s = 0; s < slots.Length; s++)
            {
                row[$"ItemLotId{s + 1}"].Value = slots[s].Item;
                row[$"LotItemCategory{s + 1:D2}"].Value = slots[s].Category;
                row[$"LotItemNum{s + 1}"].Value = (byte)1;
            }
            lots.Rows.Add(row);
        }
        void Shop(int id, int item, byte type)
        {
            var row = new PARAM.Row(id, "", shops.AppliedParamdef);
            row["equipId"].Value = item;
            row["equipType"].Value = type;
            shops.Rows.Add(row);
        }
        Lot(1, (400000, 0x0), (2000005, 0x0), (20010, 0x20000000));
        Lot(2, (2000000, 0x0), (240, 0x40000000), (9999, 0x40000000));
        Shop(1, 400000, 0);
        Shop(2, 21000000, 1);
        var items = new DropPort.ItemMap(new Dictionary<int, int> { [2000000] = 80000000 },
            new Dictionary<(DropPort.Kind, int), int> { [(DropPort.Kind.Weapon, 400000)] = 50800000, [(DropPort.Kind.Ring, 20010)] = 1020010 });
        items.Add(DropPort.Kind.Weapon, new Dictionary<int, string> { [400000] = "Standard Arrow", [2000000] = "Longsword" }, new Dictionary<int, string>(), [50800000, 80000000]);
        items.Add(DropPort.Kind.Ring, new Dictionary<int, string> { [20010] = "Chloranthy Ring" }, new Dictionary<int, string>(), [1020010]);
        items.Add(DropPort.Kind.Goods, new Dictionary<int, string> { [240] = "Ember", [9999] = "Odd Thing" }, new Dictionary<int, string> { [3000] = "Ember" }, [3000]);
        items.Add(DropPort.Kind.Armor, new Dictionary<int, string> { [21000000] = "Odd Helm" }, new Dictionary<int, string>(), []);
        var entries = Audit(lots, shops, items);
        Entry E(DropPort.Kind k, int id) => entries.First(e => e.Kind == k && e.Ds3Id == id);
        check("item audit: a weapon is counted once whatever its level; lot slots and shop rows add up per item",
            entries.Count(e => e.Kind == DropPort.Kind.Weapon) == 2 && E(DropPort.Kind.Weapon, 2000000).LotSlots == 2
            && E(DropPort.Kind.Weapon, 400000) is { LotSlots: 1, ShopRows: 1, ErId: 50800000 });
        check("item audit: ported items, ported weapons and same-name items count as given; the rest as nothing",
            E(DropPort.Kind.Ring, 20010).ErId == 1020010 && E(DropPort.Kind.Goods, 240).ErId == 3000 && E(DropPort.Kind.Goods, 9999).ErId < 0
            && E(DropPort.Kind.Armor, 21000000).ErId < 0);
        check("item audit: the summary counts items, lot slots and shop rows: " + Summary(entries),
            Summary(entries).StartsWith("4 of 6 DS3 items", StringComparison.Ordinal) && Summary(entries).Contains("lot slots 5/6") && Summary(entries).Contains("shop rows 1/2"));
    }
}
