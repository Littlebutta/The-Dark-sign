using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The worlds DS3 lets the player step into: Leonhard's (the Black Eye Orb, in front of Irithyll's cathedral), Anri's
/// (against Aldrich), and Sirris' two (against Creighton in Irithyll, against Hodrick in the Undead Settlement).
/// <para>
/// Both games make them the same way. The map file has an entry per visit ("PseudoMultiplayer": whose world, the place
/// it is entered from, the point the player arrives at, a role) and the map is loaded in a state of its own, whose
/// row in the table CeremonyParam / Ceremony names a layer: only parts with that layer's bit stand there. The visit
/// itself starts from an effect with the bit "requestNpcInvade" (15 in both games; <see cref="SpEffectPort"/>), which
/// DS3's scripts put on the player at the sign (common event 20005060) and the orb by being used. Until
/// 25 December 2026 the scripts came over but nothing else did: the sign was shown, the dialog asked, and nothing happened.
/// </para>
/// <para>Elden Ring's side, read in its files and in eldenring.exe 2.7.2 (Raya Lucaria's two visits, m14):</para>
/// <list type="bullet">
/// <item>The states are numbered 20, 30, 40..., on layers 2, 3, 4...; the table's row is the map's number and the state
/// (14000020). Everyone of the map's own world is on the layers 0 and 1, visitors on their visit's alone (0xFFFFFC03,
/// 0xFFFFFC04). DS3's layers 12 to 15 become these (<see cref="LayersOf"/>).</item>
/// <item>The entry's role is DS3's but for the invader (3, DS3 1); its state number is what the scripts' "Ceremony Active"
/// lines compare with; the arrival point is a spawn point (DS3: an invasion point).</item>
/// <item>A script ends the visit: 2003[77] says where the player stands again, 2003[74] ends it
/// (<see cref="AddTo"/>, as Elden Ring's common event 90005796). DS3's program did this by itself.</item>
/// <item>What happens in the visited world stays there: the flags are copied on the way in and the copy is thrown away
/// on the way back (+0x5cf270, +0x5d3b20), all but the numbers 6000-8999 and 60000-89999 (+0x5d1af0). So the flags
/// that say a visit has been done, 8200, 8220, 8240 and 8260, get numbers there (<see cref="KeptFlags"/>); in DS3 they
/// are in such a range too.</item>
/// </list>
/// </summary>
public static class Visits
{
    /// <summary>One visit of a DS3 map.</summary>
    /// <param name="Order">Its place in the map file, from 0.</param>
    /// <param name="Host">DS3 entity of the one whose world it is.</param>
    /// <param name="Layer">The DS3 layer bit of the state the map is in then.</param>
    /// <param name="Arrival">DS3 entity of the region the player arrives at.</param>
    /// <param name="Role">DS3's role of the player: 0 helper, 1 invader.</param>
    /// <param name="Place">The region it can be entered from.</param>
    public sealed record Visit(string Name, int Order, int Host, int Layer, int Arrival, int Role, MSB3.Region Place)
    {
        /// <summary>The state's number in Elden Ring (its own maps: 20, 30, 40, 50).</summary>
        public int State => 10 * Bit;

        /// <summary>The state's layer in Elden Ring.</summary>
        public int Bit => FirstBit + Order;
    }

    /// <summary>A visit DS3's script can bring to an end: the flag that says it is done, and where the player stands after it.</summary>
    public sealed record Way(Visit Visit, int DoneFlag, int ReturnLocal, Vector3 Position, Vector3 Rotation);

    /// <summary>Layers 0 and 1 are the map's own world; Elden Ring's files use none above 9.</summary>
    private const int FirstBit = 2, LastBit = 9;
    private const uint OwnBits = 0b11, All = MapStates.AllLayers;

    /// <summary>DS3 common events: the sign (done flag, announced, condition, yes, no, dialog, prompt, sign object, effect), and the kill that ends it (done flag, target).</summary>
    private const int SignEvent = 20005060, KillEvent = 20005061;

    /// <summary>
    /// DS3's flags for a visit that is done, and their Elden Ring numbers: in the range a visit keeps (see the class
    /// summary), where Elden Ring has its own (7608 to 7611). None of its scripts or tables uses 7703 to 7999.
    /// </summary>
    public static readonly IReadOnlyDictionary<long, long> KeptFlags = new Dictionary<long, long>
    {
        [8200] = 7990, [8220] = 7991, [8240] = 7992, [8260] = 7993,
    };

    /// <summary>Whether what a visit does to an Elden Ring flag is still there after it.</summary>
    public static bool Keeps(long erFlag) => erFlag is (>= 6000 and < 9000) or (>= 60000 and < 90000);

    /// <summary>The visits of a DS3 map, from its file and its rows of CeremonyParam (<see cref="MapStates.Load"/>).</summary>
    public static List<Visit> Of(MSB3 ds3, MapId ds3Id)
    {
        var visits = new List<Visit>();
        if (ds3.Events.PseudoMultiplayers.Count == 0 || MapStates.For(ds3Id) is not { } info || !MsbPort.BaseLayerMeans(ds3))
            return visits;
        foreach (var e in ds3.Events.PseudoMultiplayers)
            if (FirstBit + visits.Count <= LastBit && e.UnkT0C / 10_000 == ds3Id.Area * 100 + ds3Id.Block
                && info.Layers.TryGetValue(e.UnkT0C % 10_000, out var layer)
                && ds3.Regions.GetEntries().FirstOrDefault(r => r.Name == e.PointName) is { } place)
                visits.Add(new Visit(e.Name, visits.Count, e.HostEntityID, layer, e.UnkT10, e.UnkT14 & 0xFF, place));
        return visits;
    }

    /// <summary>The DS3 layer bits of a map's visits.</summary>
    public static uint Mask(IEnumerable<Visit> visits) => visits.Aggregate(0u, (m, v) => m | 1u << v.Layer);

    /// <summary>The DS3 parts that stand in a visited world and not in the map's own.</summary>
    public static HashSet<string> Visitors(MSB3 ds3, MapId ds3Id)
    {
        uint own = MapStates.OwnLayers(ds3, ds3Id), visited = Mask(Of(ds3, ds3Id));
        return visited == 0 || own == All ? [] : ds3.Parts.Enemies.Cast<MSB3.Part>().Concat(ds3.Parts.Objects)
            .Where(p => (p.MapStudioLayer & own) == 0 && (p.MapStudioLayer & visited) != 0).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>A DS3 part's layers in Elden Ring: off the map's own world, off each visit that doesn't show it, on every other.</summary>
    public static uint LayersOf(uint ds3Layer, uint own, IEnumerable<Visit> visits) =>
        visits.Where(v => (ds3Layer & 1u << v.Layer) == 0).Aggregate((ds3Layer & own) == 0 ? All & ~OwnBits : All, (m, v) => m & ~(1u << v.Bit));

    /// <summary>
    /// The layers of every part of a finished map: all of them, or <see cref="LayersOf"/> where DS3's part isn't in every
    /// visited world. <paramref name="partNames"/>: DS3's parts and the names they were placed under.
    /// <para>All of them is said here because a ported part is a copy of one of Elden Ring's (a person of one in the same
    /// clothes): the one it was copied from can be a visitor of its own map (Raya Lucaria's 14000712, 713, 715, 716), and
    /// can be switched off in the game as it was sold ("disable in release": Raya Lucaria's platoon leader c0100).</para>
    /// </summary>
    public static string SetLayers(MSB3? ds3, MSBE msb, MapId? ds3Id, IReadOnlyDictionary<string, string> partNames)
    {
        int leftovers = 0;
        foreach (var p in msb.Parts.GetEntries())
            if (AlwaysThere(p))
                leftovers++;
        int hidden = 0, visitors = 0;
        if (ds3 is not null && ds3Id is { } id && Of(ds3, id) is { Count: > 0 } visits)
        {
            uint own = MapStates.OwnLayers(ds3, id);
            var byName = new Dictionary<string, MSBE.Part>(StringComparer.Ordinal);
            foreach (var p in msb.Parts.Enemies.Cast<MSBE.Part>().Concat(msb.Parts.Assets))
                byName.TryAdd(p.Name, p);
            foreach (var src in ds3.Parts.Enemies.Cast<MSB3.Part>().Concat(ds3.Parts.Objects))
            {
                uint layers = LayersOf(src.MapStudioLayer, own, visits);
                if (layers == All || !partNames.TryGetValue(src.Name, out var name) || !byName.TryGetValue(name, out var part))
                    continue;
                part.MapStudioLayer = layers;
                if ((layers & OwnBits) == 0)
                    visitors++;
                else
                    hidden++;
            }
        }
        return (visitors + hidden > 0 ? $"other worlds' layers: {visitors} parts stand only in a visited world, {hidden} are missing from one; " : "")
               + $"{leftovers} parts no longer carry the layers or the release switch of the Elden Ring part they were copied from";
    }

    /// <summary>A part that stands in every state of the map, in every edition of the game. True when it did not.</summary>
    public static bool AlwaysThere(MSBE.Part part)
    {
        bool was = part.MapStudioLayer == All && part.GameEditionDisable == MSBE.Part.GameEditionDisableType.NeverDisable;
        part.MapStudioLayer = All;
        part.GameEditionDisable = MSBE.Part.GameEditionDisableType.NeverDisable;
        return !was;
    }

    /// <summary>The lines of a DS3 script that start a common event (2000[06]: event, then what it is handed).</summary>
    private static IEnumerable<EMEVD.Instruction> Calls(EMEVD script, int commonEvent) => script.Events.SelectMany(e => e.Instructions)
        .Where(i => i.Bank == 2000 && i.ID == 6 && i.ArgData.Length >= 12 && BitConverter.ToInt32(i.ArgData, 0) == commonEvent);

    /// <summary>First map number tried for the points the player stands on again: no DS3 map and no other step has one there.</summary>
    private const int FirstReturnLocal = 8700;

    /// <summary>
    /// The visits with an end: DS3's script calls the sign's event with an object inside the visit's region, or the kill's
    /// with someone who stands in that world. The player comes back to the sign, or to the middle of the region.
    /// </summary>
    public static List<Way> Ways(MSB3 ds3, EMEVD script, MapId ds3Id, List<string>? notes = null)
    {
        var visits = Of(ds3, ds3Id);
        if (visits.Count == 0)
            return [];
        int Arg(EMEVD.Instruction call, int n) => 4 + 4 * n + 4 <= call.ArgData.Length ? BitConverter.ToInt32(call.ArgData, 4 + 4 * n) : 0;
        var signs = Calls(script, SignEvent)
            .Select(c => (Done: Arg(c, 0), Object: ds3.Parts.Objects.FirstOrDefault(o => o.EntityID > 0 && o.EntityID == Arg(c, 7)))).ToList();
        var kills = Calls(script, KillEvent)
            .Select(c => (Done: Arg(c, 0), Who: ds3.Parts.Enemies.FirstOrDefault(e => e.EntityID > 0 && e.EntityID == Arg(c, 1)))).ToList();
        var used = ds3.Parts.GetEntries().SelectMany(p => (p.EntityGroups ?? []).Append(p.EntityID)).Concat(ds3.Regions.GetEntries().Select(r => r.EntityID))
            .Where(e => ds3Id.OwnsDs3Id(e)).Select(e => e - ds3Id.Ds3EntityBase).ToHashSet();
        var ways = new List<Way>();
        int local = FirstReturnLocal;
        foreach (var v in visits)
        {
            var sign = signs.FirstOrDefault(s => s.Object is { } o && MsbPort.Inside(v.Place, o.Position));
            var kill = kills.FirstOrDefault(k => k.Who is { } w && (w.EntityID == v.Host || (w.MapStudioLayer & 1u << v.Layer) != 0
                                                                                            && (w.MapStudioLayer & MapStates.OwnLayers(ds3, ds3Id)) == 0));
            int done = sign.Object is not null ? sign.Done : kill.Done;
            if (done <= 0)
            {
                notes?.Add($"visit \"{v.Name}\" left out: DS3's script has no flag for its end");
                continue;
            }
            while (used.Contains(local))
                local++;
            ways.Add(new Way(v, done, local++, sign.Object?.Position ?? v.Place.Position, sign.Object?.Rotation ?? v.Place.Rotation));
        }
        return ways;
    }

    /// <summary>The number of a map as Elden Ring's files write it: 14000000 for m14_00_00_00.</summary>
    public static int Digits(MapId map) => ((map.Area * 100 + map.Block) * 100 + map.Region) * 100 + map.Index;

    /// <summary>
    /// The map file's entries, after its regions and parts are placed. <paramref name="partNames"/> as in <see cref="SetLayers"/>.
    /// Returns the log line ("" for a map without visits).
    /// </summary>
    public static string Place(MSB3 ds3, EMEVD script, MSBE msb, MapId ds3Id, MapId erId, IReadOnlyDictionary<string, string> partNames, List<string> notes)
    {
        int nextRegion = msb.Regions.GetEntries().Select(r => r.RegionID).DefaultIfEmpty(-1).Max() + 1;
        int nextEvent = msb.Events.GetEntries().Select(e => e.EventID).DefaultIfEmpty(-1).Max() + 1;
        var names = msb.Regions.GetEntries().Select(r => r.Name).Concat(msb.Events.GetEntries().Select(e => e.Name)).ToHashSet(StringComparer.Ordinal);
        string Name(string name)
        {
            var unique = name;
            for (int n = 2; !names.Add(unique); n++)
                unique = $"{name} ({n})";
            return unique;
        }
        void Point(string name, uint entity, Vector3 position, Vector3 rotation) => msb.Regions.SpawnPoints.Add(new MSBE.Region.SpawnPoint
        {
            Name = Name(name), Shape = new MSB.Shape.Sphere(0.5f), Position = position, Rotation = rotation, EntityID = entity,
            RegionID = nextRegion++, MapStudioLayer = All, MapID = -1, UnkE08 = 255, UnkS04 = 0, UnkS0C = -1,
        });

        var done = new List<string>();
        var ways = Ways(ds3, script, ds3Id, notes);
        foreach (var way in ways)
        {
            var v = way.Visit;
            var host = ds3.Parts.Enemies.FirstOrDefault(e => e.EntityID == v.Host);
            var arrival = ds3.Regions.GetEntries().FirstOrDefault(r => r.EntityID > 0 && r.EntityID == v.Arrival);
            uint placeEntity = v.Place.EntityID > 0 ? (uint)ds3Id.MoveEntity(v.Place.EntityID, erId) : 0;
            var place = msb.Regions.GetEntries().FirstOrDefault(r => placeEntity > 0 ? r.EntityID == placeEntity : r.Name == v.Place.Name);
            var problem = host is null || !partNames.ContainsKey(host.Name) ? $"its host {v.Host} isn't placed"
                : arrival is null ? $"DS3 has no arrival point {v.Arrival}" : place is null ? "the region it starts from isn't placed" : null;
            if (problem is not null)
            {
                notes.Add($"visit \"{v.Name}\" left out: {problem}");
                continue;
            }
            // The arrival point under its number, which the region port gave to a copy of DS3's invasion point.
            uint arrivalEntity = (uint)ds3Id.MoveEntity(v.Arrival, erId), back = (uint)(erId.EntityBase + way.ReturnLocal);
            if (!msb.Regions.SpawnPoints.Any(r => r.EntityID == arrivalEntity))
            {
                foreach (var r in msb.Regions.GetEntries().Where(r => r.EntityID == arrivalEntity))
                    r.EntityID = 0;
                Point($"{v.Name} (arrival)", arrivalEntity, arrival!.Position, arrival.Rotation);
            }
            Point($"{v.Name} (return)", back, way.Position, way.Rotation);
            msb.Events.PseudoMultiplayers.Add(new MSBE.Event.PseudoMultiplayer
            {
                Name = Name(v.Name), EventID = nextEvent++, MapID = -1, UnkE0C = 255, UnkS0C = -1, RegionName = place!.Name,
                HostEntityID = (uint)ds3Id.MoveEntity(v.Host, erId), EventFlagID = SecondHostFlag(ds3Id, v), ActivateGoodsID = -1,
                UnkT0C = v.State, UnkT10 = (int)arrivalEntity, UnkT14 = v.Role == 1 ? Invader : v.Role, UnkT18 = -1, UnkT1C = Digits(erId),
            });
            done.Add($"{v.Name} (host {v.Host}, state {v.State}, done flag {way.DoneFlag})");
        }
        return ds3.Events.PseudoMultiplayers.Count == 0 ? ""
            : $"visits to other worlds: {done.Count} of {ds3.Events.PseudoMultiplayers.Count} placed" + (done.Count > 0 ? $": {string.Join(", ", done)}" : "");
    }

    /// <summary>Elden Ring's role of someone who invades (an entry's first byte; 0 is a helper in both games).</summary>
    private const int Invader = 3;

    /// <summary>
    /// The entry's flag. Elden Ring only asks it which of two hosts there is (on: the entity 10000 higher), and Raya
    /// Lucaria's is never on; this one no script knows.
    /// </summary>
    private static uint SecondHostFlag(MapId ds3Id, Visit v) => RunEvents.FlagBlock + 7400 + (uint)(MapStates.MapIndex(ds3Id) * 10 + v.Order);

    // ---- the script ----

    private const byte On = 1, Off = 0, FlagType = 0, EndPlain = 0;

    /// <summary>Seconds from the flag to the way back: the banner of the fight that ended comes up first.</summary>
    private const float Pause = 3f;

    public static uint EndEventId(MapId ds3Id) => RunEvents.FlagBlock + 3860 + (uint)MapStates.MapIndex(ds3Id);

    /// <summary>
    /// The map script's event that ends a visit, started once for each: in that world only, once the flag that says it is
    /// done comes on, the player goes home. Returns how many were started.
    /// </summary>
    public static int AddTo(EMEVD script, IReadOnlyList<Way> ways, MapId ds3Id, MapId erId, Func<long, long> moveFlag)
    {
        uint id = EndEventId(ds3Id);
        script.Events.RemoveAll(e => e.ID == id);
        if (ways.Count == 0)
            return 0;
        var end = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
        end.Instructions.Add(RunEvents.Make(1003, 208, EndPlain, Off, 0));               // END IF this visit's state isn't the map's
        end.Instructions.Add(RunEvents.Make(1003, 0, On, FlagType, 0u));                 // WAIT for the done flag
        end.Instructions.Add(RunEvents.Make(1001, 0, Pause));
        end.Instructions.Add(RunEvents.Make(2003, 77, 0u));                              // where the player stands again
        end.Instructions.Add(RunEvents.Make(2003, 74, On));                              // the end of the visit, with success
        end.Parameters.Add(new EMEVD.Parameter(0, 4, 0, 4));
        end.Parameters.Add(new EMEVD.Parameter(1, 4, 4, 4));
        end.Parameters.Add(new EMEVD.Parameter(3, 0, 8, 4));
        script.Events.Add(end);
        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            script.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && BitConverter.ToUInt32(i.ArgData, 4) == id);
        foreach (var (way, slot) in ways.Select((w, k) => (w, k)))
            constructor.Instructions.Add(RunEvents.Make(2000, 0, slot, id, way.Visit.State, (uint)moveFlag(way.DoneFlag), (uint)(erId.EntityBase + way.ReturnLocal)));
        return ways.Count;
    }

    /// <summary>The visits with an end of a DS3 map in the archives (<see cref="Ways"/>).</summary>
    public static List<Way> WaysOf(GameArchives ds3, MapId ds3Id)
    {
        if (MapStates.For(ds3Id) is null || !ds3.Contains(MapPorter.MsbPath(ds3Id)) || !ds3.Contains(MapEvents.ScriptPath(ds3Id)))
            return [];
        var script = EMEVD.Read(ds3.Read(MapEvents.ScriptPath(ds3Id)));
        return Calls(script, SignEvent).Concat(Calls(script, KillEvent)).Any() ? Ways(MSB3.Read(ds3.Read(MapPorter.MsbPath(ds3Id))), script, ds3Id) : [];
    }

    // ---- the table ----

    public const string ParamName = "Ceremony";

    /// <summary>A slot's rows: its own world on layer 0, as Elden Ring's maps with visits have it, and one per visit.</summary>
    public static int AddRows(PARAM param, MapId erId, IEnumerable<Visit> visits)
    {
        var basis = param[0] ?? throw new InvalidDataException($"{ParamName} has no row 0 to copy");
        int count = 0;
        foreach (var (state, bit) in visits.Select(v => (v.State, v.Bit)).Prepend((0, 0)))
        {
            int id = Digits(erId) + state;
            var row = param[id];
            if (row is null)
                param.Rows.Add(row = MapSoundPlace.Copy(param, basis, id, $"[DS3] {erId} {(state == 0 ? "own world" : $"visit {state}")}"));
            row["eventLayerId"].Value = bit;
            row["mapStudioLayerId"].Value = bit;
            count++;
        }
        param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return count;
    }

    /// <summary>The port-maps step: the rows of every slot whose DS3 map has visits.</summary>
    public static string Apply(PorterContext ctx, GameArchives ds3, IEnumerable<MapSlots.Slot> slots)
    {
        var lines = new List<string>();
        ParamStore? regulation = null;
        foreach (var slot in slots)
        {
            if (WaysOf(ds3, slot.Ds3) is not { Count: > 0 } ways)
                continue;
            regulation ??= ActionButtons.LoadRegulation(ctx);
            int rows = AddRows(regulation.Get(ParamName) ?? throw new InvalidDataException($"Elden Ring has no {ParamName}"), slot.Er, ways.Select(w => w.Visit));
            lines.Add($"{slot.Er} {ways.Count} visits ({rows} rows from {Digits(slot.Er)})");
        }
        regulation?.Save(ctx.ModPath("regulation.bin"));
        return lines.Count == 0 ? "visits to other worlds: none" : $"visits to other worlds: {string.Join(", ", lines)}";
    }
}
