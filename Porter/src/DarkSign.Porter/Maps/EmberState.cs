using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's embered state: 30% more health, embers over the body, and a world that summon signs and invaders come to, from
/// the use of an Ember or the fall of a boss until death.
/// <para>In DS3 the program does this, not the data: an Ember's effect only says "become a Lord of Cinder" (SpEffect 3290
/// to 3298, state 277), and from then on the program holds SpEffect 490 on the player (1.15.2, +0x720e40: the effects it
/// turns on and off by itself, 489 to 501). DS3's scripts ask for that effect: every NPC summon sign (20005700) and nearly
/// every NPC invasion (20005750) waits for it. Elden Ring's program does the same for a Rune Arc instead, so the ported
/// Ember healed the player, showed its flames and left nothing behind, and no sign would ever have appeared.</para>
/// <para>So a saved flag remembers the state, and events in common.emevd hold the ported effect on the player by it. They
/// run in every map: an Ember works the same in the Lands Between.</para>
/// </summary>
public static class EmberState
{
    /// <summary>DS3's Ember (EquipParamGoods), and the effect DS3's program holds on an embered player.</summary>
    public const int Ds3Goods = 500, Ds3Effect = 490;

    /// <summary>On while the player is embered (saved).</summary>
    public const uint Flag = RunEvents.FlagBlock + 120;

    public const uint UsedEvent = RunEvents.FlagBlock + 3010, HoldEvent = UsedEvent + 1, DeathEvent = UsedEvent + 2,
        ClearEvent = UsedEvent + 3, BossEvent = UsedEvent + 4;

    private const uint Player = 10000;
    private const byte On = 1, Off = 0, Alive = 0, Dead = 1, End = 0, Restart = 1;
    private const sbyte Main = 0, And = 1, Or = -1;

    /// <summary>
    /// The effects an item puts on the player one after another (each names the next in replaceSpEffectId): any of them
    /// says it was just used. DS3's Ember takes nine, 0.95 seconds in all.
    /// </summary>
    public static List<int> Chain(PARAM? goods, PARAM? effects, int item)
    {
        var chain = new List<int>();
        int at = goods?[item] is { } row ? ParamDefaults.Int(row, "refId_default") : -1;
        while (at > 0 && !chain.Contains(at) && effects?[at] is { } effect)
        {
            chain.Add(at);
            at = ParamDefaults.Int(effect, "replaceSpEffectId");
        }
        return chain;
    }

    /// <param name="used">The effects of the ported Ember (<see cref="Chain"/>).</param>
    /// <param name="effect">The Elden Ring row of <see cref="Ds3Effect"/>.</param>
    /// <param name="bosses">The flags DS3's bosses set when they fall: a boss's end embers the player too.</param>
    /// <returns>The report line.</returns>
    public static string AddTo(EMEVD common, IReadOnlyList<int> used, long? effect, IEnumerable<uint> bosses)
    {
        common.Events.RemoveAll(e => IsOurs(e.ID));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            common.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsOurs(BitConverter.ToUInt32(i.ArgData, 4)));
        if (effect is not (> 0 and <= int.MaxValue))
            return $"embered: DS3's effect {Ds3Effect} has no row here, so an Ember only heals, and DS3's summon signs and invaders never come";
        int held = (int)effect;

        var gain = new List<EMEVD.Instruction>();
        gain.AddRange(used.Select(id => HasEffect(Or, id, On)));
        gain.Add(Passes(Or));
        gain.Add(SetFlag(On));
        gain.Add(Wait(1));
        gain.Add(RunEvents.Make(1000, 4, Restart));
        if (used.Count > 0)
            Add(UsedEvent, gain);
        Add(HoldEvent,
        [
            IfFlag(And, On), PlayerIs(And, Alive), HasEffect(And, held, Off), Passes(And),
            RunEvents.Make(2004, 8, Player, held), Wait(0.5f), RunEvents.Make(1000, 4, Restart),
        ]);
        Add(DeathEvent, [PlayerIs(Main, Dead), SetFlag(Off), Wait(1), RunEvents.Make(1000, 4, Restart)]);
        Add(ClearEvent,
        [
            IfFlag(And, Off), HasEffect(And, held, On), Passes(And),
            RunEvents.Make(2004, 21, Player, held), Wait(0.5f), RunEvents.Make(1000, 4, Restart),
        ]);

        // One slot per boss: nothing when it was already dead at the load, else the state when it falls. A slot's own flag is
        // the event's number plus the slot, so the numbers behind BossEvent (up to +3099 of the block) stay unused.
        var flags = bosses.Where(f => f > 0).Distinct().ToList();
        if (flags.Count > 0)
        {
            var fell = new EMEVD.Event(BossEvent, EMEVD.Event.RestBehaviorType.Default);
            fell.Instructions.Add(RunEvents.Make(1003, 2, End, On, (byte)0, 0u));
            fell.Instructions.Add(RunEvents.Make(3, 0, Main, On, (byte)0, 0u));
            fell.Instructions.Add(SetFlag(On));
            fell.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
            fell.Parameters.Add(new EMEVD.Parameter(1, 4, 0, 4));
            common.Events.Add(fell);
            for (int slot = 0; slot < flags.Count; slot++)
                constructor.Instructions.Add(RunEvents.Make(2000, 0, slot, BossEvent, flags[slot]));
        }
        return $"embered: flag {Flag} holds DS3's effect {Ds3Effect} ({held}) on the player from "
            + (used.Count > 0 ? $"an Ember ({string.Join(" ", used)})" : "(the Ember isn't ported)") + $" or one of {flags.Count} bosses' ends until death";

        void Add(uint id, IEnumerable<EMEVD.Instruction> lines)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.AddRange(lines);
            common.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, id, 0u));
        }
    }

    private static bool IsOurs(long id) => id is >= UsedEvent and <= BossEvent;

    private static EMEVD.Instruction IfFlag(sbyte group, byte state) => RunEvents.Make(3, 0, group, state, (byte)0, Flag);
    private static EMEVD.Instruction SetFlag(byte state) => RunEvents.Make(2003, 66, (byte)0, Flag, state);
    private static EMEVD.Instruction PlayerIs(sbyte group, byte life) => RunEvents.Make(4, 0, group, Player, life, (sbyte)0, 1f);
    private static EMEVD.Instruction HasEffect(sbyte group, int effect, byte has) => RunEvents.Make(4, 5, group, Player, effect, has, (sbyte)0, 1f);
    private static EMEVD.Instruction Passes(sbyte group) => RunEvents.Make(0, 0, Main, On, group);
    private static EMEVD.Instruction Wait(float seconds) => RunEvents.Make(1001, 0, seconds);
}
