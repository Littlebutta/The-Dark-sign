using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Ports DS3's goods (EquipParamGoods: keys, consumables, throwables, souls, embers, coals, gems, upgrade materials)
/// into Elden Ring, so the map pickups, script lots, shops and enemy drops that name them give something. Up to
/// 1.0.75x only weapons were items: 717 of 1,014 pickups and 440 of 578 shop wares gave nothing (port audit
/// 2026-11-29).
/// <list type="bullet">
/// <item>Spells are goods rows in DS3 too (the ones a Magic row shares the ID of); the spell port does them.</item>
/// <item>A DS3 item Elden Ring has under the same name is that item (the drops' rule, <see cref="DropPort.ItemMap"/>).</item>
/// <item>A DS3 item whose job Elden Ring does with its own item (<see cref="Equivalents"/>: Estus is Elden Ring's
/// flasks, titanite its smithing stones, which the ported weapons upgrade with) is that Elden Ring item.</item>
/// <item>Every other one gets a new row at <see cref="FirstNewId"/> + the DS3 ID: a copy of the Elden Ring goods row
/// that is used the same way (<see cref="Template"/>), with DS3's values laid over it field by field where both games'
/// defs have the field (Elden Ring's EquipParamGoods grew out of DS3's), and what the item does ported with it: the
/// SpEffect, bullet or attack it names (refCategory 2, 1, 0) and the behaviour row it fires (behaviorId).</item>
/// </list>
/// Names, descriptions and lore come from DS3's text, icons from DS3's menus (<see cref="ItemPorts"/>). Report:
/// Work\reports\goods-port.tsv.
/// </summary>
public static class GoodsPort
{
    public const int FirstNewId = 90_000_000;
    public const string ReportFile = "goods-port.tsv";

    /// <summary>
    /// DS3 items whose job Elden Ring does with its own item, by DS3 name -> Elden Ring name (both normalised, see
    /// <see cref="ItemText.Normalize"/>). The ported weapons take their template's reinforcement (Elden Ring's smithing
    /// stones up to +25, somber stones up to +10 for unique ones) and Elden Ring heals with its flasks, so DS3's
    /// titanite and Estus would otherwise be dead weight. DS3's +0..+10 path spread over Elden Ring's +0..+25
    /// (shards +1-3 ~ stones 1-2, large shards +4-6 ~ 3-4, chunks +7-9 ~ 5-6, slab +10 ~ ancient); twinkling titanite
    /// (DS3 unique +1-4 of +5) ~ somber 4.
    /// </summary>
    /// <remarks>
    /// Upgrade materials (Swappable) also get a DS3 row of their own, built on their Elden Ring equivalent, and a line
    /// in <see cref="ModesFile"/>: the F1 menu's "Upgrades" setting swaps the equivalent for the DS3 row in the ported
    /// lots and shops while the game runs, so a player picks Elden Ring or DS3 upgrades without a rebuild (Devin,
    /// 2026-11-29). Estus and its shards stay Elden Ring's in both: Elden Ring refills and upgrades only its own flasks.
    /// </remarks>
    public static readonly (string Ds3, string Er, bool Swappable)[] Equivalents =
    [
        ("Estus Flask", "Flask of Crimson Tears", false),
        ("Ashen Estus Flask", "Flask of Cerulean Tears", false),
        ("Estus Shard", "Golden Seed", false),
        ("Undead Bone Shard", "Sacred Tear", false),
        ("Titanite Shard", "Smithing Stone [2]", true),
        ("Large Titanite Shard", "Smithing Stone [4]", true),
        ("Titanite Chunk", "Smithing Stone [6]", true),
        ("Titanite Slab", "Ancient Dragon Smithing Stone", true),
        ("Twinkling Titanite", "Somber Smithing Stone [4]", true),
        ("Titanite Scale", "Somber Smithing Stone [7]", true),
    ];

    /// <summary>
    /// File next to the mod for the F1 menu's mode settings: "mode, Elden Ring goods ID, DS3 goods ID, name" lines. In
    /// the ported lots (ItemLotParam rows from <see cref="DropPort.FirstLot"/>) and the ported shops (ShopLineupParam
    /// from TalkPort.ShopBase) the DLL swaps the first ID for the second when the mode is set to DS3.
    /// </summary>
    public const string ModesFile = "darksign_item_modes.tsv";

    // DS3 field -> Elden Ring field, same meaning (Paramdex DS3 EQUIP_PARAM_GOODS_ST vs Elden Ring EquipParamGoods).
    // Fields of the same name are found by name; these are the renamed ones.
    private static readonly (string Ds3, string Er)[] Renamed =
    [
        ("refId1", "refId_default"), ("maxRepNum", "maxRepositoryNum"), ("fpConsume", "consumeMP"),
        ("disableMutliDropShare", "disableMultiDropShare"), ("disableUseAtOutofColiseum", "disableUseAtOutOfColiseum"),
        ("VagrantItemLotId", "vagrantItemLotId"), ("VagrantBonusEneDropItemLotId", "vagrantBonusEneDropItemLotId"),
        ("vagrantItemeneDropItemLotId", "vagrantItemEneDropItemLotId"),
    ];

    // Same name, same meaning: what the item weighs, sells for, stacks to, and when it can be used.
    internal static readonly string[] Shared =
    [
        "weight", "sellValue", "maxNum", "consumeHeroPoint", "overDexterity", "spEffectCategory", "opmeMenuType", "useLimitCategory",
        "enable_live", "enable_gray", "enable_white", "enable_black", "enable_multi", "disable_offline",
        "isEquip", "isConsume", "isAutoEquip", "isEstablishment", "isOnlyOne", "isDrop", "isDeposit", "isDisableHand",
        "isSuppleItem", "isFullSuppleItem", "isEnhance", "isFixItem", "disableUseAtColiseum", "canMultiUse", "isApplySpecialEffect",
        "refCategory",
    ];

    /// <summary>A DS3 goods row and what the port did with it.</summary>
    public sealed record Line(int Ds3Id, string Name, int ErId, string How, string Detail);

    public static void Run(ItemPortRun run) => Run(run, writeMod: true);

    /// <param name="writeMod">False for goods-plan: the modes table next to the mod is left alone.</param>
    public static void Run(ItemPortRun run, bool writeMod)
    {
        var ds3Goods = run.Ds3.Get("EquipParamGoods") ?? throw new InvalidDataException("DS3 has no EquipParamGoods");
        var erGoods = run.Er.Get("EquipParamGoods") ?? throw new InvalidDataException("Elden Ring has no EquipParamGoods");
        var spells = run.Ds3.Get("Magic")?.Rows.Select(r => r.ID).ToHashSet() ?? [];
        var ds3Names = ItemText.Load(run.Ds3Archives, "GoodsName");
        var erNames = ItemText.Load(run.ErArchives, "GoodsName");
        var text = new Text(ItemText.Load(run.Ds3Archives, "GoodsInfo"), ItemText.Load(run.Ds3Archives, "GoodsCaption"));
        var attacks = MakeAttacks(run);
        BulletPort? bullets = null;
        if (attacks is not null)
            try { bullets = attacks.Bullets = new BulletPort(run.Er, run.Ds3, run.SpEffects, attacks.PortBulletAttack); }
            catch (Exception e) when (e is InvalidDataException or FileNotFoundException) { Console.WriteLine($"goods: bullets off ({e.Message})"); }
        var refs = new Refs(run.SpEffects, attacks, bullets);
        var swaps = new List<(int Er, int Ds3, string Name)>();
        var lines = Port(ds3Goods, erGoods, spells, ds3Names.Count > 0 ? ds3Names : DropPort.RowNames(ds3Goods),
            erNames.Count > 0 ? erNames : DropPort.RowNames(erGoods), refs, run, text, swaps);
        if (writeMod)
            WriteModes(run.Ctx, swaps, run.Er.Get("ItemLotParam_map")?.AppliedParamdef, run.Er.Get("ShopLineupParam")?.AppliedParamdef);
        else
            Console.WriteLine($"goods: {swaps.Count} upgrade materials would swap with DS3's in the Upgrades setting");
        // The DS3 effects the items show (their SpEffects' looks, their thrown bullets) are converted with the
        // movesets' and bound once they exist.
        var walk = new Ds3EffectRefs(run.Ds3);
        foreach (var id in refs.Ds3SpEffects)
            walk.AddSpEffect(id);
        foreach (var id in refs.Ds3Bullets)
            walk.AddBullet(id);
        foreach (var id in refs.Ds3Attacks)
            walk.AddAttack(id);
        run.WantedEffects.UnionWith(walk.Fxr);
        if (bullets is not null)
            run.EffectsConverted.Add(bullets.Bind);
        Console.WriteLine($"goods: {walk.Fxr.Count()} DS3 effects wanted for the items' looks and bullets" + (bullets is null ? "" : $"; {bullets.Summary}"));
        WriteReport(run.Ctx, lines);
    }

    /// <summary>DS3's description and lore by goods ID.</summary>
    public sealed record Text(IReadOnlyDictionary<int, string> Info, IReadOnlyDictionary<int, string> Caption);

    /// <summary>Ports what a goods row names; each returns the Elden Ring ID or -1.</summary>
    public sealed class Refs(SpEffectPort? spEffects, AttackParamPort? attacks, BulletPort? bullets)
    {
        /// <summary>The DS3 rows the items named, for the effects they show.</summary>
        public HashSet<int> Ds3SpEffects { get; } = [];
        public HashSet<int> Ds3Bullets { get; } = [];
        public HashSet<int> Ds3Attacks { get; } = [];

        public int SpEffect(int ds3)
        {
            Ds3SpEffects.Add(ds3);
            return spEffects?.Port(ds3) ?? -1;
        }

        public int Attack(int ds3)
        {
            Ds3Attacks.Add(ds3);
            return attacks?.PortBulletAttack(ds3) is int id && id != ds3 ? id : -1;
        }

        public int Bullet(int ds3)
        {
            Ds3Bullets.Add(ds3);
            return bullets?.Port(ds3) ?? -1;
        }

        public int Behavior(int ds3) => attacks?.PortScriptRow(ds3) ?? -1;
    }

    private static AttackParamPort? MakeAttacks(ItemPortRun run)
    {
        try
        {
            return new AttackParamPort(run.Er, run.Ds3) { Effects = run.SpEffects, FullHitEffects = true };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"goods: attacks not portable ({e.GetType().Name}: {e.Message}); thrown items keep their template's");
            return null;
        }
    }

    /// <summary>The port proper, on params and names alone (offline checks call it with small params).</summary>
    public static List<Line> Port(PARAM ds3Goods, PARAM erGoods, IReadOnlySet<int> spells, IReadOnlyDictionary<int, string> ds3Names,
        IReadOnlyDictionary<int, string> erNames, Refs refs, ItemPortRun? run, Text? text, List<(int Er, int Ds3, string Name)>? swaps = null)
    {
        var lines = new List<Line>();
        var erByName = new Dictionary<string, int>();
        var erIds = erGoods.Rows.Select(r => r.ID).ToHashSet();
        foreach (var (id, name) in erNames.OrderBy(n => n.Key))
            if (id > 0 && erIds.Contains(id) && !name.StartsWith('[') && ItemText.Normalize(name) is { Length: > 0 } key)
                erByName.TryAdd(key, id);
        var equivalents = Equivalents.ToDictionary(e => ItemText.Normalize(e.Ds3), e => (Er: ItemText.Normalize(e.Er), e.Swappable));
        var templates = new Templates(erGoods);
        var icons = new Dictionary<int, int>();
        var (firstIcon, lastIcon) = ItemPorts.IconRanges["goods"];
        int nextIcon = firstIcon;
        var added = new List<PARAM.Row>();

        foreach (var source in ds3Goods.Rows.OrderBy(r => r.ID))
        {
            int ds3 = source.ID;
            var name = ds3Names.GetValueOrDefault(ds3, "");
            if (ds3 <= 0 || !RealName(name))
                continue;
            if (spells.Contains(ds3))
            {
                lines.Add(new Line(ds3, name, -1, "spell", "the spell port's"));
                continue;
            }
            var key = ItemText.Normalize(name);
            if (erByName.TryGetValue(key, out var same))
            {
                lines.Add(new Line(ds3, name, same, "Elden Ring item", "same name"));
                run?.Ported(DropPort.Kind.Goods, ds3, same, name);
                continue;
            }
            // Estus Flask+3 is the Estus Flask: DS3 numbers a flask's upgrades as rows of their own.
            var baseKey = BaseName(key);
            PARAM.Row? template = null;
            string why = "";
            int equivalentId = -1;
            if (equivalents.TryGetValue(baseKey, out var eq))
            {
                if (!erByName.TryGetValue(eq.Er, out equivalentId))
                {
                    lines.Add(new Line(ds3, name, -1, "FAIL", $"the Elden Ring equivalent \"{eq.Er}\" is not in its goods"));
                    continue;
                }
                lines.Add(new Line(ds3, name, equivalentId, "Elden Ring equivalent", erNames.GetValueOrDefault(equivalentId, eq.Er)));
                run?.Ported(DropPort.Kind.Goods, ds3, equivalentId, name);
                if (!eq.Swappable)
                    continue;
                // The DS3 row for the DS3 mode: an upgrade material like its equivalent, under DS3's name and icon.
                template = erGoods[equivalentId];
                why = "its Elden Ring equivalent, for the DS3 upgrades setting";
            }
            int erId = FirstNewId + ds3;
            if (erIds.Contains(erId))
            {
                lines.Add(new Line(ds3, name, -1, "FAIL", $"new ID {erId} is taken"));
                continue;
            }
            if (template is null)
                (template, why) = templates.For(source);
            var row = Copy(template!, erId, $"[DS3] {name}", erGoods.AppliedParamdef);
            var detail = new List<string> { $"template {template!.ID} ({why})" };
            if (equivalentId < 0)
            {
                CopyDs3(source, row);
                Refer(source, row, refs, detail);
            }
            else
            {
                // DS3's weight and stack; what it is used for stays the equivalent's (smithing).
                ParamDefaults.Copy(source, "weight", row, "weight");
                ParamDefaults.Copy(source, "maxNum", row, "maxNum");
                ParamDefaults.Copy(source, "sellValue", row, "sellValue");
                swaps?.Add((equivalentId, erId, name));
            }
            int ds3Icon = ParamDefaults.Int(source, "iconId");
            if (ds3Icon > 0)
            {
                if (!icons.TryGetValue(ds3Icon, out var icon) && nextIcon <= lastIcon)
                {
                    icons[ds3Icon] = icon = nextIcon++;
                    run?.Icons.Add(new IconPort.Entry(ds3Icon, icon));
                }
                if (icon > 0)
                    ParamDefaults.Set(row, "iconId", icon);
                else
                    detail.Add($"no icon ID left in {firstIcon}-{lastIcon}: Elden Ring's template icon");
            }
            added.Add(row);
            erIds.Add(erId);
            if (equivalentId < 0)
                run?.Ported(DropPort.Kind.Goods, ds3, erId, name);
            else
            {
                // Listed in the F1 menu, but not in ported-items: lots and shops name the Elden Ring equivalent.
                if (run is not null)
                {
                    if (!run.Names.TryGetValue(DropPort.Kind.Goods, out var listed))
                        run.Names[DropPort.Kind.Goods] = listed = [];
                    listed.TryAdd(erId, name);
                }
            }
            run?.AddText("GoodsName_dlc02", erId, name);
            run?.AddText("GoodsInfo_dlc02", erId, text?.Info.GetValueOrDefault(ds3));
            run?.AddText("GoodsCaption_dlc02", erId, text?.Caption.GetValueOrDefault(ds3));
            lines.Add(new Line(ds3, name, erId, equivalentId < 0 ? "new row" : "DS3 mode row", string.Join("; ", detail)));
        }
        erGoods.Rows.AddRange(added);
        erGoods.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        Console.WriteLine(Summary(lines));
        return lines;
    }

    /// <summary>
    /// Writes <see cref="ModesFile"/> (the upgrade materials' DS3 rows); the F1 menu reads it. The byte offsets of the
    /// item fields in a lot row and a shop row come from the regulation's own defs, so the DLL needs no field layout of
    /// its own: "layout" lines name the param's row type, the first ported row, and where the item IDs and their kinds
    /// sit (lots: eight IDs and eight categories, goods = 1; shops: one ID and its equipType, goods = 3).
    /// </summary>
    public static void WriteModes(PorterContext ctx, List<(int Er, int Ds3, string Name)> swaps, PARAMDEF? lotDef = null, PARAMDEF? shopDef = null)
    {
        var lines = new List<string>
        {
            "# mode\tElden Ring goods\tDS3 goods\tname (written by DarkSignPorter port-weapons; the F1 menu's settings swap these in the ported lots and shops)",
        };
        if (lotDef is not null)
            lines.Add(string.Join('\t', "layout", lotDef.ParamType, DropPort.FirstLot, 1, FieldOffset(lotDef, "lotItemId01"), FieldOffset(lotDef, "lotItemCategory01"), 8, 4));
        if (shopDef is not null)
            lines.Add(string.Join('\t', "layout", shopDef.ParamType, Maps.TalkPort.ShopBase, 3, FieldOffset(shopDef, "equipId"), FieldOffset(shopDef, "equipType"), 1, 1));
        // One DS3 row per Elden Ring item: DS3 IDs can share an equivalent (none do today), the first one wins.
        foreach (var g in swaps.GroupBy(s => s.Er).OrderBy(g => g.Key))
            lines.Add(string.Join('\t', "upgrades", g.Key, g.First().Ds3, Clean(g.First().Name)));
        File.WriteAllLines(ctx.ModPath(ModesFile), lines);
        Console.WriteLine($"goods: {lines.Count(l => l.StartsWith("upgrades"))} upgrade materials swap with DS3's in the F1 menu's Upgrades setting ({ModesFile})");
    }

    /// <summary>
    /// Byte offset of a field in a row of this def (-1 when it has none): fields in order, bit fields of one type
    /// packed into one value of that type as the game lays them out (SoulsFormats' row writer does the same).
    /// </summary>
    public static int FieldOffset(PARAMDEF def, string name)
    {
        int offset = 0, bitsUsed = 0, bitUnit = 0;
        PARAMDEF.DefType? bitType = null;
        foreach (var field in def.Fields)
        {
            bool bits = field.BitSize > 0 && ParamUtil.IsBitType(field.DisplayType);
            if (bits)
            {
                int size = ParamUtil.GetValueSize(field.DisplayType);
                if (bitType != field.DisplayType || bitsUsed + field.BitSize > size * 8)
                {
                    offset += bitUnit;
                    bitType = field.DisplayType;
                    bitUnit = size;
                    bitsUsed = 0;
                }
                if (field.InternalName == name)
                    return -1; // a bit field has no byte of its own
                bitsUsed += field.BitSize;
                continue;
            }
            offset += bitUnit;
            bitUnit = 0;
            bitType = null;
            bitsUsed = 0;
            if (field.InternalName == name)
                return offset;
            offset += ParamUtil.GetValueSize(field.DisplayType) * Math.Max(1, field.ArrayLength);
        }
        return -1;
    }

    public static string Summary(List<Line> lines) =>
        $"goods: {lines.Count(l => l.How == "new row")} DS3 goods ported as new rows, {lines.Count(l => l.How == "Elden Ring item")} are Elden Ring's item of the same name, " +
        $"{lines.Count(l => l.How == "Elden Ring equivalent")} its equivalent (Estus, titanite...; {lines.Count(l => l.How == "DS3 mode row")} with a DS3 row for the Upgrades setting), {lines.Count(l => l.How == "spell")} spells left to the spell port" +
        (lines.Count(l => l.How == "FAIL") is > 0 and var f ? $", {f} FAILED" : "") + $" (report: Work\\reports\\{ReportFile})";

    /// <summary>"estusflask3" -> "estusflask": DS3's flask upgrades are rows named "Estus Flask+3".</summary>
    internal static string BaseName(string key)
    {
        int end = key.Length;
        while (end > 0 && char.IsDigit(key[end - 1]))
            end--;
        return end > 0 && end < key.Length ? key[..end] : key;
    }

    private static bool RealName(string name) =>
        !string.IsNullOrWhiteSpace(name) && !name.Contains("%null%") && !name.StartsWith("[ERROR]", StringComparison.Ordinal)
        && !name.Equals("No Item", StringComparison.OrdinalIgnoreCase);

    private static PARAM.Row Copy(PARAM.Row template, int id, string name, PARAMDEF def)
    {
        var row = new PARAM.Row(id, name, def);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
        return row;
    }

    /// <summary>DS3's values on the new row, for every field both defs have with the same meaning.</summary>
    internal static void CopyDs3(PARAM.Row ds3, PARAM.Row er)
    {
        foreach (var field in Shared)
            ParamDefaults.Copy(ds3, Ds3Field(ds3, field), er, field);
        foreach (var (from, to) in Renamed)
            ParamDefaults.Copy(ds3, from, er, to);
        // DS3 "drop" items are the ones that can be thrown away: Elden Ring calls that isDiscard and keeps isDrop for
        // whether the item can be left for other players.
        ParamDefaults.Copy(ds3, "isDrop", er, "isDiscard");
        // The vagrant lots are DS3 ItemLotParam rows: Elden Ring numbers its lots otherwise.
        foreach (var field in new[] { "vagrantItemLotId", "vagrantBonusEneDropItemLotId", "vagrantItemEneDropItemLotId" })
            ParamDefaults.Set(er, field, 0);
        // An item whose ID a script or shop replaces (DS3's replaceItemId) would name a DS3 ID.
        ParamDefaults.Set(er, "replaceItemId", -1);
        ParamDefaults.Set(er, "appearanceReplaceItemId", -1);
        ParamDefaults.Set(er, "yesNoDialogMessageId", -1);
    }

    /// <summary>What the item does: DS3's SpEffect, bullet or attack (refCategory), and its behaviour row, ported.</summary>
    private static void Refer(PARAM.Row ds3, PARAM.Row er, Refs refs, List<string> detail)
    {
        int category = ParamDefaults.Int(ds3, "refCategory"), refId = ParamDefaults.Int(ds3, "refId1");
        if (refId > 0)
        {
            int ported = category switch
            {
                0 => refs.Attack(refId),
                1 => refs.Bullet(refId),
                2 => refs.SpEffect(refId),
                _ => -1,
            };
            string kind = category switch { 0 => "attack", 1 => "bullet", 2 => "SpEffect", _ => $"category {category}" };
            if (ported > 0)
            {
                ParamDefaults.Set(er, "refId_default", ported);
                ParamDefaults.Set(er, "refId_1", ported);
                detail.Add($"{kind} {refId} -> {ported}");
            }
            else
            {
                // Better nothing than an unrelated Elden Ring effect of the same number.
                ParamDefaults.Set(er, "refId_default", -1);
                ParamDefaults.Set(er, "refId_1", -1);
                detail.Add($"{kind} {refId} not ported: the item does nothing when used");
            }
        }
        else
        {
            ParamDefaults.Set(er, "refId_default", -1);
            ParamDefaults.Set(er, "refId_1", -1);
        }
        int behavior = ParamDefaults.Int(ds3, "behaviorId");
        if (behavior > 0)
        {
            int ported = refs.Behavior(behavior);
            ParamDefaults.Set(er, "behaviorId", ported > 0 ? ported : 0);
            detail.Add(ported > 0 ? $"behaviour {behavior} -> {ported}" : $"behaviour {behavior} not ported");
        }
        else
            ParamDefaults.Set(er, "behaviorId", 0);
    }

    /// <summary>
    /// The Elden Ring goods row a DS3 item is built on: one used the same way, so the game plays the same kind of use
    /// animation and treats it as the same kind of item. In order: the same goods type, use animation and reference
    /// category; the same use animation and reference category; the same goods type; the most common row.
    /// </summary>
    public sealed class Templates(PARAM er)
    {
        private readonly List<PARAM.Row> _rows = er.Rows.Where(r => r.ID > 0 && ParamDefaults.Int(r, "iconId") > 0).ToList();
        private readonly Dictionary<(int, int, int, int), (PARAM.Row, string)> _cache = [];

        public (PARAM.Row Row, string Why) For(PARAM.Row ds3)
        {
            int type = ParamDefaults.Int(ds3, "goodsType"), anim = ParamDefaults.Int(ds3, "goodsUseAnim"),
                category = ParamDefaults.Int(ds3, "refCategory"), consume = ParamDefaults.Int(ds3, "isConsume");
            var key = (type, anim, category, consume);
            if (_cache.TryGetValue(key, out var done))
                return done;
            var pool = _rows.Count > 0 ? _rows : er.Rows;
            (PARAM.Row, string) Pick(IEnumerable<PARAM.Row> rows, string why) => (rows.OrderBy(r => r.ID).First(), why);
            bool Anim(PARAM.Row r) => ParamDefaults.Int(r, "goodsUseAnim") == anim && ParamDefaults.Int(r, "refCategory") == category;
            bool Type(PARAM.Row r) => ParamDefaults.Int(r, "goodsType") == type && ParamDefaults.Int(r, "isConsume") == consume;
            var result =
                pool.Any(r => Type(r) && Anim(r)) ? Pick(pool.Where(r => Type(r) && Anim(r)), "same type, use animation and reference") :
                pool.Any(Anim) ? Pick(pool.Where(Anim), "same use animation and reference") :
                pool.Any(Type) ? Pick(pool.Where(Type), "same type") :
                Pick(pool, "first goods row");
            return _cache[key] = result;
        }
    }

    // Paramdex's DS3 def capitalises some names Elden Ring's doesn't.
    private static string Ds3Field(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Def.InternalName ?? name;

    private static void WriteReport(PorterContext ctx, List<Line> lines)
    {
        var report = new List<string>
        {
            "# " + Summary(lines),
            "DS3 goods\tname\tElden Ring goods\thow\tdetail",
        };
        report.AddRange(lines.Select(l => string.Join('\t', l.Ds3Id, Clean(l.Name), l.ErId, l.How, Clean(l.Detail))));
        File.WriteAllLines(ctx.WorkPath("reports", ReportFile), report);
    }

    // ---- goods-plan and self-test ----

    /// <summary>
    /// goods-plan: the goods port on the game files with nothing written to the mod (Work\reports\goods-port.tsv only),
    /// to check templates, equivalents and use effects on the real params.
    /// </summary>
    public static int Plan(PorterContext ctx)
    {
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var erStore = ctx.LoadParams(PorterGame.EldenRing);
        var ds3Store = ctx.LoadParams(PorterGame.DarkSouls3);
        SpEffectPort? sp = null;
        try { sp = new SpEffectPort(erStore, ds3Store); } catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"goods-plan: SpEffects off ({e.Message})"); }
        var run = new ItemPortRun { Ctx = ctx, Er = erStore, Ds3 = ds3Store, ErArchives = er, Ds3Archives = ds3, SpEffects = sp };
        Run(run, writeMod: false);
        Console.WriteLine($"goods-plan: {run.Icons.Count} icons, {run.Text.Sum(t => t.Value.Count)} text entries, {run.WantedEffects.Count} effects wanted");
        Console.WriteLine($"report: {ctx.WorkPath("reports", ReportFile)}");
        return 0;
    }

    /// <summary>Offline checks on small params built in memory (part of effects-selftest).</summary>
    public static void SelfTest(Action<bool, string> check)
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, U8 = PARAMDEF.DefType.u8, S8 = PARAMDEF.DefType.s8, F32 = PARAMDEF.DefType.f32,
            S16 = PARAMDEF.DefType.s16, U16 = PARAMDEF.DefType.u16;
        static PARAM Param(params (string Name, PARAMDEF.DefType Type)[] fields)
        {
            var def = new PARAMDEF();
            foreach (var (name, type) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, type, name));
            var param = new PARAM { Rows = [] };
            param.ApplyParamdef(def);
            return param;
        }
        static PARAM.Row Add(PARAM param, int id, params (string Field, object Value)[] values)
        {
            var row = new PARAM.Row(id, "", param.AppliedParamdef);
            foreach (var (field, value) in values)
                row[field].Value = Convert.ChangeType(value, row[field].Value.GetType());
            param.Rows.Add(row);
            return row;
        }
        var ds3 = Param(("refId1", S32), ("behaviorId", S32), ("weight", F32), ("sellValue", S32), ("iconId", S16), ("maxNum", S16), ("maxRepNum", S16),
            ("goodsType", U8), ("refCategory", U8), ("goodsUseAnim", S8), ("isConsume", U8), ("isDrop", U8), ("fpConsume", S16), ("replaceItemId", S32));
        var er = Param(("refId_default", S32), ("refId_1", S32), ("behaviorId", S32), ("weight", F32), ("sellValue", S32), ("iconId", U16), ("maxNum", S16),
            ("maxRepositoryNum", S16), ("goodsType", U8), ("refCategory", U8), ("goodsUseAnim", U8), ("isConsume", U8), ("isDiscard", U8), ("isDrop", U8),
            ("consumeMP", S16), ("replaceItemId", S32), ("sortId", S32));
        // Elden Ring: a key item, a drunk consumable (SpEffect, anim 0), a thrown one (bullet, anim 7), the flask and stones.
        Add(er, 8000, ("goodsType", 1), ("isConsume", 0), ("iconId", 100), ("refId_default", -1), ("goodsUseAnim", 254), ("sortId", 5));
        Add(er, 1000, ("goodsType", 0), ("isConsume", 1), ("iconId", 101), ("refCategory", 2), ("refId_default", 1234), ("goodsUseAnim", 0), ("sortId", 6));
        Add(er, 1700, ("goodsType", 0), ("isConsume", 1), ("iconId", 102), ("refCategory", 1), ("refId_default", 555), ("goodsUseAnim", 7), ("behaviorId", 99));
        Add(er, 10100, ("iconId", 103));
        Add(er, 10104, ("iconId", 104));
        var erNames = new Dictionary<int, string> { [8000] = "Rold Medallion", [1000] = "Flask of Crimson Tears", [1700] = "Throwing Dagger",
            [10100] = "Smithing Stone [2]", [10104] = "Smithing Stone [4]", [2000] = "Green Blossom" };
        Add(er, 2000, ("iconId", 105));
        // DS3: a key, a heal (SpEffect 3000), a throwing knife (bullet 4000, behaviour 500), Estus+2, a shard, a spell, Green Blossom, an empty row.
        Add(ds3, 2000, ("goodsType", 1), ("isConsume", 0), ("iconId", 2001), ("weight", 0.5), ("maxNum", 1), ("goodsUseAnim", -1), ("refId1", -1));
        Add(ds3, 240, ("goodsType", 0), ("isConsume", 1), ("iconId", 2240), ("refCategory", 2), ("refId1", 3000), ("goodsUseAnim", 0), ("maxNum", 99),
            ("maxRepNum", 600), ("sellValue", 50), ("isDrop", 1), ("replaceItemId", 241));
        Add(ds3, 290, ("goodsType", 0), ("isConsume", 1), ("iconId", 2290), ("refCategory", 1), ("refId1", 4000), ("behaviorId", 500), ("goodsUseAnim", 7));
        Add(ds3, 202, ("iconId", 2202));
        Add(ds3, 1000, ("iconId", 2240));
        Add(ds3, 1300000, ("iconId", 9));
        Add(ds3, 260, ("iconId", 2260));
        Add(ds3, 999, ("iconId", 1));
        var ds3Names = new Dictionary<int, string> { [2000] = "Small Lothric Banner", [240] = "Ember", [290] = "Throwing Knife", [202] = "Estus Flask+2",
            [1000] = "Titanite Shard", [1300000] = "Soul Arrow", [260] = "Green Blossom", [999] = "%null%" };
        var refs = new Refs(null, null, null);
        var swaps = new List<(int Er, int Ds3, string Name)>();
        var lines = Port(ds3, er, new HashSet<int> { 1300000 }, ds3Names, erNames, refs, null, null, swaps);
        var byId = lines.Where(l => l.How != "DS3 mode row").ToDictionary(l => l.Ds3Id);
        PARAM.Row? key = er[FirstNewId + 2000], ember = er[FirstNewId + 240], knife = er[FirstNewId + 290];
        check(lines.Count(l => l.How != "DS3 mode row") == 7 && !lines.Any(l => l.Ds3Id == 999), "goods: every named DS3 row has a line, the unnamed one none");
        var shardRow = er[FirstNewId + 1000];
        check(swaps.Count == 1 && swaps[0] == (10100, FirstNewId + 1000, "Titanite Shard") && shardRow is not null && ParamDefaults.Int(shardRow, "iconId") > 0
            && er[FirstNewId + 202] is null, "goods: a titanite shard also gets a DS3 row built on its smithing stone, swapped in by the Upgrades setting; Estus gets none");
        check(byId[1300000].How == "spell" && er[FirstNewId + 1300000] is null, "goods: a DS3 goods row a Magic row shares is left to the spell port");
        check(byId[260].How == "Elden Ring item" && byId[260].ErId == 2000 && er[FirstNewId + 260] is null, "goods: an item Elden Ring has by name is that item, no new row");
        check(byId[202].How == "Elden Ring equivalent" && byId[202].ErId == 1000 && byId[1000].ErId == 10100,
            "goods: Estus Flask+2 is the Flask of Crimson Tears, a Titanite Shard a Smithing Stone [2]");
        check(key is not null && ParamDefaults.Int(key, "goodsType") == 1 && byId[2000].Detail.Contains("template 8000") && ParamDefaults.Int(key, "maxNum") == 1
            && Math.Abs(Convert.ToSingle(key["weight"].Value) - 0.5f) < 1e-6 && ParamDefaults.Int(key, "refId_default") == -1 && ParamDefaults.Int(key, "sortId") == 5,
            "goods: a key item is built on Elden Ring's key item with DS3's weight and stack, nothing to use");
        check(ember is not null && byId[240].Detail.Contains("template 1000") && ParamDefaults.Int(ember, "maxRepositoryNum") == 600 && ParamDefaults.Int(ember, "sellValue") == 50
            && ParamDefaults.Int(ember, "isDiscard") == 1 && ParamDefaults.Int(ember, "replaceItemId") == -1,
            "goods: a drunk consumable is built on Elden Ring's, with DS3's storage count, price and discard switch; DS3's replace ID cleared");
        check(ember is not null && ParamDefaults.Int(ember, "refId_default") == -1 && byId[240].Detail.Contains("SpEffect 3000 not ported")
            && refs.Ds3SpEffects.Contains(3000), "goods: a use effect that can't be ported names nothing rather than an Elden Ring effect of the same number");
        check(knife is not null && byId[290].Detail.Contains("template 1700") && ParamDefaults.Int(knife, "behaviorId") == 0 && refs.Ds3Bullets.Contains(4000),
            "goods: a thrown item is built on Elden Ring's thrown item; its DS3 bullet is followed for its looks");
        var (first, _) = ItemPorts.IconRanges["goods"];
        check(ember is not null && key is not null && knife is not null && ParamDefaults.Int(ember, "iconId") == first && ParamDefaults.Int(knife, "iconId") == first + 1
            && ParamDefaults.Int(key, "iconId") == first + 2, "goods: each DS3 icon gets one icon ID in the goods range, in DS3 ID order");
        var lotDef = Param(("lotItemId01", S32), ("lotItemId02", S32), ("lotItemCategory01", S32)).AppliedParamdef;
        var shopDef = new PARAMDEF();
        foreach (var (n, t, bits) in new[] { ("equipId", S32, -1), ("value", S32, -1), ("mtrlId", S32, -1), ("eventFlag_forStock", PARAMDEF.DefType.u32, -1),
                     ("eventFlag_forRelease", PARAMDEF.DefType.u32, -1), ("sellQuantity", S16, -1), ("pad3", PARAMDEF.DefType.dummy8, -1), ("equipType", U8, -1),
                     ("flagA", U8, 1), ("flagB", U8, 3), ("costType", U8, -1) })
            shopDef.Fields.Add(new PARAMDEF.Field(shopDef, t, n) { BitSize = bits });
        check(FieldOffset(lotDef, "lotItemCategory01") == 8 && FieldOffset(shopDef, "equipType") == 0x17 && FieldOffset(shopDef, "costType") == 0x19
            && FieldOffset(shopDef, "flagA") == -1 && FieldOffset(lotDef, "nothing") == -1,
            "goods: item field byte offsets for the F1 menu's swap come from the def (Elden Ring's shop equipType at 0x17), bit fields packed");
        check(er.Rows.Select(r => r.ID).SequenceEqual(er.Rows.Select(r => r.ID).Order()) && BaseName("estusflask10") == "estusflask" && BaseName("ember") == "ember",
            "goods: rows sorted; upgrade numbers come off a name");
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
}
