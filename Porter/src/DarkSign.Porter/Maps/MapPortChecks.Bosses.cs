using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of boss fights: talking bosses, the arenas the F1 menu warps to, and their warp events.</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> BossChecks()
    {
        yield return ("bosses: a talking boss and its other stages in the boss group are bosses, the same body elsewhere is a person", BossTalkers);
        yield return ("boss arenas: fights started by the map's own event or entered without one are found from the fog wall and music calls (Smouldering Lake)", BossOtherStarts);
        yield return ("boss arenas: fights the map's own events start (Wolnir, Dancer) are found from their defeat and start events, and the warp starts them", BossOwnStarts);
        yield return ("boss arenas: found from DS3's boss fight calls, named, landing in the arena, with the fight's own events", BossArenaFind);
        yield return ("boss arenas: placed only where the boss was placed, with a fresh arrival point, IDs moved to the slot", BossArenaPlace);
        yield return ("boss arenas: flags the fight's events turn on are reset with them, literal or passed in (Deacons' phase flag)", BossFightFlags);
        yield return ("boss arenas: the warp event resets the fight and warps; a second event begins the fight after the load (nothing runs after a warp)", BossArenaEvents);
        yield return ("wave survival: each arena's wave warp beats the boss before the load, lands at its spot, switches its characters off and tells the menu it arrived", BossWaveWarps);
        yield return ("boss arenas: a boss shown only once the player walks through its intro area (Vordt) is warped to in that area", BossArenaIntro);
        yield return ("boss arenas: a flag a fight's start waits for that only something outside the fight turns on (the Nameless King's bell) is turned on by the warp", BossStartGates);
        yield return ("Elden Ring boss arenas: boss rooms found from the defeat event and the fog wall passed with its flag, parameters filled in, field bosses left out", ErBossFind);
        yield return ("Elden Ring boss arenas: the landing point is outside the fog wall, away from the boss, facing the fog", ErBossLanding);
        yield return ("Elden Ring boss arenas: one landing point per room (replaced on a rerun), a warp event that brings the boss back and warps, the list", ErBossPlaceAndWarp);
        foreach (var check in KitChecks())
            yield return check;
    }

    // An Elden Ring map script with two boss rooms (one defeat event written with parameters) and a field boss.
    private static EMEVD ErBossScript()
    {
        var script = new EMEVD(EMEVD.Game.Sekiro);
        var ctor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        // InitializeCommonEvent(slot, 9005800, defeated, fog asset, area, ...) and InitializeEvent(slot, event, boss, flag).
        ctor.Instructions.Add(RunEvents.Make(2000, 6, 0, 9005800u, 10000800u, 10001800u, 10002800u, 10000801u));
        ctor.Instructions.Add(RunEvents.Make(2000, 6, 0, 9005800u, 10000850u, 10001850u, 10002850u, 10000851u));
        ctor.Instructions.Add(RunEvents.Make(2000, 0, 0, 10002850u, 10000855u, 10000850u));
        script.Events.Add(ctor);
        var margit = new EMEVD.Event(10002800, EMEVD.Event.RestBehaviorType.Default);
        margit.Instructions.Add(RunEvents.Make(2003, 12, 10000800u, (byte)1));
        margit.Instructions.Add(RunEvents.Make(2003, 66, (byte)0, 9100u, (byte)1));
        margit.Instructions.Add(RunEvents.Make(2003, 66, (byte)0, 10000800u, (byte)1));
        script.Events.Add(margit);
        var bar = new EMEVD.Event(10002810, EMEVD.Event.RestBehaviorType.Default);
        bar.Instructions.Add(RunEvents.Make(2003, 11, (sbyte)1, 10000800u, (short)0, 902130000));
        script.Events.Add(bar);
        var withParams = new EMEVD.Event(10002850, EMEVD.Event.RestBehaviorType.Default);
        withParams.Instructions.Add(RunEvents.Make(2003, 12, 0u, (byte)1));
        withParams.Instructions.Add(RunEvents.Make(2003, 66, (byte)0, 0u, (byte)1));
        withParams.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        withParams.Parameters.Add(new EMEVD.Parameter(1, 4, 4, 4));
        script.Events.Add(withParams);
        var field = new EMEVD.Event(10002900, EMEVD.Event.RestBehaviorType.Default);
        field.Instructions.Add(RunEvents.Make(2003, 12, 10000900u, (byte)1));
        field.Instructions.Add(RunEvents.Make(2003, 66, (byte)0, 10000900u, (byte)1));
        script.Events.Add(field);
        // A Great Rune boss: his flag is set over the network, a plain helper flag after it, and his grace comes before his fog wall.
        ctor.Instructions.Add(RunEvents.Make(2000, 6, 0, 9005810u, 10000700u, 10000002u, 10000952u, 10001952u, 5f));
        ctor.Instructions.Add(RunEvents.Make(2000, 6, 0, 9005800u, 10000700u, 10001700u, 10002700u, 10000701u));
        var rune = new EMEVD.Event(10002700, EMEVD.Event.RestBehaviorType.Default);
        rune.Instructions.AddRange([RunEvents.Make(2003, 12, 10000700u, (byte)1), RunEvents.Make(2003, 69, (byte)0, 10000700u, (byte)1),
            RunEvents.Make(2003, 66, (byte)0, 9101u, (byte)1), RunEvents.Make(2003, 66, (byte)0, 10000702u, (byte)1)]);
        script.Events.Add(rune);
        return EMEVD.Read(script.Write());
    }

    private static string? ErBossAssets(uint id) => id switch { 10001800 => "AEG099_001", 10001850 => "AEG099_002", 10001952 => "AEG099_060", 10001700 => "AEG099_003", 10000901 => "AEG110_001", _ => null };

    private static void ErBossFind()
    {
        var notes = new List<string>();
        var fights = ErBossArenas.Find(ErBossScript(), ErBossAssets, notes);
        Expect(fights.Count == 3, $"three boss rooms: {string.Join("; ", fights)} / {string.Join("; ", notes)}");
        Expect(fights[0] == new ErBossArenas.Fight(10000800, 10000800, 10001800, 902130000), $"Margit-like room: {fights[0]}");
        Expect(fights[1] == new ErBossArenas.Fight(10000850, 10000855, 10001850, 0), $"room from the event with parameters: {fights[1]}");
        Expect(fights[2] == new ErBossArenas.Fight(10000700, 10000700, 10001700, 0), $"Godrick-like room, by the network flag and to the fog, not the grace: {fights[2]}");
        Expect(notes.Any(n => n.Contains("10000900") && n.Contains("field boss")), "the field boss is left out with a note");
        Expect(ErBossArenas.EntityBase(MapId.Parse("m60_43_36_00")) == 1_043_360_000 && ErBossArenas.EntityBase(MapId.Parse("m10_00_00_00")) == 10_000_000
               && ErBossArenas.EntityBase(MapId.Parse("m61_45_40_00")) == 2_045_400_000, "entity bases");
        Expect(ErBossArenas.IsFogModel("aeg099_001") && !ErBossArenas.IsFogModel("AEG110_001") && !ErBossArenas.IsFogModel("AEG099_060"), "fog models");
        List<ErBossArenas.Arena> rooms = [.. new[] { 20f, 0f, 45f, 30f }.Select((r, i) => new ErBossArenas.Arena(MapId.Parse("m30_00_00_00"), $"room {i}", 1, 1) { Index = i, Radius = r, WavePoint = r > 0 ? 5u : 0 })];
        ErBossArenas.NumberWaves(rooms, 2, notes);
        Expect(rooms.Select(a => a.WaveIndex).SequenceEqual([-1, -1, 0, 1]) && notes.Any(n => n.Contains("room 0")), "wave survival takes the largest rooms");
    }

    private static void ErBossLanding()
    {
        var (p, yaw) = ErBossArenas.Landing(Vector3.Zero, 0, new Vector3(0, 0, -10));
        Expect(MathF.Abs(p.Z - ErBossArenas.OutsideFog) < 0.01f && MathF.Abs(p.X) < 0.01f && MathF.Abs(p.Y - ErBossArenas.AboveFloor) < 0.01f && MathF.Abs(yaw) < 0.5f,
            $"boss ahead along -Z: lands behind at +Z facing -Z ({p}, {yaw})");
        (p, yaw) = ErBossArenas.Landing(Vector3.Zero, 0, new Vector3(2, 0, 10));
        Expect(MathF.Abs(p.Z + ErBossArenas.OutsideFog) < 0.01f && MathF.Abs(MathF.Abs(yaw) - 180) < 0.5f, $"boss at +Z: lands at -Z facing +Z ({p}, {yaw})");
        (p, _) = ErBossArenas.Landing(new Vector3(10, 5, 10), 90, new Vector3(0, 5, 10));
        Expect(MathF.Abs(p.X - (10 + ErBossArenas.OutsideFog)) < 0.01f && MathF.Abs(p.Z - 10) < 0.01f, $"a turned fog: lands on the far side from the boss ({p})");
    }

    private static void ErBossPlaceAndWarp()
    {
        var map = MapId.Parse("m10_00_00_00");
        var msb = SyntheticHost();
        msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = "c2130", SibPath = "" });
        msb.Models.Assets.Add(new MSBE.Model.Asset { Name = "AEG099_001", SibPath = "" });
        var boss = new MSBE.Part.Enemy { Name = "c2130_0000", ModelName = "c2130", EntityID = 10000800, Position = new Vector3(0, 0, -20) };
        msb.Parts.Enemies.Add(boss);
        msb.Parts.Assets.Add(new MSBE.Part.Asset { Name = "AEG099_001_9000", ModelName = "AEG099_001", EntityID = 10001800, Position = new Vector3(0, 1, 0) });
        var fights = new[] { new ErBossArenas.Fight(10000800, 10000800, 10001800, 902130000), new ErBossArenas.Fight(10000850, 10000855, 10001850, 0) };
        var notes = new List<string>();
        var arenas = ErBossArenas.Place(msb, map, fights, id => id == 902130000 ? "Margit, the Fell Omen" : null, notes);
        arenas = ErBossArenas.Place(msb, map, fights, id => id == 902130000 ? "Margit, the Fell Omen" : null, notes);
        msb = MSBE.Read(msb.Write());
        Expect(arenas.Count == 1 && arenas[0].Name == "Margit, the Fell Omen" && arenas[0].PointEntity == 10009900 && arenas[0].Defeated == 10000800,
            $"one room placed: {string.Join("; ", arenas)}");
        Expect(notes.Any(n => n.Contains("10000850") && n.Contains("left out")), "a room whose boss isn't in the layout is left out");
        var points = msb.Parts.Players.Where(p => p.EntityID == 10009900).ToList();
        Expect(points.Count == 1 && points[0].Name == "c0000_9900" && points[0].Position.Z > 3 && msb.Parts.Players.Count == 2, "one landing point after a rerun, outside the fog");

        var common = SyntheticCommon();
        var numbered = arenas.Select((a, i) => a with { Index = i + 3 }).ToList();
        ErBossArenas.AddWarps(common, numbered);
        ErBossArenas.AddWarps(common, numbered);
        common = EMEVD.Read(common.Write());
        Expect(common.Events.Count(e => ErBossArenas.IsArenaEvent(e.ID)) == 1, "one warp event after a rerun");
        Expect(common.Events.Single(e => e.ID == 0).Instructions.Count(i => i.Bank == 2000 && BitConverter.ToUInt32(i.ArgData, 4) == ErBossArenas.EventId(3)) == 1, "started once");
        var ins = common.Events.Single(e => e.ID == ErBossArenas.EventId(3)).Instructions;
        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        int Flag(uint flag, byte state) => ins.FindIndex(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == flag && i.ArgData[8] == state);
        int warp = ins.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        Expect(ins[0].Bank == 1003 && U(ins[0], 4) == ErBossArenas.RequestFlag(3) && Flag(ErBossArenas.RequestFlag(3), 0) > 0, "waits for and clears its request flag");
        Expect(Flag(10000800, 0) is > 0 and var off && off < warp && Flag(RunEvents.Ds3RunActive, 0) < warp, "the boss is brought back and the DS3 run ends before the warp");
        Expect(warp == ins.Count - 2 && ins[warp].ArgData[0] == 10 && ins[warp].ArgData[1] == 0 && U(ins[warp], 4) == 10009900, "warps to the landing point, nothing after but the end");
        Expect(RunEvents.StepsAfterWarp(common).Count == 0, "no step after a warp");
        Expect(ErBossArenas.RequestFlag(0) == 1039296000 && ErBossArenas.EventId(ErBossArenas.MaxArenas - 1) == 1039296999
               && !MapStates.IsOurs(ErBossArenas.EventId(0)) && !BossArenas.IsArenaEvent(ErBossArenas.EventId(0)) && !BossKits.IsKitEvent(ErBossArenas.EventId(0)),
            "flags and events in 6000-6999, clear of the other run events");
        var lines = ErBossArenas.ListLines(numbered).ToList();
        Expect(lines.Count == 2 && lines[1] == $"m10_00_00_00\tMargit, the Fell Omen\t10000800\t{ErBossArenas.RequestFlag(3)}", $"list line: {lines[^1]}");
        var ds3Line = BossArenas.ListLines([new BossArenas.Arena(Ds3Id, ErId, "Test map", "Vordt", 45000830, 45005835, 0, [], 45009970) { Index = 1, Ds3Defeated = 13000830 }],
            f => f + 1).Last();
        Expect(ds3Line.Contains($"\t{BossArenas.RequestFlag(1)}\t13000831\t"), $"DS3 list line has the moved defeated flag: {ds3Line}");
    }

    // A Friede-like fight: two stages of one body in boss group 4505800 (first stage with the health bar), a second
    // body that only sits in the group, the first body again in a chapel with no group, and an ordinary enemy.
    private static MSB3 FriedeLike()
    {
        var ds3 = SyntheticDs3();
        var collision = ds3.Parts.Collisions[0].Name;
        MSB3.Part.Enemy Enemy(string name, int entity, int npc, int talk, params int[] groups)
        {
            var e = new MSB3.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, NPCParamID = npc, TalkID = talk, CollisionName = collision };
            for (int i = 0; i < groups.Length; i++)
                e.EntityGroups[i] = groups[i];
            return e;
        }
        foreach (var model in new[] { "c6020", "c6010", "c1240" })
            ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = model });
        ds3.Parts.Enemies.Add(Enemy("c6020_0001", 4000801, 602000, 450551, 4005800, 4005801));
        ds3.Parts.Enemies.Add(Enemy("c6020_0000", 4000800, 602001, 450552, 4005800));
        ds3.Parts.Enemies.Add(Enemy("c6010_0001", 4000803, 601000, 450560, 4005800));
        ds3.Parts.Enemies.Add(Enemy("c6020_0002", 4000710, 602002, 450500));
        ds3.Parts.Enemies.Add(Enemy("c1240_0000", 4000100, 124000, 0));
        var area = new MSB3.Region.Event { Name = "boss area", EntityID = 4002800, Position = new Vector3(-200, 26, -230) };
        area.Shape = new MSB.Shape.Box(18.9f, 12.6f, 4f);
        ds3.Regions.Add(area);
        return ds3;
    }

    private static EMEVD FriedeLikeScript()
    {
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var start = new EMEVD.Event(14005829, EMEVD.Event.RestBehaviorType.Default);
        // DS3 InitializeCommonEvent(20005800, defeated, fog, area, entry, fog action, boss group, first encounter, 0)
        start.Instructions.Add(RunEvents.Make(2000, 6, BossArenas.Ds3BossFight, 14000800, 4001800, 4002800, 14005805, 4001800, 4005800, 14000801, 0));
        script.Events.Add(start);
        var bar = new EMEVD.Event(14005813, EMEVD.Event.RestBehaviorType.Default);
        // Display Boss Health Bar: state, entity, slot, name. The first stage's bar comes after a second-slot one.
        bar.Instructions.Add(RunEvents.Make(2003, 11, (byte)1, 4000803, (short)1, 906021));
        bar.Instructions.Add(RunEvents.Make(2003, 11, (byte)1, 4000801, (short)0, 906020));
        script.Events.Add(bar);
        foreach (var id in new long[] { 14005811, 14005812, 14000830, 14005870, 14000100 })
            script.Events.Add(new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default));
        return script;
    }

    private static readonly Dictionary<int, string> FriedeNames = new()
    {
        [602000] = "Sister Friede - First Stage", [602001] = "Sister Friede - Second/Final Stage", [601000] = "Father Ariandel",
    };

    private static void BossTalkers()
    {
        var ds3 = FriedeLike();
        var encounter = EnemyPort.BossEncounter(ds3, new HashSet<long> { 4000801, 4000800 });
        Expect(encounter.SetEquals(new long[] { 4000801, 4000800 }), "the boss group holds both stages: " + string.Join(" ", encounter));
        Expect(!encounter.Contains(4000710), "the same body without the boss group (the chapel) is not in the fight");
        var withAriandel = EnemyPort.BossEncounter(ds3, new HashSet<long> { 4000801, 4000800, 4000803 });
        Expect(withAriandel.Contains(4000803), "a boss given a health bar is in the fight");
        Expect(!EnemyPort.IsPerson(ds3.Parts.Enemies.First(e => e.EntityID == 4000801), encounter), "a talking boss is not a person");
        Expect(EnemyPort.IsPerson(ds3.Parts.Enemies.First(e => e.EntityID == 4000710), encounter), "the chapel placement is a person");
        Expect(!EnemyPort.IsPerson(ds3.Parts.Enemies.First(e => e.EntityID == 4000100), encounter), "an ordinary enemy is not a person");

        // The chapel placement doesn't borrow the boss stages' ported rows; a model ported without NpcParam rows lends its row.
        var map = EnemyPort.ChrMap.Parse(["npc\t602000\tc6100\t61000010\t61000000\tSister Friede", "npc\t602001\tc6100\t61000011\t61000000\tSister Friede",
            "chr\tc6020\tc6100\t61000010\t61000000\tSister Friede", "chr\tc1400\tc7001\t70010000\t70010000\tFire Keeper"]);
        Expect(map.FindPerson(new("c6020", 602002, "Sister Friede", false, true)) is null, "the chapel Friede must not become the boss row");
        Expect(map.FindPerson(new("c6020", 602000, "Sister Friede", true, true))?.NpcParam == 61000010, "a boss stage finds its own row");
        Expect(map.FindPerson(new("c1400", 140000, "Fire Keeper", false, true))?.Model == "c7001", "a model-only row still serves a person");
    }

    private static void BossOtherStarts()
    {
        var script = new EMEVD();
        var e = new EMEVD.Event(0);
        // The Old Demon King: the map's own start event, a fog wall and music. Wolnir: a fog wall and music only.
        e.Instructions.Add(new EMEVD.Instruction(2000, 0, new object[] { 0, 13805857u, 13800830, 3801830, 3802830, 13805835, 3801830, 3800830 }));
        e.Instructions.Add(new EMEVD.Instruction(2000, 6, new object[] { 20005831, 13800830, 13805835, 13805836, 3802830, 3804831, 3804832, 13805832 }));
        e.Instructions.Add(new EMEVD.Instruction(2000, 6, new object[] { 20005810, 13800830, 3801830, 3802830, 10000 }));
        e.Instructions.Add(new EMEVD.Instruction(2000, 6, new object[] { 20005831, 13800800, 13805805, 13805806, 3802806, 3804801, 3804802, 13805802 }));
        e.Instructions.Add(new EMEVD.Instruction(2000, 6, new object[] { 20005810, 13800800, 3801800, 3802800, 10000 }));
        // A fog wall with no music (a side door) and an ordinary event call are not fights.
        e.Instructions.Add(new EMEVD.Instruction(2000, 6, new object[] { 20005810, 13800825, 3801890, 3802896, 10000 }));
        e.Instructions.Add(new EMEVD.Instruction(2000, 0, new object[] { 0, 13805900u, 13800500, 3801830, 3802830, 13805835, 0, 0 }));
        script.Events.Add(e);
        var starts = BossArenas.OtherStarts(script, []);
        Expect(starts.Count == 1, $"{starts.Count} starts (a fog wall and music alone, Wolnir, is not a start)");
        Expect(starts[0].SequenceEqual(new[] { 13800830, 3801830, 3802830, 13805835, 3801830, 3800830, 0, 0 }), "own start event: " + string.Join(",", starts[0]));
        Expect(BossArenas.OtherStarts(script, [[13800830, 0, 0, 0, 0, 0, 0, 0]]).Count == 0, "a fight the common event already starts is not found twice");
    }

    // High Lord Wolnir and Dancer of the Boreal Valley in miniature, renumbered into m40 (Wolnir 38008xx -> 40008xx,
    // Dancer 30008xx -> 40008xx + 90). Neither is started by 20005800: Wolnir's 13805809 plays the goblet cutscene and warps
    // the player into his room (3802802), then shows his bar and turns 13805805 on; Dancer's 13005890 waits for the
    // player in 3002700 and 3002895, wakes her, shows her bar and turns 13005885 on; 13005893 is the summon's join.
    private static (MSB3 Msb, EMEVD Script) OwnStartMap()
    {
        var ds3 = SyntheticDs3();
        var collision = ds3.Parts.Collisions[0].Name;
        foreach (var model in new[] { "c5160", "c1070", "c5270" })
            ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = model });
        MSB3.Part.Enemy Enemy(string name, int entity, Vector3 at, params int[] groups)
        {
            var e = new MSB3.Part.Enemy { Name = name, ModelName = name[..5], EntityID = entity, NPCParamID = 516000, CollisionName = collision, Position = at };
            for (int i = 0; i < groups.Length; i++)
                e.EntityGroups[i] = groups[i];
            return e;
        }
        ds3.Parts.Enemies.Add(Enemy("c5160_0000", 4000800, new Vector3(0, -100, 0)));
        ds3.Parts.Enemies.Add(Enemy("c1070_0090", 4000810, new Vector3(5, -100, 0), 4005800));
        ds3.Parts.Enemies.Add(Enemy("c5270_0001", 4000899, new Vector3(300, 10, 300)));
        void Region(int entity, Vector3 at, MSB.Shape shape) => ds3.Regions.Add(new MSB3.Region.Event { Name = $"r{entity}", EntityID = entity, Position = at, Shape = shape });
        Region(4002802, new Vector3(0, -100, 20), new MSB.Shape.Point());
        Region(4002700, new Vector3(250, 0, 250), new MSB.Shape.Box(10, 10, 10));
        Region(4002895, new Vector3(290, 10, 290), new MSB.Shape.Box(20, 10, 20));

        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        EMEVD.Event Event(long id, params EMEVD.Instruction[] ins)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.AddRange(ins);
            script.Events.Add(e);
            return e;
        }
        EMEVD.Instruction I(int bank, int id, params object[] args) => new(bank, id, args);
        Event(0);
        // Wolnir: start (cutscene warp, wake, bar, flag), defeat (Handle Boss Defeat, defeated flag), phase music.
        Event(14005809,
            I(2004, 1, 4005800, (byte)0),
            I(2002, 4, 40000000, 0u, 4002802, (byte)40, (byte)0, 10000),
            I(2004, 1, 4000800, (byte)1), I(2004, 1, 4005800, (byte)1), I(2004, 39, 4000800, (byte)1), I(2004, 39, 4005800, (byte)0),
            I(2003, 11, (sbyte)1, 4000800, (short)0, 905160),
            I(2003, 62, 14005805, (byte)1));
        Event(14000800,
            I(4, 0, (sbyte)0, 4000800, (byte)0, (byte)0, 1f),
            I(2003, 12, 4000800),
            I(2003, 2, 14000800, (byte)1), I(2003, 2, 9315, (byte)1));
        Event(14005811, I(2003, 2, 14005802, (byte)1));
        // Dancer: start (areas, wake, bar, flag), summon join (White Phantom, bar, other flags), defeat.
        Event(14005890,
            I(3, 2, (sbyte)1, (byte)1, 10000, 4002700, 1),
            I(3, 2, (sbyte)0, (byte)1, 10000, 4002895, 1),
            I(2004, 5, 4000899, (byte)1),
            I(2010, 4, 4002899, (byte)1), I(2010, 4, 4002898, (byte)0),
            I(2003, 11, (sbyte)1, 4000899, (short)0, 905270),
            I(2003, 62, 14005885, (byte)1));
        Event(14005893,
            I(4, 3, (sbyte)1, 10000, (sbyte)1, (sbyte)0, 1f),
            I(2003, 11, (sbyte)1, 4000899, (short)0, 905270),
            I(2003, 2, 14005886, (byte)1));
        Event(14005895,
            I(2003, 12, 4000899),
            I(2003, 2, 14000890, (byte)1));
        return (ds3, script);
    }

    private static void BossOwnStarts()
    {
        var (ds3, script) = OwnStartMap();
        script = EMEVD.Read(script.Write());
        var own = BossArenas.OwnStarts(script, Ds3Id, new HashSet<int>());
        Expect(own.Count == 2, $"{own.Count} fights found from their defeat");
        var wolnir = own.Single(o => o.Boss == 4000800);
        Expect(wolnir.Defeated == 14000800 && wolnir.StartEvents.SequenceEqual([14005809]) && wolnir.WarpPoint == 4002802,
            $"Wolnir: defeated {wolnir.Defeated}, start {string.Join(",", wolnir.StartEvents)}, warp {wolnir.WarpPoint}");
        Expect(wolnir.Flags.SequenceEqual([14005805]) && wolnir.Wake.SequenceEqual([4000800, 4005800]), "Wolnir wakes himself and his skeleton group and turns the entry flag on");
        Expect(wolnir.Bars.SequenceEqual([(4000800, 0, 905160)]), "Wolnir's bar");
        Expect(wolnir.Solid.SequenceEqual([4000800]), "his start turns his own body collision back on, not his skeletons'");
        var dancer = own.Single(o => o.Boss == 4000899);
        Expect(dancer.Defeated == 14000890 && dancer.StartEvents.SequenceEqual([14005890]) && dancer.Area == 4002895 && dancer.WarpPoint == 0,
            $"Dancer: start {string.Join(",", dancer.StartEvents)} (not the summon's join), area {dancer.Area} (the last before her bar)");
        Expect(dancer.Flags.SequenceEqual([14005885]), "Dancer's entry flag, not the join's");
        Expect(dancer.Music.SequenceEqual([4002899]) && wolnir.Music.Count == 0, "the music region Dancer's start turns on (not the one it turns off): " + string.Join(" ", dancer.Music));
        Expect(BossArenas.OwnStarts(script, Ds3Id, new HashSet<int> { 14000800 }).Single().Boss == 4000899, "a fight already found is not found twice");

        var fights = BossArenas.Find(ds3, script, Ds3Id, e => e.ModelName == "c5160" ? "High Lord Wolnir" : e.ModelName == "c5270" ? "Dancer of the Boreal Valley" : null);
        Expect(fights.Count == 2, $"{fights.Count} fights");
        var w = fights.Single(f => f.Boss == 4000800);
        Expect(w.Name == "High Lord Wolnir" && w.Entry == 14005805 && w.FirstEncounter == 0 && w.Direct is not null, "Wolnir's fight");
        Expect(w.Point == new Vector3(0, -99.9f, 20) && !w.ArrivesInArea, $"Wolnir lands on the start event's warp point: {w.Point}");
        Expect(w.Events.Contains(14005809u) && w.Events.Contains(14005811u) && !w.Events.Contains(14005890u), "Wolnir's events, not Dancer's: " + string.Join(" ", w.Events));
        Expect(w.StateFlags.Contains(14005805u) && w.StateFlags.Contains(14005802u), "flags his events turn on are reset");
        var d = fights.Single(f => f.Boss == 4000899);
        Expect(d.Area == 4002895 && d.ArrivesInArea && BossArenas.Contains(ds3.Regions.GetEntries().First(r => r.EntityID == 4002895), d.Point),
            $"Dancer lands in the area her start waits for: {d.Point}");

        // Placed, and the arrive event wakes, shows the bar and turns the flags on after the entry flag.
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        layout.Msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = "c5160" });
        layout.Msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c5160_0000", ModelName = "c5160", EntityID = (uint)(ErId.EntityBase + 800) });
        var notes = new List<string>();
        var arenas = BossArenas.Place(layout.Msb, ds3, fights, new MapSlots.Slot(Ds3Id, ErId, "Test map"), notes);
        Expect(arenas.Count == 1 && notes.Any(n => n.Contains("left out")), "only the placed boss gets a warp");
        var a = arenas[0] with { Index = 4 };
        Expect(a.Wake.SequenceEqual([(uint)ErId.EntityBase + 800, (uint)ErId.EntityBase + 5800]) && a.Bars.Single() == ((uint)ErId.EntityBase + 800, (short)0, (int)MapText.Name(905160)),
            "wake and bar entities move to the slot, the bar's name to DS3's own names");
        var common = SyntheticCommon();
        BossArenas.AddWarps(common, [a], f => f + 1);
        common = EMEVD.Read(common.Write());
        var arrive = common.Events.Single(e => e.ID == BossArenas.ArriveEventId(4)).Instructions;
        int entry = arrive.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == 14005805 + 1 && i.ArgData[8] == 1);
        int wake = arrive.FindIndex(i => i.Bank == 2004 && i.ID == 5 && BitConverter.ToUInt32(i.ArgData, 0) == ErId.EntityBase + 800 && i.ArgData[4] == 1);
        int ai = arrive.FindIndex(i => i.Bank == 2004 && i.ID == 1 && BitConverter.ToUInt32(i.ArgData, 0) == ErId.EntityBase + 5800 && i.ArgData[4] == 1);
        int bar = arrive.FindIndex(i => i.Bank == 2003 && i.ID == 11 && i.ArgData.Length == 16 && i.ArgData[0] == 1
                                        && BitConverter.ToUInt32(i.ArgData, 4) == ErId.EntityBase + 800 && BitConverter.ToInt32(i.ArgData, 12) == MapText.Name(905160));
        Expect(entry > 0 && wake > entry && ai > wake && bar > ai && bar < arrive.Count - 1, $"arrive: entry {entry}, wake {wake}, ai {ai}, bar {bar}");
        var solid = arrive.Where(i => i.Bank == 2004 && i.ID == 39).ToList();
        Expect(solid.Count == 1 && BitConverter.ToUInt32(solid[0].ArgData, 0) == ErId.EntityBase + 800 && solid[0].ArgData[4] == 1, "the arrive event turns his body collision on");
        Expect(!arrive.Any(i => i.Bank == 3 && i.ID == 2), "landing on a warp point, the arrive event doesn't wait for an area");

        // A start's music regions: their switch flags turned on after the bar (Dancer's music, 1.0.863).
        var withMusic = SyntheticCommon();
        BossArenas.AddWarps(withMusic, [a with { Ds3Music = [4002899, 4002777] }], f => f + 1, r => r == 4002899 ? 1039295004u : MapMusic.Plan.SpareFlag);
        var played = EMEVD.Read(withMusic.Write()).Events.Single(e => e.ID == BossArenas.ArriveEventId(4)).Instructions;
        int Switch(uint flag) => played.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == flag && i.ArgData[8] == 1);
        Expect(Switch(1039295004) > played.FindIndex(i => i.Bank == 2003 && i.ID == 11) && Switch(MapMusic.Plan.SpareFlag) < 0,
            "the arrive event turns the track's switch flag on; a region that is no track sets nothing");
    }

    private static void BossArenaFind()
    {
        var ds3 = FriedeLike();
        var fights = BossArenas.Find(ds3, FriedeLikeScript(), Ds3Id, e => FriedeNames.GetValueOrDefault(e.NPCParamID));
        Expect(fights.Count == 1, $"{fights.Count} fights");
        var f = fights[0];
        Expect(f.Name == "Sister Friede", $"named after the first main health bar without its stage: '{f.Name}'");
        Expect(f.Defeated == 14000800 && f.Entry == 14005805 && f.FirstEncounter == 14000801 && f.Area == 4002800 && f.Boss == 4005800, "the call's arguments");
        Expect(f.Point == new Vector3(-200, 27.5f, -230), $"lands 1.5 m above the area's bottom: {f.Point}");
        Expect(f.Events.Order().SequenceEqual(new uint[] { 14000830, 14005811, 14005812, 14005813, 14005829 }),
            "the fight's events are 800-849 and 5800-5849 of the map, not the defeated flag or other numbers: " + string.Join(" ", f.Events));

        // A player point inside the area is where FromSoftware put the player on the floor.
        ds3.Parts.Players.Add(new MSB3.Part.Player { Name = "c0000_0010", ModelName = "c0000", Position = new Vector3(-195, 27.4f, -231) });
        Expect(BossArenas.Find(ds3, FriedeLikeScript(), Ds3Id)[0].Point == new Vector3(-195, 27.4f, -231), "a player point inside the area wins");
        Expect(BossArenas.Find(ds3, FriedeLikeScript(), Ds3Id)[0].ArrivesInArea, "an arrival at a player point inside the area is in the area");
        var unnamed = BossArenas.Find(ds3, FriedeLikeScript(), Ds3Id);
        Expect(unnamed[0].Name == "Boss 14000800", $"without names: '{unnamed[0].Name}'");
        // A call that names no boss (Dragonslayer Armour, the Twin Princes): the fight's first main health bar is the boss.
        var noBoss = FriedeLikeScript();
        var call = noBoss.Events.First(e => e.ID == 14005829).Instructions[0];
        BitConverter.GetBytes(0).CopyTo(call.ArgData, 24);
        var found = BossArenas.Find(ds3, noBoss, Ds3Id)[0];
        Expect(found.Boss == 4000801, $"a fight called without a boss takes its main health bar's character: {found.Boss}");
        Expect(BossArenas.Members(ds3, found.Boss).Contains(4000801), "and that character is its member");
        // A second fight starting at 830 cuts the first fight's events there.
        var cut = BossArenas.FightEvents(FriedeLikeScript(), Ds3Id, 14000800, [800, 830]);
        Expect(!cut.Contains(14000830) && cut.Contains(14005829), "the next fight's numbers belong to the next fight");
        // The area's rotation is honoured: a 90-degree box is long along Z.
        var turned = new MSB3.Region.Event { Position = Vector3.Zero, Rotation = new Vector3(0, 90, 0), Shape = new MSB.Shape.Box(10, 2, 4) };
        Expect(BossArenas.Contains(turned, new Vector3(0.5f, 1, 4)) && !BossArenas.Contains(turned, new Vector3(4, 1, 0.5f)), "rotated box test");
    }

    private static void BossArenaPlace()
    {
        var ds3 = FriedeLike();
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var fights = BossArenas.Find(ds3, FriedeLikeScript(), Ds3Id, e => FriedeNames.GetValueOrDefault(e.NPCParamID));
        var slot = new MapSlots.Slot(Ds3Id, ErId, "Test map");
        var notes = new List<string>();
        Expect(BossArenas.Place(layout.Msb, ds3, fights, slot, notes).Count == 0 && notes.Any(n => n.Contains("left out")),
            "no warp when the boss wasn't placed");

        layout.Msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = "c6020" });
        var bossPart = new MSBE.Part.Enemy { Name = "c6020_0001", ModelName = "c6020", EntityID = (uint)(ErId.EntityBase + 801) };
        layout.Msb.Parts.Enemies.Add(bossPart);
        // An entity already using the first point's number pushes the point to the next one.
        var players = layout.Msb.Parts.Players.Count;
        var taken = (MSBE.Part.Player)layout.Msb.Parts.Players[0].DeepCopy();
        taken.EntityID = (uint)(ErId.EntityBase + BossArenas.FirstPointNumber);
        taken.Name = "c0000_0500";
        layout.Msb.Parts.Players.Add(taken);
        var arenas = BossArenas.Place(layout.Msb, ds3, fights, slot, notes);
        Expect(arenas.Count == 1, $"{arenas.Count} arenas");
        var a = arenas[0];
        Expect(a.PointEntity == ErId.EntityBase + BossArenas.FirstPointNumber + 1, $"arrival entity {a.PointEntity}");
        Expect(a.Defeated == ErId.EntityBase + 800 && a.Entry == ErId.EntityBase + 5805 && a.FirstEncounter == ErId.EntityBase + 801,
            "flags move to the slot like the map's own events");
        Expect(a.Events.All(id => id / 10_000 == ErId.EntityBase / 10_000), "event IDs move to the slot");
        Expect(layout.Msb.Parts.Players.Count == players + 3, "one new arrival point and one wave survival point");
        var wavePoint = layout.Msb.Parts.Players.SingleOrDefault(p => p.EntityID == a.WavePointEntity);
        Expect(a.WavePointEntity == ErId.EntityBase + BossArenas.FirstWavePointNumber && wavePoint is not null
               && Vector3.Distance(wavePoint.Position, bossPart.Position) < 0.5f, $"the wave point stands at the boss's spot ({a.WavePointEntity})");
        Expect(a.Members.Contains(bossPart.EntityID), "the wave warp knows the boss's characters");
        var point = layout.Msb.Parts.Players.Single(p => p.EntityID == a.PointEntity);
        Expect(point.Position == fights[0].Point && point.ModelName == "c0000", "the point stands where the fight lands");
        Expect(BossArenas.FacingYaw(default, new Vector3(10, 5, 0)) is { } east && MathF.Abs(east + 90) < 0.01f
            && BossArenas.FacingYaw(default, new Vector3(0, 0, -10)) is { } south && MathF.Abs(south) < 0.01f
            && BossArenas.FacingYaw(default, new Vector3(0.1f, 9, 0.1f)) is null, "yaw towards a point: -Z is 0, +X is -90, none on the spot");
        // DS3's own: Halflight at (-387.56, -283.63) with yaw -10.41 looks at his door region at (-382.24, -313.68).
        Expect(BossArenas.FacingYaw(new Vector3(-387.56f, 0, -283.63f), new Vector3(-382.24f, 0, -313.68f)) is { } door && MathF.Abs(door + 10.41f) < 0.5f,
            "Halflight's own yaw is the yaw towards his door");
        Expect(BossArenas.FacingYaw(point.Position, bossPart.Position) is not { } want || point.Rotation == new Vector3(0, want, 0),
            $"the point faces the boss ({point.Rotation})");
        bossPart.Position = fights[0].Point + new Vector3(-20, 3, 0);
        var turned = BossArenas.Place(layout.Msb, ds3, fights, slot, notes).Single();
        Expect(MathF.Abs(layout.Msb.Parts.Players.Single(p => p.EntityID == turned.PointEntity).Rotation.Y - 90) < 0.01f, "a boss to the -X side: yaw 90");
        var back = MSBE.Read(layout.Msb.Write());
        Expect(back.Parts.Players.Count(p => p.EntityID == a.PointEntity) == 1, "the point reads back");
        Expect(BossArenas.ListLines([a with { Index = 3, Radius = 23.5f }]).Last() == $"{Ds3Id}\t{ErId}\tTest map\tSister Friede\t{BossArenas.RequestFlag(3)}\t{a.Defeated}"
               + $"\t{BossArenas.WaveRequestFlag(3)}\t{BossArenas.WavePendingFlag(3)}\t23.5\t0\t0\t0\t0\t0\t0 0 0", "list line: defeated flag, then the wave warp's flags and radius");
        Expect(BossArenas.ListLines([a with { Index = 3, WavePointEntity = 0 }]).Last().Contains("\t0\t0\t0\t"), "no wave point: zeros");
    }

    // Deacons of the Deep in miniature (m40 numbers): phase 2 turns 5802 on; the curse pick (5820) clears and picks
    // one of the passed-in range 4810-4842; 5821 per deacon turns its passed-in flag on. All must be reset, or a second
    // fight never picks a deacon (1.0.640).
    private static void BossFightFlags()
    {
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        var phase = new EMEVD.Event(14005812, EMEVD.Event.RestBehaviorType.Default);
        phase.Instructions.Add(RunEvents.Make(2003, 2, 14005802, (byte)1));
        phase.Instructions.Add(RunEvents.Make(2003, 2, 14000800, (byte)1));   // the defeated flag: left to the warp
        phase.Instructions.Add(RunEvents.Make(2003, 2, 50002000, (byte)1));   // a global flag: not the map's
        phase.Instructions.Add(RunEvents.Make(2003, 2, 14005803, (byte)0));   // turned off: nothing to reset
        script.Events.Add(phase);
        var pick = new EMEVD.Event(14005820, EMEVD.Event.RestBehaviorType.Restart);
        pick.Instructions.Add(RunEvents.Make(2003, 63, 0, 0, (byte)0));
        pick.Instructions.Add(RunEvents.Make(2003, 17, 0, 0, (byte)1));
        pick.Parameters.Add(new EMEVD.Parameter(1, 0, 0, 4));
        pick.Parameters.Add(new EMEVD.Parameter(1, 4, 4, 4));
        script.Events.Add(pick);
        var deacon = new EMEVD.Event(14005821, EMEVD.Event.RestBehaviorType.Restart);
        deacon.Instructions.Add(RunEvents.Make(2003, 62, 0, (byte)1));
        deacon.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        script.Events.Add(deacon);
        var unrelated = new EMEVD.Event(14005900, EMEVD.Event.RestBehaviorType.Default);
        unrelated.Instructions.Add(RunEvents.Make(2003, 2, 14005901, (byte)1));
        script.Events.Add(unrelated);
        var ctor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
        ctor.Instructions.Add(RunEvents.Make(2000, 0, 0, 14005820u, 14004810, 14004812));
        ctor.Instructions.Add(RunEvents.Make(2000, 0, 0, 14005821u, 14004810));
        ctor.Instructions.Add(RunEvents.Make(2000, 0, 1, 14005821u, 14004811));
        script.Events.Insert(0, ctor);
        script = EMEVD.Read(script.Write());

        var flags = BossArenas.FightFlags(script, Ds3Id, [14005812, 14005820, 14005821], 14000800);
        Expect(flags.SequenceEqual(new uint[] { 14004810, 14004811, 14004812, 14005802 }),
            "the phase flag and the passed-in curse flags, not the defeated, global, turned-off or other events' flags: " + string.Join(" ", flags));
    }

    private static void BossWaveWarps()
    {
        var common = SyntheticCommon();
        var arena = new BossArenas.Arena(Ds3Id, ErId, "Test map", "Sister Friede", 45000800, 45005805, 45000801, [45005811], 45009970)
            { Index = 2, WavePointEntity = 45009940, Radius = 30, Members = [45000801u, 45000802u] };
        var noWave = arena with { Name = "Vordt", Index = 3, WavePointEntity = 0 };
        BossArenas.AddWarps(common, [arena, noWave]);
        BossArenas.AddWarps(common, [arena, noWave]);
        common = EMEVD.Read(common.Write());
        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        int Flag(List<EMEVD.Instruction> list, uint flag, byte state) => list.FindIndex(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == flag && i.ArgData[8] == state);
        Expect(BossArenas.WaveRequestFlag(2) == BossArenas.RequestFlag(52) && BossArenas.WavePendingFlag(2) == 1039290452
               && BossArenas.IsArenaEvent(BossArenas.EventId(52)) && BossArenas.IsArenaEvent(BossArenas.ArriveEventId(52)),
            "wave numbers are the arena's upper half of its own ranges");
        var wave = common.Events.SingleOrDefault(e => e.ID == BossArenas.EventId(52));
        var arrive = common.Events.SingleOrDefault(e => e.ID == BossArenas.ArriveEventId(52));
        Expect(wave is not null && arrive is not null, "a wave warp and its arrive event");
        Expect(!common.Events.Any(e => e.ID == BossArenas.EventId(53)), "no wave warp without a wave point");
        Expect(common.Events.Count(e => BossArenas.IsArenaEvent(e.ID)) == 6, "a rerun replaces them (2 + 2 fight events, 2 wave events)");
        var ins = wave!.Instructions;
        int warp = ins.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        Expect(U(ins[0], 4) == BossArenas.WaveRequestFlag(2), "waits for the wave request flag");
        Expect(Flag(ins, 45000800, 1) is > 0 and var beaten && beaten < warp, "the defeated flag on before the load");
        Expect(Flag(ins, 45005805, 1) < 0 && Flag(ins, 45000801, 1) < 0, "never begins the fight");
        Expect(warp > 0 && U(ins[warp], 4) == 45009940 && warp == ins.Count - 2, "warps to the wave point, nothing after it");
        Expect(Flag(ins, BossArenas.WavePendingFlag(2), 1) is > 0 and var p && p < warp, "pending before the warp");
        var a = arrive!.Instructions;
        int off = Flag(a, BossArenas.WavePendingFlag(2), 0);
        Expect(off > 0 && a.Count(i => i.Bank == 2004 && i.ID == 5 && i.ArgData[4] == 0) == 2
               && a.FindLastIndex(i => i.Bank == 2004 && i.ID == 5) < off, "the boss's characters off, then the pending flag off (the menu's arrival signal)");
        Expect(RunEvents.StepsAfterWarp(common).Count == 0, "no run event has a step after its warp");
        Expect(BossArenas.WaveRadius(Vector3.Zero, new Vector3(0, 0, 3), null) == BossArenas.MinWaveRadius
               && BossArenas.WaveRadius(Vector3.Zero, new Vector3(30, 0, 40), null) == 50
               && BossArenas.WaveRadius(Vector3.Zero, new Vector3(500, 0, 0), null) == BossArenas.MaxWaveRadius,
            "radius: boss to arrival point, clamped");
    }

    private static void BossArenaEvents()
    {
        var common = SyntheticCommon();
        var arena = new BossArenas.Arena(Ds3Id, ErId, "Test map", "Sister Friede", 45000800, 45005805, 45000801, [45005811, 45005812], 45009970) { Index = 2 };
        var noFirst = arena with { Name = "Vordt", Defeated = 45000830, Entry = 45005835, FirstEncounter = 0, Events = [], Index = 3 };
        BossArenas.AddWarps(common, [arena, noFirst]);
        BossArenas.AddWarps(common, [arena, noFirst]);
        common = EMEVD.Read(common.Write());
        Expect(common.Events.Count(e => BossArenas.IsArenaEvent(e.ID)) == 4, "a warp and an arrive event per arena after a rerun");
        int Inits(long id) => common.Events.Single(e => e.ID == 0).Instructions.Count(i => i.Bank == 2000 && BitConverter.ToUInt32(i.ArgData, 4) == id);
        Expect(Inits(BossArenas.EventId(2)) == 1 && Inits(BossArenas.EventId(3)) == 1 && Inits(BossArenas.ArriveEventId(2)) == 1 && Inits(BossArenas.ArriveEventId(3)) == 1,
            "each started once from the constructor");
        Expect(BossArenas.PendingFlag(2) == 1039290402 && BossArenas.ArriveEventId(2) == 1039293402 && !BossKits.IsKitEvent(BossArenas.ArriveEventId(99))
               && !CutsceneMenu.IsMenuEvent(BossArenas.ArriveEventId(0)) && BossArenas.PendingFlag(99) != CutsceneMenu.PendingFlag(0),
            "pending flags in the saved range (0-999), arrive events clear of the kits' and cutscenes' numbers");

        var ins = common.Events.Single(e => e.ID == BossArenas.EventId(2)).Instructions;
        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        int Flag(List<EMEVD.Instruction> list, uint flag, byte state) => list.FindIndex(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == flag && i.ArgData[8] == state);
        int warp = ins.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        Expect(ins[0].Bank == 1003 && ins[0].ID == 0 && U(ins[0], 4) == BossArenas.RequestFlag(2), "waits for its request flag");
        Expect(Flag(ins, BossArenas.RequestFlag(2), 0) > 0 && Flag(ins, RunEvents.Ds3RunActive, 1) > 0, "clears the request and marks the run active");
        Expect(warp > 0 && ins[warp].ArgData[0] == ErId.Area && ins[warp].ArgData[1] == ErId.Block && U(ins[warp], 4) == 45009970, "warps to the arrival point");
        foreach (var off in new uint[] { 45000800, 45005805, 45000801, 45005811, 45005812 })
            Expect(Flag(ins, off, 0) is >= 0 and var at && at < warp, $"flag {off} is cleared before the warp");
        Expect(Flag(ins, BossArenas.PendingFlag(2), 1) is > 0 and var pend && pend < warp, "marks the fight pending before the warp");
        // The warp's load starts common.emevd's events over, so nothing may follow the warp but the end (1.0.636).
        Expect(warp == ins.Count - 2 && ins[^1].Bank == 1000 && ins[^1].ID == 4 && ins[^1].ArgData[0] == 1, "only end-and-restart after the warp");
        Expect(Flag(ins, 45005805, 1) < 0 && Flag(ins, 45000801, 1) < 0, "the warp event itself never begins the fight");
        Expect(RunEvents.StepsAfterWarp(common).Count == 0, "no run event has a step after its warp");
        var bad = new EMEVD.Event(RunEvents.FlagBlock + 1999, EMEVD.Event.RestBehaviorType.Default);
        bad.Instructions.Add(RunEvents.Make(2003, 14, (byte)45, (byte)0, (byte)0, (byte)0, 45009970u, 0));
        bad.Instructions.Add(RunEvents.Make(1001, 0, 1f));
        bad.Instructions.Add(RunEvents.Make(2003, 66, (byte)0, 45005805u, (byte)1));
        var withBad = EMEVD.Read(common.Write());
        withBad.Events.Add(bad);
        Expect(RunEvents.StepsAfterWarp(withBad).SequenceEqual([(long)bad.ID]), "a flag set after a warp is caught");

        // A fight whose own event plays the intro and turns the first encounter on (the Abyss Watchers' 13305810).
        var watchers = new EMEVD.Event(13305810, EMEVD.Event.RestBehaviorType.Restart);
        watchers.Instructions.Add(RunEvents.Make(3, 0, (sbyte)1, (byte)1, (byte)0, 13305805));
        watchers.Instructions.Add(RunEvents.Make(3, 2, (sbyte)1, (byte)1, 10000, 3302800, 1));
        watchers.Instructions.Add(RunEvents.Make(2002, 3, 33000010, 0, 10000));
        watchers.Instructions.Add(RunEvents.Make(2003, 62, 13300801, (byte)1));
        var introScript = new EMEVD(EMEVD.Game.DarkSouls3);
        introScript.Events.Add(watchers);
        Expect(BossArenas.OwnIntro(introScript, 13300801, 13305805) == 33000010, "an event that waits for the entry flag, plays a cutscene and turns the first encounter on is the fight's own intro");
        Expect(BossArenas.OwnIntro(introScript, 13300801, 13305806) == 0, "not when it waits for another flag (a talk's)");
        Expect(BossArenas.OwnIntro(introScript, 13300802, 13305805) == 0, "nor for another fight's first encounter");
        var own = EMEVD.Read(SyntheticCommon().Write());
        BossArenas.AddWarps(own, [arena with { PlaysOwnIntro = true }]);
        var ownArrive = own.Events.Single(e => e.ID == BossArenas.ArriveEventId(2)).Instructions;
        int OwnFlag(uint flag, byte state) => ownArrive.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == flag && i.ArgData[8] == state);
        Expect(OwnFlag(45005805, 1) > 0 && OwnFlag(45000801, 1) < 0, "its arrive event turns the entry flag on and leaves the first encounter to the fight's own event");

        var arr = common.Events.Single(e => e.ID == BossArenas.ArriveEventId(2)).Instructions;
        int inMap = arr.FindIndex(i => i.Bank == 3 && i.ID == 8), loaded = arr.FindIndex(i => i.Bank == 3 && i.ID == 30);
        Expect(arr[0].Bank == 1003 && arr[0].ID == 0 && U(arr[0], 4) == BossArenas.PendingFlag(2), "the arrive event waits for the pending flag");
        Expect(loaded > 0 && inMap > loaded && arr[inMap].ArgData[1] == 1 && arr[inMap].ArgData[2] == ErId.Area && arr[inMap].ArgData[3] == ErId.Block,
            "then for the map loaded and the player in it");
        Expect(Flag(arr, BossArenas.PendingFlag(2), 0) > inMap, "clears the pending flag");
        Expect(Flag(arr, 45000801, 1) > inMap && Flag(arr, 45005805, 1) > Flag(arr, 45000801, 1), "begins the fight once in the map: first encounter, then entry");
        Expect(arr[^1].Bank == 1000 && arr[^1].ID == 4 && arr[^1].ArgData[0] == 1, "ends and restarts, so it can be used again");

        var plain = common.Events.Single(e => e.ID == BossArenas.ArriveEventId(3)).Instructions;
        Expect(plain.Count(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == 0) == 0, "no flag 0 for a fight without a first encounter");
        Expect(plain.Any(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == 45005835 && i.ArgData[8] == 1), "still sets the entry flag");
        Expect(!arr.Any(i => i.Bank == 3 && i.ID == 2), "an arrival outside the fight area doesn't wait for the area (Gundyr lands 8 m from him)");

        // Landing in an intro area, the map's own event begins the fight: no pending flag, no arrive event.
        var intro = SyntheticCommon();
        BossArenas.AddWarps(intro, [arena with { Name = "Vordt", Index = 5, LandsAtIntro = true }]);
        intro = EMEVD.Read(intro.Write());
        Expect(!intro.Events.Any(e => e.ID == BossArenas.ArriveEventId(5))
               && Flag(intro.Events.Single(e => e.ID == BossArenas.EventId(5)).Instructions, BossArenas.PendingFlag(5), 1) < 0, "an intro landing has no arrive step");

        // Deacons of the Deep: the arrival lies in the doorway box 3502800, which DS3's 13505810 and the boss music
        // check together with the entry flag. The arrive event turns the entry flag on only while the player stands in it.
        var inArea = arena with { Name = "Deacons of the Deep", Index = 4, AreaEntity = 45002800, ArrivesInArea = true };
        var deacons = SyntheticCommon();
        BossArenas.AddWarps(deacons, [inArea]);
        var d = EMEVD.Read(deacons.Write()).Events.Single(e => e.ID == BossArenas.ArriveEventId(4)).Instructions;
        int areaWait = d.FindIndex(i => i.Bank == 3 && i.ID == 2 && i.ArgData[0] == 0 && i.ArgData[1] == 1
                                        && BitConverter.ToUInt32(i.ArgData, 4) == 10000 && BitConverter.ToUInt32(i.ArgData, 8) == 45002800);
        int entryOn = d.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == 45005805 && i.ArgData[8] == 1);
        int dInMap = d.FindIndex(i => i.Bank == 3 && i.ID == 8);
        Expect(areaWait > dInMap && entryOn > areaWait, $"waits for the player in the fight area before the entry flag (in map {dInMap}, area {areaWait}, entry {entryOn})");
    }

    // Vordt's 13005810 in miniature: reads the first-encounter flag once, waits for the player in the gate box, then
    // turns the flag on (DS3 shows Vordt there, after the intro cutscene).
    private static EMEVD VordtLikeScript(bool turnsOn = true, int area = 4002815)
    {
        var script = FriedeLikeScript();
        var appear = new EMEVD.Event(14005810, EMEVD.Event.RestBehaviorType.Restart);
        appear.Instructions.Add(RunEvents.Make(1003, 101, (byte)1, (byte)1, (byte)0, 14000801));
        appear.Instructions.Add(RunEvents.Make(3, 2, (sbyte)1, (byte)1, 10000, area, 1));
        appear.Instructions.Add(RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)1));
        if (turnsOn)
            appear.Instructions.Add(RunEvents.Make(2003, 62, 14000801, (byte)1));
        script.Events.Add(appear);
        return script;
    }

    private static void BossArenaIntro()
    {
        var ds3 = FriedeLike();
        ds3.Regions.Add(new MSB3.Region.Event { Name = "gate box", EntityID = 4002815, Position = new Vector3(-200, 20, -250), Shape = new MSB.Shape.Box(6, 6, 24) });
        var f = BossArenas.Find(ds3, VordtLikeScript(), Ds3Id)[0];
        Expect(f.IntroArea == 4002815, $"the gate box is the intro area: {f.IntroArea}");
        Expect(f.Point == new Vector3(-200, 21.5f, -250) && f.PointFrom.StartsWith("intro "), $"lands in the gate box: {f.Point} ({f.PointFrom})");
        Expect(BossArenas.IntroArea(VordtLikeScript(), 14000801, 4002800) == 4002815, "found directly");
        Expect(BossArenas.Find(ds3, VordtLikeScript(turnsOn: false), Ds3Id)[0] is { IntroArea: 0 } plain && plain.Point == new Vector3(-200, 27.5f, -230),
            "an event that doesn't turn the first encounter on is not an intro");
        Expect(BossArenas.IntroArea(VordtLikeScript(area: 4002800), 14000801, 4002800) == 0, "waiting in the fight's own area is not an intro");
        Expect(BossArenas.IntroArea(VordtLikeScript(), 0, 4002800) == 0, "no first-encounter flag, no intro");

        // The warp then clears the first encounter before it lands and leaves it, and the entry flag, to the map's event.
        var common = SyntheticCommon();
        var arena = new BossArenas.Arena(Ds3Id, ErId, "Test map", "Vordt", 45000800, 45005805, 45000801, [], 45009970) { Index = 1, LandsAtIntro = true };
        BossArenas.AddWarps(common, [arena]);
        var ins = EMEVD.Read(common.Write()).Events.Single(e => e.ID == BossArenas.EventId(1)).Instructions;
        int Flag(uint flag, byte state) => ins.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == flag && i.ArgData[8] == state);
        int warp = ins.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        Expect(Flag(45000801, 0) is >= 0 and var off && off < warp, "the first encounter is cleared before the warp");
        Expect(Flag(45000801, 1) < 0 && Flag(45005805, 1) < 0, "neither the first encounter nor the entry flag is set by the warp");
    }

    private static void BossStartGates()
    {
        // The Nameless King's shape (13205860): the start event waits for the bell's flag, then for the entry flag, and shows the bar.
        var script = FriedeLikeScript();
        var start = script.Events.Single(e => e.ID == 14005813);
        // DS3 IF Event Flag (3[00]): group, state, flag type, flag.
        start.Instructions.Insert(0, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14000445));
        start.Instructions.Insert(1, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14005805));
        start.Instructions.Insert(2, RunEvents.Make(3, 0, (sbyte)1, (byte)1, (byte)0, 14000446));
        start.Instructions.Insert(3, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14000447));
        start.Instructions.Insert(4, RunEvents.Make(3, 0, (sbyte)0, (byte)0, (byte)0, 14000448));
        var bell = new EMEVD.Event(14005440, EMEVD.Event.RestBehaviorType.Default);
        foreach (var flag in new[] { 14000445, 14000446, 14000448, 14005805 })
            bell.Instructions.Add(RunEvents.Make(2003, 2, flag, (byte)1));
        script.Events.Add(bell);
        var ds3 = FriedeLike();
        var f = BossArenas.Find(ds3, script, Ds3Id)[0];
        Expect(f.Gates.SequenceEqual([14000445u]),
            "only the flag waited for on the main group, to be on, that an outside event turns on and that isn't the fight's own: " + string.Join(" ", f.Gates));
        Expect(BossArenas.Find(ds3, FriedeLikeScript(), Ds3Id)[0].Gates.Count == 0, "a fight that waits for nothing from outside has no gates");

        var common = SyntheticCommon();
        var arena = new BossArenas.Arena(Ds3Id, ErId, "Test map", "King", 45000800, 45005805, 0, [], 45009970) { Index = 2, Ds3Gates = f.Gates };
        BossArenas.AddWarps(common, [arena], x => x + 1);
        var ins = EMEVD.Read(common.Write()).Events.Single(e => e.ID == BossArenas.EventId(2)).Instructions;
        int gate = ins.FindIndex(i => i.Bank == 2003 && i.ID == 66 && BitConverter.ToUInt32(i.ArgData, 4) == 14000446 && i.ArgData[8] == 1);
        int warp = ins.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        Expect(gate >= 0 && gate < warp, $"the gate is turned on (as the scripts number it) before the warp: {gate} < {warp}");
        BossFogGates();
    }

    private static void BossFogGates()
    {
        // Midir's shape (m51 15105505): an outside event holds the fight's fog wall shut until the dragon's flag is on.
        var script = new EMEVD { Format = EMEVD.Game.DarkSouls3 };
        var hold = new EMEVD.Event(14005505, EMEVD.Event.RestBehaviorType.Restart);
        hold.Instructions.Add(RunEvents.Make(2005, 3, 14001850, (byte)1));
        hold.Instructions.Add(RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14000200));
        hold.Instructions.Add(RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14000201));
        hold.Instructions.Add(RunEvents.Make(2005, 3, 14001850, (byte)0));
        var other = new EMEVD.Event(14005506, EMEVD.Event.RestBehaviorType.Restart);
        other.Instructions.Add(RunEvents.Make(2005, 3, 14001851, (byte)1));
        other.Instructions.Add(RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 14000202));
        var dragon = new EMEVD.Event(14005232, EMEVD.Event.RestBehaviorType.Restart);
        foreach (var flag in new[] { 14000200, 14000202 })
            dragon.Instructions.Add(RunEvents.Make(2003, 62, flag, (byte)1));
        script.Events.AddRange([hold, other, dragon]);
        var gates = BossArenas.FogGates(script, Ds3Id, 14001850, [14005850u], 14000850);
        Expect(gates.SequenceEqual([14000200u]),
            "only a flag another event turns on, waited for after the fight's own fog wall is shut: " + string.Join(" ", gates));
        Expect(BossArenas.FogGates(script, Ds3Id, 14001850, [14005505u], 14000850).Count == 0, "the fight's own events are not gates");
    }
}
