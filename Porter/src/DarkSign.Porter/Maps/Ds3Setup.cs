using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's new-game setup in Elden Ring. DS3's common.emevd event 50 (which the game starts on every load, like event 0)
/// starts the events that put a new game's flags in their first state; event 700 among them sets 50006020 ("the Fire
/// Keeper has no eyes yet"), 9215, 70000125/128/129, the class flags 74000587/74000465, 50006162/163, 73501010-50 and
/// the game cycle flags 50-56, once per save (guarded by its own event flag). The port only carried the common_func
/// events the maps start, so none of these flags was ever on: Firelink's music event 14005450 read 50006020 off as
/// "eyes given" and played the Fire Keeper's theme instead of the shrine's (Devin's 2026-11-20 playtest, read from
/// m40's talk and event scripts and the mod's flag table on his PC).
/// <para>Every event DS3's event 50 starts that only sets flags (no waits, warps, items or cutscenes; no values passed
/// in) is converted with the maps' flag table and added to Elden Ring's common.emevd at <see cref="FirstEventId"/>+,
/// started from event 0. An event that runs once per save in DS3 (an "END IF this event's flag is on" guard) gets a
/// saved flag of its own instead (<see cref="FirstDoneFlag"/>+, JortPob's saved range), set as it starts, because the
/// event-ID flag of a ported event isn't known to be saved.</para>
/// </summary>
public static class Ds3Setup
{
    public const string Ds3Common = "/event/common.emevd.dcx";
    /// <summary>DS3's common event that starts the setup events on every load.</summary>
    public const long LoadEvent = 50;
    public const uint FirstEventId = RunEvents.FlagBlock + 1103;
    public const int MaxEvents = 7; // 1103-1109: 1110+ are the bonfire travel events
    /// <summary>Saved flags (JortPob's 0-999) that stand for "this setup event has run in this save".</summary>
    public const uint FirstDoneFlag = RunEvents.FlagBlock + 150;

    /// <summary>The DS3 events <see cref="LoadEvent"/> starts that only set flags, in the order it starts them.</summary>
    public static List<EMEVD.Event> SetupEvents(EMEVD ds3Common)
    {
        var byId = ds3Common.Events.GroupBy(e => e.ID).ToDictionary(g => g.Key, g => g.First());
        if (!byId.TryGetValue(LoadEvent, out var load))
            return [];
        var result = new List<EMEVD.Event>();
        foreach (var ins in load.Instructions.Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8))
        {
            long id = BitConverter.ToUInt32(ins.ArgData, 4);
            if (byId.TryGetValue(id, out var e) && IsSetup(e) && result.All(r => r.ID != id))
                result.Add(e);
        }
        return result;
    }

    /// <summary>
    /// Only flags: Set Event Flag lines (at least one), conditions on flags, class, game cycle, gender or world type,
    /// and flow (skips, ends, gotos, condition groups; no waits); nothing passed in. DS3's 2004[60] "Set Character Remaining Yoel Levels" is let
    /// through (it has no Elden Ring form and becomes a no-op).
    /// </summary>
    public static bool IsSetup(EMEVD.Event e)
    {
        if (e.Parameters.Count > 0 || !e.Instructions.Any(i => i.Bank == 2003 && i.ID is 2 or 22 or 62 or 63))
            return false;
        foreach (var i in e.Instructions)
        {
            bool ok = i.Bank switch
            {
                0 => true,                                   // condition groups
                1000 => i.ID is not (0 or 9),                // skips, ends and gotos; not waits (0: condition group, 9: network)
                1003 => i.ID != 0,                           // skip/end/goto on a flag or world type; not WAIT For Event Flag
                3 => i.ID is 0 or 1 or 17 or 26 or 30,      // IF flag, flag range, game cycle, not own world, gender (ds3-common)
                4 => i.ID == 11,                             // IF Player's Class
                2003 => i.ID is 2 or 22 or 62 or 63,         // DS3's Set Event Flag, Batch Set, and their network-connected forms
                2004 => i.ID == 60,                          // Yoel levels
                _ => false,
            };
            // A condition into the main group (0) waits for it.
            if (!ok || i.Bank is 0 or 3 or 4 && i.ArgData.Length > 0 && i.ArgData[0] == 0)
                return false;
        }
        return true;
    }

    /// <summary>Whether a DS3 line is "END IF this event's own flag is on" (1003[02], flag type 2): once per save.</summary>
    public static bool IsOwnFlagGuard(EMEVD.Instruction i) =>
        i.Bank == 1003 && i.ID == 2 && i.ArgData.Length >= 3 && i.ArgData[2] == 2;

    /// <summary>
    /// Adds the converted setup events to Elden Ring's common.emevd and starts them from event 0. Returns the report
    /// line. <paramref name="port"/> converts with the maps' flag table.
    /// </summary>
    /// <param name="owned">See <see cref="AddEngineRules"/>.</param>
    public static string AddTo(EMEVD common, EMEVD ds3Common, EventPort port, IReadOnlyList<long>? owned = null)
    {
        // Its range lines keep their flags one after another (EventPort.PlaceRanges; the events step placed them too).
        port.LearnRanges(ds3Common);
        common.Events.RemoveAll(e => IsOurs(e.ID));
        foreach (var c in common.Events.Where(e => e.ID == 0))
            c.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsOurs(BitConverter.ToUInt32(i.ArgData, 4)));
        var setup = SetupEvents(ds3Common);
        if (setup.Count == 0)
            return "DS3 setup: no flag-only events started by DS3's common event 50";
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            common.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        var added = new List<string>();
        var left = new List<string>();
        int n = 0;
        foreach (var e in setup)
        {
            if (n >= MaxEvents)
            {
                left.Add($"{e.ID} (no event number left)");
                continue;
            }
            uint id = FirstEventId + (uint)n, done = FirstDoneFlag + (uint)n;
            // Here the event has a number of its own, so the flag DS3 turns on as it ends (its own number) needs a line.
            // Other scripts ask it as "the new game is set up": without 700, Yuria (14005520) never moved into Firelink.
            // It comes before the once-per-save guard, so a save made before this line gets it too.
            var ds3Event = new EMEVD.Event(e.ID, e.RestBehavior);
            ds3Event.Instructions.Add(new EMEVD.Instruction(2003, 2, [(uint)e.ID, (byte)1]));
            ds3Event.Instructions.AddRange(e.Instructions);
            var source = new EMEVD(EMEVD.Game.DarkSouls3);
            source.Events.Add(ds3Event);
            var converted = port.Convert(source, common.Format, _ => id).Events.FirstOrDefault();
            if (converted is null)
            {
                left.Add($"{e.ID} (a line has no Elden Ring form)");
                continue;
            }
            bool once = e.Instructions.Any(IsOwnFlagGuard);
            if (once)
            {
                // The event's own-flag guard becomes a saved flag of ours: end if it is on, else turn it on and go on.
                for (int i = 0; i < ds3Event.Instructions.Count; i++)
                    if (IsOwnFlagGuard(ds3Event.Instructions[i]))
                        converted.Instructions[i] = EventPort.NoOp();
                converted.Instructions.InsertRange(1, [EndIfFlagOn(done), SetFlag(done)]);
            }
            common.Events.Add(converted);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, id, 0u));
            added.Add($"{e.ID} -> {id}" + (once ? $" (once per save, flag {done})" : ""));
            n++;
        }
        var rules = AddEngineRules(common, constructor, port, owned ?? []);
        return $"DS3 setup: {added.Count} of DS3's new-game events added to common.emevd ({string.Join(", ", added)})"
               + (left.Count > 0 ? $"; left out: {string.Join(", ", left)}" : "") + "; " + rules;
    }

    /// <summary>
    /// DS3 event flags its engine turns on from the game's own state, which no DS3 script or talk script sets, with
    /// the DS3 flags whose being on stands for that state.
    /// <para>
    /// 131: "Firelink's bonfire is kindled" (the coiled sword is in, travel is open). The Fire Keeper's greeting
    /// (t400120 group 0x7FFFFFF6 state 4) gives the "produce the coiled sword" speech while it is off and her normal
    /// greeting and menu once it is on; Firelink's bonfire menu offers travel only with it (t400000), and Firelink's
    /// fog walls (14005102/14005103) wait for it. Ported, nothing ever turned it on, so she asked for the coiled sword
    /// for ever (1.0.931 playtest, read from DS3's and the mod's talk and event scripts on Devin's PC, 2026-12-05).
    /// DS3 kindles that bonfire as the sword goes in (14005101 sets 14000101) and registers it lit as 14000000.
    /// DS3's own rule for 131 is "the player has stood on the High Wall" (<see cref="VisitedMaps"/>, found 2026-12-25 and
    /// ported as well); this one stays because here Firelink is where a DS3 run begins and its travel has to open there.
    /// </para>
    /// </summary>
    public static readonly IReadOnlyDictionary<long, long[]> EngineRules = new Dictionary<long, long[]>
    {
        [131] = [14000000, 14000101],
    };

    /// <summary>
    /// The flags by which DS3's program tells the scripts that the player owns an expansion, and a map of each. Without
    /// 6951 Gael never kneels in the Cathedral (common event 9020 readies flag 73500300, which 13505750 waits for), so
    /// no way led into the Painted World; without 6952 no bonfire appears at the Kiln (14100511) or in Friede's room
    /// (14500161, 14505160), so none led to the Dreg Heap. Nothing in Elden Ring sets them.
    /// </summary>
    public static readonly IReadOnlyList<(long Flag, MapId Map)> Expansions = [(6951, new(45, 0, 0, 0)), (6952, new(50, 0, 0, 0))];

    /// <summary>
    /// 14000100, "the opening in the coffin has played", which a DS3 run skips (<see cref="EventPort.NotHere"/>). DS3's
    /// common event 50 takes an ended game with it off for the start of the next journey and removes about 60 key items,
    /// ashes and cinders. After an ending the ported player keeps the world as it is, so the items have to stay as well.
    /// </summary>
    public const long OpeningSeen = 14000100;

    /// <summary>The first event number of the <see cref="EngineRules"/> events (one each).</summary>
    public const uint FirstRuleEventId = RunEvents.FlagBlock + 3900;

    /// <summary>
    /// One event per <see cref="EngineRules"/> flag, written as a DS3 event (wait until any of its source flags is on,
    /// then turn it on) and converted with the maps' flag table, so every flag lands where the ported scripts read it.
    /// Started from event 0 on every load.
    /// </summary>
    /// <param name="owned">The <see cref="Expansions"/> flags to turn on on every load: those whose maps this build has.</param>
    public static string AddEngineRules(EMEVD common, EMEVD.Event constructor, EventPort port, IReadOnlyList<long> owned)
    {
        bool Ours(long id) => id >= FirstRuleEventId && id < FirstRuleEventId + 10;
        common.Events.RemoveAll(e => Ours(e.ID));
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && Ours(BitConverter.ToUInt32(i.ArgData, 4)));
        var done = new List<string>();
        uint id = FirstRuleEventId;
        foreach (var (flag, sources) in EngineRules)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
            foreach (var from in sources)
                e.Instructions.Add(new EMEVD.Instruction(3, 0, [(sbyte)-1, (byte)1, (byte)0, (uint)from]));   // IF Event Flag (OR 1, on)
            e.Instructions.Add(new EMEVD.Instruction(0, 0, [(sbyte)0, (byte)1, (sbyte)-1]));                    // IF Condition Group (MAIN, OR 1)
            e.Instructions.Add(new EMEVD.Instruction(2003, 2, [(uint)flag, (byte)1]));                           // Set Event Flag (on)
            var source = new EMEVD(EMEVD.Game.DarkSouls3);
            source.Events.Add(e);
            uint eventId = id;
            if (port.Convert(source, common.Format, _ => eventId).Events.FirstOrDefault() is not { } converted)
            {
                done.Add($"{flag}: not converted");
                continue;
            }
            common.Events.Add(converted);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, id, 0u));
            done.Add($"{flag} on once {string.Join(" or ", sources)} is on (event {id})");
            id++;
        }
        var on = new EMEVD.Event(AlwaysOnEventId, EMEVD.Event.RestBehaviorType.Default);
        on.Instructions.AddRange(owned.Append(OpeningSeen).Select(flag => new EMEVD.Instruction(2003, 2, [(uint)flag, (byte)1])));   // Set Event Flag (on)
        var always = new EMEVD(EMEVD.Game.DarkSouls3);
        always.Events.Add(on);
        common.Events.Add(port.Convert(always, common.Format, _ => AlwaysOnEventId).Events.Single());
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, AlwaysOnEventId, 0u));
        done.Add($"{OpeningSeen} on from the start (event {AlwaysOnEventId})");
        done.Add($"expansions owned: {(owned.Count > 0 ? $"{string.Join(" and ", owned)} on" : "none (no map of theirs), so the ways into them stay shut")}");
        // Yoel's draws: his talk script turns the pulse on as he draws out a level (TalkPort); add one, turn it off.
        var count = new EMEVD.Event(YoelCountEventId, EMEVD.Event.RestBehaviorType.Default);
        count.Instructions.AddRange([
            RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, EventPort.YoelDrawPulse),                           // IF Event Flag (MAIN, on)
            RunEvents.Make(2003, 31, EventPort.YoelDrawnFlag, EventPort.YoelDrawnBits, (uint)EventPort.YoelLevels5), // Increment Event Value (max 5)
            RunEvents.Make(2003, 66, (byte)0, EventPort.YoelDrawPulse, (byte)0),                                  // Set Event Flag (off)
            RunEvents.Make(1000, 4, (byte)1)]);                                                                   // END (restart)
        common.Events.Add(count);
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, YoelCountEventId, 0u));
        done.Add($"Yoel's levels drawn counted in {EventPort.YoelDrawnFlag}+{EventPort.YoelDrawnBits} bits (event {YoelCountEventId})");
        return $"engine flags: {string.Join(", ", done)}";
    }

    /// <summary>The event that turns the <see cref="Expansions"/> flags and <see cref="OpeningSeen"/> on at every load.</summary>
    public const uint AlwaysOnEventId = FirstRuleEventId + 8;

    /// <summary>The event that counts Yoel's draws (<see cref="EventPort.YoelDrawnFlag"/>); last of the rule events' ten.</summary>
    public const uint YoelCountEventId = FirstRuleEventId + 9;

    private static bool IsOurs(long id) => id >= FirstEventId && id < FirstEventId + MaxEvents;

    private static EMEVD.Instruction EndIfFlagOn(uint flag) => RunEvents.Make(1003, 2, (byte)0, (byte)1, (byte)0, flag);
    private static EMEVD.Instruction SetFlag(uint flag) => RunEvents.Make(2003, 66, (byte)0, flag, (byte)1);
}
