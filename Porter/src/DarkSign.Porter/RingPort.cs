using System.Text;
using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Ports every DS3 ring as an Elden Ring talisman: a new EquipParamAccessory row per DS3 ring (1,000,000 + the DS3
/// ID, below <see cref="ItemPorts.InlineHandleIdLimit"/>), DS3's equipped effect ported to Elden Ring's SpEffect numbering and field names (SpEffectPort.PortEquipped),
/// DS3's icon, name, effect line and description, and an entry in the ported-items list, so the DS3 item lots,
/// treasures and shops that name the ring (DropPort.ItemMap) give it.
///
/// Both games' accessory rows say the same things: the effect is refId with refCategory 2 (every Elden Ring talisman,
/// regulation 1.16 dump 2026-11-29), weight, prices, and a group of which only one can be worn
/// (DS3 RingCompatibilityId: Life Ring and its +1..+3; Elden Ring accessoryGroup). DS3's nine covenant items (VowId set)
/// are talismans too, so the NPCs, lots and shops that hand them out give something (they were left out through
/// 1.0.9xx: "116 of 133 rings", the 17 were the covenants and 8 unnamed rows). Elden Ring has no covenants, so they
/// carry whatever of DS3's equipped effect Elden Ring can, and share one group: one covenant worn at a time, as DS3's
/// single covenant slot.
/// Report: Work\reports\rings.tsv.
/// </summary>
public static class RingPort
{
    /// <summary>
    /// Ported rings are 1,000,000 + the DS3 ID (DS3 rings run 20000-21000): above Elden Ring's own talismans (1000-8240,
    /// 204000) and below the ID a talisman can still be held at (<see cref="ItemPorts.InlineHandleIdLimit"/>).
    /// 100,000,000 + DS3 ID (through 1.0.851) was past it: the pickup message showed and the ring never entered the inventory.
    /// </summary>
    public const int FirstNewId = 1_000_000;

    /// <summary>
    /// DS3's groups' numbers in Elden Ring's: its own talisman groups run 1000-8230 (regulation 1.16), so ported ones
    /// take 9000 up, inside the range Elden Ring uses (30000+ was outside it; rings there were not listed on 1.0.839).
    /// </summary>
    public const int FirstGroup = 9000;

    /// <summary>Elden Ring's placeholder talismans' sortId; real ones sort below it.</summary>
    public const int MaxSortId = 999_999;

    public const string ReportFile = "rings.tsv";

    /// <summary>The DS3 "group" every covenant item is put in (DS3 groups are small numbers; this one is none of them).</summary>
    public const int CovenantGroup = 1_000_000;

    public const string CovenantStatus = "covenant item (Elden Ring has no covenants: worn as a talisman, one covenant at a time)";

    /// <summary>One DS3 ring: its row, what it became and why.</summary>
    public sealed record Ring(int Ds3Id, string Name, int NewId, int Ds3IconId, int NewIconId, int Ds3Effect, int Effect, string Status);

    /// <summary>The port-weapons item step: rows, effects, icons, text and the ported-items entries.</summary>
    public static void Step(ItemPortRun run)
    {
        var ds3Acc = run.Ds3.Get("EquipParamAccessory") ?? throw new InvalidDataException("DS3 has no EquipParamAccessory");
        var erAcc = run.Er.Get("EquipParamAccessory") ?? throw new InvalidDataException("Elden Ring has no EquipParamAccessory");
        var names = ItemText.Load(run.Ds3Archives, "AccessoryName");
        var infos = ItemText.Load(run.Ds3Archives, "AccessoryInfo");
        var captions = ItemText.Load(run.Ds3Archives, "AccessoryCaption");
        if (names.Count == 0)
            names = DropPort.RowNames(ds3Acc);
        var (first, last) = ItemPorts.IconRanges["ring"];
        if (run.SpEffects is { } port && run.Er.Get("SpEffectParam") is { } erEffects)
            port.TalismanStates = SpEffectPort.TalismanStatesOf(erAcc, erEffects, FirstNewId);
        Func<int, int> effect = run.SpEffects is { } sp ? sp.PortEquipped : _ => -1;
        if (run.SpEffects is null)
            Console.WriteLine("rings: the weapons' effect port failed; rings are ported without their effects");

        var rings = Apply(ds3Acc, erAcc, names, effect, first, last);
        foreach (var ring in rings.Where(r => r.NewId > 0))
        {
            run.Icons.Add(new IconPort.Entry(ring.Ds3IconId, ring.NewIconId));
            run.AddText("AccessoryName_dlc02", ring.NewId, ring.Name);
            run.AddText("AccessoryInfo_dlc02", ring.NewId, infos.GetValueOrDefault(ring.Ds3Id));
            run.AddText("AccessoryCaption_dlc02", ring.NewId, captions.GetValueOrDefault(ring.Ds3Id));
            run.Ported(DropPort.Kind.Ring, ring.Ds3Id, ring.NewId, ring.Name);
        }
        WriteReport(run.Ctx, rings);
        Console.WriteLine($"rings: {Summary(rings)} (report: Work\\reports\\{ReportFile})");
    }

    public static string Summary(IReadOnlyCollection<Ring> rings) =>
        $"{rings.Count(r => r.NewId > 0)} of {rings.Count} DS3 rings ported as talismans, " +
        $"{rings.Count(r => r.NewId > 0 && r.Effect > 0)} with their effect, " +
        $"{rings.Count(r => r.NewId > 0 && r.Ds3Effect > 0 && r.Effect <= 0)} whose effect Elden Ring can't carry; " +
        string.Join(", ", rings.Where(r => r.NewId <= 0).GroupBy(r => r.Status).Select(g => $"{g.Count()} {g.Key}"));

    /// <summary>
    /// Adds a talisman row to <paramref name="erAcc"/> for every DS3 ring with an in-game name. New rows start from the
    /// values most Elden Ring talismans have (rarity, sort group, deposit/discard/drop switches), then take DS3's.
    /// </summary>
    public static List<Ring> Apply(PARAM ds3Acc, PARAM erAcc, IReadOnlyDictionary<int, string> ds3Names, Func<int, int> portEffect,
        int firstIcon, int lastIcon)
    {
        var rings = new List<Ring>();
        var taken = erAcc.Rows.Select(r => r.ID).ToHashSet();
        var common = ParamDefaults.Common(erAcc, r => r.ID < FirstNewId);
        // Ported talismans sort after Elden Ring's own, in DS3's order.
        // Elden Ring's own talismans sort 400000-407070; its placeholder rows carry 999999. Ported ones sorted after the
        // placeholder (1000999+) were given but never listed (1.0.839, Chloranthy Ring in no list): armour, whose
        // ported sortIds stay inside its slot's range, is listed. So they stay in the talismans' range.
        int sortBase = erAcc.Rows.Where(r => r.ID < FirstNewId).Select(r => ParamDefaults.Int(r, "sortId"))
            .Where(v => v < MaxSortId).DefaultIfEmpty(400_000).Max() / 1000 * 1000 + 2000;
        var groups = new Dictionary<int, int>();
        int nextGroup = FirstGroup;
        int icon = firstIcon;
        foreach (var row in ds3Acc.Rows.OrderBy(r => ParamDefaults.Int(r, "sortId")).ThenBy(r => r.ID))
        {
            int iconId = ParamDefaults.Int(row, "iconId");
            int ds3Effect = ParamDefaults.Int(row, "refId0");
            string name = ds3Names.GetValueOrDefault(row.ID, "");
            Ring Skip(string why) => new(row.ID, name, -1, iconId, -1, ds3Effect, -1, why);
            if (row.ID <= 0 || !IsRealName(name))
            {
                rings.Add(Skip("no in-game name (unused row)"));
                continue;
            }
            bool covenant = ParamDefaults.Int(row, "VowId") != 0;
            int id = FirstNewId + row.ID;
            if (!ItemPorts.Holdable(id))
            {
                rings.Add(Skip($"row {id} is past the ID a talisman can be held at ({ItemPorts.InlineHandleIdLimit})"));
                continue;
            }
            if (taken.Contains(id))
            {
                rings.Add(Skip($"row {id} already taken"));
                continue;
            }
            if (icon > lastIcon)
            {
                rings.Add(Skip("no free icon ID left"));
                continue;
            }
            var er = new PARAM.Row(id, name, erAcc.AppliedParamdef);
            ParamDefaults.Fill(er, common);
            // The effect: DS3's row in Elden Ring's numbering (the ring does nothing when it can't be carried).
            int effect = ds3Effect > 0 ? portEffect(ds3Effect) : -1;
            ParamDefaults.Set(er, "refId", effect);
            ParamDefaults.Set(er, "refCategory", 2);
            ParamDefaults.Set(er, "sfxVariationId", -1);
            // DS3's extra resident effects (refId1-4, where Elden Ring keeps residentSpEffectId1-4).
            for (int k = 1; k <= 4; k++)
            {
                int extra = ParamDefaults.Int(row, $"refId{k}");
                ParamDefaults.Set(er, $"residentSpEffectId{k}", extra > 0 ? Math.Max(0, portEffect(extra)) : 0);
            }
            ParamDefaults.Copy(row, "weight", er, "weight");
            ParamDefaults.Copy(row, "basicPrice", er, "basicPrice");
            ParamDefaults.Copy(row, "sellValue", er, "sellValue");
            ParamDefaults.Copy(row, "IsEquipOutBrake", er, "isEquipOutBrake");
            // Thrown away, and left on the ground (DS3's "IsBool" by its place): every ring, none of the covenant items.
            ParamDefaults.Copy(row, "IsDiscard", er, "isDiscard");
            ParamDefaults.Copy(row, "IsBool", er, "isDrop");
            ParamDefaults.Set(er, "sortId", sortBase + rings.Count(r => r.NewId > 0));
            ParamDefaults.Set(er, "iconId", icon);
            ParamDefaults.Set(er, "trophySGradeId", -1);
            ParamDefaults.Set(er, "trophySeqId", -1);
            ParamDefaults.Set(er, "compTrophySedId", -1);
            ParamDefaults.Set(er, "accessoryGroup", Group(groups, ref nextGroup, covenant ? CovenantGroup : ParamDefaults.Int(row, "RingCompatibilityId")));
            erAcc.Rows.Add(er);
            taken.Add(id);
            rings.Add(new Ring(row.ID, name, id, iconId, icon, ds3Effect, effect, covenant ? CovenantStatus :
                ds3Effect <= 0 ? "ported (DS3 gives it no effect)" : effect > 0 ? "ported" : "ported, effect not carried (see weapon-effects.tsv)"));
            icon++;
        }
        erAcc.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return rings;
    }

    /// <summary>
    /// DS3's "only one of these" group in Elden Ring's numbering. A ring in no DS3 group gets a group of its own:
    /// every one of Elden Ring's 157 talisman rows has a group (regulation 1.16, none -1 or 0, singletons like 3001
    /// and 2220 included), and Elden Ring's talisman list left out the ported rings that had -1 (Devin, 1.0.792).
    /// </summary>
    private static int Group(Dictionary<int, int> groups, ref int next, int ds3Group)
    {
        if (ds3Group < 0)
            return next++;
        if (!groups.TryGetValue(ds3Group, out var er))
            groups[ds3Group] = er = next++;
        return er;
    }

    private static bool IsRealName(string name) =>
        !string.IsNullOrWhiteSpace(name) && !name.Contains("%null%") && !name.StartsWith("[ERROR]", StringComparison.Ordinal);

    private static void WriteReport(PorterContext ctx, List<Ring> rings)
    {
        var lines = new List<string>
        {
            "# DS3 rings as Elden Ring talismans (DarkSignPorter port-weapons). " + Summary(rings),
            "DS3 ring\tname\tElden Ring talisman\tDS3 icon\ticon\tDS3 effect\tElden Ring effect\tstatus",
        };
        lines.AddRange(rings.Select(r => string.Join('\t', r.Ds3Id, r.Name.Replace('\t', ' '), r.NewId, r.Ds3IconId, r.NewIconId, r.Ds3Effect, r.Effect, r.Status)));
        File.WriteAllLines(ctx.WorkPath("reports", ReportFile), lines, new UTF8Encoding(false));
    }

    // ---- Self-test (part of enemy-selftest, next to the drops) ----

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
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, S16 = PARAMDEF.DefType.s16, U16 = PARAMDEF.DefType.u16, U8 = PARAMDEF.DefType.u8,
            F32 = PARAMDEF.DefType.f32, S8 = PARAMDEF.DefType.s8;
        var ds3 = Param(("refId0", S32), ("weight", F32), ("basicPrice", S32), ("sellValue", S32), ("sortId", S32), ("iconId", S16),
            ("IsEquipOutBrake", U8), ("IsDiscard", U8), ("IsBool", U8), ("RingCompatibilityId", S16), ("VowId", U8), ("refId1", S32), ("refId2", S32), ("refId3", S32), ("refId4", S32));
        var er = Param(("refId", S32), ("sfxVariationId", S32), ("weight", F32), ("basicPrice", S32), ("sellValue", S32), ("sortId", S32),
            ("iconId", U16), ("trophySGradeId", S16), ("trophySeqId", S16), ("refCategory", U8), ("sortGroupId", U8), ("isEquipOutBrake", U8), ("isDiscard", U8), ("isDrop", U8),
            ("rarity", U8), ("accessoryGroup", S16), ("compTrophySedId", S8),
            ("residentSpEffectId1", S32), ("residentSpEffectId2", S32), ("residentSpEffectId3", S32), ("residentSpEffectId4", S32));
        PARAM.Row Add(PARAM p, int id, params (string F, object V)[] values)
        {
            var row = new PARAM.Row(id, "", p.AppliedParamdef);
            foreach (var (f, v) in values)
                row[f].Value = Convert.ChangeType(v, row[f].Value.GetType());
            p.Rows.Add(row);
            return row;
        }
        // Elden Ring's own talismans: most are rarity 2, sort group 10.
        Add(er, 1000, ("refId", 310000), ("refCategory", 2), ("sortId", 400000), ("rarity", 2), ("sortGroupId", 10), ("accessoryGroup", 1000));
        Add(er, 1001, ("refId", 310010), ("refCategory", 2), ("sortId", 400010), ("rarity", 2), ("sortGroupId", 10), ("accessoryGroup", 1000));
        Add(er, 1002, ("refId", 310020), ("refCategory", 2), ("sortId", 400020), ("rarity", 3), ("sortGroupId", 10), ("accessoryGroup", 1000));
        Add(er, 204000, ("refId", 310020), ("refCategory", 2), ("sortId", 999999), ("rarity", 2), ("sortGroupId", 255), ("accessoryGroup", 1000)); // placeholder
        Add(ds3, 10000, ("refId0", 4000), ("VowId", 1), ("iconId", 5000), ("sortId", 10)); // covenant items (sorted after the rings here)
        Add(ds3, 10020, ("refId0", 4001), ("VowId", 2), ("iconId", 5001), ("sortId", 11));
        Add(ds3, 20000, ("refId0", 3000), ("weight", 0.8f), ("sellValue", 300), ("sortId", 2), ("iconId", 5100), ("RingCompatibilityId", 200), ("IsDiscard", 1), ("IsBool", 1));
        Add(ds3, 20001, ("refId0", 3001), ("weight", 0.8f), ("sortId", 3), ("iconId", 5101), ("RingCompatibilityId", 200), ("refId1", 3002));
        Add(ds3, 20100, ("refId0", 9999), ("sortId", 4), ("iconId", 5200), ("RingCompatibilityId", -1));
        Add(ds3, 29999, ("sortId", 5), ("iconId", 5300)); // unnamed
        var names = new Dictionary<int, string> { [10000] = "Blade of the Darkmoon", [10020] = "Watchdogs of Farron", [20000] = "Life Ring", [20001] = "Life Ring+1", [20100] = "Odd Ring" };
        var rings = Apply(ds3, er, names, e => e == 9999 ? -1 : 690_000_000 + e, 53000, 53499);
        Ring R(int id) => rings.First(r => r.Ds3Id == id);
        check("rings: unnamed rows are left out", R(29999).NewId < 0 && er[FirstNewId + 29999] is null);
        var darkmoon = er[FirstNewId + 10000];
        var watchdogs = er[FirstNewId + 10020];
        check("rings: covenant items are talismans (1,000,000 + DS3 ID) that share one group of their own, so one is worn at a time",
            darkmoon is not null && watchdogs is not null && R(10000).Status == CovenantStatus && R(10020).Status == CovenantStatus
            && (short)darkmoon["accessoryGroup"].Value == (short)watchdogs["accessoryGroup"].Value
            && rings.Where(r => r.NewId > 0 && r.Ds3Id >= 20000).All(r => (short)er[r.NewId]!["accessoryGroup"].Value != (short)darkmoon["accessoryGroup"].Value));
        var life = er[FirstNewId + 20000];
        check("rings: every ported talisman ID can be held (below the handle's instance bit, 0x800000) and stays clear of Elden Ring's own",
            rings.Where(r => r.NewId > 0).All(r => ItemPorts.Holdable(r.NewId) && r.NewId > 204000) && life is not null && life.ID == 1_020_000);
        check("rings: a ring becomes talisman 1,000,000 + its DS3 ID (holdable) with its effect in Elden Ring's numbering",
            life is not null && (int)life["refId"].Value == 690_003_000 && (byte)life["refCategory"].Value == 2 && R(20000).Status == "ported");
        check("rings: DS3's weight and sell value are kept, rarity and sort group are Elden Ring's usual",
            life is not null && Math.Abs((float)life["weight"].Value - 0.8f) < 1e-6 && (int)life["sellValue"].Value == 300
            && (byte)life["rarity"].Value == 2 && (byte)life["sortGroupId"].Value == 10);
        var plus = er[FirstNewId + 20001];
        check("rings: a DS3 group (Life Ring, Life Ring+1) is one Elden Ring group of its own; a ring in no group gets its own",
            life is not null && plus is not null && (short)life["accessoryGroup"].Value == FirstGroup && (short)plus["accessoryGroup"].Value == FirstGroup
            && (short)er[FirstNewId + 20100]!["accessoryGroup"].Value == FirstGroup + 1);
        check("rings: a ring can be thrown away and left on the ground, a covenant item can't (DS3's flags)",
            life is not null && (byte)life["isDiscard"].Value == 1 && (byte)life["isDrop"].Value == 1
            && (byte)darkmoon["isDiscard"].Value == 0 && (byte)darkmoon["isDrop"].Value == 0);
        check("rings: DS3's extra effects go to the resident effect slots", plus is not null && (int)plus["residentSpEffectId1"].Value == 690_003_002);
        check("rings: icons follow DS3's order from the ring range, talismans sort after Elden Ring's own",
            R(20000).NewIconId == 53000 && R(20001).NewIconId == 53001 && R(20100).NewIconId == 53002
            && life is not null && (int)life["sortId"].Value > 400020 && (int)life["sortId"].Value < MaxSortId
            && (int)plus!["sortId"].Value == (int)life["sortId"].Value + 1);
        check("rings: an effect Elden Ring can't carry leaves the ring in, without an effect",
            er[FirstNewId + 20100] is { } odd && (int)odd["refId"].Value == -1 && R(20100).Status.Contains("not carried"));
        check("rings: rows stay sorted by ID", er.Rows.Select(r => r.ID).SequenceEqual(er.Rows.Select(r => r.ID).Order()));
    }
}

/// <summary>
/// rings-plan: the ring port as a dry run on DS3's regulation and the mod's (or Elden Ring's) regulation, nothing
/// written to the mod: Work\reports\rings-plan.tsv lists every DS3 ring, what it became, the DS3 effect's set fields
/// (and which reached the Elden Ring row), the DS3 ring fields Elden Ring has no place for, and the effect port's notes.
/// </summary>
public static class RingPlan
{
    public static int Run(PorterContext ctx)
    {
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3);
        var er = Maps.ActionButtons.LoadRegulation(ctx);
        var ds3Acc = ds3.Get("EquipParamAccessory") ?? throw new InvalidDataException("DS3 has no EquipParamAccessory");
        var erAcc = er.Get("EquipParamAccessory") ?? throw new InvalidDataException("Elden Ring has no EquipParamAccessory");
        var ds3Sp = ds3.Get("SpEffectParam")!;
        var erSp = er.Get("SpEffectParam")!;
        Dictionary<int, string> names;
        try
        {
            using var archives = ctx.OpenArchives(PorterGame.DarkSouls3);
            names = ItemText.Load(archives, "AccessoryName");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"rings-plan: DS3 text not read ({e.GetType().Name}: {e.Message}); Paramdex row names used");
            names = [];
        }
        if (names.Count == 0)
            names = Enemies.DropPort.RowNames(ds3Acc);
        var sp = new SpEffectPort(er, ds3) { TalismanStates = SpEffectPort.TalismanStatesOf(erAcc, erSp, RingPort.FirstNewId) };
        var erCommon = ParamDefaults.Common(erSp, r => r.ID < SpEffectPort.FirstNewId);
        var rings = RingPort.Apply(ds3Acc, erAcc, names, sp.PortEquipped, 53000, 53499);
        var lines = new List<string> { "# rings-plan (dry run). " + RingPort.Summary(rings),
            "ring\tDS3\tname\tER\tstatus\tVowId\tRingCompatibilityId\trefId1-4\tDS3 effect\tER effect\tDS3 effect fields set\tER row fields off Elden Ring's usual" };
        foreach (var r in rings)
        {
            var row = ds3Acc[r.Ds3Id]!;
            string extras = string.Join(",", Enumerable.Range(1, 4).Select(k => ParamDefaults.Int(row, $"refId{k}")));
            string ds3Fields = r.Ds3Effect > 0 && ds3Sp[r.Ds3Effect] is { } d ? SetFields(d) : "";
            string erFields = r.Effect > 0 && erSp[r.Effect] is { } e ? OffUsual(e, erCommon) : "";
            lines.Add(string.Join('\t', "ring", r.Ds3Id, r.Name, r.NewId, r.Status, ParamDefaults.Int(row, "VowId"), ParamDefaults.Int(row, "RingCompatibilityId"),
                extras, r.Ds3Effect, r.Effect, ds3Fields, erFields));
        }
        lines.Add("");
        lines.Add("# effect port notes");
        var tmp = ctx.WorkPath("reports", "rings-plan-effects.tsv");
        sp.WriteReport(ctx, "rings-plan-effects.tsv");
        lines.AddRange(File.ReadLines(tmp).Select(l => "effect\t" + l));
        var path = ctx.WorkPath("reports", "rings-plan.tsv");
        File.WriteAllLines(path, lines, new System.Text.UTF8Encoding(false));
        Console.WriteLine(RingPort.Summary(rings));
        Console.WriteLine($"report: {path}");
        return 0;
    }

    private static bool Usual(object? v) => v switch
    {
        null or byte[] => true,
        float f => f == 0 || f == 1 || f == 100 || f == -1,
        _ => Convert.ToDouble(v) is 0 or -1,
    };

    private static string SetFields(PARAM.Row row) =>
        string.Join(" ", row.Cells.Where(c => !Usual(c.Value) && !c.Def.InternalName.StartsWith("pad", StringComparison.Ordinal))
            .Select(c => $"{c.Def.InternalName}={c.Value}"));

    private static string OffUsual(PARAM.Row row, object?[] common) =>
        string.Join(" ", row.Cells.Select((c, i) => (c, i)).Where(t => t.c.Value is not byte[] && common[t.i] is { } u && !Equals(u, t.c.Value))
            .Select(t => $"{t.c.Def.InternalName}={t.c.Value}"));
}
