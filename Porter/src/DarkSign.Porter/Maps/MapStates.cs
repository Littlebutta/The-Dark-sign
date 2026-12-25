using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's map states ("ceremonies") in Elden Ring. A DS3 map file holds every state of its map at once: each part and
/// region has a MapStudioLayer bit mask, and the map shows the parts whose mask has the bit of its current ceremony.
/// DS3's CeremonyParam says which bit (row AABB*10000 + ceremony, second s32 = the layer bit; read from Data0.bdt on
/// Devin's PC 2026-11-29): m40's ceremony 0 shows bit 0, 10 bit 1, 20 bit 2; High Wall, Lothric Castle, Archdragon
/// Peak, Road of Sacrifices, Grand Archives, Cathedral and Irithyll show bit 10 in ceremony 10. Scripts switch them:
/// DS3's common.emevd event 231 sets m40 to ceremony 10 whenever the player is outside m40, so Firelink's ceremony 0 is
/// only the first visit; event 230 moves six maps to 10 once the Lords are placed; Archdragon Peak's bell cutscene
/// moves it to 10 while the player is there.
/// <para>Up to 2026-11-29 the port kept only the parts on layer bit 0 (<see cref="MsbPort.BaseLayerMeans"/>): every
/// map stood in its first-visit state for ever, and parts only in later states never existed. m40's Untended Graves
/// (Champion Gundyr 4000830, the Black Knights 4000300-303 and 113 more parts, on every layer but bit 0) were missing.</para>
/// <para>Elden Ring has no ceremony switch (it only checks ceremonies, 3[35]), so here a map's ceremony is a set of
/// saved flags: one per ceremony (<see cref="StateFlag"/>, none on = ceremony 0). DS3's "Set Map Ceremony" lines set a
/// request flag (<see cref="RequestFlag"/>), which a common.emevd event per map turns into the state flags
/// (<see cref="AddManagers"/>); "IF Map Ceremony State" reads them (<see cref="EventPort"/>). Every part that some but
/// not all of the map's ceremonies show is placed with an entity ID (<see cref="Plan"/>; a new one where DS3 gave it
/// none), and the map's own script turns those parts off for the ceremony it loads in, and switches them when the
/// ceremony changes while the player is there (<see cref="AddTo"/>). Only ceremonies some DS3 script sets or checks
/// count; a map no script switches keeps its ceremony 0 parts as before.</para>
/// </summary>
public static class MapStates
{
    /// <summary>One DS3 map's ceremonies: ceremony -> layer bit (CeremonyParam), and the ones scripts use (0 always).</summary>
    public sealed record MapInfo(MapId Ds3, IReadOnlyDictionary<int, int> Layers, IReadOnlyList<int> Reachable)
    {
        public int LayerOf(int ceremony) => Layers.TryGetValue(ceremony, out var bit) ? bit : 0;

        /// <summary>The layer bits of the reachable ceremonies.</summary>
        public uint Mask => Reachable.Aggregate(0u, (m, c) => m | 1u << LayerOf(c));

        /// <summary>The ceremonies (reachable) whose layer the mask has.</summary>
        public List<int> ShownIn(uint layer) => Reachable.Where(c => (layer & 1u << LayerOf(c)) != 0).ToList();

        /// <summary>True when the reachable ceremonies show different parts.</summary>
        public bool Switches => Reachable.Select(LayerOf).Distinct().Count() > 1;
    }

    private static readonly object Lock = new();
    private static Dictionary<MapId, MapInfo> _maps = new();
    private static string? _loaded;

    /// <summary>Whether the map shows a part of this layer mask as a new game finds it (ceremony 0).</summary>
    public static bool ShownFirst(MapId ds3, uint layer) =>
        For(ds3) is not { Switches: true } info || (layer & 1u << info.LayerOf(0)) != 0;

    /// <summary>The DS3 map's ceremonies, or null when CeremonyParam wasn't read or names none for it.</summary>
    public static MapInfo? For(MapId ds3)
    {
        lock (Lock)
            return _maps.GetValueOrDefault(ds3);
    }

    /// <summary>Uses these maps' ceremonies (the self-tests; <see cref="Load"/> in a real run).</summary>
    public static void Use(IEnumerable<MapInfo> maps)
    {
        lock (Lock)
            _maps = maps.ToDictionary(m => m.Ds3);
    }

    /// <summary>Every map's ceremonies, switching or not.</summary>
    public static List<MapInfo> All()
    {
        lock (Lock)
            return [.. _maps.Values.OrderBy(m => m.Ds3.ToString())];
    }

    /// <summary><see cref="Load"/> once per run: the steps that need the states each ask.</summary>
    public static string EnsureLoaded(PorterContext ctx, GameArchives ds3)
    {
        lock (Lock)
            if (_loaded is { } done)
                return done;
        var summary = Load(ctx, ds3);
        lock (Lock)
            _loaded = summary;
        return summary;
    }

    /// <summary>
    /// The layer bits whose parts a map keeps: every bit when the map doesn't use bit 0 as "in the first state"
    /// (<see cref="MsbPort.BaseLayerMeans"/>), else the bits of the ceremonies its scripts use, else bit 0.
    /// </summary>
    public static uint OwnLayers(MSB3 ds3, MapId ds3Id) =>
        !MsbPort.BaseLayerMeans(ds3) ? AllLayers : For(ds3Id) is { Switches: true } info ? info.Mask : 1u;

    /// <summary><see cref="OwnLayers"/> and the bits of the worlds the player can visit in this map (<see cref="Visits"/>).</summary>
    public static uint Layers(MSB3 ds3, MapId ds3Id) => OwnLayers(ds3, ds3Id) | Visits.Mask(Visits.Of(ds3, ds3Id));

    /// <summary>Whether a part with this mask stands in none of the states the port shows.</summary>
    public static bool LeftOut(uint layer, uint layers) => layers != AllLayers && (layer & layers) == 0;

    /// <summary>A map that doesn't use its layers for states: every part is kept, whatever its mask.</summary>
    public const uint AllLayers = 0xFFFFFFFF;

    // ---- flags and event IDs (JortPob's saved ranges of the run block: 7000-9999 saved, 3000-3999 events) ----

    public const int PerMap = 20;
    public static int MapIndex(MapId ds3) => MapSlots.Ds3Maps.Select((m, i) => (m, i)).FirstOrDefault(x => x.m.Id == ds3.ToString(), (default, -1)).Item2;

    /// <summary>The ceremony's place among the map's CeremonyParam rows (0 for ceremony 0), or -1.</summary>
    public static int Index(MapInfo info, int ceremony)
    {
        if (ceremony == 0)
            return 0;
        int at = info.Layers.Keys.Where(c => c != 0).Order().ToList().IndexOf(ceremony);
        return at < 0 ? -1 : at + 1;
    }

    /// <summary>Saved: on while the map is in this ceremony (none on: ceremony 0).</summary>
    public static uint StateFlag(MapInfo info, int ceremony) => RunEvents.FlagBlock + 7000 + (uint)(MapIndex(info.Ds3) * PerMap + Index(info, ceremony));
    public static (uint First, uint Last) StateFlags(MapInfo info) =>
        (RunEvents.FlagBlock + 7000 + (uint)(MapIndex(info.Ds3) * PerMap + 1), RunEvents.FlagBlock + 7000 + (uint)(MapIndex(info.Ds3) * PerMap + PerMap - 1));

    /// <summary>Saved: a script asked for this ceremony; the map's manager event applies it.</summary>
    public static uint RequestFlag(MapInfo info, int ceremony) => RunEvents.FlagBlock + 8000 + (uint)(MapIndex(info.Ds3) * PerMap + Index(info, ceremony));
    public static (uint First, uint Last) RequestFlags(MapInfo info) =>
        (RunEvents.FlagBlock + 8000 + (uint)(MapIndex(info.Ds3) * PerMap), RunEvents.FlagBlock + 8000 + (uint)(MapIndex(info.Ds3) * PerMap + PerMap - 1));

    public static uint ManagerEventId(MapInfo info) => RunEvents.FlagBlock + 3820 + (uint)MapIndex(info.Ds3);
    public static uint LoadEventId(MapInfo info) => RunEvents.FlagBlock + 3800 + (uint)MapIndex(info.Ds3);
    public static uint WatchEventId(MapInfo info, int reachableIndex) => RunEvents.FlagBlock + 3600 + (uint)(MapIndex(info.Ds3) * 10 + reachableIndex);
    public static uint SettleEventId(MapInfo info) => RunEvents.FlagBlock + 3840 + (uint)MapIndex(info.Ds3);
    public static bool IsOurs(long id) => id >= RunEvents.FlagBlock + 3600 && id < RunEvents.FlagBlock + 3860;

    /// <summary>Whether a map's ceremonies fit the flag and event numbers (16 maps, 19 ceremonies, 10 used).</summary>
    public static bool Fits(MapInfo info) => MapIndex(info.Ds3) is >= 0 and < 16 && info.Layers.Count(l => l.Key != 0) < PerMap && info.Reachable.Count <= 10;

    // ---- reading DS3 ----

    /// <summary>CeremonyParam rows: row ID -> its nine s32 words (no Paramdex def exists; the layout was read by hand).</summary>
    public static Dictionary<int, int[]> ReadCeremonyParam(byte[] paramFile)
    {
        var param = PARAM.Read(paramFile);
        var def = new PARAMDEF { ParamType = param.ParamType, DataVersion = param.ParamdefDataVersion, BigEndian = param.BigEndian, Unicode = true, FormatVersion = 202 };
        int words = param.DetectedSize > 0 ? (int)(param.DetectedSize / 4) : 9;
        for (int i = 0; i < words; i++)
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.s32, $"word{i}"));
        param.ApplyParamdef(def);
        return param.Rows.ToDictionary(r => r.ID, r => r.Cells.Select(c => System.Convert.ToInt32(c.Value)).ToArray());
    }

    /// <summary>Each DS3 map's ceremony -> layer bit, from the CeremonyParam rows (AABB*10000 + ceremony).</summary>
    public static Dictionary<MapId, Dictionary<int, int>> LayersByMap(IReadOnlyDictionary<int, int[]> rows)
    {
        var result = new Dictionary<MapId, Dictionary<int, int>>();
        foreach (var (id, words) in rows)
        {
            int map = id / 10_000, ceremony = id % 10_000;
            if (map < 1000 || words.Length < 2 || words[1] is < 0 or > 31)
                continue;
            var mapId = new MapId(map / 100, map % 100, 0, 0);
            if (!result.TryGetValue(mapId, out var layers))
                result[mapId] = layers = new Dictionary<int, int>();
            layers[ceremony] = words[1];
        }
        return result;
    }

    /// <summary>
    /// The ceremonies DS3's scripts set or check, by map: Set Map Ceremony (2003[59]), Set Current Map Ceremony
    /// (2003[57], the script's own map), the cutscenes that change one (2002[09] with its map, 2002[10] the script's
    /// map) and IF Map Ceremony State (3[28]). Values passed in as event parameters are not known and not counted.
    /// </summary>
    public static Dictionary<MapId, SortedSet<int>> Used(Emedf ds3Defs, IEnumerable<(EMEVD Script, MapId? Own)> scripts)
    {
        var used = new Dictionary<MapId, SortedSet<int>>();
        foreach (var (script, own) in scripts)
            foreach (var e in script.Events)
                for (int i = 0; i < e.Instructions.Count; i++)
                {
                    var ins = e.Instructions[i];
                    if (!IsCeremonyLine(ins.Bank, ins.ID) || ds3Defs.Get(ins.Bank, ins.ID) is not { } def)
                        continue;
                    var passed = e.Parameters.Where(p => p.InstructionIndex == i).Select(p => p.TargetStartByte).ToHashSet();
                    if (Ceremony(def, ins, passed, own) is { } at)
                    {
                        if (!used.TryGetValue(at.Map, out var set))
                            used[at.Map] = set = [];
                        set.Add(at.Ceremony);
                    }
                }
        return used;
    }

    public static bool IsCeremonyLine(int bank, int id) => (bank, id) is (2003, 59) or (2003, 57) or (2002, 9) or (2002, 10) or (3, 28);

    /// <summary>The map and ceremony a DS3 ceremony line names, or null when one of them is passed in or unknown.</summary>
    public static (MapId Map, int Ceremony)? Ceremony(Emedf.Instr def, EMEVD.Instruction ins, IReadOnlySet<long> passed, MapId? own)
    {
        Emedf.Arg? Named(string name) => def.Args.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (Named("Ceremony ID") is not { } cer || passed.Contains(cer.Offset) || cer.Offset + cer.Size > ins.ArgData.Length)
            return null;
        int ceremony = (int)Emedf.Read(ins.ArgData, cer);
        MapId? map = own;
        if (Named("Area ID") is { } area && Named("Block ID") is { } block)
        {
            if (passed.Contains(area.Offset) || passed.Contains(block.Offset))
                return null;
            map = new MapId((int)Emedf.Read(ins.ArgData, area), (int)Emedf.Read(ins.ArgData, block), 0, 0);
        }
        return map is { } m ? (m, ceremony) : null;
    }

    /// <summary>
    /// port-maps step: reads CeremonyParam and every DS3 script, and from then on <see cref="For"/> answers. A failure
    /// leaves every map in its first state (layer bit 0), as builds before 2026-11-29 had it.
    /// </summary>
    public static string Load(PorterContext ctx, GameArchives ds3)
    {
        try
        {
            var store = ctx.LoadParams(PorterGame.DarkSouls3);
            var file = store.RawFile("CeremonyParam") ?? store.RawFile("Ceremony") ?? throw new InvalidDataException("DS3's regulation has no CeremonyParam");
            var layers = LayersByMap(ReadCeremonyParam(file));
            var defs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common")));
            var scripts = new List<(EMEVD, MapId?)>();
            foreach (var (id, _) in MapSlots.Ds3Maps)
            {
                var map = MapId.Parse(id);
                if (ds3.Contains(MapEvents.ScriptPath(map)))
                    scripts.Add((EMEVD.Read(ds3.Read(MapEvents.ScriptPath(map))), map));
            }
            foreach (var path in new[] { Ds3Setup.Ds3Common, MapEvents.CommonFunc })
                if (ds3.Contains(path))
                    scripts.Add((EMEVD.Read(ds3.Read(path)), null));
            var maps = Build(layers, Used(defs, scripts));
            Use(maps);
            return Summary(maps);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Use([]);
            return $"map states: not read ({ex.Message}); every map keeps only its first state (layer bit 0)";
        }
    }

    /// <summary>The maps' ceremonies: only ceremonies with a CeremonyParam row and used by a script, plus 0.</summary>
    public static List<MapInfo> Build(IReadOnlyDictionary<MapId, Dictionary<int, int>> layers, IReadOnlyDictionary<MapId, SortedSet<int>> used) =>
        layers.Select(l => new MapInfo(l.Key, l.Value,
                [0, .. used.GetValueOrDefault(l.Key, []).Where(c => c != 0 && l.Value.ContainsKey(c))]))
            .Where(Fits).OrderBy(m => m.Ds3.ToString()).ToList();

    public static string Summary(IEnumerable<MapInfo> maps)
    {
        var switching = maps.Where(m => m.Switches).ToList();
        return switching.Count == 0 ? "map states: no DS3 script switches a map's state"
            : "map states: " + string.Join("; ", switching.Select(m => $"{m.Ds3} ceremonies {string.Join("/", m.Reachable.Select(c => $"{c} (bit {m.LayerOf(c)})"))}"));
    }

    // ---- the parts each state shows ----

    public enum Kind { MapPiece, Collision, Enemy, Asset, Sfx }

    /// <summary>A part some but not all of the map's ceremonies show: its ER entity ID and DS3 mask.</summary>
    public sealed record Toggle(Kind Kind, string Ds3Name, uint Entity, uint Layer);

    /// <summary>First map-local number tried for parts that need an entity ID DS3 didn't give them.</summary>
    public const int FirstNewLocal = 9000;

    /// <summary>Where the new numbers stop: 9600+ are script pose copies (ScriptPoses), map sound zones, respawn and bonfire events and arena points.</summary>
    public const int LastNewLocal = 9600;

    /// <summary>
    /// The parts and effect regions of <paramref name="ds3"/> that switch with its ceremony, each with the Elden Ring
    /// entity ID it is placed with: DS3's own moved to the slot, or a map-local number nothing in the DS3 map uses
    /// (from <see cref="FirstNewLocal"/>, in file order, so every step that asks gets the same numbers).
    /// </summary>
    public static List<Toggle> Plan(MSB3 ds3, MapId ds3Id, MapId erId)
    {
        if (For(ds3Id) is not { Switches: true } info || !MsbPort.BaseLayerMeans(ds3))
            return [];
        var used = new HashSet<int>();
        void Use(int id)
        {
            if (ds3Id.OwnsDs3Id(id))
                used.Add(id - ds3Id.Ds3EntityBase);
        }
        foreach (var p in ds3.Parts.GetEntries())
        {
            Use(p.EntityID);
            foreach (var g in p.EntityGroups ?? [])
                Use(g);
        }
        foreach (var r in ds3.Regions.GetEntries())
            Use(r.EntityID);
        int next = FirstNewLocal;
        uint Entity(int ds3Entity)
        {
            if (ds3Entity > 0)
                return (uint)(ds3Id.OwnsDs3Id(ds3Entity) ? ds3Id.MoveEntity(ds3Entity, erId) : ds3Entity);
            while (used.Contains(next))
                next++;
            used.Add(next);
            return (uint)(erId.EntityBase + next++);
        }
        bool Switches(uint layer) => info.ShownIn(layer) is { Count: > 0 } shown && shown.Count < info.Reachable.Count;
        var result = new List<Toggle>();
        void Add(Kind kind, string name, int entity, uint layer)
        {
            if (Switches(layer) && next < LastNewLocal)
                result.Add(new Toggle(kind, name, Entity(entity), layer));
        }
        foreach (var p in ds3.Parts.MapPieces.Where(p => !p.DrawOnlyReflectCam && !p.IsShadowOnly))
            Add(Kind.MapPiece, p.Name, p.EntityID, p.MapStudioLayer);
        foreach (var p in ds3.Parts.Collisions)
            Add(Kind.Collision, p.Name, p.EntityID, p.MapStudioLayer);
        foreach (var p in ds3.Parts.Enemies)
            Add(Kind.Enemy, p.Name, p.EntityID, p.MapStudioLayer);
        foreach (var p in ds3.Parts.Objects)
            Add(Kind.Asset, p.Name, p.EntityID, p.MapStudioLayer);
        foreach (var r in MapSfx.Sources(ds3))
            Add(Kind.Sfx, r.Name, r.EntityID, r.MapStudioLayer);
        return result;
    }

    /// <summary>The entity ID a ported part takes: <paramref name="current"/> when it has one, else the plan's.</summary>
    public static uint EntityFor(IReadOnlyList<Toggle> plan, Kind kind, string ds3Name, uint current) =>
        current != 0 ? current : plan.FirstOrDefault(t => t.Kind == kind && t.Ds3Name == ds3Name)?.Entity ?? 0;

    // ---- events ----

    private const byte On = 1, Off = 0, FlagType = 0, EndPlain = 0, EndRestart = 1, Greater = 2;

    /// <summary>The most lines one skip passes over.</summary>
    private const int MaxSkip = 200;

    /// <summary>
    /// Seconds into the map after which hidden objects and map pieces are turned off once more. The eclipse's sky was
    /// seen in the normal state (<see cref="MapSkyDraw"/>) though the load event turns it off, with the right entity and
    /// flags. Read in eldenring.exe (2026-12-24): 2005[03] finds only objects of a map block that is already active,
    /// says nothing when it finds none, and reaches the drawn model through a queue later. Which of the two loses it is
    /// not known; asking again once the map stands covers both.
    /// </summary>
    private const float SettleTime = 3f;
    private static EMEVD.Instruction Make(int bank, int id, params object[] args) => RunEvents.Make(bank, id, args);
    private static EMEVD.Instruction SetFlag(uint flag, byte state) => Make(2003, 66, FlagType, flag, state);
    private static EMEVD.Instruction BatchSet(uint first, uint last, byte state) => Make(2003, 22, first, last, state);
    private static EMEVD.Instruction End(byte type) => Make(1000, 4, type);

    /// <summary>One line that turns a part on or off by its kind.</summary>
    public static EMEVD.Instruction Switch(Toggle t, bool on) => t.Kind switch
    {
        Kind.Enemy => Make(2004, 5, t.Entity, on ? On : Off),
        Kind.Asset => Make(2005, 3, t.Entity, on ? On : Off),
        Kind.MapPiece => Make(2012, 1, t.Entity, on ? On : Off),
        Kind.Collision => Make(2003, 6, t.Entity, on ? On : Off),
        _ => on ? Make(2006, 2, t.Entity) : Make(2006, 1, t.Entity, Off),
    };

    /// <summary>A condition into the main group: the map is (not) in this ceremony.</summary>
    private static EMEVD.Instruction WaitCeremony(MapInfo info, int ceremony, bool inIt)
    {
        var (first, last) = StateFlags(info);
        if (ceremony != 0)
            return Make(3, 0, (sbyte)0, inIt ? On : Off, FlagType, StateFlag(info, ceremony));
        return inIt ? RunEvents.IfAllFlagsOff(0, first, last)                              // every state flag off
                    : Make(3, 10, (sbyte)0, FlagType, first, last, (sbyte)Greater, 0);   // any of them on
    }

    /// <summary>
    /// The map script's state events: one that turns off, as the map loads, the parts its ceremony doesn't show; and
    /// one per ceremony that, when the map comes into that ceremony while it is loaded (Archdragon Peak's bell),
    /// turns on what that ceremony shows and off what it doesn't. A third turns the hidden objects and map pieces off
    /// again some seconds into the map (<see cref="SettleTime"/>). Started from the script's event 0. Returns how many
    /// events were added.
    /// </summary>
    public static int AddTo(EMEVD script, MapInfo info, IReadOnlyList<Toggle> plan)
    {
        script.Events.RemoveAll(e => IsOurs(e.ID));
        foreach (var e in script.Events.Where(e => e.ID == 0))
            e.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsOurs(BitConverter.ToUInt32(i.ArgData, 4)));
        if (!info.Switches || plan.Count == 0 || !Fits(info))
            return 0;
        List<Toggle> Hidden(int c) => plan.Where(t => (t.Layer & 1u << info.LayerOf(c)) == 0).ToList();

        // Every other ceremony first, each ending the event; ceremony 0 (no state flag on) last. A skip counts its lines
        // in a byte, so long lists are cut.
        void AddByCeremony(EMEVD.Event e, Func<Toggle, IEnumerable<EMEVD.Instruction>> off)
        {
            foreach (var c in info.Reachable.Where(c => c != 0))
                foreach (var lines in Hidden(c).SelectMany(off).Append(End(EndPlain)).Chunk(MaxSkip))
                {
                    e.Instructions.Add(Make(1003, 1, (byte)lines.Length, Off, FlagType, StateFlag(info, c)));
                    e.Instructions.AddRange(lines);
                }
            e.Instructions.AddRange(Hidden(0).SelectMany(off));
        }
        var load = new EMEVD.Event(LoadEventId(info), EMEVD.Event.RestBehaviorType.Default);
        AddByCeremony(load, t => [Switch(t, false)]);
        var events = new List<EMEVD.Event> { load };

        // On and off in one go: off alone does nothing for a part that counts as off already.
        if (plan.Any(t => t.Kind is Kind.Asset or Kind.MapPiece))
        {
            var settle = new EMEVD.Event(SettleEventId(info), EMEVD.Event.RestBehaviorType.Default);
            settle.Instructions.Add(Make(1001, 0, SettleTime));
            AddByCeremony(settle, t => t.Kind is Kind.Asset or Kind.MapPiece ? [Switch(t, true), Switch(t, false)] : []);
            events.Add(settle);
        }

        for (int k = 0; k < info.Reachable.Count; k++)
        {
            int c = info.Reachable[k];
            var watch = new EMEVD.Event(WatchEventId(info, k), EMEVD.Event.RestBehaviorType.Default);
            watch.Instructions.Add(WaitCeremony(info, c, inIt: false));
            watch.Instructions.Add(WaitCeremony(info, c, inIt: true));
            var hide = Hidden(c).ToHashSet();
            watch.Instructions.AddRange(plan.Where(t => !hide.Contains(t)).Select(t => Switch(t, true)));
            watch.Instructions.AddRange(hide.Select(t => Switch(t, false)));
            watch.Instructions.Add(End(EndRestart));
            events.Add(watch);
        }
        script.Events.AddRange(events);
        var constructor = script.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            script.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        foreach (var e in events)
            constructor.Instructions.Add(Make(2000, 0, 0, (uint)e.ID, 0u));
        return events.Count;
    }

    /// <summary>
    /// common.emevd: one event per switching map that waits for any of its request flags, makes that ceremony the
    /// map's (its state flag alone on, or none for ceremony 0) and clears the requests. Returns the report line.
    /// </summary>
    public static string AddManagers(EMEVD common, IEnumerable<MapInfo> maps)
    {
        common.Events.RemoveAll(e => IsOurs(e.ID));
        foreach (var c in common.Events.Where(e => e.ID == 0))
            c.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsOurs(BitConverter.ToUInt32(i.ArgData, 4)));
        var added = new List<string>();
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        foreach (var info in maps.Where(m => m.Switches && Fits(m)))
        {
            var (sFirst, sLast) = StateFlags(info);
            var (rFirst, rLast) = RequestFlags(info);
            var e = new EMEVD.Event(ManagerEventId(info), EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.Add(Make(3, 10, (sbyte)0, FlagType, rFirst, rLast, (sbyte)Greater, 0));
            foreach (var c in info.Reachable)
            {
                var block = new List<EMEVD.Instruction> { BatchSet(sFirst, sLast, Off) };
                if (c != 0)
                    block.Add(SetFlag(StateFlag(info, c), On));
                block.Add(BatchSet(rFirst, rLast, Off));
                block.Add(End(EndRestart));
                e.Instructions.Add(Make(1003, 1, (byte)block.Count, Off, FlagType, RequestFlag(info, c)));
                e.Instructions.AddRange(block);
            }
            e.Instructions.Add(BatchSet(rFirst, rLast, Off));
            e.Instructions.Add(End(EndRestart));
            common.Events.Add(e);
            if (constructor is null)
                common.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
            constructor.Instructions.Add(Make(2000, 0, 0, (uint)e.ID, 0u));
            added.Add($"{info.Ds3} event {e.ID} (requests {rFirst}-{rLast}, states {sFirst}-{sLast})");
        }
        return added.Count == 0 ? "map states: no map switches state" : $"map states: {added.Count} state events in common.emevd: {string.Join("; ", added)}";
    }

    // ---- entering a map ----

    /// <summary>
    /// The lines a warp into <paramref name="ds3"/> runs first so the map loads in <paramref name="ceremony"/>: every
    /// state flag off, that ceremony's on (none for ceremony 0), no request left over. Empty when the ceremony is -1
    /// ("keep the state", most of DS3's bonfires) or the map doesn't switch.
    /// <para>DS3 sets a map's state on the way in: its bonfire warps carry one (BonfireWarpParam CeremonyId: Firelink
    /// Shrine 0, the Untended Graves 10), and common event 231 puts m40 in ceremony 10 (the Untended Graves) whenever the
    /// player loads outside it, so every way back to Firelink resets it. Up to 1.0.824 no warp did: after the first trip
    /// out of m40 the map stayed in the Untended Graves state, whose load event turns off every part of Firelink's
    /// state, so the Fire Keeper and every Firelink person stood there loaded but switched off (invisible), and the
    /// Untended Graves' enemies stood in Firelink.</para>
    /// </summary>
    public static List<EMEVD.Instruction> Enter(MapId ds3, int ceremony)
    {
        if (ceremony < 0 || For(ds3) is not { Switches: true } info || !Fits(info) || !info.Reachable.Contains(ceremony))
            return [];
        var (sFirst, sLast) = StateFlags(info);
        var (rFirst, rLast) = RequestFlags(info);
        var lines = new List<EMEVD.Instruction> { BatchSet(sFirst, sLast, Off) };
        if (ceremony != 0)
            lines.Add(SetFlag(StateFlag(info, ceremony), On));
        lines.Add(BatchSet(rFirst, rLast, Off));
        return lines;
    }

    /// <summary>
    /// The state a warp to the map's start point (F1 map warp, run start) enters it in: that of the map's first
    /// bonfire row that names one (DS3's row order: m40's first is Firelink Shrine, 0), else -1 (keep).
    /// </summary>
    public static int StartCeremony(IEnumerable<Bonfires.Ds3Row> rows, MapId ds3) =>
        rows.Where(r => r.Ceremony >= 0 && r.Entity > 0 && ds3.OwnsDs3Id(r.Entity)).OrderBy(r => r.Id).Select(r => r.Ceremony).DefaultIfEmpty(-1).First();

    /// <summary>
    /// The state a boss warp enters the map in: the first reachable ceremony that shows the boss's part, when some
    /// don't (m40: Iudex Gundyr 0, Champion Gundyr 10); -1 when every state shows it or the map doesn't switch.
    /// </summary>
    public static int BossCeremony(MSB3 ds3Msb, MapId ds3, IEnumerable<int> bossEntities)
    {
        if (For(ds3) is not { Switches: true } info)
            return -1;
        var ids = bossEntities.ToHashSet();
        var part = ds3Msb.Parts.Enemies.FirstOrDefault(e => ids.Contains(e.EntityID));
        if (part is null)
            return -1;
        var shown = info.ShownIn(part.MapStudioLayer);
        return shown.Count > 0 && shown.Count < info.Reachable.Count ? shown[0] : -1;
    }

    // ---- converting DS3's ceremony lines (EventPort) ----

    /// <summary>
    /// A DS3 ceremony line in Elden Ring's form, one line for one: Set Map Ceremony / Set Current Map Ceremony set the
    /// map's request flag for that ceremony; IF Map Ceremony State reads its state flags (ceremony 0: all off).
    /// Null when the map has no slot, no switching states, or the ceremony is passed in or unknown. Cutscene lines
    /// that also change a ceremony are not handled here (their cutscene is converted; the change is left out).
    /// </summary>
    public static EMEVD.Instruction? Convert(Emedf.Instr def, EMEVD.Instruction ins, IReadOnlySet<long> passed, MapId? own, Func<MapId, bool> hasSlot)
    {
        if ((def.Bank, def.Id) is not ((2003, 59) or (2003, 57) or (3, 28)) || Ceremony(def, ins, passed, own) is not var (map, ceremony))
            return null;
        if (!hasSlot(map) || For(map) is not { Switches: true } info || !Fits(info) || !info.Reachable.Contains(ceremony))
            return null;
        if (def.Bank == 2003)
            return SetFlag(RequestFlag(info, ceremony), On);
        // 3[28]: group (s8), desired state (u8), area, block, ceremony.
        var group = (sbyte)ins.ArgData[0];
        bool desired = ins.ArgData[1] != 0;
        var (first, last) = StateFlags(info);
        if (ceremony != 0)
            return Make(3, 0, group, desired ? On : Off, FlagType, StateFlag(info, ceremony));
        return desired ? RunEvents.IfAllFlagsOff(group, first, last)
                       : Make(3, 10, group, FlagType, first, last, (sbyte)Greater, 0);
    }
}
