using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's global event script (common.emevd) in Elden Ring: the events DS3's event 0 and event 50 start on every load,
/// and the ones those start. They hold what no single map does: rewards and flags on the world's progress (boss souls
/// handed to the Shrine Handmaid, gestures and items given for deeds), covenant items and ranks, the endings, NG+ and
/// item flags. Up to 2026-11-29 only <see cref="Ds3Setup"/>'s two new-game events were carried; the rest of the
/// script never ran, so nothing that depends on it happened in a DS3 run (port audit, 1.0.753).
/// <para><b>Event numbers.</b> A DS3 event's ID is also its run-once flag (with the slot added for events started in
/// several slots), and DS3's map scripts and talk read those flags as plain flags (flag 700 = "event 700 has run").
/// Each ported event therefore gets, as its Elden Ring ID, the number the flag table (<see cref="FlagMap"/>) gives the
/// DS3 flag of the same number: its slot flags are placed as one range, so slot s is still ID + s. The table's numbers
/// are JortPob's saved range, so "once per save" holds, and every converted script reading flag N reads the flag this
/// event sets. When the range can't be placed (some of it already has numbers elsewhere) the event takes a number in
/// the table's event range instead and the report says so.</para>
/// <para><b>Only in a DS3 run.</b> Elden Ring's common events run in every map. The converted event 0 and event 50
/// (<see cref="StartEventId"/>, <see cref="LoadEventId"/>) first wait for <see cref="RunEvents.Ds3RunActive"/>, so the
/// DS3 events start only while the player is in a DS3 run (every way into DS3 sets it; leaving clears it and the
/// load starts common over).</para>
/// <para><b>Left out.</b> Events with a line Elden Ring has no form of that decides what they do (EventPort drops
/// them; the lines that start them become no-ops), events that wait for something after a warp (the warp's load
/// starts common.emevd over, so those steps would never run: <see cref="RunEvents.WaitsAfterWarp"/>), and
/// <see cref="Ds3Setup"/>'s new-game events and <see cref="VisitedMaps"/>, which Elden Ring's event 0 already starts.</para>
/// </summary>
public static class Ds3Common
{
    /// <summary>DS3's event 0 (its constructor), converted; started from Elden Ring's event 0.</summary>
    public const uint StartEventId = RunEvents.FlagBlock + 3000;
    /// <summary>DS3's event 50 (started on every load beside event 0), converted.</summary>
    public const uint LoadEventId = RunEvents.FlagBlock + 3001;
    public const string ReportFile = "ds3-common-events.tsv";

    /// <summary>Placeholder IDs for calls to <see cref="Ds3Setup"/>'s events, turned into no-ops after conversion.</summary>
    private const long SetupPlaceholder = 0xFFF00000;

    public sealed record Entry(long Ds3, long Er, int Slots, bool SavedRange);

    /// <summary>The highest slot each DS3 common event is started in (0: one slot).</summary>
    public static Dictionary<long, int> MaxSlots(EMEVD ds3)
    {
        var slots = new Dictionary<long, int>();
        foreach (var e in ds3.Events)
            foreach (var i in e.Instructions.Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8))
            {
                long id = BitConverter.ToUInt32(i.ArgData, 4);
                int slot = Math.Max(0, BitConverter.ToInt32(i.ArgData, 0));
                slots[id] = Math.Max(slots.GetValueOrDefault(id), slot);
            }
        return slots;
    }

    /// <summary>The events DS3's event 0 and 50 start, and the ones those start, in DS3 ID order (0 and 50 not included).</summary>
    public static List<long> Reachable(EMEVD ds3)
    {
        var byId = ds3.Events.GroupBy(e => e.ID).ToDictionary(g => g.Key, g => g.First());
        var seen = new HashSet<long>();
        var queue = new Queue<long>([0, Ds3Setup.LoadEvent]);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!byId.TryGetValue(id, out var e) || !seen.Add(id))
                continue;
            foreach (var i in e.Instructions.Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8))
                queue.Enqueue(BitConverter.ToUInt32(i.ArgData, 4));
        }
        seen.Remove(0);
        seen.Remove(Ds3Setup.LoadEvent);
        return seen.Order().ToList();
    }

    /// <summary>
    /// Elden Ring IDs for <paramref name="events"/>: the flag table's number for the DS3 flag of the same number, its
    /// slots as one range (see the class notes). Placed in DS3 ID order, so a rebuild from the same files and table
    /// gives the same numbers.
    /// </summary>
    public static List<Entry> PlaceIds(IEnumerable<long> events, IReadOnlyDictionary<long, int> maxSlots, FlagMap flags)
    {
        var result = new List<Entry>();
        foreach (var id in events.Order())
        {
            int slots = maxSlots.GetValueOrDefault(id) + 1;
            long er = slots == 1 ? flags.Flag(id) : flags.Range(id, id + slots - 1);
            bool saved = er > 0 && IsSavedRange(er);
            if (!saved)
                er = flags.Event(id);
            result.Add(new Entry(id, er, slots, saved));
        }
        return result;
    }

    /// <summary>Whether an Elden Ring number is one of the flag table's global flags (JortPob's saved 0-999 of tiles 30-38).</summary>
    public static bool IsSavedRange(long id) =>
        id >= FlagMap.FirstTile && id < FlagMap.FirstTile + FlagMap.Tiles * FlagMap.TileStep && (id - FlagMap.FirstTile) % FlagMap.TileStep < FlagMap.PerTile;

    /// <summary>Whether a common.emevd event is one this port adds (removed before every build adds them again).</summary>
    public static bool IsOurs(long id) => id is StartEventId or LoadEventId || IsSavedRange(id) || FlagMap.IsEventSlot(id);

    /// <summary>
    /// Ports DS3's common.emevd into Elden Ring's (<paramref name="common"/>). <paramref name="makePort"/> builds the
    /// converter with the given event-ID override (the maps' flag table, SpEffect rows and so on are the caller's).
    /// Returns the report line; <paramref name="rows"/> gets one line per DS3 event for the report file.
    /// </summary>
    public static string AddTo(EMEVD common, EMEVD ds3, FlagMap flags, Func<Func<long, EventPort.Kind, long?>, EventPort> makePort,
        List<string>? rows = null)
    {
        common.Events.RemoveAll(e => IsOurs(e.ID));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            common.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsOurs(BitConverter.ToUInt32(i.ArgData, 4)));

        var byId = ds3.Events.GroupBy(e => e.ID).ToDictionary(g => g.Key, g => g.First());
        var setup = Ds3Setup.SetupEvents(ds3).Select(e => e.ID).ToHashSet();
        if (VisitedMaps.Places(ds3).Count > 0)
            setup.Add(VisitedMaps.Ds3Event);
        var reachable = Reachable(ds3).Where(byId.ContainsKey).ToList();
        var porting = reachable.Where(id => !setup.Contains(id)).ToList();
        var entries = PlaceIds(porting, MaxSlots(ds3), flags);
        var ids = entries.ToDictionary(e => e.Ds3, e => e.Er);
        var setupIds = setup.Select((id, n) => (id, n)).ToDictionary(p => p.id, p => SetupPlaceholder + p.n);

        long? EventOverride(long value, EventPort.Kind kind) =>
            kind != EventPort.Kind.Event ? null
            : ids.TryGetValue(value, out var er) ? er
            : setupIds.TryGetValue(value, out var placeholder) ? placeholder
            : null;
        var port = makePort(EventOverride);
        port.Learn(ds3, common: true);

        var source = new EMEVD(EMEVD.Game.DarkSouls3);
        foreach (var root in new[] { 0L, Ds3Setup.LoadEvent })
            if (byId.TryGetValue(root, out var r))
                source.Events.Add(r);
        source.Events.AddRange(porting.Select(id => byId[id]));
        var converted = port.Convert(source, common.Format, id => id switch
        {
            0 => StartEventId,
            Ds3Setup.LoadEvent => LoadEventId,
            _ => ids[id],
        });
        EventPort.DisableCalls(converted, setupIds.Values.ToHashSet());

        // What waits after a warp never runs (the load starts common over): such events are left out.
        var afterWarp = converted.Events.Where(RunEvents.WaitsAfterWarp).Select(e => e.ID).ToHashSet();
        converted.Events.RemoveAll(e => afterWarp.Contains(e.ID));
        EventPort.DisableCalls(converted, afterWarp);

        // The two roots wait for the DS3 run, then start the rest.
        foreach (var root in converted.Events.Where(e => e.ID is StartEventId or LoadEventId))
        {
            root.Instructions.Insert(0, RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, RunEvents.Ds3RunActive));
            foreach (var p in root.Parameters)
                p.InstructionIndex++;
        }
        common.Events.AddRange(converted.Events);
        foreach (var root in new[] { StartEventId, LoadEventId })
            if (converted.Events.Any(e => e.ID == root))
                constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, root, 0u));

        var kept = converted.Events.Select(e => e.ID).ToHashSet();
        int ported = entries.Count(e => kept.Contains(e.Er));
        var dropped = entries.Where(e => !kept.Contains(e.Er) && !afterWarp.Contains(e.Er)).Select(e => e.Ds3).ToList();
        var warped = entries.Where(e => afterWarp.Contains(e.Er)).Select(e => e.Ds3).ToList();
        var unsaved = entries.Where(e => !e.SavedRange).Select(e => e.Ds3).ToList();
        if (rows is not null)
        {
            rows.Add("ds3_event\ter_event\tslots\tstatus");
            foreach (var e in entries)
                rows.Add($"{e.Ds3}\t{e.Er}\t{e.Slots}\t"
                         + (kept.Contains(e.Er) ? e.SavedRange ? "ported" : "ported (event range: own flag may not be saved)"
                            : afterWarp.Contains(e.Er) ? "left out: waits after a warp" : "left out: a line with no Elden Ring form"));
            foreach (var id in setup.Where(reachable.Contains))
                rows.Add($"{id}\t\t\t{(id == VisitedMaps.Ds3Event ? "one event per place (VisitedMaps)" : "DS3 setup event (Ds3Setup)")}");
        }
        var misses = port.Stats.Unconverted.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} x{kv.Value}");
        return $"DS3 common: {ported} of {reachable.Count} events DS3's event 0/50 start ported to common.emevd (start in a DS3 run only)"
               + (setup.Count > 0 ? $", {setup.Count(reachable.Contains)} are events of their own (new-game setup, visited maps)" : "")
               + (dropped.Count > 0 ? $"; left out (no Elden Ring form): {dropped.Count} ({string.Join(", ", dropped.Take(20))}{(dropped.Count > 20 ? ", ..." : "")})" : "")
               + (warped.Count > 0 ? $"; left out (waits after a warp): {string.Join(", ", warped)}" : "")
               + (unsaved.Count > 0 ? $"; {unsaved.Count} in the event range (slot range not placeable): {string.Join(", ", unsaved.Take(20))}" : "")
               + $"; {port.Stats.NoOps} lines no-ops"
               + (port.Stats.IdsMoved + port.Stats.IdsKept > 0 ? $", items/lots {port.Stats.IdsMoved} moved {port.Stats.IdsKept} kept" : "")
               + (misses.Any() ? $"; unconverted: {string.Join(", ", misses)}" : "");
    }
}
