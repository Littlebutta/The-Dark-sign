using System.Collections.Concurrent;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Boss kits: a DS3 boss's own scripted mechanics, carried with the boss so they work wherever a copy of it stands.
///
/// DS3 keeps part of a boss fight in the boss's map script rather than in the character: Pontiff Sulyvahn's AI plays
/// his phase-change move at half health and sends event message 10; m37's event 13705880 then warps his clone in,
/// gives him SpEffect 10636 and wakes the clone, and only then does his AI go on. The Soul of Cinder is kept alive at
/// the end of his first phase by 14105811, the Nameless King only steps in through 13205861, and Lothric rides his
/// brother because 13415841 puts him there. A copy of such a boss (wave survival's rosters, <see cref="WaveRosters"/>)
/// has its own entity number, which no map script names: Pontiff froze for good at half health, the Soul of Cinder
/// died after one phase and the Nameless King never came.
///
/// For every boss fight in DS3's map scripts (<see cref="BossArenas.Find"/>; the maps listed in <see cref="Ds3Maps"/>
/// that the game files hold, ported or not) the kit is the fight's own events (<see cref="BossArenas.FightEvents"/>, and
/// the deaths DS3's behaviour script decides, <see cref="Ds3DeathRules"/>) that name only the fight's characters, the
/// player and plain values: no objects, effects, sounds, cutscenes, messages or warps to a place (those belong to the
/// arena and are blanked; a boss that jumps between places while it fights uses the arena's own, <see cref="ArenaSpots"/>), nothing that starts other events, and nothing that ends the fight. "The player is in the
/// arena" is taken as true where the region holds the boss's own spot. An event the map starts with values passed in
/// travels once per start, the values filled in. The event that begins the fight stays behind (it waits for its fog
/// wall and plays its cutscene); what it does to the characters for good (immortality, hit masks, SpEffects, parts) is
/// the kit's <see cref="Kit.Setup"/>. The kit's characters are the boss and the other enemies its events name.
///
/// The events go into common_func.emevd as templates (<see cref="AddTo"/>): every character and every flag of the fight
/// is a value the map script passes in, so one template serves every copy in every map. A map script starts a kit for a
/// boss slot of its rosters with one Initialize Common Event line per event (<see cref="StartIn"/>). Each template first
/// waits for the arena's run flag, the slot's <see cref="Out"/> flag (the wave has sent this boss out) and
/// <see cref="Ready"/>; the kit's first event waits for the first two, hides the partners who come in later, wakes the
/// others, applies the setup and turns <see cref="Ready"/> on; its last one turns <see cref="Done"/> on once DS3's own
/// end of the fight has come (the Nameless King dead, not his dragon), which is what the wave waits for.
/// </summary>
public static class BossKits
{
    /// <summary>Stand-ins for a kit's characters and flags while its events convert; each becomes a passed-in value.</summary>
    private const uint EntityBase = 1_190_000_000, FlagBase = 1_180_000_000;
    private static uint KitEntity(int entity) => EntityBase + (uint)(entity % 10_000_000); // DS3's have seven digits; Elden Ring's differ in the last four within a map
    private const uint SpotBase = 1_170_000_000;

    /// <summary>Kit flags: 2500-2999 of the run's block, the part that resets when a map loads (RunEvents).</summary>
    public const uint FirstFlag = RunEvents.FlagBlock + 2500, FlagCount = 500;

    /// <summary>
    /// Flags per boss slot of the arena whose waves run (one arena at a time): the slot's three below, then the fight's
    /// own. Two copies of one boss in different slots so never share a flag. <see cref="ClearLines"/> turns all of them off.
    /// </summary>
    public const int SlotFlags = 50, OwnFlags = 3; // the Deacons' fight takes the most, 41
    public static uint SlotFlag(int slot, int n) => FirstFlag + (uint)(slot * SlotFlags + n);
    /// <summary>On while the wave has the slot's boss out; <see cref="Done"/>: its fight is over; <see cref="Ready"/>: its events may run.</summary>
    public static uint Out(int slot) => SlotFlag(slot, 0);
    public static uint Done(int slot) => SlotFlag(slot, 1);
    public static uint Ready(int slot) => SlotFlag(slot, 2);

    /// <summary>Kit event IDs (each kit's events, then its start and its end): 1600-1999 of the run's block, in common_func.emevd.</summary>
    public const uint FirstEvent = RunEvents.FlagBlock + 1600, EventCount = 400;
    public static bool IsKitEvent(long id) => id >= FirstEvent && id < FirstEvent + EventCount;

    /// <summary>A fight that needs more partners than this stays with its map (its events are left out one by one).</summary>
    public const int MaxCompanions = 4;

    /// <summary>
    /// How long a boss that isn't the fight's last (the Storm King) may lie dead with the last one untouched before the
    /// fight counts as over: the next stage never came, and a wave must not wait for it.
    /// </summary>
    public const float StuckSeconds = 120f;

    /// <summary>DS3's maps with boss fights (base game and both DLCs).</summary>
    public static readonly MapId[] Ds3Maps =
    [
        .. new[]
        {
            "m30_00_00_00", "m30_01_00_00", "m31_00_00_00", "m32_00_00_00", "m33_00_00_00", "m34_01_00_00", "m35_00_00_00",
            "m37_00_00_00", "m38_00_00_00", "m39_00_00_00", "m40_00_00_00", "m41_00_00_00", "m45_00_00_00", "m46_00_00_00",
            "m47_00_00_00", "m50_00_00_00", "m51_00_00_00", "m51_01_00_00",
        }.Select(MapId.Parse),
    ];

    /// <summary>A character of a kit: its DS3 placement.</summary>
    public sealed record Character(int Ds3Entity, string Model, int NpcParam, int ThinkParam);

    /// <summary>One boss's kit, in its own game's IDs.</summary>
    public sealed record Kit(MapId Map, string Name, int Defeated, int Entry, int FirstEncounter, Character Boss,
        IReadOnlyList<Character> Companions, IReadOnlyList<EMEVD.Event> Events)
    {
        public IEnumerable<Character> Characters => Companions.Prepend(Boss);

        /// <summary>A fight of Elden Ring's (<see cref="ErBossKits"/>), whose lines need no conversion.</summary>
        public bool Er { get; init; }

        /// <summary>The characters whose death ends the fight in DS3 (any one of them): 3200851, the Nameless King, not his dragon.</summary>
        public IReadOnlyList<int> Ends { get; init; } = [Boss.Ds3Entity];

        /// <summary>
        /// DS3's own wait for that end, condition lines only: the Demon Prince's asks which of the two demons became him,
        /// so the first one's death ends nothing. Empty: any of <see cref="Ends"/> at no health.
        /// </summary>
        public IReadOnlyList<EMEVD.Instruction> EndWait { get; init; } = [];

        /// <summary>What the event that begins the fight does to its characters for good (DS3's lines).</summary>
        public IReadOnlyList<EMEVD.Instruction> Setup { get; init; } = [];

        /// <summary>Flags that event turns on and the kit's events wait for.</summary>
        public IReadOnlyList<int> StartFlags { get; init; } = [];

        /// <summary>DS3's regions the boss jumps between, each with the arena's place that stands for it (<see cref="ArenaSpots"/>).</summary>
        public IReadOnlyDictionary<int, int> Spots { get; init; } = new Dictionary<int, int>();

        /// <summary>The events that can't run in an arena without such places.</summary>
        public IReadOnlySet<long> NeedSpots { get; init; } = new HashSet<long>();
    }

    // Argument kinds that tie an event to its arena.
    private static readonly HashSet<EventPort.Kind> ArenaKinds =
        [EventPort.Kind.Area, EventPort.Kind.Block, EventPort.Kind.PackedMap, EventPort.Kind.Cutscene, EventPort.Kind.WarpPoint];

    /// <summary>What an event's lines are judged by: the map's enemies and groups, and the regions around the boss's spot.</summary>
    /// <param name="Enemies">The map's enemies by entity ID, without people.</param>
    /// <param name="Groups">The members of each entity group.</param>
    /// <param name="Arena">Regions that hold the boss's spot: the player stands in them for as long as the fight lasts.</param>
    public sealed record Setting(MapId Map, int Defeated, IReadOnlyDictionary<int, MSB3.Part.Enemy> Enemies,
        IReadOnlyDictionary<int, List<int>> Groups, IReadOnlySet<int> Arena)
    {
        /// <summary>The regions the fight's characters jump between (<see cref="Kit.Spots"/>).</summary>
        public IReadOnlyDictionary<int, int> Spots { get; init; } = new Dictionary<int, int>();

        /// <summary>The map is Elden Ring's.</summary>
        public bool Er { get; init; }

        /// <summary>Characters the fight's start hides and nothing ever shows (Malenia's other self, 15000801): lines about them do nothing.</summary>
        public IReadOnlySet<int> Unused { get; init; } = new HashSet<int>();
    }

    // Whether a number (a character's, region's or flag's) belongs to a map.
    private static bool Owns(MapId map, bool er, long id) =>
        er ? id / 10_000 == ErBossArenas.EntityBase(map) / 10_000 : map.OwnsDs3Id(id);

    /// <summary>The kits of one DS3 map's boss fights.</summary>
    /// <param name="deaths">The deaths DS3's behaviour script decides, as events (<see cref="Ds3DeathRules.AddTo"/>).</param>
    public static List<Kit> Find(MSB3 msb, EMEVD script, MapId ds3, Emedf ds3Defs, Func<MSB3.Part.Enemy, string?>? name = null,
        IReadOnlyList<EMEVD.Event>? deaths = null) =>
        Build(msb, script, ds3, BossArenas.Find(msb, script, ds3, name), ds3Defs, deaths);

    /// <summary>The kits of the given fights of one map, DS3's or (<paramref name="er"/>) Elden Ring's, whose layout then comes in DS3's form (<see cref="ErBossKits.View"/>).</summary>
    internal static List<Kit> Build(MSB3 msb, EMEVD script, MapId map, IEnumerable<BossArenas.Fight> fights, Emedf defs,
        IReadOnlyList<EMEVD.Event>? deaths = null, bool er = false)
    {
        // Kit characters: the map's enemies with entity IDs, but not people (c0000: summons, phantoms and NPC bosses
        // like the Champion's Gravetender are built from equipment, so no roster copies them; an event that waits on
        // one would never run).
        var enemies = msb.Parts.Enemies.Where(e => e.EntityID > 0 && !IsPerson(e.ModelName)).GroupBy(e => e.EntityID)
            .ToDictionary(g => g.Key, g => g.First());
        var groups = msb.Parts.Enemies.Where(e => e.EntityID > 0).SelectMany(e => e.EntityGroups.Where(g => g > 0).Select(g => (Group: g, e.EntityID)))
            .GroupBy(x => x.Group).ToDictionary(g => g.Key, g => g.Select(x => x.EntityID).Distinct().ToList());
        var byId = script.Events.GroupBy(e => e.ID).ToDictionary(g => g.Key, g => g.First());
        var bars = BossArenas.HealthBars(script).ToList();
        var kits = new List<Kit>();
        foreach (var f in fights)
        {
            var members = BossArenas.Members(msb, f.Boss).Where(enemies.ContainsKey).ToHashSet();
            if (members.Count == 0)
                continue;
            // The boss is the member with the first health bar (Friede's first stage, Pontiff), else the lowest.
            var main = bars.Where(b => members.Contains(b.Entity)).OrderBy(b => b.Slot).Select(b => b.Entity)
                .DefaultIfEmpty(members.Min()).First();
            var spot = enemies[main].Position + new System.Numerics.Vector3(0, 0.5f, 0);
            var arena = msb.Regions.GetEntries().Where(r => r.EntityID > 0 && BossArenas.Contains(r, spot)).Select(r => r.EntityID).ToHashSet();
            var setting = new Setting(map, (int)f.Defeated, enemies, groups, arena) { Er = er };
            var own = f.Events.Select(id => byId.GetValueOrDefault(id)).OfType<EMEVD.Event>().ToList();
            var start = StartEvent(own, defs, setting, members);
            var started = own.Where(e => e.Parameters.Count > 0).SelectMany(e => Started(script, e)).ToList();
            setting = setting with
            {
                Spots = ArenaSpots.Match(own.Where(e => e.Parameters.Count == 0 && e != start).Concat(started), enemies.ContainsKey,
                    msb.Regions.GetEntries().Where(r => r.EntityID > 0).GroupBy(r => r.EntityID).ToDictionary(g => g.Key, g => g.First().Position)),
                Unused = er && start is not null ? Unused(start, own.Where(e => e.Parameters.Count == 0).Concat(started), enemies.ContainsKey) : new HashSet<int>(),
            };

            var chars = new HashSet<int> { main };
            var chosen = new List<(EMEVD.Event Event, Portability P)>();
            var literal = own.Where(e => e.Parameters.Count == 0 && e != start)
                .Select(e => (Event: e, P: Portable(e, defs, setting))).Where(x => x.P is not null).Select(x => (x.Event, P: x.P!)).ToList();
            // An event belongs to the kit when it names one of the boss's members or a character another kit event
            // names (13415843 of the Twin Princes names the brothers only, whom 13415831 brings in).
            for (var grew = true; grew;)
            {
                grew = false;
                foreach (var x in literal.Where(x => !chosen.Contains(x)).ToList())
                    if ((x.P.Characters.Overlaps(members) || x.P.Characters.Overlaps(chars))
                        && chars.Union(x.P.Characters).Count() <= MaxCompanions + 1)
                    {
                        chars.UnionWith(x.P.Characters);
                        chosen.Add(x);
                        grew = true;
                    }
            }
            // Events started with values passed in, and the deaths: only for the characters the kit has by now (the
            // Deacons' curse is passed around thirty of them).
            // A boss that jumps between places brings those who jump with him (the Crystal Sage's copies are named nowhere else), and one
            // of Elden Ring's those who are started that way (Malenia's four likenesses).
            foreach (var e in started.Where(e => er || e.Instructions.Any(i => setting.Spots.ContainsKey(ArenaSpots.Place(i)))))
                if (Portable(e, defs, setting) is { } p && p.Characters.Overlaps(members) && chars.Union(p.Characters).Count() <= MaxCompanions + 1)
                    chars.UnionWith(p.Characters);
            foreach (var e in started.Concat(deaths ?? []))
                if (Portable(e, defs, setting) is { Characters.Count: > 0 } p && p.Characters.IsSubsetOf(chars))
                    chosen.Add((e, p));
            var events = chosen.OrderBy(x => own.IndexOf(x.Event) is >= 0 and var at ? at : int.MaxValue)
                .Select(x => Stripped(x.Event, x.P, groups, chars)).ToList();
            Signal(events, defs, er);
            var asked = events.SelectMany(e => e.Instructions).SelectMany(i => FlagArgs(i, defs)).ToHashSet();
            var turnedOn = events.SelectMany(TurnedOn).ToHashSet();
            // Flags on by the time the fight begins: those its start turns on, and those it waited for (Gundyr's sword is out).
            var startFlags = start is null ? [] : TurnedOn(start).Where(v => !turnedOn.Contains(v)).Concat(WaitsFor(start))
                .Where(v => v != f.Defeated && v != f.Entry && asked.Contains(v)).Distinct().ToList();
            KeepRunning(events, defs, startFlags.Select(v => (long)v).Append(f.Entry).Append(f.FirstEncounter));
            if (!events.Any(e => e.Instructions.Any(i => i.Bank >= 2000 && EntityArgs(i, defs).Any(chars.Contains))))
                continue; // nothing left without the arena
            // Without places to jump to, what is left must run without them: nobody vanishes and waits to be moved.
            var without = events.Where(e => !e.Instructions.Any(i => setting.Spots.ContainsKey(ArenaSpots.Place(i)) || setting.Spots.ContainsKey(ArenaSpots.Side(i)))).ToList();
            KeepRunning(without, defs, startFlags.Select(v => (long)v).Append(f.Entry).Append(f.FirstEncounter));
            // The boss is who the fight begins with: Gael's health bar names his second stage, whom an event brings in.
            main = FirstStage(events, main, chars);
            Character Of(int entity) => new(entity, enemies[entity].ModelName, enemies[entity].NPCParamID, enemies[entity].ThinkParamID);
            var defeat = own.Append(byId.GetValueOrDefault(f.Defeated)).OfType<EMEVD.Event>().Distinct()
                .Where(e => e.Instructions.Any(i => EndsFight(i, (int)f.Defeated))).ToList();
            var ends = Ends(defeat, (int)f.Defeated, chars);
            kits.Add(new Kit(map, f.Name, (int)f.Defeated, (int)f.Entry, (int)f.FirstEncounter, Of(main),
                chars.Where(c => c != main).Order().Select(Of).ToList(), events)
            {
                Er = er,
                Ends = ends.Count > 0 ? ends : [main],
                EndWait = defeat.Select(e => EndWait(e, defs, setting, chars)).FirstOrDefault(w => w.Count > 0) ?? [],
                Setup = start is null ? [] : Mortal(SetupLines(start, defs, groups, chars), events),
                StartFlags = startFlags,
                Spots = setting.Spots,
                NeedSpots = events.Except(without).Select(e => e.ID).ToHashSet(),
            });
        }
        return kits;
    }

    public static bool IsPerson(string model) => model.StartsWith("c0000", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What a portable event names: the characters it waits on or acts on, the lines to blank, the lines that name a
    /// group of characters (line, the argument's byte, the group), and the conditions that hold in any arena.
    /// </summary>
    public sealed record Portability(HashSet<int> Characters, HashSet<int> Strip, List<(int Line, int At, int Group)> Groups,
        Dictionary<int, EMEVD.Instruction> Held);

    // Commands that act on the arena, the screen or the session, not on a character of the fight.
    private static bool ForArena(EMEVD.Instruction ins) =>
        ins.Bank is 2002 or 2005 or 2006 or 2007 or 2008 or 2010 or 2011 or 2012 // cutscenes, objects, effects, messages, cameras, sounds, collision
        || ins.Bank == 2003 && ins.ID is 4 or 11 or 28 or 36              // item lots, the boss health bar, trophies
        || ins.Bank == 2004 && ins.ID == 30                              // the small health bar goes off for the boss bar
        || ins.Bank == 2009 && ins.ID != 4;                              // summons sent home, the boss room notice

    // Elden Ring's lines for keeping a character loaded and in step between players: nothing of how it fights, so no reason to bring an event.
    private static bool Housekeeping(EMEVD.Instruction ins) => ins.Bank == 2004 && ins.ID is 29 or 34 or 35 or 55; // backread, network rate, talk range

    private static bool EndsFight(EMEVD.Instruction ins, int defeated) =>
        ins.Bank == 2003 && (ins.ID is 12 or 74 // Handle Boss Defeat
            || FlagOn(ins) == defeated);

    // The flag a line turns on by name, 0 for any other line. DS3's Set Event Flag (2003[02]) and its network form (2003[62]): flag, state.
    // Elden Ring's (2003[66], [69]): type, flag, state.
    private static int FlagOn(EMEVD.Instruction ins) => (ins.Bank, ins.ID, ins.ArgData) switch
    {
        (2003, 2 or 62, { Length: >= 5 } a) when a[4] == 1 => BitConverter.ToInt32(a, 0),
        (2003, 66 or 69, { Length: >= 9 } a) when a[0] == 0 && a[8] == 1 => BitConverter.ToInt32(a, 4),
        _ => 0,
    };

    /// <summary>
    /// Whether an event can travel with its boss, or null when it can't: it starts events, ends the fight, or
    /// waits on something that stays with the arena (a region away from the boss, an object, another map's entity, a
    /// person, a cutscene or a warp). Commands that act on the arena are blanked instead, so Friede's phase change still
    /// swaps her for her second stage without the cutscene that hides it in Ariandel's chapel.
    /// </summary>
    public static Portability? Portable(EMEVD.Event e, Emedf defs, Setting at)
    {
        var refs = new HashSet<int>();
        var strip = new HashSet<int>();
        var groups = new List<(int, int, int)>();
        var held = new Dictionary<int, EMEVD.Instruction>();
        var acts = false;
        for (var i = 0; i < e.Instructions.Count; i++)
        {
            var ins = e.Instructions[i];
            var command = ins.Bank >= 2000;
            if (ins.Bank == 2000 && ins.ID is 0 or 6 || EndsFight(ins, at.Defeated))
                return null;
            if (command && (ForArena(ins) || at.Er && Housekeeping(ins)))
            {
                strip.Add(i);
                continue;
            }
            if (at.Spots.ContainsKey(ArenaSpots.Side(ins)))
                continue;
            if (at.Unused.Count > 0 && EntityArgs(ins, defs).Any(at.Unused.Contains))
            {
                if (command)
                    strip.Add(i);
                else if (ins.Bank == 4)
                    held[i] = RunEvents.Make(3, 0, (sbyte)ins.ArgData[0], (byte)1, (byte)0, at.Defeated); // never: a kit's defeated flag stays off
                else
                    return null;
                continue;
            }
            var jumps = at.Spots.ContainsKey(ArenaSpots.Place(ins));
            if (InArena(ins, at) is { } always)
            {
                held[i] = always;
                continue;
            }
            if (defs.Get(ins.Bank, ins.ID) is not { } def)
            {
                if (!command)
                    return null;
                strip.Add(i);
                continue;
            }
            var named = new List<int>();
            var group = new List<(int, int, int)>();
            var arena = false;
            foreach (var arg in def.Args)
            {
                var kind = EventPort.KindOf(arg.Name);
                var v = Emedf.Read(ins.ArgData, arg);
                if (jumps && v == ArenaSpots.Place(ins))
                    continue;
                if (ArenaKinds.Contains(kind) && v > 0)
                    arena = true;
                else if (kind == EventPort.Kind.Entity && v >= 1_000_000)
                {
                    if (Owns(at.Map, at.Er, v) && at.Enemies.ContainsKey((int)v))
                        named.Add((int)v);
                    else if (command && Owns(at.Map, at.Er, v) && at.Groups.ContainsKey((int)v))
                        group.Add((i, arg.Offset, (int)v));
                    else
                        arena = true; // a region, object, person or another map's entity
                }
                // Entities under 1,000,000 are the player (10000) and other global characters.
            }
            if (arena)
            {
                if (!command)
                    return null;
                strip.Add(i);
                continue;
            }
            groups.AddRange(group);
            refs.UnionWith(named);
            if (command && ins.Bank != 2000 && !EventPort.IsNoOp(ins) && group.Count == 0)
                acts = true;
        }
        return acts ? new Portability(refs, strip, groups, held) : null; // nothing left to do once the arena's lines are gone
    }

    /// <summary>
    /// "The player (or one of the fight) stands in this region" as a condition that holds wherever the kit runs: the
    /// arena's own region (it holds the boss's spot) is where the fight is. Skips and jumps on a region (which warp point
    /// is nearer) take the same answer for any region. The fight's defeated flag stays off in a kit, so "is it off"
    /// is true. "Has this event run before" (flag type 1 or 2, number 0) is always no: a copy's fight is a new one, and the
    /// copies in the other slots share the event's own flag. Null for any other line, or a wait on a region elsewhere
    /// (the Greatwood's cave).
    /// </summary>
    private static EMEVD.Instruction? InArena(EMEVD.Instruction ins, Setting at)
    {
        var a = ins.ArgData;
        // IF In/Outside Area (3[02]): group, state, entity, region, count.
        if (ins.Bank == 3 && ins.ID == 2 && a.Length >= 12 && at.Arena.Contains(BitConverter.ToInt32(a, 8))
            && BitConverter.ToInt32(a, 4) is var who && (who < 1_000_000 || at.Enemies.ContainsKey(who)))
            return RunEvents.Make(3, 0, (sbyte)a[0], (byte)(a[1] == 1 ? 0 : 1), (byte)0, at.Defeated);
        // GOTO / SKIP IF Player In/Outside Area (1003[200], [202]): label or lines, state, entity, region, count.
        if (ins.Bank == 1003 && ins.ID is 200 or 202 && a.Length >= 12)
            return RunEvents.Make(1003, ins.ID == 200 ? 101 : 1, a[0], (byte)(a[1] == 1 ? 0 : 1), (byte)0, at.Defeated);
        // IF / WAIT / SKIP / END / GOTO on an event flag: group, lines or label, state, flag type, flag.
        if ((ins.Bank == 3 && ins.ID == 0 || ins.Bank == 1003 && ins.ID is 0 or 1 or 2 or 101) && a.Length >= 8
            && a[2] != 0 && BitConverter.ToInt32(a, 4) == 0)
            return RunEvents.Make(ins.Bank, ins.ID, a[0], a[1], (byte)0, at.Defeated);
        return null;
    }

    /// <summary>
    /// The event that begins the fight: the first of its events that wakes a member (AI on, or its health bar shown) and
    /// waits on something of the arena's (the region behind the fog wall, the bell).
    /// </summary>
    private static EMEVD.Event? StartEvent(IEnumerable<EMEVD.Event> own, Emedf defs, Setting at, IReadOnlySet<int> members)
    {
        bool Member(int entity) => members.Contains(entity) || at.Groups.TryGetValue(entity, out var g) && g.Any(members.Contains);
        bool Wakes(EMEVD.Instruction i) =>
            i.Bank == 2004 && i.ID == 1 && i.ArgData.Length >= 5 && i.ArgData[4] == 1 && Member(BitConverter.ToInt32(i.ArgData, 0))
            || i.Bank == 2003 && i.ID == 11 && i.ArgData.Length >= 8 && i.ArgData[0] == 1 && Member(BitConverter.ToInt32(i.ArgData, 4));
        var strict = at with { Arena = new HashSet<int>() };
        return own.Where(e => e.Parameters.Count == 0 && e.Instructions.Any(Wakes) && !e.Instructions.Any(i => EndsFight(i, at.Defeated)))
            .OrderBy(e => e.ID).FirstOrDefault(e => Portable(e, defs, strict) is null);
    }

    // Whom a fight's start hides by number, but not to kill them after the fight, and none of its events shows.
    private static HashSet<int> Unused(EMEVD.Event start, IEnumerable<EMEVD.Event> events, Func<int, bool> chars)
    {
        static IEnumerable<int> Who(EMEVD.Event e, int id, int state) =>
            e.Instructions.Where(i => i.Bank == 2004 && i.ID == id && i.ArgData.Length >= 5 && (state < 0 || i.ArgData[4] == state)).Select(i => BitConverter.ToInt32(i.ArgData, 0));
        var shown = events.Append(start).SelectMany(e => Who(e, 5, 1)).Concat(Who(start, 4, -1)).ToHashSet();
        return Who(start, 5, 0).Where(c => chars(c) && !shown.Contains(c)).ToHashSet();
    }

    // What of the start event stays with a character: 2004[08]/[21] SpEffects, [12] immortality, [22]/[24] its parts, [26]
    // and [27] display and hit masks, [33] damage passed on, [50] lock-on points, [11] event target.
    private static readonly HashSet<int> SetupIds = [8, 11, 12, 21, 22, 24, 26, 27, 33, 50];

    private static List<EMEVD.Instruction> SetupLines(EMEVD.Event start, Emedf defs, IReadOnlyDictionary<int, List<int>> groups, IReadOnlySet<int> chars)
    {
        var lines = new List<EMEVD.Instruction>();
        foreach (var ins in start.Instructions.Where(i => i.Bank == 2004 && SetupIds.Contains(i.ID)))
        {
            if (defs.Get(ins.Bank, ins.ID) is not { } def)
                continue;
            var data = (byte[])ins.ArgData.Clone();
            var known = true;
            foreach (var arg in def.Args.Where(a => EventPort.KindOf(a.Name) == EventPort.Kind.Entity))
            {
                var v = (int)Emedf.Read(data, arg);
                if (v < 1_000_000 || chars.Contains(v))
                    continue;
                if (OneOf(v, groups, chars) is { } one)
                    BitConverter.TryWriteBytes(data.AsSpan(arg.Offset), one);
                else
                    known = false;
            }
            if (known && EntityArgs(new EMEVD.Instruction(ins.Bank, ins.ID, data), defs).Any(chars.Contains))
                lines.Add(new EMEVD.Instruction(ins.Bank, ins.ID, data));
        }
        return lines;
    }

    // Set Character Immortality (2004[12]) keeps a boss alive for the event that begins its next half (Malenia's 15002811). Without
    // an event that ends it, nobody could win.
    private static List<EMEVD.Instruction> Mortal(List<EMEVD.Instruction> setup, IReadOnlyList<EMEVD.Event> events)
    {
        static bool Sets(EMEVD.Instruction i, int who, byte state) =>
            i is { Bank: 2004, ID: 12, ArgData.Length: >= 5 } && BitConverter.ToInt32(i.ArgData, 0) == who && i.ArgData[4] == state;
        setup.RemoveAll(s => s is { Bank: 2004, ID: 12 } && BitConverter.ToInt32(s.ArgData, 0) is var who && Sets(s, who, 1)
                             && !events.Any(e => e.Instructions.Any(i => Sets(i, who, 0))));
        return setup;
    }

    // The kit's only character in a group ("the demon in pain and his orbs"), or null when it has none or several.
    private static int? OneOf(int group, IReadOnlyDictionary<int, List<int>> groups, IReadOnlySet<int> chars) =>
        groups.TryGetValue(group, out var members) && members.Where(chars.Contains).ToList() is [var one] ? one : null;

    // The event with its arena lines blanked (a line that does nothing keeps every skip count right), its "in the arena"
    // conditions answered and its groups pointed at the kit's character.
    private static EMEVD.Event Stripped(EMEVD.Event e, Portability p, IReadOnlyDictionary<int, List<int>> groups, IReadOnlySet<int> chars)
    {
        var copy = new EMEVD.Event(e.ID, e.RestBehavior);
        for (var i = 0; i < e.Instructions.Count; i++)
        {
            var ins = p.Held.GetValueOrDefault(i) ?? e.Instructions[i];
            var blank = p.Strip.Contains(i);
            foreach (var (_, at, group) in p.Groups.Where(g => g.Line == i))
                if (OneOf(group, groups, chars) is { } one)
                {
                    var data = (byte[])ins.ArgData.Clone();
                    BitConverter.TryWriteBytes(data.AsSpan(at), one);
                    ins = new EMEVD.Instruction(ins.Bank, ins.ID, data);
                }
                else
                    blank = true;
            copy.Instructions.Add(blank ? EventPort.NoOp() : ins);
        }
        return copy;
    }

    /// <summary>What <see cref="Started"/> adds to an event's number per start of it; the rest is DS3's number.</summary>
    internal const long PartStep = 10_000_000_000;

    /// <summary>
    /// One event per line of the map script that starts an event with values passed in (the Greatwood's sacs, Wolnir's
    /// bracelets), the values filled in. Each gets a number of its own.
    /// </summary>
    private static IEnumerable<EMEVD.Event> Started(EMEVD script, EMEVD.Event e)
    {
        var n = 0;
        foreach (var call in script.Events.SelectMany(s => s.Instructions).Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8
                                                                                     && BitConverter.ToUInt32(i.ArgData, 4) == e.ID))
        {
            var copy = new EMEVD.Event(e.ID + PartStep * ++n, e.RestBehavior);
            copy.Instructions.AddRange(e.Instructions.Select(i => new EMEVD.Instruction(i.Bank, i.ID, (byte[])i.ArgData.Clone())));
            var whole = true;
            foreach (var p in e.Parameters)
            {
                var to = copy.Instructions[(int)p.InstructionIndex].ArgData;
                var from = 8 + (int)p.SourceStartByte;
                if (from + p.ByteCount > call.ArgData.Length || p.TargetStartByte + p.ByteCount > to.Length)
                    whole = false;
                else
                    Array.Copy(call.ArgData, from, to, (int)p.TargetStartByte, p.ByteCount);
            }
            if (whole)
                yield return copy;
        }
    }

    // DS3 turns an event's own flag on when it ends, and 13005838 (Oceiros) waits for 13005837's. A template's number
    // isn't the DS3 event's, so an event another one waits for turns the flag on itself, as its last line.
    private static void Signal(List<EMEVD.Event> events, Emedf defs, bool er)
    {
        foreach (var e in events)
        {
            if (!events.Any(o => o != e && o.Instructions.Any(i => i.Bank < 2000 && FlagArgs(i, defs).Contains(e.ID))) || TurnedOn(e).Contains((int)e.ID))
                continue;
            var last = e.Instructions.Count > 0 && e.Instructions[^1] is { Bank: 1000, ID: 4 } ? e.Instructions.Count - 1 : e.Instructions.Count;
            e.Instructions.Insert(last, er ? SetFlag((uint)e.ID, 1) : RunEvents.Make(2003, 2, (int)e.ID, (byte)1));
        }
    }

    /// <summary>
    /// Leaves out what can't work without the arena's lines. An event that waits for a flag nothing of the kit turns on
    /// never gets past it. When that event was to bring a character back, the one that hides the character can't stay
    /// either: the Crystal Sage would vanish and wait for the event that moves it to one of the arena's spots.
    /// </summary>
    private static void KeepRunning(List<EMEVD.Event> events, Emedf defs, IEnumerable<long> onFromStart)
    {
        var start = onFromStart.ToHashSet();
        static IEnumerable<int> Enabled(EMEVD.Event e, int state) =>
            e.Instructions.Where(i => i.Bank == 2004 && i.ID == 5 && i.ArgData.Length >= 5 && i.ArgData[4] == state).Select(i => BitConverter.ToInt32(i.ArgData, 0));
        var lost = new HashSet<int>(); // characters an event that never acts would bring back
        for (var before = -1; before != events.Count;)
        {
            before = events.Count;
            var on = events.SelectMany(e => e.Instructions).SelectMany(i => CanTurnOn(i, defs)).Concat(start).ToHashSet();
            lost.UnionWith(events.Where(e => NeverActs(e, on)).SelectMany(e => Enabled(e, 1)));
            events.RemoveAll(e => NeverActs(e, on));
            var shown = events.SelectMany(e => Enabled(e, 1)).ToHashSet();
            events.RemoveAll(e => Enabled(e, 0).Any(c => lost.Contains(c) && !shown.Contains(c)));
        }
    }

    /// <summary>
    /// Whether an event stops at a wait before its first command, because the wait needs a flag on that nothing turns on.
    /// Groups above 0 need all their conditions, groups below 0 one of them; a jump on the way counts as a way past.
    /// </summary>
    private static bool NeverActs(EMEVD.Event e, IReadOnlySet<long> on)
    {
        var groups = new Dictionary<sbyte, List<bool>>(); // each condition: can it come true?
        bool Can(sbyte group) => !groups.TryGetValue(group, out var c) || (group > 0 ? c.All(x => x) : c.Any(x => x));
        foreach (var ins in e.Instructions.Where(i => i.ArgData.Length > 0))
        {
            if (ins.Bank >= 2000 && !EventPort.IsNoOp(ins) || ins.Bank == 1000 && ins.ID >= 100 || ins.Bank == 1003 && ins.ID is not (0 or 2))
                return false;
            if (ins.Bank is not (0 or 1 or 3 or 4))
                continue;
            var a = ins.ArgData;
            var can = ins.Bank == 0 ? a[1] != 1 || Can((sbyte)a[2])
                : ins.Bank != 3 || ins.ID != 0 || a[1] != 1 || a[2] != 0 || on.Contains(BitConverter.ToUInt32(a, 4));
            var target = (sbyte)a[0];
            if (target == 0 && !can)
                return true;
            if (target != 0)
                (groups.TryGetValue(target, out var list) ? list : groups[target] = []).Add(can);
        }
        return false;
    }

    // Every flag a line can turn on: by name, one of a range, or a bit of an event value.
    private static IEnumerable<long> CanTurnOn(EMEVD.Instruction ins, Emedf defs)
    {
        if (ins.Bank != 2003 || defs.Get(ins.Bank, ins.ID) is not { } def)
            yield break;
        long? Arg(Func<Emedf.Arg, bool> of) => def.Args.FirstOrDefault(of) is { } a ? Emedf.Read(ins.ArgData, a) : null;
        if (Arg(a => a.Name.Contains("State", StringComparison.OrdinalIgnoreCase)) == 0)
            yield break;
        if (Arg(a => EventPort.KindOf(a.Name) == EventPort.Kind.FlagRangeStart) is { } first && Arg(a => EventPort.KindOf(a.Name) == EventPort.Kind.FlagRangeEnd) is { } last)
            for (var f = first; f <= last && f - first < 1000; f++)
                yield return f;
        else if (Arg(a => EventPort.KindOf(a.Name) == EventPort.Kind.Flag) is { } flag)
            for (var bit = 0L; bit < Math.Clamp(Arg(a => a.Name.Contains("Bits", StringComparison.OrdinalIgnoreCase)) ?? 1, 1, 32); bit++)
                yield return flag + bit;
    }

    /// <summary>
    /// Who the fight begins with: the boss, or when a kit event brings the boss in, the character that same event sends
    /// away (Gael's first stage, 5110801, for 5110800) or whose death it waits for (Rennala's, 14000801, for 14000800).
    /// </summary>
    private static int FirstStage(IEnumerable<EMEVD.Event> events, int main, IReadOnlySet<int> chars)
    {
        foreach (var e in events)
        {
            var enables = e.Instructions.Where(i => i.Bank == 2004 && i.ID == 5 && i.ArgData.Length >= 5)
                .Select(i => (Who: BitConverter.ToInt32(i.ArgData, 0), On: i.ArgData[4] == 1)).ToList();
            if (enables.Contains((main, true)) && enables.Where(x => !x.On && x.Who != main && chars.Contains(x.Who)).Select(x => x.Who).FirstOrDefault() is > 0 and var first)
                return first;
            if (enables.Contains((main, true)) && e.Instructions.Where(IsHealth).Select(i => BitConverter.ToInt32(i.ArgData, 4)).FirstOrDefault(c => c != main && chars.Contains(c)) is > 0 and var dies)
                return dies;
        }
        return main;
    }

    // Flags an event needs on to go on: IF Event Flag (3[00]), on, in group 0 or a group that needs all its conditions.
    private static IEnumerable<int> WaitsFor(EMEVD.Event e) =>
        e.Instructions.Where(i => i.Bank == 3 && i.ID == 0 && i.ArgData.Length >= 8 && (sbyte)i.ArgData[0] >= 0 && i.ArgData[1] == 1 && i.ArgData[2] == 0)
            .Select(i => BitConverter.ToInt32(i.ArgData, 4));

    // Flags an event turns on by name.
    private static IEnumerable<int> TurnedOn(EMEVD.Event e) =>
        e.Instructions.Select(FlagOn).Where(f => f > 0);

    /// <summary>
    /// The kit's characters DS3's defeat event waits for: those named before its Handle Boss Defeat in "IF Character
    /// Dead" (4[00]), "HP Ratio" (4[02]) and "HP Value" (4[14]).
    /// </summary>
    private static List<int> Ends(IEnumerable<EMEVD.Event> defeat, int defeated, IReadOnlySet<int> chars) =>
        defeat.SelectMany(e => e.Instructions.TakeWhile(i => !EndsFight(i, defeated)))
            .Where(IsHealth).Select(i => BitConverter.ToInt32(i.ArgData, 4)).Where(chars.Contains).Distinct().Order().ToList();

    private static bool IsHealth(EMEVD.Instruction i) => i.Bank == 4 && i.ID is 0 or 2 or 14 && i.ArgData.Length >= 8;

    /// <summary>
    /// The conditions of a defeat event up to its first wait on the kit's characters' health, or none when they ask about
    /// anything the kit doesn't have. A condition line's first byte is its group, 0 for "wait here".
    /// </summary>
    private static List<EMEVD.Instruction> EndWait(EMEVD.Event defeat, Emedf defs, Setting at, IReadOnlySet<int> chars)
    {
        var lines = new List<EMEVD.Instruction>();
        foreach (var ins in defeat.Instructions.Where(i => i.Bank is 0 or 1 or 3 or 4 && i.ArgData.Length > 0))
        {
            lines.Add(ins);
            if (ins.ArgData[0] != 0)
                continue;
            if (!lines.Any(i => IsHealth(i) && chars.Contains(BitConverter.ToInt32(i.ArgData, 4))))
                continue;
            // A command of the kit's own makes it an event as Portable knows them.
            var wait = new EMEVD.Event(defeat.ID, defeat.RestBehavior) { Instructions = [.. lines, RunEvents.Make(2004, 8, chars.First(), 1)] };
            return Portable(wait, defs, at) is { Strip.Count: 0 } p && p.Characters.IsSubsetOf(chars)
                ? [.. Stripped(wait, p, at.Groups, chars).Instructions.SkipLast(1)] : [];
        }
        return [];
    }

    /// <summary>The kits of every DS3 map the game files hold, and a note per map.</summary>
    /// <param name="deaths">The death events of a map's characters (<see cref="Ds3DeathRules"/>), started by its script.</param>
    /// <param name="prepare">Changes a map's script before its fights are read, and says what it couldn't (<see cref="HitPartSwitches"/>).</param>
    public static List<Kit> Plan(GameArchives ds3, Emedf ds3Defs, Func<MSB3.Part.Enemy, string?>? name, List<string> notes,
        Func<MapId, MSB3, IReadOnlyList<EMEVD.Event>>? deaths = null, Func<MapId, EMEVD, string>? prepare = null)
    {
        var kits = new List<Kit>();
        foreach (var map in Ds3Maps)
        {
            if (!ds3.Contains(MapEvents.ScriptPath(map)) || !ds3.Contains(MapPorter.MsbPath(map)))
                continue;
            try
            {
                var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(map)));
                var script = EMEVD.Read(ds3.Read(MapEvents.ScriptPath(map)));
                if (prepare?.Invoke(map, script) is { } done && done.Contains("FAIL"))
                    notes.Add($"{map}: {done}");
                var found = Find(msb, script, map, ds3Defs, name, deaths?.Invoke(map, msb));
                kits.AddRange(found);
                if (found.Count > 0)
                    notes.Add($"{map}: " + string.Join("; ", found.Select(k => $"{k.Name} ({k.Events.Count} events"
                        + (k.Companions.Count > 0 ? ", with " + string.Join(" ", k.Companions.Select(c => c.Ds3Entity)) : "")
                        + (k.Ends is [var end] && end == k.Boss.Ds3Entity ? "" : $", over with {string.Join(" or ", k.Ends)}") + ")")));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"{map}: not read ({ex.Message})");
            }
        }
        return kits;
    }

    // ---- The templates in common_func.emevd ----

    /// <summary>
    /// A kit in common_func.emevd: its events, each with the values it takes (places in the kit's list of values, see
    /// <see cref="StartIn"/>), and how many flags of its own the fight has.
    /// </summary>
    public sealed record Template(Kit Kit, IReadOnlyList<(uint Event, IReadOnlyList<int> Takes)> Events, int Flags)
    {
        /// <summary>Those of <see cref="Events"/> that need an arena with places to jump to (<see cref="Kit.NeedSpots"/>).</summary>
        public IReadOnlySet<uint> NeedSpots { get; init; } = new HashSet<uint>();

        /// <summary>The events a copy can run, with or without such places.</summary>
        public IEnumerable<(uint Event, IReadOnlyList<int> Takes)> Runs(bool spots) => spots ? Events : Events.Where(e => !NeedSpots.Contains(e.Event));
    }

    /// <summary>A copy of a kit's boss in a roster's boss slot, and its partners in the order of <see cref="Kit.Companions"/>.</summary>
    public sealed record Copy(int Slot, Kit Kit, uint Boss, IReadOnlyList<uint> Companions)
    {
        /// <summary>The arena's places to jump to and its sides (<see cref="ArenaSpots.Add"/>), empty for none.</summary>
        public IReadOnlyList<uint> Spots { get; init; } = [];
    }

    private static readonly ConcurrentDictionary<(MapId, int), Template> Carried = new();
    private static readonly ConcurrentDictionary<uint, byte> Running = new();

    /// <summary>Forgets an earlier port's templates and copies (port-maps start).</summary>
    public static void Clear()
    {
        Carried.Clear();
        Running.Clear();
    }

    /// <summary>Whether a map script starts this copy's kit: the wave then waits for <see cref="Done"/>, not for the copy's own death.</summary>
    public static bool Runs(Copy copy) => Running.ContainsKey(copy.Boss);

    /// <summary>Every slot's flags off, and the templates' own (an event's number is its "has run" flag): before each wave and at each load.</summary>
    public static IEnumerable<EMEVD.Instruction> ClearLines() =>
    [
        RunEvents.Make(2003, 22, SlotFlag(0, 0), SlotFlag(WaveRosters.Bosses - 1, SlotFlags - 1), (byte)0),
        RunEvents.Make(2003, 22, FirstEvent, FirstEvent + EventCount - 1, (byte)0),
    ];

    /// <summary>Removes what builds up to 2026-12-24 put in common.emevd: the kits at fixed entity numbers only F1 spawns ever had.</summary>
    public static int RemoveFrom(EMEVD common)
    {
        var n = common.Events.RemoveAll(e => IsKitEvent(e.ID));
        foreach (var e in common.Events.Where(e => e.ID == 0 && e.Parameters.Count == 0))
            e.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsKitEvent(BitConverter.ToUInt32(i.ArgData, 4)));
        return n;
    }

    /// <summary>The kits' events in Elden Ring's form, added to common_func.emevd as templates (<see cref="StartIn"/> starts them).</summary>
    /// <param name="spEffects">The ported row of a DS3 SpEffect (as <see cref="EventPort.SpEffects"/>).</param>
    /// <param name="buttons">Where DS3 action button rows go; null leaves them.</param>
    public static string AddTo(EMEVD commonFunc, IReadOnlyList<Kit> kits, Emedf ds3Defs, Emedf erDefs, FlagMap flags, Func<long, long?>? spEffects,
        ActionButtons? buttons = null)
    {
        commonFunc.Events.RemoveAll(e => IsKitEvent(e.ID));
        Clear();
        return $"boss kits: {Carry(commonFunc, kits, ds3Defs, erDefs, flags, spEffects, buttons)}";
    }

    /// <summary>Elden Ring's kits (<see cref="ErBossKits"/>), added to the DS3 ones a common_func.emevd carries; those of an earlier call are replaced.</summary>
    public static string AddEr(EMEVD commonFunc, IReadOnlyList<Kit> kits, Emedf erDefs)
    {
        var old = Carried.Where(c => c.Value.Kit.Er).ToList();
        foreach (var c in old)
            Carried.TryRemove(c.Key, out _);
        var numbers = Carried.Values.SelectMany(t => t.Events).Select(e => (long)e.Event).ToHashSet();
        commonFunc.Events.RemoveAll(e => IsKitEvent(e.ID) && !numbers.Contains(e.ID));
        return $"Elden Ring boss kits: {Carry(commonFunc, kits, erDefs, erDefs, null, null, null)}";
    }

    private static string Carry(EMEVD commonFunc, IReadOnlyList<Kit> kits, Emedf ds3Defs, Emedf erDefs, FlagMap? flags, Func<long, long?>? spEffects, ActionButtons? buttons)
    {
        uint nextEvent = (uint)commonFunc.Events.Where(e => IsKitEvent(e.ID)).Select(e => e.ID + 1).DefaultIfEmpty(FirstEvent).Max();
        int events = 0, dropped = 0, carried = 0;
        var left = new List<string>();
        foreach (var kit in kits)
        {
            var chars = kit.Characters.Select(c => c.Ds3Entity).ToList();
            var own = FightFlags(kit, ds3Defs);
            if (own.Count + OwnFlags > SlotFlags || nextEvent + kit.Events.Count + 3 > FirstEvent + EventCount)
            {
                left.Add($"{kit.Name} {kit.Defeated} (no room: {own.Count} flags, {kit.Events.Count} events)");
                continue;
            }
            var passed = new Passed(own, chars);
            var kitEvents = kit.Events.ToDictionary(e => e.ID, _ => nextEvent++);
            uint start = nextEvent++, over = nextEvent++;
            const long SetupEvent = 1, EndEvent = 2;
            long? StandIn(long v, EventPort.Kind kind) => kind switch
            {
                not (EventPort.Kind.Flag or EventPort.Kind.FlagRangeStart or EventPort.Kind.FlagRangeEnd) when v is > 0 and <= int.MaxValue && kit.Spots.TryGetValue((int)v, out var place) => SpotBase + place,
                EventPort.Kind.Entity when chars.Contains((int)Math.Min(v, int.MaxValue)) => KitEntity((int)v),
                EventPort.Kind.Flag or EventPort.Kind.FlagRangeStart or EventPort.Kind.FlagRangeEnd when own.IndexOf(v) is >= 0 and var at => FlagBase + at,
                _ => null,
            };
            var source = new EMEVD(EMEVD.Game.DarkSouls3);
            source.Events.AddRange(kit.Events);
            var setup = new EMEVD.Event(SetupEvent, EMEVD.Event.RestBehaviorType.Restart);
            setup.Instructions.AddRange(kit.Setup);
            source.Events.Add(setup);
            var end = new EMEVD.Event(EndEvent, EMEVD.Event.RestBehaviorType.Restart);
            end.Instructions.AddRange(kit.EndWait);
            source.Events.Add(end);
            uint Number(long id) => kitEvents.TryGetValue(id, out var ev) ? ev : (uint)id;
            EMEVD converted;
            if (kit.Er)
                converted = Renumbered(source, commonFunc.Format, erDefs, StandIn, Number);
            else
            {
                var port = new EventPort(ds3Defs, erDefs, [], flags!) { SpEffects = spEffects, Buttons = buttons, Override = StandIn };
                converted = port.Convert(source, commonFunc.Format, id => Number(id));
                dropped += port.Stats.EventsDropped;
            }
            var templates = new List<EMEVD.Event>();
            var takes = new List<(uint, IReadOnlyList<int>)>();
            var unfilled = new List<string>();
            void Add(EMEVD.Event e)
            {
                e.RestBehavior = EMEVD.Event.RestBehaviorType.Restart; // the wave's area reload starts them over, back at their wait
                unfilled.AddRange(passed.Fill(e, erDefs, ds3Defs));
                takes.Add(((uint)e.ID, Passed.Compact(e)));
                templates.Add(e);
            }
            foreach (var e in converted.Events.Where(e => e.ID is not (SetupEvent or EndEvent)))
            {
                e.Instructions.InsertRange(0, [IfFlagOn(Passed.Run), IfFlagOn(Passed.Out), IfFlagOn(Passed.Ready)]);
                Add(e);
            }
            Add(StartTemplate(kit, start, passed, converted.Events.FirstOrDefault(e => e.ID == SetupEvent)?.Instructions ?? []));
            Add(OverTemplate(kit, over, converted.Events.FirstOrDefault(e => e.ID == EndEvent)?.Instructions ?? []));
            if (!kit.Ends.Contains(kit.Boss.Ds3Entity))
                Add(StuckTemplate(kit, nextEvent++));
            if (unfilled.Count > 0) // a line about a character or flag that isn't the copy's own: no copy may run it
            {
                left.Add($"FAIL {kit.Name} {kit.Defeated} (no value to pass in for {string.Join(", ", unfilled.Distinct())})");
                continue;
            }
            commonFunc.Events.AddRange(templates);
            events += templates.Count;
            carried++;
            Carried[(kit.Map, kit.Defeated)] = new Template(kit, takes, own.Count) { NeedSpots = kit.NeedSpots.Select(id => kitEvents[id]).ToHashSet() };
        }
        return $"{carried} of {kits.Count} {(kits.Any(k => k.Er) ? "" : "DS3 ")}bosses carry their own scripts to wave survival ({events} common events"
               + (dropped > 0 ? $", {dropped} didn't convert" : "") + ")" + (left.Count > 0 ? "; left out: " + string.Join(", ", left) : "");
    }

    // Elden Ring's own events with the kit's stand-in numbers; everything else in them stays as it is.
    private static EMEVD Renumbered(EMEVD source, EMEVD.Game format, Emedf defs, Func<long, EventPort.Kind, long?> standIn, Func<long, uint> number)
    {
        var to = new EMEVD(format);
        foreach (var e in source.Events)
        {
            var copy = new EMEVD.Event(number(e.ID), e.RestBehavior);
            foreach (var ins in e.Instructions)
            {
                var data = (byte[])ins.ArgData.Clone();
                foreach (var arg in defs.Get(ins.Bank, ins.ID)?.Args ?? [])
                    if (arg.Size == 4 && arg.Type != 6 && standIn(Emedf.Read(data, arg), EventPort.KindOf(arg.Name)) is { } v)
                        Emedf.Write(data, arg, v);
                copy.Instructions.Add(new EMEVD.Instruction(ins.Bank, ins.ID, data));
            }
            to.Events.Add(copy);
        }
        return to;
    }

    /// <summary>
    /// The kit's start: once the arena's waves run and the wave has the boss out, the partners a kit event brings in later
    /// (Pontiff's clone, Friede's second stage) stay hidden as DS3's map had them, the others come out (asleep if a kit
    /// event wakes them), all get the session's and the difficulty's strength, the boss gets what DS3's start gave it,
    /// and the fight counts as begun.
    /// </summary>
    private static EMEVD.Event StartTemplate(Kit kit, uint id, Passed passed, IEnumerable<EMEVD.Instruction> setup)
    {
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
        var ins = e.Instructions;
        ins.Add(IfFlagOn(Passed.Run));
        ins.Add(IfFlagOn(Passed.Out));
        ins.Add(RunEvents.Make(4, 7, (sbyte)0, KitEntity(kit.Boss.Ds3Entity), (byte)1, (sbyte)0, 1f)); // IF Character Backread Status: loaded
        ins.Add(RunEvents.Make(1001, 0, 0.5f));
        var late = LateCharacters(kit).ToHashSet();
        var asleep = AsleepCharacters(kit).ToHashSet();
        foreach (var c in kit.Companions.Select(c => c.Ds3Entity))
        {
            ins.Add(Enable(c, !late.Contains(c)));
            if (asleep.Contains(c))
                ins.Add(RunEvents.Make(2004, 1, KitEntity(c), (byte)0));                    // Set Character AI State
            ins.Add(RunEvents.Make(2009, 4, KitEntity(c)));                                  // Activate Multiplayer-dependant Buffs
        }
        if (kit.Companions.Count > 0)
            foreach (var d in WaveRosters.Difficulties.Where(d => WaveRosters.DifficultyEffect(d) > 0))
            {
                ins.Add(RunEvents.Make(1003, 1, (byte)kit.Companions.Count, (byte)0, (byte)0, WaveRosters.DifficultyFlag(d)));
                foreach (var c in kit.Companions)
                    ins.Add(RunEvents.Make(2004, 8, KitEntity(c.Ds3Entity), WaveRosters.DifficultyEffect(d)));
            }
        ins.AddRange(setup);
        foreach (var f in kit.StartFlags.Append(kit.Entry).Append(kit.FirstEncounter).Where(f => f > 0).Distinct())
            ins.Add(SetFlag(passed.Flag(f), 1));
        ins.Add(SetFlag(Passed.Ready, 1));
        return e;
    }

    /// <summary>
    /// The kit's end: DS3's own (<see cref="Kit.EndWait"/>, or one of <see cref="Kit.Ends"/> at no health) turns the slot's <see cref="Done"/> on, and
    /// whoever else of the kit is left goes, as DS3's defeat event kills Pontiff's clone.
    /// </summary>
    private static EMEVD.Event OverTemplate(Kit kit, uint id, IReadOnlyList<EMEVD.Instruction> wait)
    {
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
        e.Instructions.Add(IfFlagOn(Passed.Run));
        e.Instructions.Add(IfFlagOn(Passed.Out));
        if (kit.EndWait.Count > 0 && wait.Count == kit.EndWait.Count)
            e.Instructions.AddRange(wait);
        else
        {
            foreach (var c in kit.Ends)
                e.Instructions.Add(HpRatio(-1, c, 5, 0f));
            e.Instructions.Add(RunEvents.Make(0, 0, (sbyte)0, (byte)1, (sbyte)-1));
        }
        e.Instructions.Add(SetFlag(Passed.Done, 1));
        e.Instructions.Add(RunEvents.Make(1001, 0, 1f));
        foreach (var c in kit.Characters.Select(c => c.Ds3Entity).Where(c => !kit.Ends.Contains(c)))
            e.Instructions.Add(Enable(c, false));
        return e;
    }

    // The boss is dead but isn't the fight's end, and StuckSeconds later nobody has touched the one who is: the next stage
    // never came (a line that didn't convert), so the wave goes on.
    private static EMEVD.Event StuckTemplate(Kit kit, uint id)
    {
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Restart);
        e.Instructions.Add(IfFlagOn(Passed.Run));
        e.Instructions.Add(IfFlagOn(Passed.Out));
        e.Instructions.Add(RunEvents.Make(4, 0, (sbyte)0, KitEntity(kit.Boss.Ds3Entity), (byte)1, (sbyte)0, 1f)); // IF Character Dead
        e.Instructions.Add(RunEvents.Make(1001, 0, StuckSeconds));
        foreach (var c in kit.Ends)
            e.Instructions.Add(HpRatio(1, c, 0, 1f));
        e.Instructions.Add(RunEvents.Make(1000, 2, (byte)0, (byte)0, (sbyte)1));             // END IF one of them has lost health
        e.Instructions.Add(SetFlag(Passed.Done, 1));
        foreach (var c in kit.Companions)
            e.Instructions.Add(Enable(c.Ds3Entity, false)); // nobody stays behind for the pause between waves
        return e;
    }

    private static EMEVD.Instruction Enable(int ds3Entity, bool on) => RunEvents.Make(2004, 5, KitEntity(ds3Entity), (byte)(on ? 1 : 0));

    // IF Character HP Ratio (4[02]): group, character, comparison (0 equal, 5 at most), ratio, count comparison, count.
    private static EMEVD.Instruction HpRatio(sbyte group, int ds3Entity, sbyte comparison, float ratio) =>
        RunEvents.Make(4, 2, group, KitEntity(ds3Entity), comparison, ratio, (sbyte)0, 1f);

    private static EMEVD.Instruction SetFlag(uint flag, byte state) => RunEvents.Make(2003, 66, (byte)0, flag, state);

    // IF Event Flag (3[00]): group 0, ON, type 0, the flag.
    private static EMEVD.Instruction IfFlagOn(uint flag) => RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, flag);

    /// <summary>
    /// The values a map script has for a kit's templates: the arena's run flag, the slot's three flags, the fight's own
    /// flags, then its characters and the arena's places. While an event is built each stands as a number no game uses;
    /// <see cref="Fill"/> turns every one into a passed-in value.
    /// </summary>
    private sealed class Passed(IReadOnlyList<long> own, IReadOnlyList<int> chars)
    {
        public const uint Run = FlagBase + 1000, Out = FlagBase + 1001, Done = FlagBase + 1002, Ready = FlagBase + 1003;
        private readonly Dictionary<uint, int> _at = new uint[] { Run, Out, Done, Ready }
            .Concat(own.Select((_, i) => FlagBase + (uint)i)).Concat(chars.Select(KitEntity)).Concat(Enumerable.Range(0, ArenaSpots.Count).Select(i => SpotBase + (uint)i))
            .Select((v, i) => (v, i)).ToDictionary(x => x.v, x => x.i * 4);

        public uint Flag(long ds3) => FlagBase + (uint)own.ToList().IndexOf(ds3);

        /// <summary>
        /// Fills one event, and names the lines that still hold a stand-in number. A line Elden Ring's definitions don't
        /// list was carried over as DS3 has it (<see cref="EventPort"/>), so DS3's say where its numbers are.
        /// </summary>
        public List<string> Fill(EMEVD.Event e, Emedf defs, Emedf ds3Defs)
        {
            var left = new List<string>();
            for (var i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                var def = defs.Get(ins.Bank, ins.ID) ?? ds3Defs.Get(ins.Bank, ins.ID);
                foreach (var arg in (def?.Args ?? []).Where(a => a.Type != 6 && a.Size == 4 && a.Offset + 4 <= ins.ArgData.Length))
                    if (_at.TryGetValue(BitConverter.ToUInt32(ins.ArgData, arg.Offset), out var from))
                    {
                        BitConverter.TryWriteBytes(ins.ArgData.AsSpan(arg.Offset), 0);
                        e.Parameters.Add(new EMEVD.Parameter(i, arg.Offset, from, 4));
                    }
                for (var at = 0; at + 4 <= ins.ArgData.Length; at += 4)
                    if (_at.ContainsKey(BitConverter.ToUInt32(ins.ArgData, at)))
                        left.Add($"{ins.Bank}[{ins.ID}]");
            }
            return left;
        }

        /// <summary>Closes the gaps in a filled event's passed-in values; returns which of the kit's values it takes, in order.</summary>
        public static IReadOnlyList<int> Compact(EMEVD.Event e)
        {
            var takes = e.Parameters.Select(p => (int)p.SourceStartByte / 4).Distinct().Order().ToList();
            foreach (var p in e.Parameters)
                p.SourceStartByte = takes.IndexOf((int)p.SourceStartByte / 4) * 4;
            return takes;
        }
    }

    /// <summary>
    /// The flags a kit has to itself: the fight's map flags its events name, every flag they turn on, whole ranges and
    /// the bits of event values with them, in order (so a range or a value stays in one piece).
    /// </summary>
    private static List<long> FightFlags(Kit kit, Emedf defs)
    {
        var flags = new SortedSet<long>(new long[] { kit.Defeated, kit.Entry, kit.FirstEncounter }.Concat(kit.StartFlags.Select(f => (long)f)).Where(f => f > 0));
        foreach (var ins in kit.Events.SelectMany(e => e.Instructions).Concat(kit.EndWait))
        {
            if (defs.Get(ins.Bank, ins.ID) is not { } def)
                continue;
            long Arg(Func<Emedf.Arg, bool> of) => def.Args.FirstOrDefault(of) is { } a ? Emedf.Read(ins.ArgData, a) : 0;
            bool Own(long f) => f > 0 && (Owns(kit.Map, kit.Er, f) || ins.Bank == 2003);
            var first = Arg(a => EventPort.KindOf(a.Name) == EventPort.Kind.FlagRangeStart);
            var last = Arg(a => EventPort.KindOf(a.Name) == EventPort.Kind.FlagRangeEnd);
            if (Own(first))
                for (var f = first; f <= last && f - first < SlotFlags * 2; f++)
                    flags.Add(f);
            var bits = Arg(a => a.Name.Contains("Bits", StringComparison.OrdinalIgnoreCase));
            foreach (var f in def.Args.Where(a => EventPort.KindOf(a.Name) == EventPort.Kind.Flag).Select(a => Emedf.Read(ins.ArgData, a)).Where(Own))
                for (var b = 0L; b < Math.Clamp(bits, 1, 32); b++)
                    flags.Add(f + b);
        }
        return flags.ToList();
    }

    /// <summary>
    /// Starts the kits of a map's rosters from the map script's constructor (event 0), one Initialize Common Event
    /// (2000[06]: slot, event, values) per event, with only the values that event takes: the Deacons' fight has fifty, and
    /// Elden Ring's own scripts never pass a common event more than fifteen. Lines of an earlier build are replaced. Returns the copies started and
    /// why any weren't (their waves then go by the copy's own death, as for a boss without a kit).
    /// </summary>
    /// <param name="arenas">Each arena's run flag and the copies its roster holds.</param>
    public static (int Copies, string Note) StartIn(EMEVD script, IEnumerable<(uint RunFlag, IReadOnlyList<Copy> Copies)> arenas)
    {
        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
        {
            constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            script.Events.Insert(0, constructor);
        }
        var wanted = arenas.SelectMany(a => a.Copies.Select(c => (a.RunFlag, Copy: c, Template: Carried.GetValueOrDefault((c.Kit.Map, c.Kit.Defeated)))))
            .Where(x => x.Template is not null).ToList();
        if (constructor.Parameters.Count > 0)
            return (0, wanted.Count > 0 ? "the map script's constructor takes parameters" : "");
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 6 && i.ArgData.Length >= 8 && IsKitEvent(BitConverter.ToUInt32(i.ArgData, 4)));
        if (wanted.Count == 0)
            return (0, "");
        if (!LinksCommonFunc(script))
            return (0, "the map script doesn't load common_func.emevd");
        var lines = new List<EMEVD.Instruction>();
        foreach (var (run, copy, template) in wanted)
        {
            var values = Values(run, copy, template!);
            lines.AddRange(template!.Runs(copy.Spots.Count > 0).Select(e => RunEvents.Make(2000, 6, [0, e.Event, .. e.Takes.Select(at => values[at])])));
            Running[copy.Boss] = 0;
        }
        constructor.Instructions.InsertRange(0, lines); // first: a map's constructor may end early
        return (wanted.Count, "");
    }

    /// <summary>What a kit's templates are passed for one copy: the run flag, the slot's three flags, the fight's own, the characters, then the arena's places (<see cref="Template.Events"/> say which each takes).</summary>
    internal static object[] Values(uint run, Copy copy, Template template) =>
        Values(run, copy.Slot, template.Flags, copy.Companions.Prepend(copy.Boss), copy.Spots);

    /// <param name="flags">Flags of its own the fight has.</param>
    /// <param name="characters">Entity numbers: the first stage, then the partners.</param>
    /// <param name="spots">The arena's places (<see cref="ArenaSpots"/>); without them no event that takes one may start (<see cref="Template.Runs"/>).</param>
    internal static object[] Values(uint run, int slot, int flags, IEnumerable<uint> characters, IReadOnlyList<uint> spots) =>
    [
        run, Out(slot), Done(slot), Ready(slot),
        .. Enumerable.Range(0, flags).Select(n => (object)SlotFlag(slot, OwnFlags + n)),
        .. characters.Select(c => (object)c),
        .. Enumerable.Range(0, ArenaSpots.Count).Select(n => (object)(n < spots.Count ? spots[n] : 0u)),
    ];

    /// <summary>The kits that <see cref="AddTo"/> carried, in the given order.</summary>
    internal static List<Template> Templates(IEnumerable<Kit> kits) =>
        kits.Select(k => Carried.GetValueOrDefault((k.Map, k.Defeated))).OfType<Template>().ToList();

    /// <summary>Whether a script may start common_func.emevd's events: it names the file among those it links (UTF-16 names in its string data).</summary>
    public static bool LinksCommonFunc(EMEVD script) => script.LinkedFileOffsets.Any(at =>
    {
        var end = (int)at;
        while (end + 1 < script.StringData.Length && (script.StringData[end] != 0 || script.StringData[end + 1] != 0))
            end += 2;
        return at < script.StringData.Length
            && System.Text.Encoding.Unicode.GetString(script.StringData, (int)at, end - (int)at).Contains("common_func", StringComparison.OrdinalIgnoreCase);
    });

    /// <summary>
    /// The kit's companions that a kit event enables (Change Character Enable State, on): DS3's map keeps them
    /// disabled until then, so the kit hides them when it starts.
    /// </summary>
    public static IEnumerable<int> LateCharacters(Kit kit) => TurnedOnBy(kit, 5);

    /// <summary>The companions a kit event wakes (Set Character AI State, on), asleep until then.</summary>
    public static IEnumerable<int> AsleepCharacters(Kit kit) => TurnedOnBy(kit, 1);

    private static IEnumerable<int> TurnedOnBy(Kit kit, int id)
    {
        var companions = kit.Companions.Select(c => c.Ds3Entity).ToHashSet();
        return kit.Events.SelectMany(e => e.Instructions)
            .Where(i => i.Bank == 2004 && i.ID == id && i.ArgData.Length >= 5 && i.ArgData[4] == 1)
            .Select(i => BitConverter.ToInt32(i.ArgData, 0)).Where(companions.Contains).Distinct().Order();
    }

    private static IEnumerable<int> EntityArgs(EMEVD.Instruction ins, Emedf defs) =>
        defs.Get(ins.Bank, ins.ID) is { } def
            ? def.Args.Where(a => EventPort.KindOf(a.Name) == EventPort.Kind.Entity).Select(a => (int)Emedf.Read(ins.ArgData, a))
            : [];

    private static IEnumerable<long> FlagArgs(EMEVD.Instruction ins, Emedf defs) =>
        defs.Get(ins.Bank, ins.ID) is { } def
            ? def.Args.Where(a => EventPort.KindOf(a.Name) is EventPort.Kind.Flag or EventPort.Kind.FlagRangeStart or EventPort.Kind.FlagRangeEnd)
                .Select(a => Emedf.Read(ins.ArgData, a))
            : [];
}
