using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    /// <summary>The crow's nest: DS3's list read, the events played through by a small stand-in for the script runner, the places.</summary>
    private static IEnumerable<(string Name, Action Test)> CrowTradeChecks()
    {
        yield return ("crow trades: one of the right item in a nest is taken for DS3's reward, once; anything else isn't", CrowTradesPlayed);
    }

    private static void CrowTradesPlayed()
    {
        const int Nest1 = 4002796, Nest2 = 4002797, Stones = 292, Sword = 13080000, Ring = 20010, Nameless = 999, Same = 299;
        var ds3 = new EMEVD(EMEVD.Game.DarkSouls3);
        var list = new EMEVD.Event(14000490);
        void Offer(int type, int item, int lot, uint done, uint reply) => list.Instructions.Add(new EMEVD.Instruction(2003, 66, new object[] { type, item, lot, done, reply }));
        Offer(3, Stones, 4322, 70001021, 74000997);
        Offer(3, Same, 4323, 70001022, 74000997);
        Offer(0, Sword, 4307, 70001003, 74000996);
        Offer(2, Ring, 4309, 70001005, 74000996);
        Offer(3, Nameless, 4308, 70001004, 74000996);
        Offer(0, 13140000, 4999, 6794, 74000996);
        list.Instructions.Add(new EMEVD.Instruction(2003, 67, new object[] { Nest1 }));
        list.Instructions.Add(new EMEVD.Instruction(2003, 67, new object[] { Nest2 }));
        ds3.Events.Add(list);
        var read = CrowTrades.Read(ds3);
        Expect(read.Trades.Count == 6 && read.Trades[0] == new CrowTrades.Trade(3, Stones, 4322, 70001021, 74000997) && read.Nests.SequenceEqual([Nest1, Nest2]), "DS3's list is read");

        // Elden Ring's numbers here: items 1,000,000 up (two DS3 bombs are one item there), lots and flags with a leading 9.
        static long? Item(long type, long id) => id == Nameless ? null : id == Same ? 1_000_000 + Stones : 1_000_000 + id;
        static long? Lot(long id) => id == 4999 ? null : 900_000 + id;
        static long Move(long v, EventPort.Kind kind) => kind == EventPort.Kind.Flag ? 1_100_000_000 + v : 1_000_000_000 + v;
        var script = new EMEVD(EMEVD.Game.Sekiro);
        script.Events.Add(new EMEVD.Event(0));
        CrowTrades.AddTo(script, read, Move, Item, Lot);
        var log = CrowTrades.AddTo(script, read, Move, Item, Lot);
        script.Events[0].Instructions.RemoveRange(0, 4); // the first call's starts
        Expect(script.Events.Count == 5 && log!.Contains("4 of 6 offers at 2 nests, 3 items") && log.Contains("goods 999 has no Elden Ring item") && log.Contains("lot 4999"),
            $"an event per Elden Ring item and one for everything else, added once; what is missing is named ({log})");
        Expect(EventLint.ConditionsLostToWaits(script).Count == 0, "no condition is lost to a wait");
        Expect(CrowTrades.AddTo(new EMEVD(EMEVD.Game.Sekiro), new([], []), Move, Item, Lot) is null, "a script that lists none gets no event");

        static uint Flag(uint ds3Flag) => (uint)Move(ds3Flag, EventPort.Kind.Flag);
        uint nest1 = (uint)Move(Nest1, EventPort.Kind.Entity), nest2 = (uint)Move(Nest2, EventPort.Kind.Entity);
        const int ErStones = 1_000_000 + Stones, ErSword = 1_000_000 + Sword;
        // The menu's DLL makes the record last for seven looks of the scripts; three are enough for a drop at any moment of an
        // event's second, the frames it starts over in included.
        foreach (int looks in new[] { 3, 7 })
            for (int wait = 0; wait < 70; wait++)
            {
                var world = new CrowWorld(script, looks) { Held = { [ErStones] = 5, [ErSword] = 1 } };
                world.Run(5);
                world.Drop(3, ErStones, 1, 0);
                world.Run(90);
                Expect(world.Given.Count == 0 && world.Flags.Count == 0, "what is dropped away from the nests is none of the crow's business");
                world.PlayerIn = nest1;
                world.Run(10 + wait);
                world.Drop(3, ErStones, 1, nest1);
                world.Run(90);
                Expect(world.Given.SequenceEqual([904322]) && world.Flags.IsSupersetOf([Flag(70001021), Flag(74000997), Flag(CrowTrades.Traded)])
                       && !world.Flags.Contains(Flag(CrowTrades.NotWanted)) && world.Moved.SequenceEqual([(CrowTrades.FirstNestBox, CrowTrades.PitEntity), (CrowTrades.FirstNestBox + 1, CrowTrades.PitEntity)]),
                    $"one of five is taken for its lot (looks {looks}, wait {wait}: {string.Join(",", world.Given)} flags {string.Join(",", world.Flags)})");
            }

        for (int gap = 30; gap < 100; gap++)
        {
            var twice = new CrowWorld(script, 7) { Held = { [ErStones] = 9 }, PlayerIn = nest1 };
            twice.Run(30);
            twice.Drop(3, ErStones, 1, nest1);
            twice.Run(gap);
            twice.Drop(3, ErStones, 1, nest1);
            twice.Run(90);
            Expect(twice.Given.SequenceEqual([904322, 904323]) && !twice.Flags.Contains(Flag(CrowTrades.NotWanted)) && !twice.Flags.Contains(Flag(CrowTrades.AlreadyTraded)),
                $"two trades {gap} frames apart are both made ({string.Join(",", twice.Given)} flags {string.Join(",", twice.Flags)})");
        }

        var play = new CrowWorld(script, 7) { Held = { [ErStones] = 9, [ErSword] = 2 }, PlayerIn = nest2 };
        play.Run(30);
        play.Drop(3, ErStones, 2, nest2);
        play.Run(90);
        Expect(play.Given.Count == 0 && play.Moved.Count == 0 && play.Flags.Remove(Flag(CrowTrades.NotWanted)), "two at once stay where they are: not wanted");
        play.Drop(3, ErStones, 1, nest2);
        play.Run(90);
        play.Drop(3, ErStones, 1, nest2);
        play.Run(90);
        Expect(play.Given.SequenceEqual([904322, 904323]) && !play.Flags.Contains(Flag(CrowTrades.AlreadyTraded)), "an item two trades share makes one after the other");
        play.Flags.Remove(Flag(CrowTrades.Traded));
        play.Drop(3, ErStones, 1, nest2);
        play.Run(90);
        Expect(play.Given.Count == 2 && play.Flags.Remove(Flag(CrowTrades.AlreadyTraded)) && !play.Flags.Contains(Flag(CrowTrades.Traded)) && !play.Flags.Contains(Flag(CrowTrades.NotWanted)),
            "a trade is made once, and the crow says so");
        play.Drop(0, ErSword, 1, nest2);
        play.Run(90);
        Expect(play.Given.SequenceEqual([904322, 904323, 904307]) && play.Flags.Contains(Flag(74000996)), "a weapon is traded with another of its kind still held");
        play.Drop(3, 77, 1, nest2);
        play.Run(90);
        Expect(play.Given.Count == 3 && play.Flags.Contains(Flag(CrowTrades.NotWanted)), "anything else isn't wanted");

        // The places: a box around each nest, and one far below the first, all the same size.
        var msb = new MSBE();
        msb.Regions.Others.Add(new MSBE.Region.Other { Name = "a", EntityID = nest1, RegionID = 4, Shape = new MSB.Shape.Cylinder(1.3f, 5), Position = new Vector3(271, -31.78f, 605), Rotation = new Vector3(0, 21, 0) });
        msb.Regions.Others.Add(new MSBE.Region.Other { Name = "b", EntityID = nest2, RegionID = 9, Shape = new MSB.Shape.Cylinder(1.3f, 5), Position = new Vector3(269, -24.18f, 605) });
        CrowTrades.AddPlaces(msb, read, n => Move(n, EventPort.Kind.Entity));
        int nests = CrowTrades.AddPlaces(msb, read, n => Move(n, EventPort.Kind.Entity));
        var added = msb.Regions.Others.Skip(2).ToList();
        Expect(nests == 2 && added.Count == 3 && added.Select(r => r.EntityID).Order().SequenceEqual([CrowTrades.FirstNestBox, CrowTrades.FirstNestBox + 1, CrowTrades.PitEntity])
               && added.All(r => r.Shape is MSB.Shape.Box { Width: 2.6f, Depth: 2.6f, Height: 5 }) && added.Select(r => r.RegionID).Distinct().Count() == 3 && added.All(r => r.RegionID > 9)
               && added.Single(r => r.EntityID == CrowTrades.PitEntity).Position == new Vector3(271, -31.78f - CrowTrades.PitDepth, 605),
            "a box around each nest and one far below, added once");
        Expect(added.All(r => !EntityGroups.IsGroup(r.EntityID)), "none of their numbers reads as a group");
    }

    /// <summary>
    /// As much of Elden Ring's script runner as the crow's events use. A frame: the drop's record ages, every event's wait is
    /// looked at, and those it is over for go on; what the player does comes after.
    /// </summary>
    private sealed class CrowWorld(EMEVD script, int looks)
    {
        public uint PlayerIn;
        public Dictionary<int, int> Held { get; } = [];
        public HashSet<uint> Flags { get; } = [];
        public List<int> Given { get; } = [];
        public List<(uint From, uint To)> Moved { get; } = [];

        private readonly Dictionary<uint, int> _values = [];
        private (int Type, int Item, uint Nest)? _drop;
        private int _looksLeft, _frame;
        private readonly List<Runner> _events = script.Events[0].Instructions.Select(i => BitConverter.ToUInt32(i.ArgData, 4))
            .Select(id => new Runner(script.Events.Single(e => e.ID == id))).ToList();

        private sealed class Runner(EMEVD.Event e)
        {
            public readonly EMEVD.Event Event = e;
            public int At, WaitUntil;
            public bool WaitsForMain;
            public Dictionary<sbyte, List<Func<bool>>> Groups = [];
            public Dictionary<sbyte, bool> Compiled = [];
        }

        public void Drop(int type, int item, int count, uint nest)
        {
            Held[item] = Held.GetValueOrDefault(item) - count;
            _drop = (type, item, nest);
            _looksLeft = looks + 1;
        }

        public void Run(int frames)
        {
            for (int n = 0; n < frames; n++, _frame++)
            {
                if (_looksLeft > 0 && --_looksLeft == 0)
                    _drop = null;
                foreach (var e in _events)
                    Step(e);
            }
        }

        private static bool Holds(Runner e, sbyte group) =>
            !e.Groups.TryGetValue(group, out var all) || all.Count == 0 || (group < 0 ? all.Any(f => f()) : all.All(f => f()));

        private void Step(Runner e)
        {
            if (_frame < e.WaitUntil)
                return;
            if (e.WaitsForMain)
            {
                if (!Holds(e, 0))
                    return;
                e.Compiled = e.Groups.Keys.ToDictionary(g => g, g => Holds(e, g));
                e.Groups = [];
                e.WaitsForMain = false;
            }
            while (true)
            {
                if (e.At >= e.Event.Instructions.Count)
                    throw new InvalidDataException($"crow trades: event {e.Event.ID} runs off its end");
                var i = e.Event.Instructions[e.At];
                // The runner starts to wait at the first line that isn't a condition once the main group has one.
                if (e.Groups.ContainsKey(0) && i.Bank >= 1000)
                {
                    e.WaitsForMain = true;
                    return;
                }
                e.At++;
                if (Do(e, i, i.ArgData))
                    return;
            }
        }

        private void When(Runner e, sbyte group, Func<bool> holds) =>
            (e.Groups.TryGetValue(group, out var all) ? all : e.Groups[group] = []).Add(holds);

        /// <summary>One line; true when the event rests for this frame.</summary>
        private bool Do(Runner e, EMEVD.Instruction i, byte[] a)
        {
            uint U(int at) => BitConverter.ToUInt32(a, at);
            int I(int at) => BitConverter.ToInt32(a, at);
            sbyte group = (sbyte)a[0];
            switch (i.Bank, i.ID)
            {
                case (0, 0): { sbyte asked = (sbyte)a[2]; bool want = a[1] != 0; var g = e.Groups; When(e, group, () => HoldsIn(g, asked) == want); return false; }
                case (1, 0): { int until = _frame + (int)MathF.Ceiling(BitConverter.ToSingle(a, 4) * 60); When(e, group, () => _frame >= until); return false; }
                case (3, 2): { uint area = U(8); When(e, group, () => (PlayerIn == area) == (a[1] != 0)); return false; }
                case (3, 14): { uint area = U(4); When(e, group, () => _drop?.Nest == area); return false; }
                case (3, 15): { int type = a[1], item = I(4); When(e, group, () => _drop is { } d && d.Type == type && d.Item == item); return false; }
                case (3, 20): { uint l = U(4), r = U(12); When(e, group, () => _values.GetValueOrDefault(l) == _values.GetValueOrDefault(r)); return false; }
                case (1000, 1): { if (Holds(e, (sbyte)a[2]) == (a[1] != 0)) e.At += a[0]; e.Groups.Remove((sbyte)a[2]); return false; }
                case (1000, 7): { if (e.Compiled.GetValueOrDefault((sbyte)a[2]) == (a[1] != 0)) e.At += a[0]; return false; }
                case (1000, 8): { if (e.Compiled.GetValueOrDefault((sbyte)a[2]) == (a[1] != 0)) e.At = 0; return e.At == 0; }
                case (1000, 4): e.At = 0; return true;
                case (1001, 0): e.WaitUntil = _frame + (int)MathF.Ceiling(BitConverter.ToSingle(a, 0) * 60); return true;
                case (1003, 1): { if (Flags.Contains(U(4)) == (a[1] != 0)) e.At += a[0]; return false; }
                case (2003, 4): Given.Add(I(0)); return false;
                case (2003, 31): _values[U(0)] = Math.Min(_values.GetValueOrDefault(U(0)) + 1, (int)U(8)); return false;
                case (2003, 35): Moved.Add((U(0), U(4))); return false;
                case (2003, 42): _values[U(8)] = Held.GetValueOrDefault(I(4)); return false;
                case (2003, 66):
                    if (a[8] != 0) Flags.Add(U(4)); else Flags.Remove(U(4));
                    return false;
                default: throw new InvalidDataException($"crow trades: the test knows no {i.Bank}[{i.ID}]");
            }
        }

        private static bool HoldsIn(Dictionary<sbyte, List<Func<bool>>> groups, sbyte group) =>
            !groups.TryGetValue(group, out var all) || all.Count == 0 || (group < 0 ? all.Any(f => f()) : all.All(f => f()));
    }
}
