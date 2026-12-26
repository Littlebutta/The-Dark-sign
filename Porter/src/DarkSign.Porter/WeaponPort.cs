using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>One DS3 weapon and what the port does with it.</summary>
public sealed record WeaponPlan(
    int Ds3Id, string Name, int MotionCategory, int? TemplateId, string? TemplateName, int? NewId, int? NewModelId,
    string Status);

/// <summary>
/// Ports DS3 weapons and shields into Elden Ring's EquipParamWeapon. Each DS3 weapon becomes a copy of the Elden
/// Ring weapon of the same moveset class (its template), with DS3's damage, scaling, requirements, weight and
/// guarding carried over, and the template's affinity rows (Heavy, Keen, ...) scaled to match.
/// </summary>
public static class WeaponPort
{
    // New weapons use base IDs from 80,000,000 up in steps of 10,000; Elden Ring's own stop below 70,000,000.
    public const int FirstNewId = 80_000_000;
    // New weapon models are wp_a_9000 and up; Elden Ring's weapon models stop well below that.
    public const int FirstNewModelId = 9000;
    // Ported icons are 50000 and up. Elden Ring's item sheets stop at 40824, but character creation uses 41000-41603
    // (04_050_chrmake_icongrid.gfx), and icon IDs are 16-bit, so they must stay below 65536.
    public const int FirstNewIconId = 50000;

    public static int NewIconId(WeaponPlan plan) => FirstNewIconId + plan.NewModelId!.Value - FirstNewModelId;

    // DS3 motion categories Elden Ring files under a different number.
    private static readonly Dictionary<int, int> MotionRemap = new() { [49] = 21 /* torch */ };

    // DS3's params file some weapon types together that Elden Ring keeps apart: its reapers share the halberds'
    // category, curved greatswords the curved swords', claws the fists'. DS3's own menus (and its wikis) name the
    // type, so these weapons go to the Elden Ring class of that name instead.
    private static readonly Dictionary<string, int> TypeByName = new(StringComparer.OrdinalIgnoreCase)
    {
        // Reapers -> Elden Ring Reaper (motion 50)
        ["Great Scythe"] = 50, ["Friede's Great Scythe"] = 50, ["Pontiff Knight Great Scythe"] = 50, ["Great Corvian Scythe"] = 50,
        // Curved Greatswords -> Elden Ring Curved Greatsword (motion 40)
        ["Carthus Curved Greatsword"] = 40, ["Exile Greatsword"] = 40, ["Old Wolf Curved Sword"] = 40,
        ["Harald Curved Greatsword"] = 40, ["Murakumo"] = 40,
        // Claws -> Elden Ring Claw (motion 22)
        ["Claw"] = 22, ["Manikin Claws"] = 22, ["Crow Talons"] = 22,
    };

    // DS3 field -> Elden Ring field, for stats that carry over as-is (same meaning, same units).
    private static readonly (string Ds3, string Er)[] StatFields =
    [
        ("atkBasePhysics", "attackBasePhysics"), ("atkBaseMagic", "attackBaseMagic"), ("atkBaseFire", "attackBaseFire"),
        ("atkBaseThunder", "attackBaseThunder"), ("atkBaseDark", "attackBaseDark"), ("atkBaseStamina", "attackBaseStamina"),
        ("correctStrength", "correctStrength"), ("correctAgility", "correctAgility"), ("corretMagic", "correctMagic"),
        ("corretFaith", "correctFaith"), ("correctLuck", "correctLuck"),
        ("properStrength", "properStrength"), ("properAgility", "properAgility"), ("properMagic", "properMagic"),
        ("properFaith", "properFaith"),
        ("weight", "weight"),
        ("physGuardCutRate", "physGuardCutRate"), ("magGuardCutRate", "magGuardCutRate"),
        ("fireGuardCutRate", "fireGuardCutRate"), ("thunGuardCutRate", "thunGuardCutRate"),
        ("darkGuardCutRate", "darkGuardCutRate"), ("staminaGuardDef", "staminaGuardDef"),
        ("attackBaseParry", "attackBaseParry"), ("attackBaseRepel", "attackBaseRepel"),
        ("guardBaseRepel", "guardBaseRepel"), ("defenseBaseParry", "defenseBaseParry"),
        ("isNormalAttackType", "isNormalAttackType"), ("isBlowAttackType", "isBlowAttackType"),
        ("isSlashAttackType", "isSlashAttackType"), ("isThrustAttackType", "isThrustAttackType"),
    ];

    /// <summary>
    /// More fields both games' weapon params have with the same meaning (Paramdex DS3 EQUIP_PARAM_WEAPON_ST vs Elden
    /// Ring EquipParamWeapon, compared 2026-11-24), copied into every affinity row. Up to 1.0.6xx they stayed the Elden
    /// Ring template's: a ported weapon broke poise, critted, parried, guarded and sounded on hit and on block like the
    /// Elden Ring weapon it was built on. The template keeps what the port chose it for: class, motion and guard
    /// categories, hand slots, reinforcement and affinity rows, IDs, effects and inventory flags.
    /// </summary>
    internal static readonly (string Ds3, string Er)[] SharedFields =
    [
        ("weaponWeightRate", "weaponWeightRate"), ("attackThrowEscape", "attackThrowEscape"), ("parryDamageLife", "parryDamageLife"),
        ("saWeaponDamage", "saWeaponDamage"), ("saDurability", "saDurability"), ("guardAngle", "guardAngle"),
        // How far a swing goes on through a hit, and whether it does without any poise from the armour (PoisePort).
        ("Unk12", "toughnessCorrectRate"), ("Unk13", "isValidTough_ProtSADmg"),
        ("throwAtkRate", "throwAtkRate"), ("bowDistRate", "bowDistRate"),
        // What sounds and what flies off when it blocks. The second is the field Paramdex calls Unk6 (0x106, four bytes
        // before Elden Ring's, as its neighbours are): 100 metal, 104 a metal shield, 105 a wooden one. defSfxMaterial
        // (0xE7) is 0 on all 2,515 weapons, and Elden Ring's row 0 is no material: ported weapons blocked without sparks.
        ("defMaterial", "defSeMaterial1"), ("Unk6", "defSfxMaterial1"), ("overStrength", "overStrength"),
        ("guardCutCancelRate", "guardCutCancelRate"), ("guardLevel", "guardLevel"),
        ("slashGuardCutRate", "slashGuardCutRate"), ("blowGuardCutRate", "blowGuardCutRate"), ("thrustGuardCutRate", "thrustGuardCutRate"),
        ("poisonGuardResist", "poisonGuardResist"), ("bloodGuardResist", "bloodGuardResist"), ("curseGuardResist", "curseGuardResist"),
        ("enableGuard", "enableGuard"), ("enableParry", "enableParry"), ("enableMagic", "enableMagic"), ("enableMiracle", "enableMiracle"),
        ("enableVowMagic", "enableVowMagic"), ("isEnhance", "isEnhance"), ("isVersusGhostWep", "isVersusGhostWep"),
        ("isDragonSlayer", "isDragonSlayer"),
        // DS3's row is Elden Ring's row four bytes earlier from here on, so its unnamed fields are named by their place;
        // the weapons both games have hold the same values there. How well a block holds off toxic (Elden Ring's scarlet
        // rot) and frost, the kind of collision of each of the weapon's two models, and which of its models take the
        // colour of a phantom's body (the second one too on DS3's paired weapons).
        ("toxicGuardResist", "diseaseGuardResist"), ("Unk31", "freezeGuardResist"),
        ("Unk8", "wepCollidableType0"), ("Unk9", "wepCollidableType1"),
        ("WepSpMask4", "isSoulParamIdChange_model0"), ("WepSpMask5", "isSoulParamIdChange_model1"),
        ("WepSpMask6", "isSoulParamIdChange_model2"), ("WepSpMask7", "isSoulParamIdChange_model3"),
    ];

    /// <summary>
    /// What a swing's stamina cost is multiplied by, the weapon's own share of it. Both programs multiply the behaviour
    /// row's stamina by the wearer's effects (consumeStaminaRate) and by this field: DS3 1.15.2 at 0x6327CA and 0x880CEF
    /// (+0x1F0 of the row), Elden Ring 2.7.2 at 0x685800 (+0x1F4). The ported attacks have DS3's stamina, so with the
    /// template's share 142 of 245 weapons cost over a twentieth too much or too little.
    /// </summary>
    internal static readonly (string Ds3, string Er) StaminaRate = ("StaminaConsumeRate", "staminaConsumptionRate");

    /// <summary>
    /// Elden Ring's damage rates against each kind of enemy, with DS3's rate for the kind DS3's characters have there
    /// (Enemies.ChrPort.Ds3NpcRenames): the Black Knights' weapons against demons, Blessed ones against the reanimated,
    /// the Hollowslayer against hollows, Farron's greatswords against the Abyss's. C and D are Elden Ring's dragons, which
    /// DS3 has no rate for (1, not the template's).
    /// </summary>
    internal static readonly (string? Ds3, string Er)[] WeakRates =
    [
        ("antiDemonDamageRate", "weakA_DamageRate"), ("antUndeadDamageRate", "weakB_DamageRate"), (null, "weakC_DamageRate"),
        (null, "weakD_DamageRate"), ("antAbyssalDamageRate", "weakE_DamageRate"), ("antHollowDamageRate", "weakF_DamageRate"),
    ];

    /// <summary>Copies <see cref="SharedFields"/> and <see cref="WeakRates"/> from the DS3 row; returns fields copied.</summary>
    public static int CopyShared(PARAM.Row ds3, PARAM.Row er)
    {
        int copied = 0;
        foreach (var (from, to) in SharedFields)
            if (Field(ds3, from)?.Value is { } v and not byte[] && Field(er, to)?.Value is not (null or byte[]))
            {
                Set(er, to, Convert.ToDouble(v));
                copied++;
            }
        foreach (var (from, to) in WeakRates)
            if (Field(er, to) is { Value: float } cell)
                cell.Value = from is not null && Field(ds3, from)?.Value is float and > 0 and var rate ? rate : 1f;
        // Zero stands on rows no player holds (arrows, unused ones); on a weapon it would make every swing free.
        if (Field(ds3, StaminaRate.Ds3)?.Value is float and > 0 and var stamina && Field(er, StaminaRate.Er) is { } share)
        {
            share.Value = stamina;
            copied++;
        }
        // How long and wide a grease or a weapon spell burns on it: the size picks one of the enchant's effects.
        if (Field(er, "enchantSfxSize") is not null && Field(ds3, "Unk34") is not null)
            Set(er, "enchantSfxSize", VfxPort.ErEnchantSize(VfxPort.Ds3EnchantSize(ds3), Convert.ToInt32(Field(er, "enchantSfxSize")!.Value)));
        // A pyromancy flame casts pyromancies, which the spell port makes incantations (SpellPort: Elden Ring has
        // sorceries and incantations only), so it must cast incantations. DS3 marks a flame with enablePyromancy
        // (Pyromancy Flame 13400000: enablePyromancy 1, enableMiracle 0); Elden Ring's bit at that place,
        // enableSorcery, is set on no vanilla catalyst. 1.0.792 ported the flame with enableMiracle 0 and no other
        // catalyst bit (an earlier version of this rule read enableVowMagic, 0 on every DS3 flame), so it cast nothing.
        if (IsPyromancyCatalyst(ds3) && Field(er, "enableMiracle") is not null)
            Set(er, "enableMiracle", 1);
        return copied;
    }

    /// <summary>A DS3 pyromancy flame (or a catalyst that also casts pyromancies, the Sunless Talisman).</summary>
    public static bool IsPyromancyCatalyst(PARAM.Row ds3) => Field(ds3, "enablePyromancy")?.Value is { } v and not byte[] && Convert.ToInt32(v) != 0;

    // A field the def may not have (Paramdex names differ between versions): null instead of the indexer's throw.
    private static PARAM.Cell? Field(PARAM.Row row, string name) => row.Cells.FirstOrDefault(c => c.Def.InternalName == name);

    // Attack and scaling stats differ per affinity; these are scaled by DS3 / template rather than copied.
    private static readonly HashSet<string> ScaledFields =
    [
        "attackBasePhysics", "attackBaseMagic", "attackBaseFire", "attackBaseThunder", "attackBaseDark",
        "correctStrength", "correctAgility", "correctMagic", "correctFaith", "correctLuck",
    ];

    /// <summary>The status of a plan that is only DS3's look: see <see cref="Plan"/>.</summary>
    public const string Look = "look";

    /// <summary>The DS3 weapons (base IDs) DS3's people hold: every weapon slot of every CharaInitParam row.</summary>
    public static HashSet<int> HeldByPeople(PARAM? ds3CharaInit)
    {
        var held = new HashSet<int>();
        foreach (var row in ds3CharaInit?.Rows ?? [])
            foreach (var field in new[] { "equip_Wep_Right", "equip_Subwep_Right", "equip_Wep_Left", "equip_Subwep_Left" })
                if (row[field]?.Value is { } v && Convert.ToInt32(v) is > 0 and var id)
                    held.Add(id - id % 10000);
        return held;
    }

    /// <param name="heldByPeople">DS3 weapons DS3's people hold (<see cref="HeldByPeople"/>). One of these that is
    /// skipped because Elden Ring has a weapon of the same name (Bastard Sword, Estoc, Zweihander, Uchigatana...) still
    /// gets a plan of status <see cref="Look"/>: a copy of that Elden Ring weapon's row with DS3's model, which only
    /// DS3's people hold (PeopleArmour). Without it Hawkwood, Sirris, Siegward and others held Elden Ring's model of
    /// their weapon (1.0.501: "the weapons NPCs have don't seem to have ported models"). Look plans take their IDs
    /// after every ported weapon, so the ported weapons' IDs don't move.</param>
    public static List<WeaponPlan> Plan(PARAM ds3, PARAM er, IReadOnlyDictionary<int, string> ds3Names,
        IReadOnlyDictionary<int, string> erNames, IReadOnlySet<int>? heldByPeople = null)
    {
        var erTaken = erNames.Values.Select(ItemText.Normalize).ToHashSet();
        var templates = ChooseTemplates(er, erNames);
        var plans = new List<WeaponPlan>();
        int next = 0;
        // Never take a base ID block or a model ID Elden Ring (or a later patch / DLC) already uses: a clash would
        // overwrite or duplicate vanilla rows. The slots are skipped in order, so the IDs stay the same on every PC.
        var erBlocks = er.Rows.Select(r => r.ID / 10000).ToHashSet();
        var erModels = er.Rows.Select(r => Convert.ToInt32(r["equipModelId"].Value)).ToHashSet();
        bool Free(int slot) => !erBlocks.Contains((FirstNewId + slot * 10000) / 10000) && !erModels.Contains(FirstNewModelId + slot);

        foreach (var row in ds3.Rows.Where(r => r.ID > 0 && r.ID % 10000 == 0).OrderBy(r => r.ID))
        {
            int motion = Convert.ToInt32(row["wepmotionCategory"].Value);
            if (!ds3Names.TryGetValue(row.ID, out var name))
            {
                plans.Add(new(row.ID, row.Name ?? "", motion, null, null, null, null, "skip: no in-game name (unused)"));
                continue;
            }
            if (row.ID == 110000) // Fists: bare hands, which Elden Ring has as "Unarmed"
            {
                plans.Add(new(row.ID, name, motion, null, null, null, null, "skip: Elden Ring already has it"));
                continue;
            }
            if (motion == 0)
            {
                plans.Add(new(row.ID, name, motion, null, null, null, null, "skip: ammunition"));
                continue;
            }
            if (erTaken.Contains(ItemText.Normalize(name)))
            {
                plans.Add(new(row.ID, name, motion, null, null, null, null, "skip: Elden Ring already has it"));
                continue;
            }

            var erMotion = TypeByName.TryGetValue(name.Replace('\u2019', '\''), out var typed) ? typed : MotionRemap.GetValueOrDefault(motion, motion);
            var template = PickTemplate(templates, erMotion, row);
            if (template is null)
            {
                plans.Add(new(row.ID, name, motion, null, null, null, null, $"skip: no Elden Ring weapon class for motion {motion}"));
                continue;
            }
            while (!Free(next))
                next++;
            if (FirstNewIconId + next > ushort.MaxValue)
            {
                plans.Add(new(row.ID, name, motion, null, null, null, null, "skip: no free icon ID left"));
                continue;
            }
            plans.Add(new(row.ID, name, motion, template.ID, erNames.GetValueOrDefault(template.ID, template.Name),
                FirstNewId + next * 10000, FirstNewModelId + next, "port"));
            next++;
        }
        if (heldByPeople is { Count: > 0 })
        {
            // Elden Ring's weapon of each name: the plain (base) row with the lowest ID.
            var erByName = new Dictionary<string, int>();
            foreach (var row in er.Rows.Where(r => r.ID > 0 && r.ID % 10000 == 0).OrderBy(r => r.ID))
                if (erNames.TryGetValue(row.ID, out var erName) && ItemText.Normalize(erName) is { Length: > 0 } key)
                    erByName.TryAdd(key, row.ID);
            for (int i = 0; i < plans.Count; i++)
            {
                var plan = plans[i];
                if (plan.Status != "skip: Elden Ring already has it" || plan.Ds3Id == 110000 || !heldByPeople.Contains(plan.Ds3Id)
                    || !erByName.TryGetValue(ItemText.Normalize(plan.Name), out var same))
                    continue;
                while (!Free(next))
                    next++;
                plans[i] = plan with { TemplateId = same, TemplateName = erNames.GetValueOrDefault(same, plan.Name), NewId = FirstNewId + next * 10000, NewModelId = FirstNewModelId + next, Status = Look };
                next++;
            }
        }
        return plans;
    }

    /// <summary>The two-handed hold that means "two-handing doesn't change the grip" (shields, staffs, seals): Elden
    /// Ring's scripts read it to tell a weapon's guard from a shield's or a catalyst's, so it is never given or taken.</summary>
    private const int NoTwoHandGrip = 15;

    /// <summary>
    /// The hold a ported weapon stands, walks and runs in: wepmotionOneHandId and wepmotionBothHandId ("stay anim
    /// category", numbered alike in both games: 0 at the side, 2 a big weapon carried low, 3 resting on the shoulder,
    /// 10-16 the two-handed grips; Elden Ring's c0000.hks GetBaseCategory reads it for the idle and move poses).
    /// The row is a copy of its Elden Ring template, and a class's hold differs between the games: Elden Ring carries
    /// every scythe on the shoulder (3), DS3 carries its scythes upright at the side (0) and only its halberds on the
    /// shoulder. A DS3 scythe was therefore carried in a pose its model and its DS3 moves were never made for (Friede's
    /// Great Scythe's "funny walk", 2026-11-19; paired weapons got DS3's holds already, AbsorpPort). DS3's value is
    /// taken when an Elden Ring weapon uses that value too; the two-handed one only between weapon grips.
    /// Returns the DS3 hold to write for each field, or null to keep the template's.
    /// </summary>
    internal static (int? OneHand, int? BothHands) Ds3HoldFor(int ds3One, int ds3Both, int templateOne, int templateBoth, IReadOnlySet<int> erHolds)
    {
        int? one = ds3One != templateOne && erHolds.Contains(ds3One) ? ds3One : null;
        int? both = ds3Both != templateBoth && erHolds.Contains(ds3Both) && ds3Both >= 10 && ds3Both != NoTwoHandGrip && templateBoth != NoTwoHandGrip
            ? ds3Both : null;
        return (one, both);
    }

    /// <summary>Adds the planned weapons (and their affinity variants) to Elden Ring's EquipParamWeapon.</summary>
    public static int Apply(IEnumerable<WeaponPlan> plans, PARAM ds3, PARAM er, ScalingStats? stats = null, WeaponCurves? curves = null)
    {
        int added = 0;
        int rescaled = 0;
        var erById = er.Rows.ToDictionary(r => r.ID);
        // Holds Elden Ring's own weapons use (before the ported rows are added).
        var erHolds = er.Rows.SelectMany(r => new[] { r["wepmotionOneHandId"], r["wepmotionBothHandId"] })
            .Where(c => c is not null).Select(c => Convert.ToInt32(c!.Value)).ToHashSet();
        var holdNotes = new List<string>();
        foreach (var plan in plans.Where(p => p.Status == "port"))
        {
            var source = ds3[plan.Ds3Id]!;
            var templateBase = erById[plan.TemplateId!.Value];
            for (int offset = 0; offset < 10000; offset += 100)
            {
                if (!erById.TryGetValue(templateBase.ID + offset, out var templateRow))
                    continue;
                var row = new PARAM.Row(plan.NewId!.Value + offset, "", er.AppliedParamdef);
                for (int i = 0; i < row.Cells.Count; i++)
                    row.Cells[i].Value = templateRow.Cells[i].Value;

                foreach (var (ds3Field, erField) in StatFields)
                {
                    var value = Convert.ToDouble(source[ds3Field].Value);
                    if (offset != 0 && ScaledFields.Contains(erField))
                    {
                        var baseValue = Convert.ToDouble(templateBase[erField].Value);
                        var affinityValue = Convert.ToDouble(templateRow[erField].Value);
                        value = baseValue > 0 ? value * affinityValue / baseValue : affinityValue;
                    }
                    Set(row, erField, value);
                }

                CopyShared(source, row);
                HitKinds.Weapon(source, row, templateRow, templateBase);
                if (offset == 0)
                {
                    var kinds = stats?.KindsOf(source, row);
                    if (stats?.Weapon(source, row) == true)
                        rescaled++;
                    curves?.Standard(source, row, kinds);
                }
                else
                    curves?.Affinity(row);

                // References to the template's own rows (originEquipWep..originEquipWep25: the weapon an affinity or
                // reinforcement reverts to) follow the copy, else removing an affinity handed out the template weapon.
                foreach (var cell in row.Cells.Where(c => c.Def.InternalName.StartsWith("originEquipWep", StringComparison.Ordinal)))
                    if (cell.Value is int origin && origin >= templateBase.ID && origin < templateBase.ID + 10000)
                        cell.Value = plan.NewId!.Value + (origin - templateBase.ID);
                // DS3 has no arcane requirement; the template's would otherwise stay.
                if (row["properLuck"] is { } luck)
                    luck.Value = Convert.ChangeType(0, luck.Value!.GetType());
                // Status effects built into the template (a scythe's bleed) are Elden Ring's weapon, not the DS3 one:
                // a slot holding the same effect as the template's standard row is dropped; an affinity's own effect
                // (Blood, Cold, ...) differs from it and stays.
                foreach (var slot in new[] { "spEffectBehaviorId0", "spEffectBehaviorId1", "spEffectBehaviorId2" })
                    if (row[slot] is { } effect && Convert.ToInt32(templateBase[slot].Value) > 0
                        && Convert.ToInt32(effect.Value) == Convert.ToInt32(templateBase[slot].Value))
                        effect.Value = Convert.ChangeType(-1, effect.Value!.GetType());

                if (row["wepmotionOneHandId"] is { } oneHand && row["wepmotionBothHandId"] is { } bothHands
                    && source["wepmotionOneHandId"] is { } ds3One && source["wepmotionBothHandId"] is { } ds3Both)
                {
                    int templateOne = Convert.ToInt32(oneHand.Value), templateBoth = Convert.ToInt32(bothHands.Value);
                    var (one, both) = Ds3HoldFor(Convert.ToInt32(ds3One.Value), Convert.ToInt32(ds3Both.Value), templateOne, templateBoth, erHolds);
                    if (one is { } o)
                        oneHand.Value = Convert.ChangeType(o, oneHand.Value!.GetType());
                    if (both is { } b)
                        bothHands.Value = Convert.ChangeType(b, bothHands.Value!.GetType());
                    if (offset == 0 && (one ?? both) is not null)
                        holdNotes.Add($"{plan.Name} {templateOne}/{templateBoth} -> {one ?? templateOne}/{both ?? templateBoth}");
                }

                row["equipModelId"].Value = (ushort)plan.NewModelId!.Value;
                Set(row, "iconId", NewIconId(plan));
                row["sortId"].Value = 9_000_000 + plan.NewModelId.Value - FirstNewModelId;
                row["originEquipWep"].Value = plan.NewId.Value; // upgrades and affinities stay within the new weapon
                Set(row, "sellValue", Convert.ToDouble(source["sellValue"].Value));
                er.Rows.Add(row);
                added++;
            }
        }
        // Look-only weapons: Elden Ring's weapon of the same name, row for row, with DS3's model. Only the plain row:
        // nobody reinforces or infuses these, DS3's people hold them (PeopleArmour).
        var looks = new List<string>();
        foreach (var plan in plans.Where(p => p.Status == Look))
        {
            if (!erById.TryGetValue(plan.TemplateId!.Value, out var same))
                continue;
            var row = new PARAM.Row(plan.NewId!.Value, "", er.AppliedParamdef);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = same.Cells[i].Value;
            row["equipModelId"].Value = (ushort)plan.NewModelId!.Value;
            row["originEquipWep"].Value = plan.NewId.Value;
            er.Rows.Add(row);
            added++;
            looks.Add(plan.Name);
        }
        if (looks.Count > 0)
            Console.WriteLine($"weapons: {looks.Count} weapons Elden Ring has by name get a look-only copy with DS3's model for DS3's people: {string.Join(", ", looks)}");
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        Console.WriteLine($"weapons: {rescaled} weapons and catalysts scale each kind of damage with DS3's stats instead of their template's ({stats?.Added ?? 0} new AttackElementCorrectParam rows)");
        if (curves is not null)
            Console.WriteLine($"weapons: attributes give what they do in DS3 while a DS3 run is on ({curves.Added} curves of their own" + (curves.NoRoom > 0 ? $"; FAIL no number left for {curves.NoRoom}, which stay Elden Ring's)" : ")"));
        Console.WriteLine($"weapons: {holdNotes.Count} weapons stand and walk in DS3's hold instead of their template's (one-handed/two-handed): {string.Join("; ", holdNotes)}");
        return added;
    }

    // Stats are stored as different numeric types in the two games; convert to whatever the Elden Ring field holds.
    private static void Set(PARAM.Row row, string field, double value)
    {
        var cell = row[field];
        cell.Value = cell.Value switch
        {
            float => (float)value,
            byte => (byte)Math.Clamp(Math.Round(value), byte.MinValue, byte.MaxValue),
            sbyte => (sbyte)Math.Clamp(Math.Round(value), sbyte.MinValue, sbyte.MaxValue),
            ushort => (ushort)Math.Clamp(Math.Round(value), ushort.MinValue, ushort.MaxValue),
            short => (short)Math.Clamp(Math.Round(value), short.MinValue, short.MaxValue),
            uint => (uint)Math.Clamp(Math.Round(value), uint.MinValue, uint.MaxValue),
            int => (int)Math.Clamp(Math.Round(value), int.MinValue, int.MaxValue),
            _ => throw new InvalidDataException($"Unexpected type {cell.Value?.GetType()} for {field}"),
        };
    }

    /// <summary>
    /// For each Elden Ring motion category, the candidate templates: ordinary player weapons that have an
    /// in-game name, a full set of affinity rows, and no unique skill or effects of their own.
    /// </summary>
    private static Dictionary<int, List<PARAM.Row>> ChooseTemplates(PARAM er, IReadOnlyDictionary<int, string> erNames)
    {
        var ids = er.Rows.Select(r => r.ID).ToHashSet();
        return er.Rows
            .Where(r => r.ID > 0 && r.ID % 10000 == 0 && erNames.ContainsKey(r.ID) && !erNames[r.ID].StartsWith('['))
            .Where(r => Convert.ToInt32(r["residentSpEffectId"].Value) <= 0)
            .GroupBy(r => Convert.ToInt32(r["wepmotionCategory"].Value))
            .ToDictionary(g => g.Key, g =>
            {
                // A motion class can hold odd members (a pickaxe among greataxes), so prefer the class's most
                // common weapon type, then infusable weapons, then the lowest ID.
                var commonType = g.GroupBy(r => r["wepType"].Value).OrderByDescending(t => t.Count()).First().Key;
                return g.OrderByDescending(r => Equals(r["wepType"].Value, commonType))
                    .ThenByDescending(r => ids.Contains(r.ID + 100))
                    .ThenBy(r => r.ID)
                    .ToList();
            });
    }

    private static PARAM.Row? PickTemplate(Dictionary<int, List<PARAM.Row>> templates, int erMotion, PARAM.Row ds3Row)
    {
        if (!templates.TryGetValue(erMotion, out var candidates))
            return null;
        // Catalysts share one motion class; keep sorcery tools on staves and miracle/pyromancy tools on seals.
        if (erMotion == 41)
        {
            bool sorcery = Convert.ToBoolean(ds3Row["enableMagic"].Value);
            return candidates.FirstOrDefault(r => Convert.ToBoolean(r["enableMagic"].Value) == sorcery) ?? candidates[0];
        }
        // DS3 files small and medium shields together; light ones go to Elden Ring's small-shield class.
        if (erMotion == 48 && Convert.ToSingle(ds3Row["weight"].Value) >= 3.0f && templates.TryGetValue(49, out var medium))
            return medium[0];
        return candidates[0];
    }
}
