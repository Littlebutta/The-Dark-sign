using System.Text;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>One DS3 spell (sorcery, miracle or pyromancy) and the Elden Ring rows it becomes.</summary>
/// <param name="School">DS3 Magic.ezStateBehaviorType: 0 sorcery, 1 miracle, 2 pyromancy.</param>
/// <param name="CastType">DS3 Magic.refType: the cast animations it plays (a00 400TT / 403TT / 420TT / 423TT).</param>
public sealed record SpellPlan(int Ds3Id, int NewId, string Name, int School, int CastType, int Ds3IconId, int NewIconId)
{
    /// <summary>Elden Ring has sorceries and incantations only: miracles and pyromancies are cast as incantations
    /// (Elden Ring's own fire incantations, Catch Flame / Flame Sling, are incantations too).</summary>
    public bool Sorcery => School == 0;
    public string SchoolName => School switch { 0 => "sorcery", 1 => "miracle", 2 => "pyromancy", _ => $"school {School}" };
}

/// <summary>
/// Ports DS3's sorceries, miracles and pyromancies as Elden Ring sorceries and incantations: a Magic row and an
/// EquipParamGoods row for each, their projectiles (Bullet), buffs (SpEffect) and swings (behaviour -> attack) through
/// the same ports the weapons use, their cast effects, names and icons. The cast animations are DS3's own: every DS3
/// cast type becomes an Elden Ring cast type of its own (MovesetPort.Spells.cs), because DS3's Magic rows name their
/// projectiles by slot and only DS3's animations fire those slots at the right time.
///
/// Field layout: DS3's MagicParam is Elden Ring's with fewer reference slots (Paramdex's DS3 names are off by a few
/// fields; they are read by name here only where the values were checked against the game: refCategory1-4 = 0
/// behaviour, 1 bullet, 2 SpEffect, as Elden Ring; refIdFpCost/SpCost1-4 = each slot's FP and stamina; CastSfx1-3 =
/// Elden Ring's castSfxId / fireSfxId / effectSfxId). Elden Ring's refCategory 0 names an attack (AtkParam_Pc) where
/// DS3's names a behaviour row: the row is followed to what it names.
/// </summary>
public static class SpellPort
{
    /// <summary>Elden Ring's Magic and goods IDs stop at 2,1xx,xxx (none in 3,000,000-3,999,999, checked on the
    /// 1.16 regulation), and DS3's player spells are multiples of 1000 below 5,000,000, so each gets 3,000,000 + its
    /// DS3 ID / 1000 (Soul Arrow 1300000 -> 3001300) in both params.</summary>
    public const int FirstNewId = 3_000_000;

    /// <summary>Icon IDs for the ported spells (the item ports share 50000-56999: weapons 50000+, goods 51000-52999,
    /// rings 53000-53499, armour 53500-55999, spells 56000-56999).</summary>
    public const int FirstIconId = 56_000, LastIconId = 56_999;

    /// <summary>DS3 rows from 5,000,000 are enemy copies of the player's spells (Soul Arrow 1300000 = 5300000).</summary>
    private const int Ds3PlayerSpellEnd = 5_000_000;

    public static int NewId(int ds3Id) => FirstNewId + ds3Id / 1000;

    /// <summary>The DS3 spells a player can own: a Magic row with a goods row of the same ID and a name.</summary>
    public static List<SpellPlan> Plan(ParamStore ds3, ParamStore er, IReadOnlyDictionary<int, string> ds3Names)
    {
        var magic = ds3.Get("Magic") ?? throw new InvalidDataException("DS3 has no Magic param");
        var goods = ds3.Get("EquipParamGoods")!;
        var erMagic = er.Get("Magic")!;
        var erGoods = er.Get("EquipParamGoods")!;
        var plans = new List<SpellPlan>();
        var icons = new Dictionary<int, int>();
        foreach (var row in magic.Rows.Where(r => r.ID > 0 && r.ID < Ds3PlayerSpellEnd && r.ID % 1000 == 0).OrderBy(r => r.ID))
        {
            if (goods[row.ID] is null)
                continue;
            var name = ds3Names.GetValueOrDefault(row.ID) ?? row.Name;
            if (string.IsNullOrWhiteSpace(name))
                continue;
            int newId = NewId(row.ID);
            if (erMagic[newId] is not null || erGoods[newId] is not null)
            {
                Console.WriteLine($"spells: {name} (DS3 {row.ID}) skipped: Elden Ring already has Magic/goods {newId}");
                continue;
            }
            int ds3Icon = ParamDefaults.Int(row, "iconId");
            int newIcon = 0;
            if (ds3Icon > 0 && !icons.TryGetValue(ds3Icon, out newIcon))
            {
                newIcon = FirstIconId + icons.Count;
                if (newIcon > LastIconId)
                    newIcon = 0;
                else
                    icons[ds3Icon] = newIcon;
            }
            plans.Add(new SpellPlan(row.ID, newId, name.Trim(), ParamDefaults.Int(row, "ezStateBehaviorType"), ParamDefaults.Int(row, "refType"),
                ds3Icon, newIcon));
        }
        Console.WriteLine($"spells: {plans.Count} DS3 spells to port ({plans.Count(p => p.School == 0)} sorceries, {plans.Count(p => p.School == 1)} miracles, " +
                          $"{plans.Count(p => p.School == 2)} pyromancies) over {plans.Select(p => p.CastType).Distinct().Count()} DS3 cast types");
        return plans;
    }

    /// <summary>
    /// The spells for Kalé's interim lineup (ShopPort; DS3's own spell sellers aren't ported yet): Elden Ring
    /// ShopLineupParam equipType 3 = goods, price from DS3's own shops where one sells the spell (Orbeck, Cornyx,
    /// Irina, Karla...), else 20x its sell value, kept in Elden Ring's range.
    /// </summary>
    public static List<(int Id, byte EquipType, int Price)> ShopEntries(ParamStore ds3)
    {
        // Sold before the rows exist (they come with the moveset port, or Commands' fallback after it).
        var ds3Shops = ds3.Get("ShopLineupParam");
        var goods = ds3.Get("EquipParamGoods")!;
        var prices = (ds3Shops?.Rows ?? []).Where(r => ParamDefaults.Int(r, "equipType") == 3 && ParamDefaults.Int(r, "value") > 0)
            .GroupBy(r => ParamDefaults.Int(r, "equipId")).ToDictionary(g => g.Key, g => g.Min(r => ParamDefaults.Int(r, "value")));
        return Planned.Select(p => (p.NewId, (byte)3, prices.TryGetValue(p.Ds3Id, out var price) ? price
            : Math.Clamp((goods[p.Ds3Id] is { } g ? ParamDefaults.Int(g, "sellValue") : 0) * 20, 1000, 30000) / 100 * 100)).ToList();
    }

    /// <summary>The icons the plans need, one per DS3 icon.</summary>
    public static List<IconPort.Entry> Icons(IEnumerable<SpellPlan> plans) =>
        plans.Where(p => p.NewIconId > 0).GroupBy(p => p.NewIconId).Select(g => new IconPort.Entry(g.First().Ds3IconId, g.Key)).ToList();

    /// <summary>The spells planned by this build's item step; MovesetPort adds their rows once their bullets, effects
    /// and cast animations are ported (empty when the step didn't run).</summary>
    public static IReadOnlyList<SpellPlan> Planned { get; private set; } = [];

    /// <summary>Whether this build's moveset port added the planned spells' rows (Commands adds them without cast
    /// animations when it failed, so the items the text, icons and lots name exist).</summary>
    public static bool Applied { get; set; }

    /// <summary>
    /// The item step (ItemPorts.Steps): plans the spells and adds their icons, text (name, short and long
    /// description from DS3's magic text 魔法名 / 魔法説明 / 魔法うんちく, into Elden Ring's goods text) and item-list
    /// names. Their rows come later, in MovesetPort, which ports their bullets and cast animations.
    /// </summary>
    public static void Step(ItemPortRun run)
    {
        Planned = [];
        var names = ItemText.Load(run.Ds3Archives, "MagicName");
        var plans = Plan(run.Ds3, run.Er, names);
        var info = ItemText.Load(run.Ds3Archives, "MagicInfo");
        var caption = ItemText.Load(run.Ds3Archives, "MagicCaption");
        run.Icons.AddRange(Icons(plans));
        foreach (var p in plans)
        {
            run.AddText("GoodsName_dlc02", p.NewId, p.Name);
            run.AddText("GoodsInfo_dlc02", p.NewId, info.GetValueOrDefault(p.Ds3Id));
            run.AddText("GoodsCaption_dlc02", p.NewId, caption.GetValueOrDefault(p.Ds3Id));
            run.Ported(Enemies.DropPort.Kind.Goods, p.Ds3Id, p.NewId, p.Name);
        }
        Planned = plans;
    }

    /// <summary>
    /// What a DS3 spell's references lead to, for the effect port to convert first: bullets, SpEffects and the
    /// behaviour rows' targets, plus its cast effects (CastSfx1-3).
    /// </summary>
    public static IEnumerable<int> CastEffects(ParamStore ds3, IEnumerable<SpellPlan> plans)
    {
        var magic = ds3.Get("Magic")!;
        foreach (var p in plans)
            for (int k = 1; k <= 3; k++)
                if (ParamDefaults.Int(magic[p.Ds3Id]!, $"CastSfx{k}") is > 0 and var fxr)
                    yield return fxr;
    }

    /// <summary>The DS3 reference slots of a spell: (slot 1-4, category, DS3 ID, FP, stamina).</summary>
    public static List<(int Slot, int Category, int Id, int Fp, int Sp)> Refs(PARAM.Row ds3Magic) =>
        Enumerable.Range(1, 4).Select(k => (k, ParamDefaults.Int(ds3Magic, $"refCategory{k}"), ParamDefaults.Int(ds3Magic, $"refId{k}"),
            ParamDefaults.Int(ds3Magic, $"refIdFpCost{k}"), ParamDefaults.Int(ds3Magic, $"refIdSpCost{k}"))).ToList();

    /// <summary>Adds the bullets and SpEffects a spell reaches to the effect walker (behaviour rows are followed).</summary>
    public static void AddRefs(Ds3EffectRefs refs, ParamStore ds3, IEnumerable<SpellPlan> plans)
    {
        var magic = ds3.Get("Magic")!;
        var behaviors = ds3.Get("BehaviorParam_PC")!;
        var bullets = ds3.Get("Bullet");
        foreach (var p in plans)
            foreach (var (_, category, id, _, _) in Refs(magic[p.Ds3Id]!))
            {
                if (id <= 0)
                    continue;
                var (kind, target) = category == 0 && behaviors[id] is { } b
                    ? (ParamDefaults.Int(b, "refType"), ParamDefaults.Int(b, "refId"))
                    : (category, id);
                if (kind == 1 && bullets?[target] is not null)
                    refs.AddBullet(target);
                else if (kind == 2)
                    refs.AddSpEffect(target);
            }
    }

    /// <summary>The cost rule: Elden Ring charges a spell's mp/stamina when a slot whose consumeType is 0 fires,
    /// mp_charge/stamina_charge for consumeType 1, nothing for 2 (inferred from vanilla rows: Glintstone Pebble's
    /// second bullet 10400099 is free, consumeType2 = 2). DS3 gives each slot its own cost: the first slot with a
    /// cost is the main one, a slot with another cost takes the charge pair, a slot with none is free.</summary>
    public static (int Mp, int Sp, int MpCharge, int SpCharge, int[] Consume) Costs(IReadOnlyList<(int Slot, int Category, int Id, int Fp, int Sp)> refs)
    {
        var main = refs.FirstOrDefault(r => r.Id > 0 && (r.Fp > 0 || r.Sp > 0));
        (int Fp, int Sp)? charge = null;
        var consume = new int[refs.Count];
        for (int i = 0; i < refs.Count; i++)
        {
            var r = refs[i];
            if (r.Fp == 0 && r.Sp == 0)
                consume[i] = 2;
            else if (r.Fp == main.Fp && r.Sp == main.Sp)
                consume[i] = 0;
            else if (charge is null || charge == (r.Fp, r.Sp))
            {
                charge = (r.Fp, r.Sp);
                consume[i] = 1;
            }
            else
                consume[i] = 0; // a third distinct cost: Elden Ring has no field for it, it costs the main one
        }
        return (main.Fp, main.Sp, charge?.Fp ?? 0, charge?.Sp ?? 0, consume);
    }

    /// <summary>
    /// Adds the Magic and goods rows. <paramref name="castType"/> gives the Elden Ring cast type built for a DS3 one
    /// (null: none built, the spell plays its template's cast). <paramref name="behaviourTarget"/> ports what a DS3
    /// behaviour row names and returns (Elden Ring category, ID); <paramref name="bullet"/> and
    /// <paramref name="effect"/> port a DS3 bullet / SpEffect (-1 when they can't).
    /// </summary>
    public static Report Apply(ParamStore er, ParamStore ds3, IReadOnlyList<SpellPlan> plans, Func<int, int?> castType,
        Func<int, (int Category, int Id)> behaviourTarget, Func<int, int> bullet, Func<int, int> effect, IReadOnlyDictionary<int, int> fxr)
    {
        var magic = ds3.Get("Magic")!;
        var ds3Goods = ds3.Get("EquipParamGoods")!;
        var erMagic = er.Get("Magic")!;
        var erGoods = er.Get("EquipParamGoods")!;
        var report = new Report();
        // Templates: Glintstone Pebble and Heal, the first spell of each kind in Elden Ring.
        var magicTemplate = new Dictionary<bool, PARAM.Row>
        {
            [true] = erMagic[4000] ?? erMagic.Rows.First(r => ParamDefaults.Int(r, "ezStateBehaviorType") == 0 && r.ID > 0),
            [false] = erMagic[6421] ?? erMagic.Rows.First(r => ParamDefaults.Int(r, "ezStateBehaviorType") == 1 && r.ID > 0),
        };
        var goodsTemplate = new Dictionary<bool, PARAM.Row>
        {
            [true] = erGoods[magicTemplate[true].ID] ?? erGoods.Rows.First(r => ParamDefaults.Int(r, "goodsType") == 5),
            [false] = erGoods[magicTemplate[false].ID] ?? erGoods.Rows.First(r => ParamDefaults.Int(r, "goodsType") == 18),
        };
        int sortIndex = 0;
        foreach (var p in plans)
        {
            var source = magic[p.Ds3Id]!;
            var template = magicTemplate[p.Sorcery];
            var row = Copy(template, p.NewId, $"[DS3 {p.SchoolName}] {p.Name}", erMagic);
            var refs = Refs(source);
            var notes = new List<string>();
            // Requirements and the FP / stamina cost.
            foreach (var f in new[] { "requirementIntellect", "requirementFaith", "slotLength", "analogDexterityMin", "analogDexterityMax", "overDexterity" })
                ParamDefaults.Copy(source, f, row, f);
            var (mp, sp, mpCharge, spCharge, consume) = Costs(refs);
            ParamDefaults.Set(row, "mp", mp);
            ParamDefaults.Set(row, "stamina", sp);
            ParamDefaults.Set(row, "mp_charge", mpCharge);
            ParamDefaults.Set(row, "stamina_charge", spCharge);
            // What the spell counts as for effects that raise one kind of attack: 3 sorcery, 4 miracle, 10 pyromancy, the same in both
            // games (no spell of Elden Ring's own is a 10, but its program and its "all attacks" talismans still know it). A
            // pyromancy is cast like an incantation and counts as a pyromancy (Great Swamp Ring, not Morne's Ring).
            ParamDefaults.Copy(source, "spEffectCategory", row, "spEffectCategory");
            ParamDefaults.Set(row, "sortId", (p.Sorcery ? 4900 : 6900) + sortIndex++);
            ParamDefaults.Set(row, "iconId", p.NewIconId > 0 ? p.NewIconId : ParamDefaults.Int(template, "iconId"));
            // The cast animations: DS3's own, as an Elden Ring cast type of their own.
            var cast = castType(p.CastType);
            if (cast is { } type)
                ParamDefaults.Set(row, "refType", type);
            else
                notes.Add($"no cast type built for DS3 type {p.CastType}, plays {template.Name}'s cast");
            // Every Elden Ring slot is cleared first, then DS3's four are filled.
            for (int k = 1; k <= 10; k++)
            {
                ParamDefaults.Set(row, $"refCategory{k}", 0);
                ParamDefaults.Set(row, $"refId{k}", -1);
                ParamDefaults.Set(row, $"consumeType{k}", 0);
            }
            int ported = 0, wanted = 0;
            for (int i = 0; i < refs.Count; i++)
            {
                var (slot, category, id, _, _) = refs[i];
                if (id <= 0)
                    continue;
                wanted++;
                var (erCategory, erId) = category switch
                {
                    0 => behaviourTarget(id),
                    1 => (1, bullet(id)),
                    2 => (2, effect(id)),
                    _ => (category, -1),
                };
                if (erId <= 0)
                {
                    notes.Add($"slot {slot}: DS3 {(category switch { 0 => "behaviour", 1 => "bullet", 2 => "SpEffect", _ => $"category {category}" })} {id} not ported");
                    continue;
                }
                ParamDefaults.Set(row, $"refCategory{slot}", erCategory);
                ParamDefaults.Set(row, $"refId{slot}", erId);
                ParamDefaults.Set(row, $"consumeType{slot}", consume[i]);
                ported++;
            }
            // The effects the cast plays on the catalyst and body.
            string[] sfxFields = ["castSfxId", "fireSfxId", "effectSfxId"];
            for (int k = 0; k < 3; k++)
            {
                int ds3Fxr = ParamDefaults.Int(source, $"CastSfx{k + 1}");
                ParamDefaults.Set(row, sfxFields[k], ds3Fxr > 0 && fxr.TryGetValue(ds3Fxr, out var converted) ? converted : -1);
                if (ds3Fxr > 0 && !fxr.ContainsKey(ds3Fxr))
                    notes.Add($"cast effect {ds3Fxr} not converted");
            }
            // Replacement spells (DS3's covenant variants of Lifehunt Scythe / Dorris Swarm) have no Elden Ring use.
            for (int k = 1; k <= 4; k++)
                ParamDefaults.Set(row, $"ReplacementMagic{k}", -1);
            erMagic.Rows.Add(row);

            var goods = Copy(goodsTemplate[p.Sorcery], p.NewId, $"[DS3 {p.SchoolName}] {p.Name}", erGoods);
            ParamDefaults.Set(goods, "iconId", p.NewIconId > 0 ? p.NewIconId : ParamDefaults.Int(goodsTemplate[p.Sorcery], "iconId"));
            ParamDefaults.Set(goods, "sortId", ParamDefaults.Int(goodsTemplate[p.Sorcery], "sortId") + 9000 + sortIndex);
            if (ds3Goods[p.Ds3Id] is { } ds3Good)
            {
                ParamDefaults.Copy(ds3Good, "sellValue", goods, "sellValue");
                ParamDefaults.Copy(ds3Good, "sellValue", goods, "saleValue");
            }
            erGoods.Rows.Add(goods);
            report.Lines.Add($"{p.Ds3Id}\t{p.NewId}\t{p.Name}\t{p.SchoolName}\t{p.CastType}\t{(cast?.ToString() ?? "-")}\t{mp}/{sp}" +
                             $"{(mpCharge + spCharge > 0 ? $" charge {mpCharge}/{spCharge}" : "")}\t{ported}/{wanted}\t{string.Join("; ", notes)}");
            if (ported == wanted && cast is not null)
                report.Complete++;
        }
        erMagic.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        erGoods.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        report.Count = plans.Count;
        return report;
    }

    public sealed class Report
    {
        public int Count, Complete;
        public List<string> Lines { get; } = [];

        public string Summary => $"spells: {Count} DS3 spells added as Elden Ring Magic + goods rows, {Complete} with every reference ported and DS3's cast animations";

        public void Write(PorterContext ctx)
        {
            var path = ctx.WorkPath("reports", "spells.tsv");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllLines(path, ["DS3 ID\tnew ID\tname\tschool\tDS3 cast type\tER cast type\tFP/stamina\trefs ported\tnotes", .. Lines], new UTF8Encoding(false));
            Console.WriteLine($"{Summary}; per spell: {path}");
        }
    }

    private static PARAM.Row Copy(PARAM.Row source, int id, string name, PARAM param)
    {
        var row = new PARAM.Row(id, name, param.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = source.Cells[i].Value is byte[] b ? b.Clone() : source.Cells[i].Value;
        return row;
    }

    /// <summary>
    /// Dry run on the two regulations alone (no archives: Paramdex row names stand in for the text, no cast
    /// animations, no effects): plans the spells, adds their rows with the same bullet / SpEffect / attack ports the
    /// build uses, writes Work\reports\spells.tsv. Nothing is saved to the mod.
    /// </summary>
    public static int DryRun(PorterContext ctx)
    {
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3);
        var er = ctx.LoadParams(PorterGame.EldenRing);
        var plans = Plan(ds3, er, new Dictionary<int, string>());
        var effects = new SpEffectPort(er, ds3);
        var attacks = new AttackParamPort(er, ds3) { Effects = effects };
        var bullets = attacks.Bullets = new BulletPort(er, ds3, effects, attacks.PortBulletAttack);
        var report = Apply(er, ds3, plans, _ => null, attacks.PortBehaviorTarget, bullets.Port, id => effects.Port(id), new Dictionary<int, int>());
        report.Write(ctx);
        Console.WriteLine($"bullets: {bullets.Summary}; attacks: {attacks.Summary}; effects: {effects.Summary}");
        foreach (var line in report.Lines.Where(l => l.Split('\t')[7] is var r && r.Split('/') is [var a, var b] && a != b))
            Console.WriteLine($"  incomplete: {line}");
        return 0;
    }

    /// <summary>Offline checks of the ID and cost rules.</summary>
    public static int SelfTest()
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
            if (!ok)
                failures++;
        }
        Check(NewId(1300000) == 3001300, "Soul Arrow 1300000 -> 3001300");
        Check(NewId(4_999_000) < 4_000_000, "every DS3 player spell stays below 4,000,000");
        // Soul Greatsword: right- and left-hand swings cost the same, both are the main cost.
        var sgs = Costs([(1, 0, 201374000, 23, 40), (2, 0, 201374100, 23, 40), (3, 0, -1, 0, 0), (4, 0, -1, 0, 0)]);
        Check(sgs is { Mp: 23, Sp: 40, MpCharge: 0 } && sgs.Consume[0] == 0 && sgs.Consume[1] == 0, "Soul Greatsword: both hands pay 23 FP");
        // Firestorm: the cast pays 2 FP / 95 stamina, the pillars 10 FP: a second cost goes to the charge pair.
        var fs = Costs([(1, 1, 12403000, 2, 95), (2, 1, 12403500, 10, 0), (3, 0, -1, 0, 0), (4, 0, -1, 0, 0)]);
        Check(fs is { Mp: 2, Sp: 95, MpCharge: 10, SpCharge: 0 } && fs.Consume[1] == 1, "Firestorm: pillars pay the charge cost");
        // Crystal Hail: the second bullet costs nothing.
        var ch = Costs([(1, 1, 11373000, 19, 25), (2, 1, 11373300, 0, 0), (3, 0, -1, 0, 0), (4, 0, -1, 0, 0)]);
        Check(ch.Consume[1] == 2, "Crystal Hail: free second bullet");
        // White Dragon Breath: slot 1 names nothing but carries the cost; the main cost still comes from it.
        var wdb = Costs([(1, 1, -1, 25, 50), (2, 1, 11370000, 25, 50), (3, 0, -1, 0, 0), (4, 0, -1, 0, 0)]);
        Check(wdb is { Mp: 25, Sp: 50 } && wdb.Consume[1] == 0, "White Dragon Breath: the bullet pays the main cost");
        Console.WriteLine(failures == 0 ? "spell selftest: all passed" : $"spell selftest: {failures} failed");
        return failures == 0 ? 0 : 1;
    }
}
