using DarkSign.Porter.Maps;
using SoulsFormats;
using static DarkSign.Porter.EffectSelfTest;

namespace DarkSign.Porter;

/// <summary>Offline checks of <see cref="GoodsUse"/> on small params built in memory (part of effects-selftest).</summary>
internal static class GoodsUseSelfTest
{
    private const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, U8 = PARAMDEF.DefType.u8, S8 = PARAMDEF.DefType.s8, F32 = PARAMDEF.DefType.f32,
        S16 = PARAMDEF.DefType.s16, U16 = PARAMDEF.DefType.u16;

    public static void Run(Action<bool, string> check)
    {
        var ds3 = Param(("refId1", S32), ("refId2", S32), ("refCategory", U8), ("goodsType", U8), ("goodsUseAnim", S8), ("isConsume", U8), ("isDrop", U8),
            ("drop [ON_OFF]", U8), ("canMultiUse", U8), ("useSelected", U8), ("useBulletMaxNum", U8), ("isLadder", U8), ("menuAdhocType", U8),
            ("isPlayRegion2", U8), ("useLimitCategory2", S16), ("SuppleItemType", U8), ("opmeMenuType", U8), ("yesNoDialogMessageId", S32), ("sfxVariationId", S32),
            ("refVirtualWepId", S32), ("replaceItemId_BySpEffect", S32), ("replaceTriggerSpEffectId", S32), ("reinforceParamWeapon", S32));
        var er = Param(("refId_default", S32), ("refId_1", S32), ("refCategory", U8), ("goodsType", U8), ("goodsUseAnim", U8), ("isConsume", U8), ("iconId", U16),
            ("isDiscard", U8), ("isDrop", U8), ("canMultiUse", U8), ("isEnableFastUseItem", U8), ("enable_Ladder", U8), ("autoReplenishType", U8),
            ("useLimitSpEffectType", S16), ("suppleType", U8), ("opmeMenuType", U8), ("yesNoDialogMessageId", S32), ("sfxVariationId", S32),
            ("castSfxId", S32), ("fireSfxId", S32), ("effectSfxId", S32), ("refVirtualWepId", S32), ("potGroupId", S16), ("itemGetTutorialFlagId", S32), ("sortId", S32));
        // Elden Ring's Phantom Bloody Finger (the first row of its kind), Memory of Grace, Fire Pot, Fire Grease, a rune, a cure, Fan Daggers, a flask.
        Add(er, 107, ("isConsume", 1), ("iconId", 1), ("refCategory", 2), ("goodsUseAnim", 66), ("castSfxId", 305040), ("sfxVariationId", -1));
        Add(er, 115, ("iconId", 2), ("refCategory", 2), ("goodsUseAnim", 6), ("useLimitSpEffectType", 465), ("effectSfxId", 302060), ("sfxVariationId", -1));
        Add(er, 300, ("isConsume", 1), ("iconId", 3), ("refCategory", 1), ("goodsUseAnim", 3), ("potGroupId", 1), ("itemGetTutorialFlagId", 710580),
            ("refVirtualWepId", 830000), ("sfxVariationId", 5), ("isDrop", 0));
        Add(er, 900, ("isConsume", 1), ("iconId", 4), ("refCategory", 2), ("goodsUseAnim", 0), ("sfxVariationId", 12), ("enable_Ladder", 1));
        Add(er, 1000, ("isConsume", 0), ("iconId", 5), ("goodsUseAnim", 10), ("suppleType", 1));
        Add(er, 1001, ("isConsume", 0), ("iconId", 6), ("goodsUseAnim", 19), ("suppleType", 2));
        Add(er, 1700, ("isConsume", 1), ("iconId", 7), ("refCategory", 1), ("goodsUseAnim", 17), ("sfxVariationId", 17));
        Add(er, 2900, ("isConsume", 1), ("iconId", 8), ("refCategory", 2), ("goodsUseAnim", 9), ("canMultiUse", 1), ("sfxVariationId", 60));

        Add(ds3, 292, ("refId1", 110), ("refCategory", 1), ("goodsUseAnim", 3), ("isConsume", 1), ("isDrop", 1), ("drop [ON_OFF]", 1), ("sfxVariationId", 5),
            ("refVirtualWepId", 300120), ("reinforceParamWeapon", 1400), ("menuAdhocType", 2));
        Add(ds3, 303, ("refId1", 111), ("refCategory", 1), ("goodsUseAnim", 3), ("isConsume", 1), ("reinforceParamWeapon", 1400));
        Add(ds3, 240, ("refId1", 220), ("refCategory", 1), ("goodsUseAnim", 0), ("isConsume", 1), ("isLadder", 1), ("useLimitCategory2", 222),
            ("refVirtualWepId", 301010), ("replaceItemId_BySpEffect", 301011), ("replaceTriggerSpEffectId", -1), ("sfxVariationId", 1));
        Add(ds3, 315, ("refId1", 230), ("refCategory", 1), ("goodsUseAnim", 26), ("isConsume", 1), ("useBulletMaxNum", 1));
        Add(ds3, 350, ("refId1", 3220), ("refCategory", 2), ("goodsUseAnim", 6), ("isPlayRegion2", 1), ("opmeMenuType", 11), ("yesNoDialogMessageId", 10011950));
        Add(ds3, 274, ("refId1", 3230), ("refCategory", 2), ("goodsUseAnim", 6), ("yesNoDialogMessageId", 10011950), ("canMultiUse", 1));
        Add(ds3, 400, ("refId1", 3300), ("refCategory", 2), ("goodsUseAnim", 9), ("isConsume", 1), ("useSelected", 1), ("isDrop", 1));
        Add(ds3, 712, ("refId1", 3400), ("refCategory", 2), ("goodsUseAnim", 9), ("isConsume", 1), ("opmeMenuType", 1), ("yesNoDialogMessageId", 10010812));
        Add(ds3, 330, ("refId1", 2100), ("refId2", 2300), ("refCategory", 2), ("goodsUseAnim", 1), ("isConsume", 1));
        Add(ds3, 150, ("SuppleItemType", 1), ("useLimitCategory2", 222), ("goodsUseAnim", 10));

        // The hidden weapon behind a firebomb: strength and dexterity by DS3's curve for fire.
        var ds3Weapons = Param(("correctStrength", F32), ("correctAgility", F32), ("correctType", U8), ("Unk22", U8), ("attackElementCorrectId", S32));
        Add(ds3Weapons, 1400, ("correctStrength", 140), ("correctAgility", 80), ("Unk22", 3), ("attackElementCorrectId", 1000));
        var erWeapons = Param(("correctStrength", F32), ("correctAgility", F32), ("correctType_Physics", U8), ("correctType_Fire", U8), ("attackElementCorrectId", S32), ("attackBaseFire", U16));
        Add(erWeapons, 830000, ("correctStrength", 100), ("correctAgility", 25), ("correctType_Fire", 4), ("attackElementCorrectId", 200300), ("attackBaseFire", 100));
        Add(erWeapons, 1_000_000, ("correctStrength", 1));

        var names = new Dictionary<int, string> { [292] = "Firebomb", [303] = "Stalk Dung Pie", [240] = "Divine Blessing", [315] = "Church Guardian Shiv", [350] = "Homeward Bone",
            [274] = "Purging Stone", [400] = "Fading Soul", [712] = "Soul of Champion Gundyr", [330] = "Charcoal Pine Resin", [150] = "Estus Flask" };
        var refs = new GoodsPort.Refs(null, null, null) { Use = new GoodsUse.Bound(ds3Weapons, erWeapons, null) };
        var lines = GoodsPort.Port(ds3, er, new HashSet<int>(), names, new Dictionary<int, string> { [1000] = "Flask of Crimson Tears" }, refs, null, null).ToDictionary(l => l.Ds3Id);
        PARAM.Row Of(int id) => er[GoodsPort.FirstNewId + id]!;
        int Is(int id, string field) => ParamDefaults.Int(Of(id), field);

        check(Is(292, "potGroupId") == -1 && Is(292, "itemGetTutorialFlagId") == 0 && lines[292].Detail.Contains("template 300") && Is(292, "autoReplenishType") == 2 && Is(292, "isDrop") == 1,
            "goods: a firebomb needs no Cracked Pot and opens no tutorial, though it is built on the Fire Pot; the box refills it and it can be left");
        var bomb = erWeapons[Is(292, "refVirtualWepId")];
        check(bomb is { ID: GoodsUse.Bound.FirstWeapon + 1400 } && Is(303, "refVirtualWepId") == bomb.ID && refs.Use.Weapons == 1 && ParamDefaults.Int(bomb, "correctStrength") == 140
            && ParamDefaults.Int(bomb, "correctAgility") == 80 && ParamDefaults.Int(bomb, "correctType_Fire") == 3 && ParamDefaults.Int(bomb, "attackBaseFire") == 100
            && erWeapons.Rows.Select(r => r.ID).SequenceEqual(erWeapons.Rows.Select(r => r.ID).Order()),
            "goods: what stats give a thrown item is DS3's, in one hidden weapon row for all items that share it, the rest of it Elden Ring's");
        check(Is(240, "goodsUseAnim") == 0 && lines[240].Detail.Contains("template 900") && Is(240, "enable_Ladder") == 1 && Is(240, "useLimitSpEffectType") == 222
            && Is(240, "sfxVariationId") == 12 && Is(240, "refVirtualWepId") == -1,
            "goods: a Divine Blessing (a bullet, eaten) is used like what Elden Ring eats, not like its first row; an effect number Elden Ring's items don't use isn't taken");
        check(Is(315, "goodsUseAnim") == 17 && Is(315, "isEnableFastUseItem") == 1 && lines[315].Detail.Contains("template 1700"),
            "goods: DS3's use moves Elden Ring has none for are the nearest item's (a fan of blades is thrown as Fan Daggers are), and quick items stay quick");
        check(Is(350, "opmeMenuType") == 1 && Is(350, "yesNoDialogMessageId") == MapText.Message(10011950) && Is(350, "useLimitSpEffectType") == 465,
            "goods: the Homeward Bone asks yes or no in its own words, and is refused where Memory of Grace is");
        check(Is(274, "useLimitSpEffectType") == 0 && Is(274, "opmeMenuType") == 0 && Is(274, "yesNoDialogMessageId") == -1 && Is(274, "canMultiUse") == 0,
            "goods: a Purging Stone, built on Memory of Grace too, asks nothing and isn't refused there");
        check(Is(400, "canMultiUse") == 1 && Is(712, "canMultiUse") == 0 && Is(400, "isDiscard") == 1 && Is(400, "isDrop") == 0
            && Is(712, "yesNoDialogMessageId") == MapText.Message(10010812),
            "goods: several souls can be used at once, a boss's soul asks first with DS3's words");
        check(refs.Ds3SpEffects.Contains(2100) && refs.Ds3SpEffects.Contains(2300) && lines[330].Detail.Contains("2300"),
            "goods: a resin's effect for the left-hand weapon is ported beside the one for the right");
        check(ParamDefaults.Int(er[1000]!, "useLimitSpEffectType") == 222 && ParamDefaults.Int(er[1001]!, "useLimitSpEffectType") == 0,
            "goods: Elden Ring's flask of health is refused in the state that refuses Estus, the other flask isn't");

        check(refs.Use.Wanted.Order().SequenceEqual([300120, 301010, 301011]) && Is(240, "castSfxId") == -1, "goods: the effects of the items' use are asked for, and none shows until it is converted");
        int missing = refs.Use.Bind(fxr => fxr == 301011 ? null : fxr + 1);
        check(missing == 1 && Is(240, "castSfxId") == 301011 && Is(240, "fireSfxId") == -1 && Is(240, "effectSfxId") == -1 && Is(292, "castSfxId") == 300121,
            "goods: an item in use shows DS3's effects, not its template's");
        check(GoodsUse.Move(-2) == 254 && GoodsUse.Move(-1) == 255 && GoodsUse.Move(9) == 9 && GoodsUse.Kind(2) == 14 && GoodsUse.Kind(1) == 1,
            "goods: the use moves below zero are Elden Ring's 254 (an empty flask) and 255 (none), and DS3's gems lie with the smithing stones");
        check(GoodsUse.Questions.Values.All(q => q.EndsWith('?') || q.EndsWith('.')) && GoodsUse.Questions.ContainsKey(10011950) && GoodsUse.Questions.ContainsKey(10011954),
            "goods: the Homeward Bone and the Darksign have a question that takes yes or no");
    }
}
