using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> ShopChecks()
    {
        yield return ("shops: what people ask for, take and count is the ported item, through state group arguments too; one that isn't ported is no one's", TalkItemsMove);
        yield return ("shops: the flags a DS3 event script, an item lot or a talk script turns on are found, handed-on ones too, and only those", ShopFlagSources);
        yield return ("shops: a ware waits for DS3's flag, costs DS3's boss soul and counts its stock; one whose flag nothing turns on is for sale from the start", ShopRows);
    }

    private static void TalkItemsMove()
    {
        const int asks = 0x7FFFFFE8, takes = 0x7FFFFFE9;
        static TalkPort.Node L(long v) => new TalkPort.Lit(v);
        static TalkPort.Node Arg(int n) => new TalkPort.Op(0xB8, [L(n)]);
        static byte[] Held(TalkPort.Node type, TalkPort.Node item) =>
            TalkPort.Emit([new TalkPort.Op(0xA1, [new TalkPort.Op(0x95, [new TalkPort.Call(L(47), [type, item, L(4), L(1), L(0)]), L(1)])])]);
        ESD Script(bool er)
        {
            var esd = new ESD(true, 3) { StateGroups = new() { [1] = new() { [0] = new ESD.State() }, [asks] = new() { [0] = new ESD.State() }, [takes] = new() { [0] = new ESD.State() } } };
            var top = esd.StateGroups[1][0];
            top.EntryCommands.Add(new ESD.CommandCall(1, 52, TalkInt(3), TalkInt(2112), TalkInt(-1)));
            top.Conditions.Add(new ESD.Condition(0, Held(L(0), L(1000000))));
            top.Conditions.Add(new ESD.Condition(0, Held(L(3), L(9999))));
            if (er)
                return esd;
            // The Fire Keeper's way: a group asks for its first argument, another takes it.
            top.EntryCommands.Add(new ESD.CommandCall(6, asks, TalkInt(390)));
            top.EntryCommands.Add(new ESD.CommandCall(6, takes, TalkInt(2138), TalkInt(2)));
            esd.StateGroups[asks][0].Conditions.Add(new ESD.Condition(0, Held(L(3), Arg(0))));
            esd.StateGroups[takes][0].EntryCommands.Add(new ESD.CommandCall(1, 52, TalkInt(3), TalkArg(0), TalkArg(1)));
            return esd;
        }
        var vocabulary = new TalkPort.Vocabulary();
        vocabulary.Add(Script(er: true));
        var ds3 = Script(er: false);
        var stats = TalkPort.Convert(ds3, vocabulary, f => f, _ => true, new TalkPort.Needs(),
            moveItem: (type, item) => (type, item) switch { (3, 9999) => null, (3, _) => 4_000_000 + item, (0, _) => item + 7, _ => null });
        var back = ESD.Read(ds3.Write());
        var top = back.StateGroups[1][0];
        long Asked(ESD.Condition c) => TalkPort.Parse(c.Evaluator).SelectMany(Walk).OfType<TalkPort.Call>().Single().Args[1] is TalkPort.Lit l ? l.Value : -1;
        Expect(EsdExpr.ReadInt(top.EntryCommands[0].Arguments[1]) == 4_002_112 && EsdExpr.ReadInt(top.EntryCommands[0].Arguments[0]) == 3
               && EsdExpr.ReadInt(top.EntryCommands[0].Arguments[2]) == -1, "taking goods away takes the ported goods; type and count stay");
        Expect(Asked(top.Conditions[0]) == 1000007, "a weapon asked for is looked up as a weapon");
        Expect(Asked(top.Conditions[1]) == 0 && stats.ItemsNotPorted.SetEquals(["Goods 9999"]), "goods that aren't ported become a row no one holds, and are named");
        Expect(EsdExpr.ReadInt(top.EntryCommands[1].Arguments[0]) == 4_000_390, "goods handed to the group that asks for them move");
        Expect(EsdExpr.ReadInt(top.EntryCommands[2].Arguments[0]) == 4_002_138 && EsdExpr.ReadInt(top.EntryCommands[2].Arguments[1]) == 2,
            "goods handed to the group that takes them move, the count beside them doesn't");
        Expect(stats.Items == 4, $"four items counted ({stats.Items})");
        var plain = Script(er: false);
        TalkPort.Convert(plain, vocabulary, f => f, _ => true, new TalkPort.Needs());
        Expect(EsdExpr.ReadInt(plain.StateGroups[1][0].EntryCommands[0].Arguments[1]) == 2112, "without a lookup nothing changes");
    }

    private static void ShopFlagSources()
    {
        static EMEVD.Instruction Set(int id, params object[] args) => new(2003, id, args);
        // Shared event 20006002 (dead flag as its first value), started through one that hands its own value on.
        var common = new EMEVD(EMEVD.Game.DarkSouls3);
        var dead = new EMEVD.Event(20006002) { Instructions = { Set(2, 0u, (byte)1) }, Parameters = { new EMEVD.Parameter(0, 0, 4, 4) } };
        var through = new EMEVD.Event(20006003) { Instructions = { new EMEVD.Instruction(2000, 6, [20006002u, 0u, 0u]) }, Parameters = { new EMEVD.Parameter(0, 8, 0, 4) } };
        common.Events.AddRange([dead, through]);
        var map = new EMEVD(EMEVD.Game.DarkSouls3);
        var start = new EMEVD.Event(0);
        start.Instructions.AddRange([
            new EMEVD.Instruction(2000, 6, [20006002u, 999u, 1138u]), new EMEVD.Instruction(2000, 6, [20006003u, 1238u]), new EMEVD.Instruction(2000, 0, [0u, 13005895u, 6300u]),
            Set(2, 9300u, (byte)1), Set(2, 9301u, (byte)0), Set(22, 50u, 52u, (byte)1), Set(22, 60u, 62u, (byte)0)]);
        var boss = new EMEVD.Event(13005895) { Instructions = { Set(62, 0u, (byte)1) }, Parameters = { new EMEVD.Parameter(0, 0, 0, 4) } };
        map.Events.AddRange([start, boss]);
        var on = Ds3FlagSources.TurnedOn(map, common);
        Expect(on.SetEquals([1138, 1238, 6300, 9300, 50, 51, 52]), $"an event script's flags, with the values it hands on ({string.Join(" ", on.Order())})");

        var lots = PeopleParam("ITEMLOT_PARAM_ST", [("getItemFlagId", PARAMDEF.DefType.s32, -1)], (1, [("getItemFlagId", 53700990)]), (2, [("getItemFlagId", -1)]));
        Expect(Ds3FlagSources.TurnedOn(lots).SequenceEqual([53700990L]), "an item lot's flag");

        const int gives = 0x7FFFFFF0, asks = 0x7FFFFFF1;
        var esd = new ESD(true, 3) { StateGroups = new() { [1] = new() { [0] = new ESD.State() }, [gives] = new() { [0] = new ESD.State() }, [asks] = new() { [0] = new ESD.State() } } };
        esd.StateGroups[1][0].EntryCommands.AddRange([
            new ESD.CommandCall(1, 11, TalkInt(70000100), TalkInt(1)), new ESD.CommandCall(1, 11, TalkInt(70000101), TalkInt(0)),
            new ESD.CommandCall(6, gives, TalkInt(70000102), TalkInt(2101)), new ESD.CommandCall(6, asks, TalkInt(70000103)),
            new ESD.CommandCall(5, 11, TalkInt(1), TalkInt(70000104), TalkInt(1))]);
        esd.StateGroups[gives][0].EntryCommands.Add(new ESD.CommandCall(1, 11, TalkArg(0), TalkInt(1)));
        esd.StateGroups[asks][0].Conditions.Add(new ESD.Condition(0, TalkPort.Emit([new TalkPort.Op(0xA1,
            [new TalkPort.Op(0x95, [new TalkPort.Call(new TalkPort.Lit(15), [new TalkPort.Op(0xB8, [new TalkPort.Lit(0)])]), new TalkPort.Lit(1)])])])));
        Expect(Ds3FlagSources.TurnedOn(esd).SetEquals([70000100, 70000102, 70000104]), "a talk script's flags, given straight or handed on; not the one it turns off or only asks for");
    }

    private static void ShopRows()
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, S16 = PARAMDEF.DefType.s16, U8 = PARAMDEF.DefType.u8, U32 = PARAMDEF.DefType.u32;
        (string, PARAMDEF.DefType, object)[] sets(string id, string num, string? kind) =>
            [.. Enumerable.Range(1, 5).SelectMany(i => new (string, PARAMDEF.DefType, object)[] { ($"{id}{i:D2}", S32, -1), ($"{num}{i:D2}", PARAMDEF.DefType.s8, (sbyte)-1), ($"isDisableDispNum{i:D2}", U8, (byte)0) }
                .Concat(kind is null ? [] : [($"{kind}{i:D2}", U8, (object)(byte)4)]))];
        PARAM Shop(params (int, (string, object)[])[] rows) => PeopleParam("SHOP_LINEUP_PARAM",
            [("equipId", S32, 0), ("value", S32, 0), ("mtrlId", S32, -1), ("EventFlag", S32, -1), ("qwcID", S32, -1), ("sellQuantity", S16, (short)-1), ("equipType", U8, (byte)0)], rows);
        var ds3 = new Dictionary<string, PARAM>
        {
            ["ShopLineupParam"] = Shop(
                (110000, [("equipId", 100), ("equipType", 3), ("value", 300)]),
                (110050, [("equipId", 294), ("equipType", 3), ("value", 500), ("EventFlag", 74001060), ("qwcID", 70000100), ("sellQuantity", 6)]),
                (110850, [("equipId", 300), ("equipType", 1), ("value", 9000), ("EventFlag", 74001492), ("qwcID", 9300), ("sellQuantity", 1)]),
                (110851, [("equipId", 301), ("equipType", 1), ("value", 9000), ("qwcID", 70000999)]),
                (30020, [("equipId", 16040000), ("equipType", 0), ("mtrlId", 100002), ("qwcID", 6300)]),
                (30021, [("equipId", 16050000), ("equipType", 0), ("mtrlId", 100003), ("value", 5000)]),
                (200000, [("equipId", 100), ("equipType", 3)])),
            ["EquipMtrlSetParam"] = PeopleParam("EQUIP_MTRL_SET_PARAM_ST", sets("MaterialId", "ItemNum", null),
                (100002, [("MaterialId01", 714), ("ItemNum01", 1)]), (100003, [("MaterialId01", 5), ("ItemNum01", 1)])),
        };
        var er = new Dictionary<string, PARAM>
        {
            ["ShopLineupParam"] = PeopleParam("SHOP_LINEUP_PARAM",
                [("equipId", S32, 0), ("value", S32, 0), ("mtrlId", S32, -1), ("eventFlag_forStock", U32, 0u), ("eventFlag_forRelease", U32, 0u), ("sellQuantity", S16, (short)-1), ("equipType", U8, (byte)0), ("costType", U8, (byte)0)],
                (101, [("equipId", 7), ("equipType", 3), ("eventFlag_forRelease", 5u)]), (TalkPort.ShopBase + 5, [("equipId", 8)])),
            ["EquipMtrlSetParam"] = PeopleParam("EQUIP_MTRL_SET_PARAM_ST", sets("materialId", "itemNum", "materialCate"),
                (900000, [("materialId01", 2950), ("itemNum01", 1)]), (ShopShelves.MaterialBase + 1, [("materialId01", 1)])),
        };
        var log = ShopShelves.Write(er.GetValueOrDefault, ds3.GetValueOrDefault, [(30000, 59999), (110000, 119999)],
            (type, item) => (type, item) switch { (3, 5) => null, (3, _) => 4_000_000 + item, _ => item }, f => f + 1_000_000_000, (f, n) => n == ShopShelves.StockFlags ? f + 1_100_000_000 : 0,
            new HashSet<long> { 70000100, 9300, 6300 });
        int Get(int id, string field) => PeopleArmour.Cell(er["ShopLineupParam"].Rows.Single(r => r.ID == TalkPort.ShopBase + id), field);
        Expect(er["ShopLineupParam"].Rows.Select(r => r.ID).SequenceEqual([101, .. new[] { 30020, 30021, 110000, 110050, 110850, 110851 }.Select(i => TalkPort.ShopBase + i)]),
            "the opened ranges' wares, in order, in place of an earlier run's");
        Expect(Get(110000, "eventFlag_forRelease") == 0 && Get(110000, "sellQuantity") == -1 && Get(110000, "equipId") == 4_000_100 && Get(110000, "value") == 300, "a plain ware is for sale from the start, without limit");
        Expect(Get(110050, "eventFlag_forRelease") == 1_070_000_100 && Get(110050, "sellQuantity") == 6 && Get(110050, "eventFlag_forStock") == 1_174_001_060,
            "a ware of the umbral ashes waits for them, and its stock of six has flags in a row to count in");
        Expect(Get(110850, "eventFlag_forRelease") == 1_000_009_300 && Get(110850, "sellQuantity") == 1 && Get(110850, "eventFlag_forStock") == 1_074_001_492, "a boss's armour waits for the boss, one of a kind");
        Expect(Get(110851, "eventFlag_forRelease") == 0 && log.Any(l => l.Contains("70000999 (1)")), "a flag nothing turns on: for sale from the start, and named");
        Expect(Get(30020, "mtrlId") == ShopShelves.MaterialBase + 100002 && Get(30020, "eventFlag_forRelease") == 1_000_006_300 && Get(30021, "mtrlId") == -1 && log.Any(l => l.Contains("100003")),
            "a boss weapon costs its set; a set whose goods aren't ported is left out and named");
        var cost = er["EquipMtrlSetParam"].Rows.Where(r => r.ID >= ShopShelves.MaterialBase).ToList();
        Expect(er["EquipMtrlSetParam"].Rows.Count == 2 && cost is [{ ID: ShopShelves.MaterialBase + 100002 } set] && PeopleArmour.Cell(set, "materialId01") == 4_000_714
               && PeopleArmour.Cell(set, "itemNum01") == 1 && PeopleArmour.Cell(set, "materialCate01") == 4 && PeopleArmour.Cell(set, "materialId02") == -1,
            "the set is one of the ported boss soul, in place of an earlier run's");
    }
}
