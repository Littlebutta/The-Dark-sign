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
    /// <summary>
    /// New goods rows are 4,000,000 + the DS3 ID (DS3's non-spell goods stop at 9035, the ones only its people carry at 100,021): above Elden Ring's own goods
    /// (to 2,220,010) and the spells' 3,000,000 + Magic ID / 1000, below the ID goods can still be held at
    /// (<see cref="ItemPorts.InlineHandleIdLimit"/>; 90,000,000 + DS3 ID through 1.0.851 was past it).
    /// </summary>
    public const int FirstNewId = 4_000_000;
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
    /// Upgrade materials (Swappable) get a DS3 row of their own, built on their Elden Ring equivalent, and the ported
    /// lots and shops give that DS3 row (DS3 upgrades are the default, Devin 2026-11-29). The player can switch to
    /// Elden Ring's stones in game with the "Smithing Choice" item (<see cref="UpgradeChoice"/>): while Elden Ring's
    /// are chosen, a common event turns each DS3 titanite picked up into its equivalent. Estus and its shards stay
    /// Elden Ring's in both: Elden Ring refills and upgrades only its own flasks.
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

    // DS3 field -> Elden Ring field, same meaning (Paramdex DS3 EQUIP_PARAM_GOODS_ST vs Elden Ring EquipParamGoods).
    // Fields of the same name are found by name; these are the renamed ones.
    private static readonly (string Ds3, string Er)[] Renamed =
    [
        ("refId1", "refId_default"), ("maxRepNum", "maxRepositoryNum"), ("fpConsume", "consumeMP"),
        ("disableMutliDropShare", "disableMultiDropShare"), ("disableUseAtOutofColiseum", "disableUseAtOutOfColiseum"),
        ("VagrantItemLotId", "vagrantItemLotId"), ("VagrantBonusEneDropItemLotId", "vagrantBonusEneDropItemLotId"),
        ("vagrantItemeneDropItemLotId", "vagrantItemEneDropItemLotId"),
        // Which flask it is: 0 none, 1 health, 2 FP in both games (an item built on a flask's row must not count as one).
        ("SuppleItemType", "suppleType"),
    ];

    // Same name, same meaning: what the item weighs, sells for, stacks to, and when it can be used. The rest of its use
    // is GoodsUse's: "canMultiUse" and "isDrop" mean other things in Paramdex's DS3 than in its Elden Ring.
    internal static readonly string[] Shared =
    [
        "weight", "sellValue", "maxNum", "consumeHeroPoint", "overDexterity", "spEffectCategory", "useLimitCategory",
        "enable_live", "enable_gray", "enable_white", "enable_black", "enable_multi", "disable_offline",
        "isEquip", "isConsume", "isAutoEquip", "isEstablishment", "isOnlyOne", "isDeposit", "isDisableHand",
        "isSuppleItem", "isFullSuppleItem", "isEnhance", "isFixItem", "disableUseAtColiseum", "isApplySpecialEffect",
        "refCategory",
    ];

    /// <summary>
    /// The goods DS3's people carry (CharaInitParam item_01-10). A nameless one among them is an item only they use,
    /// which the player never sees: the blue flask of every person who fights (100000, 30% of their FP, never empty).
    /// </summary>
    public static HashSet<int> CarriedByPeople(PARAM? charaInit) =>
        charaInit is null ? [] : charaInit.Rows.SelectMany(r => Enumerable.Range(0, Maps.PeopleArmour.ItemSlots)
            .Select(i => ParamDefaults.Int(r, Ds3Field(r, Maps.PeopleArmour.ItemField(i))))).Where(id => id > 0).ToHashSet();

    /// <summary>A DS3 goods row and what the port did with it.</summary>
    public sealed record Line(int Ds3Id, string Name, int ErId, string How, string Detail);

    public static void Run(ItemPortRun run) => Run(run, writeMod: true);

    /// <param name="writeMod">False for goods-plan: the upgrade pairs port-maps reads are left alone.</param>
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
        var refs = new Refs(run.SpEffects, attacks, bullets)
        {
            Use = new GoodsUse.Bound(run.Ds3.Get("EquipParamWeapon"), run.Er.Get("EquipParamWeapon"),
                new ScalingStats(run.Ds3.Get("AttackElementCorrectParam"), run.Er.Get("AttackElementCorrectParam")),
                new WeaponCurves(run.Ds3.Get("CalcCorrectGraph"), run.Er.Get("CalcCorrectGraph"))),
        };
        var swaps = new List<(int Er, int Ds3, string Name)>();
        var lines = Port(ds3Goods, erGoods, spells, ds3Names.Count > 0 ? ds3Names : DropPort.RowNames(ds3Goods),
            erNames.Count > 0 ? erNames : DropPort.RowNames(erGoods), refs, run, text, swaps, CarriedByPeople(run.Ds3.Get("CharaInitParam")));
        try
        {
            Console.WriteLine(UpgradeChoice.AddItems(run, erGoods, erNames.Count > 0 ? erNames : DropPort.RowNames(erGoods), swaps));
            if (writeMod)
                UpgradeChoice.WritePairs(run.Ctx, swaps);
        }
        catch (Exception e) when (e is InvalidDataException or KeyNotFoundException)
        {
            Console.WriteLine($"goods: no Smithing Choice item ({e.Message}); DS3 titanite only");
        }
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
        var used = refs.Use.Wanted.ToList();
        run.WantedEffects.UnionWith(used);
        run.EffectsConverted.Add(converted =>
            Console.WriteLine($"goods: {used.Count} DS3 effects of items in use (hand, item, body)" +
                              (refs.Use.Bind(converted.Map) is > 0 and var missing ? $"; {missing} places without one (not converted)" : "")));
        Console.WriteLine($"goods: {refs.Use.Weapons} DS3 rows of what stats give a thrown item");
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
        /// <summary>The effects of the items' use, and the hidden weapons they are thrown with.</summary>
        public GoodsUse.Bound Use { get; init; } = new(null, null, null);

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
            return new AttackParamPort(run.Er, run.Ds3) { Effects = run.SpEffects };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"goods: attacks not portable ({e.GetType().Name}: {e.Message}); thrown items keep their template's");
            return null;
        }
    }

    /// <summary>The port proper, on params and names alone (offline checks call it with small params).</summary>
    /// <param name="carried">The goods DS3's people carry (<see cref="CarriedByPeople"/>): the nameless ones get a row too, without text or icon, and stay out of the player's lists.</param>
    public static List<Line> Port(PARAM ds3Goods, PARAM erGoods, IReadOnlySet<int> spells, IReadOnlyDictionary<int, string> ds3Names,
        IReadOnlyDictionary<int, string> erNames, Refs refs, ItemPortRun? run, Text? text, List<(int Er, int Ds3, string Name)>? swaps = null,
        IReadOnlySet<int>? carried = null)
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
        var ds3Sort = new Dictionary<int, (int Sort, int Ds3)>();
        var handEffects = erGoods.Rows.Select(r => ParamDefaults.Int(r, "sfxVariationId")).ToHashSet();

        foreach (var source in ds3Goods.Rows.OrderBy(r => r.ID))
        {
            int ds3 = source.ID;
            var name = ds3Names.GetValueOrDefault(ds3, "");
            if (ds3 > 0 && !RealName(name) && !spells.Contains(ds3) && carried?.Contains(ds3) == true && !Maps.PeopleArmour.Flasks.ContainsKey(ds3)
                && ItemPorts.Holdable(FirstNewId + ds3) && erIds.Add(FirstNewId + ds3))
            {
                var (like, reason) = templates.For(source);
                var own = Copy(like, FirstNewId + ds3, "[DS3] an item of DS3's people", erGoods.AppliedParamdef);
                var what = new List<string> { $"only DS3's people carry it; template {like.ID} ({reason})" };
                CopyDs3(source, own, handEffects);
                Refer(source, own, refs, what);
                added.Add(own);
                ds3Sort[own.ID] = (ParamDefaults.Int(source, "sortId"), ds3);
                lines.Add(new Line(ds3, "", own.ID, "people's row", string.Join("; ", what)));
                continue;
            }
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
                if (!eq.Swappable)
                {
                    LeaveAsDs3(source, erGoods[equivalentId]);
                    ForbidAsDs3(source, erGoods);
                    run?.Ported(DropPort.Kind.Goods, ds3, equivalentId, name);
                    continue;
                }
                // The DS3 row the lots and shops give: an upgrade material like its equivalent, under DS3's name and icon.
                template = erGoods[equivalentId];
                why = "its Elden Ring equivalent (the Smithing Choice item turns one into the other)";
            }
            int erId = FirstNewId + ds3;
            if (!ItemPorts.Holdable(erId))
            {
                lines.Add(new Line(ds3, name, -1, "FAIL", $"new ID {erId} is past the ID goods can be held at ({ItemPorts.InlineHandleIdLimit})"));
                continue;
            }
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
                CopyDs3(source, row, handEffects);
                Refer(source, row, refs, detail);
            }
            else
            {
                // DS3's weight and stack; what it is used for stays the equivalent's (smithing).
                ParamDefaults.Copy(source, "weight", row, "weight");
                ParamDefaults.Copy(source, "maxNum", row, "maxNum");
                ParamDefaults.Copy(source, "sellValue", row, "sellValue");
                LeaveAsDs3(source, row);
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
            ds3Sort[erId] = (ParamDefaults.Int(source, "sortId"), ds3);
            erIds.Add(erId);
            run?.Ported(DropPort.Kind.Goods, ds3, erId, name);
            run?.AddText("GoodsName_dlc02", erId, name);
            run?.AddText("GoodsInfo_dlc02", erId, text?.Info.GetValueOrDefault(ds3));
            run?.AddText("GoodsCaption_dlc02", erId, text?.Caption.GetValueOrDefault(ds3));
            lines.Add(new Line(ds3, name, erId, equivalentId < 0 ? "new row" : "DS3 upgrade row", string.Join("; ", detail)));
        }
        int sorted = SortApart(erGoods.Rows, added, ds3Sort);
        erGoods.Rows.AddRange(added);
        erGoods.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        Console.WriteLine(Summary(lines));
        Console.WriteLine($"goods: {sorted} ported goods given a sortId of their own next to their template's (DS3 gives every item its own; " +
                          "sharing the template's left 67 DS3 key items on Shabriri Grape's 204030)");
        return lines;
    }

    /// <summary>
    /// Gives every ported row a sortId no other goods row has, the first free one at or after its template's, in DS3's sort order.
    /// DS3 gives each item its own sortId (Cinders of a Lord 19010, 21010...); copying the template's put 67 DS3 key items on
    /// Shabriri Grape's 204030, and with maxNum 1 the second Cinders of a Lord picked up was refused as one too many
    /// (Devin, 1.0.931; the shared sortId is the only field the four cinders share that no two vanilla goods do).
    /// Kept below RingPort.MaxSortId: rows sorted past Elden Ring's placeholders are never listed.
    /// </summary>
    internal static int SortApart(IEnumerable<PARAM.Row> existing, List<PARAM.Row> added, IReadOnlyDictionary<int, (int Sort, int Ds3)> ds3Sort)
    {
        var taken = existing.Select(r => ParamDefaults.Int(r, "sortId")).Where(v => v >= 0).ToHashSet();
        int moved = 0;
        foreach (var row in added.OrderBy(r => ds3Sort.TryGetValue(r.ID, out var d) ? d.Sort : int.MaxValue).ThenBy(r => r.ID))
        {
            int start = ParamDefaults.Int(row, "sortId");
            if (start < 0)
                continue;
            int sort = start;
            while (taken.Contains(sort) && sort < RingPort.MaxSortId - 1)
                sort++;
            taken.Add(sort);
            if (sort != start)
            {
                ParamDefaults.Set(row, "sortId", sort);
                moved++;
            }
        }
        return moved;
    }

    public static string Summary(List<Line> lines) =>
        $"goods: {lines.Count(l => l.How == "new row")} DS3 goods ported as new rows, {lines.Count(l => l.How == "Elden Ring item")} are Elden Ring's item of the same name, " +
        $"{lines.Count(l => l.How == "Elden Ring equivalent")} its equivalent (Estus, titanite...; {lines.Count(l => l.How == "DS3 upgrade row")} titanite as DS3 rows the lots and shops give), {lines.Count(l => l.How == "spell")} spells left to the spell port" +
        (lines.Count(l => l.How == "people's row") is > 0 and var p ? $", {p} only DS3's people carry" : "") +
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

    /// <summary>
    /// An Elden Ring item that stands for a DS3 one can be left on the ground when DS3's can: Firelink's crow takes an
    /// Undead Bone Shard (<see cref="Maps.CrowTrades"/>), and Elden Ring's Sacred Tear has no "leave" in the menu.
    /// </summary>
    internal static void LeaveAsDs3(PARAM.Row ds3, PARAM.Row? er)
    {
        if (er is not null && GoodsUse.CanBeLeft(ds3))
            ParamDefaults.Set(er, "isDrop", 1);
    }

    /// <summary>
    /// Elden Ring's flasks of health are refused in the state that refuses DS3's (222, "Item Ban", which DS3's effect
    /// 9120 puts on the player; no effect of Elden Ring's has it).
    /// </summary>
    internal static void ForbidAsDs3(PARAM.Row ds3, PARAM erGoods)
    {
        int state = ParamDefaults.Int(ds3, "useLimitCategory2"), flask = ParamDefaults.Int(ds3, "SuppleItemType");
        if (state > 0 && flask > 0)
            foreach (var row in erGoods.Rows)
                if (ParamDefaults.Int(row, "suppleType") == flask && ParamDefaults.Int(row, "useLimitSpEffectType") == 0)
                    ParamDefaults.Set(row, "useLimitSpEffectType", state);
    }

    /// <summary>DS3's values on the new row, for every field both defs have with the same meaning.</summary>
    /// <param name="handEffects">See <see cref="GoodsUse.Copy"/>.</param>
    internal static void CopyDs3(PARAM.Row ds3, PARAM.Row er, IReadOnlySet<int> handEffects)
    {
        foreach (var field in Shared)
            ParamDefaults.Copy(ds3, Ds3Field(ds3, field), er, field);
        foreach (var (from, to) in Renamed)
            ParamDefaults.Copy(ds3, from, er, to);
        // DS3's "isDrop" is Elden Ring's isDiscard: the item can be thrown away.
        ParamDefaults.Copy(ds3, "isDrop", er, "isDiscard");
        GoodsUse.Copy(ds3, er, handEffects);
        // The vagrant lots are DS3 ItemLotParam rows: Elden Ring numbers its lots otherwise.
        foreach (var field in new[] { "vagrantItemLotId", "vagrantBonusEneDropItemLotId", "vagrantItemEneDropItemLotId" })
            ParamDefaults.Set(er, field, 0);
        // An item whose ID a script or shop replaces (DS3's replaceItemId) would name a DS3 ID.
        ParamDefaults.Set(er, "replaceItemId", -1);
        ParamDefaults.Set(er, "appearanceReplaceItemId", -1);
    }

    /// <summary>
    /// What the item does: DS3's SpEffect, bullet or attack (refCategory), and its behaviour row, ported. The second one
    /// is what it does to the left-hand weapon held in both hands, in both games: the resins have it, all others none.
    /// </summary>
    private static void Refer(PARAM.Row ds3, PARAM.Row er, Refs refs, List<string> detail)
    {
        int category = ParamDefaults.Int(ds3, "refCategory");
        string kind = category switch { 0 => "attack", 1 => "bullet", 2 => "SpEffect", _ => $"category {category}" };
        foreach (var (from, to) in new[] { ("refId1", "refId_default"), ("refId2", "refId_1") })
        {
            int refId = ParamDefaults.Int(ds3, from);
            int ported = refId <= 0 ? -1 : category switch
            {
                0 => refs.Attack(refId),
                1 => refs.Bullet(refId),
                2 => refs.SpEffect(refId),
                _ => -1,
            };
            // Better nothing than an unrelated Elden Ring effect of the same number.
            ParamDefaults.Set(er, to, ported > 0 ? ported : -1);
            if (refId > 0)
                detail.Add(ported > 0 ? $"{kind} {refId} -> {ported}" : $"{kind} {refId} not ported: the item does nothing when used");
        }
        refs.Use.Add(ds3, er);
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
    /// category; the same use animation and reference category; the same goods type and use animation; the same use
    /// animation; the same goods type; the first row. The use animation is the one the item will have (GoodsUse.Move).
    /// </summary>
    public sealed class Templates(PARAM er)
    {
        private readonly List<PARAM.Row> _rows = er.Rows.Where(r => r.ID > 0 && ParamDefaults.Int(r, "iconId") > 0).ToList();
        private readonly Dictionary<(int, int, int, int), (PARAM.Row, string)> _cache = [];

        public (PARAM.Row Row, string Why) For(PARAM.Row ds3)
        {
            int type = GoodsUse.Kind(ParamDefaults.Int(ds3, "goodsType")), anim = GoodsUse.Move(ParamDefaults.Int(ds3, "goodsUseAnim")),
                category = ParamDefaults.Int(ds3, "refCategory"), consume = ParamDefaults.Int(ds3, "isConsume");
            var key = (type, anim, category, consume);
            if (_cache.TryGetValue(key, out var done))
                return done;
            var pool = _rows.Count > 0 ? _rows : er.Rows;
            (PARAM.Row, string) Pick(IEnumerable<PARAM.Row> rows, string why) => (rows.OrderBy(r => r.ID).First(), why);
            bool Move(PARAM.Row r) => ParamDefaults.Int(r, "goodsUseAnim") == anim;
            bool Anim(PARAM.Row r) => Move(r) && ParamDefaults.Int(r, "refCategory") == category;
            bool Type(PARAM.Row r) => ParamDefaults.Int(r, "goodsType") == type && ParamDefaults.Int(r, "isConsume") == consume;
            var result =
                pool.Any(r => Type(r) && Anim(r)) ? Pick(pool.Where(r => Type(r) && Anim(r)), "same type, use animation and reference") :
                pool.Any(Anim) ? Pick(pool.Where(Anim), "same use animation and reference") :
                pool.Any(r => Type(r) && Move(r)) ? Pick(pool.Where(r => Type(r) && Move(r)), "same type and use animation") :
                pool.Any(Move) ? Pick(pool.Where(Move), "same use animation") :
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
        // The ported weapons' DS3 titanite paths (WeaponUpgrades) on in-memory copies of the weapon rows.
        try
        {
            var plans = Commands.WeaponsPlan(ctx, ds3Store, erStore, ds3, er);
            var ds3Weapons = ds3Store.Get("EquipParamWeapon")!;
            var erWeapons = erStore.Get("EquipParamWeapon")!;
            WeaponPort.Apply(plans, ds3Weapons, erWeapons);
            var goods = new Dictionary<int, int>();
            foreach (var g in run.PortedItems.Where(g => g.Kind == DropPort.Kind.Goods))
                goods.TryAdd(g.Ds3, g.Er);
            Console.WriteLine(WeaponUpgrades.Apply(plans, ds3Weapons, erWeapons, ds3Store, erStore, goods));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"goods-plan: weapon upgrades not checked ({e.GetType().Name}: {e.Message})");
        }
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
            ("goodsType", U8), ("refCategory", U8), ("goodsUseAnim", S8), ("isConsume", U8), ("isDrop", U8), ("drop [ON_OFF]", U8), ("fpConsume", S16), ("replaceItemId", S32), ("SuppleItemType", U8));
        var er = Param(("refId_default", S32), ("refId_1", S32), ("behaviorId", S32), ("weight", F32), ("sellValue", S32), ("iconId", U16), ("maxNum", S16),
            ("maxRepositoryNum", S16), ("goodsType", U8), ("refCategory", U8), ("goodsUseAnim", U8), ("isConsume", U8), ("isDiscard", U8), ("isDrop", U8),
            ("consumeMP", S16), ("replaceItemId", S32), ("sortId", S32), ("suppleType", U8));
        // Elden Ring: a key item, a drunk consumable (SpEffect, anim 0), a thrown one (bullet, anim 7), the flask and stones.
        Add(er, 8000, ("goodsType", 1), ("isConsume", 0), ("iconId", 100), ("refId_default", -1), ("goodsUseAnim", 254), ("sortId", 5));
        Add(er, 1000, ("goodsType", 0), ("isConsume", 1), ("iconId", 101), ("refCategory", 2), ("refId_default", 1234), ("goodsUseAnim", 0), ("sortId", 6), ("suppleType", 1));
        Add(er, 1700, ("goodsType", 0), ("isConsume", 1), ("iconId", 102), ("refCategory", 1), ("refId_default", 555), ("goodsUseAnim", 7), ("behaviorId", 99));
        Add(er, 10100, ("iconId", 103));
        Add(er, 10104, ("iconId", 104));
        var erNames = new Dictionary<int, string> { [8000] = "Rold Medallion", [1000] = "Flask of Crimson Tears", [1700] = "Throwing Dagger",
            [10100] = "Smithing Stone [2]", [10104] = "Smithing Stone [4]", [2000] = "Green Blossom",
            [10020] = "Sacred Tear" };
        Add(er, 10020, ("iconId", 106));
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
        Add(ds3, 2143, ("isDrop", 1), ("drop [ON_OFF]", 1));
        // Nameless goods: the blue flask DS3's people carry (built on Elden Ring's row with the same use), their Estus
        // (PeopleArmour.Flasks), and one nobody carries.
        Add(ds3, 100000, ("goodsType", 0), ("isConsume", 0), ("iconId", 11), ("refCategory", 2), ("refId1", 224690), ("goodsUseAnim", 0), ("SuppleItemType", 0));
        Add(ds3, 100021, ("goodsType", 0), ("goodsUseAnim", 0));
        Add(ds3, 100099, ("goodsType", 0), ("goodsUseAnim", 0));
        var ds3Names = new Dictionary<int, string> { [2000] = "Small Lothric Banner", [240] = "Ember", [290] = "Throwing Knife", [202] = "Estus Flask+2",
            [1000] = "Titanite Shard", [1300000] = "Soul Arrow", [260] = "Green Blossom", [999] = "%null%", [2143] = "Undead Bone Shard" };
        var refs = new Refs(null, null, null);
        var swaps = new List<(int Er, int Ds3, string Name)>();
        var lines = Port(ds3, er, new HashSet<int> { 1300000 }, ds3Names, erNames, refs, null, null, swaps, new HashSet<int> { 100000, 100021 });
        var byId = lines.Where(l => l.How != "DS3 upgrade row").ToDictionary(l => l.Ds3Id);
        PARAM.Row? key = er[FirstNewId + 2000], ember = er[FirstNewId + 240], knife = er[FirstNewId + 290];
        check(lines.Count(l => l.How != "DS3 upgrade row") == 9 && !lines.Any(l => l.Ds3Id == 999), "goods: every named DS3 row has a line, the unnamed one none");
        check(byId[100000].How == "people's row" && er[FirstNewId + 100000] is { } blue && ParamDefaults.Int(blue, "isConsume") == 0 && ParamDefaults.Int(blue, "suppleType") == 0
            && ItemPorts.Holdable(blue.ID) && er[FirstNewId + 100021] is null && er[FirstNewId + 100099] is null,
            "goods: a nameless item DS3's people carry gets a row of its own; their Estus (Elden Ring's people have the same) and one nobody carries get none");
        var shardRow = er[FirstNewId + 1000];
        check(key is not null && key.ID == 4_002_000 && ItemPorts.Holdable(key.ID) && ItemPorts.Holdable(UpgradeChoice.Ds3Item) && ItemPorts.Holdable(UpgradeChoice.ErItem)
            && UpgradeChoice.ErItem < FirstNewId && UpgradeChoice.Ds3Item > 3_100_000,
            "goods: new goods rows and the Smithing Choice items have IDs goods can be held at (below 0x800000), clear of Elden Ring's goods and the spells");
        check(swaps.Count == 1 && swaps[0] == (10100, FirstNewId + 1000, "Titanite Shard") && shardRow is not null && ParamDefaults.Int(shardRow, "iconId") > 0
            && er[FirstNewId + 202] is null, "goods: a titanite shard gets a DS3 row built on its smithing stone (the Smithing Choice item turns one into the other); Estus gets none");
        check(byId[1300000].How == "spell" && er[FirstNewId + 1300000] is null, "goods: a DS3 goods row a Magic row shares is left to the spell port");
        check(byId[260].How == "Elden Ring item" && byId[260].ErId == 2000 && er[FirstNewId + 260] is null, "goods: an item Elden Ring has by name is that item, no new row");
        check(byId[202].How == "Elden Ring equivalent" && byId[202].ErId == 1000 && byId[1000].ErId == 10100,
            "goods: Estus Flask+2 is the Flask of Crimson Tears, a Titanite Shard a Smithing Stone [2]");
        check(byId[2143].ErId == 10020 && ParamDefaults.Int(er[10020]!, "isDrop") == 1 && ParamDefaults.Int(er[1000]!, "isDrop") == 0,
            "goods: the Sacred Tear that stands for an Undead Bone Shard can be left on the ground as in DS3 (the crow takes one), the flask can't");
        check(key is not null && ParamDefaults.Int(key, "goodsType") == 1 && byId[2000].Detail.Contains("template 8000") && ParamDefaults.Int(key, "maxNum") == 1
            && Math.Abs(Convert.ToSingle(key["weight"].Value) - 0.5f) < 1e-6 && ParamDefaults.Int(key, "refId_default") == -1 && ParamDefaults.Int(key, "sortId") > 6,
            "goods: a key item is built on Elden Ring's key item with DS3's weight and stack, nothing to use, sorted after it (5 and 6 are taken)");
        var sortIds = er.Rows.Select(r => ParamDefaults.Int(r, "sortId")).Where(v => v > 0).ToList();
        check(sortIds.Count == sortIds.Distinct().Count(), "goods: no two goods rows share a sortId (" + string.Join(" ", sortIds) + ")");
        {
            // Four DS3 cinders on one key-item template (Devin 1.0.931: the second was refused as one too many): each its own sortId,
            // after the template's, in DS3's sort order, none past the listed range.
            var keyParam = Param(("sortId", S32));
            Add(keyParam, 1240, ("sortId", 204030));
            Add(keyParam, 1250, ("sortId", 204031));
            var cinders = new List<PARAM.Row>();
            foreach (var id in new[] { 4002123, 4002124, 4002125, 4002126 })
                cinders.Add(Add(keyParam, id, ("sortId", 204030)));
            keyParam.Rows.RemoveAll(cinders.Contains);
            int movedSorts = SortApart(keyParam.Rows, cinders, new Dictionary<int, (int, int)>
                { [4002123] = (19010, 2123), [4002124] = (21010, 2124), [4002125] = (17010, 2125), [4002126] = (20010, 2126) });
            var got = cinders.ToDictionary(r => r.ID, r => ParamDefaults.Int(r, "sortId"));
            check(movedSorts == 4 && got[4002125] == 204032 && got[4002123] == 204033 && got[4002126] == 204034 && got[4002124] == 204035,
                "goods: DS3 items on one template get sortIds of their own after its row and taken ones, in DS3's order: " + string.Join(" ", got.Select(g => $"{g.Key}={g.Value}")));
        }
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
        check(er.Rows.Select(r => r.ID).SequenceEqual(er.Rows.Select(r => r.ID).Order()) && BaseName("estusflask10") == "estusflask" && BaseName("ember") == "ember",
            "goods: rows sorted; upgrade numbers come off a name");
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
}
