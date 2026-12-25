using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How a DS3 item is used: when it may be, the move, the question asked first, the glow, and the stats that raise what
/// it throws. A ported item is a copy of an Elden Ring row (<see cref="GoodsPort.Templates"/>), and until this its use
/// stayed that item's: a Firebomb needed an empty Cracked Pot like the Fire Pot, the Homeward Bone was refused wherever
/// Memory of Grace is and asked an empty question, souls were used up one by one, a resin always went on the right-hand
/// weapon, and a Divine Blessing was eaten with the move and glow of the Phantom Bloody Finger.
/// <para>
/// Paramdex leaves many of DS3's fields here unnamed or misnames them. Elden Ring's row is DS3's with fields added, so a
/// field between two that both games name is known by its place, and the items bear it out: "useSelected" is set on the
/// souls as canMultiUse is on the runes, "useBulletMaxNum" on the throwing knives and bundles as isEnableFastUseItem is
/// on Elden Ring's darts and drawstring greases, and the three fields before the flags hold the numbers of effects, the
/// same ones in both games for the souls, the flasks and the finger that invades (304010, 301000, 305010...).
/// </para>
/// </summary>
public static class GoodsUse
{
    /// <summary>DS3's field -> Elden Ring's, by place; values mean the same.</summary>
    internal static readonly (string Ds3, string Er)[] ByPlace =
    [
        // Several of them used at once (the souls), and used without stopping (knives, bundles).
        ("useSelected", "canMultiUse"), ("useBulletMaxNum", "isEnableFastUseItem"),
        // On a ladder; while embered (Elden Ring: with a Great Rune at work); while the sign of a phantom is awaited.
        ("isLadder", "enable_Ladder"), ("isLoadOfCinder", "enable_ActiveBigRune"), ("isMultiPlay", "isUseMultiPlayPreparation"),
        ("isNetPenalized", "isUseMultiPenaltyOnly"),
        // Whether the box refills it: 0 never, 1 what is spent (souls, titanite), 2 consumables.
        ("menuAdhocType", "autoReplenishType"),
    ];

    /// <summary>The effects an item plays while it is used: in the hand, as it takes, and on the body. DS3's names are wrong.</summary>
    internal static readonly (string Ds3, string Er)[] Effects =
        [("refVirtualWepId", "castSfxId"), ("replaceItemId_BySpEffect", "fireSfxId"), ("replaceTriggerSpEffectId", "effectSfxId")];

    /// <summary>
    /// DS3's use moves (goodsUseAnim) that Elden Ring's player script has no move for, or another one, and the move of
    /// the Elden Ring item that does the same. All others are the same number for the same move: 0 eat, 1 resin, 2 and 3
    /// throw, 4 binoculars, 5 repair, 6 pray, 7 and 8 lay down, 9 crush, 16 and 17 in one motion, 20 over the shoulder.
    /// </summary>
    internal static readonly IReadOnlyDictionary<int, int> Moves = new Dictionary<int, int>
    {
        [11] = 12, [12] = 12, [23] = 12, [24] = 12, // the dragon stones: Rock Heart (12), which turns you into a dragon
        [21] = 0,   // Siegbräu, drunk from its mug: eaten or drunk from the hand
        [22] = 52,  // the white branch: Mimic's Veil (52), which turns you into an object
        [25] = 8,   // the spear fragments, laid down like a sign
        [26] = 17,  // Church Guardian Shiv, a fan of blades: Fan Daggers (17)
    };

    /// <summary>The move of Elden Ring's a DS3 item is used with (goodsUseAnim, a byte there: -1 none is 255).</summary>
    public static int Move(int ds3) => Moves.TryGetValue(ds3, out var er) ? er : unchecked((byte)ds3);

    /// <summary>DS3's materials (2) are its titanite and gems, which Elden Ring keeps with its smithing stones (14); its own 2 is for crafting.</summary>
    public static int Kind(int ds3GoodsType) => ds3GoodsType == 2 ? 14 : ds3GoodsType;

    /// <summary>
    /// The question before it is used (opmeMenuType). DS3's 11 and 12 (Homeward Bone, Darksign) list bonfires to choose
    /// from; Elden Ring gave its Memory of Grace the plain yes or no (1) with the Darksign's own message number.
    /// </summary>
    public static int Question(int ds3) => ds3 is 11 or 12 ? 1 : ds3;

    /// <summary>
    /// DS3's lines over that list of bonfires, as what a yes or no needs to ask. DS3's own words for the choice are
    /// "Bonfire last rested at" (10011952) and "Select destination. All souls will be lost." (10011954).
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string> Questions = new Dictionary<int, string>
    {
        [10011950] = "Return to the bonfire last rested at?",
        [10011954] = "Return to the bonfire last rested at? All souls will be lost.",
    };

    /// <summary>Elden Ring's fields for what DS3 has no notion of: the container a pot goes in, the tutorial its pickup opens.</summary>
    internal static readonly (string Field, int Value)[] None = [("potGroupId", -1), ("itemGetTutorialFlagId", 0)];

    /// <summary>Paramdex's name of DS3's "can be left on the ground" carries its type ("drop [ON_OFF]").</summary>
    private static PARAM.Cell? Leave(PARAM.Row ds3) => ParamDefaults.Cell(ds3, "drop") ??
        ds3.Cells.FirstOrDefault(c => c.Def.InternalName.StartsWith("drop [", StringComparison.Ordinal));

    /// <summary>Whether DS3 lets the item be left on the ground. "isDrop" there is "can be thrown away".</summary>
    public static bool CanBeLeft(PARAM.Row ds3) => Leave(ds3)?.Value is { } v and not byte[] && Convert.ToInt32(v) != 0;

    /// <summary>What the row of a ported item says about its use, but for what it does (GoodsPort.Refer) and what <see cref="Bound"/> adds.</summary>
    /// <param name="handEffects">The numbers (sfxVariationId) Elden Ring's own items use: DS3's others name no effect there.</param>
    public static void Copy(PARAM.Row ds3, PARAM.Row er, IReadOnlySet<int> handEffects)
    {
        foreach (var (from, to) in ByPlace)
            ParamDefaults.Copy(ds3, from, er, to);
        foreach (var (field, value) in None)
            ParamDefaults.Set(er, field, value);
        ParamDefaults.Set(er, "isDrop", CanBeLeft(ds3) ? 1 : 0);
        ParamDefaults.Set(er, "goodsUseAnim", Move(ParamDefaults.Int(ds3, "goodsUseAnim")));
        if (ParamDefaults.Int(ds3, "sfxVariationId") is var hand && handEffects.Contains(hand))
            ParamDefaults.Set(er, "sfxVariationId", hand);
        int question = Question(ParamDefaults.Int(ds3, "opmeMenuType")), words = ParamDefaults.Int(ds3, "yesNoDialogMessageId");
        ParamDefaults.Set(er, "opmeMenuType", question);
        ParamDefaults.Set(er, "yesNoDialogMessageId", question != 0 && words > 0 ? MapText.Message(words) : -1);
        // The state that forbids it. The items DS3 also refuses in a fight that must not be left (the fourth of its place
        // flags, which goes by its regions' event flags) keep the state that forbids Memory of Grace.
        int forbids = ParamDefaults.Int(ds3, "useLimitCategory2");
        if (forbids > 0 || ParamDefaults.Int(ds3, "isPlayRegion2") == 0)
            ParamDefaults.Set(er, "useLimitSpEffectType", Math.Max(forbids, 0));
    }

    /// <summary>
    /// What ties a used item to other tables: its effects, which exist once every wanted one is converted
    /// (<see cref="Bind"/>), and the hidden weapon that says which stats raise what it throws.
    /// </summary>
    public sealed class Bound(PARAM? ds3Weapons, PARAM? erWeapons, ScalingStats? stats)
    {
        /// <summary>The hidden weapons' rows are this + DS3's (1100 to 2100); Elden Ring's stand at 170000 and 830000.</summary>
        public const int FirstWeapon = 880_000;

        private readonly List<(PARAM.Row Row, string Field, int Fxr)> _effects = [];
        private readonly Dictionary<int, int> _weapons = [];

        /// <summary>The DS3 effects the items play.</summary>
        public IEnumerable<int> Wanted => _effects.Select(e => e.Fxr).Distinct();
        public int Weapons => _weapons.Values.Count(id => id > 0);

        public void Add(PARAM.Row ds3, PARAM.Row er)
        {
            foreach (var (from, to) in Effects)
            {
                ParamDefaults.Set(er, to, -1);
                if (ParamDefaults.Int(ds3, from) is > 0 and var fxr)
                    _effects.Add((er, to, fxr));
            }
            ParamDefaults.Set(er, "refVirtualWepId", Weapon(ParamDefaults.Int(ds3, "reinforceParamWeapon")));
        }

        /// <summary>Gives each item the number its effects were converted to; returns how many weren't.</summary>
        public int Bind(Func<int, int?> converted)
        {
            int missing = 0;
            foreach (var (row, field, fxr) in _effects)
                if (converted(fxr) is { } id)
                    ParamDefaults.Set(row, field, id);
                else
                    missing++;
            return missing;
        }

        // DS3's field -> Elden Ring's: how much each stat gives, and by which curve for each kind of damage.
        private static readonly (string Ds3, string Er)[] Scaling =
        [
            ("correctStrength", "correctStrength"), ("correctAgility", "correctAgility"), ("corretMagic", "correctMagic"),
            ("corretFaith", "correctFaith"), ("correctLuck", "correctLuck"), ("correctType", "correctType_Physics"),
            ("Unk21", "correctType_Magic"), ("Unk22", "correctType_Fire"), ("Unk23", "correctType_Thunder"), ("Unk26", "correctType_Dark"),
            ("AtkThrowEscapeA", "correctType_Poison"), ("AtkThrowEscapeB", "correctType_Blood"),
        ];

        /// <summary>
        /// Elden Ring's row for the weapon a DS3 item throws with (its damage is the attack's, times what the stats give by
        /// this row), or -1. Everything but the scaling is what Elden Ring's own such row has.
        /// </summary>
        private int Weapon(int ds3)
        {
            if (ds3 <= 0)
                return -1;
            if (_weapons.TryGetValue(ds3, out var done))
                return done;
            int id = FirstWeapon + ds3;
            var template = erWeapons?[830000] ?? erWeapons?[170000];
            if (ds3Weapons?[ds3] is not { } source || template is null || erWeapons![id] is not null)
                return _weapons[ds3] = -1;
            var row = new PARAM.Row(id, "[DS3 port] what stats give a thrown item", erWeapons.AppliedParamdef);
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = template.Cells[i].Value is byte[] b ? b.Clone() : template.Cells[i].Value;
            foreach (var (from, to) in Scaling)
                ParamDefaults.Copy(source, from, row, to);
            if (stats?.Port(ParamDefaults.Int(source, "attackElementCorrectId")) is { } set)
                ParamDefaults.Set(row, "attackElementCorrectId", set);
            erWeapons.Rows.Add(row);
            erWeapons.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            return _weapons[ds3] = id;
        }
    }
}
