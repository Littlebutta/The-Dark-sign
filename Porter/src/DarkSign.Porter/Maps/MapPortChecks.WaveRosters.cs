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
        yield return ("co-op waves: the flow event breaks until every player stands in the ready circle, begins with a synced flag and an area reload, ends when every slot on is dead", WaveRosterFlow);
        yield return ("co-op waves: the wave warp turns this arena's run on and the count to 0, other warps turn every run off, the list carries the flags", WaveRosterWarps);
    }

    private static void WaveRosterNumbers()
    {
        Expect(WaveRosters.WaveSize(1) == 3 && WaveRosters.WaveSize(2) == 4 && WaveRosters.WaveSize(4) == 7 && WaveRosters.WaveSize(30) == WaveRosters.Regular,
            "wave sizes");
        Expect(WaveRosters.Threshold(0) == 1 && WaveRosters.Threshold(2) == 1 && WaveRosters.Threshold(3) == 2 && WaveRosters.Threshold(5) == 4,
            $"thresholds {string.Join(",", Enumerable.Range(0, WaveRosters.Regular).Select(WaveRosters.Threshold))}");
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
        foreach (var model in new[] { "c5160", "c1100", "c1200" })
        {
            msb.Models.Enemies.Add(new MSBE.Model.Enemy { Name = model, SibPath = "" });
            ds3.Models.Enemies.Add(new MSB3.Model.Enemy { Name = model });
        }
        var boss = new MSBE.Part.Enemy { Name = "c5160_0000", ModelName = "c5160", EntityID = (uint)(ErId.EntityBase + 800), NPCParamID = 516000, Position = new Vector3(0, 10, 0) };
        boss.EntityGroupIDs[0] = (uint)(ErId.EntityBase + 5800);
        msb.Parts.Enemies.Add(boss);
        var names = new Dictionary<string, string>();
        var hp = new Dictionary<int, float> { [516000] = 9000, [110000] = 200, [120000] = 900, [130000] = 100 };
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
        var src = new WaveRosters.Sources(names, id => hp.GetValueOrDefault(id), _ => 6);
        return (msb, ds3, src, boss);
    }

    private static void WaveRosterPlace()
    {
        var (msb, ds3, src, boss) = RosterMap();
        var kinds = WaveRosters.Kinds(msb, ds3, src, new HashSet<int> { Ds3Id.Ds3EntityBase + 800 });
        Expect(kinds.Count == 2 && kinds[0].NPCParamID == 110000 && kinds[1].NPCParamID == 120000, $"two kinds, weakest first: {string.Join(", ", kinds.Select(k => k.NPCParamID))}");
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
        Expect(copies.Select(c => c.Name).Distinct().Count() == 19 && copies.All(c => c.TalkID == 0), "unique names, no talk");
        var first = copies.Single(c => c.EntityID == r.Regular[0]);
        var last = copies.Single(c => c.EntityID == r.Regular[^1]);
        Expect(first.NPCParamID == 110000 && last.NPCParamID == 120000, "the first slots hold the weakest kind");
        Expect(copies.Where(c => r.Bosses.Contains(c.EntityID)).All(c => c.NPCParamID == 516000 && c.ModelName == "c5160"), "boss slots copy the boss");
        float ring = WaveRosters.Ring(30);
        Expect(copies.Where(c => r.Regular.Contains(c.EntityID)).All(c => MathF.Abs(new Vector2(c.Position.X, c.Position.Z).Length() - ring) < 0.05f),
            $"ordinary slots on the {ring} m ring around the boss's spot");
        var region = msb.Regions.Others.SingleOrDefault(o => o.EntityID == r.ReadyArea);
        Expect(region is not null && region.Shape is MSB.Shape.Cylinder { Radius: WaveRosters.ReadyRadius } && Vector3.Distance(r.ReadyAt, bonfire) < 0.01f,
            "the ready circle at the nearby bonfire, not the far one");
        msb = MSBE.Read(msb.Write());
        Expect(msb.Parts.Enemies.Count(e => e.EntityID == r.Group || r.Regular.Contains(e.EntityID)) == 16, "the layout writes and reads back");

        // No ordinary kind: no roster. No bonfire: the circle stands on the arrival side.
        int n2 = 1;
        Expect(WaveRosters.Place(msb, ErId, boss, boss.Position, Vector3.Zero, 30, [], [boss], [], taken, ref n2, notes) is null && n2 == 1, "no kinds, no roster");
        var r2 = WaveRosters.Place(msb, ErId, boss, boss.Position, new Vector3(0, 10, 20), 10, kinds, [], [], taken, ref n2, notes);
        Expect(r2 is not null && r2.Bosses.Count == 0 && r2.ReadyAt.Z > 4 && r2.ReadyAt.Z < 9 && r2.Regular.Intersect(r.Regular).Count() == 0,
            $"a second arena: fresh numbers, no bosses, circle toward the arrival ({r2?.ReadyAt})");
    }

    private static WaveRosters.Roster SampleRoster() =>
        new(Enumerable.Range(0, WaveRosters.Regular).Select(k => (uint)(ErId.EntityBase + WaveRosters.FirstLocal + k)).ToList(),
            [(uint)(ErId.EntityBase + 9816), (uint)(ErId.EntityBase + 9817)], (uint)(ErId.EntityBase + 9860), (uint)(ErId.EntityBase + 9880), new Vector3(1, 2, 3), ["c1100/110000"]);

    private static void WaveRosterFlow()
    {
        var r = SampleRoster();
        var e = EMEVD.Read(new EMEVD(EMEVD.Game.Sekiro) { Events = { WaveRosters.FlowEvent(4, ErId, r) } }.Write()).Events.Single();
        var ins = e.Instructions;
        uint U(EMEVD.Instruction i, int at) => BitConverter.ToUInt32(i.ArgData, at);
        Expect(e.ID == WaveRosters.FlowEventId(4) && ins[0] is { Bank: 1003, ID: 2 } && U(ins[0], 4) == WaveRosters.ActiveFlag(4) && ins[0].ArgData[1] == 0,
            "ends at once unless this arena's run is on");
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

        // Each slot: SKIP 3 if its group fails, on + IF dead, SKIP 1, off.
        foreach (var slot in r.Regular.Concat(r.Bosses))
        {
            int on = ins.FindIndex(i => i.Bank == 2004 && i.ID == 5 && U(i, 0) == slot && i.ArgData[4] == 1);
            Expect(on > 0 && ins[on - 1] is { Bank: 1000, ID: 1 } && ins[on - 1].ArgData[0] == 3 && ins[on + 1] is { Bank: 4, ID: 0 } && U(ins[on + 1], 4) == slot
                   && ins[on + 2] is { Bank: 1000, ID: 3 } && ins[on + 3] is { Bank: 2004, ID: 5 } && U(ins[on + 3], 0) == slot && ins[on + 3].ArgData[4] == 0,
                $"slot {slot} lines");
        }
        var thresholds = ins.Where(i => i.Bank == 3 && i.ID == 12 && (sbyte)i.ArgData[0] == 1).Select(i => U(i, 12)).ToList();
        Expect(thresholds.Count == WaveRosters.Regular && thresholds.SequenceEqual(Enumerable.Range(0, WaveRosters.Regular).Select(k => (uint)WaveRosters.Threshold(k))),
            "one threshold per ordinary slot, in group 1");
        Expect(ins.Count(i => i.Bank == 3 && i.ID == 12 && (sbyte)i.ArgData[0] == -2) == WaveRosters.BossWaves(0).Count() + 1, "boss slot 0: its waves and past 60");
        int fightOff = ins.FindLastIndex(i => i.Bank == 2003 && i.ID == 66 && U(i, 4) == WaveRosters.Fighting && i.ArgData[8] == 0);
        Expect(fightOff > ins.FindLastIndex(i => i.Bank == 0 && i.ID == 0) && ins[^1] is { Bank: 1000, ID: 4 }, "the wave ends after every slot on is dead, then starts over");
        Expect(ins.Any(i => i.Bank == 1 && i.ID == 0 && BitConverter.ToSingle(i.ArgData, 4) == WaveRosters.FightLimitSeconds), "a time limit for a stuck enemy");
        Expect(ins.Count(i => i.Bank == 3 && i.ID == 0 && U(i, 4) == WaveRosters.ActiveFlag(4) && i.ArgData[1] == 0) == 2
               && ins.Any(i => i.Bank == 1003 && i.ID == 2 && U(i, 4) == WaveRosters.ActiveFlag(4) && i.ArgData[1] == 0 && ins.IndexOf(i) > skip),
            "a run ended mid-break or mid-fight stops the event (the test menu turns the run flag off)");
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
}
