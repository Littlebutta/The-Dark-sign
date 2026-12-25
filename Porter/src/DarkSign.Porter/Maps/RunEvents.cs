using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The event script behind the F1 menu's "DS3 run" tab. The menu only sets an event flag; an event added to Elden
/// Ring's common.emevd sees it, marks the run as active and warps the player with the game's own WarpPlayer
/// instruction, so the warp goes through the normal map-loading path.
///
/// Flag IDs live in the block of the empty sea tile m60_39_29 at the bottom edge of the world (1039290000+), the way
/// JortPob allocates its global flags: the block exists in every save, and no vanilla event uses it. Within a block,
/// 0-999 are saved and 2000-2999 are reset when a map loads, per JortPob's flag layout.
/// </summary>
public static class RunEvents
{
    public const uint FlagBlock = 1039290000;

    /// <summary>On while the player is in a Dark Souls III run (saved).</summary>
    public const uint Ds3RunActive = FlagBlock + 100;

    /// <summary>Set by the F1 menu to start a DS3 run; the event turns it off again.</summary>
    public const uint StartDs3Request = FlagBlock + 2100;

    /// <summary>Set by the F1 menu to leave the run and go back to Elden Ring.</summary>
    public const uint LeaveDs3Request = FlagBlock + 2101;

    public const uint StartEventId = FlagBlock + 1100;
    public const uint LeaveEventId = FlagBlock + 1101;

    /// <summary>
    /// Saved: on from "Return to the Lands Between" (or the F1 leave) until the return map has loaded and the respawn
    /// point has been moved there. The warp's load restarts common.emevd, so the leave event can't do it after its warp.
    /// </summary>
    public const uint ReturnRespawnPending = FlagBlock + 102;

    /// <summary>Waits for <see cref="ReturnRespawnPending"/> and the return map, then sets the respawn point there.</summary>
    public const uint ReturnRespawnEventId = FlagBlock + 3100;

    /// <summary>Older builds' auto-start event (a start request on every load); removed from common by every build.</summary>
    public const uint AutoStartEventId = FlagBlock + 1102;

    /// <summary>Per-map warps (F1 menu, one button per ported map): request flag 2200+i, event 1200+i.</summary>
    public const int MaxWarps = 100;
    public static uint WarpRequestFlag(int index) => FlagBlock + 2200 + (uint)index;
    public static uint WarpEventId(int index) => FlagBlock + 1200 + (uint)index;
    private static bool IsWarpEvent(long id) => id >= FlagBlock + 1200 && id < FlagBlock + 1200 + MaxWarps;

    /// <summary>
    /// Whose event numbers of the run block are whose in common.emevd. Every feature takes out its whole range before it
    /// adds its events, so two that share numbers delete each other's (the Smithing Choice's were gone from every build:
    /// <see cref="UpgradeChoice.FirstEvent"/>). A new one gets a line here; the self-test compares them and port-maps
    /// reports an event nobody owns (<see cref="Unowned"/>).
    /// </summary>
    public static readonly IReadOnlyList<(string Owner, uint First, int Count)> CommonEvents =
    [
        ("run start and leave", StartEventId, 3),
        ("DS3 setup", Ds3Setup.FirstEventId, Ds3Setup.MaxEvents),
        ("bonfire travel", BonfireTravel.EventId(0), BonfireTravel.MaxDestinations),
        ("map warps", WarpEventId(0), MaxWarps),
        ("cutscene menu", CutsceneMenu.EventId(0), CutsceneMenu.MaxCutscenes),
        ("boss warps", BossArenas.EventId(0), BossArenas.MaxArenas),
        ("boss talks", BossArenas.TalkEventId(0), BossArenas.MaxArenas),
        ("cutscene plays", CutsceneMenu.PlayEventId(0), CutsceneMenu.MaxCutscenes),
        ("DS3 common events", Ds3Common.StartEventId, 2),
        ("embered", EmberState.UsedEvent, 5),
        ("respawn on return", ReturnRespawnEventId, 1),
        ("smithing choice", UpgradeChoice.FirstEvent, 2 + UpgradeChoice.MaxPairs),
        ("wave flows", WaveRosters.FlowEventId(0), BossArenas.MaxFights),
        ("Elden Ring wave warps", WaveRosters.ErWarpEventId(0), WaveRosters.MaxErWaves),
        ("Elden Ring wave arrivals", WaveRosters.ErArriveEventId(0), WaveRosters.MaxErWaves),
        ("Elden Ring wave flows", WaveRosters.ErFlowEventId(0), WaveRosters.MaxErWaves),
        ("boss arrivals", BossArenas.ArriveEventId(0), BossArenas.MaxArenas),
        ("show all people", PeopleShowAll.EventId(0), PeopleShowAll.MaxMaps),
        ("map states", FlagBlock + 3600, 260),
        ("DS3 setup rules", Ds3Setup.FirstRuleEventId, 10),
        ("visited maps", VisitedMaps.FirstEventId, VisitedMaps.MaxPlaces),
        ("after an ending", Endings.EventId, 1),
        ("Elden Ring boss warps", ErBossArenas.EventId(0), ErBossArenas.MaxArenas),
    ];

    /// <summary>The pairs of <see cref="CommonEvents"/> that share numbers (none, or the features break each other).</summary>
    public static List<string> SharedNumbers() =>
        CommonEvents.SelectMany((a, i) => CommonEvents.Skip(i + 1).Where(b => a.First < b.First + b.Count && b.First < a.First + a.Count)
            .Select(b => $"{a.Owner} and {b.Owner}")).ToList();

    /// <summary>The run block's events in a common.emevd that no line of <see cref="CommonEvents"/> covers.</summary>
    public static List<long> Unowned(EMEVD common) =>
        common.Events.Select(e => e.ID).Where(id => id >= FlagBlock && id < FlagBlock + 10000 && !CommonEvents.Any(r => id >= r.First && id < r.First + r.Count)).ToList();

    /// <param name="Arrive">Lines run just before the warp (<see cref="MapStates.Enter"/>: the state the map is entered in).</param>
    public sealed record Warp(MapId Map, uint EntityId, int Index, IReadOnlyList<EMEVD.Instruction>? Arrive = null);

    private const byte On = 1, Off = 0, EventFlagType = 0, EndRestart = 1;

    // Instruction layouts from DarkScript3's er-common.emedf.json. Built through Make, because SoulsFormats'
    // Instruction(int, int, uint layerMask, params object[]) overload would otherwise take a leading byte argument
    // as the layer mask and drop it from the arguments.
    public static EMEVD.Instruction Make(int bank, int id, params object[] args) => new(bank, id, args);

    /// <summary>IF Batch Event Flags (3[01]) holding while every flag of <paramref name="first"/>..<paramref name="last"/> is off.</summary>
    /// <remarks>Its second argument is not a flag state but a Logical Operation Type (DarkScript3's er-common.emedf.json:
    /// 0 All ON, 1 All OFF, 2 Not All OFF, 3 Not All ON). Writing the usual Off (0) there asks for every flag ON, which is
    /// how the co-op waves skipped their Normal block and every wave "ended" as it began (in game 2026-12-22).</remarks>
    public static EMEVD.Instruction IfAllFlagsOff(sbyte group, uint first, uint last) => Make(3, 1, group, AllOff, EventFlagType, first, last);

    /// <summary>3[01]'s Logical Operation Type for "every flag off".</summary>
    public const byte AllOff = 1;
    private static EMEVD.Instruction WaitForFlag(uint flag) => Make(1003, 0, On, EventFlagType, flag);
    private static EMEVD.Instruction SetFlag(uint flag, byte state) => Make(2003, 66, EventFlagType, flag, state);
    // The last argument is the area-name popup's message ID: 0 (er-common.emedf's default, and what vanilla warps pass)
    // shows none; -1 would ask for message -1.
    private static EMEVD.Instruction WarpPlayer(MapId map, uint entity) =>
        Make(2003, 14, (byte)map.Area, (byte)map.Block, (byte)map.Region, (byte)map.Index, entity, 0);
    private static EMEVD.Instruction WaitSeconds(float seconds) => Make(1001, 0, seconds);
    private static EMEVD.Instruction EndAndRestart() => Make(1000, 4, EndRestart);
    private static EMEVD.Instruction InitializeEvent(int slot, uint eventId) => Make(2000, 0, slot, eventId, 0u);

    public sealed record ReturnPoint(MapId Map, uint EntityId);

    /// <summary>
    /// Adds (or replaces) the run events in common.emevd and starts them from its constructor (event 0).
    /// </summary>
    /// <param name="respawn">The SpawnPoint region a death after leaving returns to (<see cref="FindRespawnSpawn"/>);
    /// null: the return point itself.</param>
    public static void AddTo(EMEVD common, MapId host, uint startEntity, ReturnPoint back, IReadOnlyList<EMEVD.Instruction>? arrive = null,
        uint? respawn = null)
    {
        common.Events.RemoveAll(e => e.ID is StartEventId or LeaveEventId or AutoStartEventId or ReturnRespawnEventId);
        foreach (var e in common.Events.Where(e => e.ID == 0))
            e.Instructions.RemoveAll(IsOurInit);

        var start = new EMEVD.Event(StartEventId, EMEVD.Event.RestBehaviorType.Default);
        start.Instructions.Add(WaitForFlag(StartDs3Request));
        start.Instructions.Add(SetFlag(StartDs3Request, Off));
        start.Instructions.Add(SetFlag(Ds3RunActive, On));
        start.Instructions.AddRange(arrive ?? []);
        start.Instructions.Add(WarpPlayer(host, startEntity));
        start.Instructions.Add(WaitSeconds(1));
        start.Instructions.Add(EndAndRestart());

        var leave = new EMEVD.Event(LeaveEventId, EMEVD.Event.RestBehaviorType.Default);
        leave.Instructions.Add(WaitForFlag(LeaveDs3Request));
        leave.Instructions.Add(SetFlag(LeaveDs3Request, Off));
        leave.Instructions.Add(SetFlag(Ds3RunActive, Off));
        leave.Instructions.Add(SetFlag(ReturnRespawnPending, On));
        leave.Instructions.Add(WarpPlayer(back.Map, back.EntityId));
        leave.Instructions.Add(WaitSeconds(1));
        leave.Instructions.Add(EndAndRestart());

        // Leaving DS3 moves the respawn point back into Elden Ring. Without it, the last DS3 bonfire rested at (or the
        // one BonfireRespawn set on arrival) stayed the respawn point, so a death in the Lands Between sent the player
        // back into DS3. Elden Ring keeps no "last grace" apart from the respawn point, so it becomes the return
        // point itself (the Roundtable Hold, where the leave warp lands) until the player rests at a grace.
        var returned = new EMEVD.Event(ReturnRespawnEventId, EMEVD.Event.RestBehaviorType.Default);
        var m = back.Map;
        returned.Instructions.Add(WaitForFlag(ReturnRespawnPending));
        returned.Instructions.Add(Make(3, 30, (sbyte)0, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index));          // the map is loaded
        returned.Instructions.Add(Make(3, 8, (sbyte)0, On, (sbyte)m.Area, (sbyte)m.Block, (sbyte)m.Region, (sbyte)m.Index));   // the player is in it
        returned.Instructions.Add(WaitSeconds(1));
        returned.Instructions.Add(Make(2003, 23, respawn ?? back.EntityId));
        returned.Instructions.Add(SetFlag(ReturnRespawnPending, Off));

        common.Events.Add(start);
        common.Events.Add(leave);
        common.Events.Add(returned);

        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
        {
            constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            common.Events.Insert(0, constructor);
        }
        constructor.Instructions.Add(InitializeEvent(0, StartEventId));
        constructor.Instructions.Add(InitializeEvent(0, LeaveEventId));
        constructor.Instructions.Add(InitializeEvent(0, ReturnRespawnEventId));
    }

    /// <summary>
    /// The run block's events in <paramref name="common"/> that do anything but wait or end after a Warp Player.
    /// The warp's map load starts common.emevd's events over, so such steps never run (1.0.636: the F1 boss warp's
    /// "begin the fight" never happened); a step meant for after the load belongs in an event that waits for a saved
    /// pending flag (<see cref="BossArenas"/>, <see cref="CutsceneMenu"/>).
    /// </summary>
    public static List<long> StepsAfterWarp(EMEVD common) =>
        common.Events.Where(e => e.ID >= FlagBlock && e.ID < FlagBlock + 10000)
            .Where(e => e.Instructions.SkipWhile(i => !(i.Bank == 2003 && i.ID == 14)).Skip(1)
                .Any(i => !EventPort.IsNoOp(i) && !(i.Bank == 1001 && i.ID == 0) && !(i.Bank == 1000 && i.ID == 4)))
            .Select(e => e.ID).ToList();

    /// <summary>
    /// Whether an event waits for something after a warp. What a script does in the same moment as the warp still
    /// happens: Elden Ring's own common events set the respawn point, save and set a flag right after it (915, 945), and
    /// one frame after a cutscene with a warp (900). Only what waits longer, for the map or for a condition, is lost with
    /// the load. Follows the script's plain skips and gotos from every warp to its end; a line it can't follow counts as
    /// a wait.
    /// </summary>
    public static bool WaitsAfterWarp(EMEVD.Event e)
    {
        for (int w = 0; w < e.Instructions.Count; w++)
        {
            if (e.Instructions[w] is not ({ Bank: 2003, ID: 14 } or { Bank: 2002, ID: 11 or 12 }))
                continue;
            for (int i = w + 1, steps = 0; i < e.Instructions.Count; i++, steps++)
            {
                var line = e.Instructions[i];
                if (steps > e.Instructions.Count)
                    return true; // round in circles
                if (line.Bank >= 2000 || line.Bank == 1014 || EventPort.IsNoOp(line))
                    continue;
                if (line.Bank == 1000 && line.ID == 4)
                    break;
                if (line.Bank == 1000 && line.ID == 3 && line.ArgData.Length >= 1)
                    i += line.ArgData[0];
                else if (line.Bank == 1000 && line.ID == 103 && line.ArgData.Length >= 1)
                {
                    int label = e.Instructions.FindIndex(i, l => l.Bank == 1014 && l.ID == line.ArgData[0]);
                    if (label < 0)
                        return true;
                    i = label;
                }
                else if (!(line.Bank == 1001 && line.ID is 1 or 6 && line.ArgData.Length >= 4 && BitConverter.ToInt32(line.ArgData, 0) is 0 or 1))
                    return true;
            }
        }
        return false;
    }

    private static bool IsOurInit(EMEVD.Instruction i) =>
        i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8
        && (BitConverter.ToUInt32(i.ArgData, 4) is StartEventId or LeaveEventId or AutoStartEventId or ReturnRespawnEventId || IsWarpEvent(BitConverter.ToUInt32(i.ArgData, 4)));

    /// <summary>
    /// Adds (or replaces) one warp event per ported map: it waits for the map's request flag, turns the run on and
    /// warps to the map's start point. Lets each slot be tested on its own from the F1 menu.
    /// </summary>
    public static void AddWarps(EMEVD common, IEnumerable<Warp> warps)
    {
        common.Events.RemoveAll(e => IsWarpEvent(e.ID));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
        {
            constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            common.Events.Insert(0, constructor);
        }
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsWarpEvent(BitConverter.ToUInt32(i.ArgData, 4)));
        foreach (var w in warps)
        {
            if (w.Index < 0 || w.Index >= MaxWarps)
                throw new ArgumentOutOfRangeException(nameof(warps), $"warp index {w.Index}");
            var e = new EMEVD.Event(WarpEventId(w.Index), EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.Add(WaitForFlag(WarpRequestFlag(w.Index)));
            e.Instructions.Add(SetFlag(WarpRequestFlag(w.Index), Off));
            e.Instructions.Add(SetFlag(Ds3RunActive, On));
            e.Instructions.AddRange(w.Arrive ?? []);
            e.Instructions.Add(WarpPlayer(w.Map, w.EntityId));
            e.Instructions.Add(WaitSeconds(1));
            e.Instructions.Add(EndAndRestart());
            common.Events.Add(e);
            constructor.Instructions.Add(InitializeEvent(0, WarpEventId(w.Index)));
        }
    }

    /// <summary>
    /// Where "Leave DS3 run" sends the player: the first WarpPlayer target into Roundtable Hold (m11_10) found in
    /// Elden Ring's own event scripts, else the first WarpPlayer target at all. Taken from the game's files so the
    /// entity is one the game really warps to.
    /// </summary>
    public static ReturnPoint? FindReturnPoint(IEnumerable<EMEVD> scripts)
    {
        ReturnPoint? any = null;
        foreach (var script in scripts)
            foreach (var instruction in script.Events.SelectMany(e => e.Instructions))
            {
                if (instruction.Bank != 2003 || instruction.ID != 14 || instruction.ArgData.Length < 8)
                    continue;
                var a = instruction.ArgData;
                // Event parameters (X0_4 etc.) leave the bytes 0 here; a real target names a map and an entity.
                var entity = BitConverter.ToUInt32(a, 4);
                if (a[0] == 0 || entity == 0)
                    continue;
                var point = new ReturnPoint(new MapId(a[0], a[1], a[2], a[3]), entity);
                if (a[0] == 11 && a[1] == 10)
                    return point;
                any ??= point;
            }
        return any;
    }

    /// <summary>
    /// The SpawnPoint region of <paramref name="msb"/> a respawn near <paramref name="entity"/> uses: the entity itself
    /// when it is one, else the SpawnPoint (with an entity ID) nearest to the part or region it names. Elden Ring's
    /// "Set Player Respawn Point" only ever names SpawnPoint regions (BonfireRespawn). Null when there is none.
    /// </summary>
    public static uint? FindRespawnSpawn(MSBE msb, uint entity)
    {
        var spawns = msb.Regions.SpawnPoints.Where(r => r.EntityID > 0).ToList();
        if (spawns.Any(r => r.EntityID == entity))
            return entity;
        System.Numerics.Vector3? at = msb.Parts.GetEntries().FirstOrDefault(p => p.EntityID == entity)?.Position
                                      ?? msb.Regions.GetEntries().FirstOrDefault(r => r.EntityID == entity)?.Position;
        if (at is null || spawns.Count == 0)
            return null;
        return spawns.MinBy(r => System.Numerics.Vector3.DistanceSquared(r.Position, at.Value))!.EntityID;
    }

    /// <summary>A map event script with only an empty constructor, so a host slot's own events never run.</summary>
    public static EMEVD EmptyMapScript(EMEVD template)
    {
        var script = new EMEVD(template.Format) { Compression = template.Compression };
        script.Events.Add(new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        script.Events.Add(new EMEVD.Event(50, EMEVD.Event.RestBehaviorType.Default));
        return script;
    }
}
