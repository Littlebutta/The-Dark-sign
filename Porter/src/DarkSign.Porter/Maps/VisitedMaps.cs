using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's "has been to this map" flags. DS3's common event 130 is started once per place (20 of them: its map, the floor
/// the player must stand on, for Cemetery of Ash its state) and does nothing but end when the player gets there: its own
/// flag, 130 plus the slot, is what the rest of the game asks. 131 is the High Wall, 133 the Road of Sacrifices, 136 the
/// Catacombs, 138 Irithyll, 140 the dungeon, 148 the Dreg Heap; Yoel, Anri, Siegward, Karla, Patches and others move on
/// by them.
/// <para>The event itself can't be carried: the map state it asks for is handed to it, and its 20 slots' flags have
/// numbers of their own in the flag table, not a row of 20. It used to be left out, so none of the flags but 131
/// (<see cref="Ds3Setup.EngineRules"/>) ever turned on. Here every place gets an event of its own with its values
/// written in, converted like any DS3 event, which sets the flag by name.</para>
/// </summary>
public static class VisitedMaps
{
    /// <summary>DS3's common event; its slots' flags are this plus the slot.</summary>
    public const long Ds3Event = 130;
    public const uint FirstEventId = RunEvents.FlagBlock + 3920;
    public const int MaxPlaces = 30;

    /// <param name="Ceremony">The state the map must be in, asked for only in Cemetery of Ash (as DS3 does).</param>
    public sealed record Place(int Slot, byte Area, byte Block, int Floor, short Ceremony)
    {
        public long Flag => Ds3Event + Slot;
        private const byte StatesArea = 40;

        /// <summary>The place's event as DS3 would write it without passed-in values.</summary>
        /// <param name="askState">False leaves the map's state out, for a port in which the map only ever has its first one.</param>
        public EMEVD.Event Event(long id, bool askState = true)
        {
            var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
            e.Instructions.Add(new EMEVD.Instruction(1003, 2, [(byte)0, (byte)1, (byte)0, (uint)Flag]));       // END IF Event Flag (on)
            e.Instructions.Add(new EMEVD.Instruction(3, 8, [(sbyte)1, (byte)1, Area, Block]));                  // IF Player In Map (AND 1)
            e.Instructions.Add(new EMEVD.Instruction(11, 2, [(sbyte)1, Floor]));                                // IF Player Standing On Hit (AND 1)
            if (askState && Area == StatesArea)
                e.Instructions.Add(new EMEVD.Instruction(3, 28, [(sbyte)1, (byte)1, Area, Block, (int)Ceremony])); // IF Map Ceremony State (AND 1)
            e.Instructions.Add(new EMEVD.Instruction(0, 0, [(sbyte)0, (byte)1, (sbyte)1]));                     // IF Condition Group (MAIN, AND 1)
            e.Instructions.Add(new EMEVD.Instruction(2003, 2, [(uint)Flag, (byte)1]));                          // Set Event Flag (on)
            return e;
        }
    }

    /// <summary>
    /// The places DS3's event 0 starts event 130 for: slot, event, then the passed values (area and block at 0 and 1, the
    /// floor's entity at 4, the state at 8). Empty when event 130 isn't the event described above.
    /// </summary>
    public static List<Place> Places(EMEVD ds3Common)
    {
        var target = ds3Common.Events.FirstOrDefault(e => e.ID == Ds3Event);
        if (target is null || !target.Instructions.Any(i => i.Bank == 11 && i.ID == 2) || !target.Instructions.Any(i => i.Bank == 3 && i.ID == 28))
            return [];
        return ds3Common.Events.Where(e => e.ID == 0).SelectMany(e => e.Instructions)
            .Where(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 20 && BitConverter.ToUInt32(i.ArgData, 4) == Ds3Event)
            .Select(i => new Place(BitConverter.ToInt32(i.ArgData, 0), i.ArgData[8], i.ArgData[9], BitConverter.ToInt32(i.ArgData, 12), BitConverter.ToInt16(i.ArgData, 16)))
            .OrderBy(p => p.Slot).ToList();
    }

    /// <summary>Adds (or replaces) the places' events in Elden Ring's common.emevd, started from event 0. Returns the report line.</summary>
    public static string AddTo(EMEVD common, EMEVD ds3Common, EventPort port)
    {
        bool Ours(long id) => id >= FirstEventId && id < FirstEventId + MaxPlaces;
        common.Events.RemoveAll(e => Ours(e.ID));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0) ?? throw new InvalidDataException("common.emevd has no event 0");
        constructor.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && Ours(BitConverter.ToUInt32(i.ArgData, 4)));
        var places = Places(ds3Common);
        if (places.Count == 0)
            return $"visited maps: DS3's common event {Ds3Event} is not the one expected; its flags stay off";
        int added = 0;
        var left = new List<string>();
        foreach (var place in places)
        {
            uint id = FirstEventId + (uint)added;
            EMEVD.Event? Convert(bool askState)
            {
                var source = new EMEVD(EMEVD.Game.DarkSouls3);
                source.Events.Add(place.Event(id, askState));
                return port.Convert(source, common.Format, _ => id).Events.FirstOrDefault() is { } e && !e.Instructions.Any(EventPort.IsNoOp) ? e : null;
            }
            // A state line converts only for a map whose states switch in this port (MapStates); without that the map
            // is always in its first one.
            if (added >= MaxPlaces || (Convert(true) ?? (place.Ceremony == 0 ? Convert(false) : null)) is not { } converted)
            {
                left.Add($"{place.Flag} (m{place.Area}_{place.Block:D2})");
                continue;
            }
            common.Events.Add(converted);
            constructor.Instructions.Add(RunEvents.Make(2000, 0, 0, id, 0u));
            added++;
        }
        return $"visited maps: {added} of {places.Count} \"has been there\" flags ({Ds3Event} and up) turn on as the player gets there"
               + (left.Count > 0 ? $"; not converted: {string.Join(", ", left)}" : "");
    }
}
