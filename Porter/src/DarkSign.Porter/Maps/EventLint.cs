using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Event script patterns Elden Ring runs differently from what the lines say.
/// <para>A wait (WAIT Fixed Time, WAIT For Event Flag, ...) evaluates the main condition group, and the conditions an
/// event gathered in its other groups before it are dropped: a group used after such a wait is empty, and an empty
/// group passes at once. Read from the game 2026-12-22: the co-op waves' "every slot is dead" group with a one-second
/// wait before its check ended each wave as it began; with the wait moved before the slots, the wave held until its
/// enemy died. None of Elden Ring's own 4156 events (common, common_func, 440 map scripts) waits there.</para>
/// </summary>
public static class EventLint
{
    /// <summary>Lines that wait (and so evaluate the main group): WAIT For Condition Group State, every WAIT of bank
    /// 1001 (fixed and random times, time of day), WAIT For Event Flag, WAIT For Asset Destroyed.</summary>
    public static bool IsWait(EMEVD.Instruction i) => i.Bank == 1001 || (i.Bank, i.ID) is (1000, 0) or (1003, 0) or (1005, 0);

    /// <summary>
    /// Each use of a condition group (IF Condition Group, 0[00]) that comes after a wait which itself came after the
    /// group's last condition. Lines are read in order; skips aren't followed (a branch that both waits and doesn't is
    /// reported, which is still worth a look).
    /// </summary>
    public static IEnumerable<string> ConditionsLostToWaits(EMEVD.Event e)
    {
        var ins = e.Instructions;
        var lastCondition = new Dictionary<sbyte, int>();
        int lastWait = -1;
        for (int k = 0; k < ins.Count; k++)
        {
            var i = ins[k];
            if (i is { Bank: 0, ID: 0 } && i.ArgData.Length >= 3 && lastCondition.TryGetValue((sbyte)i.ArgData[2], out int at) && lastWait > at)
                yield return $"event {e.ID}: group {(sbyte)i.ArgData[2]} gets its conditions by line {at}, line {lastWait} waits "
                             + $"({i.Bank}[{i.ID}] uses it at line {k}): Elden Ring drops them at the wait";
            if (IsWait(i))
                lastWait = k;
            if (i.Bank < 1000 && i.ArgData.Length > 0 && (sbyte)i.ArgData[0] != 0)
                lastCondition[(sbyte)i.ArgData[0]] = k;
        }
    }

    /// <summary><see cref="ConditionsLostToWaits"/> over a whole script.</summary>
    public static List<string> ConditionsLostToWaits(EMEVD script) => script.Events.SelectMany(ConditionsLostToWaits).ToList();

    /// <summary>
    /// Start values an event writes past the end of one of its lines: the game copies them there all the same, over the
    /// next line's values. None of Elden Ring's or DS3's own scripts has one; the port did where it put a shorter line in
    /// a line's place and kept the values (Wolnir's bracelets, spawned from the F1 menu).
    /// </summary>
    public static List<string> ValuesPastTheLine(EMEVD script) =>
        (from e in script.Events
         from p in e.Parameters
         where p.InstructionIndex < 0 || p.InstructionIndex >= e.Instructions.Count
               || p.TargetStartByte + p.ByteCount > e.Instructions[(int)p.InstructionIndex].ArgData.Length
         select $"event {e.ID} line {p.InstructionIndex}").Distinct().ToList();
}
