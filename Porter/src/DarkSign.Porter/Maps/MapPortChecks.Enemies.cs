using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of DS3 enemy and boss placement.</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> EnemyChecks()
    {
        yield return ("enemies: DS3 names sort into kinds (knight, soldier, dog, dragon...)", EnemyKinds);
        yield return ("enemies: stand-ins by kind, bosses spread over bosses, ported characters first, NPCs and 'none' left out", EnemyChooser);
        yield return ("enemies: boss entities come from boss health bars, given directly or passed to the event", EnemyBosses);
        yield return ("people: the people pools: DS3 talkers get silent Elden Ring people, DS3 hostile humans get hostile ones, the same person every time; only DS3's own people stand", PeoplePlacement);
        yield return ("people: people without body armour stay out of the pools; DS3 summons and invaders aren't placed", PeopleLooks);
        yield return ("people: a hostile DS3 human stands on an Elden Ring human whose own fighting fits DS3's weapons (1.0.739: Painting Guardians on Gideon's AI kept sheathing their sword)", PeopleFitWeapons);
        yield return ("enemies, objects, map effects: another state of the map (off DS3's layer bit 0, m40's Untended Graves, the High Wall's eclipse fog) is left out", OtherStateLeftOut);
        yield return ("people: those DS3 parks at a holding spot stand where its scripts warp them, parameterised events included", PeopleSeated);
        yield return ("people: one version of each DS3 person stands (the first quest state), as DS3's scripts show one", PeopleOneVersion);
        yield return ("people: versions DS3's scripts switch on and off are all placed (the scripts pick one: Hawkwood's dice roll)", PeopleScriptedVersions);
        yield return ("people: DS3 humans with a DS3 look stand as an Elden Ring person wearing it; the rest stay out", PeopleArmourPlacement);
        yield return ("people: DS3's items and spells, slot for slot, and DS3's goal scripts on the think copy (Halflight cast no spears on Inquisitor Ghiza's items and AI, 2026-12-04)", PeopleSuppliesAndAi);
        yield return ("people: DS3's name, health, souls, drops, effects, levels and rings, not the stand-in's (Sirris had 6 times her health, 2026-12-24)", PeopleDs3Values);
                yield return ("enemies: placed at DS3's spot with the DS3 entity moved to the slot, on its collision, and read back", EnemyPlacement);
        yield return ("validate: an enemy with no collision warns; bonfire talkers and wave roster enemies, which name none on purpose, are counted apart", EnemyFloorCheck);
    }

    private static void EnemyFloorCheck()
    {
        var map = MapId.Parse("m38_10_00_00");
        uint Entity(int local) => (uint)(map.EntityBase + local);
        MSBE.Part.Enemy Enemy(string model, int local, string collision) =>
            new() { Name = $"{model}_{local:D4}", ModelName = model, EntityID = local < 0 ? 0 : Entity(local), CollisionPartName = collision };
        var enemies = new List<MSBE.Part.Enemy>
        {
            Enemy("c1000", Bonfires.TalkerNumber, ""), // a bonfire talker
            Enemy("c1000", Bonfires.TalkerNumber + 19, ""), // the last one a map can hold
            Enemy("c1000", Bonfires.TalkerNumber + 20, ""), // past the talkers: a dummy the scripts use
            Enemy("c7003", WaveRosters.FirstLocal, ""), // a wave roster copy of a boss freed from its room
            Enemy("c7003", WaveRosters.LastPartnerLocal + 1, ""), // a ready circle's number, no roster enemy
            Enemy("c7003", 327, ""), // freed from a room collision, or a slip: warns
            Enemy("c7003", -1, ""), // no entity
            Enemy("c7003", 328, "h016100"), // on its floor
        };
        var (floating, talkers, rosters) = MapValidate.Floorless(enemies, map);
        Expect(talkers == 2 && rosters == 1 && floating == 4,
            $"2 talkers, 1 roster enemy and 4 others name no collision (got {talkers}, {rosters}, {floating})");
        Expect(MapValidate.Floorless(enemies.Skip(7), map) == (0, 0, 0), "an enemy on its floor is not counted");
    }

    private static void PeopleSuppliesAndAi()
    {
        // DS3's Halflight (CharaInit 21800): item 1 an Estus slot with none in it, 2 an item with no Elden Ring row, 3 Ritual Spear Fragment,
        // 4 Divine Spear Fragment; his stand-in's row carries an Elden Ring item and spell of its own.
        var def = new PARAMDEF { ParamType = "CHARA_INIT_PARAM", Fields = [] };
        for (int i = 0; i < PeopleArmour.ItemSlots; i++)
        {
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, PeopleArmour.ItemField(i)) { Default = -1 });
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, PeopleArmour.ItemNumField(i)));
        }
        for (int i = 0; i < PeopleArmour.SpellSlots; i++)
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, PeopleArmour.SpellField(i)) { Default = -1 });
        var row = new PARAM.Row(PeopleArmour.CharaInitBase + 21800, "Halflight", def);
        int Get(string f) => Convert.ToInt32(row.Cells.First(c => c.Def.InternalName == f).Value);
        PeopleArmour.SetCell(row, PeopleArmour.ItemField(4), 1001);
        PeopleArmour.SetCell(row, PeopleArmour.ItemNumField(4), 5);
        PeopleArmour.SetCell(row, PeopleArmour.SpellField(0), 4000);
        var items = Enumerable.Repeat((-1, 0), PeopleArmour.ItemSlots).ToList();
        items[0] = (100021, 0);
        items[1] = (9999, 3);
        items[2] = (650, 99);
        items[3] = (651, 99);
        var spells = Enumerable.Repeat(-1, PeopleArmour.SpellSlots).ToList();
        spells[1] = 1200000;
        spells[2] = 7503006;
        var halflight = new PeopleArmour.Look(21800, "Halflight", 1, [null, null, null, null], null, items, spells);
        var goods = new Dictionary<int, int> { [650] = 4000650, [651] = 4000651, [100021] = PeopleArmour.Flasks[100021] };
        var plan = PeopleArmour.WithModels();
        plan.Supply(row, halflight, g => goods.TryGetValue(g, out var er) ? er : null, s => s == 1200000 ? SpellPort.NewId(s) : null);
        Expect(Get(PeopleArmour.ItemField(2)) == 4000650 && Get(PeopleArmour.ItemNumField(2)) == 99
               && Get(PeopleArmour.ItemField(3)) == 4000651, "DS3's items keep their slot (DS3's AI picks them by number)");
        Expect(Get(PeopleArmour.ItemField(0)) == PeopleArmour.Flasks[100021] && Get(PeopleArmour.ItemNumField(0)) == 0, "a flask slot DS3 leaves at 0 stays at 0 (Halflight never heals)");
        Expect(Get(PeopleArmour.ItemField(1)) == -1 && Get(PeopleArmour.ItemNumField(1)) == 0, "a DS3 item with no Elden Ring goods empties its slot");
        Expect(Get(PeopleArmour.ItemField(4)) == -1 && Get(PeopleArmour.ItemNumField(4)) == 0, "the stand-in's own item is gone");
        Expect(Get(PeopleArmour.SpellField(0)) == -1 && Get(PeopleArmour.SpellField(1)) == 3001200 && Get(PeopleArmour.SpellField(2)) == -1,
            "spells: the stand-in's gone, a ported DS3 spell in its slot, an unported one empty");
        Expect(plan.SupplyCounts == (3, 1, 1, 1), $"counted: {plan.SupplyCounts}");
        var untouched = new PARAM.Row(1, "", def);
        PeopleArmour.SetCell(untouched, PeopleArmour.ItemField(0), 1001);
        PeopleArmour.WithModels().Supply(untouched, new PeopleArmour.Look(1, "", 0, [null, null, null, null]), _ => 1, _ => 1);
        Expect(Get2(untouched, PeopleArmour.ItemField(0)) == 1001, "a look whose DS3 items weren't read leaves the row alone");

        // DS3's goal scripts on the person's think copy, from the enemy port's chr map lines.
        var map = EnemyPort.ChrMap.Parse([
            $"{EnemyPort.ChrMap.PersonKind}\t21800\t21800\t10000\tHalflight",
            $"{EnemyPort.ChrMap.PersonKind}\t21700\t\t10000\tPainting Guardian",
            "chr\tc1070\tc7000\t70000000\t70039000\tSkeleton",
        ]);
        Expect(map.PersonGoals.Count == 2 && map.PersonGoals[21800] == (21800, 10000) && map.PersonGoals[21700] == (null, 10000) && map.Count == 1,
            "person lines parse beside character lines");
        var known = new Ds3Ids([], map, null);
        Expect(known.Think(21800) == QuietStandIns.PersonRowBase + 21800 && known.Think(22240) is null, "a script that gives a person's think row names their copy");
        var thinkDef = new PARAMDEF { ParamType = "NPC_THINK_PARAM_ST", Fields = [] };
        thinkDef.Fields.Add(new PARAMDEF.Field(thinkDef, PARAMDEF.DefType.s32, "logicId") { Default = -1 });
        thinkDef.Fields.Add(new PARAMDEF.Field(thinkDef, PARAMDEF.DefType.s32, "battleGoalID") { Default = -1 });
        var quiet = QuietStandIns.Create(ThreatParam((523600034, 3u)))!;
        quiet.PersonGoals = map.PersonGoals;
        var think = new PARAM.Row(QuietStandIns.PersonRowBase + 21800, "", thinkDef);
        PeopleArmour.SetCell(think, "battleGoalID", 238400);
        PeopleArmour.SetCell(think, "logicId", 238401);
        Expect(quiet.ApplyGoals(think, 21800) && Get2(think, "battleGoalID") == 21800 && Get2(think, "logicId") == 10000, "the think copy runs DS3's goal and logic");
        var guardian = new PARAM.Row(QuietStandIns.PersonRowBase + 21700, "", thinkDef);
        PeopleArmour.SetCell(guardian, "battleGoalID", 523600);
        Expect(quiet.ApplyGoals(guardian, 21700) && Get2(guardian, "battleGoalID") == 523600 && Get2(guardian, "logicId") == 10000,
            "a goal that couldn't be ported keeps the stand-in's");
        Expect(!quiet.ApplyGoals(guardian, 99999), "a think row with no ported goals is left alone");
    }

    private static int Get2(PARAM.Row row, string field) => Convert.ToInt32(row.Cells.First(c => c.Def.InternalName == field).Value);

    private static void EnemyKinds()
    {
        foreach (var (name, kind) in new[]
                 {
                     ("Lothric Knight", "knight"), ("Hollow Soldier", "soldier"), ("Starved Hound", "dog"), ("Ancient Wyvern", "dragon"),
                     ("Ravenous Crystal Lizard", "lizard"), ("Cathedral Evangelist", "mage"), ("Skeleton Swordsman", "skeleton"),
                     ("Banished Knight", "knight"), ("Godrick Soldier", "soldier"), ("Mimic", ""),
                 })
            Expect(EnemyPort.KindOf(name) == kind, $"{name} is '{EnemyPort.KindOf(name)}', expected '{kind}'");
    }

    private static List<EnemyPort.ErEnemy> SyntheticCatalog() =>
    [
        new("c4300", 43000010, 43000000, "Godrick Soldier", false, "m10_00_00_00"),
        new("c4300", 43000010, 43000000, "Godrick Soldier", false, "m10_00_00_00"),
        new("c3100", 31000010, 31000000, "Banished Knight", false, "m10_00_00_00"),
        new("c4500", 45000010, 45000000, "Wolf", false, "m10_00_00_00"),
        new("c4810", 48100010, 48100000, "Margit, the Fell Omen", true, "m10_00_00_00"),
        new("c4380", 43800010, 43800000, "Godrick the Grafted", true, "m10_00_00_00"),
        new("c4740", 47400010, 47400000, "Crucible Knight", true, "m10_00_00_00"),
    ];

    private static void EnemyChooser()
    {
        var chooser = new EnemyPort.Chooser(SyntheticCatalog(), null);
        Expect(chooser.Choose(new("c1240", 124000, "Lothric Knight", false, false))?.Model == "c3100", "a DS3 knight should get the Elden Ring knight");
        Expect(chooser.Choose(new("c1105", 110500, "Hollow Soldier", false, false))?.Model == "c4300", "a DS3 soldier should get the soldier");
        Expect(chooser.Choose(new("c2190", 219000, "Mimic", false, false))?.Model == "c4300", "an unknown kind should get the most common enemy");
        Expect(chooser.Choose(new("c0000", 1, "Greirat", false, true)) is null, "NPCs are left out");
        var b1 = chooser.Choose(new("c5110", 511000, "Iudex Gundyr", true, false));
        var b2 = chooser.Choose(new("c5120", 512000, "Vordt", true, false));
        Expect(b1?.Boss == true && b2?.Boss == true && b1.NpcParam != b2.NpcParam, "two DS3 bosses should get two different Elden Ring bosses");
        Expect(chooser.Choose(new("c5300", 530000, "Dancer of the Boreal Valley", true, false))?.Boss == true, "bosses get bosses");
        Expect(chooser.Choose(new("c5400", 540000, "Champion Knight", true, false))?.Model == "c4740", "a knight boss should get the knight boss");

        var ported = EnemyPort.ChrMap.Parse([
            "# kind\tDS3\tER model\tER NpcParam\tER ThinkParam\tname",
            "chr\tc1240\tc9124\t91240000\t91240000\tLothric Knight (DS3)",
            "npc\t110500\tc9110\t91105000\t91105000",
        ]);
        var withPorted = new EnemyPort.Chooser(SyntheticCatalog(), ported);
        Expect(withPorted.Choose(new("c1240", 124001, "Lothric Knight", false, false))?.Model == "c9124", "a ported model should be used for any of its rows");
        Expect(withPorted.Choose(new("c1105", 110500, "Hollow Soldier", false, false))?.NpcParam == 91105000, "a ported NpcParam row should be used");
        // DS3 places the Cemetery of Ash hollows (c1430) with the Hollow Soldiers' AI rows (110005): ported with c1100.
        var thinks = EnemyPort.ChrMap.Parse([
            "chr\tc1430\tc7042\t70420000\t70429010\tHollow (Cemetery of Ash)",
            "think\t143030\tc7042\t70429030\tHollow (Cemetery of Ash)",
            "think\t110005\tc7006\t70069005\tHollow Soldier",
        ]);
        var thinkChooser = new EnemyPort.Chooser(SyntheticCatalog(), thinks);
        var hollow = thinkChooser.Choose(new("c1430", 143000, "Hollow", false, false))!;
        Expect(thinkChooser.ThinkFor(hollow, 143030) == 70429030 && thinkChooser.ThinkFor(hollow, 110005) == 70069005
               && thinkChooser.ThinkFor(hollow, 999999) == 70429010 && thinkChooser.BorrowedThinks == 1,
            "a placement keeps its own model's ported think row, borrows one ported with another character, else gets the character's");
    }

    private static void EnemyBosses()
    {
        // Direct: Display Boss Health Bar (on, entity 4000800, slot 0, name).
        var map = OneEvent(14000800, Ins(2003, 11, (sbyte)1, 4000800, (short)0, 904000000));
        // Through a common event: entity passed as the event's first parameter.
        var common = new EMEVD(EMEVD.Game.DarkSouls3);
        var shows = new EMEVD.Event(20005800, EMEVD.Event.RestBehaviorType.Default);
        shows.Instructions.Add(Ins(2003, 11, (sbyte)1, 0, (short)0, 904010000));
        shows.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        common.Events.Add(shows);
        map.Events[0].Instructions.Add(Ins(2000, 6, 20005800u, 4000801));
        var bosses = EnemyPort.BossEntities([map, common], ds3Layout: true);
        Expect(bosses.SetEquals(new long[] { 4000800, 4000801 }), $"bosses {string.Join(",", bosses)}");

        // Elden Ring's InitializeCommonEvent has a slot first.
        var er = new EMEVD(EMEVD.Game.Sekiro);
        var e = new EMEVD.Event(10000800, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(Ins(2000, 6, 0, 20005800u, 10000850));
        er.Events.Add(e);
        Expect(EnemyPort.BossEntities([er, common], ds3Layout: false).Contains(10000850), "Elden Ring layout: boss passed after the slot");
    }

    private static void EnemyPlacement()
    {
        var ds3 = SyntheticDs3();
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c1240" });
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c5110" });
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0000" });
        var collision = ds3.Parts.Collisions[0].Name;
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0000", ModelName = "c1240", EntityID = 4000100, NPCParamID = 124000, CollisionName = collision, Position = new Vector3(1, 2, 3), ShadowSource = true, ShadowDest = true, Gparam = { FogParamID = -1 } });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0001", ModelName = "c1240", EntityID = 0, NPCParamID = 124000, CollisionName = "h999999_0000", PointLightShadowSource = true, Gparam = { FogParamID = 1 } });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5110_0000", ModelName = "c5110", EntityID = 4000800, NPCParamID = 511000, CollisionName = collision });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0000", ModelName = "c0000", EntityID = 4000700, NPCParamID = 1, TalkID = 100, CollisionName = collision });
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var names = new Dictionary<int, string> { [124000] = "Lothric Knight", [511000] = "Iudex Gundyr" };
        var bosses = new HashSet<long> { 4000800 };
        var chooser = new EnemyPort.Chooser(SyntheticCatalog(), null);

        var result = EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, chooser,
            e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, names.GetValueOrDefault(e.NPCParamID, e.ModelName), bosses.Contains(e.EntityID),
                e.ModelName == "c0000" || e.TalkID > 0));
        var enemies = layout.Msb.Parts.Enemies;
        Expect(result.Placed == 3 && result.Npcs == 1 && enemies.Count == 3, $"placed {result.Placed}, NPCs {result.Npcs}");
        var knight = enemies.First(e => e.EntityID == 45000100);
        Expect(knight.ModelName == "c3100" && knight.NPCParamID == 31000010 && knight.ThinkParamID == 31000000, "the knight's stand-in params are wrong");
        Expect(knight.Position == new Vector3(1, 2, 3) && knight.CollisionPartName == collision, "the knight isn't where DS3 had it");
        Expect(enemies.Select(e => e.Name).Distinct().Count() == 3 && enemies.All(e => e.Name.StartsWith(e.ModelName + "_")), "part names must be unique model_instance");
        Expect(enemies.Any(e => e.EntityID == 0 && e.CollisionPartName == ""), "a collision that isn't in the map should be cleared");
        var boss = enemies.First(e => e.EntityID == 45000800);
        Expect(boss.ModelName is "c4810" or "c4380" or "c4740", $"the DS3 boss got {boss.ModelName}, not a boss");
        Expect(layout.Msb.Models.Enemies.Select(m => m.Name).OrderBy(n => n).SequenceEqual(enemies.Select(e => e.ModelName).Distinct().OrderBy(n => n)),
            "every placed model needs a model entry");
        var back = MSBE.Read(layout.Msb.Write());
        // The bytes Elden Ring's program reads: does the placement decide, and how (EnemyDrawSwitches).
        (byte, byte, bool, byte, byte, bool, int) Switches(uint entity) => back.Parts.Enemies.Where(e => e.EntityID == entity)
            .Select(e => (e.IsCascade3ShadowSrc, e.UnkE0F, e.IsShadowSrc, e.IsStaticShadowSrc, e.UnkE10, e.IsShadowDest, e.Gparam.FogParamID)).Single();
        Expect(Switches(45000100) == (1, 1, true, 0, 1, true, -1), $"the knight casts from the sun only, takes shadows and stands in its floor's fog: {Switches(45000100)}");
        Expect(Switches(0) == (1, 0, true, 1, 1, false, 0), $"the second one casts from lamps only, takes none and has the map's fog: {Switches(0)}");
        Expect(result.Notes.Contains("enemy shadows: 3 as DS3 sets them, 1 cast from the sun, 1 from lamps, 2 take no shadow"), string.Join("|", result.Notes));
        Expect(back.Parts.Enemies.Count == 3 && back.Parts.Enemies.Any(e => e.EntityID == 45000800 && e.NPCParamID == boss.NPCParamID), "enemies don't read back");
    }

    private static void PeopleLooks()
    {
        static EnemyPort.ErEnemy Human(int npc, string name) => new("c0000", npc, npc + 1, name, false, "m10_00_00_00",
            new MSBE.Part.Enemy { Name = $"c0000_{npc}", ModelName = "c0000", NPCParamID = npc, CharaInitID = npc + 5, TalkID = 1 });
        var notes = new List<string>();
        var people = EnemyPort.SortPeople(
            [(Human(100, "Merchant"), true), (Human(200, "Boc"), true), (Human(300, "Nobody"), true)],
            SyntheticCatalog().Where(c => !c.Boss), _ => 6, notes,
            who => who.NpcParam == 200 ? "no body armour" : who.NpcParam == 300 ? "no CharaInitParam row" : null);
        Expect(people.Friendly.Count == 1 && people.Friendly[0].NpcParam == 100, $"pool: {string.Join(", ", people.Friendly.Select(f => f.Name))}");
        Expect(notes.Any(n => n.Contains("no body armour x1 (Boc (200/205))") && n.Contains("no CharaInitParam row x1")), "the left-out people are logged: " + string.Join(" | ", notes));
        foreach (var (name, phantom) in new[] { ("Hawkwood the Deserter - White Phantom", true), ("Holy Knight Hodrick - Mad Phantom - Undead Settlement", true),
                     ("Dark Spirit Ringfinger Leonhard", true), ("Fire Keeper - Firelink Shrine", false), ("Patrol Leader - Collective Patrol", false) })
            Expect(EnemyPort.People.IsPhantom(name) == phantom, $"{name}: phantom {EnemyPort.People.IsPhantom(name)}");
        // No CharaInitParam to look in: nothing rejected (no data, no guess).
        Expect(EnemyPort.PersonLooksWrong(null, 23420) is null, "no params, nothing rejected");
    }

    private static void PeopleFitWeapons()
    {
        const int E = EnemyPort.People.Empty, W = EnemyPort.People.Weapon, Staff = EnemyPort.People.Staff, Seal = EnemyPort.People.Seal;
        static EnemyPort.People.Kit Kit(params int[] hands) => new(hands);
        static EnemyPort.ErEnemy Human(int npc, string name, int look) => new("c0000", npc, npc + 1, name, false, "m11_05_00_00",
            new MSBE.Part.Enemy { Name = $"c0000_{npc}", ModelName = "c0000", NPCParamID = npc, ThinkParamID = npc + 1, CharaInitID = look });
        // Elden Ring's own rows, read off the 1.0.739 regulation: Gideon (scepter, a second right-hand weapon, a staff),
        // Vargram (a greatsword), Wilhelm (a staff), a Finger Maiden (nothing).
        var gideon = Kit(W, W, Staff, E, E, E);
        var vargram = Kit(W, E, E, E, E, E);
        var wilhelm = Kit(Staff, E, E, E, E, E);
        var maiden = Kit(E, E, E, E, E, E);
        // DS3's Painting Guardian (CharaInit 21700: curved sword, talisman) and Halflight (21800: sword, shield, bow).
        var guardian = Kit(W, E, Seal, E);
        var halflight = Kit(W, E, W, W);
        Expect(EnemyPort.People.Misfit(gideon, guardian) == 5, $"Gideon for a Guardian: his second weapon's hand is emptied and his staff is a talisman ({EnemyPort.People.Misfit(gideon, guardian)})");
        Expect(EnemyPort.People.Misfit(vargram, guardian) == 0 && EnemyPort.People.Misfit(vargram, halflight) == 0, "a one-weapon fighter fits both");
        Expect(EnemyPort.People.Misfit(wilhelm, halflight) == 4, "a sorcerer's staff replaced by a sword");
        Expect(EnemyPort.People.Misfit(maiden, guardian) == 2 && EnemyPort.People.Misfit(maiden, maiden) == 0, "someone who holds nothing doesn't fit an armed person");
        Expect(EnemyPort.People.Misfit(Kit(W, E, Seal, E, E, E), guardian) == 0, "a seal where DS3 gives a talisman fits");

        var hostile = new[] { Human(523240070, "Gideon", 23241), Human(523240070, "Gideon", 23242), Human(523600034, "Vargram", 23600), Human(523800034, "Wilhelm", 23800), Human(523380016, "Finger Maiden", 23380) };
        var people = new EnemyPort.People([], hostile)
        {
            Kits = new Dictionary<int, EnemyPort.People.Kit> { [23241] = gideon, [23242] = gideon, [23600] = vargram, [23800] = wilhelm, [23380] = maiden },
        };
        var picks = Enumerable.Range(0, 60).Select(i => people.Choose(new("c0000", 21700 + i * 10, "Painting Guardian", false, true), false, guardian)!.Name).Distinct().ToList();
        Expect(picks.SequenceEqual(["Vargram"]), "every Guardian stands on the one who fits: " + string.Join(", ", picks));
        var unknown = Enumerable.Range(0, 60).Select(i => people.Choose(new("c0000", 21700 + i * 10, "x", false, true), false)!.Name).Distinct().Count();
        Expect(unknown >= 3, $"with DS3's hands not known the whole pool is used ({unknown} people)");
        Expect(people.MisfitOf(hostile[0], guardian) == 5 && people.MisfitOf(hostile[2], guardian) == 0 && people.MisfitOf(hostile[0], null) == 0, "a pick's misfit is reported");
        // No one fits a staff in the left hand fully: the nearest is taken, not nobody.
        var caster = Kit(E, E, Staff, E);
        Expect(people.Choose(new("c0000", 5, "Sorcerer", false, true), false, caster) is not null, "the nearest fit stands when none fits fully");

        // Reading a row: a custom weapon row names its base weapon; an upgrade level sits on the weapon's ID.
        var weapons = WeaponRows((33000000, 1, 0), (34000000, 0, 1), (11170000, 0, 0), (EnemyPort.People.Unarmed, 0, 0));
        var custom = CustomRows((3241, 33000000));
        Expect(EnemyPort.People.KindOf(weapons, custom, 3241, 1) == Staff && EnemyPort.People.KindOf(weapons, custom, 34000003) == Seal
               && EnemyPort.People.KindOf(weapons, custom, 11170000) == W && EnemyPort.People.KindOf(weapons, custom, -1) == E
               && EnemyPort.People.KindOf(weapons, custom, EnemyPort.People.Unarmed) == E && EnemyPort.People.KindOf(null, null, 5) == W,
            "hands read as staff, seal, weapon and empty (fists are empty)");
    }

    private static PARAM WeaponRows(params (int Id, int Magic, int Miracle)[] rows)
    {
        var def = new PARAMDEF { ParamType = "EQUIP_PARAM_WEAPON_ST" };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, "enableMagic"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, "enableMiracle"));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        foreach (var (id, magic, miracle) in rows)
        {
            var row = new PARAM.Row(id, "", def);
            row["enableMagic"].Value = (byte)magic;
            row["enableMiracle"].Value = (byte)miracle;
            param.Rows.Add(row);
        }
        return param;
    }

    private static PARAM CustomRows(params (int Id, int Base)[] rows)
    {
        var def = new PARAMDEF { ParamType = "EQUIP_PARAM_CUSTOM_WEAPON_ST" };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, "baseWepId"));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        foreach (var (id, baseId) in rows)
        {
            var row = new PARAM.Row(id, "", def);
            row["baseWepId"].Value = baseId;
            param.Rows.Add(row);
        }
        return param;
    }

    private static void PeoplePlacement()
    {
        static EnemyPort.ErEnemy Human(int npc, string name, int look, int talk) => new("c0000", npc, npc + 1, name, false, "m10_00_00_00",
            new MSBE.Part.Enemy { Name = $"c0000_{npc}", ModelName = "c0000", NPCParamID = npc, ThinkParamID = npc + 1, CharaInitID = look, TalkID = talk, BackupEventAnimID = 30000 });
        var teams = new Dictionary<int, int> { [43000010] = 6, [31000010] = 6, [45000010] = 6, [100] = 8, [200] = 8, [300] = 6, [400] = 2, [500] = 6 };
        var notes = new List<string>();
        var people = EnemyPort.SortPeople(
            [(Human(100, "Merchant", 23000, 100000), true), (Human(200, "Sorcerer", 23010, 200000), true), (Human(300, "Carian Knight", 23020, 0), false),
             (Human(400, "Summoned Spirit", 23030, 0), false), (Human(500, "Exile", 23040, 0), false)],
            SyntheticCatalog().Where(c => !c.Boss), id => teams.GetValueOrDefault(id, -1), notes);
        Expect(people.Friendly.Count == 2 && people.Hostile.Count == 2, $"{people.Friendly.Count} friendly and {people.Hostile.Count} hostile, expected 2 and 2");
        Expect(people.Hostile.All(h => h.Name != "Summoned Spirit"), "a human who isn't on an enemy team must not stand in for a hostile one");
        var greirat = new EnemyPort.Ds3Enemy("c0000", 22000, "Greirat", false, true);
        Expect(people.Choose(greirat, talks: true) is { } a && ReferenceEquals(a, people.Choose(greirat, talks: true)) && people.Friendly.Contains(a), "a talker gets the same friendly person every time");
        Expect(people.Choose(greirat, talks: false) is { } h && people.Hostile.Contains(h), "a human without a talk script gets a hostile one");
        Expect(people.Choose(new("c1400", 1, "Fire Keeper", false, true), true) is null, "only the human body gets a human");
        Expect(Enumerable.Range(0, 40).Select(i => people.Choose(new("c0000", 22000 + i * 10, "x", false, true), true)!.NpcParam).Distinct().Count() == 2, "both friendly people are used");
        Expect(new EnemyPort.People([], []).Choose(greirat, true) is null, "no people, nobody placed");

        var ds3 = SyntheticDs3();
        var collision = ds3.Parts.Collisions[0].Name;
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0000" });
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c1400" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0000", ModelName = "c0000", EntityID = 4000700, NPCParamID = 22000, TalkID = 22000, CollisionName = collision, Position = new Vector3(4, 5, 6) });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0001", ModelName = "c0000", EntityID = 4000710, NPCParamID = 23000, CollisionName = collision });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1400_0000", ModelName = "c1400", EntityID = 4000720, NPCParamID = 140000, TalkID = 14000, CollisionName = collision, BackupEventAnimID = 700 });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0000", ModelName = "c1240", EntityID = 4000100, NPCParamID = 124000, CollisionName = collision, BackupEventAnimID = 700 });
        EnemyPort.Ds3Enemy Describe(MSB3.Part.Enemy e) => new(e.ModelName, e.NPCParamID, e.ModelName == "c1240" ? "Lothric Knight" : e.Name, false, e.ModelName == "c0000" || e.TalkID > 0);
        var chooser = new EnemyPort.Chooser(SyntheticCatalog(), null);

        var ported = EnemyPort.ChrMap.Parse(["chr\tc1400\tc7001\t70010000\t70010000\tFire Keeper"]);

        // Off: nobody.
        var layout3 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var result3 = EnemyPort.Place(ds3, layout3.Msb, Ds3Id, ErId, chooser, Describe);
        Expect(result3.People == 0 && result3.Npcs == 3 && layout3.Msb.Parts.Enemies.Count == 1, "without people, DS3's people are left out as before");

        // The default (no Elden Ring stand-ins): DS3's own people only, the ported Fire Keeper stands, the humans don't.
        var layout4 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var result4 = EnemyPort.Place(ds3, layout4.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), ported), Describe);
        Expect(result4.People == 1 && result4.Npcs == 2 && layout4.Msb.Parts.Enemies.All(e => e.ModelName != "c0000")
               && layout4.Msb.Parts.Enemies.Any(e => e.EntityID == 45000720 && e.ModelName == "c7001"),
            $"default: people {result4.People}, left out {result4.Npcs}; only the ported Fire Keeper should stand");
        Expect(layout4.Msb.Parts.Enemies.First(e => e.ModelName == "c7001").BackupEventAnimID == 700
               && layout4.Msb.Parts.Enemies.First(e => e.EntityID == 45000100).BackupEventAnimID == -1,
            "a ported character waits in the pose DS3 has it wait in, an Elden Ring stand-in in none");

        // Those DS3 never draws who have something to say: an altar and the crow, with their DS3 script; not a bonfire's own.
        var speaking = SyntheticDs3();
        speaking.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c1000" });
        speaking.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0100" });
        foreach (var (name, entity, script) in new[] { ("c1000_0000", 4000950, 400000), ("c1000_0001", 4000790, 400380), ("c1000_0002", 4000795, 400390), ("c0100_0001", 4000705, 400395), ("c1000_0003", 4000796, 400999) })
            speaking.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, NPCParamID = 100000, TalkID = script, CollisionName = collision, Position = new Vector3(entity % 100, 2, 3) });
        var layout5 = MsbPort.Convert(speaking, SyntheticHost(), Ds3Id, ErId);
        int others = speaking.Parts.Enemies.Count - 5;
        var result5 = EnemyPort.Place(speaking, layout5.Msb, Ds3Id, ErId, chooser, Describe, talk: TalkPort.Readable(Ds3Id, 400000, 400380, 400390, 400395));
        var voices = layout5.Msb.Parts.Enemies.Where(e => e.ModelName == Bonfires.TalkerModel).ToList();
        Expect(result5.People == 3 && layout5.Msb.Parts.Enemies.Count == others + 3 && voices.Select(v => v.EntityID).Order().SequenceEqual([45000705u, 45000790u, 45000795u]),
            $"the altar, the crow and the scene's speaker stand, the bonfire's and one without a readable script don't ({string.Join(", ", voices.Select(v => v.EntityID))})");
        Expect(voices.All(v => v is { NPCParamID: Bonfires.GraceNpc, ThinkParamID: Bonfires.GraceThink, CharaInitID: -1 } && v.TalkID % 1_000_000 is 400380 or 400390 or 400395 && v.Name != "" && v.CollisionPartName != "")
               && voices.Select(v => v.TalkID).Distinct().Count() == 3 && voices.Single(v => v.EntityID == 45000795).Position.X == 95,
            "each on Elden Ring's invisible speaker, at DS3's spot, with its own DS3 script");

        // DS3's logic characters (platoon leader c0100, target dummies) get no Elden Ring enemy.
        Expect(EnemyPort.People.IsLogic("c0100", "Patrol Leader - Collective Patrol") && EnemyPort.People.IsLogic("c1240", "City Map Sniper Platoon target dummy character")
               && EnemyPort.People.IsLogic("c1000", "x") && !EnemyPort.People.IsLogic("c1240", "Lothric Knight"), "logic characters");
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0100_0000", ModelName = "c0100", EntityID = 4000730, NPCParamID = 10000, CollisionName = collision });
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0100" });
        var layout6 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var result6 = EnemyPort.Place(ds3, layout6.Msb, Ds3Id, ErId, chooser, Describe);
        Expect(layout6.Msb.Parts.Enemies.All(e => e.EntityID != 45000730) && result6.Notes.Any(n => n.Contains("logic characters left out")),
            "the invisible platoon leader must not become a visible enemy");

        // A model the enemy port found with nothing to draw (the Demon Cleric's orb): no stand-in. A boss's keeps its own.
        var unseenMap = EnemyPort.ChrMap.Parse(["unseen\tc1240\t\t\t\tLothric Knight", "unseen\tc5110\t\t\t\tIudex Gundyr"]);
        Expect(unseenMap.Unseen("c1240") && unseenMap.Unseen("c1240_0000") && !unseenMap.Unseen("c0100"), "the list of unseen models is read");
        var layout7 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        EnemyPort.Place(ds3, layout7.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), unseenMap),
            e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, e.ModelName, e.EntityID == 4000800, e.ModelName == "c0000" || e.TalkID > 0));
        Expect(layout7.Msb.Parts.Enemies.All(e => e.EntityID != 45000100), "a character DS3 never draws must not become a visible Elden Ring enemy");
        var layout8 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        EnemyPort.Place(ds3, layout8.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), unseenMap),
            e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, e.ModelName, e.ModelName == "c1240", e.ModelName == "c0000" || e.TalkID > 0));
        Expect(layout8.Msb.Parts.Enemies.Any(e => e.EntityID == 45000100), "a boss's unseen helper not ported on the dummy keeps its stand-in (the fight ends on it)");

        // Ported on Elden Ring's invisible dummy (ChrPort.UnseenTemplate): placed unseen with DS3's row, the dummy's own
        // think, not offered to the randomizer; the same for the platoon leader c0100 unless it walks a route.
        var dummyMap = EnemyPort.ChrMap.Parse(["unseen\tc1240\t\t\t\tTwin Princes Helper", "chr\tc1240\tc1000\t70500000\t1\tTwin Princes Helper",
            "npc\t124000\tc1000\t70500000\t1\tTwin Princes Helper", "think\t124000\tc7001\t70010000\tFire Keeper",
            "unseen\tc0100\t\t\t\tPatrol Leader", "chr\tc0100\tc1000\t70510000\t1\tPatrol Leader", "chr\tc1400\tc7001\t70010000\t70010000\tFire Keeper"]);
        var dummyChooser = new EnemyPort.Chooser(SyntheticCatalog(), dummyMap);
        Expect(dummyChooser.PortedUnseen(new("c1240", 124000, "x", true, false)) is { NpcParam: 70500000 }
               && dummyChooser.PortedUnseen(new("c1400", 140000, "Fire Keeper", false, false)) is null, "the dummy port is found only for invisible characters");
        foreach (bool boss in new[] { false, true })
        {
            var layout9 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
            var table9 = new List<string>();
            var result9 = EnemyPort.Place(ds3, layout9.Msb, Ds3Id, ErId, dummyChooser,
                e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, e.ModelName == "c0100" ? "Patrol Leader - Collective Patrol" : e.ModelName,
                    boss && e.ModelName == "c1240", e.ModelName == "c0000" || e.TalkID > 0), table: table9);
            var helper = layout9.Msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == 45000100);
            Expect(helper is { ModelName: EnemyPort.InvisibleModel, NPCParamID: 70500000, ThinkParamID: 1 } && layout9.Msb.Models.Enemies.Any(m => m.Name == EnemyPort.InvisibleModel),
                $"an unseen character{(boss ? " (a boss's helper)" : "")} stands on the invisible dummy with its ported row (got {helper?.ModelName}/{helper?.NPCParamID}/{helper?.ThinkParamID})");
            Expect(layout9.Msb.Parts.Enemies.Any(e => e.EntityID == 45000730 && e.ModelName == EnemyPort.InvisibleModel), "the platoon leader stands unseen too");
            Expect(table9.All(t => !t.Contains("\t4000100\t") && !t.Contains("\t4000730\t")), "the randomizer is not offered the invisible characters' spots");
            Expect(result9.Notes.Any(n => n.Contains("placed unseen")), "the map report counts them");
        }
        ds3.Parts.Enemies.Single(e => e.EntityID == 4000730).WalkRouteName = "route A";
        var layout10 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        EnemyPort.Place(ds3, layout10.Msb, Ds3Id, ErId, dummyChooser,
            e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, e.ModelName, false, e.ModelName == "c0000" || e.TalkID > 0));
        Expect(layout10.Msb.Parts.Enemies.All(e => e.EntityID != 45000730), "an invisible character that walks a route is left out (the dummy can't walk)");

        // Ported on Elden Ring's own group leader (GroupLeaders): the leader of a patrol stands there, on DS3's rows, and walks.
        // NpcParam 10000 stands for 10030, which DS3 uses on the leader and on the dummy c1000: the row of its own model counts.
        var leaderChooser = new EnemyPort.Chooser(SyntheticCatalog(), EnemyPort.ChrMap.Parse(["unseen\tc0100\t\t\t\tPatrol Leader",
            "npc\t10000\tc0100\t70510000\t70519000\tPatrol Leader\tc0100", "chr\tc0100\tc0100\t70510000\t70519000\tPatrol Leader",
            "think\t10010\tc0100\t70519010\tPatrol Leader", "npc\t10000\tc1000\t70520000\t1\tDummy\tc1000", "chr\tc1000\tc1000\t70520000\t1\tDummy"]));
        ds3.Parts.Enemies.Single(e => e.EntityID == 4000730).ThinkParamID = 10010;
        var layout11 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var parts11 = new Dictionary<string, string>();
        var table11 = new List<string>();
        var result11 = EnemyPort.Place(ds3, layout11.Msb, Ds3Id, ErId, leaderChooser,
            e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, e.ModelName, false, e.ModelName == "c0000" || e.TalkID > 0), table: table11, partNames: parts11);
        var leader = layout11.Msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == 45000730);
        Expect(leader is { ModelName: "c0100", NPCParamID: 70510000, ThinkParamID: 70519010 } && parts11.ContainsKey("c0100_0000"),
            $"a group's leader that walks a route is Elden Ring's own leader with DS3's rows (got {leader?.ModelName}/{leader?.NPCParamID}/{leader?.ThinkParamID})");
        Expect(result11.Notes.Any(n => n.Contains("1 on its group leader c0100")) && table11.All(t => !t.Contains("\t4000730\t"))
               && !WaveRosters.Drawn("c0100") && !WaveRosters.Drawn("c1000") && WaveRosters.Drawn("c1240"), "it is counted as unseen, and neither the randomizer nor the waves use it");
        Expect(SpawnListHasNoDummy(), "the F1 spawn list offers no invisible character");

        // A helper that attacks unseen (UnseenHelpers, the Demon Prince's orbs): a character of its own with nothing to
        // draw, on its own rows and script even when it walks a route, still not offered to the randomizer.
        ds3.Parts.Enemies.Single(e => e.EntityID == 4000100).WalkRouteName = "route A";
        var helperChooser = new EnemyPort.Chooser(SyntheticCatalog(), EnemyPort.ChrMap.Parse(["unseen\tc1240\t\t\t\tDemon Prince - Orb",
            "npc\t124000\tc7105\t71050000\t71059000\tDemon Prince - Orb\tc1240", "chr\tc1240\tc7105\t71050000\t71059000\tDemon Prince - Orb",
            "think\t124000\tc7105\t71059000\tDemon Prince - Orb"]));
        var layout12 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var table12 = new List<string>();
        var result12 = EnemyPort.Place(ds3, layout12.Msb, Ds3Id, ErId, helperChooser,
            e => new EnemyPort.Ds3Enemy(e.ModelName, e.NPCParamID, e.ModelName == "c1240" ? "Demon Prince - Dummy Entity - Orb" : e.ModelName, false,
                e.ModelName == "c0000" || e.TalkID > 0), table: table12);
        var orb = layout12.Msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == 45000100);
        Expect(orb is { ModelName: "c7105", NPCParamID: 71050000, ThinkParamID: 71059000 },
            $"an unseen helper stands as its own ported character with its own script (got {orb?.ModelName}/{orb?.NPCParamID}/{orb?.ThinkParamID})");
        Expect(result12.Notes.Any(n => n.Contains("1 as helpers that attack unseen")) && table12.All(t => !t.Contains("\t4000100\t")),
            "it is counted as a helper and not offered to the randomizer");
    }

    private static bool SpawnListHasNoDummy() =>
        Enemies.SpawnList.Lines(["chr\tc1240\tc1000\t70500000\t1\tTwin Princes Helper", "unseen\tc5021\t\t\t\tOrb", "chr\tc5021\tc7105\t71050000\t71059000\tOrb", "chr\tc1400\tc7001\t70010000\t70010000\tFire Keeper"], [],
            new HashSet<string>(), new HashSet<string> { "c7001" }) is var lines
        && lines.Count(l => l.StartsWith("DS3\t")) == 1 && lines.All(l => !l.Contains("\tc1000\t"));

    private static void OtherStateLeftOut()
    {
        var ds3 = SyntheticDs3();
        foreach (var piece in ds3.Parts.MapPieces)
            piece.MapStudioLayer = 0xFFFFFFFF;
        var collision = ds3.Parts.Collisions[0].Name;
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c1240" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0000", ModelName = "c1240", EntityID = 4000100, NPCParamID = 124000, CollisionName = collision, MapStudioLayer = 0xFFFFFFF9 });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c1240_0001", ModelName = "c1240", EntityID = 4000300, NPCParamID = 124000, CollisionName = collision, MapStudioLayer = 0xFFFFFFFE });
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o302590" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o302590_0000", ModelName = "o302590", EntityID = 4001500, MapStudioLayer = 1 });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o302590_0001", ModelName = "o302590", EntityID = 4001501, MapStudioLayer = 2 });
        EnemyPort.Ds3Enemy Describe(MSB3.Part.Enemy e) => new(e.ModelName, e.NPCParamID, e.EntityID == 4000300 ? "Black Knight" : "Lothric Knight", false, false);
        var assets = new Dictionary<string, ObjectPort.Asset>(StringComparer.OrdinalIgnoreCase)
            { ["o302590"] = new() { Ds3Model = "o302590", Index = 7, Name = "AEG920_007", Converted = true } };

        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var enemies = EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null), Describe);
        var objects = ObjectPort.PlaceParts(ds3, layout.Msb, Ds3Id, ErId, m => assets.GetValueOrDefault(m));
        Expect(enemies.Placed == 1 && layout.Msb.Parts.Enemies.Single().EntityID == 45000100, $"{enemies.Placed} enemies placed; the other state's Black Knight must be left out");
        Expect(enemies.Notes.Any(n => n.Contains("another state") && n.Contains("Black Knight x1")), "the report names what was left out");
        Expect(objects.Placed == 1 && layout.Msb.Parts.Assets.Single().EntityID == 45001500 && objects.Notes.Any(n => n.Contains("another state")), $"objects: {objects.Summary}");

        // Map effects follow the same rule: the High Wall's fog (every layer but bit 10) and its copy for the eclipse
        // sky (bit 10 only) at the same spot.
        ds3.Regions.SFX.Add(new MSB3.Region.SFX { Name = "fog 5x5 1062", EffectID = 830050, MapStudioLayer = 0xFFFFFBFF, Shape = new MSB.Shape.Point() });
        ds3.Regions.SFX.Add(new MSB3.Region.SFX { Name = "fog 5x5 eclipse 51", EffectID = 830202, MapStudioLayer = 0x400, Shape = new MSB.Shape.Point() });
        var fog = new Dictionary<int, int> { [830050] = FxrPort.IdBase + 830050, [830202] = FxrPort.IdBase + 830202 };
        var effects = MapSfx.Convert(ds3, layout.Msb, Ds3Id, ErId, fog);
        Expect(effects is { Added: 1, OtherState: 1, Missing: 0 } && layout.Msb.Regions.SFX.Single().EffectID == FxrPort.IdBase + 830050,
            $"map effects: the eclipse sky's copy of the fog is left out ({effects})");

        // DS3's winds stay winds: one that blows in its own box (the Painted World's snowfield, 845010) and two that share a wind area.
        var windMsb = new MSB3();
        windMsb.Regions.WindSFX.Add(new MSB3.Region.WindSFX { Name = "wind_snowfield", EffectID = 845010, WindAreaName = "wind_snowfield", MapStudioLayer = 0xFFFFFFFF, Shape = new MSB.Shape.Box(80, 20, 190) });
        foreach (var name in new[] { "wind way 1", "wind way 2" })
            windMsb.Regions.WindSFX.Add(new MSB3.Region.WindSFX { Name = name, EffectID = 800081, WindAreaName = "wind box", Rotation = new System.Numerics.Vector3(0, 180, 0), MapStudioLayer = 0xFFFFFFFF, Shape = new MSB.Shape.Point() });
        windMsb.Regions.WindAreas.Add(new MSB3.Region.WindArea { Name = "wind box", Position = new System.Numerics.Vector3(1, 2, 3), MapStudioLayer = 0xFFFFFFFF, Shape = new MSB.Shape.Box(100, 50, 40) });
        var windLayout = MsbPort.Convert(windMsb, SyntheticHost(), Ds3Id, ErId);
        var windIds = new Dictionary<int, int> { [845010] = FxrPort.IdBase + 845010, [800081] = FxrPort.IdBase + 800081 };
        MapSfx.Convert(windMsb, windLayout.Msb, Ds3Id, ErId, windIds);
        var wind = MapSfx.Convert(windMsb, windLayout.Msb, Ds3Id, ErId, windIds);
        var blown = MSBE.Read(windLayout.Msb.Write()).Regions;
        Expect(wind is { Added: 3, Winds: 3, WindAreas: 1 } && !blown.SFX.Any(r => r.Name.StartsWith(MapSfx.NamePrefix)) && blown.WindSFX.Count == 3 && blown.WindAreas.Count == 1, $"map effects: winds are placed as winds, once ({wind})");
        Expect(blown.WindSFX.Single(r => r.EffectID == FxrPort.IdBase + 845010) is { UnkT08: -1, Shape: MSB.Shape.Box { Depth: 190 } or MSB.Shape.Box { Width: 80 } } snow && snow.WindAreaName == snow.Name, "a wind with a box of its own blows there");
        Expect(blown.WindAreas.Single() is { Position: { X: 1, Y: 2, Z: 3 }, Shape: MSB.Shape.Box } box && blown.WindSFX.Where(r => r.EffectID == FxrPort.IdBase + 800081).ToList() is { Count: 2 } ways
               && ways.All(w => w.WindAreaName == box.Name && w.Rotation.Y == 180), "winds that share an area name the one that is written, and keep their direction");

        // A map whose pieces don't use bit 0 for the base state keeps everything.
        foreach (var piece in ds3.Parts.MapPieces)
            piece.MapStudioLayer = 2;
        var other = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        Expect(EnemyPort.Place(ds3, other.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null), Describe).Placed == 2,
            "layers are only read where bit 0 marks the base state");
        Expect(MapSfx.Convert(ds3, other.Msb, Ds3Id, ErId, fog) is { Added: 2, OtherState: 0 }, "map effects too: layers are only read where bit 0 marks the base state");
    }

    private static void PeopleOneVersion()
    {
        // DS3 m40_00_00_00 (Firelink Shrine), measured 2026-11-20.
        MSB3.Part.Enemy P(string name, int npc, int talk, string model = "c0000") => new() { Name = name, ModelName = model, NPCParamID = npc, TalkID = talk };
        var parts = new[]
        {
            P("c0000_0021", 25701, 400260), P("c0000_0003", 25702, 400261), P("c0000_0004", 25703, 400262), // Irina x3
            P("c0000_0027", 25801, 400270), P("c0000_0005", 25802, 400271),                                // Eygon, Eygon "Enemy"
            P("c0000_0006", 25200, 400180), P("c0000_0014", 25204, 0),                                     // Sirris, her hostile version
            P("c0000_0033", 25100, 400170), P("c0000_0034", 25100, 400171),                                // Hawkwood x2
            P("c0000_0012", 27300, 0),                                                                    // Sword Master: one version, no talk
            P("c0000_0040", 27350, 0), P("c0000_0041", 27360, 0),                                          // a family nobody in talks: kept
            P("c1400_0000", 140000, 400120, "c1400"),                                                      // Fire Keeper: own body
        };
        var later = EnemyPort.LaterVersions(parts, e => new(e.ModelName, e.NPCParamID, e.Name, false, true));
        Expect(later.SetEquals(["c0000_0003", "c0000_0004", "c0000_0005", "c0000_0014", "c0000_0034"]),
            $"Irina's 2nd/3rd, Eygon's enemy, Sirris's hostile and Hawkwood's 2nd are later versions ({string.Join(", ", later.Order())})");
    }

    private static void PeopleScriptedVersions()
    {
        // DS3 m40_00_00_00 event 14005560 (measured 2026-11-26), started from event 50 for Hawkwood's two versions:
        // a dice roll (74000810-74000813) switches one off and warps the other to its seat.
        var script = new EMEVD { Format = EMEVD.Game.DarkSouls3 };
        var hawkwood = new EMEVD.Event(14005560, EMEVD.Event.RestBehaviorType.Default);
        hawkwood.Instructions.Add(new EMEVD.Instruction(2004, 5, new object[] { 0, (byte)0 }));
        hawkwood.Instructions.Add(new EMEVD.Instruction(2004, 5, new object[] { 0, (byte)0 }));
        hawkwood.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        hawkwood.Parameters.Add(new EMEVD.Parameter(1, 0, 4, 4));
        var load = new EMEVD.Event(50, EMEVD.Event.RestBehaviorType.Default);
        load.Instructions.Add(new EMEVD.Instruction(2000, 0, new object[] { 0, 14005560u, 4000760, 4000761, 4004760, 4004761 }));
        // A direct line (no parameters) and a shared event started with the common-event layout.
        load.Instructions.Add(new EMEVD.Instruction(2004, 5, new object[] { 4000727, (byte)0 }));
        var shared = new EMEVD.Event(20006050, EMEVD.Event.RestBehaviorType.Default);
        shared.Instructions.Add(new EMEVD.Instruction(2004, 5, new object[] { 0, (byte)1 }));
        shared.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        load.Instructions.Add(new EMEVD.Instruction(2000, 6, new object[] { 20006050u, 4000770 }));
        // A warp is not a switch.
        load.Instructions.Add(new EMEVD.Instruction(2004, 42, new object[] { 4000790, (byte)1, (byte)0, (short)0, 4004790, -1, 4000790 }));
        script.Events.AddRange([load, hawkwood, shared]);
        var toggled = EnemyPort.ScriptToggled([EMEVD.Read(script.Write())]);
        Expect(toggled.SetEquals([4000760, 4000761, 4000727, 4000770]), $"switched characters read: {string.Join(", ", toggled.Order())}");
        // Another fighting style by script (Alva, 2004[19]), in a line of its own and through a shared event.
        shared.Instructions.Add(new EMEVD.Instruction(2004, 19, new object[] { 0, 132051 }));
        shared.Parameters.Add(new EMEVD.Parameter(1, 0, 0, 4));
        load.Instructions.Add(new EMEVD.Instruction(2004, 19, new object[] { 5100172, 22240 }));
        var styles = EnemyPort.StyleChanges([EMEVD.Read(script.Write())]);
        Expect(styles.Count == 2 && styles[5100172].SequenceEqual([22240]) && styles[4000770].SequenceEqual([132051]) && !styles[4000760].Any(),
            "the fighting styles scripts give are read by character");
        var warps = EnemyPort.EventWarps([EMEVD.Read(script.Write())]);
        Expect(warps.Count == 1 && warps[4000790] == 4004790, "EventWarps still reads warps only");

        // Placing: Hawkwood's second version (a later version by talk script) stands when the scripts switch it.
        var ds3 = SyntheticDs3();
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0000" });
        foreach (var (name, entity, talk) in new[] { ("c0000_0033", 4000760, 400170), ("c0000_0034", 4000761, 400171) })
            ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = name, ModelName = "c0000", EntityID = entity, NPCParamID = 25100, CharaInitID = 25100, TalkID = talk, CollisionName = "h000100_0000" });
        // A version no script touches is still left out (it would stand forever).
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0035", ModelName = "c0000", EntityID = 4000762, NPCParamID = 25101, CharaInitID = 25101, TalkID = 400172, CollisionName = "h000100_0000" });
        var people = new EnemyPort.People([new("c0000", 100, 101, "Merchant", false, "m10_00_00_00", new MSBE.Part.Enemy { ModelName = "c0000", CharaInitID = 23000 })], []);
        var looks = PeopleArmour.WithModels();
        foreach (var row in new[] { 25100, 25101 })
            looks.AddLook(new PeopleArmour.Look(row, "person", 1, [null, null, null, null]));
        EnemyPort.Result PlaceWith(IReadOnlySet<int>? switched, out MSBE msb)
        {
            var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
            msb = layout.Msb;
            return EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null),
                e => new(e.ModelName, e.NPCParamID, e.Name, false, true), null, null, null, people, null, looks, scriptToggled: switched);
        }
        var before = PlaceWith(null, out var oldMsb);
        Expect(oldMsb.Parts.Enemies.Count(e => e.EntityID is 45000760 or 45000761 or 45000762) == 1, "without the scripts read, one version stands (as before)");
        var after = PlaceWith(toggled, out var newMsb);
        Expect(newMsb.Parts.Enemies.Count(e => e.EntityID is 45000760 or 45000761) == 2, "both of Hawkwood's switched versions stand");
        Expect(newMsb.Parts.Enemies.All(e => e.EntityID != 45000762), "a version no script switches is still left out");
        Expect(after.Notes.Any(n => n.Contains("1 later quest versions and 0 versions sharing a seat placed because DS3's scripts switch them")),
            $"the report counts the switched versions: {string.Join(" | ", after.Notes)}");
        Expect(after.Notes.Any(n => n.Contains("1 later quest versions of a person left out (no DS3 script switches them")), "and the ones still left out");
    }

    private static void PeopleSeated()
    {
        var ds3 = SyntheticDs3();
        var collision = ds3.Parts.Collisions[0].Name;
        var hold = new Vector3(273, -98, 603);
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0000" });
        // Three different people (DS3: Yuria 25000, Orbeck 25401, Cornyx 25501) at the holding spot.
        foreach (var (name, entity, npc, talk) in new[] { ("c0000_0025", 4000750, 25000, 400140), ("c0000_0024", 4000745, 25401, 400230), ("c0000_0018", 4000735, 25501, 400240) })
            ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = name, ModelName = "c0000", EntityID = entity, NPCParamID = npc, CharaInitID = npc, TalkID = talk, CollisionName = "h006100_0000", Position = hold });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0030", ModelName = "c0000", EntityID = 4000785, NPCParamID = 25300, CharaInitID = 25300, TalkID = 400190, CollisionName = collision, Position = new Vector3(286, -48, 607) });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "handmaid seat", EntityID = 4004750, Position = new Vector3(270, -56, 600), Rotation = new Vector3(0, 45, 0) });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "seat 745", EntityID = 4004745, Position = new Vector3(260, -56, 605) });
        ds3.Regions.Events.Add(new MSB3.Region.Event { Name = "seat 785", EntityID = 4004785, Position = new Vector3(0, 0, 0) });
        // A second version of the handmaid, warped to the same seat.
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0026", ModelName = "c0000", EntityID = 4000751, NPCParamID = 25001, CharaInitID = 25001, TalkID = 400141, CollisionName = "h006100_0000", Position = hold });

        // Map script: one direct warp (handmaid), one parameterised event started for 4000745, one for the person not held.
        var script = new EMEVD { Format = EMEVD.Game.DarkSouls3 };
        var direct = new EMEVD.Event(14005520, EMEVD.Event.RestBehaviorType.Default);
        direct.Instructions.Add(new EMEVD.Instruction(2004, 42, new object[] { 4000750, (byte)1, (byte)0, (short)0, 4004750, -1, 4000750 }));
        direct.Instructions.Add(new EMEVD.Instruction(2004, 42, new object[] { 4000751, (byte)1, (byte)0, (short)0, 4004750, -1, 4000751 }));
        var shared = new EMEVD.Event(14005500, EMEVD.Event.RestBehaviorType.Default);
        shared.Instructions.Add(new EMEVD.Instruction(2004, 42, new object[] { 0, (byte)1, (byte)0, (short)0, 0, -1, 0 }));
        shared.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        shared.Parameters.Add(new EMEVD.Parameter(0, 8, 4, 4));
        var constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        constructor.Instructions.Add(new EMEVD.Instruction(2000, 0, new object[] { 0, 14005500u, 4000745, 4004745 }));
        constructor.Instructions.Add(new EMEVD.Instruction(2000, 0, new object[] { 1, 14005500u, 4000785, 4004785 }));
        script.Events.AddRange([constructor, direct, shared]);
        var warps = EnemyPort.EventWarps([EMEVD.Read(script.Write())]);
        Expect(warps.GetValueOrDefault(4000750) == 4004750 && warps.GetValueOrDefault(4000745) == 4004745 && warps.GetValueOrDefault(4000785) == 4004785,
            $"warps read: {string.Join(", ", warps.Select(w => $"{w.Key}->{w.Value}"))}");

        var seats = EnemyPort.Seats(ds3, warps);
        Expect(seats.Count == 3 && !seats.ContainsKey("c0000_0030"), "only people at the holding spot get a seat");
        Expect(seats["c0000_0025"].Position == new Vector3(270, -56, 600) && seats["c0000_0025"].Rotation == new Vector3(0, 45, 0), "the seat is the warp destination");
        Expect(seats["c0000_0025"].Collision == collision, $"the seat stands on the collision of a character near it ({seats["c0000_0025"].Collision})");

        var people = new EnemyPort.People([new("c0000", 100, 101, "Merchant", false, "m10_00_00_00", new MSBE.Part.Enemy { ModelName = "c0000", CharaInitID = 23000 })], []);
        // Each DS3 person wears their DS3 look (only those stand: no Elden Ring stand-ins).
        var looks = PeopleArmour.WithModels();
        foreach (var row in new[] { 25000, 25001, 25401, 25501, 25300 })
            looks.AddLook(new PeopleArmour.Look(row, "person", 1, [null, null, null, null]));
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var result = EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null),
            e => new(e.ModelName, e.NPCParamID, e.Name, false, true), null, null, null, people, seats, looks);
        var handmaid = layout.Msb.Parts.Enemies.Single(e => e.EntityID == 45000750);
        Expect(handmaid.Position == new Vector3(270, -56, 600) && handmaid.CollisionPartName == collision, $"seated at {handmaid.Position}");
        Expect(layout.Msb.Parts.Enemies.Single(e => e.EntityID == 45000735).Position == hold, "a held person with no warp stays where DS3 put them");
        Expect(result.Notes.Any(n => n.Contains("2 moved from DS3's holding spot")), $"the report counts the seated people: {string.Join(" | ", result.Notes)}");
        Expect(result.Notes.Any(n => n.Contains("1 later quest versions")), $"the report counts the later versions: {string.Join(" | ", result.Notes)}");
        Expect(layout.Msb.Parts.Enemies.All(e => e.EntityID != 45000751), "the second version of a seated person is left out");
        var layout2 = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var result2 = EnemyPort.Place(ds3, layout2.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null),
            e => new(e.ModelName, e.NPCParamID, e.Name, false, true), null, null, null, people, seats, looks, scriptToggled: new HashSet<int> { 4000751 });
        Expect(layout2.Msb.Parts.Enemies.Count(e => e.EntityID is 45000750 or 45000751) == 2, "a second version DS3's scripts switch stands on the shared seat too");
        Expect(result2.Notes.Any(n => n.Contains("1 later quest versions and 1 versions sharing a seat placed")), $"counted: {string.Join(" | ", result2.Notes)}");
        Expect(MSBE.Read(layout.Msb.Write()).Parts.Enemies.Count == layout.Msb.Parts.Enemies.Count, "reads back");
    }

    private static void PeopleArmourPlacement()
    {
        var ds3 = SyntheticDs3();
        ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = "c0000" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0033", ModelName = "c0000", EntityID = 4000760, NPCParamID = 25100, CharaInitID = 25100, TalkID = 400170, CollisionName = "h000100_0000" });
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c0000_0012", ModelName = "c0000", EntityID = 4000500, NPCParamID = 27300, CharaInitID = 27300, CollisionName = "h000100_0000" });
        var armour = PeopleArmour.WithModels((5800, 5000), (7000, 5001));
        armour.AddLook(new PeopleArmour.Look(25100, "Hawkwood", 1, [new(70000000, 5, 7000, "Chain Helm"), new(58001000, 2, 5800, "Undead Legion Armor"), null, null]));
        Expect(armour.LookFor(25100) == PeopleArmour.CharaInitBase + 25100 && armour.LookFor(27300) is null, "only planned rows have a look");
        Expect(armour.Rename("BD_M_5800_a") == "BD_M_5000_a" && armour.Rename("hd_f_7000_n") == "HD_F_5001_n" && armour.Rename("BD_M_1234_a") == "BD_M_1234_a",
            "DS3 set names move to their new numbers, others stay");
        Expect(PeopleArmour.WithModels((5800, 5000), (5000, 5001)).Rename("BD_M_5800_a") == "BD_M_5000_a", "a new number that is another DS3 set's isn't renamed twice");
        Expect(PeopleArmour.PartsPath("bd", 'm', 5000, true) == "/parts/bd_m_5000_l.partsbnd.dcx", "Elden Ring parts path");
        Expect(PeopleArmour.PeopleIn([ds3]).Order().SequenceEqual([25100, 27300]), "the c0000 people's CharaInit rows are read from the map");

        var people = new EnemyPort.People([new("c0000", 100, 101, "Merchant", false, "m10_00_00_00", new MSBE.Part.Enemy { ModelName = "c0000", CharaInitID = 23000 })],
            [new("c0000", 200, 201, "Bandit", false, "m10_00_00_00", new MSBE.Part.Enemy { ModelName = "c0000", CharaInitID = 24000 })]);
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var result = EnemyPort.Place(ds3, layout.Msb, Ds3Id, ErId, new EnemyPort.Chooser(SyntheticCatalog(), null),
            e => new(e.ModelName, e.NPCParamID, e.Name, false, true), null, null, null, people, null, armour: armour);
        var hawkwood = layout.Msb.Parts.Enemies.Single(e => e.EntityID == 45000760);
        Expect(hawkwood.CharaInitID == PeopleArmour.CharaInitBase + 25100 && hawkwood.NPCParamID == 100 && hawkwood.TalkID == 0,
            $"Hawkwood wears his DS3 look on the Elden Ring person (CharaInit {hawkwood.CharaInitID}, NpcParam {hawkwood.NPCParamID})");
        Expect(armour.StandIns.GetValueOrDefault(PeopleArmour.CharaInitBase + 25100) == 23000, "the look remembers the stand-in row it copies");
        Expect(layout.Msb.Parts.Enemies.All(e => e.EntityID != 45000500), "a human with no DS3 look stays out (no Elden Ring stand-in by default)");
        Expect(result.Notes.Any(n => n.Contains("1 DS3 people wear their DS3 armour")), $"reported: {string.Join(" | ", result.Notes)}");

        // DS3's weapons in the person's row (the Champion's Gravetender held Inquisitor Ghiza's up to 1.0.403).
        var charaDef = new PARAMDEF { ParamType = "CHARA_INIT_PARAM", Fields = [] };
        foreach (var (field, erType, _) in PeopleArmour.WeaponSlots)
        {
            charaDef.Fields.Add(new PARAMDEF.Field(charaDef, PARAMDEF.DefType.s32, field) { Default = -1 });
            if (erType is not null)
                charaDef.Fields.Add(new PARAMDEF.Field(charaDef, PARAMDEF.DefType.u8, erType));
        }
        foreach (var (field, erType) in PeopleArmour.ErOnlySlots)
        {
            charaDef.Fields.Add(new PARAMDEF.Field(charaDef, PARAMDEF.DefType.s32, field) { Default = -1 });
            charaDef.Fields.Add(new PARAMDEF.Field(charaDef, PARAMDEF.DefType.u8, erType));
        }
        var standIn = new PARAM.Row(PeopleArmour.CharaInitBase + 27200, "Gravetender", charaDef);
        void Put(string f, int v) => standIn.Cells.First(c => c.Def.InternalName == f).Value = Convert.ChangeType(v, standIn.Cells.First(c => c.Def.InternalName == f).Value.GetType());
        int Get(string f) => Convert.ToInt32(standIn.Cells.First(c => c.Def.InternalName == f).Value);
        Put("equip_Wep_Right", 9000000); Put("wepParamType_Right1", 1); Put("equip_Subwep_Right", 9010000); Put("equip_Wep_Left", 9020000);
        Put("equip_Subwep_Left", 9030000); Put("equip_Subwep_Right3", 9040000); Put("equip_Arrow", 50000000);
        var gravetender = new PeopleArmour.Look(27200, "Champion's Gravetender", 0, [null, null, null, null],
            [6260000, -1, 21290000 + 5, 2000000, 400000, -1, -1, -1]);
        var mapped = new Dictionary<int, int> { [6260000] = 80010000, [21290005] = 30100000 };
        var arming = PeopleArmour.WithModels();
        arming.Arm(standIn, gravetender, ds3 => mapped.TryGetValue(ds3, out var er) ? er : null);
        Expect(Get("equip_Wep_Right") == 80010000 && Get("wepParamType_Right1") == 0, "a mapped DS3 weapon is held as a plain weapon row");
        Expect(Get("equip_Subwep_Right") == -1, "a slot DS3 leaves empty is emptied");
        Expect(Get("equip_Wep_Left") == 30100000, "the mapper gets DS3's own ID (level and infusion included)");
        Expect(Get("equip_Subwep_Left") == 9030000, "a DS3 weapon with no Elden Ring match keeps the stand-in's");
        Expect(Get("equip_Subwep_Right3") == -1, "Elden Ring's third slots are emptied (DS3 has none)");
        Expect(Get("equip_Arrow") == 50000000, "unmapped ammunition keeps the stand-in's");
        Expect(arming.WeaponCounts == (2, 1, 1) && arming.Notes.Any(n => n.Contains("2000000") && n.Contains("Gravetender")), $"counted and named: {arming.WeaponCounts} {string.Join(" | ", arming.Notes)}");
        var unarmed = new PARAM.Row(1, "", charaDef);
        PeopleArmour.WithModels().Arm(unarmed, armour.Looks[25100], _ => 1);
        Expect(unarmed.Cells.All(c => Convert.ToInt32(c.Value) is -1 or 0), "a look whose DS3 weapons weren't read leaves the row alone");

        // Which parts a piece hides: the body's as DS3 does, hair and armour parts as the nearest Elden Ring row does, not the
        // slot's most common (a closed helm's), which hid Hawkwood's head under his open Chain Helm in 1.0.417.
        var protDef = new PARAMDEF { ParamType = "EQUIP_PARAM_PROTECTOR_ST", Fields = [] };
        protDef.Fields.Add(new PARAMDEF.Field(protDef, PARAMDEF.DefType.u8, "equipModelCategory"));
        protDef.Fields.Add(new PARAMDEF.Field(protDef, PARAMDEF.DefType.u16, "equipModelId"));
        for (int i = 0; i < PeopleArmour.HideFlags; i++)
            protDef.Fields.Add(new PARAMDEF.Field(protDef, PARAMDEF.DefType.u8, $"invisibleFlag_SexVer{i:D2}"));
        var ds3Def = new PARAMDEF { ParamType = "EQUIP_PARAM_PROTECTOR_ST", Fields = [] };
        for (int i = 0; i < 98; i++)
            ds3Def.Fields.Add(new PARAMDEF.Field(ds3Def, PARAMDEF.DefType.u8, $"Mask{i:D2}"));
        PARAM.Row Prot(int id, string name, int category, params int[] hides)
        {
            var row = new PARAM.Row(id, name, protDef);
            row.Cells.First(c => c.Def.InternalName == "equipModelCategory").Value = (byte)category;
            row.Cells.First(c => c.Def.InternalName == "equipModelId").Value = (ushort)(category == 5 ? 1000 + id % 1000 : 1);
            foreach (var h in hides)
                row.Cells.First(c => c.Def.InternalName == $"invisibleFlag_SexVer{h:D2}").Value = (byte)1;
            return row;
        }
        int[] closed = [0, 1, 2, 3, 4, 34, 37, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69], coif = [3, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69];
        var erProt = new PARAM { ParamType = "EQUIP_PARAM_PROTECTOR_ST", Rows =
            [Prot(40000, "Iron Helmet", 5, closed), Prot(50000, "Kaiden Helm", 5, closed), Prot(60000, "Drake Knight Helm", 5, closed),
             Prot(1100000, "Chain Coif", 5, [.. coif, 23]), Prot(1200000, "Crown", 5, 60), Prot(40100, "Leather Armor", 2, 7, 11)] };
        var chainHelm = new PARAM.Row(70000000, "Chain Helm", ds3Def);
        foreach (var h in coif.Append(1).Append(31).Append(32).Append(35))
            chainHelm.Cells.First(c => c.Def.InternalName == $"Mask{h:D2}").Value = (byte)1;
        var ds3Hides = PeopleArmour.Ds3Hides(chainHelm);
        Expect(ds3Hides is { Length: PeopleArmour.HideFlags } && ds3Hides[3] == 1 && ds3Hides[0] == 0 && ds3Hides[60] == 1, "DS3's Mask flags are read");
        Expect(PeopleArmour.ProtectorTemplate(erProt, 5)?.ID == 40000, "without DS3 flags: the slot's most common pattern, lowest ID");
        // Its low collars (31 and 32 hidden) are Elden Ring's 33 and 34; its 23, 32 and 37 are the high ones.
        Expect(PeopleArmour.ProtectorTemplate(erProt, 5, ds3Hides, out var off)?.ID == 1100000 && off == 3,
            $"an open DS3 helm hides the hair as the nearest Elden Ring row does (got {PeopleArmour.ProtectorTemplate(erProt, 5, ds3Hides)?.Name}, {off} off)");
        var closedDs3 = new byte[PeopleArmour.HideFlags];
        foreach (int h in closed.Where(h => h >= 60).Append(33).Append(35))
            closedDs3[h] = 1;
        Expect(PeopleArmour.ProtectorTemplate(erProt, 5, closedDs3)?.ID == 40000, "a closed helm still gets the closed pattern");
        Expect(PeopleArmour.ProtectorTemplate(erProt, 2, ds3Hides)?.ID == 40100, "only rows of the piece's own slot");
        // The body: DS3's flags at Elden Ring's numbers for the same places, whatever the template hid.
        int[] bodyOnly = [.. Enumerable.Range(0, 17), 50, .. Enumerable.Range(60, 10), 73, 78, 79, 80];
        string Hidden(int category, params int[] ds3)
        {
            var piece = Prot(2, "", category, category == 5 ? closed : [7, 11, 73, 50]);
            var flags = new byte[PeopleArmour.HideFlags];
            foreach (int i in ds3)
                flags[i] = 1;
            PeopleArmour.HideParts(piece, flags);
            return string.Join(" ", PeopleArmour.ErHides(piece)!.Select((hidden, i) => (hidden, i)).Where(f => f.hidden != 0 && bodyOnly.Contains(f.i)).Select(f => f.i));
        }
        Expect(Hidden(5, 1, 3) == "1 2 3 60 61 62 63 64 65 66 67 68 69 78 80", $"a helm over the lower face hides Elden Ring's jaw, mouth and short beards, and shows the eyes ({Hidden(5, 1, 3)})");
        Expect(Hidden(1, 10, 11) == "10 11 13 50 73", $"gauntlets hide both hands ({Hidden(1, 10, 11)})");
        Expect(Hidden(2, 6, 7, 8, 9) == "6 7 8 9 73", $"a chest piece hides both halves of the elbow, and shows the neck and hands DS3 shows ({Hidden(2, 6, 7, 8, 9)})");
        Expect(Hidden(2, 7) == "73", $"DS3's shirt is no part of Elden Ring's body; its second torso stays hidden ({Hidden(2, 7)})");
        // The parts of the other pieces (HideNumbers). What both games' rows for a bare head, body, arms and legs hide: DS3's
        // parts must show alike under either.
        (int Category, int[] Ds3, int[] Er, int[] Parts)[] bare =
        [
            (5, [30, 32, 35], [23, 33, 37, 75], [30, 31, 32, 33, 34, 35]),
            (2, [20, 22, 40, 41, 43, 44, 50, 51, 54, 57, 72, 74, 75, 76], [22, 41, 42, 43, 45, 47, 48, 49, 52, 54, 56, 58, 73], [20, 21, 22, 23, 40, 41, 42, 43, 50, 51, 52, 53, 54, 55, 56, 57, 58, 72, 73]),
            (1, [25, 27], [24, 25, 27, 31], [25, 26, 27, 28]),
            (6, [12, 37, 70], [71], [36, 37, 70, 71]),
        ];
        foreach (var (category, theirHides, erHides, parts) in bare)
        {
            var (theirs, ours) = (Prot(10000, "bare", category, erHides), Prot(PeopleArmour.ProtectorBase + 2, "", category));
            var flags = new byte[PeopleArmour.HideFlags];
            foreach (int i in theirHides)
                flags[i] = 1;
            HideNumbers.MarkElden(new PARAM { ParamType = "EQUIP_PARAM_PROTECTOR_ST", Rows = [theirs, ours] });
            Expect(PeopleArmour.ErHides(ours)!.All(f => f == 0), "a ported piece's row isn't taken for one of Elden Ring's");
            PeopleArmour.HideParts(ours, flags);
            string Shown(PARAM.Row row) => string.Join(" ", parts.Where(n => PeopleArmour.ErHides(row)![HideNumbers.Of(n)] == 0));
            var wanted = string.Join(" ", parts.Where(n => !theirHides.Contains(n)));
            Expect(Shown(ours) == wanted && Shown(theirs) == wanted, $"nothing worn in slot {category} shows DS3's parts {wanted} (DS3's row: {Shown(ours)}; Elden Ring's: {Shown(theirs)})");
        }
        Expect(string.Join(" ", new[] { 20, 21, 22, 23, 25, 26, 36, 51, 52, 57, 58, 66 }.Select(HideNumbers.Of)) == "81 20 82 21 83 26 84 52 51 58 57 66", "a part's new number");
        Expect(Enemies.ChrHair.MaskName("#36#skirt1_cloth", HideNumbers.Of) == "#84#skirt1_cloth" && Enemies.ChrHair.MaskName("iron", HideNumbers.Of) == "iron", "in its material's name; a part without a number is always shown");
        erProt.Rows.Add(Prot(PeopleArmour.ProtectorBase + 1, "ours", 5, coif));
        Expect(PeopleArmour.ProtectorTemplate(erProt, 5, ds3Hides)?.ID == 1100000, "rows the port added are never a template");

    }
}
