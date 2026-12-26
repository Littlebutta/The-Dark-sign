using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of co-op wave survival's map-placed waves (<see cref="WaveRosters"/>).</summary>
public static partial class MapPortChecks
{
    public static IEnumerable<(string Name, Action Test)> WaveRosterChecks()
    {
        yield return ("co-op waves: wave sizes grow 3, 4, 5, 7... to 16, slot thresholds only grow, boss slots every 5th wave", WaveRosterNumbers);
        yield return ("co-op waves: the roster copies the map's ordinary enemies (weakest first) and its bosses into the boss's room, one group, a ready circle at the bonfire", WaveRosterPlace);
        yield return ("wave survival: one strength for the whole run, by steps on rows of the first area's level", WaveRunStrength);
        yield return ("co-op waves: roster copies stand on copies of their rows with disableInitializeDead on (a wave's reload brings them back alive), IDs from the row alone, written, checked, reverted", WaveRosterRevive);
        yield return ("co-op waves: the flow event breaks until every player stands in the ready circle, begins with a synced flag and an area reload, ends when every slot on is dead", WaveRosterFlow);
        yield return ("co-op waves: a boss with stages brings its partners, off until its scripts want them, and the wave waits for the end of its fight", WaveRosterKits);
        yield return ("co-op waves: difficulty SpEffects (damage taken from and dealt to players, lasting) added to SpEffectParam, ours replaced, the game's refused", WaveRosterDifficulty);
        yield return ("co-op waves: the wave warp turns this arena's run on and the count to 0, other warps turn every run off, the list carries the flags", WaveRosterWarps);
        yield return ("co-op waves in Elden Ring boss rooms: a wave point at the boss, a roster of the map's own enemies, the boss beaten for the load and noted, small rooms left out", WaveRosterErRooms);
    }

    private static void WaveRosterErRooms()
    {
        var map = MapId.Parse("m10_00_00_00");
        MSBE Room(float bossZ)
        {
            var msb = SyntheticHost();
            foreach (var m in new[] { "c2130", "c4310", "c3000" })
                msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = m, SibPath = "" });
            msb.Models.Assets.Add(new MSBE.Model.Asset { Name = "AEG099_001", SibPath = "" });
            msb.Models.Assets.Add(new MSBE.Model.Asset { Name = "AEG099_060", SibPath = "" });
            msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c2130_0000", ModelName = "c2130", EntityID = 10000800, NPCParamID = 21300000, Position = new Vector3(0, 0, bossZ) });
            msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c4310_0000", ModelName = "c4310", EntityID = 10000200, NPCParamID = 43100000, Position = new Vector3(50, 0, 50) });
            msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c3000_0000", ModelName = "c3000", NPCParamID = 30000000, Position = new Vector3(60, 0, 50) });
            msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c3000_0001", ModelName = "c3000", NPCParamID = 30000001, TalkID = 1000, Position = new Vector3(61, 0, 50) });
            msb.Parts.Assets.Add(new MSBE.Part.Asset { Name = "AEG099_001_9000", ModelName = "AEG099_001", EntityID = 10001800, Position = new Vector3(0, 1, 0) });
            msb.Parts.Assets.Add(new MSBE.Part.Asset { Name = "AEG099_060_9000", ModelName = "AEG099_060", EntityID = 10001950, Position = new Vector3(5, 0, bossZ + 5) });
            return msb;
        }
        var npc = new ErBossArenas.ErNpc(id => id / 10_000_000f, _ => 6);
        var fights = new[] { new ErBossArenas.Fight(10000800, 10000800, 10001800, 902130000) };
        var big = Room(-30);
        var notes = new List<string>();
        // A DS3 kind and two DS3 bosses to mix in: one from a small arena (fits), one from a huge one (Midir-like: doesn't).
        var ds3Kind = new MSBE.Part.Enemy { Name = "c1100_0000", ModelName = "c1100", NPCParamID = 11000000, ThinkParamID = 1, BackupEventAnimID = 700 };
        var pool = new WaveRosters.MixPool([ds3Kind], [
            new WaveRosters.PoolBoss(new MSBE.Part.Enemy { Name = "c5000_0000", ModelName = "c5000", NPCParamID = 50000000 }, 20f, "Vordt", true),
            new WaveRosters.PoolBoss(new MSBE.Part.Enemy { Name = "c6200_0000", ModelName = "c6200", NPCParamID = 62000000 }, 60f, "Midir", true),
            new WaveRosters.PoolBoss(new MSBE.Part.Enemy { Name = "c2120_0000", ModelName = "c2120", NPCParamID = 21200000 }, 25f, "Godrick", false)]);
        List<ErBossArenas.Arena> PlaceAll()
        {
            var placed = ErBossArenas.Place(big, map, fights, _ => "Margit", notes, npc);
            return ErBossArenas.PlaceRosters(big, map, placed, npc, pool, notes);
        }
        PlaceAll();
        var arenas = PlaceAll();
        big = MSBE.Read(big.Write());
        var a = arenas.Single();
        Expect(a.WavePoint == 10009940 && a.Roster is not null && a.Radius > WaveRosters.MinErRadius && a.Boss == 10000800, $"a wave point and roster in a large room: {a} / {string.Join("; ", notes)}");
        Expect(big.Parts.Players.Count(p => p.EntityID == 10009940) == 1 && big.Parts.Enemies.Count(e => e.EntityID is >= 10009800 and <= 10009859) == WaveRosters.Regular + WaveRosters.Bosses,
            "one wave point and one roster after a rerun");
        var ordinary = big.Parts.Enemies.Where(e => e.EntityID is >= 10009800 and < 10009800 + WaveRosters.Regular).OrderBy(e => e.EntityID).ToList();
        var bossSlots = big.Parts.Enemies.Where(e => e.EntityID is >= 10009800 + WaveRosters.Regular and <= 10009859).OrderBy(e => e.EntityID).Select(e => e.ModelName).ToList();
        Expect(ordinary.All(e => e.ModelName is "c4310" or "c3000" or "c1100" && e.TalkID <= 0) && ordinary.Any(e => e.ModelName == "c1100") && ordinary[0].ModelName == "c1100",
            $"ordinary slots mix the map's enemies (not the talking one) with DS3's, weakest first: {string.Join(" ", ordinary.Select(e => e.ModelName))}");
        Expect(ordinary.All(e => e.BackupEventAnimID == -1), "a kind that waits in a pose on its own map doesn't in a wave");
        Expect(bossSlots.SequenceEqual(["c2130", "c5000", "c2120"]), $"boss slots: the room's own, then a DS3 and an Elden Ring boss that fit (not Midir's size): {string.Join(" ", bossSlots)}");
        Expect(new[] { "c1100", "c5000", "c2120" }.All(m => big.Models.Enemies.Any(x => x.Name == m)), "models of other maps' kinds are listed in the layout");
        Expect(WaveRosters.FittingBosses(pool.Bosses, 70, "c2130", "Big room", 2).Count == 2 && WaveRosters.FittingBosses(pool.Bosses, 10, "c2130", "x", 2).Count == 0,
            "a huge room may take any boss, a small one none from elsewhere");
        Expect(a.Roster!.ReadyAt == new Vector3(5, 0, -25), $"the ready circle is at the room's grace ({a.Roster.ReadyAt})");

        // A room's own boss whose fight has scripts (Malenia) comes with them and with her likenesses, in her room and from the pool in another's.
        var (hall, hallScript) = MaleniaLike();
        var kit = ErKits(hall, hallScript)[0];
        var malenia = WaveRosters.BossKind.Of(hall.Parts.Enemies[0], kit, id => hall.Parts.Enemies.FirstOrDefault(e => e.EntityID == (uint)id), notes);
        foreach (var hers in new[] { true, false })
        {
            var room = Room(-30);
            var placed = ErBossArenas.Place(room, map, fights, _ => "Room", notes, npc).Select(x => hers ? x with { Kind = malenia } : x).ToList();
            var with = ErBossArenas.PlaceRosters(room, map, placed, npc, new WaveRosters.MixPool([], hers ? [] : [new WaveRosters.PoolBoss(malenia, 20f, "Malenia", false)]), notes).Single().Roster!;
            Expect(with.Kits.Count > 0 && with.Kits.All(c => c.Kit == kit && room.Parts.Enemies.Single(e => e.EntityID == c.Boss).ModelName == "c2120"
                   && c.Companions.Count == 2 && c.Companions.All(p => room.Parts.Enemies.Single(e => e.EntityID == p).ModelName == "c2121")), $"a copy with her scripts and her likenesses {(hers ? "in her room" : "elsewhere")}: {string.Join(", ", with.Kits.Select(c => $"{c.Boss} with {string.Join(" ", c.Companions)}"))}");
        }

        var small = Room(-8);
        var smallArenas = ErBossArenas.PlaceRosters(small, map, ErBossArenas.Place(small, map, fights, _ => "Small", notes, npc), npc, pool, notes);
        Expect(smallArenas.Single().WavePoint == 0 && smallArenas[0].Roster is null && notes.Any(n => n.Contains("no wave survival here")), "a small room gets no waves");

        var common = SyntheticCommon();
        var numbered = new List<ErBossArenas.Arena> { a with { Index = 0, WaveIndex = 2 }, a with { Index = 1, WaveIndex = 3, Name = "Other" }, smallArenas[0] with { Index = 2 } };
        ErBossArenas.AddRing(numbered);
        Expect(numbered[0].NextWave == 3 && numbered[1].NextWave == 2 && numbered[2].NextWave == -1, "two rooms with rosters move to each other; a room without waves isn't in the ring");
        numbered = [numbered[0] with { Index = 4 }];
        ErBossArenas.AddWarps(common, numbered);
        ErBossArenas.AddWarps(common, numbered);
        common = EMEVD.Read(common.Write());
        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        Expect(common.Events.Count(e => WaveRosters.IsErWaveEvent(e.ID)) == 3, "warp, arrive and flow events, replaced on a rerun");
        var flowIns = common.Events.Single(e => e.ID == WaveRosters.ErFlowEventId(2)).Instructions;
        int move = flowIns.FindIndex(i => i is { Bank: 2003, ID: 69 } && BitConverter.ToUInt32(i.ArgData, 4) == WaveRosters.ErRequestFlag(3));
        Expect(move > 0 && flowIns[move - 1] is { Bank: 2003, ID: 66 } && BitConverter.ToUInt32(flowIns[move - 1].ArgData, 4) == WaveRosters.ContinueRun
               && flowIns.Take(move).Any(i => i is { Bank: 3, ID: 12 } && BitConverter.ToUInt32(i.ArgData, 4) == WaveRosters.ArenaWaves && BitConverter.ToUInt32(i.ArgData, 12) == WaveRosters.MoveEvery),
            "after 5 waves here every player's game asks for the next room (network flag), keeping the count");
        Expect(flowIns.Count(i => i is { Bank: 2004, ID: 8 } && BitConverter.ToUInt32(i.ArgData, 0) == a.Roster!.Group) == WaveRosters.SoftSteps.Length + WaveRosters.HardSteps.Length + WaveStrength.Bits + 1
               && flowIns.Any(i => i is { Bank: 2004, ID: 8 } && BitConverter.ToUInt32(i.ArgData, 0) == a.Roster!.Group && BitConverter.ToInt32(i.ArgData, 4) == WaveHunt.Effect),
            "each toughness step and each step of the run's strength is given to the roster group");
        // Normal runs when none of the difficulty flags is on: 3[01] with Logical Operation Type All OFF (1). With 0
        // (All ON) the Normal block was skipped, no slot came on, and the empty "all dead" group ended each wave at once.
        int normal = flowIns.FindIndex(i => i is { Bank: 3, ID: 1 } && U(i, 4) == WaveRosters.EasyFlag && U(i, 8) == WaveRosters.NightmareFlag);
        Expect(normal > 0 && flowIns[normal].ArgData[1] == RunEvents.AllOff && flowIns[normal + 1] is { Bank: 1000, ID: 1 }
               && flowIns.Skip(normal + 2).Take(flowIns[normal + 1].ArgData[0]).Any(i => i is { Bank: 4, ID: 0 }),
            "the Normal block runs while every difficulty flag is off (All OFF) and holds the slots' death checks");
        Expect(EventLint.ConditionsLostToWaits(common).Count == 0, $"no wait between the slots' death checks and the wave's end ({string.Join("; ", EventLint.ConditionsLostToWaits(common))})");
        var lostDemo = new EMEVD.Event(1);
        lostDemo.Instructions.AddRange([RunEvents.Make(4, 0, (sbyte)5, 100u, (byte)1, (sbyte)0, 1f), RunEvents.Make(1001, 0, 1f), RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)5)]);
        var keptDemo = new EMEVD.Event(2);
        keptDemo.Instructions.AddRange([RunEvents.Make(1001, 0, 1f), RunEvents.Make(4, 0, (sbyte)5, 100u, (byte)1, (sbyte)0, 1f), EventPort.NoOp(), RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)5)]);
        Expect(EventLint.ConditionsLostToWaits(lostDemo).Count() == 1 && !EventLint.ConditionsLostToWaits(keptDemo).Any(),
            "the lint names a group used after a wait, not one gathered after it (a no-op line doesn't wait)");
        var ctor = common.Events.Single(e => e.ID == 0).Instructions;
        Expect(new[] { WaveRosters.ErWarpEventId(2), WaveRosters.ErArriveEventId(2), WaveRosters.ErFlowEventId(2) }
               .All(id => ctor.Count(i => i.Bank == 2000 && i.ID == 0 && U(i, 4) == id) == 1), "each started once");
        var warp = common.Events.Single(e => e.ID == WaveRosters.ErWarpEventId(2)).Instructions;
        int Flag(List<EMEVD.Instruction> ins, uint flag, byte state) => ins.FindIndex(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == flag && i.ArgData[8] == state);
        int load = warp.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        int skip = warp.FindIndex(i => i.Bank == 1003 && i.ID == 1 && U(i, 4) == 10000800);
        Expect(U(warp[0], 4) == WaveRosters.ErRequestFlag(2) && skip > 0 && Flag(warp, WaveRosters.ErWasBeatenFlag(2), 1) == skip + 1
               && Flag(warp, 10000800, 1) > skip + 1 && Flag(warp, WaveRosters.ErActiveFlag(2), 1) < load && Flag(warp, WaveRosters.ErPendingFlag(2), 1) < load,
            "the warp notes an earlier win, beats the boss for the load, turns the run on");
        Expect(load == warp.Count - 2 && U(warp[load], 4) == 10009940 && RunEvents.StepsAfterWarp(common).Count == 0, "warps to the boss's spot, nothing after");
        var arrive = common.Events.Single(e => e.ID == WaveRosters.ErArriveEventId(2)).Instructions;
        Expect(arrive.Any(i => i.Bank == 2004 && i.ID == 5 && U(i, 0) == 10000800 && i.ArgData[4] == 0) && Flag(arrive, WaveRosters.ErPendingFlag(2), 0) > 0,
            "arrival switches the boss off and clears pending");
        var fight = common.Events.Single(e => e.ID == ErBossArenas.EventId(4)).Instructions;
        Expect(fight.Any(i => i.Bank == 2003 && i.ID == 22 && U(i, 0) == WaveRosters.ErActiveFlag(0) && i.ArgData[8] == 0)
               && fight.Any(i => i.Bank == 2003 && i.ID == 22 && U(i, 0) == WaveRosters.FirstActiveFlag && i.ArgData[8] == 0), "the boss rush warp turns every wave run off");
        Expect(!WaveRosters.IsErWaveEvent(WaveRosters.FlowEventId(48)) && !WaveRosters.IsErWaveEvent(BossArenas.ArriveEventId(0)) && !MapStates.IsOurs(WaveRosters.ErFlowEventId(49))
               && WaveRosters.ErWasBeatenFlag(49) < RunEvents.FlagBlock + 5000 && WaveRosters.ErActiveFlag(49) < WaveRosters.ErRequestFlag(0),
            "event and flag ranges clear of the others");
        var mapScript = new EMEVD();
        WaveRosters.KeepOffAtLoad(mapScript, 10_000_000, [a.Roster!.Group]);
        WaveRosters.KeepOffAtLoad(mapScript, 10_000_000, [a.Roster!.Group]);
        var ctorLines = mapScript.Events.Single(e => e.ID == 0).Instructions;
        Expect(ctorLines.Count == 1 && ctorLines[0] is { Bank: 2004, ID: 5 } && BitConverter.ToUInt32(ctorLines[0].ArgData, 0) == a.Roster.Group && ctorLines[0].ArgData[4] == 0,
            "the map's constructor switches the roster off at load, once after a rerun");
        var line = ErBossArenas.WaveListLines(numbered).Last().Split('\t');
        Expect(line.Length == 16 && line[0] == "ER" && line[1] == "m10_00_00_00" && line[5] == "10000800" && line[6] == WaveRosters.ErRequestFlag(2).ToString()
               && line[9] == WaveRosters.ErActiveFlag(2).ToString() && line[15] == WaveRosters.ErWasBeatenFlag(2).ToString(), $"wave list line: {string.Join('|', line)}");
    }

    private static void WaveRosterNumbers()
    {
        Expect(WaveRosters.WaveSize(1) == 1 && WaveRosters.WaveSize(2) == 2 && WaveRosters.WaveSize(4) == 3 && WaveRosters.WaveSize(8) == 7 && WaveRosters.WaveSize(14) == WaveRosters.Regular,
            $"wave sizes ramp gently: {string.Join(",", Enumerable.Range(1, 14).Select(w => WaveRosters.WaveSize(w)))}");
        for (int w = 2; w < 30; w++)
            Expect(WaveRosters.WaveSize(w) - WaveRosters.WaveSize(w - 1) is >= 0 and <= 2, $"wave {w} adds at most two enemies");
        Expect(WaveRosters.Threshold(0) == 1 && WaveRosters.Threshold(1) == 2 && WaveRosters.Threshold(2) == 4 && WaveRosters.Threshold(5) == 7,
            $"thresholds {string.Join(",", Enumerable.Range(0, WaveRosters.Regular).Select(k => WaveRosters.Threshold(k)))}");
        for (int k = 1; k < WaveRosters.Regular; k++)
            Expect(WaveRosters.Threshold(k) >= WaveRosters.Threshold(k - 1), "thresholds never fall (group 1 gathers them)");
        Expect(WaveRosters.BossWaves(0).First() == 5 && WaveRosters.BossWaves(1).First() == 10 && WaveRosters.BossWaves(2).Last() == 60, "boss waves");
        Expect(WaveRosters.KindOf(0, 8) == 0 && WaveRosters.KindOf(15, 8) == 7 && WaveRosters.KindOf(15, 1) == 0, "kinds: weakest first");
        Expect(WaveRosters.FirstActiveFlag == 1039294000 && WaveRosters.WaveValue == 1039294100 && DarkSign.Core.Preflight.JortPobLayout(WaveRosters.Fighting) == "saved"
               && DarkSign.Core.Preflight.JortPobLayout(WaveRosters.LastActiveFlag) == "saved" && DarkSign.Core.Preflight.JortPobLayout(WaveRosters.ReadyRequest) == "saved",
            "flags in the saved range 4000-4999");
        Expect(!BossArenas.IsArenaEvent(WaveRosters.FlowEventId(0)) && !PeopleShowAll.IsShowEvent(WaveRosters.FlowEventId(48)) && WaveRosters.IsFlowEvent(WaveRosters.FlowEventId(48)),
            "flow event IDs (3200+) are their own");
        Expect(WaveRosters.FirstLocal > MapRoomBackdrops.LastLocal && WaveRosters.FirstReadyLocal + WaveRosters.MaxPerMap <= BossArenas.FirstWavePointNumber,
            "entity numbers clear of room backdrops and the arena points");
    }

    // A slot map with a boss and three ordinary enemies (two of one kind), and their DS3 originals.
    private static (MSBE Msb, MSB3 Ds3, WaveRosters.Sources Src, MSBE.Part.Enemy Boss) RosterMap()
    {
        var msb = SyntheticHost();
        var ds3 = SyntheticDs3();
        foreach (var model in new[] { "c5160", "c1100", "c1200", EnemyPort.InvisibleModel })
        {
            msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = model, SibPath = "" });
            ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = model });
        }
        var boss = new MSBE.Part.Enemy { Name = "c5160_0000", ModelName = "c5160", EntityID = (uint)(ErId.EntityBase + 800), NPCParamID = 516000, Position = new Vector3(0, 10, 0) };
        boss.EntityGroupIDs[0] = (uint)(ErId.EntityBase + 5800);
        msb.Parts.Enemies.Add(boss);
        var names = new Dictionary<string, string>();
        var hp = new Dictionary<int, float> { [516000] = 9000, [110000] = 200, [120000] = 900, [130000] = 100, [140000] = 60939 };
        void Add(string ds3Name, string erName, string model, int npc, int talk = 0)
        {
            ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = ds3Name, ModelName = model, NPCParamID = npc, TalkID = talk });
            var p = new MSBE.Part.Enemy { Name = erName, ModelName = model, NPCParamID = npc, TalkID = talk, Position = new Vector3(50, 0, 50) };
            p.EntityGroupIDs[0] = (uint)(ErId.EntityBase + 5100);
            msb.Parts.Enemies.Add(p);
            names[ds3Name] = erName;
        }
        ds3.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c5160_0000", ModelName = "c5160", NPCParamID = 516000, EntityID = Ds3Id.Ds3EntityBase + 800 });
        names["c5160_0000"] = "c5160_0000";
        Add("c1100_0000", "c1100_0000", "c1100", 110000);
        Add("c1100_0001", "c1100_0001", "c1100", 110000);
        Add("c1200_0000", "c1200_0000", "c1200", 120000);
        Add("c1100_0005", "c1100_0005", "c1100", 130000, talk: 400000);       // a person: left out
        Add("c0100_0000", "c1000_0000", EnemyPort.InvisibleModel, 140000);    // a logic character on the invisible dummy: left out
        var src = new WaveRosters.Sources(names, id => hp.GetValueOrDefault(id), _ => 6);
        return (msb, ds3, src, boss);
    }

    private static void WaveRunStrength()
    {
        // One strength for the whole run: whoever has an area's level gets the first area's, a boss without one keeps his own and is told its steps.
        WaveRosters.Revive.Clear();
        const int Irithyll = Enemies.ChrEffects.SpEffectBase + 7080;
        var (msb, ds3, src, boss) = RosterMap();
        var kinds = WaveRosters.Kinds(msb, ds3, src, new HashSet<int> { Ds3Id.Ds3EntityBase + 800 });
        int number = 0;
        var notes = new List<string>();
        var levels = new Dictionary<int, int> { [110000] = Irithyll, [120000] = WaveStrength.Base };
        var r = WaveRosters.Place(msb, ErId, boss, boss.Position, new Vector3(0, 10, 20), 30, [kinds[0], kinds[0], kinds[1]], [boss], [], new HashSet<uint>(), ref number, notes, null, id => levels.TryGetValue(id, out int l) ? l : null)!;
        (int Row, int Level) Stands(uint entity) => WaveRosters.Revive.Copies[msb.Parts.Enemies.Single(e => e.EntityID == entity).NPCParamID];
        Expect(Stands(r.Regular[0]) == (110000, WaveStrength.Base) && Stands(r.Regular[^1]) == (120000, 0) && r.Bosses.All(b => Stands(b) == (516000, 0))
               && r.Own.Count == r.Bosses.Count && r.Bosses.All(b => r.Own[b] == 3), $"the run's strength: {notes[^1]}");
        WaveRosters.Revive.Clear();
        Expect(new[] { 0, 7000, 7010, Irithyll, 7130, 7200, 20007100, 19360 }.Select(WaveStrength.StepsOf).SequenceEqual([0, 0, 0, 3, 6, 7, 7, 0]), "an area's level in steps, both games'");
        var strong = WaveStrength.Lines(r.Group, new Dictionary<uint, int> { [r.Bosses[0]] = 5 }).ToList();
        Expect(strong.Count == 8 && Enumerable.Range(0, 3).All(b => strong[2 * b] is { Bank: 1003, ID: 1 } s && s.ArgData[0] == 1 && s.ArgData[1] == 0 && BitConverter.ToUInt32(s.ArgData, 4) == WaveStrength.Flag(b)
                   && strong[2 * b + 1] is { Bank: 2004, ID: 8 } on && BitConverter.ToUInt32(on.ArgData, 0) == r.Group && BitConverter.ToInt32(on.ArgData, 4) == WaveStrength.Up(b))
               && strong.Skip(6).Select(i => (BitConverter.ToUInt32(i.ArgData, 0), BitConverter.ToInt32(i.ArgData, 4))).SequenceEqual([(r.Bosses[0], WaveStrength.Down(0)), (r.Bosses[0], WaveStrength.Down(2))]),
            "the flow event puts each step on the group while its flag is on, and takes a boss's own steps off him");
        Expect(WaveStrength.Flag(0) == WaveRosters.NightmareFlag + 1 && WaveStrength.Flag(WaveStrength.Bits) <= WaveRosters.ArenaWaves, "the strength's flags: after the difficulty's, before the arena's waves");
    }

    private static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

    private static void WaveRosterPlace()
    {
        var (msb, ds3, src, boss) = RosterMap();
        var kinds = WaveRosters.Kinds(msb, ds3, src, new HashSet<int> { Ds3Id.Ds3EntityBase + 800 });
        Expect(kinds.Count == 2 && kinds[0].NPCParamID == 110000 && kinds[1].NPCParamID == 120000, $"two kinds, weakest first (no person, no invisible dummy): {string.Join(", ", kinds.Select(k => k.NPCParamID))}");
        var seen = WaveRosters.Kinds(msb, ds3, src with { Unseen = m => m == "c1200" }, new HashSet<int> { Ds3Id.Ds3EntityBase + 800 });
        Expect(seen.Count == 1 && seen[0].NPCParamID == 110000, "a helper DS3 never draws is no kind for a wave");
        var erKinds = WaveRosters.ErKinds(msb, new HashSet<uint>(), src.HpOf, _ => 6);
        Expect(erKinds.Count > 0 && erKinds.All(k => WaveRosters.Drawn(k.ModelName)), $"an Elden Ring room's kinds leave the invisible dummy out: {string.Join(", ", erKinds.Select(k => k.ModelName))}");
        float Hp(string field) => WaveRosters.HpOf(PeopleParam("NPC_PARAM_ST", [(field, PARAMDEF.DefType.s32, 1)], (110000, [(field, 217)])), 110000);
        Expect(Hp("Hp") == 217 && Hp("hp") == 217 && Hp("stamina") == 0, "health by either game's spelling of the field: DS3's is Hp");
        float Kind(int hp, float wide) => WaveRosters.KindHealth(PeopleParam("NPC_PARAM_ST", [("Hp", PARAMDEF.DefType.s32, 1), ("hitRadius", PARAMDEF.DefType.f32, 0.4f)], (110000, [("Hp", hp), ("hitRadius", wide)])), 110000);
        Expect(Kind(878, 2.8f) == 878 && Kind(2440, 2.8f) == 0 && Kind(640, 4.9f) == 0, "Sulyvahn's Beast comes with a wave; the High Wall's wyvern and whoever is as wide as a tree don't");
        // Two games mixed: four of each, weakest first, one from each stretch of the pool, not the same in every map.
        var pool = Enumerable.Range(0, 40).Select(i => new MSBE.Part.Enemy { ModelName = $"c7{i:000}", NPCParamID = 1000 + i }).ToList();
        var ownKinds = Enumerable.Range(0, 6).Select(i => new MSBE.Part.Enemy { ModelName = $"c4{i:000}", NPCParamID = 2000 + i }).ToList();
        List<int> Mixed(string map) => WaveRosters.Mix(ownKinds, pool, id => id % 1000 + 1, map).Select(k => k.NPCParamID).ToList();
        var mixes = new[] { "m10_00_00_00", "m11_00_00_00", "m12_01_00_00", "m14_00_00_00" }.Select(Mixed).ToList();
        Expect(mixes.All(m => m.Count == 8 && m.Count(id => id < 2000) == 4 && m.Where(id => id < 2000).Select(id => (id - 1000) / 10).SequenceEqual([0, 1, 2, 3])
                   && m.Select(id => id % 1000).SequenceEqual(m.Select(id => id % 1000).Order())) && mixes.Select(m => string.Join(",", m.Where(id => id < 2000))).Distinct().Count() == 4
               && Mixed("m10_00_00_00").SequenceEqual(mixes[0]), $"each map its own kinds of the other game: {string.Join(" / ", mixes.Select(m => string.Join(",", m)))}");
        var dummySlot = new MSBE.Part.Enemy { Name = "c1000_9812", ModelName = EnemyPort.InvisibleModel, NPCParamID = 1810003100, EntityID = (uint)(ErId.EntityBase + 9812) };
        Expect(WaveRosters.Undrawn([dummySlot, msb.Parts.Enemies[0]], ErId.EntityBase).Count == 1, "map-validate finds a roster slot on the invisible dummy");
        var taken = new HashSet<uint>(msb.Parts.GetEntries().Select(p => p.EntityID).Where(e => e > 0));
        int number = 0;
        var notes = new List<string>();
        var bonfire = new Vector3(3, 10, 4);
        var r = WaveRosters.Place(msb, ErId, boss, boss.Position, new Vector3(0, 10, 20), 30, kinds, [boss], [bonfire, new Vector3(500, 0, 0)], taken, ref number, notes);
        Expect(r is not null && number == 1, $"placed: {string.Join("; ", notes)}");
        Expect(r!.Regular.Count == WaveRosters.Regular && r.Bosses.Count == WaveRosters.Bosses, "16 ordinary and 3 boss slots");
        var copies = msb.Parts.Enemies.Where(e => r.Regular.Contains(e.EntityID) || r.Bosses.Contains(e.EntityID)).ToList();
        Expect(copies.Count == 19 && copies.All(c => c.EntityGroupIDs[0] == r.Group && c.EntityGroupIDs.Skip(1).All(g => g == 0)),
            "every copy in the roster's group only (not the source's 5100 or the boss's 5800)");
        Expect(EntityGroups.IsGroup(r.Group) && EntityGroups.IsGroup(r.Group - r.Group % 10_000 + WaveRosters.LastGroupLocal)
               && !copies.Any(c => EntityGroups.IsGroup(c.EntityID)) && !EntityGroups.IsGroup(r.ReadyArea),
            $"Elden Ring takes {r.Group} for a group, and no copy's own number");
        Expect(copies.Select(c => c.Name).Distinct().Count() == 19 && copies.All(c => c.TalkID <= 0), "unique names, no talk");
        var first = copies.Single(c => c.EntityID == r.Regular[0]);
        var last = copies.Single(c => c.EntityID == r.Regular[^1]);
        int R(int row) => WaveRosters.Revive.LowBase + row;
        Expect(first.NPCParamID == R(110000) && last.NPCParamID == R(120000), "the first slots hold the weakest kind (on its revive copy of the row)");
        Expect(copies.Where(c => r.Bosses.Contains(c.EntityID)).All(c => c.NPCParamID == R(516000) && c.ModelName == "c5160"), "boss slots copy the boss");
        float ring = WaveRosters.Ring(30);
        Expect(copies.Where(c => r.Regular.Contains(c.EntityID)).All(c => MathF.Abs(new Vector2(c.Position.X, c.Position.Z).Length() - ring) < 0.05f),
            $"ordinary slots on the {ring} m ring around the boss's spot");
        var region = msb.Regions.Others.SingleOrDefault(o => o.EntityID == r.ReadyArea);
        Expect(region is not null && region.Shape is MSB.Shape.Cylinder { Radius: WaveRosters.ReadyRadius } && Vector3.Distance(r.ReadyAt, bonfire) < 0.01f,
            "the ready circle at the nearby bonfire, not the far one");
        msb = MSBE.Read(msb.Write());
        Expect(msb.Parts.Enemies.Count(e => e.EntityID == r.Group || r.Regular.Contains(e.EntityID)) == 16, "the layout writes and reads back");

        // Places a boss can jump to, spread round its spot on the arena's floor, found again by whoever stands there.
        var spots = ArenaSpots.In(msb, boss.Position);
        var places = msb.Regions.Others.Where(o => spots.Take(ArenaSpots.Places).Contains(o.EntityID)).ToList();
        Expect(spots.Count == ArenaSpots.Count && spots.Distinct().Count() == spots.Count && spots.All(taken.Contains) && !spots.Any(id => EntityGroups.IsGroup(id))
               && ArenaSpots.In(msb, boss.Position + new Vector3(40, 0, 0)).Count == 0, $"{spots.Count} places and sides of the arena, for its boss only");
        Expect(places.Count == ArenaSpots.Places && places.All(p => Flat(p.Position - boss.Position) is > 1 and var d && d <= ring + 0.01f)
               && places.Max(p => Flat(p.Position - boss.Position)) > ring * 0.9f && places.All(a => places.All(b => a == b || Flat(a.Position - b.Position) >= WaveRosters.MinApart)),
            "places inside the ring, apart from each other");
        // The side a point is on: exactly the ones whose cylinder holds it, one for a point well inside a quarter.
        bool Holds(int side, Vector3 at) => msb.Regions.Others.Single(o => o.EntityID == spots[ArenaSpots.Places + side]) is { Shape: MSB.Shape.Cylinder c } o && Flat(at - o.Position) <= c.Radius;
        Expect(Enumerable.Range(0, ArenaSpots.Sides).All(side => Enumerable.Range(0, ArenaSpots.Sides).Where(s => Holds(s, boss.Position + ring * 0.9f
            * new Vector3(MathF.Sin((side + 0.5f) * MathF.PI / 2), 0, MathF.Cos((side + 0.5f) * MathF.PI / 2)))).SequenceEqual([side])), "a player far out on one side is on that side only");

        // No ordinary kind: no roster. No bonfire: the circle stands on the arrival side.
        int n2 = 1;
        Expect(WaveRosters.Place(msb, ErId, boss, boss.Position, Vector3.Zero, 30, [], [boss], [], taken, ref n2, notes) is null && n2 == 1, "no kinds, no roster");
        var r2 = WaveRosters.Place(msb, ErId, boss, boss.Position, new Vector3(0, 10, 20), 10, kinds, [], [], taken, ref n2, notes);
        Expect(r2 is not null && r2.Bosses.Count == 0 && r2.ReadyAt.Z > 4 && r2.ReadyAt.Z < 9 && r2.Regular.Intersect(r.Regular).Count() == 0,
            $"a second arena: fresh numbers, no bosses, circle toward the arrival ({r2?.ReadyAt})");

        // The map's floor: a 6 m wide walkway through the spot (a ledge 5 m up past z 8, a drop everywhere else). Every
        // copy stands on the walkway, half a metre up, none on the ledge or over the drop (Vordt's ring left 6 of 19
        // over a drop, and they fell at every wave, in game 2026-12-22).
        var (fm, _, _, fboss) = RosterMap();
        var fspot = fboss.Position;
        float? Walkway(Vector3 p) => MathF.Abs(p.X - fspot.X) >= 3 ? null : p.Z - fspot.Z > 8 ? fspot.Y + 5 : fspot.Y + 0.2f;
        var ftaken = new HashSet<uint>(fm.Parts.GetEntries().Select(p => p.EntityID).Where(e => e > 0));
        int n3 = 0;
        var fnotes = new List<string>();
        var r3 = WaveRosters.Place(fm, ErId, fboss, fspot, new Vector3(0, 10, 20), 30, kinds, [fboss], [], ftaken, ref n3, fnotes, Walkway);
        var fcopies = fm.Parts.Enemies.Where(c => r3 is not null && (r3.Regular.Contains(c.EntityID) || r3.Bosses.Contains(c.EntityID))).ToList();
        Expect(fcopies.Count == 19 && fcopies.All(c => MathF.Abs(c.Position.X - fspot.X) < 3 && MathF.Abs(c.Position.Y - (fspot.Y + 0.7f)) < 0.01f),
            $"on a walkway every copy stands on its floor: {string.Join(" ", fcopies.Select(c => $"({c.Position.X:0.#},{c.Position.Y:0.#},{c.Position.Z:0.#})"))}");
        Expect(ArenaSpots.In(fm, fspot).Take(ArenaSpots.Places).Select(id => fm.Regions.Others.Single(o => o.EntityID == id).Position).All(p => MathF.Abs(p.X - fspot.X) < 3 && MathF.Abs(p.Y - fspot.Y - 0.6f) < 0.11f),
            "and so does every place to jump to");
        Expect(fnotes.Any(n => n.Contains("moved in to the map's floor") && !n.Contains("boss's spot")), $"the note says so: {fnotes.LastOrDefault()}");
        Expect(fcopies.All(a => fcopies.All(b => a == b || Vector2.Distance(new(a.Position.X, a.Position.Z), new(b.Position.X, b.Position.Z)) >= WaveRosters.MinApart - 0.01f)),
            "no two copies on the same spot");
        Expect(WaveRosters.Stand(fspot, 0, 10, null) is { } plain && MathF.Abs(plain.Z - fspot.Z - 10) < 0.01f && MathF.Abs(plain.Y - fspot.Y - 0.5f) < 0.01f,
            "without a floor the ring stands as it is");
        Expect(WaveRosters.Stand(fspot, MathF.PI / 2, 10, _ => null) is null, "nowhere to stand: null (the copy goes to the boss's spot)");
        Expect(notes.Where(n => n.Contains("ordinary slots")).All(n => n.Contains("floor not checked")), "without a floor the note says it wasn't checked");

        // Floor on one side only (x >= spot): copies whose ring point is over the drop go round to the floored side
        // (the wider search), all on floor and apart; none piled on the boss's spot.
        var (hm, _, _, hboss) = RosterMap();
        var hspot = hboss.Position;
        float? Half(Vector3 p) => p.X >= hspot.X ? hspot.Y : null;
        var htaken = new HashSet<uint>(hm.Parts.GetEntries().Select(p => p.EntityID).Where(e => e > 0));
        int n4 = 0;
        var hnotes = new List<string>();
        var r4 = WaveRosters.Place(hm, ErId, hboss, hspot, new Vector3(0, 10, 20), 30, kinds, [hboss], [], htaken, ref n4, hnotes, Half);
        var hcopies = hm.Parts.Enemies.Where(c => r4 is not null && (r4.Regular.Contains(c.EntityID) || r4.Bosses.Contains(c.EntityID))).ToList();
        Expect(hcopies.Count == 19 && hcopies.All(c => c.Position.X >= hspot.X - 0.01f)
               && hcopies.All(a => hcopies.All(b => a == b || Vector2.Distance(new(a.Position.X, a.Position.Z), new(b.Position.X, b.Position.Z)) >= WaveRosters.MinApart - 0.01f)),
            $"floor on one side: every copy on that side, apart: {string.Join(" ", hcopies.Select(c => $"({c.Position.X - hspot.X:0.#},{c.Position.Z - hspot.Z:0.#})"))}; {hnotes.LastOrDefault()}");

        // A floor read with nothing under the boss can't see this room's floor (Elden Ring rooms on asset floors read
        // without their assets, 12-22 build: all 19 copies on the boss's spot): placed on the ring, unchecked.
        var (um, _, _, uboss) = RosterMap();
        var utaken = new HashSet<uint>(um.Parts.GetEntries().Select(p => p.EntityID).Where(e => e > 0));
        int n5 = 0;
        var unotes = new List<string>();
        var r5 = WaveRosters.Place(um, ErId, uboss, uboss.Position, new Vector3(0, 10, 20), 30, kinds, [uboss], [], utaken, ref n5, unotes,
            p => Vector3.Distance(p, uboss.Position) > 100 ? uboss.Position.Y : null);
        var ucopies = um.Parts.Enemies.Where(c => r5 is not null && r5.Regular.Contains(c.EntityID)).ToList();
        Expect(ucopies.Count == WaveRosters.Regular && ucopies.All(c => MathF.Abs(Vector2.Distance(new(c.Position.X, c.Position.Z), new(uboss.Position.X, uboss.Position.Z)) - WaveRosters.Ring(30)) < 0.05f)
               && unotes.LastOrDefault()?.Contains("none under the boss") == true,
            $"no floor under the boss in the read: the ring as it is, and the note says why ({unotes.LastOrDefault()})");

        // Nowhere to stand at all (but under the boss): next to the boss, spread out, never two on one point.
        var (sm, _, _, sboss) = RosterMap();
        var staken = new HashSet<uint>(sm.Parts.GetEntries().Select(p => p.EntityID).Where(e => e > 0));
        int n6 = 0;
        var snotes = new List<string>();
        var r6 = WaveRosters.Place(sm, ErId, sboss, sboss.Position, new Vector3(0, 10, 20), 30, kinds, [sboss], [], staken, ref n6, snotes,
            p => Vector2.Distance(new(p.X, p.Z), new(sboss.Position.X, sboss.Position.Z)) < 1 ? sboss.Position.Y : null);
        var scopies = sm.Parts.Enemies.Where(c => r6 is not null && (r6.Regular.Contains(c.EntityID) || r6.Bosses.Contains(c.EntityID))).ToList();
        Expect(scopies.Count == 19 && scopies.All(a => scopies.All(b => a == b || Vector2.Distance(new(a.Position.X, a.Position.Z), new(b.Position.X, b.Position.Z)) >= WaveRosters.MinApart * 0.6f))
               && snotes.LastOrDefault()?.Contains("19 next to the boss's spot") == true,
            $"nowhere else to stand: spread next to the boss ({snotes.LastOrDefault()})");
    }

    private static void WaveRosterRevive()
    {
        var R = WaveRosters.Revive.LowBase;
        Expect(WaveRosters.Revive.IdFor(70050000) == R + 70050000 && WaveRosters.Revive.IdFor(523380016) == WaveRosters.Revive.HighBase + 23380016
               && WaveRosters.Revive.IdFor(199_999_999) == 1_999_999_999 && WaveRosters.Revive.IdFor(599_999_999) == 2_099_999_999,
            "DS3's and Elden Ring's enemy rows and Elden Ring's humans get copies by their own ID");
        Expect(WaveRosters.Revive.IdFor(QuietStandIns.PersonRowBase + 21800) == WaveRosters.Revive.PeopleBase + 21800
               && WaveRosters.Revive.IdFor(QuietStandIns.PersonRowBase + WaveRosters.Revive.PeopleRows - 1) is <= int.MaxValue and > 0
               && WaveRosters.Revive.IdFor(QuietStandIns.PersonRowBase + QuietStandIns.PersonStep + 21800) is null,
            "a DS3 hostile person's copy (wf1's 1500021800) gets one too, inside int range; a second-step person copy doesn't");
        Expect(WaveRosters.Revive.IdFor(0) is null && WaveRosters.Revive.IdFor(-1) is null && WaveRosters.Revive.IdFor(QuietStandIns.RowBase + 5) is null
               && WaveRosters.Revive.IdFor(300_000_000) is null && WaveRosters.Revive.IdFor(R + 5) is null,
            "no copy of no row, of another copy, or of a row outside the ranges");
        Expect(R > QuietStandIns.PersonRowBase + 2 * QuietStandIns.PersonStep && R + 200_000_000 <= WaveRosters.Revive.HighBase
               && WaveRosters.Revive.HighBase + 100_000_000 <= WaveRosters.Revive.PeopleBase && (long)WaveRosters.Revive.PeopleBase + WaveRosters.Revive.PeopleRows <= int.MaxValue,
            "above the stand-ins' and people's copies, the three ranges apart");

        // The mod's NpcParam: two kinds; the copies go in with the bit on, the kinds' own rows unchanged.
        var def = new PARAMDEF { ParamType = "NPC_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u32, "threatLv"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, WaveRosters.Revive.Field) { BitSize = 1 });
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, "pad") { BitSize = 7 });
        PARAM Npc(params int[] ids)
        {
            var param = new PARAM { ParamType = def.ParamType, Rows = [] };
            param.ApplyParamdef(def);
            foreach (var id in ids)
            {
                var row = new PARAM.Row(id, $"row {id}", def);
                row["threatLv"].Value = (uint)(id % 7);
                param.Rows.Add(row);
            }
            return param;
        }
        long Bit(PARAM p, int id) => Convert.ToInt64(p[id]![WaveRosters.Revive.Field].Value);
        WaveRosters.Revive.Clear();
        Expect(WaveRosters.Revive.For(110000) == R + 110000 && WaveRosters.Revive.For(110000) == R + 110000 && WaveRosters.Revive.For(523380016) == WaveRosters.Revive.HighBase + 23380016,
            "the same copy every time");
        Expect(WaveRosters.Revive.For(QuietStandIns.RowBase + 5) == QuietStandIns.RowBase + 5 && WaveRosters.Revive.KeptRows.Single() == QuietStandIns.RowBase + 5,
            "a row with no copy is kept, and listed");
        Expect(WaveRosters.Revive.For(R + 110000) == R + 110000 && WaveRosters.Revive.KeptRows.Count == 1, "a copy stays itself (not listed as kept)");
        var mod = Npc(110000, 523380016, QuietStandIns.RowBase + 5);
        var line = WaveRosters.Revive.Write(mod);
        Expect(mod[R + 110000] is { } a && Bit(mod, R + 110000) == 1 && Convert.ToInt64(a["threatLv"].Value) == 110000 % 7 && a.Name == WaveRosters.Revive.NamePrefix + "row 110000"
               && Bit(mod, WaveRosters.Revive.HighBase + 23380016) == 1, line);
        Expect(Bit(mod, 110000) == 0 && Bit(mod, 523380016) == 0, "the kinds' own rows keep the bit off (the map's own enemies stay dead until a grace)");
        Expect(line.Contains("2 NpcParam copies") && line.Contains("1 kinds keep their own rows"), line);
        int rows = mod.Rows.Count;
        Expect(WaveRosters.Revive.Write(mod).Contains("2 written again") && mod.Rows.Count == rows, "a rerun writes them again, no second row");
        Expect(mod.Rows.Select(r => r.ID).SequenceEqual(mod.Rows.Select(r => r.ID).Order()), "rows stay in ID order");

        // A copy's ID held by a row of someone else's, or a kind's row missing: nothing written, the layout put back.
        var held = Npc(110000, 523380016, R + 110000);
        var heldBefore = held.Rows.Count;
        string? error = null;
        try { WaveRosters.Revive.Write(held); }
        catch (InvalidDataException ex) { error = ex.Message; }
        Expect(error?.Contains($"{R + 110000}") == true && held.Rows.Count == heldBefore && Bit(held, R + 110000) == 0, $"a held copy ID throws and writes nothing ({error})");
        error = null;
        try { WaveRosters.Revive.Write(Npc(110000)); }
        catch (InvalidDataException ex) { error = ex.Message; }
        Expect(error?.Contains("523380016") == true, $"a missing kind row throws ({error})");
        var msb = new MSBE();
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c1100_9800", NPCParamID = R + 110000 });
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c1100_0000", NPCParamID = 110000 });
        Expect(WaveRosters.Revive.Revert(msb) == 1 && msb.Parts.Enemies.All(e => e.NPCParamID == 110000), "reverted onto the kind's row");

        // A kind from an area of another strength: a copy of its own for the map, with the arena's level.
        WaveRosters.Revive.Clear();
        const int First = 7000, Altus = 7080;
        int inOne = WaveRosters.Revive.For(110000, Altus, 45_000_000), next = WaveRosters.Revive.For(110001, Altus, 45_000_000), elsewhere = WaveRosters.Revive.For(110000, Altus, 1_043_370_000);
        Expect(inOne == WaveRosters.Revive.LevelBase + 4_500_000 && next == inOne + 1 && elsewhere == WaveRosters.Revive.LevelBase + 104_337_000
               && WaveRosters.Revive.For(110000, Altus, 45_010_000) != inOne && WaveRosters.Revive.For(110000, Altus, 45_000_000) == inOne && WaveRosters.Revive.For(inOne) == inOne
               && WaveRosters.Revive.For(QuietStandIns.RowBase + 5, Altus, 45_000_000) == QuietStandIns.RowBase + 5
               && WaveRosters.Revive.LevelBase + 214_700L * WaveRosters.Revive.LevelsPerMap < QuietStandIns.RowBase, $"levels: numbers by map ({inOne}, {next}, {elsewhere})");
        string[] kinds = ["physics", "magic", "fire", "thunder", "dark"];
        var effects = PeopleParam("SP_EFFECT_PARAM_ST",
            [("effectEndurance", PARAMDEF.DefType.f32, -1f), ("maxHpRate", PARAMDEF.DefType.f32, 1f), ("haveSoulRate", PARAMDEF.DefType.f32, 1f),
                .. kinds.SelectMany(k => new (string, PARAMDEF.DefType, object)[] { (k + "AttackPowerRate", PARAMDEF.DefType.f32, 1f), (k + "DiffenceRate", PARAMDEF.DefType.f32, 1f) })],
            (First, []), (Altus, [("maxHpRate", 2.688), .. kinds.SelectMany(k => new (string, object)[] { (k + "AttackPowerRate", 2), (k + "DiffenceRate", 1.1) })]));
        var leveled = PeopleParam("NPC_PARAM_ST",
            [("getSoul", PARAMDEF.DefType.u32, 0u), ("GameClearSpEffectID", PARAMDEF.DefType.s32, 0), (WaveRosters.Revive.Field, PARAMDEF.DefType.u8, (byte)0),
                .. Enumerable.Range(0, 32).Select(k => ($"spEffectID{k}", PARAMDEF.DefType.s32, (object)0))],
            (110000, [("spEffectID3", First)]), (110001, [("spEffectID5", First)]), (500000, [("spEffectID3", Altus)]));
        line = WaveRosters.Revive.Write(leveled, effects);
        int Level(int id, int at) => Convert.ToInt32(leveled[id]![$"spEffectID{at}"].Value);
        Expect(Level(inOne, 3) == Altus && Level(next, 5) == Altus && Level(elsewhere, 3) == Altus && Level(110000, 3) == First && Bit(leveled, inOne) == 1 && line.Contains("4 of 4 given the first area's strength"), line);

        // map-validate: a roster enemy on a row that keeps it dead, or on a missing row, is found; others aren't looked at.
        var keeps = new Dictionary<int, bool> { [110000] = true, [R + 110000] = false };
        var enemies = new[]
        {
            new MSBE.Part.Enemy { Name = "c1100_9800", EntityID = (uint)(ErId.EntityBase + 9800), NPCParamID = R + 110000 },
            new MSBE.Part.Enemy { Name = "c1100_9801", EntityID = (uint)(ErId.EntityBase + 9801), NPCParamID = 110000 },
            new MSBE.Part.Enemy { Name = "c1100_9802", EntityID = (uint)(ErId.EntityBase + 9802), NPCParamID = 777 },
            new MSBE.Part.Enemy { Name = "c1100_0000", EntityID = (uint)(ErId.EntityBase + 100), NPCParamID = 110000 },
        };
        var (missing, stayDead) = WaveRosters.Revive.Check(enemies, ErId.EntityBase, id => keeps.TryGetValue(id, out var k) ? k : null);
        Expect(missing.SequenceEqual(["c1100_9802 (777)"]) && stayDead.SequenceEqual(["c1100_9801 (110000)"]), $"check: {string.Join(", ", missing)} / {string.Join(", ", stayDead)}");
        WaveRosters.Revive.Clear();
    }

    private static WaveRosters.Roster SampleRoster() =>
        new(Enumerable.Range(0, WaveRosters.Regular).Select(k => (uint)(ErId.EntityBase + WaveRosters.FirstLocal + k)).ToList(),
            [(uint)(ErId.EntityBase + 9816), (uint)(ErId.EntityBase + 9817)], (uint)(ErId.EntityBase + WaveRosters.FirstGroupLocal), (uint)(ErId.EntityBase + 9880), new Vector3(1, 2, 3), ["c1100/110000"]);

    private static void WaveRosterFlow()
    {
        var r = SampleRoster();
        var e = EMEVD.Read(new EMEVD(EMEVD.Game.Sekiro) { Events = { WaveRosters.FlowEvent(4, ErId, r) } }.Write()).Events.Single();
        var ins = e.Instructions;
        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        Expect(e.ID == WaveRosters.FlowEventId(4) && ins[0] is { Bank: 1003, ID: 0 } && U(ins[0], 4) == WaveRosters.ActiveFlag(4) && ins[0].ArgData[0] == 1,
            "waits for this arena's run (never ends, so later runs and moves back still find it)");
        int skip = ins.FindIndex(i => i.Bank == 1003 && i.ID == 1 && U(i, 4) == WaveRosters.Fighting);
        Expect(skip > 0, "the break is skipped while fighting");
        int brkEnd = skip + ins[skip].ArgData[0];
        Expect(ins[brkEnd] is { Bank: 1000, ID: 4 } && ins[brkEnd].ArgData[0] == 1, "the break ends by starting over (it counted its own lines)");
        var brk = ins.Skip(skip + 1).Take(ins[skip].ArgData[0]).ToList();
        Expect(brk.Any(i => i.Bank == 3 && i.ID == 7 && U(i, 4) == r.ReadyArea), "waits for every player in the ready circle");
        int net = brk.FindIndex(i => i.Bank == 2003 && i.ID == 69 && U(i, 4) == WaveRosters.StartWave && i.ArgData[8] == 1);
        int inc = brk.FindIndex(i => i.Bank == 2003 && i.ID == 31 && U(i, 0) == WaveRosters.WaveValue);
        int reload = brk.FindIndex(i => i.Bank == 2003 && i.ID == 70);
        Expect(net >= 0 && inc > net && reload > inc && brk.Any(i => i.Bank == 2004 && i.ID == 47), "synced begin, count up, recovery, area reload");
        Expect(brk.Any(i => i.Bank == 2004 && i.ID == 5 && U(i, 0) == r.Group && i.ArgData[4] == 0), "every roster character off in the break");

        // Each slot, once per difficulty: SKIP if its group fails, on + co-op scaling (+ the difficulty's SpEffect) +
        // IF dead, SKIP 1, off.
        foreach (var slot in r.Regular.Concat(r.Bosses))
        {
            var ons = Enumerable.Range(0, ins.Count).Where(n => ins[n] is { Bank: 2004, ID: 5 } && U(ins[n], 0) == slot && ins[n].ArgData[4] == 1).ToList();
            Expect(ons.Count == 4, $"slot {slot}: one block per difficulty ({ons.Count})");
            foreach (var on in ons)
            {
                bool effect = ins[on + 2] is { Bank: 2004, ID: 8 };
                int dead = on + (effect ? 3 : 2);
                Expect(ins[on - 1] is { Bank: 1000, ID: 1 } && ins[on - 1].ArgData[0] == dead - on + 2 && ins[on + 1] is { Bank: 2009, ID: 4 } && U(ins[on + 1], 0) == slot
                       && ins[dead] is { Bank: 4, ID: 0 } && U(ins[dead], 4) == slot && ins[dead + 1] is { Bank: 1000, ID: 3 }
                       && ins[dead + 2] is { Bank: 2004, ID: 5 } && U(ins[dead + 2], 0) == slot && ins[dead + 2].ArgData[4] == 0,
                    $"slot {slot} lines at {on}");
            }
            var effects = ons.Where(on => ins[on + 2] is { Bank: 2004, ID: 8 }).Select(on => BitConverter.ToInt32(ins[on + 2].ArgData, 4)).ToList();
            Expect(effects.Order().SequenceEqual(new[] { WaveRosters.DifficultyEffect(WaveRosters.Difficulty.Easy), WaveRosters.DifficultyEffect(WaveRosters.Difficulty.Hard),
                    WaveRosters.DifficultyEffect(WaveRosters.Difficulty.Nightmare) }.Order()), "Easy, Hard and Nightmare wear their SpEffect, Normal none");
        }
        var thresholds = ins.Where(i => i.Bank == 3 && i.ID == 12 && (sbyte)i.ArgData[0] == 1).Select(i => U(i, 12)).ToList();
        var expected = WaveRosters.Difficulties.SelectMany(d => Enumerable.Range(0, WaveRosters.Regular).Select(k => (uint)WaveRosters.Threshold(k, d))).ToList();
        Expect(thresholds.SequenceEqual(expected), "one threshold per ordinary slot and difficulty, in group 1, Easy to Nightmare");
        Expect(ins.Count(i => i.Bank == 3 && i.ID == 12 && (sbyte)i.ArgData[0] == -2) == WaveRosters.Difficulties.Sum(d => WaveRosters.BossWaves(0, d).Count() + 1),
            "boss slot 0: its waves and past 60, per difficulty");
        // Blocks: each difficulty's block is skipped unless its flag is on (Normal: unless all three are off).
        foreach (var d in new[] { WaveRosters.Difficulty.Easy, WaveRosters.Difficulty.Hard, WaveRosters.Difficulty.Nightmare })
        {
            int at = ins.FindIndex(i => i is { Bank: 1003, ID: 1 } && U(i, 4) == WaveRosters.DifficultyFlag(d) && i.ArgData[1] == 0 && i.ArgData[0] > 50);
            Expect(at > skip && ins[at + ins[at].ArgData[0] + 1] is { Bank: 1003 or 1000 or 3 or 1001 }, $"{d}'s block is skipped as a whole unless its flag is on");
        }
        int normal = ins.FindIndex(i => i is { Bank: 3, ID: 1 } && U(i, 4) == WaveRosters.EasyFlag && U(i, 8) == WaveRosters.NightmareFlag);
        Expect(normal > 0 && ins[normal + 1] is { Bank: 1000, ID: 1 } && (sbyte)ins[normal + 1].ArgData[2] == 6, "Normal's block runs when no difficulty flag is on");
        // The host shares its difficulty in the break; clients skip it.
        int client = brk.FindIndex(i => i is { Bank: 1003, ID: 5 } && i.ArgData[1] == 1);
        Expect(client >= 0 && brk.Skip(client + 1).Take(brk[client].ArgData[0]).Count(i => i is { Bank: 2003, ID: 69 }) == 2 * (3 + WaveStrength.Bits),
            "the host passes its three difficulty flags and the run's strength to everyone");
        int fightOff = ins.FindLastIndex(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == WaveRosters.Fighting && i.ArgData[8] == 0);
        Expect(fightOff > ins.FindLastIndex(i => i.Bank == 0 && i.ID == 0) && ins[^1] is { Bank: 1000, ID: 4 }, "the wave ends after every slot on is dead, then starts over");
        Expect(ins.Any(i => i.Bank == 1 && i.ID == 0 && BitConverter.ToSingle(i.ArgData, 4) == WaveRosters.FightLimitSeconds), "a time limit for a stuck enemy");
        Expect(ins.Count(i => i.Bank == 3 && i.ID == 0 && U(i, 4) == WaveRosters.ActiveFlag(4) && i.ArgData[1] == 0) == 2
               && ins.Any(i => i.Bank == 1003 && i.ID == 2 && U(i, 4) == WaveRosters.ActiveFlag(4) && i.ArgData[0] == 1 && i.ArgData[1] == 0 && ins.IndexOf(i) > skip),
            "a run ended mid-break or mid-fight sends the event back to its wait (the test menu turns the run flag off)");
    }

    private static void WaveRosterKits()
    {
        var (kit, _, _) = Templates(SyntheticCommon()); // PontiffLike: the boss 4000850 and his clone 4000851
        var (msb, _, _, boss) = RosterMap();
        var kinds = msb.Parts.Enemies.Where(e => e.ModelName is "c1100" or "c1200").Take(2).ToList();
        var clone = new MSBE.Part.Enemy { Name = "c5160_0001", ModelName = "c5160", EntityID = (uint)(ErId.EntityBase + 851), NPCParamID = 516001 };
        var notes = new List<string>();
        var whole = WaveRosters.BossKind.Of(boss, kit, id => id == 4000850 ? boss : id == 4000851 ? clone : null, notes);
        Expect(whole.Kit == kit && whole.Part == boss && whole.Partners!.SequenceEqual([clone]) && notes.Count == 0, "the fight's boss and partner from the layout");
        var plain = WaveRosters.BossKind.Of(boss, kit, id => id == 4000850 ? boss : null, notes);
        Expect(plain.Kit is null && plain.Part == boss && notes.Single().Contains("4000851"), "a partner missing from the layout: the boss alone, and the log says who");

        var taken = new HashSet<uint>(msb.Parts.GetEntries().Select(p => p.EntityID).Where(e => e > 0));
        int number = 0;
        var r = WaveRosters.Place(msb, ErId, boss, boss.Position, new Vector3(0, 10, 20), 30, kinds, [whole], [], taken, ref number, notes)!;
        Expect(r.Kits.Select(k => k.Slot).SequenceEqual([0, 1, 2]) && r.Kits.All(k => k.Boss == r.Bosses[k.Slot] && k.Companions.Count == 1), "every boss slot's copy has a partner of its own");
        var partners = msb.Parts.Enemies.Where(e => r.Kits.Any(k => k.Companions.Contains(e.EntityID))).ToList();
        Expect(partners.Count == 3 && partners.All(p => p.EntityID % 10_000 is >= WaveRosters.FirstPartnerLocal and <= WaveRosters.LastPartnerLocal && p.EntityGroupIDs[0] == r.Group
                                                       && p.NPCParamID == WaveRosters.Revive.LowBase + 516001), "partners: numbers of their own, the roster's group, a row a reload brings back");
        Expect(partners.All(p => r.Kits.Any(k => k.Companions[0] == p.EntityID && Vector3.Distance(p.Position, msb.Parts.Enemies.Single(e => e.EntityID == k.Boss).Position) < 8f)), "beside their boss");
        var (missing, _) = WaveRosters.Revive.Check(msb.Parts.Enemies, ErId.EntityBase, _ => null);
        Expect(missing.Count == 22, $"map-validate looks at the partners' rows too ({missing.Count})");
        Expect(WaveRosters.FirstPartnerLocal > WaveRosters.LastLocal && WaveRosters.LastPartnerLocal < WaveRosters.FirstReadyLocal, "partners' numbers clear of the slots' and the ready circles'");

        // No numbers left for a partner: the slot's copy comes without the fight's scripts.
        for (int local = WaveRosters.FirstPartnerLocal; local <= WaveRosters.LastPartnerLocal; local++)
            taken.Add((uint)(ErId.EntityBase + local));
        notes.Clear();
        var full = WaveRosters.Place(msb, ErId, boss, boss.Position, new Vector3(0, 10, 20), 30, kinds, [whole], [], taken, ref number, notes)!;
        Expect(full.Bosses.Count == 3 && full.Kits.Count == 0 && notes.Any(n => n.Contains("no entity numbers")), "no room for partners: the bosses alone, and the log says so");

        // Not started by any map script: the wave goes by each boss's own death, partners off all the same.
        List<EMEVD.Instruction> Flow() => EMEVD.Read(new EMEVD(EMEVD.Game.Sekiro) { Events = { WaveRosters.FlowEvent(4, ErId, r) } }.Write()).Events.Single().Instructions;
        var before = Flow();
        Expect(before[0] is { Bank: 1003, ID: 0 } && before.Count(i => i is { Bank: 4, ID: 0 } && U(i, 4) == r.Bosses[0]) == 4
               && r.Kits.All(k => before.Any(i => i is { Bank: 2004, ID: 5 } && U(i, 0) == k.Companions[0] && i.ArgData[4] == 0)), "without its scripts a boss is a boss of one stage");

        // Started for the first slot only.
        var script = new EMEVD(EMEVD.Game.Sekiro) { StringData = System.Text.Encoding.Unicode.GetBytes("common_func.emevd\0"), LinkedFileOffsets = [0] };
        BossKits.StartIn(script, [(WaveRosters.ActiveFlag(4), [r.Kits[0]])]);
        var ins = Flow();
        Expect(ins[0] is { Bank: 2003, ID: 22 } && U(ins[0], 0) == BossKits.Out(0) && U(ins[0], 4) >= BossKits.SlotFlag(2, BossKits.SlotFlags - 1) && ins[0].ArgData[8] == 0
               && ins[1] is { Bank: 2003, ID: 22 } && U(ins[1], 0) == BossKits.FirstEvent && ins[2] is { Bank: 1003, ID: 0 }, "the kits' flags go off at every load and wave, before the run's wait");
        int fight = ins.FindIndex(i => i.Bank == 2003 && i.ID == 70);
        int off = ins.FindIndex(i => i is { Bank: 2004, ID: 5 } && U(i, 0) == r.Kits[0].Companions[0]);
        var ons = Enumerable.Range(0, ins.Count).Where(n => ins[n] is { Bank: 2004, ID: 5 } && U(ins[n], 0) == r.Bosses[0] && ins[n].ArgData[4] == 1).ToList();
        Expect(off > fight && ons.Count == 4 && ons.All(on => on > off), "after the reload the partner goes off before its boss comes out");
        foreach (var on in ons)
        {
            int sent = on + (ins[on + 2] is { Bank: 2004, ID: 8 } ? 3 : 2);
            Expect(ins[on - 1] is { Bank: 1000, ID: 1 } && ins[on - 1].ArgData[0] == sent - on + 3 && ins[sent] is { Bank: 2003, ID: 66 } && U(ins[sent], 4) == BossKits.Out(0) && ins[sent].ArgData[8] == 1
                   && ins[sent + 1] is { Bank: 3, ID: 0 } && (sbyte)ins[sent + 1].ArgData[0] == 5 && U(ins[sent + 1], 4) == BossKits.Done(0)
                   && ins[sent + 2] is { Bank: 1000, ID: 3 } && ins[sent + 3] is { Bank: 2004, ID: 5 } && ins[sent + 3].ArgData[4] == 0,
                $"the boss out, its scripts told, the wave's end waits for theirs (line {on})");
        }
        Expect(!ins.Any(i => i is { Bank: 4, ID: 0 } && U(i, 4) == r.Bosses[0]) && ins.Count(i => i is { Bank: 4, ID: 0 } && U(i, 4) == r.Bosses[1]) == 4,
            "its own death no longer ends the wave (the Storm King's isn't the Nameless King's); a slot without scripts still goes by it");
        var limits = ins.Where(i => i is { Bank: 1, ID: 0 }).Select(i => ((sbyte)i.ArgData[0], BitConverter.ToSingle(i.ArgData, 4))).ToList();
        Expect(limits.SequenceEqual([((sbyte)7, WaveRosters.FightLimitSeconds), ((sbyte)-7, WaveRosters.KitFightLimitSeconds)])
               && ins.Any(i => i is { Bank: 3, ID: 0 } && (sbyte)i.ArgData[0] == 7 && i.ArgData[1] == 0 && U(i, 4) == BossKits.Out(0)), "a fight with stages gets longer before the wave gives up on it");
        BossKits.Clear();
        WaveRosters.Revive.Clear();
    }

    private static void WaveRosterWarps()
    {
        var common = SyntheticCommon();
        var arena = new BossArenas.Arena(Ds3Id, ErId, "Test map", "Sister Friede", 45000800, 45005805, 45000801, [45005811], 45009970)
            { Index = 2, WavePointEntity = 45009940, Radius = 30, Members = [45000801u], Roster = SampleRoster() };
        var solo = arena with { Name = "Vordt", Index = 3, WavePointEntity = 45009941, Roster = null };
        BossArenas.AddWarps(common, [arena, solo]);
        BossArenas.AddWarps(common, [arena, solo]);
        common = EMEVD.Read(common.Write());
        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        Expect(common.Events.Count(e => WaveRosters.IsFlowEvent(e.ID)) == 1 && common.Events.Any(e => e.ID == WaveRosters.FlowEventId(2)), "one flow event, replaced on a rerun");
        var ctor = common.Events.Single(e => e.ID == 0);
        Expect(ctor.Instructions.Count(i => i.Bank == 2000 && i.ID == 0 && U(i, 4) == WaveRosters.FlowEventId(2)) == 1, "started once from the constructor");
        var wave = common.Events.Single(e => e.ID == BossArenas.EventId(BossArenas.WaveOffset + 2)).Instructions;
        int warp = wave.FindIndex(i => i.Bank == 2003 && i.ID == 14);
        int on = wave.FindIndex(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == WaveRosters.ActiveFlag(2) && i.ArgData[8] == 1);
        int clear = wave.FindIndex(i => i.Bank == 2003 && i.ID == 32 && U(i, 0) == WaveRosters.WaveValue);
        Expect(on > 0 && clear > 0 && on < warp && clear < warp, "the wave warp turns the run on and the count to 0 before the load");
        var soloWave = common.Events.Single(e => e.ID == BossArenas.EventId(BossArenas.WaveOffset + 3)).Instructions;
        Expect(!soloWave.Any(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) >= WaveRosters.FirstActiveFlag && U(i, 4) <= WaveRosters.LastActiveFlag),
            "an arena without a roster keeps the solo waves");
        var fight = common.Events.Single(e => e.ID == BossArenas.EventId(2)).Instructions;
        Expect(fight.Any(i => i.Bank == 2003 && i.ID == 22 && U(i, 0) == WaveRosters.FirstActiveFlag && U(i, 4) == WaveRosters.LastActiveFlag && i.ArgData[8] == 0),
            "the arena's normal fight warp turns every co-op run off");
        var lines = BossArenas.ListLines([arena, solo]).ToList();
        var cols = lines[1].Split('\t');
        Expect(cols.Length == 15 && cols[9] == WaveRosters.ActiveFlag(2).ToString() && cols[10] == WaveRosters.WaveValue.ToString() && cols[11] == "8"
               && cols[12] == WaveRosters.Fighting.ToString() && cols[13] == WaveRosters.ReadyRequest.ToString() && cols[14] == "1 2 3",
            $"list columns 10-15: {lines[1]}");
        Expect(lines[2].Split('\t') is { Length: 15 } s && s[9] == "0", $"no roster: zeros ({lines[2]})");
    }

    private static void WaveRosterDifficulty()
    {
        var def = new PARAMDEF { ParamType = "SP_EFFECT_PARAM_ST", DataVersion = 1, FormatVersion = 203, Unicode = true, Fields = [] };
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.f32, "effectEndurance"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.f32, "haveSoulRate") { Default = 1f });
        foreach (var rate in new[] { "maxHpRate", "slashDamageCutRate", "physicsAttackRate" })
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.f32, rate)); // 0 on a new row, as the real definitions' fields are
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u16, "stateInfo"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.f32, "sightSearchAdd"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, "eye_angX"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, "eye_angY"));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, "replanningOnFire"));
        foreach (var t in new[] { "effectTargetSelf", "effectTargetFriend", "effectTargetEnemy", "effectTargetPlayer", "effectTargetAI", "effectTargetLive", "effectTargetGhost" })
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, t));
        foreach (var kind in new[] { "Physics", "Magic", "Fire", "Thunder", "Dark" })
            foreach (var side in new[] { "def", "atk" })
                def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.f32, $"{side}PlayerDmgCorrectRate_{kind}") { Default = 1f });
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        foreach (int id in new[] { 1, 2, 3 })
        {
            var own = new PARAM.Row(id, "the game's", def);
            foreach (var rate in new[] { "maxHpRate", "slashDamageCutRate", "physicsAttackRate" })
                own[rate].Value = id == 3 ? 0.5f : 1f;
            param.Rows.Add(own);
        }
        WaveRosters.AddDifficultyEffects(param);
        var line = WaveRosters.AddDifficultyEffects(param);
        param.Rows.RemoveAll(r => r.ID <= 3);
        Expect(ParamDefaults.Blank(param).Count == 0 && param.Rows.All(r => Convert.ToSingle(r["slashDamageCutRate"].Value) == 1),
            $"whoever wears a wave's effect takes and deals damage: a new row starts from the values most of the game's have ({line})");
        Expect(ParamStore.Misplaced(param, out int twice) == 0 && twice == 0, "the added rows are in the order the game searches them in");
        param.Rows.Add(new PARAM.Row(9, "blank", def));
        Expect(ParamDefaults.Blank(param).SequenceEqual([9]), "a blank effect is found before the parameters are saved");
        param.Rows.Add(new PARAM.Row(9, "twice", def));
        Expect(ParamStore.Misplaced(param, out twice) == 1 && twice == 1, "a row out of order and an ID that stands twice are found before the parameters are saved");
        param.Rows.RemoveAll(r => r.ID == 9);
        int hard = WaveRosters.DifficultyEffect(WaveRosters.Difficulty.Hard);
        var (t1, d1) = WaveRosters.Toughness(1);
        Expect(param.Rows.Count == 10 + 2 * WaveStrength.Bits && t1 > 1.5f && d1 < 0.5f && WaveRosters.Toughness(12) == (1f, 1f) && WaveRosters.Toughness(40).Dealt > 1.4f,
            $"toughness steps: soft early, the game's own at 10-14, hard late ({line})");
        // The step rows multiply to each wave's total.
        foreach (var w in new[] { 1, 5, 8, 12, 16, 25, 40 })
        {
            float taken = 1, dealt = 1;
            foreach (var (i, step) in WaveRosters.SoftSteps.Select((x, i) => (i, x)).Where(x => w <= x.x.Wave))
            {
                taken *= Convert.ToSingle(param[WaveRosters.ToughnessEffect(i)]!["defPlayerDmgCorrectRate_Magic"].Value);
                dealt *= Convert.ToSingle(param[WaveRosters.ToughnessEffect(i)]!["atkPlayerDmgCorrectRate_Magic"].Value);
            }
            foreach (var (i, step) in WaveRosters.HardSteps.Select((x, i) => (i, x)).Where(x => w >= x.x.Wave))
            {
                taken *= Convert.ToSingle(param[WaveRosters.ToughnessEffect(WaveRosters.SoftSteps.Length + i)]!["defPlayerDmgCorrectRate_Magic"].Value);
                dealt *= Convert.ToSingle(param[WaveRosters.ToughnessEffect(WaveRosters.SoftSteps.Length + i)]!["atkPlayerDmgCorrectRate_Magic"].Value);
            }
            var want = WaveRosters.Toughness(w);
            Expect(MathF.Abs(taken - want.Taken) < 0.01f && MathF.Abs(dealt - want.Dealt) < 0.01f, $"wave {w}: steps on multiply to {want} ({taken}, {dealt})");
        }
        // The strength's rows multiply to the way from the first area to the last, and each step down undoes its step up.
        float Of(int id, string field) => Convert.ToSingle(param[id]![field].Value);
        float All(string field) => Enumerable.Range(0, WaveStrength.Bits).Aggregate(1f, (p, b) => p * Of(WaveStrength.Up(b), field));
        Expect(MathF.Abs(1 / All("defPlayerDmgCorrectRate_Fire") - 7.422f / 1.141f) < 0.1f && MathF.Abs(All("atkPlayerDmgCorrectRate_Dark") - 3.796f / 1.097f) < 0.05f && All("haveSoulRate") is > 40 and < 50
               && Enumerable.Range(0, WaveStrength.Bits).All(b => new[] { "defPlayerDmgCorrectRate_Physics", "atkPlayerDmgCorrectRate_Magic", "haveSoulRate" }
                   .All(f => MathF.Abs(Of(WaveStrength.Up(b), f) * Of(WaveStrength.Down(b), f) - 1) < 0.001f)) && Of(hard, "haveSoulRate") == 1, $"strength steps: {line}");
        Expect(param.Rows.All(p => p.ID == WaveHunt.Effect == (Of(p.ID, "stateInfo") == 267 && Of(p.ID, "sightSearchAdd") > 0 && Of(p.ID, "eye_angX") == 180 && Of(p.ID, "eye_angY") == 180 && Of(p.ID, "replanningOnFire") == 1))
               && Of(WaveHunt.Effect, "defPlayerDmgCorrectRate_Fire") == 1 && Of(WaveHunt.Effect, "effectEndurance") == -1, $"one row, for the whole wave, that sees the room and is no stronger for it: {line}");
        Expect(param[hard] is { } h && Convert.ToSingle(h["defPlayerDmgCorrectRate_Fire"].Value) == 0.7f
               && Convert.ToSingle(h["atkPlayerDmgCorrectRate_Physics"].Value) == 1.3f && Convert.ToSingle(h["effectEndurance"].Value) == -1f
               && Convert.ToInt32(h["effectTargetEnemy"].Value) == 1, $"difficulty rows, replaced on a rerun: {line}");
        Expect(WaveRosters.DifficultyEffect(WaveRosters.Difficulty.Normal) == 0 && WaveRosters.DifficultyFlag(WaveRosters.Difficulty.Normal) == 0, "Normal: no flag, no SpEffect");
        param.Rows.Add(new PARAM.Row(WaveRosters.FirstDifficultyEffect, "the game's", def));
        param.Rows.RemoveAll(r => r.ID == WaveRosters.FirstDifficultyEffect && r.Name != "the game's");
        bool refused = false;
        try { WaveRosters.AddDifficultyEffects(param); }
        catch (InvalidDataException) { refused = true; }
        Expect(refused, "a row of the game's own at our ID is an error, not overwritten");
        Expect(WaveRosters.WaveSize(6, WaveRosters.Difficulty.Easy) < WaveRosters.WaveSize(6) && WaveRosters.WaveSize(6, WaveRosters.Difficulty.Hard) > WaveRosters.WaveSize(6)
               && WaveRosters.WaveSize(6, WaveRosters.Difficulty.Nightmare) > WaveRosters.WaveSize(6, WaveRosters.Difficulty.Hard)
               && WaveRosters.BossWaves(0, WaveRosters.Difficulty.Nightmare).First() == 3, "harder: bigger waves, bosses sooner");
        Expect(WaveRosters.EasyFlag + 1 == WaveRosters.HardFlag && WaveRosters.HardFlag + 1 == WaveRosters.NightmareFlag
               && DarkSign.Core.Preflight.JortPobLayout(WaveRosters.EasyFlag) == "saved", "difficulty flags 1039294120-122, saved, in a row (Normal's batch check)");
    }
}
