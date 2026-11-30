using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The F1 menu's "Show every DS3 person" switch (DS3 run tab), for testing the people. DS3 keeps most of a map's
/// people hidden until their quest brings them there: Firelink Shrine places all of them (Yoel, Irina, Cornyx, Karla,
/// Orbeck, Greirat, Patches, Hawkwood, Anri...) and its scripts switch each on only once the player has met them
/// elsewhere, so a test save sees three or four. Devin, 2026-11-30: "For testing purposes i'd like all the NPC's to
/// be ported and in the firelink shrine (the ones that need to be) so I can test them."
/// <para>
/// While <see cref="Flag"/> is on, one event per ported map switches on every person placed there who has a DS3 talk
/// script, a few seconds after the map loads and again every 10 s (so a DS3 script that hides someone again is
/// undone). A person DS3 places in several quest versions (Irina's three, Anri's two, Patches' two) shows one: the
/// version with the lowest talk script of each group (DS3 numbers a person's versions t40026x, t40029x...).
/// Hostile versions (no talk script) stay as DS3's scripts leave them. Every map's people, not a list for Firelink.
/// </para>
/// </summary>
public static class PeopleShowAll
{
    /// <summary>On while the F1 switch is on (kept in the save, in the run's flag block).</summary>
    public const uint Flag = RunEvents.FlagBlock + 110;
    public const int MaxMaps = 64;
    public static uint EventId(int index) => RunEvents.FlagBlock + 3500 + (uint)index;
    public static bool IsShowEvent(long id) => id >= RunEvents.FlagBlock + 3500 && id < RunEvents.FlagBlock + 3500 + MaxMaps;

    /// <summary>The entities of a built map the switch shows: one per person with a DS3 talk script.</summary>
    public static List<uint> Entities(MSBE msb) =>
        msb.Parts.Enemies
            .Where(e => e.EntityID > 0 && TalkPort.IsOurs(e.TalkID))
            .GroupBy(e => e.TalkID % 1_000_000 / 10)
            .Select(g => (uint)g.OrderBy(e => e.TalkID).ThenBy(e => e.EntityID).First().EntityID)
            .Order()
            .ToList();

    /// <summary>Adds (or replaces) the switch's events in common.emevd; returns how many people each map shows.</summary>
    public static string AddEvents(EMEVD common, IReadOnlyList<(MapId Map, List<uint> Entities)> maps)
    {
        common.Events.RemoveAll(e => IsShowEvent(e.ID));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
        {
            constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default);
            common.Events.Insert(0, constructor);
        }
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsShowEvent(BitConverter.ToUInt32(i.ArgData, 4)));
        var shown = new List<string>();
        int index = 0;
        foreach (var (m, entities) in maps)
        {
            if (entities.Count == 0)
                continue;
            if (index >= MaxMaps)
                break;
            var e = new EMEVD.Event(EventId(index), EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.Add(RunEvents.Make(3, 0, (sbyte)0, (byte)1, (byte)0, Flag));                                    // IF the switch is on
            e.Instructions.Add(RunEvents.Make(3, 30, (sbyte)0, (byte)m.Area, (byte)m.Block, (byte)m.Region, (byte)m.Index)); // and the map is loaded
            e.Instructions.Add(RunEvents.Make(1001, 0, 3f));                                                                // after DS3's own load events
            foreach (var entity in entities)
                e.Instructions.Add(RunEvents.Make(2004, 5, entity, (byte)1));                                              // Change Character Enable State: on
            e.Instructions.Add(RunEvents.Make(1001, 0, 10f));
            e.Instructions.Add(RunEvents.Make(1000, 4, (byte)1));                                                          // end and restart
            common.Events.Add(e);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, EventId(index), 0u));
            shown.Add($"{m} {entities.Count}");
            index++;
        }
        return $"F1 'Show every DS3 person' (flag {Flag}): {string.Join(", ", shown)}";
    }

    /// <summary>The maps' entities from the built map files (maps with no built file are left out).</summary>
    public static List<(MapId Map, List<uint> Entities)> FromBuilt(PorterContext ctx, IEnumerable<MapId> maps)
    {
        var list = new List<(MapId, List<uint>)>();
        foreach (var map in maps.Distinct().OrderBy(m => m.ToString(), StringComparer.Ordinal))
        {
            var path = ctx.ModPath("map", "mapstudio", $"{map}.msb.dcx");
            if (File.Exists(path))
                list.Add((map, Entities(MSBE.Read(path))));
        }
        return list;
    }
}
