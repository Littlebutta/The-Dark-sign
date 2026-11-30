using System.Text;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// <c>DarkSignPorter item-id-probe</c>: a test copy of the built regulation for the question "does Elden Ring drop a
/// talisman or goods item whose ID is too big?" (ported DS3 rings at 100,000,000+ show the pickup message but never
/// reach the inventory, 1.0.851). Talismans and goods have no item-instance slot: their inventory handle is the item
/// ID with a type byte on top (owned talisman 0x20000816 has handle 0xA0000816), and every vanilla talisman / goods
/// ID is below 0x800000, while weapons and armour (instance slots, handles from a counter) go to 199,003,000.
/// The probe copies one ported ring row (and one vanilla talisman, and one ported goods row) to IDs on either side of
/// 0x800000 and 0x1000000, changing nothing but the ID, and lists them in a copy of the F1 item list. Nothing under
/// Mods\ER is written: the outputs go to Work\scratch\item-id-probe for a swap test.
/// </summary>
public static class ItemIdProbe
{
    public const int Ring = 100_020_010; // Chloranthy Ring as built (RingPort.FirstNewId + 20010)
    public static readonly int[] TalismanIds = [20_010, 8_388_000, 8_390_000, 16_770_000, 16_780_000];
    public const int VanillaTalisman = 1000, VanillaCopy = 100_001_000;
    public static readonly int[] GoodsIds = [7_990_000, 8_390_000];

    public static int Run(PorterContext ctx)
    {
        var mod = ParamStore.Load(PorterGame.EldenRing, Path.GetDirectoryName(ctx.ModPath("regulation.bin"))!, ctx.Data);
        var acc = mod.Get("EquipParamAccessory")!;
        var goods = mod.Get("EquipParamGoods")!;
        var lines = new List<string>();
        var report = new List<string> { "# item-id-probe: give each PROBE item (F1, DS3 tab), then check the inventory for its handle" };

        var ring = acc[Ring] ?? acc.Rows.FirstOrDefault(r => r.ID >= RingPort.FirstNewId && r.ID < 999_999_999)
            ?? throw new InvalidDataException("no ported ring row (100,000,000+) in the built regulation");
        foreach (var id in TalismanIds)
            Add(acc, ring, id, 0x20000000, 0xA0000000, $"copy of {ring.ID}", lines, report);
        var vanilla = acc[VanillaTalisman] ?? throw new InvalidDataException("no vanilla talisman 1000");
        Add(acc, vanilla, VanillaCopy, 0x20000000, 0xA0000000, $"copy of vanilla {vanilla.ID}", lines, report);
        report.Add($"control: ported ring as built {(uint)ring.ID | 0x20000000:X8} -> handle {(uint)ring.ID | 0xA0000000:X8}; vanilla {(uint)vanilla.ID | 0x20000000:X8}");

        var good = goods.Rows.FirstOrDefault(r => r.ID >= GoodsPort.FirstNewId && r.ID < 999_999_999);
        if (good is null)
            report.Add("goods: no ported goods row (90,000,000+) in the built regulation, goods part skipped");
        else
        {
            foreach (var id in GoodsIds)
                Add(goods, good, id, 0x40000000, 0xB0000000, $"copy of goods {good.ID}", lines, report);
            report.Add($"control: ported goods as built {(uint)good.ID | 0x40000000:X8} -> handle {(uint)good.ID | 0xB0000000:X8}");
            lines.Add($"{(uint)good.ID | 0x40000000:X}\tItem\t0\t0\tPROBE goods as built {good.ID}\tDS3");
        }
        lines.Add($"{(uint)ring.ID | 0x20000000:X}\tTalisman\t0\t0\tPROBE ring as built {ring.ID}\tDS3");
        acc.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        goods.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));

        var dir = ctx.WorkPath("scratch", "item-id-probe");
        Directory.CreateDirectory(dir);
        mod.Save(Path.Combine(dir, "regulation.bin"));
        var list = ctx.ModPath(ItemList.FileName);
        lines.AddRange(File.Exists(list) ? File.ReadAllLines(list) : []);
        File.WriteAllLines(Path.Combine(dir, ItemList.FileName), lines, new UTF8Encoding(false));
        File.WriteAllLines(Path.Combine(dir, "probe.txt"), report, new UTF8Encoding(false));
        report.ForEach(Console.WriteLine);
        Console.WriteLine($"item-id-probe: regulation.bin, {ItemList.FileName}, probe.txt -> {dir}");
        return 0;
    }

    private static void Add(PARAM param, PARAM.Row from, int id, uint category, uint handle, string what, List<string> lines, List<string> report)
    {
        if (param[id] is not null)
            throw new InvalidDataException($"{param.ParamType}: probe ID {id} is already taken");
        param.Rows.Add(new PARAM.Row(from) { ID = id, Name = $"PROBE {what}" });
        string kind = category == 0x20000000 ? "Talisman" : "Item";
        lines.Add($"{(uint)id | category:X}\t{kind}\t0\t0\tPROBE {id} ({what})\tDS3");
        report.Add($"{(uint)id | category:X8} ({id}, 0x{id:X}, {what}) -> handle {(uint)id | handle:X8}");
    }
}
