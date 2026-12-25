using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Warps to Elden Ring's own boss rooms, for the boss rush mode (TestMenu bossrush.c; Devin, 2026-12-09: "a boss rush
/// where you move from boss room to boss room, configurable to include just DS3 or Elden Ring bosses, in a random
/// order"). The DS3 half is <see cref="BossArenas"/>; this is the Elden Ring half, found from Elden Ring's own files so
/// every boss room is covered, not a hand-written list (RULE 1).
///
/// <para><b>What counts as a boss room.</b> Every Elden Ring boss has a defeat event in its map's script: Handle Boss
/// Defeat and Display Banner (2003[12], er-common.emedf: entity, banner) on the boss, then Set Event Flag (2003[66]) on
/// the defeated flag (a map flag, 10,000,000 or more; the global boss counters like 9100 are lower). A boss room is a
/// fight whose defeated flag is also passed to a common or map event together with an asset of the map: the fog wall
/// (Elden Ring's boss fog event takes the defeated flag, the fog asset and the arena area, the way DS3's 20005800
/// does). Field bosses (no fog wall) are not boss rooms and are left out. Defeat events written with parameters are
/// read once per Initialize Event call that starts them, with the call's values.</para>
///
/// <para><b>The warp.</b> Each room gets a player point a few metres outside its fog wall, on the side away from the
/// boss, turned to face the fog, in the map's own layout (the mod's copy, so other steps' changes stay). Its warp event
/// in common.emevd waits for its request flag (the test menu sets it), turns the defeated flag off (so the boss is
/// there again on the load) and warps. The player walks through the fog and the map's own events run the fight as on
/// any visit: the intro, the bar, the music. Nothing follows the warp in the event (<see cref="RunEvents.StepsAfterWarp"/>).
/// A boss rush character beats bosses again and again, so its world's bosses come back: a boss rush wants its own
/// profile (the launcher says so).</para>
///
/// Flags and events: request flags 6000+i and warp events 6500+i in the run's block (<see cref="RunEvents.FlagBlock"/>),
/// a range nothing else uses.
/// </summary>
public static class ErBossArenas
{
    public const string ListFile = "darksign_er_bosses.tsv";

    /// <summary>The Elden Ring layouts this step copied into the mod folder (archive paths), so a full run can clean them.</summary>
    public const string LayoutsFile = "darksign_er_boss_layouts.txt";

    public const int MaxArenas = 500;
    public static uint RequestFlag(int index) => RunEvents.FlagBlock + 6000 + (uint)index;
    public static uint EventId(int index) => RunEvents.FlagBlock + 6500 + (uint)index;
    public static bool IsArenaEvent(long id) => id >= RunEvents.FlagBlock + 6500 && id < RunEvents.FlagBlock + 6500 + MaxArenas;

    /// <summary>The landing points' map-local entity numbers: the first free one from 9900 (up to 9929; 9940+ are the wave mode's boss spots).</summary>
    public const int FirstPointNumber = 9900, PointNumbers = 30;

    /// <summary>How far outside the fog wall the player lands (metres), and how far above its foot.</summary>
    public const float OutsideFog = 3.5f, AboveFloor = 0.3f;
    /// <summary>A boss this far above or below his fog wall waits somewhere else (Rennala's second stage, 990 m under her library).</summary>
    public const float MaxDrop = 60f;

    /// <summary>The lowest map-own flag: legacy maps use 1AABxxxx (8 digits), the open world 10XXYYxxxx / 20XXYYxxxx.</summary>
    public const uint FirstMapFlag = 10_000_000;

    /// <summary>
    /// The entity base of an Elden Ring map: AABB0000 in a dungeon (m10_00: 10000000), 10XXYY0000 in the open world
    /// (m60_43_36: 1043360000, as its boss 1043360800), 20XXYY0000 in the Shadow of the Erdtree's (m61).
    /// </summary>
    public static uint EntityBase(MapId map) => map.Area switch
    {
        60 => 1_000_000_000u + (uint)map.Block * 1_000_000 + (uint)map.Region * 10_000,
        61 => 2_000_000_000u + (uint)map.Block * 1_000_000 + (uint)map.Region * 10_000,
        _ => (uint)map.EntityBase,
    };

    /// <summary>A boss room found in a map's script: its defeated flag, the boss (entity or group), the fog wall asset and the bar's name.</summary>
    public sealed record Fight(uint Defeated, uint Boss, uint Fog, int NameId);

    /// <summary>A boss room with its landing point placed in the map's layout.</summary>
    public sealed record Arena(MapId Map, string Name, uint Defeated, uint PointEntity)
    {
        public int Index { get; init; }
        public Vector3 Point { get; init; }
        /// <summary>The boss (entity or group) the wave warp's arrival switches off.</summary>
        public uint Boss { get; init; }
        /// <summary>Wave survival (<see cref="WaveRosters"/>, Elden Ring half): the player point at the boss's spot (0: none), the room's radius, the roster.</summary>
        public uint WavePoint { get; init; }
        public float Radius { get; init; }
        public WaveRosters.Roster? Roster { get; init; }
        /// <summary>A copy of the boss's part (for other rooms' boss waves) and its model.</summary>
        public MSBE.Part.Enemy? BossPart { get; init; }
        /// <summary>The boss with its fight's scripts and partners (<see cref="ErBossKits"/>), for any room's boss waves; null when it has none to bring.</summary>
        public WaveRosters.BossKind? Kind { get; init; }
        /// <summary>The wave room the run moves on to after <see cref="WaveRosters.MoveEvery"/> waves here (-1: stays).</summary>
        public int NextWave { get; init; } = -1;
        /// <summary>The wave number among the Elden Ring arenas with a wave point (-1: none).</summary>
        public int WaveIndex { get; init; } = -1;
    }

    /// <summary>What a wave roster needs from Elden Ring's NpcParam: a row's HP and team.</summary>
    public sealed record ErNpc(Func<int, float> HpOf, Func<int, int> TeamOf, Func<int, int?>? LevelOf = null)
    {
        internal static ErNpc Load(PorterContext ctx, List<string> notes)
        {
            PARAM? npc = null, effects = null;
            try
            {
                var regulation = ActionButtons.LoadRegulation(ctx);
                (npc, effects) = (regulation.Get("NpcParam"), regulation.Get("SpEffectParam"));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"Elden Ring NpcParam unreadable ({ex.Message}): rosters take any enemy"); }
            var strength = npc is not null && effects is not null ? new Enemies.AreaStrength(npc, effects) : null;
            return new ErNpc(id => WaveRosters.KindHealth(npc, id), id => EnemyPort.TeamOf(npc, id), strength is null ? null : strength.Of);
        }
    }

    /// <summary>The room's radius for wave survival: the boss's spot to the landing point outside the fog, 8-60 m.</summary>
    public static float Radius(Vector3 boss, Vector3 landing)
    {
        var d = boss - landing;
        d.Y = 0;
        return Math.Clamp(d.Length(), 8f, 60f);
    }

    /// <summary>Elden Ring's site of grace asset (the grace's light; the bonfire part is an asset of this model).</summary>
    public static bool IsGraceModel(string model) => model.Equals("AEG099_060", StringComparison.OrdinalIgnoreCase);

    // ---- Finding the fights ----

    private static uint U(byte[] data, int at) => data.Length >= at + 4 ? BitConverter.ToUInt32(data, at) : 0;

    /// <summary>
    /// The script's events with their parameters filled in: an event without parameters as it is, one with parameters
    /// once per Initialize Event (2000[00]: slot, event ID, then the values) that starts it in this script.
    /// </summary>
    public static IEnumerable<List<EMEVD.Instruction>> Instances(EMEVD script)
    {
        var calls = script.Events.SelectMany(e => e.Instructions)
            .Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8).ToList();
        foreach (var e in script.Events)
        {
            if (e.Parameters.Count == 0)
            {
                yield return e.Instructions;
                continue;
            }
            foreach (var call in calls.Where(c => U(c.ArgData, 4) == (uint)e.ID))
            {
                var copy = e.Instructions.Select(i => new EMEVD.Instruction(i.Bank, i.ID, (byte[])i.ArgData.Clone())).ToList();
                foreach (var p in e.Parameters)
                {
                    int from = 8 + (int)p.SourceStartByte, to = (int)p.TargetStartByte;
                    if (p.InstructionIndex < 0 || p.InstructionIndex >= copy.Count || from + p.ByteCount > call.ArgData.Length)
                        continue;
                    var args = copy[(int)p.InstructionIndex].ArgData;
                    if (to + p.ByteCount <= args.Length)
                        Array.Copy(call.ArgData, from, args, to, p.ByteCount);
                }
                yield return copy;
            }
        }
    }

    /// <summary>
    /// The boss rooms of one map script. <paramref name="assetModel"/> gives the model of an asset of the map by entity
    /// ID (null: no such asset). A fog wall model (AEG099) is preferred when one call names several assets.
    /// </summary>
    public static List<Fight> Find(EMEVD script, Func<uint, string?> assetModel, List<string>? notes = null)
    {
        var instances = Instances(script).ToList();
        var defeats = new List<(uint Boss, uint Defeated)>();
        foreach (var ins in instances)
        {
            uint boss = 0;
            foreach (var i in ins)
            {
                // Handle Boss Defeat and Display Banner: entity, banner.
                if (i.Bank == 2003 && i.ID == 12 && U(i.ArgData, 0) is var b and > 0)
                    boss = b;
                // Set (Network-connected) Event Flag: type (0 = event flag), flag, state. The Great Rune bosses' is the network one: Godrick,
                // Rennala and Malenia were in no list while only the plain one was looked for (Godrick's next plain flag is a helper's).
                else if (boss > 0 && i is { Bank: 2003, ID: 66 or 69 } && i.ArgData.Length >= 9 && i.ArgData[0] == 0 && i.ArgData[8] == 1
                         && U(i.ArgData, 4) >= FirstMapFlag)
                {
                    var defeated = U(i.ArgData, 4);
                    if (!defeats.Any(d => d.Defeated == defeated))
                        defeats.Add((boss, defeated));
                    boss = 0;
                }
            }
        }
        // Every Initialize Event / Initialize Common Event's values (from byte 8), for the fog wall.
        var calls = script.Events.SelectMany(e => e.Instructions)
            .Where(i => i.Bank == 2000 && i.ID is 0 or 6 && i.ArgData.Length >= 12)
            .Select(i => Enumerable.Range(0, (i.ArgData.Length - 8) / 4).Select(k => U(i.ArgData, 8 + k * 4)).ToArray())
            .ToList();
        var fights = new List<Fight>();
        foreach (var (boss, defeated) in defeats)
        {
            var assets = calls.Where(c => c.Contains(defeated)).SelectMany(c => c)
                .Where(v => v != defeated && v != boss && assetModel(v) is not null).Distinct().ToList();
            if (assets.Count == 0)
            {
                notes?.Add($"boss {boss} (defeated flag {defeated}): no fog wall asset passed with its flag, a field boss: left out");
                continue;
            }
            // The room's grace (9005810) comes with the flag too, often first, and is an AEG099 as well: Margit's room was measured to it.
            var fog = assets.FirstOrDefault(a => IsFogModel(assetModel(a)!), assets[0]);
            int name = instances.SelectMany(x => x)
                .Where(i => i.Bank == 2003 && i.ID == 11 && i.ArgData.Length >= 16 && i.ArgData[0] == 1 && U(i.ArgData, 4) == boss)
                .Select(i => BitConverter.ToInt32(i.ArgData, 12)).FirstOrDefault();
            fights.Add(new Fight(defeated, boss, fog, name));
        }
        return fights;
    }

    /// <summary>Elden Ring's fog wall assets (AEG099_0xx: boss fog, gate fog), not its grace.</summary>
    public static bool IsFogModel(string model) => model.StartsWith("AEG099", StringComparison.OrdinalIgnoreCase) && !IsGraceModel(model);

    // ---- The landing point ----

    /// <summary>
    /// The point outside a fog wall at <paramref name="fog"/> (yaw in degrees) away from <paramref name="boss"/>, and the
    /// yaw that faces the fog from there. A fog wall stands across its doorway, its face along its local Z (a part with
    /// no rotation looks along -Z, <see cref="BossArenas.FacingYaw"/>); the player lands on the side of that face the
    /// boss isn't on. A boss standing in the fog's own plane: straight back from the boss through the fog.
    /// </summary>
    public static (Vector3 Point, float Yaw) Landing(Vector3 fog, float fogYaw, Vector3 boss)
    {
        float r = fogYaw * MathF.PI / 180f;
        var normal = new Vector3(-MathF.Sin(r), 0, -MathF.Cos(r));
        var toBoss = new Vector3(boss.X - fog.X, 0, boss.Z - fog.Z);
        float side = Vector3.Dot(toBoss, normal);
        Vector3 away;
        if (MathF.Abs(side) > 0.5f)
            away = side > 0 ? -normal : normal;
        else if (toBoss.LengthSquared() > 0.01f)
            away = -Vector3.Normalize(toBoss);
        else
            away = normal;
        var point = new Vector3(fog.X + away.X * OutsideFog, fog.Y + AboveFloor, fog.Z + away.Z * OutsideFog);
        return (point, BossArenas.FacingYaw(point, fog) ?? fogYaw);
    }

    /// <summary>The map's enemy parts the boss entity names (itself, or the members of its group).</summary>
    public static List<MSBE.Part.Enemy> Members(MSBE msb, uint boss) =>
        msb.Parts.Enemies.Where(e => e.EntityID == boss || e.EntityGroupIDs.Contains(boss)).ToList();

    private static bool IsOurPoint(MSBE.Part.Player p, uint entityBase) =>
        p.EntityID >= entityBase + FirstPointNumber && p.EntityID < entityBase + FirstPointNumber + PointNumbers
        && p.Name == $"c0000_{p.EntityID - entityBase:D4}";

    /// <summary>
    /// Adds a landing point per fight to the layout (replacing an earlier build's) and returns the arenas, unnumbered.
    /// A fight whose boss or fog wall isn't in the layout is left out (with a note).
    /// </summary>
    public static List<Arena> Place(MSBE msb, MapId map, IEnumerable<Fight> fights, Func<int, string?> name, List<string> notes, ErNpc? waves = null)
    {
        uint entityBase = EntityBase(map);
        msb.Parts.Players.RemoveAll(p => IsOurPoint(p, entityBase));
        int stripped = WaveRosters.Strip(msb, entityBase);
        if (stripped > 0)
            notes.Add($"{map}: {stripped} wave survival parts/regions of an earlier build removed");
        var fightList = fights.ToList();
        var bossParts = fightList.SelectMany(f => Members(msb, f.Boss)).Select(e => e.EntityID).Where(id => id > 0)
            .Concat(fightList.Select(f => f.Boss)).ToHashSet();
        int waveNumber = 0;
        var taken = new HashSet<uint>(msb.Parts.GetEntries().Select(p => p.EntityID).Concat(msb.Regions.GetEntries().Select(r => (uint)r.EntityID)));
        var names = new HashSet<string>(msb.Parts.GetEntries().Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        var template = msb.Parts.Players.FirstOrDefault();
        var arenas = new List<Arena>();
        int number = FirstPointNumber;
        foreach (var f in fightList)
        {
            var members = Members(msb, f.Boss);
            var fog = msb.Parts.Assets.FirstOrDefault(a => a.EntityID == f.Fog);
            if (members.Count == 0 || fog is null)
            {
                notes.Add($"{map}: boss {f.Boss} (defeated {f.Defeated}) left out: {(members.Count == 0 ? "the boss" : $"fog asset {f.Fog}")} isn't in the layout");
                continue;
            }
            uint entity = 0;
            for (; number < FirstPointNumber + PointNumbers; number++)
                if (!taken.Contains(entityBase + (uint)number) && !names.Contains($"c0000_{number:D4}"))
                {
                    entity = entityBase + (uint)number++;
                    break;
                }
            if (entity == 0)
            {
                notes.Add($"{map}: no free landing point number left in {FirstPointNumber}-{FirstPointNumber + PointNumbers - 1}");
                break;
            }
            taken.Add(entity);
            if (!msb.Models.Players.Any(m => m.Name.Equals("c0000", StringComparison.OrdinalIgnoreCase)))
                msb.Models.Players.Add(new MSBE.Model.Player { Name = "c0000", SibPath = "" });
            var part = template is not null ? (MSBE.Part.Player)template.DeepCopy() : new MSBE.Part.Player { ModelName = "c0000" };
            part.Name = $"c0000_{entity - entityBase:D4}";
            names.Add(part.Name);
            part.InstanceID = (int)(entity - entityBase);
            part.EntityID = entity;
            Array.Clear(part.EntityGroupIDs);
            var (point, yaw) = Landing(fog.Position, fog.Rotation.Y, members[0].Position);
            part.Position = point;
            part.Rotation = new Vector3(0, yaw, 0);
            msb.Parts.Players.Add(part);
            var label = name(f.NameId) ?? $"{members[0].ModelName} ({map})";

            // Wave survival: a second point where the boss stands, in rooms wide enough (Devin 2026-12-09: "have the
            // wave based arena fights start in one of the elden ring larger boss arena's the original boss should not
            // be there during this time").
            float radius = Radius(members[0].Position, point);
            uint wavePoint = 0;
            float drop = MathF.Abs(members[0].Position.Y - point.Y);
            if (waves is not null && drop > MaxDrop)
                notes.Add($"{map}: {label}: the boss waits {drop:0} m above or below his fog wall: no wave survival here");
            else if (waves is not null && radius >= WaveRosters.MinErRadius)
            {
                for (; waveNumber < 30 && wavePoint == 0; waveNumber++)
                {
                    uint we = entityBase + (uint)(BossArenas.FirstWavePointNumber + waveNumber);
                    if (!taken.Contains(we) && !names.Contains($"c0000_{we - entityBase:D4}"))
                        wavePoint = we;
                }
                if (wavePoint > 0)
                {
                    taken.Add(wavePoint);
                    var wp = (MSBE.Part.Player)part.DeepCopy();
                    wp.Name = $"c0000_{wavePoint - entityBase:D4}";
                    names.Add(wp.Name);
                    wp.InstanceID = (int)(wavePoint - entityBase);
                    wp.EntityID = wavePoint;
                    wp.Position = members[0].Position + new Vector3(0, AboveFloor, 0);
                    wp.Rotation = new Vector3(0, BossArenas.FacingYaw(members[0].Position, point) ?? 0, 0);
                    msb.Parts.Players.Add(wp);
                }
                else
                    notes.Add($"{map}: {label}: no free wave point number in {BossArenas.FirstWavePointNumber}-{BossArenas.FirstWavePointNumber + 29}");
            }
            else if (waves is not null)
                notes.Add($"{map}: {label}: room {radius:0.#} m across to the fog, under {WaveRosters.MinErRadius} m: no wave survival here");
            arenas.Add(new Arena(map, label, f.Defeated, entity)
                { Point = point, Boss = f.Boss, WavePoint = wavePoint, Radius = radius, BossPart = (MSBE.Part.Enemy)members[0].DeepCopy() });
            notes.Add($"{map}: {label}: defeated flag {f.Defeated}, boss {f.Boss} at {members[0].Position.X:0.#} {members[0].Position.Y:0.#} {members[0].Position.Z:0.#}, "
                      + $"fog {fog.Name} ({fog.ModelName}) at {fog.Position.X:0.#} {fog.Position.Y:0.#} {fog.Position.Z:0.#}; lands at {point.X:0.#} {point.Y:0.#} {point.Z:0.#} (entity {entity})");
        }
        return arenas;
    }

    /// <summary>
    /// Places the co-op roster of each wave room of one map (after <see cref="Place"/>): ordinary kinds from the map's
    /// own enemies mixed with Dark Souls III ones from <paramref name="pool"/> (Devin 2026-12-10: "mixing ds3 and elden
    /// ring units"), weakest first; boss slots the room's own boss and others from the pool that fit the room: a boss
    /// comes only to a room at least as large as its own arena ("bosses that can spawn are size dependant on the arena
    /// to make sure we dont have things like dark eater midir spawning in a smaller room"). Returns the arenas with
    /// their rosters.
    /// </summary>
    public static List<Arena> PlaceRosters(MSBE msb, MapId map, IReadOnlyList<Arena> arenas, ErNpc waves, WaveRosters.MixPool? pool, List<string> notes,
        Func<Vector3, float?>? floor = null)
    {
        uint entityBase = EntityBase(map);
        var bossIds = arenas.SelectMany(a => Members(msb, a.Boss)).Select(e => e.EntityID).Where(id => id > 0).Concat(arenas.Select(a => a.Boss)).ToHashSet();
        var own = WaveRosters.ErKinds(msb, bossIds, waves.HpOf, waves.TeamOf);
        var kinds = WaveRosters.Mix(own, pool?.Kinds ?? [], waves.HpOf, map.ToString());
        if (pool is { Kinds.Count: > 0 })
            notes.Add($"{map}: roster kinds {string.Join(", ", kinds.Select(k => $"{k.ModelName}/{k.NPCParamID}{(own.Contains(k) ? "" : " (DS3)")}"))}");
        var graces = msb.Parts.Assets.Where(a => IsGraceModel(a.ModelName ?? "")).Select(a => a.Position).ToList();
        var taken = new HashSet<uint>(msb.Parts.GetEntries().Select(p => p.EntityID).Concat(msb.Regions.GetEntries().Select(r => (uint)r.EntityID)));
        int rosterNumber = 0;
        var result = new List<Arena>();
        foreach (var a in arenas)
        {
            var boss = Members(msb, a.Boss).FirstOrDefault();
            if (a.WavePoint == 0 || boss is null)
            {
                result.Add(a);
                continue;
            }
            var bosses = new List<WaveRosters.BossKind> { a.Kind ?? boss };
            bosses.AddRange(WaveRosters.FittingBosses(pool?.Bosses ?? [], a.Radius, boss.ModelName, a.Name, WaveRosters.Bosses - 1));
            var rosterNotes = new List<string>();
            var roster = WaveRosters.Place(msb, entityBase, boss, boss.Position, a.Point, a.Radius, kinds, bosses, graces, taken, ref rosterNumber, rosterNotes, floor, waves.LevelOf);
            notes.AddRange(rosterNotes.Select(n => $"{map}: {n}"));
            result.Add(a with { Roster = roster });
        }
        return result;
    }

    /// <summary>Gives the wave rooms their numbers: the <paramref name="most"/> largest ones, in the list's order (once the first ones of the list, whatever their size).</summary>
    public static void NumberWaves(List<Arena> arenas, int most, List<string> notes)
    {
        var chosen = arenas.Where(a => a.WavePoint > 0).OrderByDescending(a => a.Radius).ThenBy(a => a.Index).Take(most).Select(a => a.Index).ToHashSet();
        int next = 0;
        for (int i = 0; i < arenas.Count; i++)
        {
            bool wave = chosen.Contains(arenas[i].Index);
            if (arenas[i].WavePoint > 0 && !wave)
                notes.Add($"{arenas[i].Map}: {arenas[i].Name}: {arenas[i].Radius:0.#} m, the wave list ({most}) is full of larger rooms; no wave survival here");
            arenas[i] = arenas[i] with { WaveIndex = wave ? next++ : -1 };
        }
    }

    /// <summary>
    /// Links the wave rooms with rosters into a ring the run moves around (Devin 2026-12-10: "every 5 waves have it
    /// take you to another arena"), in a fixed shuffled order (a hash of each room's name) so neighbours are seldom
    /// the same map. Fewer than two rooms: no moves.
    /// </summary>
    public static void AddRing(List<Arena> arenas)
    {
        static uint Hash(string text)
        {
            uint h = 2166136261;
            foreach (var c in text)
                h = (h ^ c) * 16777619;
            return h;
        }
        var ring = arenas.Where(a => a.WaveIndex >= 0 && a.Roster is not null).OrderBy(a => Hash($"{a.Map} {a.Name}")).ThenBy(a => a.Index).ToList();
        for (int i = 0; i < arenas.Count; i++)
            if (arenas[i].NextWave >= 0)
                arenas[i] = arenas[i] with { NextWave = -1 };
        if (ring.Count < 2)
            return;
        for (int i = 0; i < ring.Count; i++)
            arenas[ring[i].Index] = arenas[ring[i].Index] with { NextWave = ring[(i + 1) % ring.Count].WaveIndex };
    }

    // ---- The warp events ----

    private const byte On = 1, Off = 0, EventFlagType = 0;
    private static EMEVD.Instruction SetFlag(uint flag, byte state) => RunEvents.Make(2003, 66, EventFlagType, flag, state);

    /// <summary>Adds (or replaces) one warp event per arena in common.emevd, started from the constructor, and the wave survival events of those with a wave point.</summary>
    public static void AddWarps(EMEVD common, IReadOnlyList<Arena> arenas)
    {
        bool Ours(long id) => IsArenaEvent(id) || WaveRosters.IsErWaveEvent(id);
        common.Events.RemoveAll(e => Ours(e.ID));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
        {
            constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            common.Events.Insert(0, constructor);
        }
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && Ours(BitConverter.ToUInt32(i.ArgData, 4)));
        foreach (var a in arenas)
        {
            if (a.Index < 0 || a.Index >= MaxArenas)
                throw new ArgumentOutOfRangeException(nameof(arenas), $"Elden Ring boss arena index {a.Index}");
            var e = new EMEVD.Event(EventId(a.Index), EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.Add(RunEvents.Make(1003, 0, On, EventFlagType, RequestFlag(a.Index)));
            e.Instructions.Add(SetFlag(RequestFlag(a.Index), Off));
            // An Elden Ring boss is not a DS3 run (ring slots, DS3 rules go back to Elden Ring's).
            e.Instructions.Add(SetFlag(RunEvents.Ds3RunActive, Off));
            // A boss fight here: no wave survival run stays on.
            e.Instructions.AddRange(WaveRosters.AllOff());
            // The boss is there again on the load: its map's events read the defeated flag as the map loads.
            e.Instructions.Add(SetFlag(a.Defeated, Off));
            var m = a.Map;
            e.Instructions.Add(RunEvents.Make(2003, 14, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index, a.PointEntity, 0));
            e.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));
            common.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, EventId(a.Index), 0u));
            if (a.WaveIndex >= 0)
                AddWaveEvents(common, constructor, a);
        }
    }

    /// <summary>
    /// Wave survival in an Elden Ring boss room (TestMenu waves.c). The warp (<see cref="WaveRosters.ErWarpEventId"/>)
    /// waits for its request flag, notes whether the boss was already beaten (<see cref="WaveRosters.ErWasBeatenFlag"/>,
    /// so the test menu can bring the boss back when the run ends if it wasn't), turns the defeated flag on so the
    /// map's own events leave the boss out and the fog down on the load, turns this run on (every other off) and warps
    /// to the boss's spot. The arrive event switches the boss off in case a map event still shows it and turns the
    /// pending flag off (the test menu's "arrived"). The flow event runs the waves as in a DS3 arena.
    /// </summary>
    private static void AddWaveEvents(EMEVD common, EMEVD.Event constructor, Arena a)
    {
        int k = a.WaveIndex;
        if (k >= WaveRosters.MaxErWaves)
            throw new ArgumentOutOfRangeException(nameof(a), $"Elden Ring wave arena index {k}");
        var m = a.Map;
        uint request = WaveRosters.ErRequestFlag(k), pending = WaveRosters.ErPendingFlag(k), beaten = WaveRosters.ErWasBeatenFlag(k);
        var e = new EMEVD.Event(WaveRosters.ErWarpEventId(k), EMEVD.Event.RestBehaviorType.Default);
        e.Instructions.Add(RunEvents.Make(1003, 0, On, EventFlagType, request));
        e.Instructions.Add(SetFlag(request, Off));
        e.Instructions.Add(SetFlag(RunEvents.Ds3RunActive, Off));
        e.Instructions.Add(SetFlag(beaten, Off));
        e.Instructions.Add(RunEvents.Make(1003, 1, (byte)1, Off, EventFlagType, a.Defeated));      // SKIP 1 IF not beaten yet
        e.Instructions.Add(SetFlag(beaten, On));
        e.Instructions.Add(SetFlag(a.Defeated, On));
        e.Instructions.Add(SetFlag(pending, On));
        e.Instructions.AddRange(WaveRosters.WarpLinesFor(WaveRosters.ErActiveFlag(k)));
        e.Instructions.Add(RunEvents.Make(2003, 14, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index, a.WavePoint, 0));
        e.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));
        common.Events.Add(e);
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));

        var arrive = new EMEVD.Event(WaveRosters.ErArriveEventId(k), EMEVD.Event.RestBehaviorType.Default);
        arrive.Instructions.Add(RunEvents.Make(1003, 0, On, EventFlagType, pending));
        arrive.Instructions.Add(RunEvents.Make(3, 30, (sbyte)0, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index));
        arrive.Instructions.Add(RunEvents.Make(3, 8, (sbyte)0, On, (sbyte)m.Area, (sbyte)m.Block, (sbyte)m.Region, (sbyte)m.Index));
        arrive.Instructions.Add(RunEvents.Make(1001, 0, 2f));
        arrive.Instructions.Add(RunEvents.Make(2004, 5, a.Boss, Off));
        arrive.Instructions.Add(SetFlag(pending, Off));
        arrive.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));
        common.Events.Add(arrive);
        constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)arrive.ID, 0u));

        if (a.Roster is not null)
        {
            var flow = WaveRosters.FlowEvent(WaveRosters.ErFlowEventId(k), WaveRosters.ErActiveFlag(k), m, a.Roster,
                a.NextWave >= 0 ? WaveRosters.ErRequestFlag(a.NextWave) : 0);
            common.Events.Add(flow);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)flow.ID, 0u));
        }
    }

    /// <summary>The wave survival list of the Elden Ring rooms (TestMenu waves.c), in darksign_bosses.tsv's columns plus the "was beaten" flag.</summary>
    public const string WaveListFile = "darksign_wave_arenas_er.tsv";

    public static IEnumerable<string> WaveListLines(IEnumerable<Arena> arenas) =>
        new[] { "# ER\tElden Ring map\tmap name\tboss\t0\tdefeated flag\twave warp request flag\twave pending flag\tarena radius m\tco-op active flag\twave value flag\twave value bits\tfighting flag\tready request flag\tready circle x y z\tboss already beaten flag (written by DarkSignPorter port-maps)" }
            .Concat(arenas.Where(a => a.WaveIndex >= 0).Select(a =>
                $"ER\t{a.Map}\tElden Ring {a.Map}\t{a.Name.Replace('\t', ' ')}\t0\t{a.Defeated}\t{WaveRosters.ErRequestFlag(a.WaveIndex)}\t{WaveRosters.ErPendingFlag(a.WaveIndex)}\t"
                + a.Radius.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)
                + WaveRosters.ListColumnsFor(WaveRosters.ErActiveFlag(a.WaveIndex), a.Roster)
                + $"\t{WaveRosters.ErWasBeatenFlag(a.WaveIndex)}"));

    /// <summary>darksign_er_bosses.tsv: one line per Elden Ring boss room, read by the boss rush (TestMenu bossrush.c).</summary>
    public static IEnumerable<string> ListLines(IEnumerable<Arena> arenas) =>
        new[] { "# Elden Ring map\tboss\tdefeated flag\twarp request flag (written by DarkSignPorter port-maps)" }
            .Concat(arenas.Select(a => $"{a.Map}\t{a.Name.Replace('\t', ' ')}\t{a.Defeated}\t{RequestFlag(a.Index)}"));

    // ---- The step ----

    /// <summary>Every Elden Ring map with both a script and a layout: dungeons (areas 10-59) and the open world (m60, m61).</summary>
    public static IEnumerable<MapId> CandidateMaps(Func<string, bool> contains)
    {
        for (int area = 10; area < 60; area++)
            for (int block = 0; block < 100; block++)
                if (new MapId(area, block, 0, 0) is var id && contains(MapEvents.ScriptPath(id)))
                    yield return id;
        foreach (int area in new[] { 60, 61 })
            for (int x = 0; x < 100; x++)
                for (int z = 0; z < 100; z++)
                    if (new MapId(area, x, z, 0) is var id && contains(MapEvents.ScriptPath(id)))
                        yield return id;
    }

    /// <summary>
    /// Finds Elden Ring's boss rooms, places their landing points, adds their warps to common.emevd and writes the list.
    /// <paramref name="skip"/>: maps the DS3 port took over (their layouts are DS3's now).
    /// </summary>
    /// <summary>
    /// "map-diag er-rosters [map ...]": the wave rosters of Elden Ring's own rooms placed in memory on the vanilla
    /// layouts (nothing written), with the floor read <see cref="Write"/> uses: the roster notes, to check where copies
    /// stand without a content build. Kinds come from the rooms' own maps (no DS3 kinds outside a port run).
    /// </summary>
    public static List<string> DiagRosters(PorterContext ctx, GameArchives er, IReadOnlyCollection<MapId> only)
    {
        var notes = new List<string>();
        var waves = ErNpc.Load(ctx, notes);
        var rooms = new List<(MapId Map, MSBE Msb, List<Arena> Arenas)>();
        int count = 0;
        foreach (var map in CandidateMaps(er.Contains).Where(m => only.Count == 0 || only.Contains(m)))
        {
            if (!er.Contains(MapPorter.MsbPath(map)) || !er.Contains(MapEvents.ScriptPath(map)))
                continue;
            var script = EMEVD.Read(er.Read(MapEvents.ScriptPath(map)));
            if (!script.Events.SelectMany(e => e.Instructions).Any(i => i.Bank == 2003 && i.ID == 12))
                continue;
            var msb = MSBE.Read(er.Read(MapPorter.MsbPath(map)));
            var assets = msb.Parts.Assets.Where(a => a.EntityID > 0).GroupBy(a => a.EntityID).ToDictionary(g => g.Key, g => g.First().ModelName);
            var fights = Find(script, id => assets.TryGetValue(id, out var model) ? model : null, []);
            var placed = Place(msb, map, fights, _ => null, [], waves)
                .Where(a => a.WavePoint > 0).Select(a => a with { Index = count, WaveIndex = count++ }).ToList();
            if (placed.Count > 0)
                rooms.Add((map, msb, placed));
        }
        var pool = WaveRosters.MixPool.Snapshot(rooms.SelectMany(r => r.Arenas).Where(a => a.BossPart is not null)
            .Select(a => new WaveRosters.PoolBoss(a.BossPart!, a.Radius, a.Name, false)));
        foreach (var (map, msb, mine) in rooms)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var near = mine.Select(a => (a.Point, Reach: a.Radius + 25f)).ToList();
            var ground = MapGround.LoadEr(er, map, msb, p => near.Any(n => Vector2.Distance(new(p.X, p.Z), new(n.Point.X, n.Point.Z)) < n.Reach));
            var mapNotes = new List<string>();
            PlaceRosters(msb, map, mine, waves, pool, mapNotes, ground.Known ? p => ground.Floor(p) : null);
            notes.AddRange(mapNotes.Where(n => n.Contains("wave rosters")).Select(n => $"{n} [floor read {clock.Elapsed.TotalSeconds:0.0} s]"));
        }
        return notes;
    }

    /// <param name="bars">Filled with the health bars of the maps read (<see cref="BossNames"/>).</param>
    /// <param name="skip">The maps that hold a DS3 one.</param>
    public static string Write(PorterContext ctx, GameArchives er, IReadOnlySet<MapId> skip, Dictionary<(string Model, int NpcParam), BossNames.Bar> bars)
    {
        Dictionary<int, string> npcNames;
        try { npcNames = ItemText.Load(er, "NpcName"); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { npcNames = []; }
        string? Name(int id) => id > 0 && npcNames.TryGetValue(id, out var n) ? n : null;
        var notes = new List<string>();
        // Wave rosters copy the room's map's own enemies: their HP, team and area's strength from the mod's regulation (DS3's enemies are in it by now).
        var waves = ErNpc.Load(ctx, notes);
        var arenas = new List<Arena>();
        var written = new List<string>();
        var wroteMaps = new List<(MapId Map, string ModMsb, DCX.CompressionInfo Compression)>();
        int maps = 0, scripts = 0;
        var commonFunc = er.Contains(MapEvents.CommonFunc) ? EMEVD.Read(er.Read(MapEvents.CommonFunc)) : null;
        var erDefs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("er-common")));
        var kits = new List<BossKits.Kit>();
        var kitLines = new List<(BossKits.Kit Kit, MSBE Layout)>();
        foreach (var map in CandidateMaps(er.Contains).Where(m => !skip.Contains(m)))
        {
            scripts++;
            var msbPath = MapPorter.MsbPath(map);
            if (!er.Contains(msbPath))
                continue;
            EMEVD script;
            try { script = EMEVD.Read(er.Read(MapEvents.ScriptPath(map))); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"{map}: script unreadable ({ex.Message})"); continue; }
            if (!script.Events.SelectMany(e => e.Instructions).Any(i => i.Bank == 2003 && i.ID == 12))
                continue;
            var modMsb = ctx.ModPath(MapPorter.ModParts(msbPath));
            var (vanilla, compression) = er.ReadWithCompression(msbPath);
            var msb = MSBE.Read(File.Exists(modMsb) ? DCX.Decompress(File.ReadAllBytes(modMsb)) : vanilla);
            var assets = msb.Parts.Assets.Where(a => a.EntityID > 0).GroupBy(a => a.EntityID).ToDictionary(g => g.Key, g => g.First().ModelName);
            foreach (var (who, bar) in BossNames.Of(script, commonFunc, msb))
                bars.TryAdd(who, bar);
            var mapNotes = new List<string>();
            var fights = Find(script, id => assets.TryGetValue(id, out var model) ? model : null, mapNotes);
            notes.AddRange(mapNotes.Select(n => $"{map}: {n}"));
            if (fights.Count == 0)
                continue;
            var placed = Place(msb, map, fights, Name, notes, waves);
            if (placed.Count == 0)
                continue;
            if (arenas.Count + placed.Count > MaxArenas)
            {
                notes.Add($"{map}: left out, the list is full ({MaxArenas})");
                break;
            }
            // The rooms' own fights, for copies of their bosses elsewhere.
            try
            {
                foreach (var kit in ErBossKits.Find(msb, script, map, placed.Select(a => (fights.First(f => f.Defeated == a.Defeated), a.Name)).ToList(), erDefs))
                {
                    kits.Add(kit);
                    kitLines.Add((kit, msb));
                    notes.Add($"{map}: {kit.Name}'s own scripts: {kit.Events.Count} events" + (kit.Companions.Count > 0 ? $", with {string.Join(" ", kit.Companions.Select(c => $"{c.Ds3Entity}/{c.Model}"))}" : ""));
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { notes.Add($"{map}: FAIL its bosses' own scripts not read ({ex.Message}); copies of them have only their first half"); }
            foreach (var a in placed)
                arenas.Add(a with
                {
                    Index = arenas.Count,
                    Kind = kits.FirstOrDefault(k => k.Map == map && k.Defeated == a.Defeated) is { } own && a.BossPart is { } plain
                        ? WaveRosters.BossKind.Of(plain, own, id => msb.Parts.Enemies.FirstOrDefault(e => e.EntityID == (uint)id), notes).DeepCopy() : null,
                });
            Directory.CreateDirectory(Path.GetDirectoryName(modMsb)!);
            File.WriteAllBytes(modMsb, DcxPack.Compress(msb.Write(), compression));
            written.Add(msbPath);
            wroteMaps.Add((map, modMsb, compression));
            maps++;
        }

        NumberWaves(arenas, WaveRosters.MaxErWaves, notes);
        notes.Insert(0, ErBossKits.Write(ctx, er, kitLines, erDefs, skip));

        // Second pass, once every room is known: the rosters, with bosses from every game's rooms that fit (a boss's
        // own room radius), and the maps' scripts switching the rosters off at load.
        var pool = WaveRosters.MixPool.Snapshot(arenas.Where(a => a.BossPart is not null)
            .Select(a => new WaveRosters.PoolBoss(a.Kind ?? a.BossPart!, a.Radius, a.Name, false)));
        notes.Add($"wave rosters: {pool.Kinds.Count} Dark Souls III enemy kinds and {pool.Bosses.Count(b => b.Ds3)} DS3 + {pool.Bosses.Count(b => !b.Ds3)} Elden Ring bosses to mix in");
        int kitCopies = 0;
        foreach (var (map, modMsb, compression) in wroteMaps)
        {
            var mine = arenas.Where(a => a.Map == map).ToList();
            var groups = new List<uint>();
            if (mine.Any(a => a.WaveIndex >= 0))
            {
                var msb = MSBE.Read(DCX.Decompress(File.ReadAllBytes(modMsb)));
                // The room's own floor (Elden Ring's collision of the map), so no copy stands over a drop (WaveRosters.Stand).
                MapGround? ground = null;
                // The assets around the rooms too: many rooms stand on asset floors (catacombs, caves, field arenas).
                var near = mine.Where(a => a.WaveIndex >= 0).Select(a => (a.Point, Reach: a.Radius + 25f)).ToList();
                try { ground = MapGround.LoadEr(er, map, msb, p => near.Any(n => Vector2.Distance(new(p.X, p.Z), new(n.Point.X, n.Point.Z)) < n.Reach)); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    notes.Add($"{map}: the map's collision didn't read ({ex.Message}); its rosters are not checked for floor");
                }
                var withRosters = PlaceRosters(msb, map, mine.Where(a => a.WaveIndex >= 0).ToList(), waves, pool, notes,
                    ground is { Known: true } g ? p => g.Floor(p) : null);
                foreach (var a in withRosters)
                    arenas[a.Index] = a;
                groups.AddRange(withRosters.Where(a => a.Roster is not null).Select(a => a.Roster!.Group));
                File.WriteAllBytes(modMsb, DcxPack.Compress(msb.Write(), compression));
            }
            // The map's rosters stay off from the load until a wave switches them on (WaveRosters.KeepOffAtLoad).
            var modScript = ctx.ModPath(MapPorter.ModParts(MapEvents.ScriptPath(map)));
            if (groups.Count > 0 || File.Exists(modScript))
            {
                var (vanillaScript, scriptCompression) = er.ReadWithCompression(MapEvents.ScriptPath(map));
                var own = File.Exists(modScript) ? EMEVD.Read(DCX.Decompress(File.ReadAllBytes(modScript))) : EMEVD.Read(vanillaScript);
                int lines = WaveRosters.KeepOffAtLoad(own, EntityBase(map), groups);
                // The bosses' own scripts, for the copies in this map's rosters.
                var (copies, why) = BossKits.StartIn(own, mine.Select(a => arenas[a.Index]).Where(a => a.Roster is not null)
                    .Select(a => (WaveRosters.ErActiveFlag(a.WaveIndex), a.Roster!.Kits)));
                kitCopies += copies;
                if (why.Length > 0)
                    notes.Add($"{map}: bosses' own scripts not started: {why}");
                if (groups.Count > 0 && lines == 0)
                    notes.Add($"{map}: the map script's constructor takes parameters; rosters not switched off at load");
                File.WriteAllBytes(modScript, DcxPack.Compress(own.Write(), scriptCompression));
                written.Add(MapEvents.ScriptPath(map));
            }
        }
        AddRing(arenas);

        const string Common = "/event/common.emevd.dcx";
        var modCommon = ctx.ModPath(MapPorter.ModParts(Common));
        var (vanillaCommon, commonCompression) = er.ReadWithCompression(Common);
        var common = EMEVD.Read(File.Exists(modCommon) ? DCX.Decompress(File.ReadAllBytes(modCommon)) : vanillaCommon);
        AddWarps(common, arenas);
        if (RunEvents.StepsAfterWarp(common) is { Count: > 0 } lost)
            throw new InvalidDataException($"common.emevd events with steps after their Warp Player: {string.Join(", ", lost)}");
        Directory.CreateDirectory(Path.GetDirectoryName(modCommon)!);
        File.WriteAllBytes(modCommon, DcxPack.Compress(common.Write(), commonCompression));
        File.WriteAllLines(ctx.ModPath(ListFile), ListLines(arenas));
        File.WriteAllLines(ctx.ModPath(WaveListFile), WaveListLines(arenas));
        File.WriteAllLines(ctx.ModPath(LayoutsFile), written);

        var report = ctx.WorkPath("reports", "er-boss-arenas.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllLines(report, notes);
        return $"Elden Ring boss arenas: {arenas.Count} boss rooms in {maps} maps ({scripts} map scripts read), warp flags {RequestFlag(0)}+ "
               + $"({ListFile}; details in Work\\reports\\er-boss-arenas.txt); wave survival in {arenas.Count(a => a.WaveIndex >= 0)} of them "
               + $"({arenas.Count(a => a.Roster is not null && a.WaveIndex >= 0)} with co-op rosters, {WaveListFile}; {kitCopies} bosses with their fight's scripts, {kits.Count} of Elden Ring's have some): {string.Join(", ", arenas.Take(12).Select(a => a.Name))}{(arenas.Count > 12 ? ", ..." : "")}";
    }
}
