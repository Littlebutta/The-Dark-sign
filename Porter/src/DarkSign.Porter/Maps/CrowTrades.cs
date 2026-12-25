using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's crow's nest trades ("Pump-a-rum!"): leave the right item in a nest at Firelink Shrine and the crow gives
/// something for it.
/// <para>
/// DS3's program does the trade itself. Its map script only lists the trades (2003[66]: item, lot, "done" flag, the flag
/// that picks the crow's line) and the nests (2003[67]), and when something is dropped, CSMapItemDropChanger looks it up
/// (DarkSoulsIII.exe 1.15.2 +0x6026d0): inside a nest, exactly one item, the very item listed, not traded yet. Then the
/// done and line flags go on and the bag holds the lot instead. What came of it is told by one of three flags:
/// <see cref="Traded"/>, <see cref="AlreadyTraded"/> (the done flag was on) or <see cref="NotWanted"/> (anything else
/// dropped in a nest). Elden Ring has neither command (its 2003[66] sets a flag), so up to 1.0.1278 all thirty trades were
/// lines that did nothing.
/// </para>
/// <para>
/// Elden Ring does still have what Dark Souls 1's crow used, unused by its own scripts: "IF Dropped Items In Area" 3[14]
/// and "IF Dropped Item" 3[15] compare the item last dropped (CSEventDropItemInfo: place, type, number). Its event manager
/// clears that record before the scripts look at it, and the menu writes it after they have, so on its own the check
/// never sees a player's drop; the F1 menu's DLL keeps the record for seven looks (TestMenu crownest.c). The rest is
/// script: one event per item, asleep until the player stands in a nest.
/// </para>
/// <list type="bullet">
/// <item>Exactly one: the record holds no count, so an item that stacks is counted before and after
/// (<see cref="Bits"/>-bit event values). Weapons and armour never stack.</item>
/// <item>The bag: "Move Bloodstain and Dropped Items" takes it from the nest to a place far below the map, as DS3's own
/// scripts move what lies on Ariandel's floor. It measures both places, so each nest gets a box of its own
/// (<see cref="AddPlaces"/>).</item>
/// <item>The reward is given, not left in the nest for the player to pick up: the one thing that differs from DS3.</item>
/// </list>
/// </summary>
public static class CrowTrades
{
    /// <summary>Flags DS3's program sets for the crow's talk script: traded, already traded, not wanted.</summary>
    public const uint Traded = 2040, AlreadyTraded = 2041, NotWanted = 2042;

    /// <summary>Event numbers 3020-3099 of the run block, in the map script that lists the trades.</summary>
    public const uint FirstEvent = RunEvents.FlagBlock + 3020;
    public const int MaxEvents = 80;

    /// <summary>Event values 4800-4999 of the run block: how many of an item the player held, one per item that stacks.</summary>
    public const uint FirstHeld = RunEvents.FlagBlock + 4800;
    public const int Bits = 8, MaxCounted = 23;

    /// <summary>How many are left after the drop, and whether an item's own event has dealt with it.</summary>
    public const uint LeftValue = FirstHeld + MaxCounted * Bits, SeenFlag = LeftValue + Bits;

    /// <summary>Entity numbers of the boxes around the nests, and of the place the bags go to (no group: <see cref="EntityGroups"/>).</summary>
    public const uint FirstNestBox = RunEvents.FlagBlock + 9700, PitEntity = FirstNestBox + 10;
    public const int MaxNests = 10;

    /// <summary>How far below the first nest the bags go, in metres.</summary>
    public const float PitDepth = 300;

    private const int Weapon = 0, Armour = 1;
    private const uint Player = 10000;
    private const sbyte Main = 0;
    private const byte On = 1, Off = 0, Pass = 1, Fail = 0, EventFlagType = 0, Restart = 1, Equal = 0;

    /// <summary>One line of DS3's list: the item, the lot it is worth, the flag of a trade done, the flag of the crow's line.</summary>
    public sealed record Trade(int Type, int Item, int Lot, uint Done, uint Reply);

    /// <summary>The trades and nests a DS3 map script lists.</summary>
    public sealed record List(IReadOnlyList<Trade> Trades, IReadOnlyList<int> Nests)
    {
        public bool Any => Trades.Count > 0 && Nests.Count > 0;
    }

    public static bool IsTradeLine(EMEVD.Instruction i) => i.Bank == 2003 && i.ID == 66 && i.ArgData.Length >= 20;
    public static bool IsNestLine(EMEVD.Instruction i) => i.Bank == 2003 && i.ID == 67 && i.ArgData.Length >= 4;

    /// <summary>Reads what a DS3 script lists.</summary>
    public static List Read(EMEVD ds3)
    {
        var lines = ds3.Events.SelectMany(e => e.Instructions).ToList();
        return new List(
            lines.Where(IsTradeLine).Select(i => new Trade(BitConverter.ToInt32(i.ArgData, 0), BitConverter.ToInt32(i.ArgData, 4),
                BitConverter.ToInt32(i.ArgData, 8), BitConverter.ToUInt32(i.ArgData, 12), BitConverter.ToUInt32(i.ArgData, 16))).ToList(),
            lines.Where(IsNestLine).Select(i => BitConverter.ToInt32(i.ArgData, 0)).Distinct().Take(MaxNests).ToList());
    }

    /// <summary>
    /// Adds the events of <paramref name="list"/> to the converted map script. An item or a lot with no Elden Ring number
    /// leaves its trade out (the crow doesn't want it) and is named in the line returned for the log.
    /// </summary>
    /// <param name="move">What a DS3 flag or entity became in this script (<see cref="EventPort.Move"/>).</param>
    /// <param name="item">The Elden Ring item of a DS3 item type and number, or null (<see cref="Ds3Ids.Item"/>).</param>
    /// <param name="lot">The ItemLotParam_map row of a DS3 lot, or null (<see cref="Ds3Ids.ItemLot"/>).</param>
    public static string? AddTo(EMEVD script, List list, Func<long, EventPort.Kind, long> move, Func<long, long, long?> item, Func<long, long?> lot)
    {
        script.Events.RemoveAll(e => e.ID >= FirstEvent && e.ID < FirstEvent + MaxEvents);
        if (!list.Any)
            return null;
        var missing = new List<string>();
        var known = new List<(int Type, int Item, int Lot, uint Done, uint Reply)>();
        foreach (var t in list.Trades)
        {
            var er = item(t.Type, t.Item);
            var reward = lot(t.Lot);
            if (er is null)
                missing.Add($"{Kind(t.Type)} {t.Item} has no Elden Ring item");
            else if (reward is null)
                missing.Add($"lot {t.Lot} (for {Kind(t.Type)} {t.Item}) isn't ported");
            else
                known.Add((t.Type, checked((int)er.Value), checked((int)reward.Value), (uint)move(t.Done, EventPort.Kind.Flag), (uint)move(t.Reply, EventPort.Kind.Flag)));
        }
        var nests = list.Nests.Select(n => (uint)move(n, EventPort.Kind.Entity)).ToList();
        uint Told(uint flag) => (uint)move(flag, EventPort.Kind.Flag);

        // Two DS3 items that are one item in Elden Ring share an event: the first trade not done yet is made.
        var items = known.GroupBy(k => (k.Type, k.Item)).ToList();
        if (items.Count(g => Stacks(g.Key.Type)) > MaxCounted || items.Count + 1 > MaxEvents)
            throw new InvalidDataException($"crow trades: {items.Count} items, more than the {MaxCounted} counted ones or {MaxEvents} events there is room for");
        var events = new List<EMEVD.Event>();
        int counted = 0;
        foreach (var g in items)
            events.Add(ItemEvent(FirstEvent + 1 + (uint)events.Count, g.Key.Type, g.Key.Item, g.Select(k => (k.Lot, k.Done, k.Reply)).ToList(),
                nests, Stacks(g.Key.Type) ? FirstHeld + (uint)(counted++ * Bits) : null, Told));
        events.Insert(0, OtherEvent(FirstEvent, nests, Told));

        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            script.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        foreach (var e in events)
        {
            script.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));
        }
        return $"crow trades: {known.Count} of {list.Trades.Count} offers at {nests.Count} nests, {items.Count} items in events {FirstEvent + 1}-{events[^1].ID}"
               + (missing.Count > 0 ? $"; left out: {string.Join(", ", missing)}" : "");
    }

    private static bool Stacks(int type) => type is not (Weapon or Armour);
    private static string Kind(int type) => type switch { Weapon => "weapon", Armour => "armour", 2 => "ring", _ => "goods" };

    /// <summary>The event of one item: waits in a nest for it to be dropped, and trades it.</summary>
    private static EMEVD.Event ItemEvent(uint id, int type, int item, IReadOnlyList<(int Lot, uint Done, uint Reply)> trades, IReadOnlyList<uint> nests,
        uint? held, Func<uint, uint> told)
    {
        const sbyte InNest = -1, DroppedInNest = -2, Woken = -3, Offered = 1, JustOne = 2, JustDropped = 3;
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
        var lines = e.Instructions;
        EMEVD.Instruction IsItem(sbyte group) => RunEvents.Make(3, 15, group, (byte)type, item);
        EMEVD.Instruction Count(uint value) => RunEvents.Make(2003, 42, (byte)type, item, value, (uint)Bits);
        // What is left is what the next drop is taken from. Then a rest, and from the top.
        EMEVD.Instruction[] Done() => [.. held is { } left ? [Count(left)] : Array.Empty<EMEVD.Instruction>(), RunEvents.Make(1001, 0, Rest), RunEvents.Make(1000, 4, Restart)];

        foreach (var nest in nests)
            lines.Add(RunEvents.Make(3, 2, InNest, On, Player, nest, 1));
        if (held is not null)
            lines.Add(IsItem(JustDropped));
        lines.Add(If(Main, InNest));
        if (held is { } before)
        {
            // Not when its drop is on record already: the count to keep is the one before it.
            lines.Add(RunEvents.Make(1000, 7, (byte)1, Pass, JustDropped));
            lines.Add(Count(before));
        }
        foreach (var nest in nests)
            lines.Add(RunEvents.Make(3, 14, DroppedInNest, nest));
        lines.Add(If(Offered, DroppedInNest));
        lines.Add(IsItem(Offered));
        lines.Add(If(Woken, Offered));
        lines.Add(RunEvents.Make(1, 0, Woken, 1f)); // the count follows what the player picks up and uses meanwhile
        lines.Add(If(Main, Woken));
        lines.Add(RunEvents.Make(1000, 8, Restart, Fail, Offered));
        lines.Add(SetFlag(SeenFlag, On));

        var trade = new List<EMEVD.Instruction>();
        foreach (var t in trades)
        {
            List<EMEVD.Instruction> deal =
            [
                RunEvents.Make(2003, 4, t.Lot), // before its flags: a lot's own flag may be the trade's, and then it gives nothing
                SetFlag(t.Done, On), SetFlag(t.Reply, On), SetFlag(told(Traded), On),
                .. nests.Select((_, i) => RunEvents.Make(2003, 35, FirstNestBox + (uint)i, PitEntity)),
                .. Done(),
            ];
            trade.Add(RunEvents.Make(1003, 1, (byte)deal.Count, On, EventFlagType, t.Done));
            trade.AddRange(deal);
        }
        trade.AddRange([SetFlag(told(AlreadyTraded), On), .. Done()]);
        if (held is { } had)
        {
            lines.Add(Count(LeftValue));
            lines.Add(RunEvents.Make(2003, 31, LeftValue, (uint)Bits, (1u << Bits) - 1));
            lines.Add(RunEvents.Make(3, 20, JustOne, had, (byte)Bits, Equal, LeftValue, (byte)Bits));
            lines.Add(RunEvents.Make(1000, 1, checked((byte)trade.Count), Fail, JustOne));
        }
        lines.AddRange(trade);
        if (held is not null)
            lines.AddRange([SetFlag(told(NotWanted), On), .. Done()]);
        return e;
    }

    /// <summary>The event of everything else: what no item's event has dealt with is nothing the crow wants.</summary>
    private static EMEVD.Event OtherEvent(uint id, IReadOnlyList<uint> nests, Func<uint, uint> told)
    {
        const sbyte DroppedInNest = -1;
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(SetFlag(SeenFlag, Off));
        foreach (var nest in nests)
            e.Instructions.Add(RunEvents.Make(3, 14, DroppedInNest, nest));
        e.Instructions.Add(If(Main, DroppedInNest));
        e.Instructions.Add(RunEvents.Make(1001, 0, Rest));
        e.Instructions.Add(RunEvents.Make(1003, 1, (byte)1, On, EventFlagType, SeenFlag));
        e.Instructions.Add(SetFlag(told(NotWanted), On));
        e.Instructions.Add(RunEvents.Make(1000, 4, Restart));
        return e;
    }

    private static EMEVD.Instruction If(sbyte group, sbyte holds) => RunEvents.Make(0, 0, group, Pass, holds);
    private static EMEVD.Instruction SetFlag(uint flag, byte state) => RunEvents.Make(2003, 66, EventFlagType, flag, state);

    /// <summary>Seconds after which a drop is off the record (seven frames), and too few to leave a second item in.</summary>
    private const float Rest = 0.5f;

    /// <summary>
    /// Adds the boxes bags are moved from (one around each nest DS3's script lists) and the place they go to, once the
    /// map's regions are in. Returns how many nests have one.
    /// </summary>
    public static int AddPlaces(MSBE msb, List list, Func<int, long> entity)
    {
        msb.Regions.Others.RemoveAll(r => r.EntityID >= FirstNestBox && r.EntityID <= PitEntity);
        if (!list.Any)
            return 0;
        int region = msb.Regions.GetEntries().Select(r => r.RegionID).DefaultIfEmpty(-1).Max() + 1, placed = 0;
        for (int i = 0; i < list.Nests.Count; i++)
        {
            var number = entity(list.Nests[i]);
            if (msb.Regions.GetEntries().FirstOrDefault(r => r.EntityID == number) is not { } nest || Around(nest.Shape) is not var (width, height, drop))
                continue;
            var at = nest.Position - new Vector3(0, drop, 0);
            msb.Regions.Others.Add(Box($"DarkSign crow nest {i}", FirstNestBox + (uint)i, at, nest.Rotation, width, height, region++));
            if (placed++ == 0)
                msb.Regions.Others.Add(Box("DarkSign crow pit", PitEntity, at - new Vector3(0, PitDepth, 0), nest.Rotation, width, height, region++));
        }
        return placed;
    }

    /// <summary>The square box around a nest's shape: its side, its height, and how far its floor lies below the shape's own point.</summary>
    private static (float Side, float Height, float Drop)? Around(MSB.Shape? shape) => shape switch
    {
        MSB.Shape.Cylinder c => (c.Radius * 2, c.Height, 0),
        MSB.Shape.Box b => (MathF.Max(b.Width, b.Depth), b.Height, 0),
        MSB.Shape.Sphere s => (s.Radius * 2, s.Radius * 2, s.Radius),
        _ => null,
    };

    private static MSBE.Region.Other Box(string name, uint entity, Vector3 at, Vector3 turn, float side, float height, int region) => new()
    {
        Name = name,
        Shape = new MSB.Shape.Box(side, side, height),
        Position = at,
        Rotation = turn,
        RegionID = region,
        MapStudioLayer = 0xFFFFFFFF,
        MapID = -1,
        UnkE08 = 255,
        UnkS04 = 0,
        UnkS0C = -1,
        EntityID = entity,
    };
}
