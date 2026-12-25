using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks of the boss kits of Elden Ring's own fights (<see cref="ErBossKits"/>).</summary>
public static partial class MapPortChecks
{
    private static readonly MapId ErKitMap = MapId.Parse("m10_00_00_00");

    /// <summary>
    /// A fight like Malenia's (m15 15002810 to 15002849) at 10000800: a room put together from two regions, a boss who can't die before her second
    /// half has begun, another self of hers nothing ever shows, two likenesses one event started twice brings in; and a second room's boss at 10000850.
    /// </summary>
    private static (MSBE Msb, EMEVD Script) MaleniaLike()
    {
        var msb = new MSBE();
        void Enemy(string model, uint entity, int npc, Vector3 at, uint group = 0)
        {
            var e = new MSBE.Part.Enemy { Name = $"{model}_{entity % 10000:D4}", ModelName = model, EntityID = entity, NPCParamID = npc, ThinkParamID = npc, Position = at };
            e.EntityGroupIDs[0] = group;
            msb.Parts.Enemies.Add(e);
        }
        Enemy("c2120", 10000800, 21200056, new Vector3(0, 1, 0), 10005800);
        Enemy("c2120", 10000801, 21201056, new Vector3(0, 1, 0), 10005800);
        Enemy("c2121", 10000802, 21210056, new Vector3(0, 1, -4));
        Enemy("c2121", 10000803, 21210056, new Vector3(3, 1, 0));
        Enemy("c3250", 10000850, 32500056, new Vector3(200, 1, 0));
        void Region(string name, uint entity, Vector3 at, MSB.Shape shape) => msb.Regions.Add(new MSBE.Region.Other { Name = name, EntityID = entity, Position = at, Shape = shape });
        var whole = new MSB.Shape.Composite();
        whole.Children[0].RegionName = "room, front";
        whole.Children[1].RegionName = "room, back";
        Region("room, front", 0, new Vector3(0, 0, -20), new MSB.Shape.Box(30, 20, 10));
        Region("room, back", 0, new Vector3(0, 0, 0), new MSB.Shape.Box(30, 20, 10));
        Region("room", 10002800, default, whole);

        var script = new EMEVD(EMEVD.Game.Sekiro);
        script.StringData = System.Text.Encoding.Unicode.GetBytes("x\0N:\\GR\\data\\Param\\event\\common_func.emevd\0");
        script.LinkedFileOffsets = [4];
        EMEVD.Event Event(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.AddRange(lines);
            script.Events.Add(e);
            return e;
        }
        Event(0,
            RunEvents.Make(2000, 6, 0, 9005800u, 10000800, 10001800, 10002800, 10002805, 10005800, 10000, 10000801, 0),
            RunEvents.Make(2000, 6, 0, 9005800u, 10000850, 10001850, 10002850, 10002855, 10000850, 10000, 0, 0),
            RunEvents.Make(2000, 0, 0, 10002810u, 0), RunEvents.Make(2000, 0, 0, 10002811u, 0), RunEvents.Make(2000, 0, 0, 10002812u, 0),
            RunEvents.Make(2000, 0, 0, 10002820u, 10000802, 20), RunEvents.Make(2000, 0, 1, 10002820u, 10000803, 21), RunEvents.Make(2000, 0, 0, 10002861u, 0));
        // The start: everyone hidden, nobody dies; the fight begins once the player is through the fog wall.
        Event(10002810,
            RunEvents.Make(2004, 5, 10000801, (byte)0), RunEvents.Make(2004, 5, 10000802, (byte)0), RunEvents.Make(2004, 5, 10000803, (byte)0),
            RunEvents.Make(2004, 1, 10000800, (byte)0), RunEvents.Make(2004, 12, 10000800, (byte)1),
            RunEvents.Make(3, 0, (sbyte)1, (byte)1, (byte)0, 10002805), RunEvents.Make(3, 2, (sbyte)1, (byte)1, 10000, 10002800, 1), RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)1),
            RunEvents.Make(2004, 1, 10000800, (byte)1), RunEvents.Make(2003, 11, (byte)1, 10000800, (short)0, 902120000));
        // The second half: her other self is spoken of, but she isn't there.
        Event(10002811, RunEvents.Make(4, 2, (sbyte)0, 10000800, (sbyte)5, 0f, (sbyte)0, 1f), RunEvents.Make(2004, 12, 10000800, (byte)0),
            RunEvents.Make(2004, 8, 10000801, 14000), RunEvents.Make(2004, 8, 10000800, 14001), RunEvents.Make(2003, 66, (byte)0, 10002803, (byte)1));
        // Only within the room, which is made of two regions.
        Event(10002812, RunEvents.Make(3, 2, (sbyte)0, (byte)1, 10000, 10002800, 1), RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, 10002803), RunEvents.Make(2004, 8, 10000800, 14002));
        var likeness = Event(10002820, RunEvents.Make(4, 8, (sbyte)0, 10000800, 0, (byte)1, (sbyte)0, 1f), RunEvents.Make(2004, 5, 0, (byte)1));
        likeness.Parameters.AddRange([new EMEVD.Parameter(1, 0, 0, 4), new EMEVD.Parameter(0, 8, 4, 4)]);
        Event(10002861, RunEvents.Make(4, 8, (sbyte)0, 10000850, 10, (byte)1, (sbyte)0, 1f), RunEvents.Make(2004, 8, 10000850, 14010));
        foreach (var boss in new[] { 10000800, 10000850 })
            Event(boss, RunEvents.Make(4, 2, (sbyte)0, boss, (sbyte)5, 0f, (sbyte)0, 1f), RunEvents.Make(2003, 12, boss));
        return (msb, script);
    }

    private static List<BossKits.Kit> ErKits(MSBE msb, EMEVD script) => ErBossKits.Find(msb, script, ErKitMap,
        [(new ErBossArenas.Fight(10000800, 10000800, 10001800, 902120000), "Malenia"), (new ErBossArenas.Fight(10000850, 10000850, 10001850, 903250000), "Loretta")], Emedf.Parse(KitDefs));

    private static void KitEldenRing()
    {
        var (msb, script) = MaleniaLike();
        var kits = ErKits(msb, script);
        Expect(kits.Select(k => k.Name).SequenceEqual(["Malenia", "Loretta"]) && kits.All(k => k.Er), "each room's boss has its own events: " + string.Join(" ", kits.Select(k => k.Name)));
        Expect(kits[1].Events.Select(e => e.ID).SequenceEqual([10002861L]) && kits[1].Companions.Count == 0, "the second room's event is the second boss's");
        var k = kits[0];
        Expect(k.Boss.Ds3Entity == 10000800 && k.Companions.Select(c => c.Ds3Entity).SequenceEqual([10000802, 10000803]) && BossKits.LateCharacters(k).Order().SequenceEqual([10000802, 10000803]),
            "her likenesses come along, hidden until her event shows them, and her unused self doesn't: " + string.Join(" ", k.Companions.Select(c => c.Ds3Entity)));
        Expect(k.Events.Select(e => e.ID % BossKits.PartStep).SequenceEqual([10002811, 10002812, 10002820, 10002820]), "a room made of several regions counts as entered: " + string.Join(" ", k.Events.Select(e => e.ID)));
        Expect(!k.Events.SelectMany(e => e.Instructions).Any(i => i.Bank == 2004 && U(i, 0) == 10000801), "nothing is done to her unused self");
        bool Immortal(BossKits.Kit kit) => kit.Setup.Any(i => i is { Bank: 2004, ID: 12 });
        Expect(Immortal(k), "she can't die before her second half, whose event ends that");
        var ends = script.Events.Single(e => e.ID == 10002811).Instructions;
        ends.RemoveAt(1);
        Expect(!Immortal(ErKits(msb, script)[0]), "without the event that ends it nobody is made immortal");

        // A first stage the map's other scripts run too (Rennala's) needs her room.
        (msb, script) = MaleniaLike();
        static EMEVD.Event Event(long id, params EMEVD.Instruction[] lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
            e.Instructions.AddRange(lines);
            return e;
        }
        msb.Parts.Enemies.Add(new MSBE.Part.Enemy { Name = "c3250_0851", ModelName = "c3250", EntityID = 10000851, NPCParamID = 32500156, Position = new Vector3(200, 1, 0) });
        script.Events.Add(Event(10002862, RunEvents.Make(4, 2, (sbyte)0, 10000851, (sbyte)5, 0f, (sbyte)0, 1f), RunEvents.Make(2004, 5, 10000850, (byte)1)));
        Expect(ErKits(msb, script).Single(x => x.Name == "Loretta") is { Boss.Ds3Entity: 10000851 } two && two.Companions.Single().Ds3Entity == 10000850, "the fight begins with the stage whose death brings the boss in");
        script.Events.Add(Event(10003801, RunEvents.Make(2004, 8, 10000851, 14020)));
        Expect(ErKits(msb, script).Select(x => x.Name).SequenceEqual(["Malenia"]), "a first stage that other events of the map run stays in its room");

        // Beside DS3's in common_func.emevd, and again without doubling.
        (msb, script) = MaleniaLike();
        kits = ErKits(msb, script);
        var defs = Emedf.Parse(KitDefs);
        var common = SyntheticCommon();
        var ds3 = Templates(common).Events;
        BossKits.AddEr(common, kits, defs);
        var note = BossKits.AddEr(common, kits, defs);
        Expect(note.Contains("2 of 2"), note);
        common = EMEVD.Read(common.Write());
        var all = common.Events.Where(e => BossKits.IsKitEvent(e.ID)).OrderBy(e => e.ID).ToList();
        var templates = BossKits.Templates(kits);
        Expect(all.Count == ds3.Count + templates.Sum(t => t.Events.Count) && all.Select(e => e.ID).Distinct().Count() == all.Count
               && ds3.All(d => all.Single(e => e.ID == d.ID).Instructions.Zip(d.Instructions).All(p => p.First.ArgData.SequenceEqual(p.Second.ArgData))), $"DS3's {ds3.Count} stay as they are beside {templates.Sum(t => t.Events.Count)}");

        // A copy of her in a wave: every line as the game runs it names the copy and its flags, never her or her room.
        var map = LinkedScript();
        Expect(BossKits.StartIn(map, [(1, [new BossKits.Copy(0, kits[0], 11009816, [11009860, 11009861])])]).Copies == 1, "started");
        var run = map.Events[0].Instructions.Where(i => i is { Bank: 2000, ID: 6 }).SelectMany(call =>
        {
            var e = common.Events.Single(x => x.ID == U(call, 4));
            return e.Instructions.Select((i, n) =>
            {
                var data = i.ArgData.ToArray();
                foreach (var p in e.Parameters.Where(p => p.InstructionIndex == n))
                    call.ArgData.AsSpan(8 + (int)p.SourceStartByte, p.ByteCount).CopyTo(data.AsSpan((int)p.TargetStartByte));
                return new EMEVD.Instruction(i.Bank, i.ID, data);
            });
        }).ToList();
        var numbers = run.SelectMany(i => Enumerable.Range(0, i.ArgData.Length / 4).Select(n => U(i, n * 4))).ToHashSet();
        Expect(!numbers.Any(n => n is >= 10_000_000 and < 10_010_000 or >= 1_170_000_000 and < 1_200_000_000), "no number of her own room is left: " + string.Join(" ", numbers.Where(n => n is >= 10_000_000 and < 10_010_000 or >= 1_170_000_000 and < 1_200_000_000)));
        Expect(run.Any(i => i is { Bank: 2004, ID: 12 } && U(i, 0) == 11009816 && i.ArgData[4] == 1) && run.Any(i => i is { Bank: 2004, ID: 12 } && U(i, 0) == 11009816 && i.ArgData[4] == 0), "the copy is kept alive and let go");
        Expect(new[] { 11009860u, 11009861u }.All(c => run.Any(i => i is { Bank: 2004, ID: 5 } && U(i, 0) == c && i.ArgData[4] == 1)), "its likenesses are shown");
        Expect(run.Any(i => i is { Bank: 2004, ID: 8 } && U(i, 4) == 14001), "Elden Ring's effects keep their numbers");

        // The table a randomized world reads, and her room with another boss in it.
        var row = ArenaKits.Parse([ArenaKits.ErLine(kits[0], msb) ?? ""]).Single();
        Expect(row.IsHome("m10_00_00_00", 10000802) && !row.IsHome("m10_00_00_00", 10000801) && row.Travels && row.Has("c2120", 21200056) && row.People.Select(p => p.Late).SequenceEqual([false, true, true])
               && Math.Abs(row.People[1].At.Z - 4) < 0.01f && row.Events.SequenceEqual(templates[0].Events, new SameStart()), "who and what, as her room has it: " + string.Join(" ", row.People));
        Expect(row.Own.SequenceEqual([10002811L, 10002812, 10002820]), "the events that are hers: " + string.Join(" ", row.Own));
        var start = script.Events.Single(e => e.ID == 10002810).Instructions;
        var (before, lines) = (script.Events[0].Instructions.Count, start.Count);
        ArenaKits.Script(script, [new ArenaKits.Arena(10000800, null, row)], 0);
        var starts = script.Events[0].Instructions.Where(i => i is { Bank: 2000, ID: 0 }).Select(i => U(i, 4)).ToList();
        Expect(starts.Contains(10002810u) && starts.Contains(10002861u) && !starts.Any(id => id is 10002811 or 10002812 or 10002820) && script.Events[0].Instructions.Count >= before, "her events aren't started for him: " + string.Join(" ", starts));
        Expect(start.Count == lines && !start.Any(i => i is { Bank: 2004, ID: 12 }), "and he isn't kept alive by a line only her own event ends");
        BossKits.Clear();
    }

    private sealed class SameStart : IEqualityComparer<(uint Event, IReadOnlyList<int> Takes)>
    {
        public bool Equals((uint Event, IReadOnlyList<int> Takes) a, (uint Event, IReadOnlyList<int> Takes) b) => a.Event == b.Event && a.Takes.SequenceEqual(b.Takes);
        public int GetHashCode((uint Event, IReadOnlyList<int> Takes) x) => (int)x.Event;
    }
}
