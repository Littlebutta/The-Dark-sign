using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Fills a whole group of a slot's draw params with values of the port's own.</summary>
public static class MapDrawGroup
{
    /// <summary>One setting: Elden Ring's long and short name, its type and its value.</summary>
    public readonly record struct Setting(string Name, string ShortName, GPARAM.ParamType Type, object Value);

    /// <summary>
    /// Puts <paramref name="settings"/> in place of whatever the group holds, for the same value IDs and times of day as the draw
    /// params' tone curve. False, with nothing changed, when there is no such group or no tone curve to follow.
    /// </summary>
    public static bool Fill(GPARAM gparam, string group, IEnumerable<Setting> settings)
    {
        if (MapAtmosphere.Group(gparam, group) is not { } target
            || MapAtmosphere.Group(gparam, "Tone Map")?.Params.FirstOrDefault(p => p.ValueIDs.Count > 0) is not { } tone)
            return false;
        target.Params.Clear();
        foreach (var setting in settings)
        {
            var p = new GPARAM.Param(setting.Name, setting.ShortName, setting.Type) { TimeOfDay = tone.TimeOfDay is null ? null : [.. tone.TimeOfDay] };
            p.ValueIDs.AddRange(tone.ValueIDs);
            p.Values.AddRange(tone.ValueIDs.Select(_ => setting.Value));
            target.Params.Add(p);
        }
        int at = gparam.Groups.IndexOf(target);
        var ids = gparam.Unk3s.FirstOrDefault(u => u.GroupIndex == at);
        if (ids is null)
            gparam.Unk3s.Add(ids = new GPARAM.Unk3(at));
        ids.ValueIDs = [.. tone.ValueIDs];
        return true;
    }
}
