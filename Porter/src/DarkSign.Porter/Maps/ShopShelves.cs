using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's shops on Elden Ring's shelves: every ShopLineupParam row of the ranges the converted talk scripts open, at
/// <see cref="TalkPort.ShopBase"/> + the DS3 row, selling the ported item (or Elden Ring's of the same name).
/// <list type="bullet">
/// <item><b>When a ware is for sale.</b> 476 of DS3's 662 rows wait for a flag (the field its paramdef calls qwcID): what
/// the shrine handmaid sells once umbral ashes are handed over (70000100 and up), a boss's armour once the boss is dead
/// (93xx), a dead person's clothes, the spells of a tome. Elden Ring's row has the same field at the same place
/// (eventFlag_forRelease; its program, 2.7.2 +0xd4d0d0, takes 0 and -1 as "always" and otherwise asks the flag). Up to
/// b1224c it was written as 0, so every shop sold everything from the start. A ware whose flag nothing in the port turns
/// on (<see cref="Ds3FlagSources"/>) stays for sale from the start and is named in the log.</item>
/// <item><b>What it costs besides souls.</b> Ludleth's 48 rows name a material set (mtrlId): one boss soul each. Elden Ring's
/// remembrance shop does the same with sets of its own (900000 and up), so DS3's sets are added at <see cref="MaterialBase"/>.
/// Up to b1224c they were left out, and he gave the boss weapons away.</item>
/// <item><b>How many there are.</b> A limited ware counts its sales from its stock flag on: alone for one of a kind, over the
/// flags after it for more (both games leave ten between such wares). Those get <see cref="StockFlags"/> flags in a row.</item>
/// </list>
/// </summary>
public static class ShopShelves
{
    /// <summary>New EquipMtrlSetParam rows for the wares' costs: this + DS3's set number (100000 and up).</summary>
    public const int MaterialBase = 9_500_000;
    private const int MaterialEnd = 10_000_000;

    /// <summary>How many flags a stock of more than one is given to count in: the room both games leave.</summary>
    public const int StockFlags = 10;

    /// <param name="er">Elden Ring's tables by name (changed here).</param>
    /// <param name="ds3">DS3's tables by name.</param>
    /// <param name="shops">The DS3 row ranges the converted scripts open.</param>
    /// <param name="items">A DS3 item's (type, row) Elden Ring row, or null.</param>
    /// <param name="moveFlag">A DS3 flag's Elden Ring number.</param>
    /// <param name="moveBlock">The Elden Ring number of the first of so many DS3 flags in a row; 0 or less without room.</param>
    /// <param name="turnedOn">The DS3 flags something in the port turns on.</param>
    public static List<string> Write(Func<string, PARAM?> er, Func<string, PARAM?> ds3, IReadOnlyCollection<(int Start, int End)> shops, Func<int, int, int?> items,
        Func<long, long>? moveFlag, Func<long, int, long>? moveBlock, IReadOnlySet<long> turnedOn)
    {
        if (shops.Count == 0)
            return ["people talk: no shops opened by the converted scripts"];
        var shop = er("ShopLineupParam") ?? throw new InvalidDataException("Elden Ring has no ShopLineupParam");
        shop.Rows.RemoveAll(r => r.ID >= TalkPort.ShopBase);
        if (ds3("ShopLineupParam") is not { } ds3Shop)
            return [$"people talk: {shops.Count} shops opened but DS3's ShopLineupParam is unreadable: their shelves are empty"];
        var costs = new Costs(ds3("EquipMtrlSetParam"), er("EquipMtrlSetParam"), goods => items(3, goods));
        // The row to copy: a plain goods row sold for runes.
        var template = shop.Rows.Where(r => PeopleArmour.Cell(r, "equipType") == 3 && PeopleArmour.Cell(r, "costType") <= 0 && PeopleArmour.Cell(r, "mtrlId") <= 0)
                           .OrderBy(r => r.ID).FirstOrDefault() ?? shop.Rows.OrderBy(r => r.ID).First();
        int sold = 0, noItem = 0, once = 0, counted = 0, uncounted = 0, listPrice = 0, waiting = 0, costly = 0;
        var neverOn = new SortedDictionary<int, int>();
        var done = new HashSet<int>();
        foreach (var (start, end) in shops)
            foreach (var source in ds3Shop.Rows.Where(r => r.ID >= start && r.ID <= end))
            {
                if (!done.Add(source.ID))
                    continue;
                int type = PeopleArmour.Cell(source, "equipType"), item = PeopleArmour.Cell(source, "equipId");
                if (type is < 0 or > 3 || items(type, item) is not int erItem)
                {
                    noItem++;
                    continue;
                }
                var row = new PARAM.Row(TalkPort.ShopBase + source.ID, source.Name ?? "", shop.AppliedParamdef);
                for (int i = 0; i < row.Cells.Count; i++)
                    row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
                PeopleArmour.SetCell(row, "equipId", erItem);
                PeopleArmour.SetCell(row, "equipType", type);
                PeopleArmour.SetCell(row, "value", Price(ds3, source, ref listPrice));

                int material = PeopleArmour.Cell(source, "mtrlId") is > 0 and var set ? costs.Row(set) : -1;
                PeopleArmour.SetCell(row, "mtrlId", material);
                if (material > 0)
                    costly++;

                // Up to 1.0.57x every ware sold without limit (one-of-a-kind rings, weapons and keys bought again and again).
                int stockFlag = PeopleArmour.Cell(source, "EventFlag"), quantity = PeopleArmour.Cell(source, "sellQuantity");
                int stock = stockFlag <= 0 || quantity <= 0 ? 0 : quantity == 1 ? Flag(stockFlag, moveFlag) : InRange(moveBlock?.Invoke(stockFlag, StockFlags));
                PeopleArmour.SetCell(row, "sellQuantity", stock > 0 ? quantity : -1);
                PeopleArmour.SetCell(row, "eventFlag_forStock", stock);
                if (stock > 0 && quantity == 1)
                    once++;
                else if (stock > 0)
                    counted++;
                else if (stockFlag > 0 && quantity > 0)
                    uncounted++;

                int condition = PeopleArmour.Cell(source, "qwcID"), release = 0;
                if (condition > 0 && !turnedOn.Contains(condition))
                    neverOn[condition] = neverOn.GetValueOrDefault(condition) + 1;
                else if (condition > 0)
                    release = Flag(condition, moveFlag);
                PeopleArmour.SetCell(row, "eventFlag_forRelease", release);
                if (release > 0)
                    waiting++;
                shop.Rows.Add(row);
                sold++;
            }
        shop.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        costs.Finish();
        var lines = new List<string>
        {
            $"people talk: {shops.Count} shops, {sold} wares on the shelves ({waiting} once DS3's flag for them is on, {costly} for a boss's soul, {once} sold once, "
            + $"{counted} with a stock{(uncounted > 0 ? $", {uncounted} without limit for want of flags to count in" : "")}; {listPrice} at the item's list price) (ShopLineupParam {TalkPort.ShopBase}+), "
            + $"{noItem} DS3 wares with no Elden Ring item yet left off",
        };
        if (neverOn.Count > 0)
            lines.Add($"  shops: {neverOn.Values.Sum()} wares are for sale from the start, because nothing in the port turns their DS3 flag on: "
                      + string.Join(", ", neverOn.Select(f => $"{f.Key} ({f.Value})")));
        lines.AddRange(costs.Missing.Select(m => $"  shops: material set {m.Key} not ported ({m.Value}): its wares cost souls only"));
        return lines;
    }

    /// <summary>
    /// DS3's price of a shop row. A value of -1 (most DS3 wares, every one of the Stone-humped Hag's) means "the item's
    /// list price", which DS3 keeps in the item's own row: EquipParamWeapon shopPrice, EquipParamProtector Unk9,
    /// EquipParamAccessory Costvalue, EquipParamGoods shopId (names as the paramdefs spell them; checked against DS3's
    /// shops: Ember 2000, Titanite Shard 800, Chain Helm 500). Elden Ring never uses -1 and has no such rule, so the
    /// price is written out. Up to 1.0.9xx the -1 was copied as is.
    /// </summary>
    internal static int Price(Func<string, PARAM?> ds3, PARAM.Row source, ref int listPrice)
    {
        int value = PeopleArmour.Cell(source, "value");
        if (value >= 0)
            return value;
        var (param, field) = PeopleArmour.Cell(source, "equipType") switch
        {
            0 => ("EquipParamWeapon", "shopPrice"),
            1 => ("EquipParamProtector", "Unk9"),
            2 => ("EquipParamAccessory", "Costvalue"),
            3 => ("EquipParamGoods", "shopId"),
            _ => ("", ""),
        };
        int id = PeopleArmour.Cell(source, "equipId");
        if (ds3(param)?.Rows.FirstOrDefault(r => r.ID == id) is not { } item || PeopleArmour.Cell(item, field) is not (var price and >= 0))
            return value; // no list price found: left as DS3 wrote it
        listPrice++;
        return price;
    }

    private static int Flag(int ds3Flag, Func<long, long>? moveFlag) => InRange(moveFlag?.Invoke(ds3Flag));

    /// <summary>A flag number a shop row can hold, or 0.</summary>
    private static int InRange(long? flag) => flag is > 0 and < int.MaxValue ? (int)flag.Value : 0;

    /// <summary>DS3's material sets as Elden Ring rows, each written once.</summary>
    private sealed class Costs(PARAM? ds3, PARAM? er, Func<int, int?> goods)
    {
        private readonly SortedDictionary<int, PARAM.Row> _rows = [];
        public SortedDictionary<int, string> Missing { get; } = [];

        /// <summary>The Elden Ring row for a DS3 set, or -1 (and why, in <see cref="Missing"/>).</summary>
        public int Row(int set)
        {
            if (_rows.TryGetValue(set, out var have))
                return have.ID;
            if (Missing.ContainsKey(set))
                return -1;
            string why = "DS3 or Elden Ring has no EquipMtrlSetParam";
            if (ds3 is not null && er is not null && MaterialBase + set < MaterialEnd)
            {
                why = "DS3 has no such row";
                if (ds3.Rows.FirstOrDefault(r => r.ID == set) is { } from && WeaponUpgrades.MaterialSet(from, MaterialBase + set, er, goods, out why) is { } to)
                {
                    _rows[set] = to;
                    return to.ID;
                }
            }
            Missing[set] = why;
            return -1;
        }

        /// <summary>Puts the sets in Elden Ring's table, in place of an earlier run's.</summary>
        public void Finish()
        {
            if (er is null)
                return;
            er.Rows.RemoveAll(r => r.ID is >= MaterialBase and < MaterialEnd);
            er.Rows.AddRange(_rows.Values);
            er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        }
    }
}
