using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The in-game choice between DS3's upgrade materials and Elden Ring's, without the F1 menu (which a published mod
/// doesn't have) and without a rebuild (Devin, 2026-11-29). DS3's titanite is the default: the ported lots and shops
/// give the DS3 rows (<see cref="GoodsPort"/>). Every save gets a "Smithing Choice" item; using it switches the choice:
/// <list type="bullet">
/// <item>Two items show the choice in the inventory: <see cref="Ds3Item"/> while DS3's titanite is chosen,
/// <see cref="ErItem"/> while Elden Ring's stones are. Both apply <see cref="SpEffect"/> when used and are not used up.</item>
/// <item>Common events (port-maps adds them, <see cref="AddTo"/>): the gift event gives the item matching
/// <see cref="ErModeFlag"/> whenever the player holds neither (inventory or chest); the switch event waits for the
/// SpEffect, flips the flag and swaps the one item for the other; one event per upgrade material turns each DS3 row
/// the player holds into its Elden Ring equivalent while Elden Ring's are chosen (one at a time, every frame).</item>
/// </list>
/// Switching back to DS3 leaves smithing stones as they are: the player may have Elden Ring's own stones for Elden
/// Ring weapons, and the event can't tell those from converted ones. Items are given with 2003[43] "Directly Give
/// Player Item", whose count is the event value at <see cref="OneFlag"/> (one bit, set on first).
/// </summary>
public static class UpgradeChoice
{
    /// <summary>Goods IDs of the two choice items: below GoodsPort's 4,000,000 + DS3 ID rows, above the spells'
    /// 3,000,000 + Magic ID / 1000, and holdable (<see cref="ItemPorts.InlineHandleIdLimit"/>; 89,999,000 was not).</summary>
    public const int Ds3Item = 3_999_000, ErItem = 3_999_001;

    /// <summary>The SpEffect both items apply (below SpEffectPort's 690,000,000+).</summary>
    public const int SpEffect = 689_990_000;

    /// <summary>Saved (the run block's 0-999): on while Elden Ring's stones are chosen. Off, the default, is DS3's titanite.</summary>
    public const uint ErModeFlag = RunEvents.FlagBlock + 190;

    /// <summary>Saved, set on before each give: the one-bit event value 2003[43] reads as the count (1).</summary>
    public const uint OneFlag = RunEvents.FlagBlock + 191;

    /// <summary>
    /// Events 3110-3171 of the run block: gift, switch, then one per upgrade material. Up to 1.0.1278 they were 3600+,
    /// which <see cref="MapStates"/> clears for its own right after, so no build ever had them: nobody got the item and
    /// no titanite was turned into a stone (2026-12-25; <see cref="RunEvents.CommonEvents"/> keeps the ranges apart).
    /// </summary>
    public const uint FirstEvent = RunEvents.FlagBlock + 3110;
    public const int MaxPairs = 60;
    public static bool IsOurs(long id) => id >= FirstEvent && id < FirstEvent + 2 + MaxPairs;

    /// <summary>Work\reports file port-weapons writes and port-maps reads: "Elden Ring goods, DS3 goods, name".</summary>
    public const string PairsFile = "upgrade-choice.tsv";

    public const string Ds3Name = "Smithing Choice: Dark Souls III", ErName = "Smithing Choice: Elden Ring";

    private const string Ds3Info = "Titanite found in the lands of Dark Souls III stays titanite.\nUse to choose Elden Ring's smithing stones instead.";
    private const string ErInfo = "Titanite found in the lands of Dark Souls III becomes Elden Ring's smithing stones as soon as it is picked up.\nUse to choose titanite instead.";
    private const string Caption =
        "A smith's token from another age. Whoever holds it decides which stones the forge will take.\n\n" +
        "Choosing smithing stones turns all titanite held into its smithing stone. Choosing titanite again leaves the smithing stones as they are.";

    private const uint Player = 10000;
    private const byte Goods = 3;

    /// <summary>Elden Ring goods preferred as the items' template: used from the pouch, apply a SpEffect.</summary>
    private static readonly string[] TemplateNames = ["Furlcalling Finger Remedy", "Boiled Crab", "Boiled Prawn"];

    /// <summary>
    /// Adds the two items and their SpEffect to the regulation, with their names, text, icons and item-list names.
    /// <paramref name="swaps"/> are GoodsPort's upgrade materials (Elden Ring equivalent, DS3 row, name).
    /// </summary>
    public static string AddItems(ItemPortRun run, PARAM erGoods, IReadOnlyDictionary<int, string> erNames, IReadOnlyList<(int Er, int Ds3, string Name)> swaps)
    {
        if (swaps.Count == 0)
            return "goods: no upgrade materials, no Smithing Choice item";
        var effects = run.Er.Get("SpEffectParam") ?? throw new InvalidDataException("Elden Ring has no SpEffectParam");
        if (erGoods[Ds3Item] is not null || erGoods[ErItem] is not null || effects[SpEffect] is not null)
            throw new InvalidDataException($"goods {Ds3Item}/{ErItem} or SpEffect {SpEffect} is already taken");
        var template = Template(erGoods, erNames) ?? throw new InvalidDataException("no Elden Ring goods row to build it on");

        // The SpEffect: nothing but a marker the switch event waits for, from the values most Elden Ring rows have
        // (a blank row has every multiplier at 0, see SpEffectPort).
        var common = ParamDefaults.Common(effects, r => r.ID < SpEffectPort.FirstNewId);
        var effect = new PARAM.Row(SpEffect, "[Dark Sign] Smithing Choice", effects.AppliedParamdef);
        ParamDefaults.Fill(effect, common);
        ParamDefaults.Set(effect, "effectEndurance", 1);
        foreach (var chain in new[] { "replaceSpEffectId", "cycleOccurrenceSpEffectId", "atkOccurrenceSpEffectId" })
            ParamDefaults.Set(effect, chain, -1);
        effects.Rows.Add(effect);
        effects.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));

        // Icons: the DS3 one shows a titanite shard, the Elden Ring one its smithing stone.
        var (er, ds3, _) = swaps.OrderBy(s => s.Ds3).First();
        int ds3Icon = erGoods[ds3] is { } d ? ParamDefaults.Int(d, "iconId") : 0, erIcon = erGoods[er] is { } e ? ParamDefaults.Int(e, "iconId") : 0;
        foreach (var (id, name, info, icon) in new[] { (Ds3Item, Ds3Name, Ds3Info, ds3Icon), (ErItem, ErName, ErInfo, erIcon) })
        {
            var row = new PARAM.Row(id, $"[Dark Sign] {name}", erGoods.AppliedParamdef);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
            ParamDefaults.Set(row, "refCategory", 2);
            ParamDefaults.Set(row, "refId_default", SpEffect);
            ParamDefaults.Set(row, "isConsume", 0);
            ParamDefaults.Set(row, "maxNum", 1);
            ParamDefaults.Set(row, "maxRepositoryNum", 1);
            ParamDefaults.Set(row, "weight", 0);
            ParamDefaults.Set(row, "sellValue", 0);
            ParamDefaults.Set(row, "isDiscard", 0);
            ParamDefaults.Set(row, "isDrop", 0);
            foreach (var none in new[] { "replaceItemId", "appearanceReplaceItemId", "yesNoDialogMessageId", "vagrantItemLotId", "vagrantBonusEneDropItemLotId", "vagrantItemEneDropItemLotId" })
                if (ParamDefaults.Cell(row, none) is not null)
                    ParamDefaults.Set(row, none, none == "yesNoDialogMessageId" ? -1 : 0);
            if (ParamDefaults.Cell(row, "replaceItemId") is not null)
                ParamDefaults.Set(row, "replaceItemId", -1);
            if (icon > 0)
                ParamDefaults.Set(row, "iconId", icon);
            erGoods.Rows.Add(row);
            run.AddText("GoodsName_dlc02", id, name);
            run.AddText("GoodsInfo_dlc02", id, info);
            run.AddText("GoodsCaption_dlc02", id, Caption);
            if (!run.Names.TryGetValue(DropPort.Kind.Goods, out var names))
                run.Names[DropPort.Kind.Goods] = names = [];
            names[id] = name;
        }
        erGoods.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"goods: Smithing Choice items {Ds3Item}/{ErItem} (template {template.ID} {erNames.GetValueOrDefault(template.ID, "")}, SpEffect {SpEffect}) "
               + $"switch {swaps.Count} upgrade materials between DS3's and Elden Ring's";
    }

    private static PARAM.Row? Template(PARAM erGoods, IReadOnlyDictionary<int, string> erNames)
    {
        foreach (var name in TemplateNames)
            foreach (var (id, n) in erNames.OrderBy(p => p.Key))
                if (n == name && erGoods[id] is { } row && Usable(row))
                    return row;
        return erGoods.Rows.FirstOrDefault(r => r.ID >= 100 && r.ID < GoodsPort.FirstNewId && Usable(r));
    }

    private static bool Usable(PARAM.Row r) =>
        ParamDefaults.Int(r, "goodsType") == 0 && ParamDefaults.Int(r, "refCategory") == 2 && ParamDefaults.Int(r, "isConsume") == 1
        && ParamDefaults.Int(r, "isSuppleItem") == 0 && ParamDefaults.Int(r, "isFullSuppleItem") == 0;

    public static void WritePairs(PorterContext ctx, IReadOnlyList<(int Er, int Ds3, string Name)> swaps)
    {
        var path = ctx.WorkPath("reports", PairsFile);
        var lines = new List<string> { "# Elden Ring goods\tDS3 goods\tname (written by DarkSignPorter port-weapons; port-maps adds the Smithing Choice events)" };
        lines.AddRange(swaps.GroupBy(s => s.Ds3).Select(g => g.First()).Select(s => $"{s.Er}\t{s.Ds3}\t{s.Name.Replace('\t', ' ')}"));
        File.WriteAllLines(path, lines);
    }

    public static List<(int Er, int Ds3)> ReadPairs(IEnumerable<string> lines) =>
        lines.Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t'))
            .Where(c => c.Length >= 2 && int.TryParse(c[0], out _) && int.TryParse(c[1], out _))
            .Select(c => (int.Parse(c[0]), int.Parse(c[1]))).ToList();

    /// <summary>
    /// Adds the gift, switch and conversion events to common.emevd (replacing an earlier build's) and starts them from
    /// event 0. Returns the report line.
    /// </summary>
    public static string AddTo(EMEVD common, PorterContext ctx)
    {
        var path = ctx.WorkPath("reports", PairsFile);
        return AddTo(common, File.Exists(path) ? ReadPairs(File.ReadAllLines(path)) : []);
    }

    public static string AddTo(EMEVD common, IReadOnlyList<(int Er, int Ds3)> pairs)
    {
        common.Events.RemoveAll(e => IsOurs(e.ID));
        foreach (var c in common.Events.Where(e => e.ID == 0))
            c.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsOurs(BitConverter.ToUInt32(i.ArgData, 4)));
        if (pairs.Count == 0)
            return $"Smithing Choice: no upgrade pairs (Work\\reports\\{PairsFile} from port-weapons); no events";
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            common.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        var events = Events(pairs);
        foreach (var e in events)
        {
            common.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));
        }
        return $"Smithing Choice: events {FirstEvent}-{FirstEvent + events.Count - 1} (gift, switch, {events.Count - 2} upgrade materials), flag {ErModeFlag} on = Elden Ring's stones";
    }

    /// <summary>The events: gift, switch, then one per pair (at most <see cref="MaxPairs"/>).</summary>
    public static List<EMEVD.Event> Events(IReadOnlyList<(int Er, int Ds3)> pairs)
    {
        var gift = new EMEVD.Event(FirstEvent, EMEVD.Event.RestBehaviorType.Default);
        gift.Instructions.AddRange(
        [
            RunEvents.Make(1001, 0, 1f),                   // WAIT 1 s (no busy loop while a give doesn't take)
            IfHasItem(Ds3Item, 0),                         // holds neither, inventory or chest
            IfHasItem(ErItem, 0),
            SetFlag(OneFlag, 1),
            SkipIfFlag(2, 1, ErModeFlag),
            Give(Ds3Item),
            EndRestart(),
            Give(ErItem),
            EndRestart(),
        ]);
        var change = new EMEVD.Event(FirstEvent + 1, EMEVD.Event.RestBehaviorType.Default);
        change.Instructions.AddRange(
        [
            IfSpEffect(1),                                 // an item was used
            RunEvents.Make(2004, 21, Player, SpEffect),    // Clear SpEffect
            SetFlag(OneFlag, 1),
            SkipIfFlag(4, 1, ErModeFlag),
            SetFlag(ErModeFlag, 1),                        // DS3 -> Elden Ring
            Remove(Ds3Item),
            Give(ErItem),
            RunEvents.Make(1000, 3, (byte)3),              // SKIP 3
            SetFlag(ErModeFlag, 0),                        // Elden Ring -> DS3
            Remove(ErItem),
            Give(Ds3Item),
            IfSpEffect(0),                                 // once it is gone, so one use switches once
            EndRestart(),
        ]);
        var events = new List<EMEVD.Event> { gift, change };
        foreach (var (er, ds3) in pairs.Take(MaxPairs))
        {
            var convert = new EMEVD.Event(FirstEvent + (uint)events.Count, EMEVD.Event.RestBehaviorType.Default);
            convert.Instructions.AddRange(
            [
                RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, ErModeFlag), // IF Elden Ring's chosen
                RunEvents.Make(3, 4, (sbyte)0, Goods, ds3, (byte)1),          // IF the player has the DS3 row (inventory)
                SetFlag(OneFlag, 1),
                RunEvents.Make(2003, 24, Goods, ds3, 1),                      // Remove one
                Give(er),
                EndRestart(),
            ]);
            events.Add(convert);
        }
        return events;
    }

    private static EMEVD.Instruction IfHasItem(int item, byte owns) => RunEvents.Make(3, 16, (sbyte)0, Goods, item, owns);
    private static EMEVD.Instruction IfSpEffect(byte has) => RunEvents.Make(4, 5, (sbyte)0, Player, SpEffect, has, (sbyte)0, 1f);
    private static EMEVD.Instruction SetFlag(uint flag, byte on) => RunEvents.Make(2003, 66, (byte)0, flag, on);
    private static EMEVD.Instruction SkipIfFlag(byte lines, byte state, uint flag) => RunEvents.Make(1003, 1, lines, state, (byte)0, flag);
    private static EMEVD.Instruction Remove(int item) => RunEvents.Make(2003, 24, Goods, item, 1);
    private static EMEVD.Instruction Give(int item) => RunEvents.Make(2003, 43, Goods, item, OneFlag, 1u);
    private static EMEVD.Instruction EndRestart() => RunEvents.Make(1000, 4, (byte)1);

    /// <summary>Offline checks (part of effects-selftest).</summary>
    public static void SelfTest(Action<bool, string> check)
    {
        var common = new EMEVD(EMEVD.Game.Sekiro);
        common.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        AddTo(common, [(10100, 90_001_000), (10104, 90_001_001)]);
        var line = AddTo(common, [(10100, 90_001_000), (10104, 90_001_001)]);
        var ours = common.Events.Where(e => IsOurs(e.ID)).ToList();
        var starts = common.Events[0].Instructions.Count(i => i.Bank == 2000 && i.ID == 0);
        check(ours.Count == 4 && starts == 4 && line.Contains("2 upgrade materials"), "smithing choice: gift, switch and one event per upgrade material, added once (a rerun replaces them)");
        var change = ours.First(e => e.ID == FirstEvent + 1);
        // SKIP 4 from line 3 lands on "Set flag off" (line 8); SKIP 3 from line 7 lands on the wait (line 11).
        check(change.Instructions[3].Bank == 1003 && change.Instructions[3].ArgData[0] == 4 && change.Instructions[8].Bank == 2003
              && change.Instructions[8].ArgData[^1] == 0 && change.Instructions[7].ArgData[0] == 3 && change.Instructions[11].Bank == 4,
            "smithing choice: the switch's skips land on the other branch and on the wait");
        var convert = ours.First(e => e.ID == FirstEvent + 2);
        check(BitConverter.ToInt32(convert.Instructions[1].ArgData, 4) == 90_001_000 && BitConverter.ToInt32(convert.Instructions[4].ArgData, 4) == 10100,
            "smithing choice: a conversion event removes the DS3 row and gives its Elden Ring equivalent");
        // Up to 1.0.1278 they shared numbers with the map states, whose managers go in right after and cleared them away.
        MapStates.AddManagers(common, []);
        check(common.Events.Count(e => IsOurs(e.ID)) == 4 && common.Events[0].Instructions.Count(i => i.Bank == 2000 && i.ID == 0) == 4
              && RunEvents.Unowned(common).Count == 0, "smithing choice: its events stay when the map states add theirs");
        check(RunEvents.SharedNumbers() is { Count: 0 }, $"no two features share event numbers in common.emevd ({string.Join(", ", RunEvents.SharedNumbers())})");
        check(ReadPairs(["# header", "10100\t90001000\tTitanite Shard", "bad"]).SequenceEqual([(10100, 90001000)]), "smithing choice: pairs file read back");
    }
}
