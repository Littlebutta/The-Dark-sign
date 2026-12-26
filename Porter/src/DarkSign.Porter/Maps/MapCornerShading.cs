using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The soft shade in corners and creases (screen space ambient occlusion). Both games draw it with the same pass and nearly
/// the same formula, and name its settings alike; the maps of both leave the group empty, so each game's shared file
/// (mapbase.gparam) decides. The slots therefore had Elden Ring's shade in DS3's rooms: 8 times as wide near by, 33 times from
/// 50 m on, and darker in deep corners (reports/corner-shading, 2026-12-24).
/// <para>
/// Read from both games' shaders and captured frames, for 8 pairs of points opposite each other round a pixel:
/// <code>
/// reach     Sample Offset * clamp(Kernel Scale Base Dist / depth, Min, Max)      in half-size pixels
/// raw       mean of ((1 - n.d1 + 1 - n.d2) / 2)^2                                 1 on a flat wall, less in a corner
/// shading   clamp(raw * AO Scale + AO Offset, 0, 1), fading out from DepthFadeStart over DepthFadeRange
/// </code>
/// So DS3's own numbers draw DS3's shade: offset 1.5 (Elden Ring 5), distance 10 kept in 0.2 to 2 (100 in 2 to 5), scale 1.2 and
/// offset 0 (1.5 and -0.25), gone by 300 m (never). How much of it each light takes is in the light sets
/// (<see cref="MapLightSets.SetLightParams"/>).
/// </para>
/// </summary>
public static class MapCornerShading
{
    public const string GroupName = "SSAO";

    /// <summary>The draw params every map of a game falls back to where its own file leaves a group empty.</summary>
    public static readonly string[] BasePaths = ["/param/drawparam/mapbase.gparam.dcx", "/param/drawparam/mapbase.gparam"];

    /// <summary>Both games' shared draw params.</summary>
    public sealed record Bases(GPARAM EldenRing, GPARAM Ds3);

    /// <summary>Reads both games' shared draw params. Null when a game has no such file.</summary>
    public static Bases? Read(GameArchives er, GameArchives ds3)
    {
        static GPARAM? Base(GameArchives game) => BasePaths.FirstOrDefault(game.Contains) is { } path ? GPARAM.Read(game.Read(path)) : null;
        return Base(er) is { } own && Base(ds3) is { } theirs ? new Bases(own, theirs) : null;
    }

    /// <summary>
    /// Gives a slot's draw params DS3's corner shading: the map's own values where its file has any, DS3's shared ones where not.
    /// The group itself (names, types, value IDs) is Elden Ring's. Returns a line for the log.
    /// </summary>
    public static string Apply(GPARAM gparam, GPARAM ds3, Bases? bases)
    {
        if (bases is null)
            return "corner shading: Elden Ring's kept, a game's mapbase.gparam wasn't found";
        MapAtmosphere.FillEmptyGroup(gparam, bases.EldenRing, GroupName);
        if (MapAtmosphere.Group(gparam, GroupName) is not { } shading || shading.Params.All(p => p.Values.Count == 0))
            return "corner shading: Elden Ring's kept, the slot's draw params have no place for it";
        var own = MapAtmosphere.Group(ds3, GroupName);
        var shared = MapAtmosphere.Group(bases.Ds3, GroupName);
        var inv = CultureInfo.InvariantCulture;
        var set = new List<string>();
        foreach (var p in shading.Params)
        {
            if ((MapLightSets.ValueOf(own, p.Name1, 0) ?? MapLightSets.ValueOf(shared, p.Name1, 0)) is not { } value)
                continue;
            int written = MapAtmosphere.SetAll(shading, p.Name1, v => v.GetType() == value.GetType() ? value : v);
            if (written > 0 && Equals(p.Values[0], value) && value is float f)
                set.Add(string.Create(inv, $"{p.Name1[(p.Name1.LastIndexOf("Ver2 ", StringComparison.Ordinal) is >= 0 and var at ? at + 5 : 0)..]} {f:0.##}"));
        }
        return set.Count == 0 ? "corner shading: Elden Ring's kept, DS3's draw params name none"
            : $"corner shading: DS3's ({string.Join(", ", set)})";
    }
}
