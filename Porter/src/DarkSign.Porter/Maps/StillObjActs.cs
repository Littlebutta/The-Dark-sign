using System.Collections.Concurrent;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's object actions on an object that stays still: the player does something at it, the object itself has no
/// animation. In DS3 these are the three pools of wax in the Grand Archives (ObjActParam 341020 and 342100: prompt
/// 3411000, player animation 60410, object animation 0). Dipping the head puts SpEffect 4600 on the player for three
/// minutes, and event 13415430 lets the cursed hands that reach out of the shelves do nothing to whoever has it.
/// <para>
/// The port places an object action only for an asset that moves (<see cref="ObjectPort.PlaceObjActs"/>), and the move is
/// not in Elden Ring's player graph either: object actions keep DS3's animation number, which is Elden Ring's own for
/// every other one of DS3's. So these become what DS3's scripts write for the same kind of thing (m40 event 14005460,
/// sitting down at a place): wait for the prompt at the object, turn to it and play the move, set the action's flag.
/// The event is added to DS3's own script before anything reads it, so its prompt, its flag, its animation
/// (<see cref="PlayerEventAnims"/>) and what that animation casts are ported the way every script's are.
/// </para>
/// <para>
/// An action is used up once done, in both games, until a script makes it ready again ("Set ObjAct State" 2005[06]); the
/// pools' event 13415420 does that five seconds later. One no script makes ready again ends with its flag on.
/// </para>
/// </summary>
public static class StillObjActs
{
    /// <summary>One object action the map got no ObjAct for.</summary>
    /// <param name="Object">Entity number of the object, 0 when it has none.</param>
    /// <param name="Row">DS3 ObjActParam row.</param>
    /// <param name="OneState">DS3's state type 0: a thing used or pulled, not a door or a chest with a state of its own.</param>
    /// <param name="Prompt">DS3 ActionButtonParam row.</param>
    /// <param name="Move">The player's animation.</param>
    /// <param name="Asks">Whether it asks for a key, an effect or a side.</param>
    public sealed record Act(string Part, int Object, int Row, int Flag, bool OneState, int Prompt = 0, int Move = 0, bool Asks = false)
    {
        /// <summary>Why it can't be written as an event, or null.</summary>
        public string? Problem => !OneState ? "a door or chest" : Object <= 0 ? "the object has no entity number"
            : Prompt <= 0 || Move <= 0 ? $"ObjActParam {Row} has no prompt or no player animation" : Asks ? "it asks for a key" : null;
    }

    private const int Player = 10000;
    private const byte On = 1, Yes = 1, End = 0, Restart = 1, EventFlagType = 0;

    private static readonly ConcurrentDictionary<MapId, IReadOnlyList<Act>> _acts = [];

    /// <summary>What <see cref="ObjectPort.PlaceObjActs"/> left out of a DS3 map in this run.</summary>
    public static void Set(MapId ds3Map, IReadOnlyList<Act> acts) => _acts[ds3Map] = acts;

    public static void Clear() => _acts.Clear();

    /// <summary>The act with its row's prompt, move and requirement.</summary>
    public static Act WithRow(Act act, PARAM ds3ObjActs) => ds3ObjActs[act.Row] is not { } row ? act : act with
    {
        Prompt = PeopleArmour.Cell(row, "actionButtonParamId"),
        Move = PeopleArmour.Cell(row, "playerAnimId"),
        Asks = PeopleArmour.Cell(row, "spQualifiedType") != 0 || PeopleArmour.Cell(row, "spQualifiedType2") != 0,
    };

    /// <summary>Adds the events of a DS3 map's still object actions to its DS3 script; the line for the log ("" when it has none).</summary>
    public static string AddTo(EMEVD ds3Script, MapId ds3Map) =>
        _acts.TryGetValue(ds3Map, out var acts) && acts.Count > 0 ? $"{ds3Map}: {AddTo(ds3Script, ds3Map, acts)}" : "";

    /// <inheritdoc cref="AddTo(EMEVD, MapId)"/>
    public static string AddTo(EMEVD ds3Script, MapId ds3Map, IReadOnlyList<Act> acts)
    {
        var constructor = ds3Script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            return $"FAIL {acts.Count} object actions at things that stay still left out: DS3's script has no event 0";
        var used = ds3Script.Events.Select(e => e.ID).ToHashSet();
        long next = ds3Map.Ds3FlagBase + FirstEvent;
        var done = new List<string>();
        var left = new List<string>();
        foreach (var act in acts)
        {
            if (act.Problem is { } problem)
            {
                left.Add($"{act.Part} ({problem})");
                continue;
            }
            while (used.Contains(next))
                next++;
            if (next >= ds3Map.Ds3FlagBase + FirstEvent + MaxEvents)
            {
                left.Add($"{act.Part} (no event number free)");
                continue;
            }
            bool again = MadeReady(ds3Script, act.Object, act.Row);
            var e = new EMEVD.Event(next++, again ? EMEVD.Event.RestBehaviorType.Restart : EMEVD.Event.RestBehaviorType.Default);
            if (!again && act.Flag > 0)
                e.Instructions.Add(RunEvents.Make(1003, 2, End, On, EventFlagType, act.Flag)); // END if it was used before
            e.Instructions.Add(RunEvents.Make(3, 24, (sbyte)0, act.Prompt, act.Object));       // IF Action Button in Area
            e.Instructions.Add(RunEvents.Make(2004, 14, Player, act.Object, act.Move, Yes));   // Rotate Character: face it, play the move, wait
            if (act.Flag > 0)
                e.Instructions.Add(RunEvents.Make(2003, 2, act.Flag, On));                     // Set Event Flag
            if (again)
                e.Instructions.Add(RunEvents.Make(1000, 4, Restart));
            ds3Script.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));
            done.Add($"{act.Part} (event {e.ID}, move {act.Move}{(again ? "" : ", once")})");
        }
        return $"{done.Count} object actions at things that stay still are events" + (done.Count > 0 ? $": {string.Join(", ", done)}" : "")
               + (left.Count > 0 ? $"; left out: {string.Join(", ", left)}" : "");
    }

    /// <summary>Numbers of the events added, counted from the DS3 map's first flag. No DS3 script has or names one from 5026 to 5099.</summary>
    public const int FirstEvent = 5060, MaxEvents = 30;

    /// <summary>
    /// Whether the script makes an object's action ready again: a "Set ObjAct State" (2005[06]: object, row or -1 for all,
    /// state) with state 1, written out or with numbers the event is handed when it is started (2000[00]: slot, event, numbers).
    /// </summary>
    internal static bool MadeReady(EMEVD ds3Script, int entity, int row)
    {
        foreach (var e in ds3Script.Events)
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var line = e.Instructions[k];
                if (line.Bank != 2005 || line.ID != 6 || line.ArgData.Length < 9)
                    continue;
                var handed = e.Parameters.Where(p => p.InstructionIndex == k).ToList();
                if (handed.Count == 0)
                {
                    if (Fits(line.ArgData))
                        return true;
                    continue;
                }
                foreach (var start in ds3Script.Events.SelectMany(s => s.Instructions).Where(i => i.Bank == 2000 && i.ID == 0
                             && i.ArgData.Length >= 8 && BitConverter.ToUInt32(i.ArgData, 4) == e.ID))
                {
                    var args = (byte[])line.ArgData.Clone();
                    foreach (var p in handed.Where(p => 8 + p.SourceStartByte + p.ByteCount <= start.ArgData.Length && p.TargetStartByte + p.ByteCount <= args.Length))
                        Array.Copy(start.ArgData, (int)(8 + p.SourceStartByte), args, (int)p.TargetStartByte, p.ByteCount);
                    if (Fits(args))
                        return true;
                }
            }
        return false;

        bool Fits(byte[] args) => BitConverter.ToInt32(args, 0) == entity && BitConverter.ToInt32(args, 4) is var r && (r == row || r == -1) && args[8] == On;
    }
}
