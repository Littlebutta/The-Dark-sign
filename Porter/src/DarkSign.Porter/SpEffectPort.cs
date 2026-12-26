using SoulsFormats;
using DarkSign.Porter.Enemies;

namespace DarkSign.Porter;

/// <summary>
/// Ports DS3 SpEffects (special effects) into Elden Ring under new IDs: the status a weapon builds up on hit (Friede's
/// frostbite, bleed, poison), the effects a weapon gives while equipped, and the buffs a DS3 weapon art casts.
/// DS3 and Elden Ring number their effects differently and name many fields differently, so a DS3 ID copied as is
/// named an unrelated Elden Ring effect (or none), which is why ported weapons had no status until now.
/// <list type="bullet">
/// <item>Status on hit: the new row is a copy of the Elden Ring row most Elden Ring weapons use for the same status
/// (so the game treats it exactly like its own bleed or frost), with DS3's buildup value. DS3's toxic becomes poison
/// (Elden Ring has no toxic).</item>
/// <item>Anything else (regeneration, attack buffs, damage cuts): a fresh row with DS3's values for the fields both
/// games share and mean the same, renamed where the names differ; other fields keep Elden Ring's defaults.</item>
/// </list>
/// Weapons build status up per upgrade level by adding ReinforceParamWeapon's spEffectId offsets to the row ID, so each
/// ported effect gets a block of 100 IDs: base + offset holds DS3's row at the same offset (or its base row).
/// Report: Work\reports\weapon-effects.tsv.
/// </summary>
public sealed class SpEffectPort
{
    /// <summary>What ported effects look like (SpEffectVfxParam rows); null when off or a game lacks the param.</summary>
    public VfxPort? Visuals { get; }

    private static readonly string[] Ds3VfxFields = [.. Enumerable.Range(0, 8).Select(k => $"EffectVfx{k}")];
    private static string ErVfxField(int k) => k == 0 ? "vfxId" : $"vfxId{k}";

    /// <summary>
    /// DS3 effects the ported maps' scripts set, clear or check (MapEvents.ScriptSpEffects) and the enemies' AI scripts ask
    /// about (AiPort.AskedEffects), set by port-weapons before the weapons are ported: a weapon effect that is only such a
    /// marker names the scripts' row (PortNew).
    /// </summary>
    public static IReadOnlySet<int> ScriptMarkers { get; set; } = new HashSet<int>();

    /// <summary>Those of them the enemies' AI scripts ask about.</summary>
    public static IReadOnlySet<int> AskedByAi { get; set; } = new HashSet<int>();

    /// <summary>First ID of the ported effects; each takes a block of 100.</summary>
    public const int FirstNewId = 690_000_000;

    private readonly PARAM _er, _ds3;
    private readonly Dictionary<int, int> _ported = new();
    private readonly HashSet<int> _inProgress = new();
    private readonly Dictionary<string, int> _statusTemplates;
    private readonly List<string> _report = ["DS3 effect\tDS3 name\tElden Ring effect\thow\tdetail"];
    private int _nextBlock;

    // DS3 status buildup field -> Elden Ring's.
    private static readonly (string Ds3, string Er)[] StatusFields =
    [
        ("registPoison", "poizonAttackPower"),
        ("registToxic", "poizonAttackPower"),
        ("registBlood", "bloodAttackPower"),
        ("registCurse", "curseAttackPower"),
        ("registFrost", "freezeAttackPower"),
    ];

    private static readonly string[] ErStatusFields =
        ["poizonAttackPower", "diseaseAttackPower", "bloodAttackPower", "curseAttackPower", "freezeAttackPower", "sleepAttackPower", "madnessAttackPower"];

    // Fields both games name the same and use the same way.
    private static readonly string[] SharedFields =
    [
        "effectEndurance", "motionInterval", "changeHpRate", "changeHpPoint", "changeMpRate", "changeMpPoint",
        "changeStaminaRate", "changeStaminaPoint", "maxHpRate", "maxMpRate", "haveSoulRate", "soulRate",
        // soul: runes given on use (DS3's soul items, boss souls; Elden Ring's golden runes do the same).
        "soul",
        "darkAttackPowerRate", "magicDamageCutRate", "fireDamageCutRate", "thunderDamageCutRate", "darkDamageCutRate",
        "slashDamageCutRate", "blowDamageCutRate", "thrustDamageCutRate", "neutralDamageCutRate", "guardStaminaCutRate",
        "staminaAttackRate", "hpRecoverRate", "staminaRecoverChangeSpeed", "mpRecoverChangeSpeed", "equipWeightChangeRate",
        "allItemWeightChangeRate", "wepParamChange", "effectTargetSelf", "effectTargetFriend", "effectTargetEnemy",
        "effectTargetPlayer", "effectTargetAI", "effectTargetLive", "effectTargetGhost", "effectTargetAttacker",
        "effectTargetOpposeTarget", "effectTargetFriendlyTarget", "effectTargetSelfTarget",
    ];

    // DS3 name -> Elden Ring name, same meaning.
    private static readonly (string Ds3, string Er)[] RenamedFields =
    [
        ("physAtkRate", "physicsAttackRate"), ("magicAtkRate", "magicAttackRate"), ("fireAtkRate", "fireAttackRate"),
        ("thunderAtkRate", "thunderAttackRate"), ("physAtkPowerRate", "physicsAttackPowerRate"),
        ("magicAtkPowerRate", "magicAttackPowerRate"), ("fireAtkPowerRate", "fireAttackPowerRate"),
        ("thunderAtkPowerRate", "thunderAttackPowerRate"), ("physAtkPower", "physicsAttackPower"),
        ("magicAtkPower", "magicAttackPower"), ("fireAtkPower", "fireAttackPower"), ("thunderAtkPower", "thunderAttackPower"),
        ("darkAtkPower", "darkAttackPower"),
        // The poise damage taken: Elden Ring's Bull-Goat's Talisman raises poise with it (0.75). DS3 gives it to the Wolf Rings
        // (0.96 to 0.91), two weapons' own effects (0.85: the Lothric Knight Long Spear's 130090900 and 130220700) and its bosses. Up
        // to PR #529 only enemies' effects took it, so a Wolf Ring had nothing to give and was left out.
        ("poiseRate", "toughnessDamageCutRate"),
    ];

    // Effects that start other effects: ported too, so the chain stays DS3's.
    private static readonly (string Ds3, string Er)[] ChainFields =
    [
        ("replaceSpEffectId", "replaceSpEffectId"), ("cycleOccurenceSpEffectId", "cycleOccurrenceSpEffectId"),
        ("atkOccurenceSpEffectId", "atkOccurrenceSpEffectId"),
        // On every enemy killed: the Rings of the Evil Eye, the Executioner's Greatsword, Arstor's Spear and the Pyromancer's
        // Parting Flame give health or focus points for it (Elden Ring's Taker's Cameo).
        ("DeathOccurenceSpEffectId", "applyIdOnGetSoul"),
    ];

    // What Elden Ring's rows without such a follow-up have there.
    private static int NoChain(string erField) => erField == "applyIdOnGetSoul" ? 0 : -1;

    // Enemy effects (Enemies/ChrEffects.cs): the new ID is a function of the DS3 ID, so the enemy port can write an
    // effect's ID into a move before the row exists; one row per effect (enemies have no upgrade levels); and a
    // fuller copy (defence rates, life drain, flags), started from the values most Elden Ring rows have.
    private readonly Func<int, int>? _idOf;
    private readonly int _rows = 26;
    private readonly bool _full;

    // Equipped effects (PortEquipped: rings, armour): one row per effect (no upgrade levels), DS3's defence rates and
    // the fields below, which Elden Ring keeps under other names with the same meaning (Paramdex defs, both games:
    // DS3 SP_EFFECT_PARAM_ST, ER SpEffect). DS3's pyromancy costs have no Elden Ring field and stay out.
    private bool _equip;
    private int Rows => _equip ? 1 : _rows;

    /// <summary>
    /// What else an effect changes, mostly on the player: attributes, resistances, what spells cost, item discovery. Every
    /// ported row takes everything DS3's effect does, whoever wears or uses it. Up to PR #674 there were three lists: until
    /// 24 Dec 2026 only an enemy's effect got <see cref="EnemyFields"/>, then what an item, a spell, a weapon art or a hit puts on
    /// a character did too, and a ring or a piece of armour kept a short list of its own, laid over the Elden Ring talisman
    /// with the same state. So the Morne's, Great Swamp and Witch's Rings raised sorceries (Graven-School Talisman) by 4%
    /// more than DS3's, the clutch rings left spells alone, the Gold Serpent Ring+2 found less than the +1, and the Pontiff's
    /// Eyes started Elden Ring's effects.
    /// </summary>
    private static readonly (string Ds3, string Er)[] WearerFields =
    [
        ("Vigor", "addLifeForceStatus"), ("Attunement", "addWillpowerStatus"), ("Endurance", "addEndureStatus"),
        ("Vitality", "addVitalityStatus"), ("Strength", "addStrengthStatus"), ("Dexterity", "addDexterityStatus"),
        ("Intelligence", "addMagicStatus"), ("Faith", "addFaithStatus"), ("Luck", "addLuckStatus"),
        ("PoisonResistChange", "changePoisonResistPoint"), ("BleedResistChange", "changeBloodResistPoint"),
        ("ToxicResistChange", "changeDiseaseResistPoint"), // the same as poison's on all six that have it
        ("CurseResistChange", "changeCurseResistPoint"), ("FrostResistChange", "changeFreezeResistPoint"),
        ("magicMpChangeRate", "magicConsumptionRate"), ("MiracleMpChangeRate", "miracleConsumptionRate"),
        ("swordArtMpChangeRate", "artsConsumptionRate"), ("dropRate", "itemDropRate"),
        // The Estus rings' flask multipliers (DS3 subHp/MpRestoreRate 1.2, Elden Ring's "estus flask HP/MP amount
        // multiplier", default 1).
        ("subHpRestoreRate", "changeHpEstusFlaskCorrectRate"),
        ("subMpRestoreRate", "changeMpEstusFlaskCorrectRate"),
        // Points of attack by strength, dexterity, intelligence, faith and luck. A war cry adds 5 by strength beside its 7.5%,
        // the same row in both games (1062301, Elden Ring's 1811); up to PR #674 the port took the 5 for Elden Ring's own.
        ("physSpAttackRate", "changeStrengthPoint"), ("magicSpAttackRate", "changeAgilityPoint"), ("fireSpAttackRate", "changeMagicPoint"),
        ("ThunderSpAttackRate", "changeFaithPoint"), ("DarkSpAttackRate", "changeLuckPoint"),
        // Sage Ring: dexterity for casting speed only (Elden Ring's Radagon Icon); Lingering Dragoncrest Ring: spell
        // duration (Elden Ring's Old Lord's Talisman, the same state 193 and extendLifeRate 1.3).
        ("fakeDexterity_castSpeed", "dexterityCancelSystemOnlyAddDexterity"), ("effectEnduranceRate", "extendLifeRate"),
    ];

    /// <summary>
    /// Elden Ring's own talisman effect for each special state (stateInfo) a talisman uses (Ring of Sacrifice 159 =
    /// Sacrificial Twig, Chloranthy 75 = Green Turtle, Evil Eye 199 = Taker's Cameo, Hawk 168 = Arrow's Reach...: both
    /// games number these states the same, regulation dump 2026-11-29). Set before ring effects are ported: an equipped
    /// effect whose DS3 state is one of these starts from Elden Ring's row, so the state works the way the game expects,
    /// with DS3's values on top.
    /// </summary>
    public IReadOnlyDictionary<int, int> TalismanStates { get; set; } = new Dictionary<int, int>();

    /// <summary>stateInfo -> the lowest Elden Ring effect a talisman (EquipParamAccessory refId / residentSpEffectId) gives with it.</summary>
    public static Dictionary<int, int> TalismanStatesOf(PARAM erAccessories, PARAM erEffects, int below) =>
        EquipStatesOf(erAccessories, erEffects, below, "refId", "residentSpEffectId1", "residentSpEffectId2", "residentSpEffectId3", "residentSpEffectId4");

    /// <summary>
    /// stateInfo -> the lowest Elden Ring effect an equipment row below <paramref name="below"/> gives with it through
    /// <paramref name="fields"/> (talismans: refId/residentSpEffectId1-4; armour: residentSpEffectId/2/3, where the
    /// Briar set's 6021000-6021030 carry DS3's Thorns states 123-126).
    /// </summary>
    public static Dictionary<int, int> EquipStatesOf(PARAM erEquipment, PARAM erEffects, int below, params string[] fields)
    {
        var result = new Dictionary<int, int>();
        foreach (var acc in erEquipment.Rows.Where(r => r.ID < below))
            foreach (var field in fields)
                if (ParamDefaults.Int(acc, field) is > 0 and var effect && erEffects[effect] is { } row && ParamDefaults.Int(row, "stateInfo") is > 0 and var state)
                    if (!result.TryGetValue(state, out var have) || effect < have)
                        result[state] = effect;
        return result;
    }

    /// <summary>
    /// The Elden Ring ID for an effect a DS3 item gives while equipped (a ring's refId), porting it on first use as one
    /// row with the equipped fields (WearerFields); -1 when it can't be ported. An effect a weapon already ported
    /// keeps that row.
    /// </summary>
    public int PortEquipped(int ds3Id)
    {
        bool was = _equip;
        _equip = true;
        try
        {
            return Port(ds3Id);
        }
        finally
        {
            _equip = was;
        }
    }
    private object?[]? _common;

    public SpEffectPort(ParamStore er, ParamStore ds3, Func<int, int> idOf, bool full)
        : this(er.Get("SpEffectParam") ?? throw new InvalidDataException("Elden Ring has no SpEffectParam"),
            ds3.Get("SpEffectParam") ?? throw new InvalidDataException("DS3 has no SpEffectParam"),
            er.Get("SpEffectVfxParam"), ds3.Get("SpEffectVfxParam"), er.Get("EquipParamWeapon")!, idOf, full)
    {
        Noises = id => AttackNoise.Port(er.Get(AttackNoise.Param), ds3.Get(AttackNoise.Param), id);
        if (Visuals is not null)
        {
            Visuals.Ds3Phantoms = Enemies.ChrPhantoms.Share(er, ds3);
            Visuals.Armour = er.Get("EquipParamProtector");
        }
    }

    // DS3 fields the fuller copy adds: same name and meaning in both games...
    private static readonly string[] FullSharedFields =
    [
        // spCategory / categoryPriority: which effects take each other's place on a character (ChrEffects.Clash: the
        // same rule in both games). Same names and types in both games' Paramdex defs.
        "spCategory", "categoryPriority",
        "conditionHp", "lifeReductionRate", "lifeReductionType", "soulStealRate", "noDead", "bCurrHPIndependeMaxHP", "hasTarget",
        "enableLifeTime", "isExtendSpEffectLife", "disablePoison", "disableBlood", "disableCurse",
        // animIdOffset: plays every animation shifted by a TAE section (DS3's 5404 = +1,000,000, the spear Lothric
        // Knight's moves); Elden Ring reads it the same way (its 5402 = +2,000,000 on Juvenile Scholars). Enemies/ChrVariants.cs.
        "animIdOffset",
        // Saint's, Deep and Darkmoon Rings: extra spell slots. Hawk Ring: a bow's range.
        "changeMagicSlot", "changeMiracleSlot", "bowDistRate",
        .. Enumerable.Range(0, 16).Select(k => $"vowType{k}"),
    ];

    // ...and renamed (DS3 defence -> Elden Ring "Diffence").
    private static readonly (string Ds3, string Er)[] FullRenamedFields =
    [
        ("physDefRate", "physicsDiffenceRate"), ("magicDefRate", "magicDiffenceRate"), ("fireDefRate", "fireDiffenceRate"),
        ("thunderDefRate", "thunderDiffenceRate"), ("darkDefRate", "darkDiffenceRate"), ("physDef", "physicsDiffence"),
        ("magicDef", "magicDiffence"), ("fireDef", "fireDiffence"), ("thunderDef", "thunderDiffence"),
        // Starts a visit to another character's world (Maps/Visits.cs): the last bit of the byte at 0x161 in both games.
        ("requestNpcInvade", "requestNpcInveda"),
    ];

    /// <summary>
    /// The rest of what an enemy's effect does (the fuller copy only): DS3 field, Elden Ring field, and the value that
    /// does nothing. Up to 1.0.1110 an effect that set only these was "nothing Elden Ring can use": DS3's area scaling
    /// (health, attack, defence), its stagger rules (dmgLv_*: how a hit of each damage level is taken), the frost
    /// aura of Vordt, the counters of the Deacons and the Crystal Sage and Pontiff's sword hits never reached the port,
    /// and the Elden Ring template's own scaling and stagger rules stood in for them (<see cref="Enemies.TemplateEffects"/>).
    /// <para>The two SpEffect structs are one engine struct a game apart. Up to 0x170 they are byte for byte the same,
    /// so Elden Ring's def (Paramdex, soulsmods) names what Paramdex's DS3 def leaves open or misnames: "addBehaviorJudgeId_add"
    /// at 0x15E is the frost damage percentage next to the bleed one, "Unk1" at 0x168 the sight rate of the "AI Visual
    /// Distance Change" effects, "Unk8" at 0x16E the dummy poly. After that Elden Ring's fields come in DS3's order:
    /// "stateSpEffect0-3" and "stabilityVal" are the accumulator (an effect that counts up and starts another one),
    /// "Unk17" the dark attack next to dark defence, "UnkDamageRate0-3" the slash,
    /// strike, thrust and standard attack, "poisonAtkRate" to "bleedAtkRate" the attack power of the same kinds, "Unk30" the stance
    /// damage taken, "Unk36" the damage to objects. Compared on both games' defs and rows, 2026-12-24.</para>
    /// </summary>
    internal static readonly (string Ds3, string Er, double Neutral)[] EnemyFields =
    [
        .. new[] { "None", "S", "M", "L", "BlowM", "Push", "Strike", "BlowS", "Min", "Uppercut", "BlowLL", "Breath" }
            .Select(level => ($"dmgLv_{level}", $"dmgLv_{level}", 0d)),
        ("maxStaminaCutRate", "maxStaminaRate", 1),
        ("registPoisonChangeRate", "registPoizonChangeRate", 1), ("registBloodChangeRate", "registBloodChangeRate", 1),
        ("registCurseChangeRate", "registCurseChangeRate", 1), ("registFrostChangeRate", "registFreezeChangeRate", 1),
        // DS3's resistance to toxic is the one to scarlet rot in Elden Ring (Enemies/Resistances.cs), and "can't be poisoned
        // by toxic" (30010, on 273 rows of enemies) "can't rot". Sleep and madness go along with bleeding: an area's strength
        // raises every resistance alike in both games.
        ("registToxicChangeRate", "registDiseaseChangeRate", 1), ("disableToxic", "disableDisease", 0),
        ("registBloodChangeRate", "registSleepChangeRate", 1), ("registBloodChangeRate", "registMadnessChangeRate", 1),
        ("bloodDamageRate", "bloodDamageRate", 100), ("addBehaviorJudgeId_add", "freezeDamageRate", 100),
        ("addBehaviorJudgeId_condition", "addBehaviorJudgeId_condition", -1),
        ("fakeTargetIgnore", "fakeTargetIgnore", 0), ("fakeTargetIgnoreUndead", "fakeTargetIgnoreUndead", 0),
        ("fakeTargetIgnoreAnimal", "fakeTargetIgnoreAnimal", 0), ("enableCharm", "enableCharm", 0),
        // "Can't be frostbitten" is the bit Paramdex leaves open (DS3's 30040, on 212 rows of enemies). What it calls
        // disableFrost is on the war cries only and is Elden Ring's "raised by strength", as its own war cries say (1062311).
        ("Unk24", "disableFreeze", 0), ("disableFrost", "bAdjustStrengthAblity", 0),
        ("sightSearchCutIgnore", "sightSearchCutIgnore", 0), ("Unk1", "sightSearchRate", 1),
        ("hearingSearchEnemyCut", "hearingSearchEnemyRate", 1), ("targetPriority", "targetPriority", 0),
        ("fallDamageRate", "fallDamageRate", 1), ("throwCondition", "throwCondition", 0), ("moveType", "moveType", 0),
        ("defFlickPower", "defFlickPower", 0), ("changeSuperArmorPoint", "changeSuperArmorPoint", 0),
        ("Unk30", "saReceiveDamageRate", 1),
        // What a move costs in stamina: 0.5 to 0.85 on 119 effects of DS3's invaders, summons and other people, who attack
        // longer for it, 1.5 on weapon arts done without focus points. Twelve effects have the same number in both games
        // with a rate, and it is the same rate in all twelve.
        ("Unk20", "consumeStaminaRate", 1),
        // Whether what a buff adds to an attack goes by the attack's own strength (299 rows: resins, weapon spells, infusions).
        ("useDifferentVal", "isUseAtkParamAtkPowerCorrect", 0),
        // How hard its hits knock back instead of the attacks' own level (0x167, the same byte in both): DS3's weapon arts
        // done without focus points hit weakly with it. Both games have these effects under the same numbers (120020: 3).
        ("DamageChangeState [ON_OFF]", "repAtkDmgLv", 0),
        // How much faster the buffs marked "Unk25" (Qualifiers) on the same character run out: 60 times on whoever a Duel Charm hits.
        ("Unk39", "contractLifeRate", 1),
        ("Unk16", "darkDiffence", 0), ("Unk17", "darkAttackRate", 1), ("Unk36", "defObjDmgCorrectRate", 1),
        ("UnkDamageRate0", "slashAttackRate", 1), ("UnkDamageRate1", "blowAttackRate", 1),
        ("UnkDamageRate2", "thrustAttackRate", 1), ("UnkDamageRate3", "neutralAttackRate", 1),
        // Beside the plain physical rate, one of these counts for each hit by its kind (the same list in both programs: DS3
        // +0xa05ffb, Elden Ring +0xd532ba). Flynn's Ring (1.15), the Pontiff Knights' and the Demons' own buffs have them.
        // The fourth, standard hits, has the second's name in DS3's def (StandardPower).
        ("poisonAtkRate", "slashAttackPowerRate", 1), ("toxicAtkRate", "blowAttackPowerRate", 1), ("bleedAtkRate", "thrustAttackPowerRate", 1),
        ("stateSpEffect1", "accumuOverVal", -1), ("stateSpEffect3", "accumuUnderVal", -1), ("stabilityVal", "accumuVal", 0),
        .. new[] { "Phys", "Magic", "Fire", "Thunder", "Dark" }.SelectMany(kind => new (string, string, double)[]
        {
            ($"{kind}DefCutRate2", $"defEnemyDmgCorrectRate_{ErKind(kind)}", 1), ($"{kind}DefCutRateMP", $"defPlayerDmgCorrectRate_{ErKind(kind)}", 1),
            ($"{kind.ToLowerInvariant()}DamageRate2", $"atkEnemyDmgCorrectRate_{ErKind(kind)}", 1),
            ($"{kind.ToLowerInvariant()}UnkRate", $"atkPlayerDmgCorrectRate_{ErKind(kind)}", 1),
        }),
    ];

    /// <summary>
    /// What an effect adds to the behaviour judge of its wearer's hits and casts while its condition is met: how a boss that has
    /// powered up gets other attack rows for the same moves. A 16-bit number in both games (DS3 +0xa01aa5 reads 0x300, Elden
    /// Ring +0x4fb2d6 reads 0x25A) that DS3's def shows as two bytes, "Unk40" and "Unk41". Up to PR 690 only the first was
    /// taken: Pontiff Sulyvahn's second half asked for his rows 44 on instead of 300, the Crystal Sage's helper, the
    /// Cathedral Knights and the Deacons for theirs 144 on instead of 400, and no such rows exist.
    /// </summary>
    internal static int JudgeAdded(PARAM.Row ds3) => ParamDefaults.Int(ds3, "Unk40") | ParamDefaults.Int(ds3, "Unk41") << 8;

    /// <summary>The attack power of standard hits: the last of DS3's two fields called "toxicAtkRate" (0x234).</summary>
    private static double StandardPower(PARAM.Row ds3) =>
        ds3.Cells.LastOrDefault(c => c.Def.InternalName == "toxicAtkRate")?.Value is float rate ? rate : 1;

    /// <summary>
    /// DS3's throw condition in Elden Ring's numbers: the two games number them differently (1 can't be thrown in both; DS3 2
    /// parried, 4 falling, 6 soul drain are Elden Ring's 10, 2 and 3, as rows 30, 32, 35 and 37 of both show). DS3's 5, the
    /// Hornet Ring's stronger critical hits, has none.
    /// </summary>
    internal static int ThrowCondition(int ds3) => ds3 switch { 1 => 1, 2 => 10, 4 => 2, 6 => 3, _ => 0 };

    private static string ErKind(string kind) => kind == "Phys" ? "Physics" : kind;

    /// <summary>
    /// Fields that say how or when an effect applies, not what it does: an effect with only these is still empty. What the
    /// numbered ones are was read in both programs (DS3 1.15.2, Elden Ring 2.7.2), which run the same code on them, and on
    /// the 1,363 effects both games have (2026-12-25):
    /// <list type="bullet">
    /// <item>Which attacks it counts for (DS3 +0xa07950, Elden Ring +0x5017ea, one case per attack kind): "Unk37"
    /// pyromancies, beside the two for sorceries and miracles; "enableEquipSlotCheck" critical hits only (Hornet Ring).</item>
    /// <item>When: "conditionMaxHp" only with that much health left (Lloyd's Rings, 99%; Ritual Sword Talisman, 100%), "ConditionHpChange0"
    /// to 2 only while the character carries that state, and "Unk26" ends it for good once the condition no longer holds
    /// (+0xa05efe, +0x5001e9). The buffs of 94 weapon arts wait for the grip of their own hand (322 left, 323 right: the script's
    /// 139990 and 139995 in DS3, 100620 and 100621 in Elden Ring), and the Jailers cut your health only while their light is on you (207).</item>
    /// <item>"Unk27" its damage also reaches who can't be hit (+0xa03492, +0x4fca9f): all of DS3's poison and toxic, as all of
    /// Elden Ring's poison and rot, and what bosses do to themselves. Without it each dodge stopped the poison.</item>
    /// <item>How much: "bAdjustMagicAbility" and "bAdjustFaithAbility" by the caster's Intelligence and Faith (the healing miracles,
    /// Great Magic Weapon, Lightning Blade), "bGameClearBonus" more in each further playthrough.</item>
    /// <item>"Unk18" and "Unk19" how far and from which point it gives light to see by (Cast Light, torches).</item>
    /// <item>"Unk25" it runs out faster on someone with a Duel Charm's effect: 159 buffs, those of the Cathedral Knights and of
    /// people among them. The bit before "Unk26" and "Unk27" in both games, and Elden Ring still counts it (+0x501f9f).</item>
    /// </list>
    /// </summary>
    private static readonly (string Ds3, string Er)[] Qualifiers =
    [
        ("magParamChange", "magParamChange"), ("miracleParamChange", "miracleParamChange"), ("Unk37", "shamanParamChange"),
        ("enableEquipSlotCheck", "throwAttackParamChange"),
        ("conditionMaxHp", "conditionHpRate"), ("ConditionHpChange0", "invocationConditionsStateChange1"),
        ("ConditionHpChange1", "invocationConditionsStateChange2"), ("ConditionHpChange2", "invocationConditionsStateChange3"),
        ("Unk25", "isContractSpEffectLife"), ("Unk26", "isWaitModeDelete"), ("Unk27", "isIgnoreNoDamage"),
        ("bAdjustMagicAbility", "bAdjustMagicAblity"), ("bAdjustFaithAbility", "bAdjustFaithAblity"), ("bGameClearBonus", "bGameClearBonus"),
        ("dispIconNonactive", "dispIconNonactive"), ("Unk8", "dmypolyId"),
        ("Unk18", "antiDarkSightRadius"), ("Unk19", "antiDarkSightDmypolyId"),
    ];

    // The accumulator's effects, started when the count passes its upper or lower mark.
    private static readonly (string Ds3, string Er)[] AccumulatorFields =
        [("stateSpEffect0", "accumuOverFireId"), ("stateSpEffect2", "accumuUnderFireId")];

    /// <summary>
    /// Ports a DS3 behaviour row an effect names (behaviorId: Vordt's frost breath, Wolnir's miasma, the Outriders' cold
    /// air hit what is near them every fraction of a second) and returns its Elden Ring row, -1 when it can't be. Both
    /// games look the number up as a BehaviorParam row ID, not a judge: DS3's 1040 is Vordt's row, Elden Ring's 1040 a
    /// different character's. Null (weapons, the plan that only needs IDs): the effect goes without.
    /// </summary>
    public Func<int, int>? BehaviorRows { get; set; }

    /// <summary>
    /// Whether a DS3 row does something to a character besides showing it: any value a ported row carries, apart from
    /// the character state (<see cref="KeepsCharacterState"/>).
    /// </summary>
    internal static bool HasEnemyValues(PARAM.Row ds3) =>
        HasSharedValues(ds3) || Number(ds3, "animIdOffset") > 0 || Number(ds3, "lifeReductionRate") is not (0 or 1) || Number(ds3, "behaviorId") > 0
        || Number(ds3, "sightSearchEnemyCut") > 0 || Slows(ds3)
        || FullRenamedFields.Any(f => ParamDefaults.Cell(ds3, f.Ds3)?.Value is { } v and not byte[] && IsSet(f.Ds3, Convert.ToDouble(v)))
        || new[] { "disablePoison", "disableBlood", "disableCurse" }.Any(f => Number(ds3, f) != 0)
        || AccumulatorFields.Any(f => Number(ds3, f.Ds3) > 0) || JudgeAdded(ds3) != 0 || ParamDefaults.Int(ds3, "Unk12") > 0
        || new[] { "changeMagicSlot", "changeMiracleSlot" }.Any(f => Number(ds3, f) != 0) || Number(ds3, "bowDistRate") is not (0 or 1)
        || !ForHollows(ds3) && WearerFields.Any(f => ParamDefaults.Cell(ds3, f.Ds3)?.Value is { } v and not byte[] && IsSet(f.Ds3, Convert.ToDouble(v)))
        || EnemyFields.Any(f => ParamDefaults.Cell(ds3, f.Ds3)?.Value is { } v and not byte[] && Math.Abs(Convert.ToDouble(v) - f.Neutral) > 1e-6);

    private static double Number(PARAM.Row row, string field) =>
        ParamDefaults.Cell(row, field)?.Value is { } v and not byte[] ? Convert.ToDouble(v) : 0;

    /// <summary>
    /// Whether an Elden Ring row changes something DS3's own effects also change (health, attack, defence, stagger,
    /// status immunity, senses...). Such an effect of the template must not stay on a ported enemy, which has DS3's.
    /// </summary>
    internal static bool SetsDs3Value(PARAM.Row er) =>
        SharedFields.Where(f => !f.StartsWith("effectTarget", StringComparison.Ordinal) && f is not ("effectEndurance" or "motionInterval" or "wepParamChange"))
            .Concat(RenamedFields.Select(f => f.Er)).Concat(FullRenamedFields.Select(f => f.Er))
            .Any(f => ParamDefaults.Cell(er, f)?.Value is { } v and not byte[] && IsSet(f, Convert.ToDouble(v)))
        || new[] { "disablePoison", "disableBlood", "disableCurse", "lookAtTargetPosOffset" }.Any(f => Number(er, f) != 0)
        || (ParamDefaults.Cell(er, "sightSearchEnemyRate")?.Value is { } sight and not byte[] && Convert.ToDouble(sight) != 1)
        || EnemyFields.Where(f => !f.Er.StartsWith("accumu", StringComparison.Ordinal) && f.Er != "addBehaviorJudgeId_condition")
            .Any(f => ParamDefaults.Cell(er, f.Er)?.Value is { } v and not byte[] && Math.Abs(Convert.ToDouble(v) - f.Neutral) > 1e-6);

    /// <summary>For the self-tests: every field the port reads on a DS3 row and writes on an Elden Ring one.</summary>
    internal static (string[] Ds3, string[] Er) TestFields =>
        ([.. SharedFields, .. FullSharedFields, .. RenamedFields.Select(f => f.Ds3), .. FullRenamedFields.Select(f => f.Ds3), .. ChainFields.Select(f => f.Ds3),
                .. StatusFields.Select(f => f.Ds3), .. Ds3VfxFields, "stateInfo", "Unk23"],
            [.. SharedFields, .. FullSharedFields, .. RenamedFields.Select(f => f.Er), .. FullRenamedFields.Select(f => f.Er), .. ChainFields.Select(f => f.Er),
                .. ErStatusFields, .. Enumerable.Range(0, 8).Select(ErVfxField), "stateInfo"]);

    public SpEffectPort(ParamStore er, ParamStore ds3)
        : this(er.Get("SpEffectParam") ?? throw new InvalidDataException("Elden Ring has no SpEffectParam"),
            ds3.Get("SpEffectParam") ?? throw new InvalidDataException("DS3 has no SpEffectParam"),
            er.Get("SpEffectVfxParam"), ds3.Get("SpEffectVfxParam"), er.Get("EquipParamWeapon")!)
    {
        Noises = id => AttackNoise.Port(er.Get(AttackNoise.Param), ds3.Get(AttackNoise.Param), id);
        if (Visuals is not null)
        {
            Visuals.Ds3Phantoms = Enemies.ChrPhantoms.Share(er, ds3);
            Visuals.Armour = er.Get("EquipParamProtector");
        }
    }

    internal SpEffectPort(PARAM er, PARAM ds3, PARAM? erVfx, PARAM? ds3Vfx, PARAM weapons, Func<int, int>? idOf = null, bool full = false)
    {
        _er = er;
        _ds3 = ds3;
        _erVfx = erVfx;
        if (idOf is not null)
        {
            _idOf = idOf;
            _rows = 1;
            _full = full;
        }
        if (erVfx is not null && ds3Vfx is not null)
            Visuals = new VfxPort(erVfx, ds3Vfx);
        else
            Console.WriteLine($"weapon effects: visuals off ({(erVfx is null ? "Elden Ring" : "DS3")} has no SpEffectVfxParam)");
        // The row Elden Ring's own weapons use most for each status (their base rows; upgrades add offsets to them).
        _statusTemplates = weapons.Rows.Where(r => r.ID < WeaponPort.FirstNewId)
            .SelectMany(r => new[] { "spEffectBehaviorId0", "spEffectBehaviorId1", "spEffectBehaviorId2" }.Select(f => Int(r, f)))
            .Where(id => id > 0 && _er[id] is not null)
            .Select(id => (Id: id, Kind: StatusOf(_er[id]!)))
            .Where(t => t.Kind is not null)
            .GroupBy(t => t.Kind!)
            .ToDictionary(g => g.Key, g => g.GroupBy(t => t.Id).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).First().Key);
        // No weapon of Elden Ring's builds up death blight, its enemies and items do (190 rows that end in effect 70, which
        // kills). DS3's curse is the same: both fill the same meter (0xD8, stateInfo 116) and end in stateInfo 117. Up to
        // 1.0.119x every curse was left out for want of a weapon: basilisks, the hands in the Grand Archives and the
        // hollows' curse did nothing.
        if (er.Rows.Where(r => r.ID < FirstNewId).FirstOrDefault(r => StatusOf(r) == Curse && Int(r, "replaceSpEffectId") > 0) is { } blight)
            _statusTemplates.TryAdd(Curse, blight.ID);
    }

    private const string Curse = "curseAttackPower";

    /// <summary>
    /// What a status does once its meter is full, and whom the effect reaches: both games keep that in the row that fills the
    /// meter, and run it with the same code. A ported status had Elden Ring's weapon's: DS3's toxic (a third of a percent of
    /// the health and 13 more each second for 300 s, slower stamina) hurt like plain poison for 90 s, its enemies' poison
    /// lasted half as long, and its frost weakened by 20 percent for 30 s where DS3's does by 7 for 14 s.
    /// <c>useSpValCorrection</c> (the attacker's stats raise the build-up) is on DS3's weapons' rows and no enemy's.
    /// </summary>
    private static readonly (string Ds3, string Er)[] StatusResultFields =
    [
        ("effectEndurance", "effectEndurance"), ("motionInterval", "motionInterval"), ("changeHpRate", "changeHpRate"), ("changeHpPoint", "changeHpPoint"),
        ("staminaRecoverChangeSpeed", "staminaRecoverChangeSpeed"), ("slashDamageCutRate", "slashDamageCutRate"), ("blowDamageCutRate", "blowDamageCutRate"),
        ("thrustDamageCutRate", "thrustDamageCutRate"), ("neutralDamageCutRate", "neutralDamageCutRate"), ("magicDamageCutRate", "magicDamageCutRate"),
        ("fireDamageCutRate", "fireDamageCutRate"), ("thunderDamageCutRate", "thunderDamageCutRate"), ("darkDamageCutRate", "darkDamageCutRate"),
        ("effectTargetSelf", "effectTargetSelf"), ("effectTargetFriend", "effectTargetFriend"), ("effectTargetEnemy", "effectTargetEnemy"),
        ("effectTargetPlayer", "effectTargetPlayer"), ("effectTargetAI", "effectTargetAI"), ("effectTargetSelfTarget", "effectTargetSelfTarget"),
        ("useSpValCorrection", "isUseStatusAilmentAtkPowerCorrect"),
    ];

    /// <summary>Whether Elden Ring has an effect with this ID (its own; ported ones are far above DS3's IDs).</summary>
    public bool ErHas(int id) => _er[id] is not null;

    /// <summary>The Paramdex name of a DS3 / Elden Ring effect (null when the game has no such row).</summary>
    public string? Ds3Name(int id) => _ds3[id]?.Name;
    public string? ErName(int id) => _er[id]?.Name;

    public int Count => _ported.Count(p => p.Value > 0);

    public string Summary => $"{Count} DS3 effects ported ({_report.Count(l => l.Contains("\tstatus\t"))} status, " +
                             $"{_report.Count(l => l.Contains("\tvalues\t"))} other, {_report.Count(l => l.Contains("\tvisuals\t"))} visual only), " +
                             $"{_report.Count(l => l.Contains("\tskipped\t"))} skipped; " +
                             $"status templates: {string.Join(", ", _statusTemplates.Select(t => $"{t.Key} {t.Value}"))}";

    /// <summary>The Elden Ring ID for a DS3 effect, porting it on first use; -1 when it can't be ported.</summary>
    public int Port(int ds3Id)
    {
        if (ds3Id <= 0)
            return -1;
        if (_ported.TryGetValue(ds3Id, out var done))
            return done;
        if (!_inProgress.Add(ds3Id))
            return -1; // a chain back to itself
        try
        {
            return _ported[ds3Id] = PortNew(ds3Id);
        }
        finally
        {
            _inProgress.Remove(ds3Id);
        }
    }

    /// <summary>Gives a DS3 effect a second row under an ID Elden Ring asks for itself (<see cref="SystemRows"/>). Returns whether that ID has an effect now.</summary>
    public bool PortAt(int ds3Id, int id)
    {
        if (_er[id] is not null)
            return true;
        if (Port(ds3Id) is not (> 0 and var ported) || _er[ported] is not { } source)
            return false;
        var row = new PARAM.Row(id, source.Name ?? "", _er.AppliedParamdef);
        for (int i = 0; i < source.Cells.Count; i++)
            row.Cells[i].Value = source.Cells[i].Value;
        _er.Rows.Add(row);
        _er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return true;
    }

    private readonly Dictionary<int, int> _besides = new();

    /// <summary>
    /// The row that shows what a DS3 mark shows (<see cref="Enemies.ScriptMarks"/>), to stand beside Elden Ring's row for the
    /// mark, which shows nothing; -1 when there is none.
    /// </summary>
    public int ShownBeside(int ds3Id) => _besides.GetValueOrDefault(ds3Id, -1);

    // Only the visuals of a DS3 effect, for as long as the character is in the mark's state (Elden Ring's effects 13851 and
    // 13852 wait for states 71 and 72 with the same field). No category: it would take the mark's place.
    private int ShownRow(int id, PARAM.Row ds3, int state)
    {
        if (_er[id] is not null)
            return id;
        var row = ValuesRow(id, ds3);
        foreach (var field in new[] { "spCategory", "categoryPriority", "stateInfo" })
            ParamDefaults.Set(row, field, 0);
        if (state > 0)
            ParamDefaults.Set(row, "invocationConditionsStateChange1", state);
        _er.Rows.Add(row);
        _er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return id;
    }

    private int PortNew(int ds3Id)
    {
        if (_ds3[ds3Id] is not { } source)
        {
            Note(ds3Id, "", -1, "skipped", "not in DS3's SpEffectParam");
            return -1;
        }
        // A mark the game's shared behaviour script reads: Elden Ring's own row for it, never a copy (Enemies/ScriptMarks.cs).
        if ((_full || Enemies.ScriptMarks.OfPlayer(ds3Id)) && Enemies.ScriptMarks.ErId(ds3Id) is { } own && _er[own] is not null)
        {
            if (HasVisuals(source))
                _besides[ds3Id] = ShownRow(Enemies.ChrEffects.SpEffectBase + ds3Id, source, ParamDefaults.Int(_er[own]!, "stateInfo"));
            Note(ds3Id, source.Name, own, "script mark", $"Elden Ring's own row of the same meaning{(_besides.TryGetValue(ds3Id, out var beside) ? $"; what it shows is {beside}" : "")}");
            return own;
        }
        var status = StatusFields.Where(f => Int(source, f.Ds3) > 0).ToList();
        string? kind = status.Count > 0 ? status[0].Er : null;
        if (kind is not null && !_statusTemplates.ContainsKey(kind))
        {
            Note(ds3Id, source.Name, -1, "skipped", $"no Elden Ring weapon builds up {kind}");
            return -1;
        }
        // An enemy's effect is ported even when it is a bare marker: its AI and the map scripts ask for it by ID.
        if (kind is null && !_full && !BuffIcons.Shows(source) && !HasSharedValues(source) && !(_equip && HasEnemyValues(source)) && !HasVisuals(source) && ErBase(source) < 0)
        {
            // A marker the map scripts check (the Storm Ruler's Storm King hit puts 11421 on Yhorm, and his fight's
            // script waits for it): the weapon names the row the enemy port writes for the scripts' effects
            // (700,000,000 + the DS3 ID), so the hit and the script meet on one row. Up to 1.0.58x it was skipped and
            // the Storm King never weakened Yhorm. The stance of a weapon art (100130, 100150) is one for the AI of DS3's
            // people: they strike out of the stance only while they carry it.
            if (_idOf is null && (ScriptMarkers.Contains(ds3Id) || Enemies.ScriptRules.Names(ds3Id)))
            {
                int marker = Enemies.ChrEffects.SpEffectId(ds3Id);
                Note(ds3Id, source.Name, marker, "script marker", "a state the map, behaviour or AI scripts check; its row is the enemy port's for the scripts");
                return marker;
            }
            if (!HasEnemyValues(source) && !KeepsCharacterState(source))
            {
                Note(ds3Id, source.Name, -1, "skipped", "nothing Elden Ring can use (no picture, visuals or fields without an equivalent, or a state it never uses)");
                return -1;
            }
        }

        int baseId = _idOf is null ? NextBlock() : _idOf(ds3Id);
        if (_idOf is not null && (baseId <= 0 || _er[baseId] is not null))
        {
            Note(ds3Id, source.Name, -1, "skipped", $"its new ID {baseId} is taken or out of range");
            return -1;
        }
        // DS3's own upgrade rows for this effect (base + 1, + 2, ...), as far as they go without a gap.
        int offsets = 1;
        while (Rows > 1 && offsets < 100 && _ds3[ds3Id + offsets] is not null && SameEffect(_ds3[ds3Id]!, _ds3[ds3Id + offsets]!))
            offsets++;
        // Elden Ring upgrades add up to 25 to the ID; give every offset a row so no upgrade level finds nothing.
        for (int k = 0; k < Rows; k++)
        {
            var from = _ds3[ds3Id + Math.Min(k, offsets - 1)]!;
            var row = kind is not null ? StatusRow(baseId + k, from, kind, k) : ValuesRow(baseId + k, from);
            _er.Rows.Add(row);
        }
        _er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        Note(ds3Id, source.Name, baseId, kind is not null ? "status" : HasEnemyValues(source) || ErBase(source) > 0 ? "values" : HasVisuals(source) ? "visuals" : "marker",
            kind is not null ? $"{kind} {Int(source, status[0].Ds3)} (copy of Elden Ring {_statusTemplates[kind]}), DS3 upgrade rows {offsets}"
                : $"DS3 upgrade rows {offsets}{(_erBased.Contains(baseId) ? $", based on Elden Ring {ErBase(source)}" : "")}");
        // Chains point at their own ported rows (after the block is taken, so a loop ends).
        foreach (var k in Enumerable.Range(0, Rows))
        {
            var row = _er[baseId + k]!;
            var from = _ds3[ds3Id + Math.Min(k, offsets - 1)]!;
            foreach (var (ds3Field, erField) in ChainFields)
                if (row[erField] is { } cell && !(_erBased.Contains(row.ID) && !_equip && Int(from, ds3Field) <= 0)) // an Elden Ring-based buff keeps its own chain
                    Set(cell, kind is not null && erField == "replaceSpEffectId"
                        ? kind == Curse ? Int(_er[_statusTemplates[kind]]!, erField) : -1 // the death a full meter ends in
                        : Port(Int(from, ds3Field)) is > 0 and var next ? next : NoChain(erField));
            // What a full count starts, and nothing where DS3 starts nothing.
            if (kind is null)
                foreach (var (ds3Field, erField) in AccumulatorFields)
                    if (ParamDefaults.Cell(row, erField) is { } cell)
                        Set(cell, ParamDefaults.Int(from, ds3Field) is > 0 and var fires ? Port(fires) : -1);
        }
        return baseId;
    }

    private PARAM.Row StatusRow(int id, PARAM.Row ds3, string kind, int k)
    {
        int template = _statusTemplates[kind];
        var from = _er[template + k] is { } up && StatusOf(up) == kind ? up : _er[template]!;
        var row = Copy(from, id, ds3.Name);
        foreach (var field in ErStatusFields)
            if (row[field] is { } cell)
                Set(cell, 0);
        int value = StatusFields.Where(f => f.Er == kind).Sum(f => Int(ds3, f.Ds3));
        Set(row[kind]!, value);
        foreach (var (d, e) in StatusResultFields)
            ParamDefaults.Copy(ds3, d, row, e);
        BuffIcons.Set(ds3, row);
        // Elden Ring's chain from its template row would start the template's own follow-up effects.
        foreach (var (_, erField) in ChainFields)
            if (row[erField] is { } cell)
                Set(cell, NoChain(erField));
        return row;
    }

    // DS3 weapon art buffs Elden Ring has its own version of (Paramdex names: DS3 120750 "Weapon Art - Perserverence",
    // ER 1650 "[Weapon] Endure - Poise Buff", 1810-1818 "[Weapon] War Cry"). The ported row starts from Elden Ring's,
    // so it has Elden Ring's icon under the health bar, glow and poise (DS3 keeps poise in fields Paramdex doesn't
    // name), with DS3's duration and rates on top. "No FP" is the weaker twin weapon arts cast without enough FP.
    private static readonly (string[] Words, int Er, int ErNoFp)[] ErBuffs =
    [
        (["perserverence", "perseverance", "endure", "stomp", "hold", "lockout"], 1650, 1651),
        (["warcry", "war cry", "rage", "roar"], 1811, 1816),
    ];

    // Only a lasting DS3 effect is one of these buffs. DS3's 120020 "Axe: War cry - Shockwave Lack of FP" is the
    // instant hit of a low-FP war cry (duration 0, no state, no icon); its name matched "war cry", so up to 1.0.973 it
    // became Elden Ring's War Cry with Elden Ring's 6 s, state 28 and attack-up icon, which stayed on screen after the
    // move had ended (Devin, 8 Dec).
    private int ErBase(PARAM.Row ds3) =>
        Convert.ToDouble(ds3["effectEndurance"]?.Value ?? 0) == 0 ? -1
        : NameBase(ds3.Name) is > 0 and var named ? named
        // The ring's own effect only: what it starts often has the same state (the bonus of Pontiff's Right Eye) and is no talisman.
        : _equip && _inProgress.Count <= 1 && State(ds3) is > 0 and var state && TalismanStates.TryGetValue(state, out var talisman) && _er[talisman] is not null ? talisman
        : -1;

    /// <summary>
    /// What ends an effect early (deleteCriteriaDamage) when that is a hit with fire. DS3 has a bit for it, on frostbite, the
    /// Infested Corpses' maggots (5100, 5105) and one no spell uses (DS3 1.15.2 +0x9fe3a0); Elden Ring a number for each kind of
    /// hit (2.7.2 +0x4f7670), 9 on its own frostbite. Up to PR 693 only frostbite had it, by Elden Ring's row.
    /// </summary>
    private const int EndsByFire = 9;

    /// <summary>The Elden Ring row for a noise DS3's enemies hear (<see cref="AttackNoise"/>): what Aural Decoy hits makes one ("Unk12").</summary>
    internal Func<int, int>? Noises { get; init; }

    /// <summary>Everything DS3's effect does beyond the fields every ported effect takes, as DS3 has it.</summary>
    private void CopyWhole(PARAM.Row ds3, PARAM.Row row)
    {
        // A covenant's ring counts for its own covenant only, and Elden Ring's player is in none.
        foreach (var field in FullSharedFields.Where(f => !_equip || !f.StartsWith("vowType", StringComparison.Ordinal)))
            ParamDefaults.Copy(ds3, field, row, field);
        foreach (var (d, e) in FullRenamedFields.Concat(Qualifiers))
            ParamDefaults.Copy(ds3, d, row, e);
        if (!ForHollows(ds3))
            foreach (var (d, e) in WearerFields)
                CopyWearer(ds3, d, row, e);
        foreach (var (d, e, _) in EnemyFields)
            ParamDefaults.Copy(ds3, d, row, e);
        ParamDefaults.Set(row, "addBehaviorJudgeId_add", JudgeAdded(ds3));
        ParamDefaults.Set(row, "deleteCriteriaDamage", ParamDefaults.Int(ds3, "isFireDamageCancel") != 0 ? EndsByFire : 0);
        if (ParamDefaults.Int(ds3, "Unk12") is > 0 and var noise)
            ParamDefaults.Set(row, "AppearAiSoundId", Noises?.Invoke(noise) ?? noise);
        ParamDefaults.Set(row, "neutralAttackPowerRate", StandardPower(ds3));
        ParamDefaults.Set(row, "throwCondition", ThrowCondition(ParamDefaults.Int(ds3, "throwCondition")));
        // DS3 names how much of the sight on it an effect takes away (Hidden Body 90), Elden Ring how much is left
        // (Unseen Form 0.1): the same field at 0xFC.
        if (Number(ds3, "sightSearchEnemyCut") is > 0 and var cut)
            ParamDefaults.Set(row, "sightSearchEnemyRate", Math.Max(0, 1 - cut / 100));
        // The cone the wearer sees in (state 267), two bytes in both games: height, width. Both programs take them from the
        // first effect with that state whatever they say, 0 too (DS3 1.15.2 +0xa00355 and +0xa003a5, Elden Ring 2.7.2 +0x4f9b84
        // and +0x4f9be4). DS3's def has them as one number, "Unk10", and up to PR 640 they were left out, so whoever wore such an
        // effect saw nothing at all: the Pilgrim Angels (16259: 80 by 70), the Corvian Knights (13253: 30 by 45).
        int cone = ParamDefaults.Int(ds3, "Unk10");
        ParamDefaults.Set(row, "eye_angX", cone & 0xFF);
        ParamDefaults.Set(row, "eye_angY", (cone >> 8) & 0xFF);
        if (Slows(ds3) && ParamDefaults.Int(ds3, "moveType") == 0)
            ParamDefaults.Set(row, "moveType", SlowWalk);
        ParamDefaults.Set(row, "behaviorId", ParamDefaults.Int(ds3, "behaviorId") is > 0 and var behavior ? BehaviorRows?.Invoke(behavior) ?? -1 : -1);
    }

    /// <summary>
    /// How someone slowed walks. DS3's script slows the player by two states of their own, 286 (weak) and 287 (strong): the
    /// great crabs' bubbles (12040), the Ringed City's locusts (16330), the Greatwood's hand (11450). Elden Ring has neither
    /// state; the two effects DS3 calls "slow" (4100, 4101) are in it under the same numbers with this way of walking alone,
    /// and so is what its own slugs spit (425).
    /// </summary>
    private const int SlowWalk = 4;

    private static bool Slows(PARAM.Row ds3) => ParamDefaults.Int(ds3, "stateInfo") is 286 or 287;

    /// <summary>
    /// The hollow infusions' luck counts for a hollowed player only ("instaDeath": DS3 leaves such effects out of everyone
    /// else's attributes, +0x9fc228), and nobody hollows in Elden Ring.
    /// </summary>
    private static bool ForHollows(PARAM.Row ds3) => Number(ds3, "instaDeath") != 0;

    private static void CopyWearer(PARAM.Row ds3, string ds3Field, PARAM.Row row, string erField)
    {
        // Paramdex types DS3's resistance changes and attack points as f32 but DS3 stores whole numbers there (Bloodbite
        // Ring's 90 reads as 1.26E-43): such a value is the integer's bits.
        if (ParamDefaults.Cell(ds3, ds3Field)?.Value is float f && f != 0 && Math.Abs(f) < 1e-30f && ParamDefaults.Cell(row, erField) is { Value: int })
            ParamDefaults.Set(row, erField, BitConverter.SingleToInt32Bits(f));
        else
            ParamDefaults.Copy(ds3, ds3Field, row, erField);
    }

    /// <summary>
    /// The Hornet Ring is only a state (213) with the critical mark: DS3's program puts another effect on whoever starts a
    /// critical hit (46: 1.3 times the attack, 0.9 of it for the weapon's plain damage), and that one waits for the ring's state.
    /// Elden Ring's program has no such step; its Dagger Talisman carries the rate itself with the same mark (1.17, which is
    /// 1.3 by 0.9). So the ring gets the waiting effect's attack rates.
    /// </summary>
    private void CriticalOnly(PARAM.Row ds3, PARAM.Row row)
    {
        if (!_equip || Number(ds3, "enableEquipSlotCheck") == 0 || Int(ds3, "stateInfo") is not (> 0 and var state)
            || ChangesAttack(ds3))
            return;
        var bonus = _ds3.Rows.FirstOrDefault(r => Number(r, "ConditionHpChange0") == state && ChangesAttack(r));
        if (bonus is null)
            return;
        foreach (var (d, e) in AttackRates)
            ParamDefaults.Copy(bonus, d, row, e);
    }

    private static bool ChangesAttack(PARAM.Row ds3) =>
        AttackRates.Any(f => ParamDefaults.Cell(ds3, f.Ds3)?.Value is { } v and not byte[] && Math.Abs(Convert.ToDouble(v) - 1) > 1e-6);

    private static readonly (string Ds3, string Er)[] AttackRates =
    [
        ("physAtkRate", "physicsAttackRate"), ("magicAtkRate", "magicAttackRate"), ("fireAtkRate", "fireAttackRate"), ("thunderAtkRate", "thunderAttackRate"),
        ("Unk17", "darkAttackRate"),
        .. EnemyFields.Where(f => f.Er.StartsWith("atkEnemyDmgCorrectRate_", StringComparison.Ordinal) || f.Er.StartsWith("atkPlayerDmgCorrectRate_", StringComparison.Ordinal))
            .Select(f => (f.Ds3, f.Er)),
    ];

    private int NameBase(string? ds3Name)
    {
        var name = (ds3Name ?? "").ToLowerInvariant();
        if (!name.Contains("weapon art") && !name.Contains("skill"))
            return -1;
        bool noFp = name.Contains("lack of fp") || name.Contains("no fp") || name.Contains("insufficient");
        foreach (var (words, er, erNoFp) in ErBuffs)
            if (words.Any(name.Contains) && _er[noFp ? erNoFp : er] is not null)
                return noFp ? erNoFp : er;
        return -1;
    }

    private readonly HashSet<int> _erBased = new();

    private PARAM.Row ValuesRow(int id, PARAM.Row ds3)
    {
        int erBase = ErBase(ds3);
        if (erBase > 0)
        {
            // Of Elden Ring's buff or talisman only the look, the icon, the state and the targets are kept: what it does is DS3's,
            // also where DS3 does nothing. Perseverance's second step cut damage by 45% like its first (DS3: 15%), and a
            // war cry without enough FP raised attack (DS3: only with enough).
            var based = Copy(_er[erBase]!, id, ds3.Name);
            _erBased.Add(id);
            foreach (var field in SharedFields.Where(f => !f.StartsWith("effectTarget", StringComparison.Ordinal)))
                CopyField(ds3, field, based, field);
            foreach (var (d, e) in RenamedFields)
                CopyField(ds3, d, based, e);
            CopyWhole(ds3, based);
            // DS3's duration as it is: Elden Ring's own would keep the buff (and its icon) on after DS3's has ended.
            CopyField(ds3, "effectEndurance", based, "effectEndurance");
            BuffIcons.Set(ds3, based);
            KeepCharacterState(ds3, based);
            return based;
        }
        var row = new PARAM.Row(id, ds3.Name ?? "", _er.AppliedParamdef);
        // Every new row starts from the values most of Elden Ring's own rows have. A blank row has every damage,
        // defence, poise and sight multiplier at 0: 1.0.353, Friede's art (DS3 143021910 -> 690002800) made the
        // enemies it hit take and deal no damage. Weapon effects did this from #71 until 1.0.353 (only enemy effects
        // started from the usual values).
        _common ??= ParamDefaults.Common(_er, r => r.ID < FirstNewId);
        ParamDefaults.Fill(row, _common);
        foreach (var (_, e) in ChainFields)
            ParamDefaults.Set(row, e, NoChain(e));
        foreach (var field in SharedFields)
            CopyField(ds3, field, row, field);
        foreach (var (d, e) in RenamedFields)
            CopyField(ds3, d, row, e);
        CopyWhole(ds3, row);
        BuffIcons.Set(ds3, row);
        CriticalOnly(ds3, row);
        // Below zero (-99999) an effect empties the meter: what a cure does.
        foreach (var (d, e) in StatusFields)
            if (Int(ds3, d) != 0 && row[e] is { } cell)
                Set(cell, Int(ds3, d));
        // What the effect looks like: DS3's visual rows under new IDs (their effects are filled in by BindVisuals).
        if (Visuals is not null)
        {
            for (int k = 0; k < 8; k++)
                if (ParamDefaults.Cell(row, ErVfxField(k)) is { } vfx)
                    Set(vfx, Visuals.Port(ParamDefaults.Int(ds3, Ds3VfxFields[k])));
            // The embers of a Lord of Cinder and a wet or iron body take a visual row of their own, in the first place that is left.
            void Beside(int visual)
            {
                if (visual > 0 && Enumerable.Range(0, 8).Select(k => ParamDefaults.Cell(row, ErVfxField(k))).FirstOrDefault(c => c is not null && System.Convert.ToInt32(c.Value) <= 0) is { } free)
                    Set(free, visual);
            }
            Beside(Ds3VfxFields.Select(f => Visuals.Embers(ParamDefaults.Int(ds3, f))).FirstOrDefault(id => id > 0));
            if (WetLook.Type(ds3) is > 0 and var wet)
                Beside(Visuals.Wet(wet));
            // A weapon enchant is only drawn while the effect is in an enchant state (stateInfo: 28 magic weapon, 62
            // fire, 151 lightning, 152 resin, 158 shield...). The two games share those numbers; a DS3 state is kept
            // only when Elden Ring's own enchants use the same one, so no DS3-only state reaches the game.
            int state = Int(ds3, "stateInfo");
            if (state > 0 && EnchantStates.Contains(state) && Ds3VfxFields.Any(f => Visuals.IsEnchant(ParamDefaults.Int(ds3, f)))
                && ParamDefaults.Cell(row, "stateInfo") is { } stateCell)
                Set(stateCell, state);
        }
        KeepCharacterState(ds3, row);
        HitKinds.Effect(ds3, row);
        return row;
    }

    /// <summary>
    /// The character states (stateInfo) an enemy's effect keeps from DS3: every one Elden Ring's own effects use too.
    /// The two games number them from one list (compared state by state on what the rows that carry them do, 2026-12-24:
    /// 8 unseen, 42 health regained, 110 counter damage, 143 revival, 155 super armour points, 267 sight range, 275 fires a
    /// behaviour row at intervals, 303-312 accumulators...), and the engine acts on the number:
    /// both programs take a damage-level override of state 120 only while the character's poise holds (Elden Ring 2.7.2
    /// 0x4F9500, DS3 1.15.2 0x9FFF10). Up to 1.0.1110 only 143 was kept, so an effect that is only its state, a
    /// counter or a frost aura did nothing. The ones none of its rows has but its program still acts on are kept too
    /// (<see cref="ProgramStates"/>). Left out: a state Elden Ring never uses (DS3's 105...), and 5, toxic
    /// in DS3 and scarlet rot in Elden Ring (toxic is ported as poison).
    /// <para>Revival: Sister Friede's phase-2 row carries 13132 (state 143): when she falls, Father Ariandel raises her,
    /// until phase 3's script takes it off. Without the state (1.0.949, 6 Dec overnight test) she died for good in
    /// phase 2. Not kept on an effect whose DS3 death the map events carry with a death animation
    /// (<see cref="Maps.Ds3DeathRules.HeldByEvents"/>: the Abyss Watchers' 6060). Those events hold the character with
    /// Set Character Immortality, the way Elden Ring's own bosses are held at 1 HP, and play the rise. With 143 on as
    /// well, the main Watcher went into Elden Ring's own revival hold at 0 HP (1.0.961: stuck at an empty bar), and when
    /// the phase change cleared 6060 after the phase 2 cutscene he died at once (1.0.973 playtest).</para>
    /// </summary>
    private IReadOnlySet<int> CharacterStates => _characterStates ??=
        _er.Rows.Where(r => r.ID < FirstNewId).Select(r => ParamDefaults.Int(r, "stateInfo")).Where(s => s > 0 && s != ToxicState)
            .Append(Enemies.TemplateEffects.ReviveState).Concat(ProgramStates)
            // A state another DS3 effect waits for (Qualifiers): the Jailers' 207, the Hornet Ring's 213, the Milkring's 291.
            .Concat(_ds3.Rows.SelectMany(r => Enumerable.Range(0, 3).Select(k => ParamDefaults.Int(r, $"ConditionHpChange{k}"))).Where(s => s > 0)).ToHashSet();

    /// <summary>
    /// DS3 states no Elden Ring effect has, though its program still asks for them the way DS3's does. Every place either
    /// program compares a state was listed and run for each number (DS3 1.15.2, Elden Ring 2.7.2, 2026-12-25):
    /// 24 can't cast (0xa014f2 / 0x4faed1), 96 dragon body (0x8c7263 / 0x660354), 102 weighed down (0x88d181 / 0x7ccad3: the
    /// Archive scholars' wax), 204 the great shield spells (0x9fd506 / 0x4f4c71), and the pair 331 and 332: whoever carries
    /// 331 doesn't see whoever carries 332 (0x41929d with 0x9e2f79 / 0x338120 with 0x435bd1). Up to PR 645 the pair was left
    /// out, so Slave Knight Gael saw you from the start (his 16188, and 16189, which his map's script keeps on you while you
    /// stand where you come in: region 5112830, by its own name "the last knight, off his nose").
    /// <para>283, 297 and 318 are Tears of Denial's and Dead Again's, which need rows of their own besides (<see cref="SystemRows"/>).</para>
    /// <para>Not here, though Elden Ring asks for them: what signs a player up online (106, 107, 138-141, 196, 280, 295, 317)
    /// and 319, 320 and 327, whose use in DS3 isn't settled.</para>
    /// </summary>
    private static readonly int[] ProgramStates = [24, 96, 102, 204, SystemRows.SavedState, SystemRows.CorpseState, SystemRows.CorpsesState, Unseeing, Unseen, SpellPort.ChimeState, WingedState];

    private const int Unseeing = 331, Unseen = 332;

    /// <summary>
    /// The state of the Winged Knights of the Grand Archives (effect 12180). No program asks for it: a sound event of their
    /// moves does, the only one of any DS3 enemy that waits for a state.
    /// </summary>
    internal const int WingedState = 65;

    private IReadOnlySet<int>? _characterStates;
    private const int ToxicState = 5;

    /// <summary>
    /// Whether an effect keeps its DS3 state (and is worth porting for it alone): an enemy's, and what an item, a spell or
    /// a weapon art gives the player (95 disguised, 8 unseen, 47 no sound and no fall damage, 54 silenced, 69 saved from
    /// death, 133 reads messages and heals...: Elden Ring's own items use the same numbers for the same things).
    /// </summary>
    internal bool KeepsCharacterState(PARAM.Row ds3) => CharacterStates.Contains(State(ds3)) && (_full || !OnlineStates.Contains(State(ds3)))
        && !(Maps.Ds3DeathRules.Loaded?.HeldByEvents.Contains(ds3.ID) ?? false);

    private void KeepCharacterState(PARAM.Row ds3, PARAM.Row row)
    {
        if (KeepsCharacterState(ds3) && ParamDefaults.Cell(row, "stateInfo") is { } cell)
            Set(cell, State(ds3));
    }

    /// <summary>
    /// An effect's state in Elden Ring's numbers. Three things moved:
    /// <para>DS3's 302 takes the player back to the last bonfire (Homeward Bone, Darksign, Coiled Sword Fragment, the Homeward
    /// miracle); Elden Ring's Memory of Grace does it with 16, on the same row the Darksign has in DS3 (3226).</para>
    /// <para>DS3 has a second pair for "doesn't see", 335 and 336 (0x4192bd, 0x9e2f91), on Darkeater Midir (16555) and on you
    /// while you stand below or beside him on the cliff road (16556). Elden Ring gave both numbers away: 335 is what
    /// its Crucible talisman does to critical hits, 336 belongs to the whistle. They become its one pair.</para>
    /// <para>DS3's 298 (Dragonscale Ring) keeps an effect's damage rates for critical hits alone: they are left out of every
    /// other blow (0x9fd4dd) and multiplied in only for a backstab or a riposte (0x9fd20a). Elden Ring does the same, step by
    /// step, with 335 (0x4f67ba, 0x4f6109), on a talisman with the same 0.7; its own 298 marks a player who sneaks and says
    /// nothing about damage. With the number kept as it was, the ring took 30% off everything, and off critical hits
    /// no more than off the rest.</para>
    /// <para>DS3 has two numbers for "sets off its behaviour row at every interval": 275, and 334 for the Spear of the Church
    /// alone, by the same code (0xa022e6 to 0xa023ce; 334 asks one more thing of its carrier first). The map's script puts
    /// them on Halflight: the great spears that come down 3.6 seconds after he does, and a volley of Holy Soulmass
    /// every 18 seconds. Elden Ring's 334 is no such thing, so up to PR 694 he fought with his sword and nothing else.</para>
    /// </summary>
    private static int State(PARAM.Row ds3) => ErState(ParamDefaults.Int(ds3, "stateInfo"));

    /// <summary>A DS3 state in Elden Ring's numbers (see <see cref="State"/>).</summary>
    internal static int ErState(int ds3State) => ds3State switch
    {
        302 => 16, SpearFiresRow => FiresRow, 335 => Unseeing, 336 => Unseen, CriticalGuardDs3 => CriticalGuard, var state => state,
    };

    internal const int CriticalGuardDs3 = 298, CriticalGuard = 335;
    private const int FiresRow = 275, SpearFiresRow = 334;

    /// <summary>
    /// States that sign a player up with the game's servers to be sent into other worlds (188 defender, 189 and 330 invader:
    /// DS3's covenant rings, Elden Ring's cipher rings). A ported item never does that.
    /// </summary>
    private static readonly HashSet<int> OnlineStates = [188, 189, 330];

    private HashSet<int>? _enchantStates;

    /// <summary>The stateInfo values of Elden Ring's own SpEffects whose visual rows draw a weapon enchant.</summary>
    private HashSet<int> EnchantStates
    {
        get
        {
            if (_enchantStates is not null)
                return _enchantStates;
            var enchantRows = _erVfx?.Rows.Where(v => ParamDefaults.Int(v, "effectType") is 1 or 2).Select(v => v.ID).ToHashSet() ?? [];
            return _enchantStates = _er.Rows.Where(r => r.ID < FirstNewId && Enumerable.Range(0, 8).Any(k => enchantRows.Contains(ParamDefaults.Int(r, ErVfxField(k)))))
                .Select(r => Int(r, "stateInfo")).Where(s => s > 0).ToHashSet();
        }
    }

    private readonly PARAM? _erVfx;

    private bool HasVisuals(PARAM.Row ds3) =>
        Visuals is not null && (WetLook.Type(ds3) > 0 || Ds3VfxFields.Select(f => ParamDefaults.Int(ds3, f)).Any(id => Visuals.Visible(id) || Visuals.Burns(id)));

    /// <summary>
    /// Gives the ported visual rows the Elden Ring IDs of their converted effects. The effect port runs after the
    /// weapons' own effects are ported, so the rows wait for it; a build whose effect port never ran calls this with
    /// an empty result, which leaves every row without an effect rather than with a DS3 number.
    /// </summary>
    public void BindVisuals(FxrPort.Result effects) => Visuals?.Bind(effects);

    public bool VisualsBound => Visuals is null || Visuals.IsBound;

    private static bool HasSharedValues(PARAM.Row ds3)
    {
        foreach (var field in SharedFields.Where(f => !f.StartsWith("effectTarget", StringComparison.Ordinal) && f != "effectEndurance" && f != "motionInterval" && f != "wepParamChange"))
            if (ds3[field]?.Value is { } v && IsSet(field, Convert.ToDouble(v)))
                return true;
        foreach (var (d, _) in RenamedFields)
            if (ds3[d]?.Value is { } v && IsSet(d, Convert.ToDouble(v)))
                return true;
        foreach (var (d, _) in ChainFields)
            if (Int(ds3, d) > 0)
                return true;
        return false;
    }

    // Rates are neutral at 1 (100 for the ...Rate ints), amounts at 0.
    private static bool IsSet(string field, double value) =>
        field.EndsWith("Rate", StringComparison.Ordinal) || field.EndsWith("Speed", StringComparison.Ordinal)
            ? Math.Abs(value - 1) > 1e-6 && Math.Abs(value - 100) > 1e-6 && value != 0
            : value != 0;

    private static bool SameEffect(PARAM.Row a, PARAM.Row b) =>
        StatusFields.Select(f => Int(a, f.Ds3) > 0).SequenceEqual(StatusFields.Select(f => Int(b, f.Ds3) > 0))
        && Int(a, "stateInfo") == Int(b, "stateInfo");

    private static string? StatusOf(PARAM.Row er)
    {
        var set = ErStatusFields.Where(f => Int(er, f) > 0).ToList();
        return set.Count == 1 ? set[0] : null;
    }

    private int NextBlock()
    {
        while (true)
        {
            int id = FirstNewId + _nextBlock++ * 100;
            if (Enumerable.Range(0, 100).All(k => _er[id + k] is null))
                return id;
        }
    }

    private PARAM.Row Copy(PARAM.Row from, int id, string? name)
    {
        var row = new PARAM.Row(id, name ?? "", _er.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = from.Cells[i].Value is byte[] b ? b.Clone() : from.Cells[i].Value;
        return row;
    }

    private static void CopyField(PARAM.Row from, string fromField, PARAM.Row to, string toField)
    {
        if (from[fromField]?.Value is not { } value || to[toField] is not { } cell || cell.Value is null)
            return;
        try
        {
            cell.Value = cell.Value switch
            {
                float => Convert.ToSingle(value),
                double => Convert.ToDouble(value),
                _ => Convert.ChangeType(Math.Round(Convert.ToDouble(value)), cell.Value.GetType()),
            };
        }
        catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException)
        {
            // Out of the Elden Ring field's range: keep the default.
        }
    }

    private static void Set(PARAM.Cell cell, int value)
    {
        try { cell.Value = Convert.ChangeType(value, cell.Value!.GetType()); }
        catch (OverflowException) { }
    }

    internal static int Int(PARAM.Row row, string field) =>
        row[field]?.Value is { } v and not byte[] ? Convert.ToInt32(v) : 0;

    private void Note(int ds3Id, string? name, int erId, string how, string detail) =>
        _report.Add($"{ds3Id}\t{name}\t{erId}\t{how}\t{detail}");

    /// <summary>
    /// Gives each ported weapon (every affinity row) its DS3 base weapon's status on hit and equipped effects, in the
    /// slots its Elden Ring template leaves free, with the passive-effect text Elden Ring shows for that status.
    /// </summary>
    public void ApplyWeapons(IEnumerable<WeaponPlan> plans, PARAM ds3Weapons, PARAM erWeapons)
    {
        // The menu text Elden Ring's own weapons show for each status. A weapon's texts (spEffectMsgId0-2) are a
        // list in menu order, not one text per spEffectBehaviorId slot: the Cold Great Knife has blood in behaviour
        // slot 0 and frost in slot 1, but its texts are 6601 (frost) then 6501 (blood). Pairing slot with slot made
        // frost vote for blood's text (and Vordt's Great Hammer list "Blood loss buildup"), so the vote only counts
        // weapons with a single status and a single text, which pair unambiguously.
        var messageVotes = new Dictionary<string, Dictionary<int, int>>();
        foreach (var r in erWeapons.Rows.Where(r => r.ID < WeaponPort.FirstNewId))
        {
            var kinds = Enumerable.Range(0, 3).Select(s => Int(r, $"spEffectBehaviorId{s}")).Where(id => id > 0)
                .Select(id => _er[id] is { } effect ? StatusOf(effect) : null).Where(k => k is not null).Distinct().ToList();
            var texts = Enumerable.Range(0, 3).Select(s => Int(r, $"spEffectMsgId{s}")).Where(m => m > 0).Distinct().ToList();
            if (kinds.Count != 1 || texts.Count != 1)
                continue;
            if (!messageVotes.TryGetValue(kinds[0]!, out var votes))
                messageVotes[kinds[0]!] = votes = [];
            votes[texts[0]] = votes.GetValueOrDefault(texts[0]) + 1;
        }
        var messages = messageVotes.ToDictionary(v => v.Key, v => v.Value.MaxBy(x => x.Value).Key);
        Console.WriteLine("weapon effects: menu text per status (spEffectMsgId): " + string.Join(", ", messages.OrderBy(m => m.Key).Select(m => $"{m.Key} {m.Value}")));

        int weapons = 0, slots = 0;
        foreach (var plan in plans.Where(p => p.Status == "port"))
        {
            var source = ds3Weapons[plan.Ds3Id]!;
            var onHit = Enumerable.Range(0, 3).Select(s => Int(source, $"spEffectBehaviorId{s}")).Where(id => id > 0)
                .Select(id => (Ds3: id, Er: Port(id))).Where(t => t.Er > 0).ToList();
            var equipped = Enumerable.Range(0, 3).Select(s => Int(source, $"residentSpEffectId{s}")).Where(id => id > 0)
                .Select(id => (Ds3: id, Er: Port(id))).Where(t => t.Er > 0).ToList();
            if (onHit.Count + equipped.Count == 0)
                continue;
            weapons++;
            foreach (var row in erWeapons.Rows.Where(r => r.ID >= plan.NewId!.Value && r.ID < plan.NewId.Value + 10000))
            {
                foreach (var (ds3Id, erId) in onHit)
                {
                    int slot = Enumerable.Range(0, 3).FirstOrDefault(s => Int(row, $"spEffectBehaviorId{s}") <= 0, -1);
                    if (slot < 0)
                        break;
                    Set(row[$"spEffectBehaviorId{slot}"]!, erId);
                    // The text goes in the first free text slot (the list is in menu order, see above), if the status
                    // has one; vanilla never uses text 0, so 0 and -1 both count as free.
                    int textSlot = Enumerable.Range(0, 3).FirstOrDefault(s => Int(row, $"spEffectMsgId{s}") <= 0, -1);
                    if (textSlot >= 0 && _er[erId] is { } e && StatusOf(e) is { } kind && messages.TryGetValue(kind, out var msg))
                        Set(row[$"spEffectMsgId{textSlot}"]!, msg);
                    slots++;
                }
                var residentFields = new[] { "residentSpEffectId", "residentSpEffectId1", "residentSpEffectId2" };
                foreach (var (_, erId) in equipped)
                {
                    var field = residentFields.FirstOrDefault(f => row[f] is not null && Int(row, f) <= 0);
                    if (field is null)
                        break;
                    Set(row[field]!, erId);
                    slots++;
                }
            }
        }
        Console.WriteLine($"weapon effects: {weapons} weapons got DS3 effects ({slots} slots over their affinity rows); {Summary}");
    }

    /// <summary>
    /// DS3 effect -> the row the weapon port gave it, read from the report port-weapons wrote (empty when there is
    /// none). The map scripts name an effect the player's ported weapon carries by this row (MapEvents), not by the
    /// enemy port's 700,000,000 + ID: the Storm Ruler's charge (11421, "Applied by Storm King") is the one DS3 effect
    /// both a weapon and the scripts use (census of the ported maps' scripts, 2026-11-23), and the Yhorm fight's
    /// script checked a row the sword never put on.
    /// </summary>
    public static Dictionary<long, long> ReadWeaponTable(PorterContext ctx, string file = "weapon-effects.tsv")
    {
        var map = new Dictionary<long, long>();
        var path = ctx.WorkPath("reports", file);
        if (File.Exists(path))
            foreach (var line in File.ReadLines(path).Skip(1))
                if (line.Split('\t') is { Length: >= 3 } cols && long.TryParse(cols[0], out var ds3) && long.TryParse(cols[2], out var er) && er > 0)
                    map.TryAdd(ds3, er);
        return map;
    }

    /// <summary>
    /// speffect-plan: ports the given DS3 effects on the game files' params (as weapon effects, or as equipped effects
    /// after "equip") and prints what each row became: duration, state, icon and the Elden Ring row it started from.
    /// Nothing is written. For checking buff icons and durations without a rebuild.
    /// </summary>
    public static int Plan(PorterContext ctx, IReadOnlyList<string> args)
    {
        bool equip = args.Count > 0 && args[0].Equals("equip", StringComparison.OrdinalIgnoreCase);
        var ids = args.Skip(equip ? 1 : 0).Select(int.Parse).ToList();
        var er = ctx.LoadParams(PorterGame.EldenRing);
        var ds3 = ctx.LoadParams(PorterGame.DarkSouls3);
        var port = new SpEffectPort(er, ds3);
        if (equip && er.Get("EquipParamAccessory") is { } acc)
            port.TalismanStates = TalismanStatesOf(acc, port._er, RingPort.FirstNewId);
        Console.WriteLine("DS3 id\tDS3 name\tDS3 duration\tDS3 state\tDS3 icon\tER id\tER duration\tER state\tER icon\tbased on");
        foreach (var id in ids)
        {
            int newId = equip ? port.PortEquipped(id) : port.Port(id);
            var d = port._ds3[id];
            var e = newId > 0 ? port._er[newId] : null;
            string Dur(PARAM.Row? r) => r?["effectEndurance"]?.Value?.ToString() ?? "";
            Console.WriteLine(string.Join('\t', id, d?.Name, Dur(d), d is null ? "" : Int(d, "stateInfo"), d is null ? "" : Int(d, "iconId"), newId, Dur(e),
                e is null ? "" : Int(e, "stateInfo"), e is null ? "" : Int(e, "iconId"), d is not null && port.ErBase(d) > 0 ? port.ErBase(d) : ""));
        }
        return 0;
    }

    public const string ReportFile = "weapon-effects.tsv";

    /// <summary>
    /// The Elden Ring row of every DS3 effect the weapons, moves, spells and items give, from the report port-weapons wrote
    /// (its rows are numbered as they come, so only the report knows them). Empty when there is none.
    /// </summary>
    public static Dictionary<int, int> ReadReport(PorterContext ctx)
    {
        var path = ctx.WorkPath("reports", ReportFile);
        return File.Exists(path) ? ReadReport(File.ReadLines(path)) : [];
    }

    internal static Dictionary<int, int> ReadReport(IEnumerable<string> lines)
    {
        var rows = new Dictionary<int, int>();
        foreach (var line in lines)
            if (line.Split('\t') is [var ds3, _, var er, ..] && int.TryParse(ds3, out var d) && int.TryParse(er, out var e) && d > 0 && e > 0)
                rows[d] = e;
        return rows;
    }

    public void WriteReport(PorterContext ctx, string file = ReportFile)
    {
        var path = ctx.WorkPath("reports", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, _report);
    }
}
