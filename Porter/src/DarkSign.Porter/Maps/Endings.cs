using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// What comes after a DS3 ending. DS3's Kiln script plays the ending, turns one of the flags 20 to 23 on and stops, with
/// the player held in the last pose, unable to die and the screen darkened (SpEffects 4900 to 4902). Its program sees the
/// flag, turns it off, runs the credits and puts the player back in Firelink Shrine. Elden Ring's program does the same
/// with its own flags 20 to 24 (CS::MoveMapStep::_CheckEndingRequest, 2.7.2 +0xafb7e0), but with Elden Ring's credits and
/// its next journey, which would start the wrong game over; the ported flags are others, so nothing happened at all.
/// <para>Here a common event does the program's part without the credits: it frees the player and asks for the warp to
/// Firelink Shrine that the F1 menu has too.</para>
/// </summary>
public static class Endings
{
    public const uint EventId = RunEvents.FlagBlock + 3950;

    /// <summary>To Link the First Flame, The End of Fire, and the Fire Keeper's two ways out.</summary>
    public static readonly IReadOnlyList<long> Flags = [20, 21, 22, 23];

    /// <summary>What the Kiln's script leaves on the player: the held pose, no control, the darkened screen.</summary>
    private static readonly int[] Held = [4900, 4901, 4902];

    private const int Player = 10000;

    /// <summary>Adds (or replaces) the event in Elden Ring's common.emevd, started from event 0. Returns the report line.</summary>
    /// <param name="home">The warp to Firelink Shrine (<see cref="RunEvents.AddWarps"/>); null when that map isn't in the build.</param>
    public static string AddTo(EMEVD common, EventPort port, RunEvents.Warp? home)
    {
        common.Events.RemoveAll(e => e.ID == EventId);
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0) ?? throw new InvalidDataException("common.emevd has no event 0");
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && BitConverter.ToUInt32(i.ArgData, 4) == EventId);
        if (home is null)
            return "endings: Firelink Shrine isn't in this build, so an ending leaves the player at the Kiln";
        var e = new EMEVD.Event(EventId, EMEVD.Event.RestBehaviorType.Default);
        foreach (var flag in Flags)
            e.Instructions.Add(new EMEVD.Instruction(3, 0, [(sbyte)-1, (byte)1, (byte)0, (uint)flag]));   // IF Event Flag (OR 1, on)
        e.Instructions.Add(new EMEVD.Instruction(0, 0, [(sbyte)0, (byte)1, (sbyte)-1]));                    // IF Condition Group (MAIN, OR 1)
        foreach (var flag in Flags)
            e.Instructions.Add(new EMEVD.Instruction(2003, 2, [(uint)flag, (byte)0]));                      // Set Event Flag (off), as the program does
        foreach (var effect in Held)
            e.Instructions.Add(new EMEVD.Instruction(2004, 21, [Player, effect]));                          // Clear SpEffect
        e.Instructions.Add(new EMEVD.Instruction(2004, 12, [Player, (byte)0]));                             // Set Character Immortality (off)
        var source = new EMEVD(EMEVD.Game.DarkSouls3);
        source.Events.Add(e);
        if (port.Convert(source, common.Format, _ => EventId).Events.FirstOrDefault() is not { } converted)
            return "endings: not converted; an ending leaves the player at the Kiln";
        converted.Instructions.Add(RunEvents.Make(2003, 66, (byte)0, RunEvents.WarpRequestFlag(home.Index), (byte)1));
        converted.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));                                       // END (restart)
        common.Events.Add(converted);
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, EventId, 0u));
        return $"endings: each of DS3's {Flags.Count} takes the player back to Firelink Shrine ({home.Map})";
    }
}
