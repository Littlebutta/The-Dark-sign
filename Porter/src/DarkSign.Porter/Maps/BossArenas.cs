using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The F1 menu's "Boss arenas" warps: one per DS3 boss fight in a ported map, so a fight (its phases, its effects,
/// the arena's fog and scripts) can be tested without walking there.
///
/// Every DS3 boss fight is started by the common event 20005800, called from the map's script with the fight's IDs
/// (DarkScript3's DS3 common_func; the same layout in m30, m31, m37, m40 and m45): the defeated flag, the fog wall,
/// the arena area, the entry flag (set when the fight begins; the boss's own events wait for it), the boss (an entity
/// or an entity group), the first-encounter flag (0: none) and the area the first encounter waits for. The event
/// ends at once when the defeated flag is on. With a first-encounter flag that is off, it waits for that flag (a talk
/// or a cutscene sets it in DS3) and then begins the fight; with the flag on, it waits for the player to use the fog
/// wall. So the warp turns the defeated flag and the first-encounter flag off before it warps (the map's events start
/// with the load), and once the player stands in the map it turns the first-encounter flag on, which begins the fight
/// in the arena without a fog wall, talk or cutscene, and sets the entry flag for fights that have no such flag.
/// A boss that its own event only shows once the player walks through an intro area (Vordt's gate box,
/// <see cref="IntroArea"/>) is the exception: the warp lands in that area with the first encounter off and leaves the
/// rest to DS3's event, which shows the boss (after its intro cutscene) and turns the flag on itself.
///
/// Map events that end are not run again on a later load, so the warp also clears the event flags of the fight's own
/// events (DS3 numbers a fight's events from its defeated flag: 14500800 Friede, 14505811-14505813 her phases), so a
/// fight already won can be fought again through every phase.
/// </summary>
public static class BossArenas
{
    public const int Ds3BossFight = 20005800;
    public const string ListFile = "darksign_bosses.tsv";

    /// <summary>Request flags 2400+i (reset on load) and events 1400+i in the run's flag block (<see cref="RunEvents"/>).</summary>
    public const int MaxArenas = 100;

    /// <summary>
    /// Boss fights take the lower half of the arena numbers; the upper half (<see cref="WaveOffset"/> + i) holds the same
    /// arena's wave survival warp (<see cref="WaveRequestFlag"/>), so both share the request, pending and event ranges
    /// above without new flag blocks. About 20 arenas are ported (7 Dec audit), well under the 50 this leaves.
    /// </summary>
    public const int WaveOffset = 50, MaxFights = WaveOffset - 1;

    /// <summary>
    /// "Begin wave survival": the last request flag of the arena range (the wave half's slot 49, which
    /// <see cref="MaxFights"/> keeps free). The Roundtable Hold Fire Keeper's "Wave survival" entry sets it; the test
    /// menu (TestMenu waves.c) turns it off and begins a run. In the request range, so a load clears a stale one.
    /// </summary>
    public static uint WaveModeRequest => RequestFlag(MaxArenas - 1);

    /// <summary>The wave survival warp of arena i (TestMenu waves.c): lands at the boss's own spot with the boss beaten.</summary>
    public static uint WaveRequestFlag(int index) => RequestFlag(WaveOffset + index);
    public static uint WavePendingFlag(int index) => PendingFlag(WaveOffset + index);

    /// <summary>The wave arena points' map-local entity numbers: 9940 + the fight's number in the map.</summary>
    public const int FirstWavePointNumber = 9940;

    /// <summary>Wave arenas smaller or larger than this are clamped (metres, ground radius around the boss's spot).</summary>
    public const float MinWaveRadius = 8f, MaxWaveRadius = 60f;

    /// <summary>
    /// How far the fight's floor reaches around the boss's spot, roughly: the boss stands near the arena's middle, and
    /// both the arrival point (just outside the fog wall, or the start event's warp into the room) and the fight's area
    /// region reach to its edges, so the larger of "boss to arrival point" and the area's half size on the ground is
    /// the arena's radius. Clamped to <see cref="MinWaveRadius"/>-<see cref="MaxWaveRadius"/>. The test menu's wave
    /// survival mode picks large arenas by it and spawns its waves at about half of it around the player.
    /// </summary>
    public static float WaveRadius(Vector3 boss, Vector3 arrival, MSB3.Region? area)
    {
        float dx = arrival.X - boss.X, dz = arrival.Z - boss.Z;
        float r = MathF.Sqrt(dx * dx + dz * dz);
        if (area?.Shape is MSB.Shape.Box box)
            r = MathF.Max(r, MathF.Max(box.Width, box.Depth) / 2);
        else if (area?.Shape is MSB.Shape.Cylinder cyl)
            r = MathF.Max(r, cyl.Radius);
        else if (area?.Shape is MSB.Shape.Sphere sphere)
            r = MathF.Max(r, sphere.Radius);
        return Math.Clamp(r, MinWaveRadius, MaxWaveRadius);
    }
    public static uint RequestFlag(int index) => RunEvents.FlagBlock + 2400 + (uint)index;
    public static uint EventId(int index) => RunEvents.FlagBlock + 1400 + (uint)index;
    public static bool IsArenaEvent(long id) => id >= RunEvents.FlagBlock + 1400 && id < RunEvents.FlagBlock + 1400 + MaxArenas
                                                || IsArriveEvent(id);

    /// <summary>
    /// On from the warp until the arrive event begins the fight: 400+i, in the block's saved range (0-999), so it
    /// outlives the warp's map load. The request range (2000-2999) is reset by that load.
    /// </summary>
    public static uint PendingFlag(int index) => RunEvents.FlagBlock + 400 + (uint)index;

    /// <summary>
    /// The event that begins the fight after the warp's load: 3400+i in the run's block (outside the 1000-1999 events,
    /// which the boss kits fill up to 1999).
    /// </summary>
    public static uint ArriveEventId(int index) => RunEvents.FlagBlock + 3400 + (uint)index;
    private static bool IsArriveEvent(long id) => id >= RunEvents.FlagBlock + 3400 && id < RunEvents.FlagBlock + 3400 + MaxArenas;

    /// <summary>The arrival points' map-local entity numbers: 9970 + the fight's number in the map.</summary>
    public const int FirstPointNumber = 9970;

    /// <summary>
    /// The yaw in degrees that turns a part at <paramref name="from"/> towards <paramref name="to"/>, or null when the
    /// two are within half a metre on the ground. A part with no rotation looks along -Z and yaw turns it towards -X:
    /// DS3's Midir (yaw 0.5) looks down -Z at the shaft the player drops from, and Halflight and his two guards
    /// (yaw -10) look at their door 30 m off at (+5, -30). 1.0.886 had this half a turn off: warps landed facing away.
    /// </summary>
    internal static float? FacingYaw(Vector3 from, Vector3 to)
    {
        float dx = to.X - from.X, dz = to.Z - from.Z;
        return dx * dx + dz * dz < 0.25f ? null : MathF.Atan2(-dx, -dz) * 180f / MathF.PI;
    }

    /// <summary>A DS3 boss fight, in DS3's IDs.</summary>
    public sealed record Fight(string Name, uint Defeated, uint Entry, uint FirstEncounter, int Area, int Boss,
        IReadOnlyList<uint> Events, Vector3 Point, string PointFrom)
    {
        /// <summary>DS3 flags only a talk script sets that the fight's first encounter waits for (<see cref="TalkGate"/>).</summary>
        public IReadOnlyList<uint> TalkFlags { get; init; } = [];

        /// <summary>The DS3 entity the talk happens at (the action button's), or the boss.</summary>
        public int TalkEntity { get; init; }

        /// <summary>The arrival point is the talk's (<see cref="TalkPoint"/>): the map's own event begins the fight from the talk.</summary>
        public bool LandsAtTalk { get; init; }

        /// <summary>
        /// The arrival point is just outside the fight's fog wall (<see cref="OutsideFog"/>): the player walks in, and the
        /// map's own events run the fight's start (fog wall, intro, sword pull, talk) as on an ordinary visit.
        /// </summary>
        public bool WalksIn { get; init; }

        /// <summary>The fight's fog wall object (20005800's second argument) in DS3's IDs, or 0.</summary>
        public int FogWall { get; init; }

        /// <summary>The arena's ground radius around the boss's spot (<see cref="WaveRadius"/>), for wave survival.</summary>
        public float Radius { get; init; } = MinWaveRadius;

        /// <summary>The area the boss's own first-encounter event waits for (<see cref="IntroArea"/>), or 0.</summary>
        public int IntroArea { get; init; }

        /// <summary>The arrival point lies inside the fight's area (<see cref="Area"/>; <see cref="Arena.ArrivesInArea"/>).</summary>
        public bool ArrivesInArea { get; init; }

        /// <summary>The map's own flags the fight's events turn on (<see cref="FightFlags"/>), reset with the events.</summary>
        public IReadOnlyList<uint> StateFlags { get; init; } = [];

        /// <summary>Flags the fight's start waits for that something outside the fight turns on (<see cref="StartGates"/>).</summary>
        public IReadOnlyList<uint> Gates { get; init; } = [];

        /// <summary>The intro cutscene the fight's own first-encounter event plays in the fight's area (<see cref="OwnIntro"/>), or 0.</summary>
        public int OwnIntro { get; init; }

        /// <summary>
        /// A fight the map's own events start (<see cref="OwnStarts"/>): what its start event does once its conditions
        /// pass, which the arrive event does itself. Null for fights 20005800 starts.
        /// </summary>
        public OwnStart? Direct { get; init; }
    }

    /// <summary>
    /// A boss fight found from its defeat (<see cref="OwnStarts"/>), in DS3's IDs: the defeat event's Handle Boss Defeat
    /// entity and the flag it then turns on, the event(s) that show the boss's health bar, the characters those wake
    /// (Change Character Enable State / Set Character AI State, Enabled), the bars (entity, slot, name), the map flags
    /// they turn on after the bar (the first is the entry flag), the point a start event warps the player to (a
    /// cutscene warp into the boss room) and the last area it waits for the player in.
    /// </summary>
    public sealed record OwnStart(int Defeated, int Boss, IReadOnlyList<int> StartEvents, IReadOnlyList<int> Wake,
        IReadOnlyList<(int Entity, int Slot, int Name)> Bars, IReadOnlyList<int> Flags, int WarpPoint, int Area)
    {
        /// <summary>
        /// The music regions a start event turns on with Enable Boss Map Sound (2010[04]: entity, state). Dancer of the
        /// Boreal Valley (1.0.863): 13005890 turns 3002899 on right before her bar; on the F1 warp that event still
        /// waits for the first meeting (Emma dead, the Basin of Vows, the cutscene), so her music never began.
        /// </summary>
        public IReadOnlyList<int> Music { get; init; } = [];

        /// <summary>
        /// Those of <see cref="Wake"/> whose body a start event turns solid again (Change Character Collision State,
        /// 2004[39], on). The map's wait turned it off, and on the F1 warp the start event itself never gets that far.
        /// </summary>
        public IReadOnlyList<int> Solid { get; init; } = [];
    }

    /// <summary>A fight placed in an Elden Ring map: its IDs moved to the slot and its arrival point.</summary>
    public sealed record Arena(MapId Ds3, MapId Er, string MapName, string Name, uint Defeated, uint Entry, uint FirstEncounter,
        IReadOnlyList<uint> Events, uint PointEntity)
    {
        public int Index { get; init; }

        /// <summary>The map state the boss stands in (<see cref="MapStates.BossCeremony"/>; -1 = every state, keep the map's).</summary>
        public int Ceremony { get; init; } = -1;

        /// <summary>
        /// The defeated, entry and first-encounter flags in DS3's numbering: <see cref="AddWarps"/> moves them the way the
        /// converted scripts did (<see cref="MapFlags.Move"/>: the Painted World's go to kept blocks, not m19_70's).
        /// </summary>
        public uint Ds3Defeated { get; init; }
        public uint Ds3Entry { get; init; }
        public uint Ds3FirstEncounter { get; init; }

        /// <summary>The start gates in DS3's numbering (<see cref="StartGates"/>): the warp turns them on.</summary>
        public IReadOnlyList<uint> Ds3Gates { get; init; } = [];

        /// <summary>The music regions an own start turns on (<see cref="OwnStart.Music"/>), DS3 entities: the arrive event turns their switch flags on.</summary>
        public IReadOnlyList<int> Ds3Music { get; init; } = [];

        /// <summary>The fight events in DS3's numbering: their run-once flags move like the scripts moved the events (<see cref="MapFlags.MoveEvent"/>).</summary>
        public IReadOnlyList<uint> Ds3Events { get; init; } = [];

        /// <summary>The talk-only flags in DS3's numbering (moved when the events are written) and the talk entity, moved.</summary>
        public IReadOnlyList<uint> TalkFlags { get; init; } = [];
        public uint TalkEntity { get; init; }

        /// <summary>
        /// The warp lands in the boss's intro area (<see cref="IntroArea"/>): the map's own event starts the first
        /// encounter and turns its flag on, so the warp doesn't.
        /// </summary>
        public bool LandsAtIntro { get; init; }

        /// <summary>
        /// The warp lands at the talk the first encounter waits for (<see cref="TalkPoint"/>): the map's own event plays
        /// the intro from the prompt and turns the first-encounter flag on, so the warp doesn't, and no arrive event runs.
        /// </summary>
        public bool LandsAtTalk { get; init; }

        /// <summary>The warp lands outside the fight's fog wall (<see cref="Fight.WalksIn"/>): no arrive event, the map's events start the fight.</summary>
        public bool WalksIn { get; init; }

        /// <summary>The fight's area (20005800's arena area), moved to the slot, or 0.</summary>
        public uint AreaEntity { get; init; }

        /// <summary>
        /// The arrival point lies inside <see cref="AreaEntity"/>. DS3's own fight events and its boss music wait for the
        /// entry flag and the player inside that area at the same time (Deacons of the Deep's 13505810 and every fight's
        /// music event 20005831 ask "entry flag on AND player in 3502800"). In DS3 the fog wall walks the player into
        /// that area as the entry flag turns on; Deacons' is a 5 x 3.6 m box in the doorway. The warp turned the flag on
        /// 5 s after arrival, by when a player walking to the altar had left the box, and the fight never started
        /// (1.0.632). So the warp now turns the entry flag on only while the player stands in the area.
        /// </summary>
        public bool ArrivesInArea { get; init; }

        /// <summary>
        /// The fight's own event plays its intro cutscene and turns the first encounter on once the entry flag is on
        /// (<see cref="BossArenas.OwnIntro"/>), so the warp leaves the first-encounter flag off.
        /// </summary>
        public bool PlaysOwnIntro { get; init; }

        /// <summary>
        /// A fight the map's own events start (<see cref="Fight.Direct"/>): once the player stands in the map the arrive
        /// event wakes these characters (moved to the slot), shows these bars and turns these flags on (DS3's numbers,
        /// moved like the scripts' flags), as the start event would once its own conditions passed.
        /// </summary>
        public IReadOnlyList<uint> Wake { get; init; } = [];
        public IReadOnlyList<uint> Solid { get; init; } = [];
        public IReadOnlyList<(uint Entity, short Slot, int Name)> Bars { get; init; } = [];
        public IReadOnlyList<uint> Ds3StartFlags { get; init; } = [];

        /// <summary>
        /// Wave survival (<see cref="WaveRequestFlag"/>): the player point at the boss's own spot (0: no wave warp), the
        /// arena's radius and the boss's characters (moved to the slot), which the wave warp's arrive event switches off
        /// in case the map's own events still show them with the defeated flag on.
        /// </summary>
        public uint WavePointEntity { get; init; }
        public float Radius { get; init; } = MinWaveRadius;
        public IReadOnlyList<uint> Members { get; init; } = [];

        /// <summary>Co-op wave survival's map-placed waves and ready circle (<see cref="WaveRosters"/>); null: none.</summary>
        public WaveRosters.Roster? Roster { get; init; }
    }

    /// <summary>The event that stands in for a fight's unported talk (1500+i in the run's block).</summary>
    public static uint TalkEventId(int index) => RunEvents.FlagBlock + 1500 + (uint)index;
    public static bool IsTalkEvent(long id) => id >= RunEvents.FlagBlock + 1500 && id < RunEvents.FlagBlock + 1500 + MaxArenas;

    /// <summary>How close the player comes to the talk entity before the talk flags turn on (DS3's talk prompts reach 2-5.5 m).</summary>
    public const float TalkReach = 8f;

    /// <summary>
    /// The boss fights the map's own script starts with <see cref="Ds3BossFight"/>, in script order. Fights whose area
    /// isn't in the layout are left out. <paramref name="name"/> names a boss entity (the placement's NpcParam name).
    /// </summary>
    public static List<Fight> Find(MSB3 msb, EMEVD mapScript, MapId ds3, Func<MSB3.Part.Enemy, string?>? name = null,
        IReadOnlySet<int>? warpPoints = null, IEnumerable<EMEVD>? otherScripts = null, Func<string, IReadOnlyList<FLVER2>?>? pieceModels = null)
    {
        var allScripts = new List<EMEVD> { mapScript };
        if (otherScripts is not null)
            allScripts.AddRange(otherScripts);
        var calls = new List<int[]>();
        foreach (var ins in mapScript.Events.SelectMany(e => e.Instructions))
        {
            // DS3's InitializeCommonEvent (2000[06]): the event ID, then its arguments.
            if (ins.Bank != 2000 || ins.ID != 6 || ins.ArgData.Length < 36 || BitConverter.ToInt32(ins.ArgData, 0) != Ds3BossFight)
                continue;
            calls.Add(Enumerable.Range(1, 8).Select(k => BitConverter.ToInt32(ins.ArgData, k * 4)).ToArray());
        }
        calls.AddRange(OtherStarts(mapScript, calls));
        var own = OwnStarts(mapScript, ds3, calls.Select(c => c[0]).ToHashSet());
        var defeatedLocals = calls.Select(c => c[0]).Concat(own.Select(o => o.Defeated))
            .Select(d => Local(ds3, d)).Where(l => l >= 0).Distinct().Order().ToList();
        var healthBars = HealthBars(mapScript).ToList();
        var fights = new List<Fight>();
        // The fight's start gates: flags its start waits for that are none of its own.
        List<uint> Gates(IReadOnlyCollection<uint> events, IEnumerable<uint> state, uint defeated, params IEnumerable<uint>[] own) =>
            StartGates(mapScript, ds3, events, state.Append(defeated).Concat(own.SelectMany(o => o)).ToHashSet());
        foreach (var c in calls)
        {
            var (defeated, area, entry, boss, first) = (c[0], c[2], c[3], c[5], c[6]);
            if (defeated <= 0 || entry <= 0 || fights.Any(f => f.Defeated == (uint)defeated))
                continue;
            var region = msb.Regions.GetEntries().FirstOrDefault(r => r.EntityID == area && area > 0);
            if (region is null)
                continue;
            var events = FightEvents(mapScript, ds3, defeated, defeatedLocals);
            // A call that names no boss (Dragonslayer Armour's and the Twin Princes' pass 0; DS3 only uses the value
            // to wake the boss) or one the layout doesn't hold: the boss is the first placed character the fight's
            // own events show a health bar for. Without it the fight had no members and got no warp (1.0.729).
            if (!msb.Parts.Enemies.Any(e => e.EntityID > 0 && (e.EntityID == boss || e.EntityGroups.Contains(boss))) || boss <= 0)
            {
                var wanted = events.Select(e => (long)e).ToHashSet();
                var shown = mapScript.Events.Where(e => wanted.Contains(e.ID)).SelectMany(HealthBars).OrderBy(h => h.Slot)
                    .Select(h => h.Entity).FirstOrDefault(id => id > 0 && msb.Parts.Enemies.Any(e => e.EntityID == id));
                if (shown > 0)
                    boss = shown;
            }
            var members = Members(msb, boss);
            var (point, from) = ArrivalPoint(msb, region, warpPoints, members);
            // A boss that only appears once the player walks through its intro area (Vordt's gate box): land there.
            var introId = first > 0 ? IntroArea(mapScript, first, area) : 0;
            var intro = introId > 0 ? msb.Regions.GetEntries().FirstOrDefault(r => r.EntityID == introId) : null;
            if (intro is not null && !Contains(intro, point))
            {
                var (p, why) = ArrivalPoint(msb, intro, warpPoints, members, approachBoss: false);
                (point, from) = (p, $"intro {why}");
            }
            else if (intro is null)
                introId = 0;
            // The first main health bar's placement (Friede's first stage), else the first other bar's (the Champion's
            // Gravetender's Greatwolf: the Gravetender's own bar is passed to an event), else the lowest member; named
            // without its stage ("- First Stage").
            var named = healthBars.Where(h => members.Contains(h.Entity)).OrderBy(h => h.Slot)
                .Select(h => msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == h.Entity))
                .Concat(msb.Parts.Enemies.Where(e => members.Contains(e.EntityID)).OrderBy(e => e.EntityID))
                .Select(e => e is null ? null : name?.Invoke(e)).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
            if (named is not null && named.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var dash)
                named = named[..dash];
            var (talkFlags, talkEntity) = first > 0 ? TalkGate(mapScript, allScripts, first) : ([], 0);
            // Just outside the fight's fog wall: the player walks in and the map's own events start the fight (Devin,
            // 4 Dec: "boss warps always just outside of the arena so that the player can walk through the fog or trigger
            // the cutscenes like they should normally").
            var fogWall = c[1] > 0 ? msb.Parts.Objects.FirstOrDefault(o => o.EntityID == c[1]) : null;
            var outside = fogWall is not null ? OutsideFog(fogWall, region, msb, pieceModels) : null;
            if (outside is { } op)
                (point, from) = op;
            // Else, a first encounter that waits for a talk: land at the talk, where DS3's own event takes over.
            var talkPoint = outside is null && talkFlags.Count > 0 && introId <= 0 ? TalkPoint(msb, talkEntity, region, TalkWarpPoints(mapScript, first)) : null;
            if (talkPoint is { } tp)
                (point, from) = tp;
            var bossAt = msb.Parts.Enemies.Where(e => members.Contains(e.EntityID)).OrderBy(e => e.EntityID).Select(e => (Vector3?)e.Position).FirstOrDefault();
            fights.Add(new Fight(named?.Trim() ?? $"Boss {defeated}", (uint)defeated, (uint)entry, first > 0 ? (uint)first : 0, area, boss,
                events, point, from)
            {
                Radius = bossAt is { } ba ? WaveRadius(ba, point, region) : MinWaveRadius,
                StateFlags = FightFlags(mapScript, ds3, events, defeated),
                Gates = Gates(events, FightFlags(mapScript, ds3, events, defeated), (uint)defeated, [(uint)entry, (uint)Math.Max(first, 0)], talkFlags)
                    .Concat(fogWall is not null ? FogGates(mapScript, ds3, c[1], events, (uint)defeated) : []).Distinct().ToList(),
                TalkFlags = talkFlags,
                TalkEntity = talkEntity > 0 ? talkEntity : boss,
                LandsAtTalk = talkPoint is not null,
                WalksIn = outside is not null,
                FogWall = fogWall is not null ? c[1] : 0,
                IntroArea = introId,
                ArrivesInArea = talkPoint is null && outside is null && Contains(introId > 0 && intro is not null ? intro : region, point),
                OwnIntro = introId > 0 || talkFlags.Count > 0 ? 0 : OwnIntro(mapScript, first, entry),
            });
        }
        foreach (var o in own)
        {
            // Land where the start event warps the player (Wolnir's cutscene warp into his room, 3802802), else in the
            // last area it waits for the player in (Dancer's 3002895), else the fight is left out.
            var regions = msb.Regions.GetEntries();
            var warp = o.WarpPoint > 0 ? regions.FirstOrDefault(r => r.EntityID == o.WarpPoint) : null;
            var area = o.Area > 0 ? regions.FirstOrDefault(r => r.EntityID == o.Area) : null;
            if (warp is null && area is null)
                continue;
            var members = Members(msb, o.Boss);
            // A boss a found fight already holds (its defeat turns on another flag than the call's) is not a second fight.
            if (!msb.Parts.Enemies.Any(e => members.Contains(e.EntityID)) || fights.Any(f => Members(msb, f.Boss).Contains(o.Boss)))
                continue;
            var (point, from) = warp is not null
                ? (warp.Position + new Vector3(0, 0.1f, 0), $"the start event's player warp point {warp.EntityID}")
                : ArrivalPoint(msb, area!, warpPoints, members);
            var named = o.Bars.Select(b => msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == b.Entity))
                .Concat(msb.Parts.Enemies.Where(e => members.Contains(e.EntityID)).OrderBy(e => e.EntityID))
                .Select(e => e is null ? null : name?.Invoke(e)).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
            if (named is not null && named.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var dash)
                named = named[..dash];
            var events = FightEvents(mapScript, ds3, o.Defeated, defeatedLocals);
            foreach (var id in o.StartEvents)
                if (!events.Contains((uint)id))
                    events.Add((uint)id);
            var ownBossAt = msb.Parts.Enemies.Where(e => members.Contains(e.EntityID)).OrderBy(e => e.EntityID).Select(e => (Vector3?)e.Position).FirstOrDefault();
            fights.Add(new Fight(named?.Trim() ?? $"Boss {o.Defeated}", (uint)o.Defeated, (uint)o.Flags[0], 0,
                warp is null ? o.Area : 0, o.Boss, events, point, from)
            {
                Radius = ownBossAt is { } ob ? WaveRadius(ob, point, area) : MinWaveRadius,
                StateFlags = FightFlags(mapScript, ds3, events, o.Defeated),
                Gates = Gates(events, FightFlags(mapScript, ds3, events, o.Defeated), (uint)o.Defeated, o.Flags.Select(x => (uint)x).ToArray()),
                TalkEntity = o.Boss,
                ArrivesInArea = warp is null && Contains(area!, point),
                Direct = o,
            });
        }
        return fights;
    }

    /// <summary>
    /// Boss fights the map's own events start without <see cref="Ds3BossFight"/> or a start event of its argument shape
    /// (<see cref="OtherStarts"/>), found from the one thing every DS3 boss has: an event that calls Handle Boss Defeat
    /// (2003[12], or 2003[74] with a banner) on the boss and then turns on the defeated flag. Dancer of the Boreal Valley
    /// (13005890 starts her from the basin or the gate, 13005895 defeats her) and High Lord Wolnir (13805809 / 13805810
    /// start him after the goblet's cutscene warp, 13800800 defeats him) had no F1 warp and no boss kit this way (port
    /// audit 2026-11-29). The start events are the other events that show the boss's health bar (2003[11] / [80]).
    /// Fights in <paramref name="known"/> (their defeated flags) are skipped, and so is a defeat with no start event or
    /// no map flag turned on after its bar.
    /// </summary>
    public static List<OwnStart> OwnStarts(EMEVD mapScript, MapId ds3, IReadOnlySet<int> known)
    {
        bool Literal(EMEVD.Event e, int i, int at) => !e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte == at);
        static int Int(EMEVD.Instruction ins, int at) => ins.ArgData.Length >= at + 4 ? BitConverter.ToInt32(ins.ArgData, at) : 0;
        bool MapFlag(int f) => f >= ds3.Ds3FlagBase && f < ds3.Ds3FlagBase + 10_000;
        // Set Event Flag (2003[02]) / Set Network-Connected Event Flag (2003[62]): flag, state. A literal flag turned on.
        int FlagOn(EMEVD.Event e, int i) =>
            e.Instructions[i] is { Bank: 2003, ID: 2 or 62 } ins && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1 && Literal(e, i, 0) ? Int(ins, 0) : 0;
        var found = new List<OwnStart>();
        var seen = new HashSet<int>(known);
        foreach (var d in mapScript.Events)
        {
            int boss = 0, defeated = 0;
            for (int i = 0; i < d.Instructions.Count && defeated == 0; i++)
            {
                var ins = d.Instructions[i];
                if (ins.Bank == 2003 && ins.ID is 12 or 74 && Literal(d, i, 0) && Int(ins, 0) is var b && ds3.OwnsDs3Id(b))
                    boss = b;
                else if (boss > 0 && FlagOn(d, i) is var f && MapFlag(f))
                    defeated = f;
            }
            if (defeated == 0 || !seen.Add(defeated))
                continue;
            var starts = new List<int>();
            var wake = new List<int> { boss };
            var bars = new List<(int, int, int)>();
            var flags = new List<int>();
            var music = new List<int>();
            var solid = new List<int>();
            int warpPoint = 0, area = 0;
            foreach (var e in mapScript.Events.Where(e => e.ID != d.ID))
            {
                int bar = -1;
                for (int i = 0; i < e.Instructions.Count && bar < 0; i++)
                    if (e.Instructions[i] is { Bank: 2003, ID: 11 or 80 } ins && ins.ArgData.Length >= 12 && ins.ArgData[0] == 1
                        && Literal(e, i, 4) && Int(ins, 4) == boss)
                        bar = i;
                // The "join the fight as a summon" variant (Dancer's 13005893) asks IF Character Type (4[03]: group,
                // entity, type, comparison) "the player is a White Phantom" (type 1): not how the host's fight starts.
                if (bar < 0 || e.Instructions.Any(ins => ins is { Bank: 4, ID: 3 } && ins.ArgData.Length >= 10 && Int(ins, 4) == 10000
                                                         && ins.ArgData[8] == 1 && ins.ArgData[9] == 0))
                    continue;
                starts.Add((int)e.ID);
                for (int i = 0; i < e.Instructions.Count; i++)
                {
                    var ins = e.Instructions[i];
                    // Display Boss Health Bar: state, entity, slot (s16), name.
                    if (ins.Bank == 2003 && ins.ID is 11 or 80 && ins.ArgData.Length >= 16 && ins.ArgData[0] == 1 && Literal(e, i, 4)
                        && Int(ins, 4) is var be && ds3.OwnsDs3Id(be) && !bars.Any(x => x.Item1 == be))
                        bars.Add((be, BitConverter.ToInt16(ins.ArgData, 8), Literal(e, i, 12) ? Int(ins, 12) : -1));
                    // Change Character Enable State (2004[05]) / Set Character AI State (2004[01]): entity, state.
                    else if (ins.Bank == 2004 && ins.ID is 1 or 5 && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1 && Literal(e, i, 0)
                             && Int(ins, 0) is var w && ds3.OwnsDs3Id(w) && !wake.Contains(w))
                        wake.Add(w);
                    // Change Character Collision State (2004[39]): entity, state.
                    else if (ins.Bank == 2004 && ins.ID == 39 && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1 && Literal(e, i, 0)
                             && Int(ins, 0) is var s && ds3.OwnsDs3Id(s) && !solid.Contains(s))
                        solid.Add(s);
                    // Play Cutscene and Warp (All) Player(s) forms: the point at byte 8 (2002[09]: byte 16).
                    else if (ins.Bank == 2002 && warpPoint == 0 && (ins.ID is 2 or 4 or 6 or 11 or 12 ? 8 : ins.ID == 9 ? 16 : -1) is var at && at > 0
                             && Literal(e, i, at) && Int(ins, at) is var wp && ds3.OwnsDs3Id(wp))
                        warpPoint = wp;
                    // IF In/Outside Area (3[02]): group, inside, target, area. The last area the player is waited for before the bar.
                    else if (i < bar && ins.Bank == 3 && ins.ID == 2 && ins.ArgData.Length >= 12 && ins.ArgData[1] == 1
                             && Int(ins, 4) == 10000 && Literal(e, i, 8) && Int(ins, 8) is var ar && ds3.OwnsDs3Id(ar))
                        area = ar;
                    if (i > bar && FlagOn(e, i) is var f && MapFlag(f) && f != defeated && !flags.Contains(f))
                        flags.Add(f);
                    if (ins.Bank == 2010 && ins.ID == MapMusic.EnableBossMapSound && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1 && Literal(e, i, 0)
                        && Int(ins, 0) is var region && ds3.OwnsDs3Id(region) && !music.Contains(region))
                        music.Add(region);
                }
            }
            if (starts.Count == 0 || flags.Count == 0)
                continue;
            found.Add(new OwnStart(defeated, boss, starts, wake, bars, flags, warpPoint, area) { Music = music, Solid = wake.Where(solid.Contains).ToList() });
        }
        return found;
    }

    /// <summary>DS3's common boss fog wall (defeated flag, fog, area, effect) and boss music (defeated flag, entry flag, ...) events.</summary>
    public const int Ds3BossFogWall = 20005810, Ds3BossMusic = 20005831;

    /// <summary>
    /// Boss fights the map starts without <see cref="Ds3BossFight"/>, in that event's argument order (first encounter
    /// and wait area 0). Smouldering Lake's two bosses had no F1 warp (1.0.749: no m38_00 row in the boss list):
    /// <list type="bullet">
    /// <item>the Old Demon King's fight is started by the map's own event 13805857, called with the same arguments as
    /// the common event (defeated 13800830, fog 3801830, area 3802830, entry 13805835, fog, boss 3800830). Counted: a
    /// map event started with a flag that a common boss event is also given first, followed by the fog and area of
    /// a boss fog wall (<see cref="Ds3BossFogWall"/>) and an entry flag;</item>
    /// <item>High Lord Wolnir's is entered through the goblet, with no start event of that shape. It is NOT counted:
    /// found from its fog wall and boss music alone (1.0.753), the warp landed on rubble outside his room and no
    /// fight began. His fight is found from his defeat instead (<see cref="OwnStarts"/>), landing on the goblet
    /// cutscene's warp point inside his room.</item>
    /// </list>
    /// </summary>
    public static List<int[]> OtherStarts(EMEVD mapScript, IReadOnlyList<int[]> found)
    {
        static int[] Ints(EMEVD.Instruction i, int from) =>
            Enumerable.Range(0, Math.Max(0, (i.ArgData.Length - from) / 4)).Select(k => BitConverter.ToInt32(i.ArgData, from + k * 4)).ToArray();
        var all = mapScript.Events.SelectMany(e => e.Instructions).ToList();
        var common = all.Where(i => i.Bank == 2000 && i.ID == 6 && i.ArgData.Length >= 12).Select(i => Ints(i, 0)).ToList();
        var walls = common.Where(c => c[0] == Ds3BossFogWall && c.Length >= 4).ToList();
        var bossFlags = common.Where(c => c[0] is >= 20005800 and <= 20005839).Select(c => c[1]).ToHashSet();
        var known = found.Select(c => c[0]).ToHashSet();
        var starts = new List<int[]>();
        // The map's own start event: slot, event, then defeated, fog, area, entry, fog, boss.
        foreach (var c in all.Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 24).Select(i => Ints(i, 8)))
        {
            if (c.Length < 4 || c[0] <= 0 || c[3] <= 0 || known.Contains(c[0]) || !bossFlags.Contains(c[0])
                || !walls.Any(w => w[2] == c[1] && w[3] == c[2]))
                continue;
            known.Add(c[0]);
            starts.Add([c[0], c[1], c[2], c[3], c.ElementAtOrDefault(4), c.ElementAtOrDefault(5), 0, 0]);
        }
        return starts;
    }

    /// <summary>
    /// The area a boss's own appear event waits for the player in before its first encounter, or 0. Vordt's 13005810
    /// reads the first-encounter flag (13000801) once when the map loads; off, it keeps Vordt hidden at the far end of
    /// the arena and waits for the player in the gate box 3002815, then warps the player in (the intro cutscene in DS3)
    /// and shows Vordt, turning the flag on. The warp's arrival point lay past that box (DS3's post-cutscene point
    /// 3002810), so the box was never entered and Vordt never appeared (1.0.442). Counted: an event that checks the
    /// flag with a SKIP / END / GOTO IF Event Flag, then waits with IF In/Outside Area for the player (10000) in an
    /// area other than the fight's own, and turns the flag on.
    /// </summary>
    public static int IntroArea(EMEVD mapScript, int firstEncounter, int fightArea)
    {
        if (firstEncounter <= 0)
            return 0;
        foreach (var e in mapScript.Events)
        {
            bool checkedFlag = false;
            int area = 0;
            for (int i = 0; i < e.Instructions.Count && area == 0; i++)
            {
                var ins = e.Instructions[i];
                if (e.Parameters.Any(p => p.InstructionIndex == i))
                    continue;
                // SKIP IF (1003[01]), END IF (1003[02]) and GOTO IF Event Flag (1003[101]): count/label, state, type, flag.
                if (ins.Bank == 1003 && ins.ID is 1 or 2 or 101 && ins.ArgData.Length >= 8 && ins.ArgData[2] == 0
                    && BitConverter.ToInt32(ins.ArgData, 4) == firstEncounter)
                    checkedFlag = true;
                // IF In/Outside Area (3[02]): group, inside, target, area, count.
                else if (checkedFlag && ins.Bank == 3 && ins.ID == 2 && ins.ArgData.Length >= 12 && ins.ArgData[1] == 1
                         && BitConverter.ToInt32(ins.ArgData, 4) == 10000 && BitConverter.ToInt32(ins.ArgData, 8) is > 0 and var r && r != fightArea)
                    area = r;
            }
            if (area > 0 && FlagsTurnedOn(e.Instructions).Contains(firstEncounter))
                return area;
        }
        return 0;
    }

    /// <summary>
    /// The intro cutscene a fight's own event plays before it turns the first-encounter flag on, or 0. The Abyss
    /// Watchers' 13305810 waits for the entry flag (13305805) and the player in the fight's area (3302800), plays
    /// cutscene 33000010 when the first-encounter flag (13300801) is off, and then turns that flag on. The warp turned
    /// the first-encounter flag on itself once the player had arrived, as it must for fights whose first encounter
    /// waits for something the warp skips, so the event took its "seen before" branch and the F1 warp began the fight
    /// with no intro (1.0.737). Counted: an event that turns the flag on, plays a cutscene (bank 2002) and waits for no
    /// flag to be on other than the fight's entry flag, which the warp turns on. A fight with an intro area (Vordt,
    /// the Twin Princes: <see cref="IntroArea"/>) or a talk (Friede: <see cref="TalkGate"/>) is handled there.
    /// </summary>
    public static int OwnIntro(EMEVD mapScript, int firstEncounter, int entry)
    {
        if (firstEncounter <= 0)
            return 0;
        foreach (var e in mapScript.Events)
        {
            if (!FlagsTurnedOn(e.Instructions.Where(i => i.Bank == 2003)).Contains(firstEncounter))
                continue;
            int cutscene = 0;
            bool otherFlag = false;
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                bool passedIn = e.Parameters.Any(p => p.InstructionIndex == i);
                // Play Cutscene forms (2002[01..]): the cutscene is the first argument.
                if (ins.Bank == 2002 && ins.ArgData.Length >= 4 && !passedIn && BitConverter.ToInt32(ins.ArgData, 0) > 0 && cutscene == 0)
                    cutscene = BitConverter.ToInt32(ins.ArgData, 0);
                // IF Event Flag (3[00]): group, state, flag type, flag. A flag passed in is not known here.
                if (ins.Bank == 3 && ins.ID == 0 && ins.ArgData.Length >= 8 && ins.ArgData[1] == 1
                    && (passedIn || BitConverter.ToInt32(ins.ArgData, 4) != entry))
                    otherFlag = true;
            }
            if (cutscene > 0 && !otherFlag)
                return cutscene;
        }
        return 0;
    }

    // DS3 "Set Event Flag" (2003[02]), "Set Network-Connected Event Flag" (2003[62]) and Elden Ring-style 2003[66]:
    // the flag is in the second / first argument by form. A flag any script turns on is not talk-only.
    private static IEnumerable<int> FlagsTurnedOn(IEnumerable<EMEVD.Instruction> instructions)
    {
        foreach (var ins in instructions)
        {
            // A value passed to an event may be a flag the event sets (20005800 sets the entry flag it is given).
            if (ins.Bank == 2000 && ins.ID is 0 or 6)
            {
                for (int k = 0; k + 4 <= ins.ArgData.Length; k += 4)
                    yield return BitConverter.ToInt32(ins.ArgData, k);
                continue;
            }
            if (ins.Bank != 2003 || ins.ArgData.Length < 5)
                continue;
            if (ins.ID is 2 or 62 && ins.ArgData[4] == 1)
                yield return BitConverter.ToInt32(ins.ArgData, 0);
            else if (ins.ID == 66 && ins.ArgData.Length >= 9 && ins.ArgData[8] == 1)
                yield return BitConverter.ToInt32(ins.ArgData, 4);
            // Batch flag ranges (2003[22] Batch Set Event Flags: start, end, state) turn many on.
            else if (ins.ID == 22 && ins.ArgData.Length >= 9 && ins.ArgData[8] == 1)
                for (int f = BitConverter.ToInt32(ins.ArgData, 0), end = BitConverter.ToInt32(ins.ArgData, 4); f <= end && end - f < 10_000; f++)
                    yield return f;
        }
    }

    /// <summary>
    /// The flags a fight's first encounter waits for that only a talk script (an NPC's ESD, not ported) turns on, and
    /// the entity the waiting event's action button belongs to. Friede's first encounter (14505810) waits for
    /// 74500300, which Father Ariandel's dialogue sets, together with the "Talk" prompt at Ariandel; no event script
    /// sets it, so walking up to her never started the fight (Devin, 1.0.383). The run's events turn such flags on
    /// once the player comes within <see cref="TalkReach"/> of that entity (<see cref="AddWarps"/>), so the prompt
    /// then starts the fight as in DS3. Only "IF Event Flag ... ON" conditions of an event that turns the
    /// first-encounter flag on count.
    /// </summary>
    public static (List<uint> Flags, int Entity) TalkGate(EMEVD mapScript, IEnumerable<EMEVD> allScripts, int firstEncounter)
    {
        var turnedOn = allScripts.SelectMany(sc => FlagsTurnedOn(sc.Events.SelectMany(e => e.Instructions))).ToHashSet();
        var flags = new List<uint>();
        int entity = 0;
        foreach (var e in mapScript.Events)
        {
            if (!FlagsTurnedOn(e.Instructions).Contains(firstEncounter))
                continue;
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (e.Parameters.Any(p => p.InstructionIndex == i))
                    continue;
                // IF Event Flag (3[00]): group, state, flag type, flag.
                if (ins.Bank == 3 && ins.ID == 0 && ins.ArgData.Length >= 8 && ins.ArgData[1] == 1 && ins.ArgData[2] == 0)
                {
                    var flag = BitConverter.ToInt32(ins.ArgData, 4);
                    if (flag > 0 && !turnedOn.Contains(flag) && flag != firstEncounter && !flags.Contains((uint)flag))
                        flags.Add((uint)flag);
                }
                // IF Action Button in Area (3[24]): group, row, entity.
                if (ins.Bank == 3 && ins.ID == 24 && ins.ArgData.Length >= 12 && entity == 0)
                    entity = BitConverter.ToInt32(ins.ArgData, 8);
            }
        }
        return (flags, entity);
    }

    /// <summary>
    /// The map events that belong to a fight: those whose map-local number lies from the defeated flag's (800) up to
    /// the next fight's or 50 more, in either of DS3's two event ranges (0800 and 5800): Friede 14500800-14500859 and
    /// 14505800-14505859, the Champion's Gravetender from 860.
    /// </summary>
    public static List<uint> FightEvents(EMEVD mapScript, MapId ds3, int defeated, IReadOnlyList<int> defeatedLocals)
    {
        var from = Local(ds3, defeated);
        if (from < 0)
            return [];
        var next = defeatedLocals.Where(l => l > from).DefaultIfEmpty(int.MaxValue).Min();
        var to = Math.Min(next, from + 50);
        return mapScript.Events.Select(e => e.ID).Where(id => ds3.OwnsDs3Id(id) && id != defeated)
            .Where(id => Local(ds3, id) is var l && (l >= from && l < to || l >= from + 5000 && l < to + 5000))
            .Select(id => (uint)id).Distinct().ToList();
    }

    /// <summary>
    /// The map's own flags the fight's events turn on (or toggle, or pick at random), literal or passed in by the map's
    /// InitializeEvent calls: the fight's state. Resetting only the events' own flags left these on after a first
    /// fight. Deacons of the Deep (1.0.640): phase 2 (13505812) turns 13505802 on; on every later F1 fight it was still
    /// on, so 13505820 ended at once and 13505821 never passed, and no deacon was picked to carry the Archdeacon's
    /// curse (the one to hit). The defeated flag is left to the warp's own reset; other maps' and global flags stay.
    /// <para>DS3 forms (DarkScript3 ds3-common.emedf): 2003[02] Set Event Flag and 2003[62] Set Network-Connected Event
    /// Flag (flag, state); 2003[17] Randomly Set Event Flag In Range, 2003[22] Batch Set Event Flags and 2003[63] Batch
    /// Set Network-Connected Event Flags (first, last, state). State 0 is off, which needs no reset.</para>
    /// </summary>
    public static List<uint> FightFlags(EMEVD mapScript, MapId ds3, IReadOnlyCollection<uint> events, int defeated)
    {
        var wanted = events.Select(e => (long)e).ToHashSet();
        // Every InitializeEvent (2000[00]: slot, event ID, then the arguments) of the map's script, by event.
        var inits = mapScript.Events.SelectMany(e => e.Instructions)
            .Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8)
            .GroupBy(i => (long)BitConverter.ToUInt32(i.ArgData, 4)).ToDictionary(g => g.Key, g => g.ToList());
        var flags = new SortedSet<uint>();
        foreach (var e in mapScript.Events.Where(e => wanted.Contains(e.ID)))
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var ins = e.Instructions[k];
                if (ins.Bank != 2003)
                    continue;
                bool range = ins.ID is 17 or 22 or 63;
                if (!range && ins.ID is not (2 or 62))
                    continue;
                int stateAt = range ? 8 : 4;
                if (ins.ArgData.Length <= stateAt || ins.ArgData[stateAt] == 0)
                    continue;
                // The value at a byte: literal, or each value the map's InitializeEvent calls pass in for it.
                List<int> Values(int at)
                {
                    var p = e.Parameters.FirstOrDefault(p => p.InstructionIndex == k && p.TargetStartByte == at);
                    if (p is null)
                        return [BitConverter.ToInt32(ins.ArgData, at)];
                    return inits.GetValueOrDefault(e.ID, []).Where(i => i.ArgData.Length >= 8 + p.SourceStartByte + 4)
                        .Select(i => BitConverter.ToInt32(i.ArgData, 8 + (int)p.SourceStartByte)).ToList();
                }
                var firsts = Values(0);
                var lasts = range ? Values(4) : firsts;
                for (int n = 0; n < firsts.Count && n < lasts.Count; n++)
                    for (long f = firsts[n], last = lasts[n]; f <= last && last - f < 1000; f++)
                        if (f != defeated && f >= ds3.Ds3FlagBase && f < ds3.Ds3FlagBase + 10_000)
                            flags.Add((uint)f);
            }
        return flags.ToList();
    }

    /// <summary>
    /// The flags a fight's start waits for that the fight itself never turns on: in the fight's events that show a
    /// boss health bar, each IF Event Flag (3[00]) on the main group that waits for a literal flag of the map to be on,
    /// where the flag is not one of the fight's own (<paramref name="own"/>: defeated, entry, first encounter, the
    /// flags its events turn on) and an event outside the fight turns it on. The Nameless King (1.0.863): 13205860
    /// keeps both kings disabled until 13200445 is on, which only the bell (13205440) turns on, so the F1 warp landed
    /// in an empty arena. The warp turns these on (<see cref="AddWarps"/>); the map's own events then do what follows
    /// from them (13205441 sets Archdragon Peak's storm state).
    /// <para>DS3 forms (DarkScript3 ds3-common.emedf): 3[00] IF Event Flag (group, state, flag type, flag); 2003[02]
    /// Set Event Flag and 2003[62] Set Network-Connected Event Flag (flag, state).</para>
    /// </summary>
    public static List<uint> StartGates(EMEVD mapScript, MapId ds3, IReadOnlyCollection<uint> events, IReadOnlyCollection<uint> own)
    {
        var wanted = events.Select(e => (long)e).ToHashSet();
        var turnedOnOutside = new HashSet<uint>();
        foreach (var e in mapScript.Events.Where(e => !wanted.Contains(e.ID)))
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var ins = e.Instructions[k];
                if (ins.Bank == 2003 && ins.ID is 2 or 62 && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1
                    && !e.Parameters.Any(p => p.InstructionIndex == k))
                    turnedOnOutside.Add(BitConverter.ToUInt32(ins.ArgData, 0));
            }
        var gates = new List<uint>();
        foreach (var e in mapScript.Events.Where(e => wanted.Contains(e.ID) && HealthBars(e).Any()))
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var ins = e.Instructions[k];
                if (ins.Bank != 3 || ins.ID != 0 || ins.ArgData.Length < 8 || ins.ArgData[0] != 0 || ins.ArgData[1] != 1 || ins.ArgData[2] != 0
                    || e.Parameters.Any(p => p.InstructionIndex == k))
                    continue;
                uint flag = BitConverter.ToUInt32(ins.ArgData, 4);
                if (flag >= ds3.Ds3FlagBase && flag < ds3.Ds3FlagBase + 10_000 && !own.Contains(flag) && !wanted.Contains(flag)
                    && turnedOnOutside.Contains(flag) && !gates.Contains(flag))
                    gates.Add(flag);
            }
        return gates;
    }

    /// <summary>
    /// The flags that keep a fight's fog wall shut from outside the fight: an event that is not one of the fight's own
    /// turns the fog wall on (Change Object State 2005[03] (fog, 1)) and then waits on the main group for a literal map
    /// flag to be on (IF Event Flag 3[00]) that another event turns on, before it lets the wall go. Darkeater Midir
    /// (m51, 1.0.965): 15105505 holds fog 5101850 shut with effect 2 until 15100200, which the dragon's own events turn
    /// on (15105232) once the dragon is done with on the way down. The F1 warp lands at that fog wall, past the dragon,
    /// so the wall never opened and the player could not walk in (Devin, 8 Dec). The warp turns these on, as it does
    /// the start gates (<see cref="StartGates"/>); the fog then follows the fight's own fog event (20005820: off until
    /// the first encounter for a boss that has one, as on an ordinary first visit).
    /// </summary>
    public static List<uint> FogGates(EMEVD mapScript, MapId ds3, int fog, IReadOnlyCollection<uint> events, uint defeated)
    {
        var wanted = events.Select(e => (long)e).ToHashSet();
        var turnedOnOutside = new HashSet<uint>();
        foreach (var e in mapScript.Events)
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var ins = e.Instructions[k];
                if (ins.Bank == 2003 && ins.ID is 2 or 62 && ins.ArgData.Length >= 5 && ins.ArgData[4] == 1
                    && !e.Parameters.Any(p => p.InstructionIndex == k))
                    turnedOnOutside.Add(BitConverter.ToUInt32(ins.ArgData, 0));
            }
        var gates = new List<uint>();
        foreach (var e in mapScript.Events.Where(e => !wanted.Contains(e.ID)))
        {
            bool shut = false;
            for (int k = 0; k < e.Instructions.Count; k++)
            {
                var ins = e.Instructions[k];
                bool literal = !e.Parameters.Any(p => p.InstructionIndex == k);
                if (ins.Bank == 2005 && ins.ID == 3 && ins.ArgData.Length >= 5 && literal
                    && BitConverter.ToInt32(ins.ArgData, 0) == fog && ins.ArgData[4] == 1)
                    shut = true;
                else if (shut && literal && ins.Bank == 3 && ins.ID == 0 && ins.ArgData.Length >= 8
                         && ins.ArgData[0] == 0 && ins.ArgData[1] == 1 && ins.ArgData[2] == 0)
                {
                    uint flag = BitConverter.ToUInt32(ins.ArgData, 4);
                    if (flag != defeated && flag >= ds3.Ds3FlagBase && flag < ds3.Ds3FlagBase + 10_000
                        && turnedOnOutside.Contains(flag) && !gates.Contains(flag))
                        gates.Add(flag);
                }
            }
        }
        return gates;
    }

    /// <summary>A DS3 ID's map-local number (0-9999), or -1 for an ID of another map.</summary>
    private static int Local(MapId ds3, long id) =>
        id >= ds3.Ds3FlagBase && id < ds3.Ds3FlagBase + 10_000 ? (int)(id - ds3.Ds3FlagBase)
        : id >= ds3.Ds3EntityBase && id < ds3.Ds3EntityBase + 10_000 ? (int)(id - ds3.Ds3EntityBase) : -1;

    /// <summary>The boss entity itself, or every enemy in the boss entity group.</summary>
    public static HashSet<int> Members(MSB3 msb, int boss)
    {
        var members = new HashSet<int> { boss };
        foreach (var e in msb.Parts.Enemies)
            if (e.EntityID > 0 && e.EntityGroups.Contains(boss))
                members.Add(e.EntityID);
        return members;
    }

    // DS3's Display Boss Health Bar (2003[11]): state, entity, slot, name. Only bars given an entity directly.
    internal static IEnumerable<(int Entity, int Slot)> HealthBars(EMEVD script) => script.Events.SelectMany(HealthBars);

    internal static IEnumerable<(int Entity, int Slot)> HealthBars(EMEVD.Event e)
    {
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins.Bank != 2003 || ins.ID != 11 || ins.ArgData.Length < 12 || ins.ArgData[0] != 1
                    || e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte == 4))
                    continue;
                yield return (BitConverter.ToInt32(ins.ArgData, 4), BitConverter.ToInt16(ins.ArgData, 8));
            }
    }

    /// <summary>
    /// Where the warp lands, on the arena floor:
    /// <list type="number">
    /// <item>a DS3 player point inside the arena area;</item>
    /// <item>a point DS3's scripts warp the player to inside the area (FromSoftware's own landing spots, like Vordt's
    /// post-cutscene point; <paramref name="warpPoints"/>);</item>
    /// <item>the area's centre at the height of the boss's own placement when the boss stands in the area's height
    /// range (+0.5 m): the boss stands on the arena floor;</item>
    /// <item>with the boss outside that range (the area is a strip at the way in), the boss's floor + 0.5 m,
    /// <see cref="ApproachDistance"/> from the boss toward the area. Without a boss, the area's bottom + up to 1.5 m.</item>
    /// </list>
    /// DS3's boss area boxes start well below the floor: Oceiros' at y -51.98 under a floor at -50.0, so the old
    /// "bottom + 1.5 m" put the player 0.5 m inside the floor (1.0.383: stuck, and the fight never started because
    /// the player never entered the area). Friede's starts 1.4 m under hers.
    /// </summary>
    public static (Vector3 Point, string From) ArrivalPoint(MSB3 msb, MSB3.Region area, IReadOnlySet<int>? warpPoints = null,
        IReadOnlySet<int>? boss = null, bool approachBoss = true)
    {
        var inside = msb.Parts.Players.FirstOrDefault(p => Contains(area, p.Position));
        if (inside is not null)
            return (inside.Position, $"player point {inside.Name}");
        var warp = warpPoints is null ? null
            : msb.Regions.GetEntries().FirstOrDefault(r => r.EntityID > 0 && warpPoints.Contains(r.EntityID) && Contains(area, r.Position));
        if (warp is not null)
            return (warp.Position + new Vector3(0, 0.1f, 0), $"DS3 warp point {warp.EntityID}");
        var height = area.Shape switch
        {
            MSB.Shape.Box b => b.Height,
            MSB.Shape.Cylinder c => c.Height,
            _ => 0f,
        };
        var floor = boss is null ? null
            : msb.Parts.Enemies.Where(e => boss.Contains(e.EntityID) && e.Position.Y >= area.Position.Y - 1 && e.Position.Y <= area.Position.Y + Math.Max(height, 1))
                .Select(e => (float?)e.Position.Y).Min();
        if (floor is { } y)
            return (new Vector3(area.Position.X, y + 0.5f, area.Position.Z), $"area {area.Name} at the boss's floor + 0.5 m");
        // The boss stands outside the area's height range: the area is a strip at the arena's way in, not the arena
        // (Iudex Gundyr's 4002800 starts 3.9 m above the floor he kneels on, 37 m from him). Its bottom + 1.5 m put the
        // player in the cemetery passage behind walls, out of sight of a boss whose fight only starts at him (the
        // sword pull, 2026-11-23). Land on the boss's floor instead, ApproachDistance from him toward the area.
        // Only a boss near the area (the same arena: Gundyr 37 m off, 3.9 m below), and not for an intro area, which the
        // player has to walk through (Vordt's gate box).
        var placed = boss is null || !approachBoss ? null
            : msb.Parts.Enemies.Where(e => boss.Contains(e.EntityID)).OrderBy(e => e.EntityID)
                .FirstOrDefault(e => new Vector2(e.Position.X - area.Position.X, e.Position.Z - area.Position.Z).Length() <= ApproachReach
                                     && Math.Abs(e.Position.Y - area.Position.Y) <= ApproachHeight);
        if (placed is not null)
        {
            var toArea = new Vector3(area.Position.X - placed.Position.X, 0, area.Position.Z - placed.Position.Z);
            var distance = toArea.Length();
            var step = distance < 0.1f ? new Vector3(0, 0, ApproachDistance) : toArea / distance * Math.Min(ApproachDistance, distance);
            return (placed.Position + step + new Vector3(0, 0.5f, 0), $"{Math.Min(ApproachDistance, distance):0.#} m from the boss toward area {area.Name}, on the boss's floor + 0.5 m");
        }
        var lift = height > 0 ? Math.Min(height / 2, 1.5f) : 0.5f;
        return (area.Position + new Vector3(0, lift, 0), $"area {area.Name} + {lift:0.##} m");
    }

    /// <summary>
    /// The point <see cref="FogOffset"/> outside a fight's fog wall, on the side away from the fight's area: the wall's
    /// facing axis (MSB yaw 0 looks along -Z), signed away from the area's centre, at the wall's base + 0.3 m. Null when
    /// the wall stands over the area's centre (no side to tell). DS3's fog walls stand at the arena's way in with their
    /// area a few metres behind them (Vordt: 13 m, the Abyss Watchers: 3 m, Friede: 7 m); the Demon Prince's and the
    /// bridge Midir's stand at the top of a drop with the area far below, which only the horizontal side decides.
    /// <para>With the layout given, the point steps further out (<see cref="FogClearSteps"/>) until no placed object
    /// (<see cref="Blocker"/>; fog walls aside, <see cref="IsFogModel"/>) stands within <see cref="FogClearance"/> of it: Midir (1.0.949) landed 3 m out inside the
    /// chapel altar (o512160, 0.6-0.9 m from the point, set right in front of the wall) and could not move. When every
    /// step is blocked the 3 m point stays.</para>
    /// </summary>
    public static (Vector3 Point, string From)? OutsideFog(MSB3.Part fog, MSB3.Region area, MSB3? msb = null,
        Func<string, IReadOnlyList<FLVER2>?>? pieceModels = null)
    {
        var yaw = fog.Rotation.Y * MathF.PI / 180f;
        var axis = new Vector3(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));
        var toFog = new Vector3(fog.Position.X - area.Position.X, 0, fog.Position.Z - area.Position.Z);
        var side = Vector3.Dot(axis, toFog);
        if (Math.Abs(side) < 0.1f)
            return null;
        var outward = axis * MathF.Sign(side);
        var lift = new Vector3(0, 0.3f, 0);
        var blockers = msb?.Parts.Objects.Where(o => o != fog && !IsFogModel(o.ModelName)).ToList() ?? [];
        var pieces = msb is not null && pieceModels is not null ? NearPieces(msb, fog.Position, pieceModels) : [];
        string? BlockedBy(Vector3 at) => Blocker(blockers, at)?.Name ?? PieceBlocker(pieces, at);
        if (blockers.Count > 0 || pieces.Count > 0)
            foreach (var step in FogClearSteps)
            {
                var at = fog.Position + outward * step + lift;
                if (BlockedBy(at) is null)
                    return (at, step == FogOffset
                        ? $"{FogOffset:0.#} m outside the fog wall {fog.EntityID}"
                        : $"{step:0.#} m outside the fog wall {fog.EntityID} (nearer points blocked by {BlockedBy(fog.Position + outward * FogOffset + lift)})");
            }
        var fallback = fog.Position + outward * FogOffset + lift;
        return (fallback, BlockedBy(fallback) is { } still
            ? $"{FogOffset:0.#} m outside the fog wall {fog.EntityID} (every step out to {FogClearSteps[^1]:0.#} m blocked; {still} at {FogOffset:0.#} m)"
            : $"{FogOffset:0.#} m outside the fog wall {fog.EntityID}");
    }

    /// <summary>The first placed object within <see cref="FogClearance"/> across and <see cref="FogClearHeight"/> up or down of a point, or null.</summary>
    public static MSB3.Part? Blocker(IEnumerable<MSB3.Part> objects, Vector3 at) =>
        objects.FirstOrDefault(o => new Vector2(o.Position.X - at.X, o.Position.Z - at.Z).Length() < FogClearance
                                    && Math.Abs(o.Position.Y - at.Y) <= FogClearHeight);

    /// <summary>
    /// The close-up triangles of the map pieces placed within <see cref="FogPieceReach"/> of a fog wall, per piece,
    /// near the wall only. Slave Knight Gael (1.0.971): the warp landed 3 m outside his fog wall, 1.3 and 2.3 m from the
    /// placed rubble m050100_1001/_1009 (map pieces, which the object check never saw); the player stood inside the
    /// rubble and could not move. A piece whose model can't be read is left out.
    /// </summary>
    public static List<(string Piece, List<(Vector3 A, Vector3 B, Vector3 C)> Triangles)> NearPieces(MSB3 msb, Vector3 fog,
        Func<string, IReadOnlyList<FLVER2>?> models)
    {
        var near = new List<(string, List<(Vector3, Vector3, Vector3)>)>();
        foreach (var piece in msb.Parts.MapPieces)
        {
            if (Vector3.Distance(piece.Position, fog) > FogPieceReach)
                continue;
            IReadOnlyList<FLVER2>? flvers;
            try { flvers = models(piece.ModelName); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
            if (flvers is null)
                continue;
            var world = MapStandInTrim.World(piece);
            var close = flvers.SelectMany(f => MapStandInTrim.Triangles(f, world))
                .Where(t => Near(t.A) || Near(t.B) || Near(t.C) || Near((t.A + t.B + t.C) / 3)).ToList();
            if (close.Count > 0)
                near.Add((piece.Name, close));
        }
        return near;
        bool Near(Vector3 p) => new Vector2(p.X - fog.X, p.Z - fog.Z).Length() < FogClearSteps[^1] + 4 && Math.Abs(p.Y - fog.Y) < 6;
    }

    /// <summary>
    /// The first map piece with a triangle through the player's body standing at a landing point (<paramref name="at"/>
    /// is the floor + 0.3 m): a box <see cref="BodyRadius"/> across, from 0.2 m to 1.5 m above <paramref name="at"/>,
    /// so the floor itself and curbs below knee height don't count. Null when the body is clear.
    /// </summary>
    public static string? PieceBlocker(IEnumerable<(string Piece, List<(Vector3 A, Vector3 B, Vector3 C)> Triangles)> pieces, Vector3 at)
    {
        var min = at + new Vector3(-BodyRadius, 0.2f, -BodyRadius);
        var max = at + new Vector3(BodyRadius, 1.5f, BodyRadius);
        foreach (var (piece, triangles) in pieces)
            if (triangles.Any(t => TriangleTouchesBox(t.A, t.B, t.C, min, max)))
                return piece;
        return null;
    }

    /// <summary>Whether a triangle passes through an axis-aligned box (separating axis test: box axes, the triangle's normal, the 9 edge cross axes).</summary>
    public static bool TriangleTouchesBox(Vector3 a, Vector3 b, Vector3 c, Vector3 min, Vector3 max)
    {
        var centre = (min + max) / 2;
        var half = (max - min) / 2;
        Vector3 v0 = a - centre, v1 = b - centre, v2 = c - centre;
        Vector3 e0 = v1 - v0, e1 = v2 - v1, e2 = v0 - v2;
        bool Separated(Vector3 axis)
        {
            if (axis.LengthSquared() < 1e-12f)
                return false;
            float p0 = Vector3.Dot(v0, axis), p1 = Vector3.Dot(v1, axis), p2 = Vector3.Dot(v2, axis);
            float r = half.X * Math.Abs(axis.X) + half.Y * Math.Abs(axis.Y) + half.Z * Math.Abs(axis.Z);
            return Math.Min(p0, Math.Min(p1, p2)) > r || Math.Max(p0, Math.Max(p1, p2)) < -r;
        }
        Vector3[] boxAxes = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];
        foreach (var axis in boxAxes)
            if (Separated(axis))
                return false;
        if (Separated(Vector3.Cross(e0, e1)))
            return false;
        foreach (var box in boxAxes)
            foreach (var edge in new[] { e0, e1, e2 })
                if (Separated(Vector3.Cross(box, edge)))
                    return false;
        return true;
    }

    /// <summary>How far from a fog wall a map piece's origin may stand for its triangles to be checked.</summary>
    public const float FogPieceReach = 60f;

    /// <summary>Half the width of the player's body for the map piece check.</summary>
    public const float BodyRadius = 0.4f;

    /// <summary>DS3's fog walls (o0004xx: boss and area fogs, often stacked at one way in), which the player walks through.</summary>
    public static bool IsFogModel(string model) => model.StartsWith("o0004", StringComparison.OrdinalIgnoreCase);

    /// <summary>How far from a placed object's origin a fog-wall landing has to be (across).</summary>
    public const float FogClearance = 1.5f;

    /// <summary>How far above or below the landing a placed object still blocks it.</summary>
    public const float FogClearHeight = 2.5f;

    /// <summary>The distances out from the fog wall tried in turn, nearest first.</summary>
    public static readonly float[] FogClearSteps = [3f, 3.5f, 4f, 4.5f, 5f, 5.5f, 6f, 6.5f, 7f, 7.5f, 8f];

    /// <summary>How far outside the fog wall the warp lands.</summary>
    public const float FogOffset = 3f;

    /// <summary>
    /// Where the warp lands for a fight whose first encounter waits for a talk (<see cref="TalkGate"/>):
    /// <see cref="TalkLanding"/> from the talk's character toward the fight's area, on that character's floor + 0.5 m.
    /// When the event that waits for the talk then warps the player with its cutscene (Friede's 14505810: cutscene
    /// 45000000 to point 4502810, 10.8 m from Ariandel, clear of the bowl in front of him), that point is used
    /// instead while it lies within <see cref="TalkWarpReach"/> of the character: DS3 itself stands the player there.
    /// Null when the layout doesn't hold the character.
    /// <para>Friede (1.0.894): the warp landed at the fight area's warp point (4502812, the second stage's), 41 m from
    /// Father Ariandel, and the arrive event turned the first-encounter and entry flags on while the map's own event
    /// (14505810) still waited for the talk. The first-encounter flag is saved and the entry flag is not, so after any
    /// load (the test's player died on arrival) the event took its "met before" branch and waited for an entry flag only
    /// the fog wall sets, and the talk event ended: no prompt, no fight. DS3's own order is the talk, the intro
    /// cutscene, the health bar, then the first-encounter flag, which makes 20005800 turn the entry flag on; landing
    /// at the talk leaves all of that to the map's events.</para>
    /// </summary>
    public static (Vector3 Point, string From)? TalkPoint(MSB3 msb, int talkEntity, MSB3.Region area, IReadOnlyCollection<int>? warpPoints = null)
    {
        var who = talkEntity > 0 ? msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == talkEntity) : null;
        if (who is null)
            return null;
        var warp = warpPoints is null ? null
            : msb.Regions.GetEntries().Where(r => r.EntityID > 0 && warpPoints.Contains(r.EntityID)
                                                  && Vector3.Distance(r.Position, who.Position) <= TalkWarpReach)
                .OrderBy(r => Vector3.Distance(r.Position, who.Position)).FirstOrDefault();
        if (warp is not null)
            return (warp.Position + new Vector3(0, 0.1f, 0),
                $"the talk event's player warp point {warp.EntityID}, {Vector3.Distance(warp.Position, who.Position):0.#} m from the talk at {talkEntity}");
        var toArea = new Vector3(area.Position.X - who.Position.X, 0, area.Position.Z - who.Position.Z);
        var distance = toArea.Length();
        var step = distance < 0.1f ? new Vector3(0, 0, TalkLanding) : toArea / distance * Math.Min(TalkLanding, distance);
        return (who.Position + step + new Vector3(0, 0.5f, 0),
            $"{Math.Min(TalkLanding, distance):0.#} m from the talk at {talkEntity} toward area {area.Name}, on its floor + 0.5 m");
    }

    /// <summary>How far from the talk's character the warp lands (inside <see cref="TalkReach"/>, so the talk flags turn on at once).</summary>
    public const float TalkLanding = 7f;

    /// <summary>How far from the talk's character the talk event's own player warp point may lie to be the landing.</summary>
    public const float TalkWarpReach = 20f;

    /// <summary>
    /// The points the event that turns a first-encounter flag on warps the player to with a cutscene
    /// (Play Cutscene and Warp Player, 2002[04]: cutscene, method, point, ...).
    /// </summary>
    public static List<int> TalkWarpPoints(EMEVD mapScript, int firstEncounter)
    {
        var points = new List<int>();
        foreach (var e in mapScript.Events)
        {
            if (!FlagsTurnedOn(e.Instructions.Where(i => i.Bank == 2003)).Contains(firstEncounter))
                continue;
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins.Bank == 2002 && ins.ID == 4 && ins.ArgData.Length >= 12 && !e.Parameters.Any(p => p.InstructionIndex == i)
                    && BitConverter.ToInt32(ins.ArgData, 8) is > 0 and var point && !points.Contains(point))
                    points.Add(point);
            }
        }
        return points;
    }

    /// <summary>How far from a boss outside its area's height range the warp lands (<see cref="ArrivalPoint"/>).</summary>
    public const float ApproachDistance = 8f;

    /// <summary>How far (across, and up or down) a boss may stand from its area to be approached instead.</summary>
    public const float ApproachReach = 60f, ApproachHeight = 20f;

    /// <summary>Whether a point lies in a DS3 region (box, cylinder or sphere; boxes and cylinders rest on their position).</summary>
    public static bool Contains(MSB3.Region area, Vector3 p)
    {
        var d = p - area.Position;
        // Rotate into the region's frame (DS3 regions turn about Y; degrees).
        var yaw = -area.Rotation.Y * MathF.PI / 180f;
        var local = new Vector3(d.X * MathF.Cos(yaw) + d.Z * MathF.Sin(yaw), d.Y, -d.X * MathF.Sin(yaw) + d.Z * MathF.Cos(yaw));
        return area.Shape switch
        {
            MSB.Shape.Box b => Math.Abs(local.X) <= b.Width / 2 && Math.Abs(local.Z) <= b.Depth / 2 && local.Y >= 0 && local.Y <= b.Height,
            MSB.Shape.Cylinder c => local.X * local.X + local.Z * local.Z <= c.Radius * c.Radius && local.Y >= 0 && local.Y <= c.Height,
            MSB.Shape.Sphere s => d.LengthSquared() <= s.Radius * s.Radius,
            _ => false,
        };
    }

    /// <summary>
    /// Adds an arrival point (a player part copied from the layout's run start) for each fight whose boss was placed
    /// in the layout, and returns those fights in the slot's IDs. A fight whose boss isn't in the layout (the
    /// Champion Gundyr of the Untended Graves state, left out) gets no warp.
    /// </summary>
    /// <param name="rosters">What co-op wave survival's rosters copy (<see cref="WaveRosters.Sources"/>); null: no rosters.</param>
    public static List<Arena> Place(MSBE msb, MSB3 ds3Msb, IEnumerable<Fight> fights, MapSlots.Slot slot, List<string> notes,
        WaveRosters.Sources? rosters = null)
    {
        var (ds3, er) = (slot.Ds3, slot.Er);
        var template = msb.Parts.Players.FirstOrDefault(p => p.EntityID == (uint)MsbPort.StartEntityId(er)) ?? msb.Parts.Players.FirstOrDefault();
        var placed = new HashSet<uint>(msb.Parts.Enemies.Where(e => e.EntityID > 0).Select(e => e.EntityID));
        var taken = new HashSet<uint>(msb.Parts.GetEntries().Select(p => p.EntityID).Concat(msb.Regions.GetEntries().Select(r => (uint)r.EntityID)));
        var arenas = new List<Arena>();
        int number = 0, waveNumber = 0, rosterNumber = 0;
        var fightList = fights.ToList();
        // Co-op rosters: the map's ordinary enemy kinds (no boss fight's characters) and its bosses, each fight's own first.
        var ds3BossMembers = fightList.SelectMany(f => Members(ds3Msb, f.Boss)).ToHashSet();
        var kinds = rosters is null ? [] : WaveRosters.Kinds(msb, ds3Msb, rosters, ds3BossMembers);
        var bonfires = WaveRosters.BonfirePositions(ds3Msb, ds3);
        // How strong each ported character's area is, by DS3's rows: the port's aren't written yet (AreaStrength).
        var levels = new Dictionary<int, int?>();
        if (rosters?.LevelOf is { } levelOf)
        {
            var parts = msb.Parts.Enemies.GroupBy(e => e.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().NPCParamID, StringComparer.Ordinal);
            foreach (var e in ds3Msb.Parts.Enemies)
                if (rosters.PartNames.TryGetValue(e.Name, out var erName) && parts.TryGetValue(erName, out int row) && !levels.ContainsKey(row))
                    levels[row] = levelOf(e.NPCParamID);
        }
        // A helper that attacks unseen is no boss for a wave (Lothric on his brother's back, the Demon Prince's orbs).
        var unseen = rosters is not { Unseen: { } drawnNever } ? []
            : ds3Msb.Parts.Enemies.Where(e => drawnNever(e.ModelName)).Select(e => rosters.PartNames.GetValueOrDefault(e.Name)).OfType<string>().ToHashSet();
        // Each fight's boss as the waves copy it: with the fight's own scripts and partners where it has them (BossKits).
        var bossKinds = new List<(Fight Fight, WaveRosters.BossKind Kind)>();
        foreach (var f in fightList)
        {
            var ms = Members(ds3Msb, f.Boss).Select(m => (uint)ds3.MoveEntity(m, er)).ToHashSet();
            if (msb.Parts.Enemies.Where(e => ms.Contains(e.EntityID) && !unseen.Contains(e.Name)).OrderBy(e => e.EntityID).FirstOrDefault() is not { } plain)
                continue;
            var kind = WaveRosters.BossKind.Of(plain, rosters?.Kits?.FirstOrDefault(k => k.Map == ds3 && k.Defeated == f.Defeated),
                entity => (uint)ds3.MoveEntity(entity, er) is var moved ? msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == moved) : null, notes);
            if (!bossKinds.Any(b => b.Kind.Part.ModelName == kind.Part.ModelName && b.Kind.Part.NPCParamID == kind.Part.NPCParamID))
                bossKinds.Add((f, kind));
        }
        foreach (var f in fightList)
        {
            var members = Members(ds3Msb, f.Boss).Select(m => (uint)ds3.MoveEntity(m, er)).ToList();
            if (!members.Any(placed.Contains))
            {
                notes.Add($"boss arenas: {f.Name} ({f.Defeated}) left out: its boss isn't in the layout");
                continue;
            }
            if (template is null)
            {
                notes.Add("boss arenas: the layout has no player point to copy");
                break;
            }
            uint entity;
            do
                entity = (uint)(er.EntityBase + FirstPointNumber + number++);
            while (taken.Contains(entity) && number < 30);
            if (taken.Contains(entity))
                break;
            taken.Add(entity);
            var part = (MSBE.Part.Player)template.DeepCopy();
            part.Name = $"c0000_{entity % 10_000:D4}";
            part.InstanceID = (int)(entity % 10_000);
            part.EntityID = entity;
            part.Position = f.Point;
            // Face the boss: the start point's own heading sent a tester walking off from a boss 66 m away (Midir).
            var talkAt = f.LandsAtTalk ? (uint)ds3.MoveEntity(f.TalkEntity, er) : 0;
            // Walking in: face the fog wall.
            var fogAt = f.WalksIn ? ds3Msb.Parts.Objects.FirstOrDefault(o => o.EntityID == f.FogWall)?.Position : null;
            var faceTo = fogAt ?? (msb.Parts.Enemies.FirstOrDefault(e => talkAt > 0 && e.EntityID == talkAt)
                 ?? msb.Parts.Enemies.FirstOrDefault(e => members.Contains(e.EntityID)))?.Position;
            if (faceTo is { } target && FacingYaw(f.Point, target) is { } yaw)
                part.Rotation = new Vector3(0, yaw, 0);
            msb.Parts.Players.Add(part);
            // Wave survival: a second point where the boss itself stands (the arena's middle, roughly), facing the way
            // the player came in. Its warp turns the defeated flag on, so the map loads with the boss beaten.
            var bossPart = msb.Parts.Enemies.Where(e => members.Contains(e.EntityID)).OrderBy(e => e.EntityID).FirstOrDefault();
            uint wavePoint = 0;
            if (bossPart is not null)
            {
                uint we;
                do
                    we = (uint)(er.EntityBase + FirstWavePointNumber + waveNumber++);
                while (taken.Contains(we) && waveNumber < 30);
                if (!taken.Contains(we))
                {
                    taken.Add(we);
                    var wp = (MSBE.Part.Player)template.DeepCopy();
                    wp.Name = $"c0000_{we % 10_000:D4}";
                    wp.InstanceID = (int)(we % 10_000);
                    wp.EntityID = we;
                    wp.Position = bossPart.Position + new Vector3(0, 0.3f, 0);
                    if (FacingYaw(bossPart.Position, f.Point) is { } wy)
                        wp.Rotation = new Vector3(0, wy, 0);
                    msb.Parts.Players.Add(wp);
                    wavePoint = we;
                }
            }
            WaveRosters.Roster? roster = null;
            if (wavePoint > 0 && rosters is not null && bossPart is not null)
            {
                var own = bossKinds.OrderBy(b => b.Fight == f ? 0 : 1).Select(b => b.Kind).ToList(); // the arena's own first
                roster = WaveRosters.Place(msb, er, bossPart, bossPart.Position, f.Point, f.Radius, kinds, own, bonfires, taken, ref rosterNumber, notes,
                    rosters.Floor, row => levels.GetValueOrDefault(row));
            }
            // Elden Ring's wave rooms mix in this map's kinds and this boss (in rooms at least as large as this arena).
            if (rosters is not null && bossPart is not null)
                WaveRosters.MixPool.Register(kinds, [(bossKinds.FirstOrDefault(b => b.Fight == f).Kind ?? bossPart, f.Radius, f.Name)]);
            uint Move(uint id) => id == 0 ? 0 : (uint)ds3.MoveEntity((int)id, er);
            // The fight's events and the flags they turn on are both reset by turning their flag off.
            var reset = f.Events.Concat(f.StateFlags).Distinct().ToList();
            arenas.Add(new Arena(ds3, er, slot.Name, f.Name, Move(f.Defeated), Move(f.Entry), Move(f.FirstEncounter),
                reset.Select(Move).ToList(), entity)
            {
                TalkFlags = f.TalkFlags,
                TalkEntity = Move((uint)f.TalkEntity),
                Ceremony = MapStates.BossCeremony(ds3Msb, ds3, Members(ds3Msb, f.Boss)),
                Ds3Defeated = f.Defeated,
                Ds3Entry = f.Entry,
                Ds3FirstEncounter = f.FirstEncounter,
                Ds3Events = reset,
                Ds3Gates = f.Gates,
                Ds3Music = f.Direct?.Music ?? [],
                LandsAtIntro = f.IntroArea > 0 && !f.WalksIn,
                LandsAtTalk = f.LandsAtTalk,
                WalksIn = f.WalksIn,
                AreaEntity = f.Area > 0 ? (uint)ds3.MoveEntity(f.Area, er) : 0,
                ArrivesInArea = f.ArrivesInArea && f.IntroArea <= 0,
                PlaysOwnIntro = f.OwnIntro > 0,
                Wake = f.Direct?.Wake.Select(w => Move((uint)w)).ToList() ?? [],
                Solid = f.Direct?.Solid.Select(w => Move((uint)w)).ToList() ?? [],
                Bars = f.Direct?.Bars.Select(b => (Move((uint)b.Entity), (short)b.Slot, (int)MapText.Name(b.Name))).ToList() ?? [],
                Ds3StartFlags = f.Direct?.Flags.Select(x => (uint)x).ToList() ?? [],
                WavePointEntity = wavePoint,
                Radius = f.Radius,
                Members = members.Where(placed.Contains).ToList(),
                Roster = roster,
            });
            if (wavePoint > 0)
                notes.Add($"boss arenas: {f.Name} wave survival point {wavePoint} at the boss's spot, arena radius {f.Radius:0.#} m");
            if (f.Direct is { } d)
                notes.Add($"boss arenas: {f.Name} is started by the map's own event(s) {string.Join(", ", d.StartEvents)} (no 20005800): "
                          + $"the warp wakes {string.Join(", ", d.Wake)}, shows {d.Bars.Count} bar(s) and turns on {string.Join(", ", d.Flags)}"
                          + (d.Music.Count > 0 ? $"; music region(s) {string.Join(", ", d.Music)} switched on" : ""));
            if (f.Gates.Count > 0)
                notes.Add($"boss arenas: {f.Name}'s start waits for {string.Join(", ", f.Gates)}, which the fight's own events never turn on: the warp turns "
                          + (f.Gates.Count == 1 ? "it" : "them") + " on");
            if (f.OwnIntro > 0)
                notes.Add($"boss arenas: {f.Name}'s own event plays its intro (cutscene {f.OwnIntro}) once the entry flag is on: the warp leaves the first encounter off");
            if (f.TalkFlags.Count > 0)
                notes.Add($"boss arenas: {f.Name}'s first encounter waits for {string.Join(", ", f.TalkFlags)}, which only a talk sets: "
                          + $"turned on within {TalkReach} m of {f.TalkEntity}"
                          + (f.LandsAtTalk ? "; the warp lands at the talk and the map's own event begins the fight from it" : ""));
            if (f.WalksIn)
                notes.Add($"boss arenas: {f.Name}: the warp lands outside the fog wall {f.FogWall}; the player walks in and the map's own events start the fight");
            notes.Add($"boss arenas: {f.Name} lands at {f.Point.X:0.#} {f.Point.Y:0.#} {f.Point.Z:0.#} ({f.PointFrom}), entity {entity}; "
                      + $"flags: defeated {Move(f.Defeated)}, entry {Move(f.Entry)}, first encounter {Move(f.FirstEncounter)}; {f.Events.Count} fight events and {f.StateFlags.Count} fight flags reset"
                      + (f.ArrivesInArea && f.IntroArea <= 0 ? $"; entry set once the player stands in area {(f.Area > 0 ? ds3.MoveEntity(f.Area, er) : 0)}" : ""));
        }
        return arenas;
    }

    // ---- The warp events in common.emevd ----

    private const byte On = 1, Off = 0, EventFlagType = 0;

    /// <summary>
    /// Adds (or replaces) two events per arena in common.emevd and starts both from the constructor. The warp event
    /// waits for its request flag, resets the fight's flags, marks the fight pending (a saved flag) and warps. The
    /// arrive event waits for the pending flag, the map and the player in it, and then begins the fight.
    /// <para>Two events because nothing after a Warp Player in the same event ever ran: the warp's map load starts the
    /// events of common.emevd over (1.0.636, Deacons of the Deep: banners after the warp never showed and the entry flag
    /// never turned on, while the map's own events did run). The F1 cutscene tab found the same in 1.0.442 and split its
    /// events the same way (<see cref="CutsceneMenu"/>). The pending flag must be in the saved range: probe 25 tried a
    /// pending flag in 2000-2999, which the load cleared before anything could read it.</para>
    /// </summary>
    /// <param name="moveFlag">Moves a DS3 flag the way the converted scripts did (for the talk flags); null: no talk events.</param>
    /// <param name="musicSwitch">The switch flag of a DS3 music region (<see cref="MapMusic.Plan.SwitchFor"/>); null: no music lines.</param>
    public static void AddWarps(EMEVD common, IReadOnlyList<Arena> arenas, Func<long, long>? moveFlag = null, Func<long, uint>? musicSwitch = null)
    {
        common.Events.RemoveAll(e => IsArenaEvent(e.ID) || IsTalkEvent(e.ID) || WaveRosters.IsFlowEvent(e.ID));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
        {
            constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            common.Events.Insert(0, constructor);
        }
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8
                                                && (IsArenaEvent(BitConverter.ToUInt32(i.ArgData, 4)) || IsTalkEvent(BitConverter.ToUInt32(i.ArgData, 4))
                                                    || WaveRosters.IsFlowEvent(BitConverter.ToUInt32(i.ArgData, 4))));
        for (int i = 0; i < arenas.Count; i++)
        {
            var a = arenas[i];
            if (a.Index < 0 || a.Index >= MaxFights)
                throw new ArgumentOutOfRangeException(nameof(arenas), $"boss arena index {a.Index}");
            var e = new EMEVD.Event(EventId(a.Index), EMEVD.Event.RestBehaviorType.Default);
            var m = a.Er;
            // The fight's flags as the converted scripts number them (the slot's map flags only where the game keeps them).
            uint Flag(uint ds3, uint moved) => moveFlag is not null && ds3 > 0 ? (uint)moveFlag(ds3) : moved;
            a = a with
            {
                Defeated = Flag(a.Ds3Defeated, a.Defeated),
                Entry = Flag(a.Ds3Entry, a.Entry),
                FirstEncounter = Flag(a.Ds3FirstEncounter, a.FirstEncounter),
                // An event and the flag of the same number move alike, so moving the event as a flag gives its flag.
                Events = moveFlag is not null && a.Ds3Events.Count == a.Events.Count
                    ? a.Ds3Events.Select((ds3, k) => Flag(ds3, a.Events[k])).ToList() : a.Events,
            };
            e.Instructions.Add(RunEvents.Make(1003, 0, On, EventFlagType, RequestFlag(a.Index)));
            e.Instructions.Add(SetFlag(RequestFlag(a.Index), Off));
            e.Instructions.Add(SetFlag(RunEvents.Ds3RunActive, On));
            // A normal fight here: no co-op wave run stays on (its roster would stay switched off anyway).
            e.Instructions.AddRange(WaveRosters.AllOff());
            // Before the warp: the map's events read these when the map loads.
            e.Instructions.Add(SetFlag(a.Defeated, Off));
            e.Instructions.Add(SetFlag(a.Entry, Off));
            if (a.FirstEncounter > 0)
                e.Instructions.Add(SetFlag(a.FirstEncounter, Off));
            foreach (var id in a.Events)
                e.Instructions.Add(SetFlag(id, Off));
            // Landing in the boss's intro area, the map's own event shows the boss and turns the first encounter on
            // (after its intro cutscene); turning it on here would begin the fight before the boss appears.
            // The same for a fight that begins with a talk (Friede): the map's event plays the intro from the prompt.
            if (!a.LandsAtIntro && !a.LandsAtTalk && !a.WalksIn)
                e.Instructions.Add(SetFlag(PendingFlag(a.Index), On));
            // What the fight's start waits for from outside the fight (the Nameless King's bell): on before the map loads.
            foreach (var gate in a.Ds3Gates)
                e.Instructions.Add(SetFlag(moveFlag is not null ? (uint)moveFlag(gate) : (uint)a.Ds3.MoveEntity((int)gate, a.Er), On));
            // The map loads in the state the boss stands in (Champion Gundyr: the Untended Graves; Iudex: Firelink's).
            e.Instructions.AddRange(MapStates.Enter(a.Ds3, a.Ceremony));
            e.Instructions.Add(RunEvents.Make(2003, 14, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index, a.PointEntity, 0));
            e.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));
            common.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, EventId(a.Index), 0u));

            // After the load: once the map is loaded, the player stands in it and its events have started, begin the fight.
            if (!a.LandsAtIntro && !a.LandsAtTalk && !a.WalksIn)
            {
                var arrive = new EMEVD.Event(ArriveEventId(a.Index), EMEVD.Event.RestBehaviorType.Default);
                arrive.Instructions.Add(RunEvents.Make(1003, 0, On, EventFlagType, PendingFlag(a.Index)));
                arrive.Instructions.Add(RunEvents.Make(3, 30, (sbyte)0, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index));
                arrive.Instructions.Add(RunEvents.Make(3, 8, (sbyte)0, On, (sbyte)m.Area, (sbyte)m.Block, (sbyte)m.Region, (sbyte)m.Index));
                arrive.Instructions.Add(RunEvents.Make(1001, 0, 2f));
                // Cleared first, so a fight left before it began doesn't start on a later, ordinary visit.
                arrive.Instructions.Add(SetFlag(PendingFlag(a.Index), Off));
                // The fight's events and music need the player in the fight area when the entry flag turns on
                // (ArrivesInArea): wait for that (at once when the player hasn't moved; else when they step back in).
                if (a.ArrivesInArea && a.AreaEntity > 0)
                    arrive.Instructions.Add(RunEvents.Make(3, 2, (sbyte)0, On, 10000u, a.AreaEntity, 1));
                // A fight whose own event plays the intro and then turns the first encounter on (OwnIntro) only needs
                // the entry flag; turning the first encounter on here would skip the intro.
                if (a.FirstEncounter > 0 && !a.PlaysOwnIntro)
                    arrive.Instructions.Add(SetFlag(a.FirstEncounter, On));
                arrive.Instructions.Add(SetFlag(a.Entry, On));
                // A fight the map's own events start: do what the start event does once its conditions pass (wake the
                // boss and its party, show the bars, turn the fight's flags on). Elden Ring forms: 2004[05] Change
                // Character Enable State and 2004[01] Set Character AI State (entity, state), 2003[11] Display Boss
                // Health Bar (state, entity, slot, name), 2004[39] Change Character Collision State (entity, state).
                foreach (var flag in a.Ds3StartFlags)
                    arrive.Instructions.Add(SetFlag(moveFlag is not null ? (uint)moveFlag(flag) : (uint)a.Ds3.MoveEntity((int)flag, a.Er), On));
                foreach (var w in a.Wake)
                {
                    arrive.Instructions.Add(RunEvents.Make(2004, 5, w, On));
                    arrive.Instructions.Add(RunEvents.Make(2004, 1, w, On));
                    if (a.Solid.Contains(w))
                        arrive.Instructions.Add(RunEvents.Make(2004, 39, w, On));
                }
                foreach (var (entity, slot, name) in a.Bars)
                    arrive.Instructions.Add(RunEvents.Make(2003, 11, (sbyte)1, entity, slot, name));
                // The start event's Enable Boss Map Sound lines: the tracks' switch flags, as the converted scripts set them.
                if (musicSwitch is not null)
                    foreach (var region in a.Ds3Music)
                        if (musicSwitch(region) is > 0 and var flag && flag != MapMusic.Plan.SpareFlag)
                            arrive.Instructions.Add(SetFlag(flag, On));
                arrive.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));
                common.Events.Add(arrive);
                constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, ArriveEventId(a.Index), 0u));
            }

            if (a.WavePointEntity > 0)
            {
                // Every WaveRosters.MoveEvery waves the run moves to the next DS3 arena with a roster (in list order).
                var ring = arenas.Where(x => x.WavePointEntity > 0 && x.Roster is not null).ToList();
                int at = ring.IndexOf(a);
                uint next = at >= 0 && ring.Count > 1 ? WaveRequestFlag(ring[(at + 1) % ring.Count].Index) : 0;
                AddWaveWarp(common, constructor, a, next);
            }

            // The talk a fight's first encounter waits for: turned on when the player comes near (TalkGate).
            if (moveFlag is not null && a.TalkFlags.Count > 0 && a.TalkEntity > 0)
            {
                var t = new EMEVD.Event(TalkEventId(a.Index), EMEVD.Event.RestBehaviorType.Default);
                t.Instructions.Add(RunEvents.Make(1003, 2, (byte)0, On, EventFlagType, a.Defeated));
                if (a.FirstEncounter > 0)
                    t.Instructions.Add(RunEvents.Make(1003, 2, (byte)0, On, EventFlagType, a.FirstEncounter));
                // IF Entity In/Outside Radius Of Entity: group 0, inside, the player, the talk entity, reach, 1.
                t.Instructions.Add(RunEvents.Make(3, 3, (sbyte)0, On, 10000u, a.TalkEntity, TalkReach, 1));
                foreach (var flag in a.TalkFlags)
                    t.Instructions.Add(SetFlag((uint)moveFlag(flag), On));
                common.Events.Add(t);
                constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, TalkEventId(a.Index), 0u));
            }
        }
    }

    /// <summary>
    /// Wave survival's warp (TestMenu waves.c), in the arena's upper-half numbers (<see cref="WaveOffset"/>): the
    /// fight's defeated flag on before the load, so the map's own events leave the boss out and its fog walls down,
    /// then a warp to the boss's spot; after the load the arrive event switches the boss's characters off in case a
    /// map event still shows them, and turns the pending flag off, which tells the test menu the player has arrived.
    /// The arena's normal F1 warp turns the defeated flag off again, so the boss can still be fought afterwards.
    /// </summary>
    private static void AddWaveWarp(EMEVD common, EMEVD.Event constructor, Arena a, uint nextRequest = 0)
    {
        int wave = WaveOffset + a.Index;
        var m = a.Er;
        var e = new EMEVD.Event(EventId(wave), EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(RunEvents.Make(1003, 0, On, EventFlagType, RequestFlag(wave)));
        e.Instructions.Add(SetFlag(RequestFlag(wave), Off));
        e.Instructions.Add(SetFlag(RunEvents.Ds3RunActive, On));
        e.Instructions.Add(SetFlag(a.Defeated, On));
        e.Instructions.Add(SetFlag(PendingFlag(wave), On));
        if (a.Roster is not null)
            e.Instructions.AddRange(WaveRosters.WarpLines(a.Index));
        e.Instructions.AddRange(MapStates.Enter(a.Ds3, a.Ceremony));
        e.Instructions.Add(RunEvents.Make(2003, 14, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index, a.WavePointEntity, 0));
        e.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));
        common.Events.Add(e);
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, EventId(wave), 0u));

        var arrive = new EMEVD.Event(ArriveEventId(wave), EMEVD.Event.RestBehaviorType.Default);
        arrive.Instructions.Add(RunEvents.Make(1003, 0, On, EventFlagType, PendingFlag(wave)));
        arrive.Instructions.Add(RunEvents.Make(3, 30, (sbyte)0, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index));
        arrive.Instructions.Add(RunEvents.Make(3, 8, (sbyte)0, On, (sbyte)m.Area, (sbyte)m.Block, (sbyte)m.Region, (sbyte)m.Index));
        arrive.Instructions.Add(RunEvents.Make(1001, 0, 2f));
        foreach (var member in a.Members)
            arrive.Instructions.Add(RunEvents.Make(2004, 5, member, Off));
        arrive.Instructions.Add(SetFlag(PendingFlag(wave), Off));
        arrive.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));
        common.Events.Add(arrive);
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, ArriveEventId(wave), 0u));

        // Co-op waves: the arena's flow event (WaveRosters), started on every load; it ends at once unless this arena's run is on.
        if (a.Roster is not null)
        {
            common.Events.Add(WaveRosters.FlowEvent(a.Index, m, a.Roster, nextRequest));
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, WaveRosters.FlowEventId(a.Index), 0u));
        }
    }

    private static EMEVD.Instruction SetFlag(uint flag, byte state) => RunEvents.Make(2003, 66, EventFlagType, flag, state);

    /// <summary>
    /// darksign_bosses.tsv: one line per arena, read by the F1 menu's "Boss arenas" list, the boss rush (the defeated
    /// flag, which tells it the boss is beaten: moved the way the converted scripts moved it when
    /// <paramref name="moveFlag"/> is given, as <see cref="AddWarps"/> does) and wave survival (the wave warp's request
    /// and pending flags and the arena's radius; zeros when the arena has no wave point).
    /// </summary>
    public static IEnumerable<string> ListLines(IEnumerable<Arena> arenas, Func<long, long>? moveFlag = null) =>
        new[] { "# DS3 map\tElden Ring slot\tmap name\tboss\twarp request flag\tdefeated flag\twave warp request flag\twave pending flag\tarena radius m\tco-op active flag\twave value flag\twave value bits\tfighting flag\tready request flag\tready circle x y z (written by DarkSignPorter port-maps)" }
            .Concat(arenas.Select(a => $"{a.Ds3}\t{a.Er}\t{a.MapName}\t{a.Name}\t{RequestFlag(a.Index)}\t"
                                       + (moveFlag is not null && a.Ds3Defeated > 0 ? (uint)moveFlag(a.Ds3Defeated) : a.Defeated)
                                       + (a.WavePointEntity > 0
                                           ? $"\t{WaveRequestFlag(a.Index)}\t{WavePendingFlag(a.Index)}\t{a.Radius.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}"
                                           : "\t0\t0\t0")
                                       + WaveRosters.ListColumns(a.Index, a.WavePointEntity > 0 ? a.Roster : null)));
}
