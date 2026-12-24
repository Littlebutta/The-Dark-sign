using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// A room's backdrop and the map's sky, switched by the collision the player stands on, as DS3's groups switch them.
/// <para>
/// A backdrop (<see cref="MapStandIns.IsBackdrop"/>) is a piece DS3 draws only from the collisions of one closed room,
/// standing around it: Darkeater Midir's abyss (m51_00 m040001_7000: rock wall, the abyss dome m51_00_enkei_33_a, the
/// aurora, the waterfalls; 1.9 x 0.8 x 1.8 km, up to y 13), shown only from h010200 and h012100-h012104. From those
/// six collisions DS3 draws none of the city's sky (sky dome m900001, cloud dome m900011, far cliffs m000016); from
/// every other collision it draws the sky and not the abyss (read on Devin's files, 2026-12-04).
/// </para>
/// <para>
/// Elden Ring ignores ported pieces' draw groups (proven on 1.0.681), so the port drew both everywhere: the abyss dome
/// and its aurora wrapped the whole Ringed City inside the city's sky dome ("multiple skyboxes flickering inside each
/// other", playtest 2026-12-04), and the city's sky lit up the holes of Midir's cave ("large bright spots in the
/// caverns"). The same holds for every backdrop the porter keeps (Lothric Castle m900190_2000, Smouldering Lake
/// m002060_5000, Irithyll Dungeon m012510_3000, the Dreg Heap m040001_3000).
/// </para>
/// <para>
/// So each backdrop and the sky pieces around its room (pieces DS3 never draws from the room's collisions whose box
/// holds at least half of the room's floor: domes, cloud layers, far cliffs) get entity IDs, the room's collisions
/// too, and the map's script runs one event per backdrop (Elden Ring's EMEDF, DarkScript3 er-common): backdrop off and
/// sky on; wait until the player stands on one of the room's collisions (11[02] IF Player Standing On Hit, an OR
/// group); backdrop on and sky off; wait until the player stands on none of them; restart. 2012[01] Activate Map
/// Part switches the pieces, as <see cref="MapStates"/> does.
/// </para>
/// Unproven in game: that Activate Map Part hides ported pieces and that Standing On Hit reports ported collisions.
/// </summary>
public static class MapRoomBackdrops
{
    /// <summary>Entity numbers (map-local) this step gives: 9700-9799 (MapStates 9000-9599, ScriptPoses 9600-9699, spawn points 9800-).</summary>
    public const int FirstLocal = 9700, LastLocal = 9799;

    /// <summary>The events, map-local: 9700 + backdrop index.</summary>
    public const int FirstEvent = 9700;

    public const int MaxRooms = 10;

    /// <summary>One backdrop's switch in one ported map: the room's collisions, the backdrop's pieces and the sky's.</summary>
    public sealed record Room(string Backdrop, IReadOnlyList<uint> Collisions, IReadOnlyList<uint> Backdrops, IReadOnlyList<uint> Sky, IReadOnlyList<string> SkyNames);

    private static readonly object Lock = new();
    private static readonly Dictionary<MapId, List<Room>> Plans = new();

    public static void Clear()
    {
        lock (Lock)
            Plans.Clear();
    }

    public static IReadOnlyList<Room> For(MapId er)
    {
        lock (Lock)
            return Plans.TryGetValue(er, out var rooms) ? rooms : [];
    }

    /// <summary>
    /// The sky pieces around a room: never drawn by DS3 from <paramref name="roomCollisions"/>, drawn from some other
    /// collision, and holding at least half of the room's floor cells in their box.
    /// </summary>
    public static List<string> SkyAround(MSB3 ds3, IReadOnlyList<MapStandIns.PieceBox> pieces, IReadOnlyCollection<string> roomCollisions,
        IReadOnlyList<Vector3> roomFloor, IReadOnlySet<string> exclude)
    {
        var result = new List<string>();
        if (roomFloor.Count == 0)
            return result;
        var collisions = ds3.Parts.Collisions;
        var room = collisions.Where(c => roomCollisions.Contains(c.Name)).ToList();
        var others = collisions.Where(c => !roomCollisions.Contains(c.Name)).ToList();
        var parts = ds3.Parts.MapPieces.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var box in pieces)
        {
            if (exclude.Contains(box.Name) || !parts.TryGetValue(box.Name, out var part) || MapDrawGroups.IsEmpty(part.DrawGroups))
                continue;
            if (room.Any(c => Meets(part.DrawGroups, c.DispGroups)) || !others.Any(c => Meets(part.DrawGroups, c.DispGroups)))
                continue;
            int inside = roomFloor.Count(at => Vector3.Clamp(at, box.Min, box.Max) == at);
            if (inside * 2 >= roomFloor.Count)
                result.Add(box.Name);
        }
        return result;
    }

    private static bool Meets(uint[] draw, uint[] display)
    {
        for (int i = 0; i < Math.Min(draw.Length, display.Length); i++)
            if ((draw[i] & display[i]) != 0)
                return true;
        return false;
    }

    /// <summary>
    /// Gives the room's collisions, the backdrops and the sky around each room entity IDs in the ported layout
    /// <paramref name="msb"/> and keeps the plan for <see cref="AddTo"/>. Returns the port log line.
    /// </summary>
    public static string Plan(MSBE msb, MapId ds3Id, MapId er, MSB3 ds3, IReadOnlyList<MapStandIns.PieceBox> pieces,
        IReadOnlyList<MapWorldFloor.Cell> floor, IReadOnlyDictionary<string, IReadOnlyList<string>> backdrops)
    {
        lock (Lock)
            Plans.Remove(er);
        if (backdrops.Count == 0)
            return "";
        var used = msb.Parts.GetEntries().Select(p => p.EntityID).Concat(msb.Regions.GetEntries().Select(r => r.EntityID))
            .Where(id => id != 0 && id != uint.MaxValue).ToHashSet();
        int next = FirstLocal;
        uint? NewEntity()
        {
            while (next <= LastLocal && used.Contains((uint)(er.EntityBase + next)))
                next++;
            if (next > LastLocal)
                return null;
            var id = (uint)(er.EntityBase + next++);
            used.Add(id);
            return id;
        }
        // A part keeps an ID it already has (DS3's, or a map state's) only when nothing else switches it: those are skipped.
        var piecesByName = msb.Parts.MapPieces.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var collisionsByName = msb.Parts.Collisions.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var allBackdrops = backdrops.Keys.ToHashSet(StringComparer.Ordinal);
        var rooms = new List<Room>();
        var notes = new List<string>();
        // Backdrops drawn from the same collisions are one room's surroundings (Midir's m040001_7000 and the rock wall
        // over the arena m040020_7147): one switch shows them together.
        var groups = backdrops.OrderBy(b => b.Key, StringComparer.Ordinal)
            .GroupBy(b => string.Join("|", b.Value.Order(StringComparer.Ordinal)), StringComparer.Ordinal)
            .Select(g => (Backdrop: g.First().Key, Members: g.Select(b => b.Key).ToList(), From: g.First().Value)).Take(MaxRooms);
        foreach (var (backdrop, members, from) in groups)
        {
            var roomFloor = floor.Where(c => from.Contains(c.Collision)).Select(c => c.At).ToList();
            var skyNames = SkyAround(ds3, pieces, from.ToList(), roomFloor, allBackdrops);
            var collisionIds = new List<uint>();
            foreach (var name in from)
            {
                if (!collisionsByName.TryGetValue(name, out var c))
                    continue;
                if (c.EntityID == 0 || c.EntityID == uint.MaxValue)
                {
                    if (NewEntity() is not { } id)
                        break;
                    c.EntityID = id;
                }
                collisionIds.Add(c.EntityID);
            }
            List<uint> Switchable(IEnumerable<string> names, string what)
            {
                var ids = new List<uint>();
                foreach (var name in names)
                {
                    if (!piecesByName.TryGetValue(name, out var p))
                        continue;
                    if (p.EntityID != 0 && p.EntityID != uint.MaxValue)
                    {
                        notes.Add($"{name} ({what}) already has entity {p.EntityID}, not switched");
                        continue;
                    }
                    if (NewEntity() is not { } id)
                    {
                        notes.Add($"no entity number left for {name}");
                        break;
                    }
                    p.EntityID = id;
                    ids.Add(id);
                }
                return ids;
            }
            var backdropIds = Switchable(members, "backdrop");
            var skyIds = Switchable(skyNames, "sky");
            if (collisionIds.Count == 0 || backdropIds.Count == 0)
            {
                notes.Add($"{backdrop}: {(collisionIds.Count == 0 ? "none of its room's collisions is in the layout" : "not in the layout")}; not switched");
                continue;
            }
            rooms.Add(new Room(members.Count > 1 ? $"{backdrop} (+{string.Join(", ", members.Skip(1))})" : backdrop, collisionIds, backdropIds, skyIds, skyNames));
        }
        lock (Lock)
            Plans[er] = rooms;
        return $"{ds3Id} -> {er}: room backdrops switched by the collision the player stands on: "
               + (rooms.Count == 0 ? "none" : string.Join("; ", rooms.Select(r =>
                   $"{r.Backdrop} on only on {r.Collisions.Count} room collisions, {r.Sky.Count} sky pieces around the room off there"
                   + (r.SkyNames.Count > 0 ? $" ({string.Join(", ", r.SkyNames.Take(10))}{(r.SkyNames.Count > 10 ? ", ..." : "")})" : ""))))
               + (notes.Count > 0 ? "; " + string.Join("; ", notes.Take(8)) : "");
    }

    private const byte On = 1, Off = 0, Pass = 1, Fail = 0, EndRestart = 1;

    /// <summary>The events of one room (see the class summary).</summary>
    public static EMEVD.Event Event(long id, Room room)
    {
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
        void SetAll(IEnumerable<uint> parts, byte state)
        {
            foreach (var p in parts)
                e.Instructions.Add(RunEvents.Make(2012, 1, p, state));         // Activate Map Part
        }
        void WaitStanding(bool on)
        {
            sbyte group = on ? (sbyte)-1 : (sbyte)-2;
            foreach (var c in room.Collisions)
                e.Instructions.Add(RunEvents.Make(11, 2, group, c));            // IF Player Standing On Hit (OR group)
            e.Instructions.Add(RunEvents.Make(0, 0, (sbyte)0, on ? Pass : Fail, group)); // IF Condition Group
        }
        SetAll(room.Backdrops, Off);
        SetAll(room.Sky, On);
        WaitStanding(true);
        SetAll(room.Backdrops, On);
        SetAll(room.Sky, Off);
        WaitStanding(false);
        e.Instructions.Add(RunEvents.Make(1000, 4, EndRestart));                // END (restart)
        return e;
    }

    /// <summary>Adds the rooms' events to a ported map's script, started from its event 0. Returns how many were added.</summary>
    public static int AddTo(EMEVD script, MapId er)
    {
        long first = er.EntityBase + FirstEvent;
        script.Events.RemoveAll(e => e.ID >= first && e.ID < first + MaxRooms);
        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            return 0;
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8
                                               && BitConverter.ToUInt32(i.ArgData, 4) is var id && id >= first && id < first + MaxRooms);
        var rooms = For(er);
        for (int k = 0; k < rooms.Count; k++)
        {
            var e = Event(first + k, rooms[k] with { Backdrops = MapSkyLayers.With(er, rooms[k].Backdrops), Sky = MapSkyLayers.With(er, rooms[k].Sky) });
            script.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, (uint)e.ID, 0u));   // Initialize Event
        }
        return rooms.Count;
    }
}
