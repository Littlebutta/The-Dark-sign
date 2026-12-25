using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's enemies see as far at night as by day. Elden Ring multiplies how far they see by a rate it takes from the map's
/// MapDefaultInfoParam row, MapAiSightType (Elden Ring 2.7.2 +0x3ffa90, +0xd30080 and +0x334610; the rates are
/// GameSystemCommonParam's aiSightRate_*, 1.16):
/// <list type="bullet">
/// <item>0, the open world: by the clock, 1 from 6:00 to 20:00 and 0.5 from 20:00 to 6:00, times the weather's own rate
/// (WeatherParam aiSightRate, 0.9 and 0.8 in rain and storms);</item>
/// <item>1, the castles and cities: always 1; 2, catacombs and caves: 0.9; 3, tunnels: 0.8.</item>
/// </list>
/// Elden Ring has no row for the map numbers most DS3 maps got (m19_70, m38_10 to m38_15, m45_03 to m45_05, m11_73), so
/// those are copies of row 0 (<see cref="MapSoundPlace"/>), an open world tile's: for ten hours of the clock's day their
/// enemies noticed the player from half as far as DS3's. DS3 has no such rule, so every ported map is of type 1.
/// </summary>
public static class MapSight
{
    public const string Field = "MapAiSightType";

    /// <summary>The type whose rate is 1 at any hour and in any weather.</summary>
    public const byte Always = 1;

    /// <summary>Gives every ported map that type, and a row (a copy of row 0) where it has none. Returns the report line.</summary>
    public static string Apply(PARAM param, IEnumerable<MapSlots.Slot> slots)
    {
        var changed = new List<string>();
        int added = 0, same = 0;
        foreach (var slot in slots.Where(s => !s.Probe).DistinctBy(s => s.Er))
        {
            int id = MapSoundPlace.RowId(slot.Er);
            var row = param[id];
            if (row is null)
            {
                row = MapSoundPlace.Copy(param, param[0] ?? throw new InvalidDataException($"{MapSoundPlace.ParamName} has no row 0"), id, $"[DS3] {slot.Er}");
                param.Rows.Add(row);
                added++;
            }
            var cell = row[Field];
            if (Convert.ToInt32(cell.Value) == Always)
            {
                same++;
                continue;
            }
            cell.Value = Always;
            changed.Add(slot.Er.ToString());
        }
        param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"map sight: enemies see as far at night as by day on {changed.Count + same} ported maps; {changed.Count} went by Elden Ring's clock and weather"
               + (changed.Count > 0 ? $" ({string.Join(" ", changed)})" : "") + (added > 0 ? $"; {added} rows added" : "");
    }
}
