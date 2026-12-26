using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    /// <summary>A param with these fields; a row's values are given by name, everything else is 0 (or <paramref name="neutral"/>'s value).</summary>
    internal static PARAM PeopleParam(string type, (string Field, PARAMDEF.DefType Type, object Neutral)[] fields, params (int Id, (string Field, object Value)[] Values)[] rows)
    {
        var def = new PARAMDEF { ParamType = type, DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        foreach (var (field, kind, neutral) in fields)
            def.Fields.Add(new PARAMDEF.Field(def, kind, field) { Default = neutral });
        var param = new PARAM { ParamType = type, Rows = [] };
        param.ApplyParamdef(def);
        foreach (var (id, values) in rows)
        {
            var row = new PARAM.Row(id, $"row {id}", def);
            foreach (var (field, value) in values)
                row[field].Value = Convert.ChangeType(value, row[field].Value.GetType());
            param.Rows.Add(row);
        }
        return param;
    }

    private static void PeopleDs3Values()
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, U8 = PARAMDEF.DefType.u8, F32 = PARAMDEF.DefType.f32, U32 = PARAMDEF.DefType.u32;
        (string, PARAMDEF.DefType, object)[] slots(string name) => [.. Enumerable.Range(0, TemplateEffects.Slots).Select(k => (name + k, S32, (object)0))];
        int Get(PARAM.Row? row, string field) => Convert.ToInt32(row!.Cells.First(c => c.Def.InternalName == field).Value);

        // Elden Ring's people: the shared effects (5400, 90100) on both; area scaling 19365, an eye glow 18699, a pose
        // 9857 and lips 9630 on Millicent's.
        PARAM ErNpc() => PeopleParam("NPC_PARAM_ST",
            [("threatLv", U32, 1u), ("teamType", U8, (byte)0), ("nameId", S32, 0), ("getSoul", U32, 0u), ("isSoulGetByBoss", U8, (byte)0), ("isHitRumble", U8, (byte)0), ("disableRespawn", U8, (byte)0),
                ("isEnableNeckTurn", U8, (byte)0), ("disableInitializeDead", U8, (byte)0), ("isWeakF", U8, (byte)0), ("isStealthTarget", U8, (byte)1), ("knockbackParamId", U8, (byte)0), ("roleNameId", S32, -1), ("hp", U32, 1551u), ("itemLotId_enemy", S32, -1),
                ("itemLotId_map", S32, -1), ("GameClearSpEffectID", S32, 0), ("multiPlayCorrectionParamId", S32, 200), ("estusFlaskRecoveryParamId", S32, -1), ("estusFlaskLotPoint", S32, 0), ("npcPlayerWeightType", U8, (byte)1), ("WanderGhostPhantomId", S32, -1), .. slots("spEffectID")],
            (523480030, [("nameId", 134800), ("roleNameId", 7), ("itemLotId_map", 111800), ("GameClearSpEffectID", 19508), ("spEffectID0", 5400), ("spEffectID3", 19365),
                ("spEffectID13", 90100), ("spEffectID20", 9857), ("spEffectID21", 18699), ("spEffectID22", 9630)]),
            (523600034, [("nameId", 136000), ("spEffectID0", 5400), ("spEffectID13", 90100)]));
        var ds3Npc = PeopleParam("NPC_PARAM_ST",
            [("NameId", S32, 0), ("getSoul", U32, 0u), ("isSoulGetByBoss", U8, (byte)0), ("isMultModeBoss", U8, (byte)0), ("disableRespawn", U8, (byte)0), ("isEnableNeckTurn", U8, (byte)0),
                ("disableIntiliazeDead", U8, (byte)0), ("isWeakA", U8, (byte)0), ("knockbackParamId", U8, (byte)0), ("Hp", U32, 0u), ("GameClearSpEffectID", S32, 0), ("MultiPlayCorrectionId", S32, -1), ("EstusFlaskParamId", S32, 1001), ("HP&MP_RestoreId0", S32, 1500), ("spNpcType [ON_OFF]", U8, (byte)1), ("subPhantomParamId", S32, 76), .. slots("spEffectId")],
            (25203, [("NameId", 8000), ("getSoul", 1000), ("isSoulGetByBoss", 1), ("disableRespawn", 1), ("isWeakA", 1), ("GameClearSpEffectID", 7430), ("spEffectId3", 225203), ("spEffectId31", 999)]));
        var effects = PeopleParam("SP_EFFECT_PARAM_ST",
            [.. PeopleLevels.Fields.Select(f => (f, F32, (object)1f)), ("fakeTargetIgnore", U8, (byte)0), ("animIdOffset", S32, -1), ("vfxId", S32, -1)],
            (5400, []), (90100, [("fakeTargetIgnore", 1)]), (19365, [("maxHpRate", 6.004f)]), (18699, [("vfxId", 53211)]), (9857, [("animIdOffset", 357000000)]), (9630, []),
            (ChrEffects.SpEffectId(225203), [("maxHpRate", 1.2f)]), (ChrEffects.SpEffectId(7430), [("maxHpRate", 2.355f)]));
        PARAM Graphs(params (int Id, object[] V)[] curves) => PeopleParam("CACL_CORRECT_GRAPH_ST",
            [.. new[] { "stageMaxVal", "stageMaxGrowVal", "adjPt_maxGrowVal" }.SelectMany(f => Enumerable.Range(0, 5).Select(i => (f + i, F32, (object)0f)))],
            [.. curves.Select(c => (c.Id, Enumerable.Range(0, 5).SelectMany(i => new (string, object)[]
                { ($"stageMaxVal{i}", c.V[i]), ($"stageMaxGrowVal{i}", c.V[5 + i]), ($"adjPt_maxGrowVal{i}", i + 10 < c.V.Length ? c.V[i + 10] : 1) }).ToArray()))]);
        // Health, and what defence and stamina need: 102 by all levels, 130 to 132 and 104 by one.
        PARAM erGraph = Graphs((PeopleStats.HealthGraph, [1, 25, 40, 60, 99, 300, 800, 1450, 1900, 2100, 1.5, 1.1, -1.2, -1.2, 1]), (102, [1, 150, 170, 240, 792, 40, 100, 120, 135, 155]),
                (104, [1, 15, 30, 50, 99, 80, 105, 130, 155, 170]), (130, [0, 30, 40, 60, 99, 0, 10, 15, 30, 40]), (132, [0, 20, 35, 60, 99, 0, 40, 50, 60, 70])),
            ds3Graph = Graphs((PeopleStats.HealthGraph, [1, 15, 27, 50, 99, 300, 550, 1000, 1300, 1400]), (102, [1, 150, 170, 240, 891, 40, 100, 110, 120, 150]),
                (130, [0, 30, 40, 60, 99, 0, 10, 15, 30, 40]), (131, [0, 15, 25, 40, 99, 0, 5, 22, 40, 60]), (132, [0, 30, 40, 60, 99, 0, 20, 40, 70, 100]));
        Expect(PeopleStats.Health(erGraph, 28) == 910 && PeopleStats.Health(erGraph, 25) == 800 && PeopleStats.Health(ds3Graph, 27) == 1000 && PeopleStats.Health(ds3Graph, 99) == 1400
               && double.IsNaN(PeopleStats.Health(null, 5)), $"health by vigor {PeopleStats.Health(erGraph, 28)}, {PeopleStats.Health(ds3Graph, 27)}");

        var quiet = QuietStandIns.Create(ErNpc())!;
        quiet.Ds3Npc = ds3Npc;
        var levels = new PeopleLevels(27, 30, 15, 20, 17, 22, 10, 25, 8);
        int hostile = quiet.ForPerson(523480030, 25203, 6, levels), talker = quiet.ForPerson(523480030, 25203, 26, levels, talks: true);
        Expect(hostile == QuietStandIns.PersonRowBase + 25203 && talker == hostile + QuietStandIns.PersonStep, $"someone who talks and someone who fights: two copies ({hostile}, {talker})");
        Expect(quiet.People.SequenceEqual([25203]) && PeopleStats.EffectsOf(ds3Npc, quiet.People).Order().SequenceEqual([999, 7430, 225203]), "the DS3 effects its people carry, new game plus included");
        var npc = ErNpc();
        var stats = new PeopleStats(npc, ds3Npc, effects, erGraph, ds3Graph, new Dictionary<int, int> { [0] = 21 });
        var line = quiet.WritePeople(npc, null, stats);
        var sirris = npc[hostile]!;
        Expect(Get(sirris, "nameId") == MapText.Base + 8000 && Get(sirris, "getSoul") == 1000 && Get(sirris, "isSoulGetByBoss") == 0 && Get(sirris, "isHitRumble") == 1 && Get(sirris, "disableRespawn") == 1
               && Get(sirris, "isWeakF") == 1 && Get(sirris, "roleNameId") == -1 && Get(sirris, "teamType") == 6 && Get(sirris, "multiPlayCorrectionParamId") == -1
               && Get(sirris, "estusFlaskRecoveryParamId") == 1001 && Get(sirris, "estusFlaskLotPoint") == 1500 && Get(sirris, "npcPlayerWeightType") == 2 && Get(sirris, "WanderGhostPhantomId") == 900 && Get(sirris, "knockbackParamId") == 21 && Get(sirris, "isStealthTarget") == 0
               && PeopleStats.Weight(2) == 3 && PeopleStats.Weight(0) == 1,
            "DS3's name, souls, settings and weakness, flask charges on death, DS3's load (Horace's heavy one too), DS3's slide after a blow, a ghost to co-op guests, no stronger with co-op partners, no Elden Ring title, no extra harm from an unseen blow");
        Expect(Get(sirris, "itemLotId_map") == -1 && Get(sirris, "itemLotId_enemy") == -1 && Get(sirris, "hp") == 1551, "the stand-in's drops are not hers; the health field nobody reads stays Elden Ring's");
        int health = PeopleStats.LevelsBase + 25203;
        Expect(TemplateEffects.Effects(sirris).SequenceEqual([5400, 90100, ChrEffects.SpEffectId(225203), health]) && Get(sirris, "GameClearSpEffectID") == ChrEffects.SpEffectId(7430),
            $"what all of Elden Ring's people carry, then DS3's effects and the health: {string.Join(" ", TemplateEffects.Effects(sirris))}");
        double RunRate(string field) => Convert.ToDouble(effects[RunRows.Base + health]?[field].Value ?? 0);
        Expect(RunRate("maxHpRate") == 1 && RunRate("maxMpRate") == 1 && RunRate("maxStaminaRate") == 1 && Convert.ToDouble(effects[health]!["maxHpRate"].Value) > 1.1
               && Math.Abs(RunRate("magicDiffenceRate") - 117 / 127d) < 1e-5 && Math.Abs(RunRate("physicsDiffenceRate") - levels.Rates(RunRows.CurvesInRun(erGraph, ds3Graph), ds3Graph)[3]) < 1e-5 && RunRate("physicsDiffenceRate") > 1,
            "in a DS3 run the curves for health, focus, stamina and magic defence are DS3's already: the person's effect makes up the rest, the vitality in the defence against blows");
        double total = PeopleStats.Health(erGraph, 27) * Convert.ToDouble(effects[health]!["maxHpRate"].Value) * 1.2;
        Expect(Math.Abs(total - 1200) < 1 && Get(effects[health], "fakeTargetIgnore") == 0, $"DS3's health: 1000 at vigor 27, times her 1.2 ({total:0})");
        // 174 attribute points and 17 strength: 110 + 5 of 13.5 for 20 vitality in DS3, 120.9 + 5.7 in Elden Ring; 10 intelligence is 6.7 there, 20 here.
        double Rate(string field) => Convert.ToDouble(effects[health]![field].Value);
        double[] sirrisIn3 = levels.Ds3(ds3Graph), sirrisInEr = levels.EldenRing(erGraph);
        Expect(levels.Sum == 174 && (sirrisIn3[3], sirrisInEr[3]) == (129, 126) && (sirrisIn3[4], sirrisInEr[4]) == (117, 140) && (sirrisIn3[2], sirrisInEr[2]) == (102, 105)
               && Math.Abs(Rate("physicsDiffenceRate") - 129 / 126d) < 1e-5 && Math.Abs(Rate("magicDiffenceRate") - 117 / 140d) < 1e-5 && Math.Abs(Rate("maxStaminaRate") - 102 / 105d) < 1e-5 && Rate("maxMpRate") == 1
               && PeopleLevels.Ds3Stamina(40) == 160 && PeopleLevels.Ds3Stamina(99) == 170 && PeopleLevels.Ds3Stamina(1) == 83,
            $"DS3's defences and stamina for her levels: blows {sirrisIn3[3]} for {sirrisInEr[3]}, magic {sirrisIn3[4]} for {sirrisInEr[4]}, stamina {sirrisIn3[2]} for {sirrisInEr[2]}");
        Expect(TemplateEffects.Effects(npc[talker]!).SequenceEqual([5400, 90100, 9857, 18699, 9630, ChrEffects.SpEffectId(225203), health]),
            $"someone who talks keeps the pose and lips of the one who stands in, not its area's health: {string.Join(" ", TemplateEffects.Effects(npc[talker]!))}");
        Expect(stats.EffectsMissing == 2 && line.Contains("2 with DS3's name"), line);
        var names = new MapText.Used();
        MapText.AddCharacters(npc, names);
        Expect(names.Names.SetEquals([8000]), "her name's text is asked for; Elden Ring's names are there already");

        // Her levels and rings, and her estoc's upgrade.
        var look = new PeopleArmour.Look(25203, "Sirris", 1, [null, null, null, null], Levels: [95, 27, 30, 15, 17, 22, 10, 25, 8, 20], Rings: [20170, -1, 20999, -1]);
        var armour = PeopleArmour.WithModels();
        armour.AddLook(look);
        var init = PeopleParam("CHARACTER_INIT_PARAM", [.. PeopleArmour.LevelFields.Select(f => (f.Er, PARAMDEF.DefType.s16, (object)(short)0)),
            .. Enumerable.Range(0, PeopleArmour.RingSlots).Select(i => (PeopleArmour.RingField(i), S32, (object)-1))], (1, [("soulLv", 29), ("baseVit", 28), ("equip_Accessory02", 1000)]));
        var person = init.Rows[0];
        armour.Wear(person, look, id => id == 20170 ? 5020170 : null);
        Expect(PeopleArmour.Level(person, look) && Get(person, "soulLv") == 95 && Get(person, "baseVit") == 27 && Get(person, "baseLuc") == 8 && Get(person, "baseDurability") == 20 && armour.LevelsOf(25203) == levels && armour.LevelsOf(1) is null,
            "DS3's levels");
        Expect(Get(person, "equip_Accessory01") == 5020170 && Get(person, "equip_Accessory02") == -1 && Get(person, "equip_Accessory03") == -1, "DS3's rings, slot for slot, none of the stand-in's");
        PARAM Weapons(int id) => PeopleParam("EQUIP_PARAM_WEAPON_ST", [("reinforceTypeId", PARAMDEF.DefType.s16, (short)0)], (id, [("reinforceTypeId", 100)]));
        PARAM Rates(int first, double step, int count) => PeopleParam("REINFORCE_PARAM_WEAPON_ST", [("physicsAtkRate", F32, 1f)],
            [.. Enumerable.Range(0, count).Select(k => (first + k, new (string, object)[] { ("physicsAtkRate", 1 + step * k) }))]);
        int Level(int ds3, int er) => PeopleArmour.WeaponLevel(Weapons(3000000), Rates(100, 0.1, 11), ds3, Weapons(82440000), Rates(100, 0.058, 26), er);
        Expect(Level(3000008, 82440000) == 14 && Level(3000000, 82440000) == 0 && Level(3000008, 1) == 0, $"a +8 estoc hits 1.8 times as hard: Elden Ring's +14 ({Level(3000008, 82440000)})");
        var levelsInRun = PeopleParam("REINFORCE_PARAM_WEAPON_ST", [("physicsAtkRate", F32, 1f)], [.. Enumerable.Range(0, 11).SelectMany(k => new (int, (string, object)[])[]
            { (100 + k, [("physicsAtkRate", 1 + k * 0.145)]), (RunRows.Base + 100 + k, [("physicsAtkRate", 1 + k * 0.1)]) })]);
        int Upgraded(bool inRun) => PeopleArmour.WeaponLevel(Weapons(3000000), Rates(100, 0.1, 11), 3000008, Weapons(82440000), levelsInRun, 82440000, inRun);
        Expect(Upgraded(false) == 6 && Upgraded(true) == 8, $"a ported weapon at DS3's +8 is +6 in Elden Ring's worlds and +8 in a DS3 run ({Upgraded(false)}, {Upgraded(true)})");
        var staminaCurve = Graphs((104, [.. new[] { "stageMaxVal", "stageMaxGrowVal", "adjPt_maxGrowVal" }.SelectMany(f => Enumerable.Range(0, 5).Select(i => (object)PeopleLevels.Ds3StaminaCurve[f + i]))]));
        Expect(Enumerable.Range(1, 99).All(e => (int)PeopleLevels.Curve(staminaCurve, 104, e) == PeopleLevels.Ds3Stamina(e)), "DS3's stamina as a curve is the number DS3 works out, at every endurance");
    }
}
