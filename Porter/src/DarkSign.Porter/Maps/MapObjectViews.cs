using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// How DS3's maps show the objects that stand in them. An object model is one Elden Ring asset for every map, but two
/// things about its look belong to the map:
/// <list type="bullet">
/// <item><b>The strength of its unlit surfaces</b> (sky domes, glowing windows, light shafts), which follows the DS3 map's
/// exposure (<see cref="MapUnlitLight.Scale(float?, float)"/>). Objects took the High Wall's (2.3): 1.5 times too bright in
/// Irithyll (1.52), 1.15 times in Gael's arena (2).</item>
/// <item><b>The fog row DS3 gives far scenery</b> (<see cref="MapFarFog"/>). Much of what is far away is an object: the
/// mountains and the castle seen from Irithyll (rows 6 and 8, hardly any fog, under a map row that hides 0.4 to 0.6 of them in
/// teal), the land beyond the Undead Settlement (row 12), the castle seen from the Cathedral (301). Such an object gets a
/// second asset, drawn in its row, for the map that asks for it; one model can be far scenery in several maps, with a
/// different row in each.</item>
/// </list>
/// </summary>
public static class MapObjectViews
{
    /// <summary>The look of one object asset.</summary>
    /// <param name="Name">The model, and for far scenery its map: for the log.</param>
    /// <param name="UnlitScale">The strength of its unlit surfaces.</param>
    /// <param name="Fog">The fog row DS3 gives it, for far scenery.</param>
    public sealed record View(string Name, float UnlitScale, MapFarFog.Piece? Fog = null);

    /// <summary>A DS3 map with its draw params (null when they can't be read).</summary>
    public sealed record Map(MapId Id, MSB3 Msb, GPARAM? Params);

    /// <summary>The key of a model's far scenery asset for one map in the object port's table: "o008821#m37_00_00_00".</summary>
    public static string Key(string model, MapId map) => $"{model.ToLowerInvariant()}#{map}";

    /// <summary>
    /// Every object model's view: unlit surfaces at the exposure of the map it stands in, or at the mean of its maps'
    /// when it stands in several (each placement counts once).
    /// </summary>
    public static Dictionary<string, View> Plain(IEnumerable<Map> maps)
    {
        var exposures = new Dictionary<string, (float Sum, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var map in maps)
        {
            if (MapLightScale.ExposureOf(map.Params) is not { } exposure || exposure <= 0)
                continue;
            foreach (var part in map.Msb.Parts.Objects.Where(o => !string.IsNullOrWhiteSpace(o.ModelName)))
            {
                var (sum, count) = exposures.GetValueOrDefault(part.ModelName);
                exposures[part.ModelName] = (sum + exposure, count + 1);
            }
        }
        return exposures.ToDictionary(e => e.Key.ToLowerInvariant(), e => new View(e.Key, MapUnlitLight.Scale(e.Value.Sum / e.Value.Count)), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The objects that may be far scenery in a fog row of their own, by model and map. Whether the row is worth a second
    /// asset shows when the model is read (<see cref="MapFarFog.Of"/>); a corpse in a pose is never far scenery.
    /// </summary>
    public static List<(string Model, MapId Map, View View)> Far(IEnumerable<Map> maps) =>
        maps.Where(m => m.Params is not null).SelectMany(m => MapFarFog.Pieces(m.Msb, m.Params!, m.Msb.Parts.Objects
                .Where(o => !string.IsNullOrWhiteSpace(o.ModelName) && ObjectPoses.PoseOf(o) < 0)
                .Select(o => (o.ModelName.ToLowerInvariant(), o.Gparam.FogParamID, (MSB3.Part)o)))
            .Select(p => (Model: p.Key, Map: m.Id, View: new View($"{p.Key} in {m.Id}", MapUnlitLight.Scale(MapLightScale.ExposureOf(m.Params)), p.Value))))
        .OrderBy(p => p.Model, StringComparer.Ordinal).ThenBy(p => p.Map.ToString(), StringComparer.Ordinal).ToList();

    /// <summary>For the port log: the strengths the objects' unlit surfaces are drawn at.</summary>
    public static string Summary(IEnumerable<View> views)
    {
        var scales = views.Select(v => v.UnlitScale).ToList();
        return scales.Count == 0 ? "object brightness: DS3's exposures unknown, every unlit object as on the High Wall"
            : string.Create(CultureInfo.InvariantCulture, $"object brightness: unlit surfaces of {scales.Count} models at their own maps' DS3 exposure, x{scales.Min():0.00} to x{scales.Max():0.00}");
    }
}
