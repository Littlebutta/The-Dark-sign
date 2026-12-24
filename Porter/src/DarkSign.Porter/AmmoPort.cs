using System.Text;
using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Ports DS3's arrows and bolts as Elden Ring ammunition. The weapon port skips them ("skip: ammunition": their motion
/// category is 0 and only Standard Arrow's ID is a multiple of 10,000), so up to this port only the two Elden Ring has
/// by name (Fire Arrow, Lightning Bolt) were items, and every other DS3 arrow or bolt a pickup, enemy drop, shop or DS3
/// person names gave nothing (item audit 2026-12-09: 17 of 19 named DS3 arrows and bolts).
/// <list type="bullet">
/// <item>DS3 numbers its ammunition by kind: arrows 400000-401999, greatarrows 402000-403999, bolts 404000-405999, a
/// hundred apart (Paramdex row names). Elden Ring's are arrows 50,xx0,000, greatarrows 51,xx0,000, bolts 52,xx0,000.</item>
/// <item>Each one becomes a copy of an Elden Ring ammunition row of the same kind whose damage is mostly of the same
/// element (a DS3 fire arrow on Elden Ring's Fire Arrow, a DS3 dark arrow on its holy one, which the weapon port's
/// dark -> attackBaseDark field already is): the copy keeps that row's flight (behaviorVariationId), model, stack size
/// and sound, and takes DS3's damage, hit sound material, range rate, dragon-slaying flag, weight and price, and
/// DS3's status on hit (Poison Arrow) through the weapon effect port.</item>
/// <item>New rows are the kind's Elden Ring block + 800,000 (arrows 50,800,000 up in steps of 10,000); weapons have
/// counter handles, so the ID has no hold limit (<see cref="ItemPorts.InlineHandleIdLimit"/> is talismans' and goods').</item>
/// </list>
/// The pair goes into Work\reports\ported-items-weapon.tsv, which the lots, treasures, shops and DS3 people's weapon
/// slots read (DropPort.ItemMap checks the ported items after the ported weapons). Report: Work\reports\ammunition.tsv.
/// </summary>
public static class AmmoPort
{
    public const string ReportFile = "ammunition.tsv";

    /// <summary>New rows start this far into their kind's Elden Ring block (its own reach 50,550,000 for arrows).</summary>
    public const int BlockOffset = 800_000;

    /// <summary>One DS3 ammunition kind: its DS3 ID range and the Elden Ring block (ID / 1,000,000) of the same kind.</summary>
    public sealed record AmmoKind(string Name, int Ds3First, int Ds3Last, int ErBlock);

    public static readonly AmmoKind[] Kinds =
    [
        new("arrow", 400_000, 401_999, 50),
        new("greatarrow", 402_000, 403_999, 51),
        new("bolt", 404_000, 405_999, 52),
    ];

    // DS3 field -> Elden Ring field (as the weapon port maps them): damage per element, then the rest of what an
    // arrow carries. Elden Ring's attackBaseDark is holy, the element the weapon port gives DS3's dark.
    private static readonly (string Ds3, string Er)[] Elements =
    [
        ("atkBasePhysics", "attackBasePhysics"), ("atkBaseMagic", "attackBaseMagic"), ("atkBaseFire", "attackBaseFire"),
        ("atkBaseThunder", "attackBaseThunder"), ("atkBaseDark", "attackBaseDark"),
    ];

    private static readonly (string Ds3, string Er)[] Carried =
    [
        ("atkBaseStamina", "attackBaseStamina"), ("weight", "weight"), ("sellValue", "sellValue"), ("bowDistRate", "bowDistRate"),
        ("isDragonSlayer", "isDragonSlayer"), ("isNormalAttackType", "isNormalAttackType"),
        ("isBlowAttackType", "isBlowAttackType"), ("isSlashAttackType", "isSlashAttackType"), ("isThrustAttackType", "isThrustAttackType"),
    ];

    /// <summary>One DS3 arrow or bolt and what it became.</summary>
    public sealed record Ammo(int Ds3Id, string Name, string Kind, int NewId, int TemplateId, string Element, int Ds3IconId, int NewIconId, string Status);

    /// <summary>The port-weapons item step.</summary>
    public static void Step(ItemPortRun run)
    {
        var ds3 = run.Ds3.Get("EquipParamWeapon") ?? throw new InvalidDataException("DS3 has no EquipParamWeapon");
        var er = run.Er.Get("EquipParamWeapon") ?? throw new InvalidDataException("Elden Ring has no EquipParamWeapon");
        var ds3Names = ItemText.Load(run.Ds3Archives, "WeaponName");
        var erNames = ItemText.Load(run.ErArchives, "WeaponName");
        var captions = ItemText.Load(run.Ds3Archives, "WeaponCaption");
        var (first, last) = ItemPorts.IconRanges["ammo"];
        Func<int, int> effect = run.SpEffects is { } sp ? id => sp.Port(id) : _ => -1;
        var ammo = Apply(ds3, er, ds3Names.Count > 0 ? ds3Names : DropPort.RowNames(ds3), erNames.Count > 0 ? erNames : DropPort.RowNames(er),
            effect, first, last);
        foreach (var a in ammo.Where(a => a.NewId > 0))
        {
            if (a.NewIconId > 0)
                run.Icons.Add(new IconPort.Entry(a.Ds3IconId, a.NewIconId));
            run.AddText("WeaponName_dlc02", a.NewId, a.Name);
            run.AddText("WeaponCaption_dlc02", a.NewId, captions.GetValueOrDefault(a.Ds3Id));
            run.Ported(DropPort.Kind.Weapon, a.Ds3Id, a.NewId, a.Name);
        }
        WriteReport(run.Ctx, ammo);
        Console.WriteLine($"ammunition: {Summary(ammo)} (report: Work\\reports\\{ReportFile})");
    }

    public const string SameName = "Elden Ring item of the same name";

    public static string Summary(IReadOnlyCollection<Ammo> ammo) =>
        $"{ammo.Count(a => a.NewId > 0)} of {ammo.Count} DS3 arrows and bolts ported as Elden Ring ammunition, " +
        $"{ammo.Count(a => a.Status == SameName)} are Elden Ring's of the same name" +
        string.Concat(ammo.Where(a => a.NewId <= 0 && a.Status != SameName).GroupBy(a => a.Status).Select(g => $", {g.Count()} {g.Key}"));

    /// <summary>The kind a DS3 weapon ID is ammunition of, or null.</summary>
    public static AmmoKind? KindOf(int ds3Id) => Kinds.FirstOrDefault(k => ds3Id >= k.Ds3First && ds3Id <= k.Ds3Last);

    /// <summary>
    /// Adds an Elden Ring ammunition row to <paramref name="er"/> for every named DS3 arrow and bolt Elden Ring has no
    /// item of the same name for. <paramref name="portEffect"/> ports a DS3 SpEffect (status on hit), -1 when it can't.
    /// </summary>
    public static List<Ammo> Apply(PARAM ds3, PARAM er, IReadOnlyDictionary<int, string> ds3Names, IReadOnlyDictionary<int, string> erNames,
        Func<int, int> portEffect, int firstIcon, int lastIcon)
    {
        var result = new List<Ammo>();
        var taken = er.Rows.Select(r => r.ID).ToHashSet();
        var erIds = er.Rows.ToDictionary(r => r.ID);
        var erByName = new Dictionary<string, int>();
        foreach (var (id, name) in erNames.OrderBy(n => n.Key))
            if (id > 0 && id % 10000 == 0 && erIds.ContainsKey(id) && !name.StartsWith('[') && ItemText.Normalize(name) is { Length: > 0 } key)
                erByName.TryAdd(key, id);
        // Elden Ring's ammunition of each kind that can be a template: plain rows (no level or affinity) with a name.
        var templates = Kinds.ToDictionary(k => k.Name, k => er.Rows
            .Where(r => r.ID / 1_000_000 == k.ErBlock && r.ID % 10000 == 0 && erNames.TryGetValue(r.ID, out var n) && IsRealName(n)
                && !n.Contains("(Fletched)", StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.ID).ToList());
        var nextId = Kinds.ToDictionary(k => k.Name, k => k.ErBlock * 1_000_000 + BlockOffset);
        var added = new List<PARAM.Row>();
        var ds3Sort = new Dictionary<int, (int Sort, int Ds3)>();
        int icon = firstIcon;
        var icons = new Dictionary<int, int>();
        foreach (var row in ds3.Rows.Where(r => KindOf(r.ID) is not null).OrderBy(r => r.ID))
        {
            var kind = KindOf(row.ID)!;
            string name = ds3Names.GetValueOrDefault(row.ID, "");
            int ds3Icon = ParamDefaults.Int(row, "iconId");
            string element = ElementOf(row, ds3: true);
            Ammo Line(int newId, int template, int newIcon, string status) => new(row.ID, name, kind.Name, newId, template, element, ds3Icon, newIcon, status);
            if (!IsRealName(name))
            {
                result.Add(Line(-1, -1, -1, "no in-game name (unused row)"));
                continue;
            }
            if (erByName.TryGetValue(ItemText.Normalize(name), out var same))
            {
                result.Add(Line(-1, same, -1, SameName));
                continue;
            }
            var template = PickTemplate(templates[kind.Name], element);
            if (template is null)
            {
                result.Add(Line(-1, -1, -1, $"no Elden Ring {kind.Name} to build on"));
                continue;
            }
            int id = nextId[kind.Name];
            while (taken.Contains(id))
                id += 10000;
            if (id / 1_000_000 != kind.ErBlock)
            {
                result.Add(Line(-1, template.ID, -1, $"no free ID left in Elden Ring's {kind.Name} block"));
                continue;
            }
            nextId[kind.Name] = id + 10000;
            var copy = new PARAM.Row(id, name, er.AppliedParamdef);
            for (int i = 0; i < copy.Cells.Count; i++)
                copy.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
            foreach (var (from, to) in Elements.Concat(Carried))
                ParamDefaults.Copy(row, Ds3Field(row, from), copy, to);
            HitKinds.Weapon(row, copy, template, template);
            // DS3's status on hit replaces the template's (a Poison Arrow poisons, Elden Ring's plain Arrow's slots are empty).
            var onHit = Enumerable.Range(0, 3).Select(s => ParamDefaults.Int(row, $"spEffectBehaviorId{s}")).Where(e => e > 0)
                .Select(portEffect).Where(e => e > 0).ToList();
            for (int s = 0; s < 3; s++)
                ParamDefaults.Set(copy, $"spEffectBehaviorId{s}", s < onHit.Count ? onHit[s] : -1);
            if (ParamDefaults.Cell(copy, "originEquipWep") is not null)
                ParamDefaults.Set(copy, "originEquipWep", id);
            int newIcon = -1;
            if (ds3Icon > 0 && !icons.TryGetValue(ds3Icon, out newIcon) && icon <= lastIcon)
                icons[ds3Icon] = newIcon = icon++;
            if (newIcon > 0)
                ParamDefaults.Set(copy, "iconId", newIcon);
            added.Add(copy);
            taken.Add(id);
            ds3Sort[id] = (ParamDefaults.Int(row, "sortId"), row.ID);
            int lostEffects = Enumerable.Range(0, 3).Count(s => ParamDefaults.Int(row, $"spEffectBehaviorId{s}") > 0) - onHit.Count;
            result.Add(Line(id, template.ID, newIcon, lostEffects > 0 ? $"ported, {lostEffects} DS3 effect(s) on hit not carried" : "ported"));
        }
        // Each its own sortId after its template's, in DS3's order (the goods port's rule: Elden Ring keeps one
        // item per sortId in some lists).
        GoodsPort.SortApart(er.Rows, added, ds3Sort);
        er.Rows.AddRange(added);
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return result;
    }

    /// <summary>"physics", "magic", "fire", "thunder" or "dark": the element most of the damage is, physical only when it is all.</summary>
    private static string ElementOf(PARAM.Row row, bool ds3)
    {
        double best = 0;
        string element = "physics";
        foreach (var e in Elements.Skip(1))
        {
            var cell = ParamDefaults.Cell(row, ds3 ? Ds3Field(row, e.Ds3) : e.Er);
            double v = cell?.Value is { } x and not byte[] ? Convert.ToDouble(x) : 0;
            if (v > best)
            {
                best = v;
                element = e.Ds3["atkBase".Length..].ToLowerInvariant();
            }
        }
        return element;
    }

    /// <summary>
    /// The Elden Ring row of the kind with the same main element: for physical ammunition the first with no status on
    /// hit (Arrow, Great Arrow, Bolt), else the first of that element; no match is the kind's first plain row.
    /// </summary>
    internal static PARAM.Row? PickTemplate(List<PARAM.Row> candidates, string element)
    {
        if (candidates.Count == 0)
            return null;
        bool NoStatus(PARAM.Row r) => Enumerable.Range(0, 3).All(s => ParamDefaults.Int(r, $"spEffectBehaviorId{s}") <= 0);
        var same = candidates.Where(r => ElementOf(r, ds3: false) == element).ToList();
        return same.FirstOrDefault(NoStatus) ?? same.FirstOrDefault() ?? candidates.FirstOrDefault(NoStatus) ?? candidates[0];
    }

    // Paramdex's DS3 def capitalises some names differently.
    private static string Ds3Field(PARAM.Row row, string name) =>
        row.Cells.FirstOrDefault(c => c.Def.InternalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Def.InternalName ?? name;

    private static bool IsRealName(string name) =>
        !string.IsNullOrWhiteSpace(name) && !name.Contains("%null%") && !name.StartsWith("[ERROR]", StringComparison.Ordinal)
        && !name.StartsWith("TestData", StringComparison.OrdinalIgnoreCase);

    private static void WriteReport(PorterContext ctx, List<Ammo> ammo)
    {
        var lines = new List<string>
        {
            "# DS3 arrows and bolts as Elden Ring ammunition (DarkSignPorter port-weapons). " + Summary(ammo),
            "DS3 ID\tname\tkind\tElden Ring ID\ttemplate\telement\tDS3 icon\ticon\tstatus",
        };
        lines.AddRange(ammo.Select(a => string.Join('\t', a.Ds3Id, a.Name.Replace('\t', ' '), a.Kind, a.NewId, a.TemplateId, a.Element, a.Ds3IconId, a.NewIconId, a.Status)));
        File.WriteAllLines(ctx.WorkPath("reports", ReportFile), lines, new UTF8Encoding(false));
    }

    // ---- Self-test (part of enemy-selftest, next to the rings) ----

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
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, U16 = PARAMDEF.DefType.u16, S16 = PARAMDEF.DefType.s16, U8 = PARAMDEF.DefType.u8, F32 = PARAMDEF.DefType.f32;
        var ds3 = Param(("atkBasePhysics", U16), ("atkBaseMagic", U16), ("atkBaseFire", U16), ("atkBaseThunder", U16), ("atkBaseDark", U16),
            ("weight", F32), ("sellValue", S32), ("sortId", S32), ("iconId", S16), ("isDragonSlayer", U8), ("spEffectBehaviorId0", S32),
            ("spEffectBehaviorId1", S32), ("spEffectBehaviorId2", S32));
        var er = Param(("attackBasePhysics", U16), ("attackBaseMagic", U16), ("attackBaseFire", U16), ("attackBaseThunder", U16), ("attackBaseDark", U16),
            ("weight", F32), ("sellValue", S32), ("sortId", S32), ("iconId", U16), ("isDragonSlayer", U8), ("spEffectBehaviorId0", S32),
            ("spEffectBehaviorId1", S32), ("spEffectBehaviorId2", S32), ("behaviorVariationId", S32), ("equipModelId", U16), ("originEquipWep", S32));
        PARAM.Row Add(PARAM p, int id, params (string F, object V)[] values)
        {
            var row = new PARAM.Row(id, "", p.AppliedParamdef);
            foreach (var c in row.Cells.Where(c => c.Def.InternalName.StartsWith("spEffectBehaviorId", StringComparison.Ordinal)))
                c.Value = -1;
            foreach (var (f, v) in values)
                row[f].Value = Convert.ChangeType(v, row[f].Value.GetType());
            p.Rows.Add(row);
            return row;
        }
        // Elden Ring: Arrow, Fire Arrow, Serpent Arrow (poison), Haligbone Arrow (holy), a greatarrow, a bolt; one fletched copy.
        Add(er, 50000000, ("attackBasePhysics", 60), ("behaviorVariationId", 100), ("equipModelId", 1), ("sortId", 300000));
        Add(er, 50010000, ("attackBasePhysics", 30), ("attackBaseFire", 50), ("behaviorVariationId", 101), ("sortId", 300010));
        Add(er, 50020000, ("attackBasePhysics", 40), ("spEffectBehaviorId0", 6400), ("behaviorVariationId", 102), ("sortId", 300020));
        Add(er, 50030000, ("attackBasePhysics", 60), ("behaviorVariationId", 103), ("sortId", 300030));
        Add(er, 50290000, ("attackBasePhysics", 30), ("attackBaseDark", 50), ("behaviorVariationId", 104), ("sortId", 300040));
        Add(er, 51000000, ("attackBasePhysics", 120), ("behaviorVariationId", 110), ("sortId", 300100));
        Add(er, 52000000, ("attackBasePhysics", 70), ("behaviorVariationId", 120), ("sortId", 300200));
        var erNames = new Dictionary<int, string> { [50000000] = "Arrow", [50010000] = "Fire Arrow", [50020000] = "Serpent Arrow",
            [50030000] = "Bone Arrow (Fletched)", [50290000] = "Haligbone Arrow", [51000000] = "Great Arrow", [52000000] = "Bolt" };
        // DS3: Standard, Fire (same name), Poison (status), Dark, Dragonslayer Greatarrow, Heavy Bolt, a test bolt.
        Add(ds3, 400000, ("atkBasePhysics", 50), ("weight", 0f), ("sellValue", 1), ("iconId", 3000), ("sortId", 10));
        Add(ds3, 400100, ("atkBasePhysics", 30), ("atkBaseFire", 40), ("iconId", 3001), ("sortId", 11));
        Add(ds3, 400200, ("atkBasePhysics", 45), ("spEffectBehaviorId0", 2000), ("iconId", 3002), ("sortId", 12));
        Add(ds3, 400700, ("atkBasePhysics", 20), ("atkBaseDark", 60), ("iconId", 3007), ("sortId", 13));
        Add(ds3, 402000, ("atkBasePhysics", 140), ("isDragonSlayer", 1), ("iconId", 3100), ("sortId", 20));
        Add(ds3, 404100, ("atkBasePhysics", 80), ("spEffectBehaviorId0", 9999), ("iconId", 3201), ("sortId", 30));
        Add(ds3, 405900, ("atkBasePhysics", 1));
        var ds3Names = new Dictionary<int, string> { [400000] = "Standard Arrow", [400100] = "Fire Arrow", [400200] = "Poison Arrow",
            [400700] = "Dark Arrow", [402000] = "Dragonslayer Greatarrow", [404100] = "Heavy Bolt", [405900] = "TestData Bolt1" };
        var ammo = Apply(ds3, er, ds3Names, erNames, e => e == 2000 ? 690_002_000 : -1, 57000, 57099);
        Ammo A(int id) => ammo.First(a => a.Ds3Id == id);
        var standard = er[A(400000).NewId];
        check("ammunition: a DS3 arrow becomes an Elden Ring arrow at block 50 + 800,000, built on the plain Arrow (its flight and model), with DS3's damage",
            A(400000).NewId == 50_800_000 && standard is not null && ParamDefaults.Int(standard, "behaviorVariationId") == 100
            && ParamDefaults.Int(standard, "equipModelId") == 1 && ParamDefaults.Int(standard, "attackBasePhysics") == 50 && ParamDefaults.Int(standard, "originEquipWep") == 50_800_000);
        check("ammunition: an arrow Elden Ring has by name is that item (no new row); test and unnamed rows are left out",
            A(400100).Status == SameName && A(400100).TemplateId == 50010000 && A(405900).NewId < 0 && !er.Rows.Any(r => r.Name == "Fire Arrow"));
        var poison = er[A(400200).NewId];
        check("ammunition: a status arrow is built on a physical arrow with no status of its own and carries DS3's status through the effect port",
            A(400200).TemplateId == 50000000 && poison is not null && ParamDefaults.Int(poison, "spEffectBehaviorId0") == 690_002_000
            && ParamDefaults.Int(poison, "spEffectBehaviorId1") == -1);
        check("ammunition: a dark arrow is built on Elden Ring's holy arrow (attackBaseDark, as the weapon port maps dark)",
            A(400700).Element == "dark" && A(400700).TemplateId == 50290000);
        var great = er[A(402000).NewId];
        check("ammunition: greatarrows and bolts go to their own kind's block; the dragon-slaying flag carries",
            A(402000).NewId == 51_800_000 && great is not null && ParamDefaults.Int(great, "isDragonSlayer") == 1 && A(404100).NewId == 52_800_000
            && A(404100).Status.Contains("not carried"));
        check("ammunition: fletched copies are never templates; icons are numbered from the ammunition range in DS3 order",
            ammo.All(a => a.TemplateId != 50030000) && A(400000).NewIconId == 57000 && A(400200).NewIconId == 57001 && standard is not null
            && ParamDefaults.Int(standard, "iconId") == 57000);
        var sorts = er.Rows.Select(r => ParamDefaults.Int(r, "sortId")).ToList();
        check("ammunition: every row has a sortId of its own and rows stay sorted by ID",
            sorts.Count == sorts.Distinct().Count() && er.Rows.Select(r => r.ID).SequenceEqual(er.Rows.Select(r => r.ID).Order()));
    }
}
