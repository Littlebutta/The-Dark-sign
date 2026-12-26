using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Ports the event scripts of every ported map: each DS3 map script (/event/mAA_BB_00_00.emevd) is converted with
/// <see cref="EventPort"/> and written as its slot's script, in the format of the slot's own Elden Ring script (and
/// with its link to common_func, which InitializeCommonEvent needs). The DS3 common events those scripts start
/// (DS3's common_func.emevd: bonfires, item pickups, NPC summons, boss fog...) are converted too, along with every
/// common event they start in turn, and added to Elden Ring's common_func.emevd under new event IDs
/// (<see cref="FlagMap"/>). The flag and event numbers given out are saved in darksign_flags.tsv (reused by --only runs).
/// </summary>
public static class MapEvents
{
    public const string CommonFunc = "/event/common_func.emevd.dcx";
    public const string FlagFile = "darksign_flags.tsv";
    public static string ScriptPath(MapId id) => $"/event/{id}.emevd.dcx";

    public sealed record Result(Dictionary<MapId, EMEVD> Scripts, EMEVD CommonFunc, string Summary);

    /// <param name="slots">The ported slots. A probe slot gets its own copy of its DS3 map's script.</param>
    /// <param name="ds3Scripts">Each DS3 map's script, by DS3 map ID.</param>
    /// <param name="ds3Common">DS3's common_func.emevd, or null.</param>
    /// <param name="erTemplate">The Elden Ring script a slot's script takes its format and links from.</param>
    /// <param name="erCommon">Elden Ring's common_func.emevd; ported DS3 common events from an earlier run are replaced.</param>
    public static Result Convert(Emedf ds3Defs, Emedf erDefs, FlagMap flags, IReadOnlyList<MapSlots.Slot> slots,
        IReadOnlyDictionary<MapId, EMEVD> ds3Scripts, EMEVD? ds3Common, Func<MapSlots.Slot, EMEVD> erTemplate, EMEVD erCommon,
        ActionButtons? buttons = null, Func<long, long?>? spEffects = null, Func<long, long?>? cutscenes = null, MapMusic.Plan? music = null,
        MapText.Used? texts = null, EMEVD? ds3Events = null, IReadOnlySet<long>? playerPoses = null,
        Func<MapSlots.Slot, IReadOnlyList<MapStates.Toggle>>? stateParts = null,
        Func<MapId, ScriptPoses.Plan>? scriptPoses = null, IReadOnlySet<long>? heldAnims = null,
        Func<MapId, LeftOutPeople>? leftOut = null, Func<long, IReadOnlySet<long>?>? heldPeople = null,
        Func<MapId, IReadOnlyList<Visits.Way>>? ways = null, Func<long, bool>? isPerson = null)
    {
        var ports = new List<EventPort>();
        var main = slots.Where(s => !s.Probe).Select(s => (s.Ds3, s.Er)).ToList();
        var summary = new List<string>();
        var scripts = new Dictionary<MapId, EMEVD>();
        EventPort? commonPort = null;

        EventPort NewPort(IReadOnlyList<(MapId, MapId)> maps)
        {
            var port = new EventPort(ds3Defs, erDefs, maps, flags) { Buttons = buttons, SpEffects = spEffects, Cutscenes = cutscenes, Music = music, Texts = texts, PlayerPoses = playerPoses, HeldPlayerAnims = heldAnims, HeldPersonAnims = heldPeople, IsPerson = isPerson };
            ports.Add(port);
            if (ds3Common is not null)
                port.Learn(ds3Common, common: true);
            foreach (var script in ds3Scripts.Values)
                port.Learn(script);
            // DS3's common.emevd (its new-game events are ported later, Ds3Setup): only its flag ranges, so they are
            // placed with the rest before any flag gets a number.
            if (ds3Events is not null)
                port.LearnRanges(ds3Events);
            port.PlaceRanges();
            // A DS3 button row's "invalid" flag (a fog wall's: the boss's defeated flag) moves like the scripts' flags.
            if (buttons is not null)
                buttons.FlagMover ??= v => port.Move(v, EventPort.Kind.Flag);
            return port;
        }

        foreach (var slot in slots)
        {
            if (!ds3Scripts.TryGetValue(slot.Ds3, out var ds3Script))
            {
                summary.Add($"{slot.Er}: DS3 has no script for {slot.Ds3}; left empty");
                continue;
            }
            // This slot's DS3 map moves to this slot (a probe slot's copy included); the others to their own.
            var maps = new List<(MapId, MapId)> { (slot.Ds3, slot.Er) };
            maps.AddRange(main.Where(m => m.Ds3 != slot.Ds3));
            var port = NewPort(maps);
            if (!slot.Probe)
                commonPort ??= port;
            var template = erTemplate(slot);
            port.MusicMap = slot.Ds3;
            port.ScriptMap = slot.Ds3;
            port.ScriptSlot = slot.Er;
            var poses = scriptPoses?.Invoke(slot.Ds3) ?? ScriptPoses.Plan.Empty;
            // The characters left out on a map state no script picks: their region checks and talk flags (LeftOutPeople).
            var left = slot.Probe ? LeftOutPeople.None : leftOut?.Invoke(slot.Ds3) ?? LeftOutPeople.None;
            port.AbsentInArea = left.People.Count == 0 ? null : left.InArea;
            port.PoseSwap = poses.Sites.Count == 0 ? null
                : (target, anim) => poses.Sites.TryGetValue((target, anim), out var site) ? slot.Er.EntityBase + site.EventLocal : null;
            // An event's ID is its run-once flag too, so it moves like that flag (MapFlags.MoveEvent): into the slot where
            // the game keeps the block, otherwise to a saved number. The lines that start it move it the same way.
            var script = port.Convert(ds3Script, template.Format, port.MapEventId);
            script.Compression = template.Compression;
            script.LinkedFileOffsets = [.. template.LinkedFileOffsets];
            script.StringData = (byte[])template.StringData.Clone();
            foreach (var id in new long[] { 0, 50 })
                if (script.Events.All(e => e.ID != id))
                    script.Events.Insert(id == 0 ? 0 : Math.Min(1, script.Events.Count), new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default));
            // The posed copies scripts swap in (ScriptPoses): off from the start, and an event per pose asked.
            port.PoseSwap = null;
            int poseEvents = 0;
            if (poses.Sites.Count > 0)
            {
                var (swapEvents, constructorLines) = ScriptPoses.Build(poses, slot.Ds3, slot.Er);
                script.Events.First(e => e.ID == 0).Instructions.InsertRange(0, constructorLines);
                foreach (var p in script.Events.First(e => e.ID == 0).Parameters)
                    p.InstructionIndex += constructorLines.Count;
                script.Events.AddRange(swapEvents);
                poseEvents = swapEvents.Count;
            }
            // The flags only a left-out helper's talk script turned on: on at load, as the helper set them in DS3.
            var talkLines = left.LoadLines(f => port.Move(f, EventPort.Kind.Flag)).ToList();
            script.Events.First(e => e.ID == 0).Instructions.AddRange(talkLines);
            // DS3's music: the events that start and stop each of the map's tracks (MapMusic).
            int musicEvents = slot.Probe || music is null ? 0 : music.AddTo(script, slot.Er);
            // A sky that is an object, and its see-through layers' own asset: switched together (MapSkyLayers).
            int skyLines = slot.Probe ? 0 : MapSkyLayers.SwitchTogether(script, slot.Er);
            // DS3's map states: turn off what the ceremony the map loads in doesn't show, switch on a change (MapStates).
            int stateEvents = slot.Probe || stateParts is null || MapStates.For(slot.Ds3) is not { } states ? 0 : MapStates.AddTo(script, states, MapSkyLayers.With(slot.Er, stateParts(slot)));
            // The worlds of other characters the player can step into: the way back (Visits).
            int visits = slot.Probe || ways is null ? 0 : Visits.AddTo(script, ways(slot.Ds3), slot.Ds3, slot.Er, f => port.Move(f, EventPort.Kind.Flag));
            // DS3's room backdrops: shown only while the player stands in their room, the sky around it hidden there (MapRoomBackdrops).
            int roomEvents = slot.Probe ? 0 : MapRoomBackdrops.AddTo(script, slot.Er);
            // DS3's crow's nest trades, which its program made and its script only lists (CrowTrades).
            var numbers = port.Ids ?? Ds3Ids.Current;
            var crow = slot.Probe || numbers is null ? null : CrowTrades.AddTo(script, CrowTrades.Read(ds3Script), port.Move, numbers.Item, numbers.ItemLot);
            scripts[slot.Er] = script;
            summary.Add($"{slot.Er} (from {slot.Ds3}): {port.Stats}" + (musicEvents > 0 ? $", {musicEvents} music events" : "")
                        + (stateEvents > 0 ? $", {stateEvents} map state events ({stateParts!(slot).Count} parts switch with the ceremony)" : "")
                        + (visits > 0 ? $", {visits} visits to other worlds end by themselves" : "")
                        + (roomEvents > 0 ? $", {roomEvents} room backdrop events" : "")
                        + (crow is not null ? $", {crow}" : "")
                        + (skyLines > 0 ? $", {skyLines} lines switch a sky with its see-through layers" : "")
                        + (left.People.Count > 0 ? $", left-out people {string.Join(" ", left.People.Select(p => $"{p.Key} {p.Value}"))}: {port.AbsentAreaChecks} region checks answered from DS3's map, {talkLines.Count} talk flags on at load ({string.Join(" ", left.TalkFlags)})" : "")
                        + (poseEvents > 0 ? $", {port.PoseSwaps} lines swap posed objects through {poseEvents} pose events ({poses.Copies.Count} copies)" : ""));
        }

        // The DS3 common events the maps start, and the ones those start.
        var common = new EMEVD(erCommon.Format) { Compression = erCommon.Compression };
        erCommon.Events.RemoveAll(e => FlagMap.IsEventSlot(e.ID));
        if (ds3Common is not null && commonPort is not null)
        {
            var byId = ds3Common.Events.GroupBy(e => e.ID).ToDictionary(g => g.Key, g => g.First());
            var needed = new HashSet<long>();
            var queue = new Queue<long>(ds3Scripts.Where(s => slots.Any(sl => sl.Ds3 == s.Key)).SelectMany(s => CommonCalls(s.Value)));
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                if (!byId.TryGetValue(id, out var e) || !needed.Add(id))
                    continue;
                foreach (var next in CommonCalls(e))
                    queue.Enqueue(next);
            }
            var source = new EMEVD(ds3Common.Format);
            source.Events.AddRange(ds3Common.Events.Where(e => needed.Contains(e.ID)));
            var before = commonPort.Stats.ToString();
            commonPort.MusicMap = null;
            commonPort.ScriptMap = null;
            commonPort.ScriptSlot = null;
            var converted = commonPort.Convert(source, erCommon.Format, flags.Event);
            erCommon.Events.AddRange(converted.Events);

            // A common event that couldn't convert is started by nothing.
            var portedIds = converted.Events.Select(e => e.ID).ToHashSet();
            var droppedIds = needed.Select(flags.Event).Where(id => !portedIds.Contains(id)).ToHashSet();
            int disabled = EventPort.DisableCalls(erCommon, droppedIds) + scripts.Values.Sum(s => EventPort.DisableCalls(s, droppedIds));
            summary.Add($"common_func: {converted.Events.Count} of {needed.Count} DS3 common events ported "
                        + $"({droppedIds.Count} left out, {disabled} lines that start them disabled)");
        }
        else
            summary.Add("common_func: DS3 common events not ported (no DS3 common_func.emevd or no map script)");
        summary.Add($"flags: {flags.Flags.Count} DS3 global flags and {flags.Events.Count} common events have Elden Ring numbers; "
                    + $"{flags.LocalUsed} map flags and map event IDs of slots whose blocks the game doesn't keep are in saved ranges"
                    + $", {flags.TempUsed} of DS3's reset-on-load flags and events (5xxx) in reset-on-load ranges"
                    + (flags.TempOverflow > 0 ? $"; WARN {flags.TempOverflow} reset-on-load flags found no room and keep a saved number" : "")
                    + (flags.LocalOverflow > 0 ? $"; WARN {flags.LocalOverflow} found no room and stay in blocks the game doesn't keep" : ""));
        if (ports.Sum(p => p.SoloFlagChecks) is var soloChecks and > 0)
            summary.Add($"online-session flags: {soloChecks} checks of a flag only DS3's engine sets ({string.Join(" ", EventPort.SoloFlags.Select(f => $"{f.Key} {(f.Value ? "on" : "off")}"))}) answered as a single-player world has it");
        if (heldAnims is { Count: > 0 })
            summary.Add($"held player poses: {ports.Sum(p => p.HeldWaits)} line(s) no longer wait for an animation that ends in a held pose ({string.Join(" ", heldAnims.Order())})");
        if (heldPeople is not null)
        {
            var pairs = ports.SelectMany(p => p.HeldPersonPairs).Distinct().OrderBy(p => p).ToList();
            summary.Add($"held people's poses: {ports.Sum(p => p.HeldPersonWaits)} line(s) no longer wait for a person's animation that ends in a held pose"
                        + (pairs.Count > 0 ? $" ({string.Join(" ", pairs.Take(16).Select(p => $"{p.Entity}:{p.Anim}"))}{(pairs.Count > 16 ? " ..." : "")})" : ""));
        }
        if (playerPoses is not null)
            summary.Add($"player poses: {ports.Sum(p => p.PlayerPoseChecks)} checks of the player holding a DS3 event pose (SpEffects {string.Join(" ", playerPoses.Order().Take(12))}) answered as held "
                        + $"(Elden Ring's player has no DS3 event animations), {ports.Sum(p => p.PersonPoseChecks)} asked of people themselves");
        return new Result(scripts, erCommon, string.Join("\n  ", summary));
    }

    /// <summary>The DS3 common events a script starts (InitializeCommonEvent: event ID first in DS3).</summary>
    public static IEnumerable<long> CommonCalls(EMEVD script) => script.Events.SelectMany(CommonCalls);

    private static IEnumerable<long> CommonCalls(EMEVD.Event e) =>
        e.Instructions.Where(i => i.Bank == 2000 && i.ID == 6 && i.ArgData.Length >= 4).Select(i => (long)BitConverter.ToUInt32(i.ArgData, 0));

    /// <summary>
    /// Gives the event flags the ported enemies' AI scripts ask about (<see cref="Enemies.MapNumbers"/>) the numbers the
    /// converted map scripts use, and writes those scripts again. After <see cref="Port"/>, which settles the flag table.
    /// </summary>
    public static string EnemyFlags(PorterContext ctx, Enemies.AiPort scripts, IReadOnlyList<MapSlots.Slot> slots)
    {
        var path = ctx.ModPath(FlagFile);
        var flags = FlagMap.Load(path);
        flags.Built = true;
        var defs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common")));
        var mover = new EventPort(defs, defs, slots.Select(s => (s.Ds3, s.Er)).Distinct().ToList(), flags);
        var found = new SortedDictionary<int, int>();
        var changed = scripts.WithFlags(f => checked((int)mover.Move(f, EventPort.Kind.Flag)), found);
        foreach (var (file, bytes) in changed)
            File.WriteAllBytes(ctx.ModPath(file.TrimStart('/').Split('/')), bytes);
        flags.Save(path);
        return $"enemy scripts' flags: {found.Count} of DS3's event flags in {changed.Count} script files now have the map scripts' numbers ({string.Join(", ", found.Select(f => $"{f.Key} {f.Value}"))})";
    }

    /// <summary>The Elden Ring ID of a DS3 cutscene the cutscene port converted (<see cref="EventPort.Cutscenes"/>), null for none.</summary>
    public static Func<long, long?>? Playable(IReadOnlyDictionary<int, int>? cutscenes) =>
        cutscenes is { Count: > 0 } ? id => cutscenes.TryGetValue((int)Math.Min(id, int.MaxValue), out var n) ? n : null : null;

    /// <summary>Reads both games' scripts, converts them and writes the slot scripts, common_func and the flag table.</summary>
    /// <param name="cutscenes">DS3 cutscene ID -> Elden Ring ID of each cutscene the cutscene port converted (<see cref="CutscenePort"/>); null or empty: none.</param>
    public static string Port(PorterContext ctx, GameArchives ds3, GameArchives er, IReadOnlyList<MapSlots.Slot> slots,
        IReadOnlyDictionary<int, int>? cutscenes = null, Action<Dictionary<int, SortedSet<uint>>>? playedFlags = null,
        MapMusic.Plan? music = null, Func<MapId, IReadOnlyList<(uint RunFlag, WaveRosters.Roster Roster)>>? rosters = null)
    {
        var playable = Playable(cutscenes);
        var ds3Defs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common")));
        var erDefs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("er-common")));
        var flagPath = ctx.ModPath(FlagFile);
        var flags = FlagMap.Load(flagPath);
        int flagsBefore = flags.Flags.Count + flags.Events.Count;
        var (ds3Scripts, ds3Common) = ReadDs3(ds3, slots, ctx);
        var ds3Events = ds3.Contains(Ds3Setup.Ds3Common) ? EMEVD.Read(ds3.Read(Ds3Setup.Ds3Common)) : null;

        var templates = new Dictionary<MapId, (EMEVD Script, DCX.CompressionInfo Compression)>();
        (EMEVD Script, DCX.CompressionInfo Compression) Template(MapSlots.Slot slot)
        {
            var host = er.Contains(ScriptPath(slot.Er)) ? slot.Er : slot.Host;
            if (!templates.TryGetValue(host, out var t))
            {
                var (bytes, compression) = er.ReadWithCompression(ScriptPath(host));
                templates[host] = t = (EMEVD.Read(bytes), compression);
            }
            return t;
        }

        var modCommon = ctx.ModPath(MapPorter.ModParts(CommonFunc));
        var (vanillaCommon, commonCompression) = er.ReadWithCompression(CommonFunc);
        // Build on the mod's copy when another step already changed it (earlier ported events are replaced).
        var erCommon = EMEVD.Read(File.Exists(modCommon) ? DCX.Decompress(File.ReadAllBytes(modCommon)) : vanillaCommon);

        // Action button prompts need ActionButtonParam rows; without the regulation they stay unconverted.
        ParamStore? regulation = null;
        ActionButtons? buttons = null;
        string buttonNote;
        try
        {
            regulation = ActionButtons.LoadRegulation(ctx);
            var param = regulation.Get("ActionButtonParam") ?? throw new InvalidDataException("no ActionButtonParam");
            var taken = ActionButtons.TakenRows(param);
            buttons = new ActionButtons(taken.Contains);
            buttonNote = "";
        }
        catch (Exception ex)
        {
            buttonNote = $"action buttons: not converted ({ex.Message}); events that wait for them are left out";
        }

        // SpEffects: a DS3 effect a ported door checks stays at its DS3 ID (SpEffectMap); one a ported weapon carries
        // is pointed at the weapon port's row (the player has that one: the Storm Ruler's charge in the Yhorm fight,
        // SpEffectPort.ReadWeaponTable); any other DS3 ID the enemy port gave a row (700,000,000 + the ID) at that row.
        Func<long, long?>? spEffects = null;
        string spNote = "";
        string objActSpNote = "";
        try
        {
            var reg = regulation ?? ActionButtons.LoadRegulation(ctx);
            var sp = reg.Get("SpEffectParam") ?? throw new InvalidDataException("no SpEffectParam");
            if (reg.Get("ObjActParam") is { } objActParam && ObjectPort.ObjActSpEffects(objActParam) is { Count: > 0 } doorEffects)
            {
                var homed = ObjectPort.HomeObjActSpEffects(objActParam, sp, Enemies.ChrEffects.SpEffectId);
                if (homed.Count > 0)
                    reg.Save(ctx.ModPath("regulation.bin"));
                var missing = doorEffects.Where(id => sp[id] is null).ToList();
                objActSpNote = $"ObjAct SpEffect checks: the scripts keep {string.Join(" ", doorEffects.Except(missing))} at the ID the doors ask for (one-way doors)"
                    + (homed.Count > 0 ? $"; {string.Join(" ", homed)} copied there from DS3's row" : "")
                    + (missing.Count > 0 ? $"; {string.Join(" ", missing)} has no SpEffect row in either game (DS3's own check could never pass either)" : "");
            }
            spEffects = SpEffectMap(ctx, reg);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            spNote = $"speffects: script SpEffect IDs kept at their DS3 IDs ({ex.Message})";
        }
        // The DS3 text the scripts name by number (MapText), written once the scripts are.
        var texts = new MapText.Used();
        // The SpEffects DS3's people event animations cast: the player never has them here (EventPort.PlayerPoses).
        IReadOnlySet<long>? playerPoses = null;
        try
        {
            if (ds3.Contains(TalkPort.PeopleAnimations))
                playerPoses = TalkPort.PoseEffects(BND4.Read(ds3.Read(TalkPort.PeopleAnimations)));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            spNote += (spNote.Length > 0 ? "\n  " : "") + $"player poses: DS3's people animations not read ({ex.Message}); events that check the player's pose stay as DS3 wrote them";
        }
        // The DS3 player animations that end in a held pose (PlayerEventAnims.Held): a script line can't wait for them to end.
        IReadOnlySet<long>? heldAnims = null;
        try { heldAnims = PlayerEventAnims.HeldScripted(ctx, ds3, er, slots); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            spNote += (spNote.Length > 0 ? "\n  " : "") + $"held player poses: not read ({ex.Message}); script lines that wait for them stay as DS3 wrote them";
        }
        // The DS3 characters' animations that end in a held pose (PeopleHeldAnims): a script line can't wait for them either.
        var heldNotes = new List<string>();
        var heldPeople = PeopleHeldAnims.Lookup(ds3, ds3Scripts.Keys, heldNotes);
        // Who has the player's body: they hold DS3's poses themselves (PeoplePoses).
        var cast = PeoplePoses.CastOf(ds3, ds3Scripts.Keys, heldNotes);
        // The parts of each map that switch with its DS3 ceremony, numbered as the map step placed them (MapStates.Plan).
        var statesNote = MapStates.EnsureLoaded(ctx, ds3);
        var stateCache = new Dictionary<MapId, IReadOnlyList<MapStates.Toggle>>();
        IReadOnlyList<MapStates.Toggle> StateParts(MapSlots.Slot slot)
        {
            if (stateCache.TryGetValue(slot.Er, out var plan))
                return plan;
            var path = MapPorter.MsbPath(slot.Ds3);
            plan = MapStates.For(slot.Ds3) is { Switches: true } && ds3.Contains(path) ? MapStates.Plan(MSB3.Read(ds3.Read(path)), slot.Ds3, slot.Er) : [];
            return stateCache[slot.Er] = plan;
        }
        // The poses scripts ask of posed objects (the cut bridges), planned from the same files as the object port's.
        var posePlans = new Dictionary<MapId, ScriptPoses.Plan>();
        ScriptPoses.Plan PosesOf(MapId id)
        {
            if (posePlans.TryGetValue(id, out var plan))
                return plan;
            plan = ScriptPoses.Plan.Empty;
            try
            {
                if (ds3Scripts.TryGetValue(id, out var script) && ds3.Contains(MapPorter.MsbPath(id)))
                    plan = ScriptPoses.Make(MSB3.Read(ds3.Read(MapPorter.MsbPath(id))), script, id);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                plan = plan with { Notes = [$"script poses of {id}: not planned ({ex.Message})"] };
            }
            return posePlans[id] = plan;
        }
        // The characters each map leaves out on a state no DS3 script picks, and what its script still asks of them.
        var leftOutPlans = new Dictionary<MapId, LeftOutPeople>();
        var allScripts = ds3Scripts.Values.Concat(ds3Common is null ? [] : [ds3Common]).Concat(ds3Events is null ? [] : [ds3Events]).ToList();
        LeftOutPeople LeftOutOf(MapId id)
        {
            if (leftOutPlans.TryGetValue(id, out var plan))
                return plan;
            plan = LeftOutPeople.None;
            try
            {
                if (ds3Scripts.TryGetValue(id, out var script) && ds3.Contains(MapPorter.MsbPath(id)))
                {
                    var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(id)));
                    var talk = ds3.Contains(TalkPort.TalkPath(id)) ? BND4.Read(ds3.Read(TalkPort.TalkPath(id))) : null;
                    plan = LeftOutPeople.Plan(msb, MapStates.OwnLayers(msb, id), talk, script, allScripts);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                spNote += (spNote.Length > 0 ? "\n  " : "") + $"left-out people of {id}: not planned ({ex.Message}); checks of them stay as DS3 wrote them";
            }
            return leftOutPlans[id] = plan;
        }
        // How each visit to another character's world ends (Visits).
        var waysCache = new Dictionary<MapId, IReadOnlyList<Visits.Way>>();
        IReadOnlyList<Visits.Way> WaysOf(MapId id) => waysCache.TryGetValue(id, out var known) ? known : waysCache[id] = Visits.WaysOf(ds3, id);
        var result = Convert(ds3Defs, erDefs, flags, slots, ds3Scripts, ds3Common, s => Template(s).Script, erCommon, buttons, spEffects, playable, music, texts, ds3Events, playerPoses, StateParts, PosesOf, heldAnims, LeftOutOf, heldPeople, WaysOf, cast.IsPerson);
        if (heldNotes.Count > 0)
            spNote += (spNote.Length > 0 ? "\n  " : "") + $"held people's poses: {string.Join("; ", heldNotes.Distinct().Take(8))}";
        // Boss kits go through the same buttons, so their action button rows are written with the maps'.
        (EMEVD Common, DCX.CompressionInfo Compression, string Note)? kits = null;
        string kitNote = "";
        void MakeKits(ActionButtons? with)
        {
            (kits, kitNote) = (null, "");
            try { kits = PortKits(ctx, ds3, er, result.CommonFunc, ds3Defs, erDefs, flags, with, spEffects, slots); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                BossKits.Clear();
                result.CommonFunc.Events.RemoveAll(e => BossKits.IsKitEvent(e.ID));
                kitNote = $"boss kits: not added ({ex.Message}); bosses outside their DS3 map run no map scripts";
            }
        }
        MakeKits(buttons);
        if (buttons is not null && regulation is not null)
        {
            try
            {
                buttonNote = buttons.Write(ctx, ds3, er, regulation);
            }
            catch (Exception ex)
            {
                // Scripts that point at rows which were never written must not ship: fall back to leaving them out.
                buttonNote = $"action buttons: FAILED to write rows ({ex.Message}); converting again without them";
                flags = FlagMap.Load(flagPath);
                result = Convert(ds3Defs, erDefs, flags, slots, ds3Scripts, ds3Common, s => Template(s).Script, erCommon, null, spEffects, playable, music, texts, ds3Events, playerPoses, StateParts, PosesOf, heldAnims, LeftOutOf, heldPeople, WaysOf, cast.IsPerson);
                MakeKits(null);
            }
        }
        if (kits is { } k)
        {
            File.WriteAllBytes(ctx.ModPath(MapPorter.ModParts("/event/common.emevd.dcx")), DcxPack.Compress(k.Common.Write(), k.Compression));
            kitNote = k.Note;
        }
        int rosterLines = 0, kitCopies = 0;
        var movedClear = new List<string>();
        foreach (var slot in slots)
            if (result.Scripts.TryGetValue(slot.Er, out var script))
            {
                // Wave survival's rosters off from the load (WaveRosters.KeepOffAtLoad), their bosses' own scripts started.
                if (rosters?.Invoke(slot.Er) is { Count: > 0 } arenas)
                {
                    rosterLines += WaveRosters.KeepOffAtLoad(script, (uint)slot.Er.EntityBase, arenas.Select(a => a.Roster.Group));
                    var (copies, why) = BossKits.StartIn(script, arenas.Select(a => (a.RunFlag, a.Roster.Kits)));
                    kitCopies += copies;
                    if (why.Length > 0)
                        kitNote += $"\n    {slot.Er}: bosses' own scripts not started: {why}";
                }
                // Last, on the script as it is written: every line added after this would move the numbers again.
                var (moved, left) = SharedEventNumbers.Settle(script, slot.Er,
                    result.Scripts.Where(s => s.Key != slot.Er).Select(s => s.Value).Append(result.CommonFunc), flags.Flags.Values);
                if (moved + left > 0)
                    movedClear.Add($"{slot.Er} {moved}" + (left > 0 ? $" (WARN {left} still on one)" : ""));
                File.WriteAllBytes(ctx.ModPath(MapPorter.ModParts(ScriptPath(slot.Er))), DcxPack.Compress(script.Write(), Template(slot).Compression));
            }
        if (movedClear.Count > 0)
            kitNote += (kitNote.Length > 0 ? "\n  " : "") + $"shared events whose end switched on a flag of the map's own scripts, given other numbers: {string.Join(", ", movedClear)}";
        if (rosterLines > 0)
            kitNote += (kitNote.Length > 0 ? "\n  " : "") + $"wave rosters switched off at load in the map scripts ({rosterLines} groups), {kitCopies} of their bosses with their fight's scripts";
        File.WriteAllBytes(modCommon, DcxPack.Compress(result.CommonFunc.Write(), commonCompression));
        // What keeps each cutscene from playing again, for the F1 menu's "Clear played cutscenes".
        var played = CutsceneFlags.Played(erDefs, result.Scripts.Values.Append(result.CommonFunc), CutsceneMenu.IsMenuEvent);
        playedFlags?.Invoke(played);
        var playedNote = played.Count == 0 ? "" : $"replay flags (F1 Clear played cutscenes): {played.Count} cutscenes, "
            + string.Join(", ", played.OrderBy(p => p.Key).Select(p => $"{p.Key}: {string.Join(" ", p.Value)}"));
        var objActNote = RemapObjActFlags(ctx, ds3Defs, erDefs, flags, slots);
        // The ported doors' and levers' "can't do that" messages are DS3 text too (ObjectPort.AddObjActRows).
        try
        {
            if ((regulation ?? ActionButtons.LoadRegulation(ctx)).Get("ObjActParam") is { } objActs)
                foreach (var row in objActs.Rows.Where(r => ObjectPort.ObjActRow(r.ID - ObjectPort.ObjActBase) == r.ID))
                    if (row.Cells.FirstOrDefault(c => c.Def.InternalName == "actionFailedMsgId")?.Value is { } v
                        && System.Convert.ToInt64(v) is > MapText.Base and var id)
                        texts.Messages.Add((int)(id - MapText.Base));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // their text is written all the same when it is in DS3's event text files
        }
        var textNote = MapText.Write(ctx, ds3, er, texts);
        flags.Save(flagPath);
        int flagsNew = flags.Flags.Count + flags.Events.Count - flagsBefore;
        var seedNote = "\n  flag numbers: " + (flags.Seeded > 0 ? $"{flags.Seeded} kept from the seed table ({FlagMap.SeedFile})" : $"{flagsBefore} kept from the mod's table")
            + $", {flagsNew} new" + (flagsBefore == 0 ? "; WARN no seed table found: these numbers can differ from other builds, and a save's DS3 progress won't match" : "");
        return "events:\n  " + result.Summary + "\n  " + statesNote + (DeathNote.Length > 0 ? "\n  " + DeathNote : "") + (HitPartNote.Length > 0 ? "\n  " + HitPartNote : "") + (StillActNote.Length > 0 ? "\n  " + StillActNote : "") + seedNote + (buttonNote.Length > 0 ? "\n  " + buttonNote : "") + (spNote.Length > 0 ? "\n  " + spNote : "")
               + (kitNote.Length > 0 ? "\n  " + kitNote : "")
               + (objActNote.Length > 0 ? "\n  " + objActNote : "")
               + (objActSpNote.Length > 0 ? "\n  " + objActSpNote : "")
               + "\n  " + textNote.Replace("\n", "\n  ")
               + (playedNote.Length > 0 ? "\n  " + playedNote : "");
    }

    /// <summary>
    /// The ported ObjAct events (doors, levers, chests) wait in the map files with DS3's flags; they get the flag
    /// numbers the scripts were just given (<see cref="ObjectPort.RemapObjActFlags(PorterContext, MapId, Func{long, long})"/>),
    /// so "IF ObjAct Event Flag" in the converted scripts and the ObjAct name the same flag.
    /// </summary>
    private static string RemapObjActFlags(PorterContext ctx, Emedf ds3Defs, Emedf erDefs, FlagMap flags, IReadOnlyList<MapSlots.Slot> slots)
    {
        var main = slots.Where(s => !s.Probe).Select(s => (s.Ds3, s.Er)).ToList();
        int changed = 0;
        var failed = new List<string>();
        foreach (var slot in slots)
        {
            var maps = new List<(MapId, MapId)> { (slot.Ds3, slot.Er) };
            maps.AddRange(main.Where(m => m.Ds3 != slot.Ds3));
            var port = new EventPort(ds3Defs, erDefs, maps, flags);
            try { changed += ObjectPort.RemapObjActFlags(ctx, slot.Er, v => port.Move(v, EventPort.Kind.Flag)); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { failed.Add($"{slot.Er}: {ex.Message}"); }
        }
        return (changed > 0 ? $"ObjActs: {changed} given Elden Ring flags" : "")
               + (failed.Count > 0 ? $"{(changed > 0 ? "; " : "")}ObjAct flags NOT moved in {string.Join("; ", failed)}" : "");
    }

    /// <summary>The DS3 scripts of these slots' maps, and DS3's common_func (null when missing).</summary>
    public static (Dictionary<MapId, EMEVD> Maps, EMEVD? Common) ReadDs3(GameArchives ds3, IEnumerable<MapSlots.Slot> slots, PorterContext? ctx = null)
    {
        var scripts = new Dictionary<MapId, EMEVD>();
        foreach (var id in slots.Select(s => s.Ds3).Distinct())
            if (ds3.Contains(ScriptPath(id)))
                scripts[id] = EMEVD.Read(ds3.Read(ScriptPath(id)));
        // What the player does at objects that stay still (StillObjActs): the readers without a context look for the
        // player's animations, so these are added for them too.
        StillActNote = string.Join("\n  ", scripts.Select(s => StillObjActs.AddTo(s.Value, s.Key)).Where(l => l.Length > 0));
        var common = ds3.Contains(CommonFunc) ? EMEVD.Read(ds3.Read(CommonFunc)) : null;
        if (ctx is not null)
        {
            DeathNote = AddDeathRules(ctx, ds3, scripts);
            HitPartNote = NameHitParts(ctx, ds3, scripts, common);
        }
        return (scripts, common);
    }

    /// <summary>What <see cref="StillObjActs"/> added on the last read ("" when no object action needed it).</summary>
    public static string StillActNote { get; private set; } = "";

    /// <summary>What <see cref="HitPartSwitches"/> did on the last read with a context ("" when no script switches parts).</summary>
    public static string HitPartNote { get; private set; } = "";

    /// <summary>The scripts' hit-mask lines name the parts of the body they mean (<see cref="HitPartSwitches"/>), before anything else reads them.</summary>
    private static string NameHitParts(PorterContext ctx, GameArchives ds3, Dictionary<MapId, EMEVD> scripts, EMEVD? common)
    {
        try
        {
            var defs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common")));
            return HitPartSwitches.Load(ctx, ds3, defs).Apply(scripts.Where(s => ds3.Contains(MapPorter.MsbPath(s.Key)))
                .Select(s => HitPartSwitches.Of(ds3, s.Key, s.Value)).ToList(), common);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return $"FAIL hit parts: not read ({ex.Message}); bosses' parts that can't be hit yet (Gundyr's Pus of Man, the Greatwood's sacs) can be, or the wrong ones";
        }
    }

    /// <summary>What <see cref="AddDeathRules"/> did on the last read with a context.</summary>
    public static string DeathNote { get; private set; } = "";

    private static Dictionary<int, int[]>? _ds3NpcEffects;

    /// <summary>
    /// The deaths DS3's common behaviour script decides (<see cref="Ds3DeathRules"/>: the Demon Prince's revival and
    /// its laser / orb moveset) as events in each DS3 map script, before the scripts are read for their IDs or converted.
    /// </summary>
    private static string AddDeathRules(PorterContext ctx, GameArchives ds3, Dictionary<MapId, EMEVD> scripts)
    {
        if (Ds3DeathRules.Load(ds3) is not { } rules)
            return "death rules: DS3's common behaviour script not read; deaths it decides are not carried";
        try
        {
            _ds3NpcEffects ??= ReadNpcEffects(ctx);
            int characters = 0;
            var maps = new List<string>();
            foreach (var (id, script) in scripts)
            {
                var path = MapPorter.MsbPath(id);
                if (!ds3.Contains(path))
                    continue;
                int n = rules.AddTo(script, MSB3.Read(ds3.Read(path)), id, row => _ds3NpcEffects.GetValueOrDefault(row) ?? []);
                if (n > 0)
                    maps.Add($"{id} {n}");
                characters += n;
            }
            return $"death rules: {rules.Dies.Count} dies-at-1-HP and {rules.Deaths.Count} death-animation rules read from DS3's {Ds3DeathRules.Script}; "
                   + $"{characters} immortal characters carry them ({string.Join(", ", maps)})";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return $"death rules: not added ({ex.Message})";
        }
    }

    private static Dictionary<int, int[]> ReadNpcEffects(PorterContext ctx)
    {
        var npc = ctx.LoadParams(PorterGame.DarkSouls3).Get("NpcParam") ?? throw new InvalidDataException("DS3 has no NpcParam");
        return npc.Rows.ToDictionary(r => r.ID, r => Enumerable.Range(0, 32)
            .Select(k => ParamDefaults.Cell(r, $"spEffectId{k}") is not null ? ParamDefaults.Int(r, $"spEffectId{k}") : 0).Where(v => v > 0).ToArray());
    }

    /// <summary>The crow's nest trades a DS3 map's script lists (<see cref="CrowTrades"/>), empty for a map without a script.</summary>
    public static CrowTrades.List CrowTradesOf(GameArchives ds3, MapId ds3Map) =>
        ds3.Contains(ScriptPath(ds3Map)) ? CrowTrades.Read(EMEVD.Read(ds3.Read(ScriptPath(ds3Map)))) : new([], []);

    /// <summary>
    /// The entities of one DS3 map that any DS3 script warps the player to or makes a respawn point, for
    /// <see cref="RegionPort.AddWarpPoints"/>. The way into a map is mostly in another one's script: the High Wall's
    /// banner sets the respawn point at the start of the Undead Settlement (3102515), Friede's room and the Kiln warp to
    /// the Dreg Heap (5002110), DS3's common script sends the player from the last lord's room to the High Wall (3002100).
    /// Read from the map's own script only, those stayed regions, and the player landed on the map's default start.
    /// </summary>
    public static SortedSet<int> WarpPoints(PorterContext ctx, GameArchives ds3, MapId ds3Map) =>
        new(EveryWarpPoint.GetValue(ds3, archives => new Lazy<SortedSet<int>>(() =>
        {
            return WarpPoints(Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common"))), Script(archives, CommonFunc),
                MapSlots.All.Select(s => s.Ds3).Distinct().Select(m => Script(archives, ScriptPath(m))).Append(Script(archives, Ds3Setup.Ds3Common)).OfType<EMEVD>().ToList());
        })).Value.Where(w => ds3Map.OwnsDs3Id(w)));

    /// <summary>
    /// Those of them the map's own script uses: where its cutscenes and falls put the player, which is where a boss warp
    /// of the menu lands (<see cref="BossArenas.ArrivalPoint"/>).
    /// </summary>
    public static SortedSet<int> OwnWarpPoints(PorterContext ctx, GameArchives ds3, MapId ds3Map) =>
        Script(ds3, ScriptPath(ds3Map)) is { } script
            ? WarpPoints(Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common"))), Script(ds3, CommonFunc), [script]) : [];

    private static EMEVD? Script(GameArchives ds3, string path) => ds3.Contains(path) ? EMEVD.Read(ds3.Read(path)) : null;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameArchives, Lazy<SortedSet<int>>> EveryWarpPoint = new();

    /// <summary>The warp points in all of these scripts, a value passed to an event of <paramref name="commonFunc"/> or of another script included.</summary>
    public static SortedSet<int> WarpPoints(Emedf ds3Defs, EMEVD? commonFunc, IReadOnlyList<EMEVD> scripts)
    {
        var port = new EventPort(ds3Defs, ds3Defs, [], new FlagMap());
        if (commonFunc is not null)
            port.Learn(commonFunc, common: true);
        foreach (var script in scripts)
            port.Learn(script);
        return port.WarpPoints(commonFunc is null ? scripts : [.. scripts, commonFunc]);
    }

    /// <summary>
    /// Where a DS3 SpEffect lives in the mod's regulation, as <see cref="Port"/> points the scripts: the weapon port's
    /// row when a ported weapon carries it, else the enemy port's row (700,000,000 + the ID) when it has one. Null
    /// when the regulation can't be read.
    /// </summary>
    internal static Func<long, long?>? SpEffectRows(PorterContext ctx)
    {
        try
        {
            return SpEffectMap(ctx, ActionButtons.LoadRegulation(ctx));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.WriteLine($"speffects: the regulation's rows were not read ({ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// <see cref="SpEffectRows"/> on a loaded regulation. A SpEffect a ported ObjAct row asks the player to have
    /// (<see cref="ObjectPort.ObjActSpEffects"/>) comes first and keeps its DS3 ID: the row's field is 16 bits wide
    /// and can't name the enemy port's row, so the script that gives the player the effect must use the ID the door
    /// checks.
    /// </summary>
    internal static Func<long, long?> SpEffectMap(PorterContext ctx, ParamStore regulation)
    {
        var sp = regulation.Get("SpEffectParam") ?? throw new InvalidDataException("no SpEffectParam");
        var doors = regulation.Get("ObjActParam") is { } objAct ? ObjectPort.ObjActSpEffects(objAct) : [];
        var weapon = SpEffectPort.ReadWeaponTable(ctx);
        return SpEffectMap(sp, doors, weapon);
    }

    internal static Func<long, long?> SpEffectMap(PARAM sp, IReadOnlySet<int> doors, IReadOnlyDictionary<long, long> weapon) =>
        id => id is > 0 and <= ushort.MaxValue && doors.Contains((int)id) && sp[(int)id] is not null ? id
            : weapon.TryGetValue(id, out var w) && sp[(int)w] is not null ? w
            : Enemies.ChrEffects.SpEffectId((int)Math.Min(id, int.MaxValue)) is > 0 and var n && sp[n] is not null ? n : null;

    /// <summary>
    /// The DS3 SpEffect IDs the ported maps' scripts (and DS3's common events) set, clear or check, for the enemy
    /// port to give rows, so <see cref="Port"/> can point the scripts at them.
    /// </summary>
    public static SortedSet<int> ScriptSpEffects(PorterContext ctx, GameArchives ds3, IReadOnlyList<MapSlots.Slot> slots)
    {
        var ids = ScriptIds(ctx, ds3, slots, EventPort.Kind.SpEffect);
        AddPlayerAnims(ids, ctx, ds3, slots);
        return ids;
    }

    /// <summary>And what the animations DS3 plays on the player and on people cast (PlayerEventAnims: the level-up kneel's 150 and 155) and show.</summary>
    private static void AddPlayerAnims(SortedSet<int> spEffects, PorterContext ctx, GameArchives ds3, IReadOnlyList<MapSlots.Slot> slots, SortedSet<int>? pictures = null)
    {
        try
        {
            var (cast, shown) = PlayerEventAnims.ScriptedEffects(ctx, ds3, slots);
            spEffects.UnionWith(cast);
            pictures?.UnionWith(shown);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Console.WriteLine($"player event animations: their SpEffects were not read ({ex.Message})"); }
    }

    /// <summary>
    /// The DS3 effects (FXR) the maps' scripts show: the ones they spawn by number, and the pictures of what they put on
    /// somebody or fire themselves (the giant's great arrows, the traps' bolts, the spears that fall around Halflight). No
    /// character's own effect file has them all, so port-weapons converts them into the common one.
    /// </summary>
    public static (SortedSet<int> Spawned, HashSet<int> Shown) ScriptPictures(PorterContext ctx, GameArchives archives, ParamStore ds3, IReadOnlyList<MapSlots.Slot> slots)
    {
        var ids = ScriptIds(ctx, archives, slots, [EventPort.Kind.Sfx, EventPort.Kind.SpEffect, EventPort.Kind.Behavior]);
        AddPlayerAnims(ids[1], ctx, archives, slots, ids[0]);
        if (ds3.Get(ObjectActs.Ds3ParamName) is { } objects)
            ids[2].UnionWith(ObjectActs.WantedBehaviors(objects));
        return (ids[0], Ds3EffectRefs.Scripted(ds3, ids[1], ids[2]));
    }

    /// <summary>The DS3 values of one kind (SpEffects, item lots...) the ported maps' scripts, DS3's common events and the boss kits use.</summary>
    public static SortedSet<int> ScriptIds(PorterContext ctx, GameArchives ds3, IReadOnlyList<MapSlots.Slot> slots, EventPort.Kind kind) =>
        ScriptIds(ctx, ds3, slots, [kind])[0];

    /// <summary>The same for several kinds with one read of the scripts: one set per kind, in the order asked.</summary>
    private static SortedSet<int>[] ScriptIds(PorterContext ctx, GameArchives ds3, IReadOnlyList<MapSlots.Slot> slots, IReadOnlyList<EventPort.Kind> kinds)
    {
        var defs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common")));
        var (scripts, common) = ReadDs3(ds3, slots, ctx);
        var port = new EventPort(defs, defs, [], new FlagMap());
        if (common is not null)
            port.Learn(common, common: true);
        foreach (var s in scripts.Values)
            port.Learn(s);
        var ids = kinds.Select(kind => port.ScriptIds(common is null ? scripts.Values : scripts.Values.Append(common), kind)).ToArray();
        // DS3's common.emevd runs in a DS3 run too (Ds3Common): the lots, effects and rows it names need theirs.
        if (ds3.Contains(Ds3Setup.Ds3Common))
        {
            var global = EMEVD.Read(ds3.Read(Ds3Setup.Ds3Common));
            port.Learn(global, common: true);
            foreach (var (set, kind) in ids.Zip(kinds))
                set.UnionWith(port.ScriptIds([global], kind));
        }
        // Boss kits run in every map, so their SpEffects (Pontiff's 10636 and 10637) need rows whichever maps ported.
        var kits = new EMEVD(EMEVD.Game.DarkSouls3);
        kits.Events.AddRange(Kits(ctx, ds3).SelectMany(k => k.Events));
        foreach (var (set, kind) in ids.Zip(kinds))
            set.UnionWith(port.ScriptIds([kits], kind));
        return ids;
    }

    private static List<BossKits.Kit>? _kits;
    private static readonly List<string> _kitNotes = [];
    private static readonly object KitLock = new();

    /// <summary>Every DS3 boss's kit (<see cref="BossKits"/>), read once per run.</summary>
    public static List<BossKits.Kit> Kits(PorterContext ctx, GameArchives ds3)
    {
        lock (KitLock) // the layouts ask side by side
        {
            if (_kits is not null)
                return _kits;
            var defs = Emedf.Parse(File.ReadAllText(ctx.Data.Emedf("ds3-common")));
            _kitNotes.Clear();
            var hitParts = HitPartSwitches.Load(ctx, ds3, defs);
            return _kits = BossKits.Plan(ds3, defs, null, _kitNotes, (map, msb) => DeathEvents(ctx, ds3, map, msb),
                (map, script) => hitParts.Apply([HitPartSwitches.Of(ds3, map, script)]));
        }
    }

    /// <summary>The events <see cref="Ds3DeathRules"/> adds to one DS3 map's script and starts from its event 0 (none when they can't be read).</summary>
    private static List<EMEVD.Event> DeathEvents(PorterContext ctx, GameArchives ds3, MapId map, MSB3 msb)
    {
        try
        {
            if (Ds3DeathRules.Load(ds3) is not { } rules)
                return [];
            _ds3NpcEffects ??= ReadNpcEffects(ctx);
            return rules.Events(EMEVD.Read(ds3.Read(ScriptPath(map))), msb, map, row => _ds3NpcEffects.GetValueOrDefault(row) ?? []);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _kitNotes.Add($"{map}: deaths DS3's behaviour script decides not read ({ex.Message})");
            return [];
        }
    }

    /// <summary>
    /// The boss kits as templates in common_func.emevd (<see cref="BossKits.AddTo"/>), the same for spawned bosses in
    /// common.emevd (<see cref="SpawnKits"/>, what an earlier build put there taken out first), and the F1 spawner's standalone fights (<see cref="BossSpawns"/>). Returns the
    /// common.emevd to write and a summary.
    /// </summary>
    private static (EMEVD Common, DCX.CompressionInfo Compression, string Note) PortKits(PorterContext ctx, GameArchives ds3,
        GameArchives er, EMEVD commonFunc, Emedf ds3Defs, Emedf erDefs, FlagMap flags, ActionButtons? buttons, Func<long, long?>? spEffects,
        IReadOnlyList<MapSlots.Slot> slots)
    {
        const string Common = "/event/common.emevd.dcx";
        var modCommon = ctx.ModPath(MapPorter.ModParts(Common));
        var (vanilla, compression) = er.ReadWithCompression(Common);
        var common = EMEVD.Read(File.Exists(modCommon) ? DCX.Decompress(File.ReadAllBytes(modCommon)) : vanilla);
        var kits = Kits(ctx, ds3);
        BossKits.RemoveFrom(common);
        var note = BossKits.AddTo(commonFunc, kits, ds3Defs, erDefs, flags, spEffects, buttons);
        var (spawnKits, spawnKitNote) = SpawnKits.AddTo(common, commonFunc, kits);
        note += spawnKitNote;
        List<string> spawnLines = [], arenaLines = [];
        var spawnNotes = new List<string>();
        var mapPath = ctx.ModPath(EnemyPort.ChrMap.FileName);
        if (File.Exists(mapPath))
        {
            var map = EnemyPort.ChrMap.Parse(File.ReadAllLines(mapPath));
            EnemyPort.ErEnemy? Ported(BossKits.Character c)
            {
                var ds3Enemy = new EnemyPort.Ds3Enemy(c.Model, c.NpcParam, "", true, false);
                return BossSpawns.WithThink(map, map.FindNpc(ds3Enemy) ?? map.Find(ds3Enemy), c.ThinkParam);
            }
            // Standalone boss spawns: partners, bars, music and later stages the F1 menu runs itself (TestMenu
            // bossfight.c), and for a fight with a kit which of SpawnKits' scripts it starts.
            spawnNotes.Clear();
            var fights = BossSpawns.Plan(ds3, spawnNotes, MapPorter.Ds3NpcName, kits).Select(f => BossSpawns.WithoutHelpers(f, map.Unseen)).ToList();
            // A person (c0000) is the stand-in its ported map placed, with that placement's look.
            var layouts = new Dictionary<MapId, MSBE?>();
            EnemyPort.ErEnemy? Placed(BossSpawns.Character c)
            {
                if (slots.FirstOrDefault(s => s.Ds3.OwnsDs3Id(c.Ds3Entity)) is not { } slot)
                    return null;
                if (!layouts.TryGetValue(slot.Er, out var layout))
                {
                    var path = ctx.ModPath(MapPorter.ModParts(MapPorter.MsbPath(slot.Er)));
                    try { layout = File.Exists(path) ? MSBE.Read(DCX.Decompress(File.ReadAllBytes(path))) : null; }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        layout = null;
                        spawnNotes.Add($"{slot.Er}: the ported layout doesn't read back ({ex.Message}); its people stay out of their fights");
                    }
                    layouts[slot.Er] = layout;
                }
                uint entity = (uint)slot.Ds3.MoveEntity(c.Ds3Entity, slot.Er);
                return layout?.Parts.Enemies.FirstOrDefault(e => e.EntityID == entity && BossKits.IsPerson(e.ModelName)) is { } part
                    ? new EnemyPort.ErEnemy(part.ModelName[..5], part.NPCParamID, part.ThinkParamID, part.Name, true, $"{slot.Er} {part.Name}", part)
                    : null;
            }
            EnemyPort.ErEnemy? PortedSpawn(BossSpawns.Character c) => BossKits.IsPerson(c.Model)
                ? Placed(c) : Ported(new BossKits.Character(c.Ds3Entity, c.Model, c.NpcParam, c.ThinkParam));
            spawnLines = BossSpawns.Lines(fights, PortedSpawn, spEffects, n => n > 0 ? MapText.Base + n : n, spawnKits);
            // The same kits for a boss a randomized world moves to another arena (rando-apply).
            arenaLines = ArenaKits.Lines(fights, PortedSpawn, map => slots.FirstOrDefault(s => s.Ds3 == map)?.Er, (from, to, id) => MapFlags.MoveEvent(flags, from, to, id));
        }
        File.WriteAllLines(ctx.ModPath(ArenaKits.FileName), arenaLines);
        File.WriteAllLines(ctx.ModPath(BossSpawns.FileName), spawnLines);
        // Every fight's leader in the F1 spawn list, which wave survival picks its bosses from (two bosses on one model).
        var listPath = ctx.ModPath(Enemies.SpawnList.FileName);
        if (File.Exists(listPath))
        {
            var withLeaders = Enemies.SpawnList.WithFightLeaders(File.ReadAllLines(listPath), spawnLines, out var leaders);
            if (leaders.Count > 0)
            {
                File.WriteAllLines(listPath, withLeaders);
                spawnNotes.Add($"spawn list: {leaders.Count} fight leader(s) on a model the list already had, added: {string.Join(", ", leaders)}");
            }
        }
        var kitNotes = _kitNotes.Count > 0 ? "\n    " + string.Join("\n    ", _kitNotes) : "";
        var standalone = $"; standalone boss spawns: {Math.Max(0, spawnLines.Count - 1)} bosses ({BossSpawns.FileName})"
            + (spawnNotes.Count > 0 ? "\n    " + string.Join("\n    ", spawnNotes) : "");
        return (common, compression, $"{note}{kitNotes}{standalone}");
    }
}
