using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's height fog as fog boxes of Elden Ring's, the closer stand-in of the two (<see cref="Ds3HeightFog"/> is the other).
/// <para>
/// A map can have fog boxes: placed in the world by a file beside its layout (.fvb, <see cref="MapFogVolumes"/>), drawn over
/// the finished fog with a colour, density and fade of their own, which the draw params' FogVolume group gives by a number (the
/// box names it). Draw params change from place to place, so one box can be thick in one place and absent in the next, as DS3's
/// height fog is. Against a layer of the normal fog a box has DS3's second colour, starts at the eye and has no end.
/// </para>
/// <para>
/// <b>What the shader does</b> (GXFogVolume, read by the PC loop 2026-12-24, reports/fog5/ER-height-terms.md on
/// claude/blue-shade-ab-reports): density = Intensity * E * (noise + Offset), E the edge fade: 0 at a face, 1 from EdgeFadeDistance
/// inwards. The noise is within -1..1 round 0, so an Offset of <see cref="Evenly"/> with the intensity taken down by as much leaves
/// it 1% to say. With a fade as deep as DS3's own, the density grows from the top as DS3's amount does.
/// </para>
/// <para>
/// UNPROVEN, for one try in game (map-diag mist): that the game reads a box file of a map it ships none for; that Light
/// Overwrite lets the row's AmbientColor through as the box's colour, read as SkyColor is; and how far the ray is followed
/// (<see cref="Steps"/> of <see cref="StepLength"/> m).
/// </para>
/// </summary>
public static class Ds3FogBoxes
{
    /// <summary>The first number of the port's rows in the FogVolume group; Elden Ring's own stay under 200.</summary>
    public const int FirstRow = 910;

    /// <summary>Draw params with FogVolume rows, for hosts without any (the Caelid colosseum, m45_01, has the group but no row).</summary>
    public static readonly MapId RowsFrom = MapId.Parse("m45_00_00_00");

    /// <summary>PerlinNoise Offset: the even part of the density, in amplitudes of the noise.</summary>
    public const float Evenly = 100;

    /// <summary>How the ray is followed through a box.</summary>
    public const int Steps = 64;

    /// <inheritdoc cref="Steps"/>
    public const float StepLength = 4;

    /// <summary>How far past the map a box reaches to the sides, on top of its fade.</summary>
    public const float Margin = 100;

    /// <summary>The furthest a box reaches from where anyone stands, and under its top: some layouts hold pieces kilometres out,
    /// and a box is drawn by its far faces, which must not lie beyond what the camera draws.</summary>
    public const float Reach = 1000;

    /// <summary>A box's air at one place.</summary>
    /// <param name="Density">Per metre, further than <paramref name="Fade"/> under the top.</param>
    /// <param name="Fade">Metres from the top to the full density.</param>
    /// <param name="Light">Its colour and strength as written (<see cref="Ds3Fog.Light(Vector4, float, float, float)"/>).</param>
    public readonly record struct Air(float Density, float Fade, Vector4 Light)
    {
        /// <summary>The share a box with its top at <paramref name="top"/> lets through of a view.</summary>
        public double Through(double top, double eyeY, double y, double distance)
        {
            double from = Math.Max(0, top - eyeY), to = Math.Max(0, top - y), climb = Math.Abs(y - eyeY) / distance;
            double sum = Math.Abs(y - eyeY) < 1e-3 ? Math.Min(1, from / Fade) * distance : Math.Abs(Down(to) - Down(from)) / climb;
            return Math.Exp(-Density * sum);
        }

        /// <summary>The shares of the full density summed up from the top to a depth.</summary>
        private double Down(double depth) => depth < Fade ? depth * depth / (2 * Fade) : depth - Fade / 2;
    }

    /// <summary>A box: everything of the played map under a height.</summary>
    public readonly record struct Box(int Row, Vector3 Centre, Vector3 Half)
    {
        public float Top => Centre.Y + Half.Y;
    }

    /// <summary>What a place gets.</summary>
    public readonly record struct Result(Air? Air, float Top, string? Note, Ds3HeightFog.Gap Without = default, Ds3HeightFog.Gap With = default)
    {
        /// <summary>The row of a box here: this place's air if it is its box, else none.</summary>
        internal Dictionary<string, object> In(Box box) => Values(Air is not null && Top == box.Top ? Air : null);
    }

    private static readonly float[] Densities = [0.3f, 0.5f, 0.7f, 1, 1.4f, 2, 3, 4], Fades = [0.1f, 0.3f, 0.6f, 1];

    /// <summary>The air of a place with these DS3 draw params, found as the layer is (<see cref="Ds3HeightFog.Fit"/>).</summary>
    public static Result For(Ds3HeightFog.Places places, int place, GPARAM ds3)
    {
        var group = MapAtmosphere.Group(ds3, "Fog");
        if (Ds3Fog.Read(group) is not { } row || Ds3Fog.ReadHeight(group) is not { } height)
            return default;
        var (exposure, filmic) = Ds3Fog.ToneOf(ds3);
        return Fit(places, places.Eyes.GetValueOrDefault(place) ?? [], row, height, exposure, filmic);
    }

    public static Result Fit(Ds3HeightFog.Places places, IReadOnlyList<Vector3> eyes, Ds3Fog.Row row, Ds3Fog.HeightRow height, float exposure, float filmicContrast)
    {
        var mist = Ds3Fog.Height(height, places.MapHeight);
        var (measure, of, gone) = Ds3HeightFog.Look(places, eyes, row, height, mist, exposure, filmicContrast);
        if (measure is null)
            return new(null, mist.Offset, gone.InDs3 ? gone.Note : null);
        float deep = -1 / mist.Slope;
        var shown = Ds3Fog.Target(height.Colour, row.Contrast, (float)Ds3Fog.MedianLight(exposure, filmicContrast));
        var written = Ds3Fog.Light(height.Colour, row.Contrast, exposure, filmicContrast);
        var without = measure.Of(null);
        (Air Air, Ds3HeightFog.Gap Gap)? best = null;
        foreach (float d in Densities)
            foreach (float f in Fades)
            {
                var air = new Air(d * mist.Strength / deep, f * deep, written);
                var gap = measure.Over((eye, seen, distance) => air.Through(mist.Offset, eye, seen, distance), shown);
                if (best is null || gap.All < best.Value.Gap.All)
                    best = (air, gap);
            }
        var (chosen, with) = best!.Value;
        string gaps = measure.Compare(without, with);
        return Ds3HeightFog.Better(without, with)
            ? new(chosen, mist.Offset, string.Create(CultureInfo.InvariantCulture, $"{of} -> a fog box of {chosen.Density:0.#####} per metre, full {chosen.Fade:0} m under its top, lit {chosen.Light.X:0.00} {chosen.Light.Y:0.00} {chosen.Light.Z:0.00} at {chosen.Light.W:0.###}; {gaps}"), without, with)
            : new(null, mist.Offset, $"{of}; no fog box comes closer: {gaps}", without, with);
    }

    /// <summary>The boxes of a map: one for each height that a place's mist starts at. All reach past the map and under it, up to
    /// <see cref="Reach"/>.</summary>
    public static List<Box> Boxes(Ds3HeightFog.Places places, IEnumerable<Result> results)
    {
        var (min, max) = places.Bounds;
        var stand = places.Eyes.Values.SelectMany(e => e).DefaultIfEmpty((min + max) / 2).ToList();
        min = Vector3.Max(min, stand.Aggregate(Vector3.Min) - new Vector3(Reach));
        max = Vector3.Min(max, stand.Aggregate(Vector3.Max) + new Vector3(Reach));
        return results.Where(r => r.Air is not null).GroupBy(r => r.Top).OrderByDescending(g => g.Key).Select((g, i) =>
        {
            // The other faces fade too: they lie a fade further out than what is seen through the box.
            float fade = g.Max(r => r.Air!.Value.Fade) + Margin, bottom = Math.Clamp(min.Y, g.Key - Reach, g.Key) - fade;
            return new Box(FirstRow + i, new((min.X + max.X) / 2, (g.Key + bottom) / 2, (min.Z + max.Z) / 2), new((max.X - min.X) / 2 + fade, (g.Key - bottom) / 2, (max.Z - min.Z) / 2 + fade));
        }).ToList();
    }

    /// <summary>The FogVolume values of a row: thin air for a place whose mist isn't this box's.</summary>
    internal static Dictionary<string, object> Values(Air? air) => new(StringComparer.Ordinal)
    {
        ["DrawArea NearFadeMinDistance"] = 0f, ["DrawArea NearFadeMaxDistance"] = 0.1f,
        ["DrawArea EdgeFadeDistance"] = air?.Fade ?? 10f, ["DrawArea EdgeFadeExponent"] = 1f,
        ["DrawArea HeightFallOff"] = 0f, ["DrawArea FadeDistanceForHeightMap"] = 0f,
        // Beyond 0 it would go into the normal fog's grid, in the normal fog's colour.
        ["DrawArea MaxInjectingDepth"] = 0f,
        ["RayMarching MaxSampleCount"] = Steps, ["RayMarching SteppingDistance"] = StepLength,
        ["RayMarching SuspendedTransmittance"] = 0.005f,
        ["Light Overwrite"] = true,
        ["Light DirectionalLightColor"] = new Vector4(1, 1, 1, 0), ["Light DirectionalLightOppositeColor"] = new Vector4(1, 1, 1, 0),
        ["Light AmbientColor"] = air?.Light ?? new Vector4(0, 0, 0, 0),
        ["Light ShadowingIntensity"] = 0f, ["Light AttenuationIntensity"] = 0f,
        ["Density Intensity"] = (air?.Density ?? 0) / Evenly,
        ["PerlinNoise Frequency"] = 0f, ["PerlinNoise Gain"] = 0f, ["PerlinNoise Offset"] = Evenly,
        ["Scroll Speed-x"] = 0f, ["Scroll Speed-y"] = 0f, ["Scroll Speed-z"] = 0f,
    };

    /// <summary>
    /// Adds rows to the FogVolume group. What a row doesn't say comes from the group's first row. Returns what is wrong, null when
    /// all went in.
    /// </summary>
    /// <param name="rows">Draw params with FogVolume rows, for a host whose group is empty (<see cref="RowsFrom"/>).</param>
    internal static string? WriteRows(GPARAM gparam, GPARAM rows, IReadOnlyList<(int Id, Dictionary<string, object> Values)> add)
    {
        MapAtmosphere.FillEmptyGroup(gparam, rows, "FogVolume");
        if (MapAtmosphere.Group(gparam, "FogVolume") is not { } group || group.Params.Any(p => p.Values.Count == 0))
            return "the host has no FogVolume settings";
        const string prefix = "FogVolume ";
        var missing = Values(null).Keys.Where(k => group.Params.All(p => p.Name1 != prefix + k)).ToList();
        if (missing.Count > 0)
            return "the host's FogVolume lacks " + string.Join(", ", missing);
        var ids = group.Params.SelectMany(p => p.ValueIDs).ToHashSet();
        if (add.FirstOrDefault(a => ids.Contains(a.Id)) is { Values: not null } taken)
            return $"the host has a FogVolume row {taken.Id} of its own";
        // One comment per row of the first param, where the file has them.
        bool comments = group.Comments.Count == group.Params[0].Values.Count;
        foreach (var (id, values) in add)
        {
            // After every row with a lower number, so they stay in order.
            foreach (var p in group.Params)
            {
                int at = p.ValueIDs.FindIndex(i => i > id) is >= 0 and var next ? next : p.ValueIDs.Count;
                var own = p.Values[0];
                float? time = p.TimeOfDay is { Count: > 0 } times ? times[0] : null;
                if (comments && p == group.Params[0])
                    group.Comments.Insert(at, "DS3 height fog");
                p.Values.Insert(at, values.TryGetValue(p.Name1.StartsWith(prefix, StringComparison.Ordinal) ? p.Name1[prefix.Length..] : p.Name1, out var v) ? As(v, own) : own);
                p.ValueIDs.Insert(at, id);
                if (time is { } t)
                    p.TimeOfDay!.Insert(at, t);
            }
            ids.Add(id);
        }
        int index = gparam.Groups.IndexOf(group);
        foreach (var u in gparam.Unk3s.Where(u => u.GroupIndex == index))
            u.ValueIDs = [.. ids.Order()];
        return null;
    }

    /// <summary>A value in the type the file has for it.</summary>
    private static object As(object value, object own) => own switch
    {
        float => Convert.ToSingle(value, CultureInfo.InvariantCulture),
        int => Convert.ToInt32(value, CultureInfo.InvariantCulture),
        uint => Convert.ToUInt32(value, CultureInfo.InvariantCulture),
        short => Convert.ToInt16(value, CultureInfo.InvariantCulture),
        byte => Convert.ToByte(value, CultureInfo.InvariantCulture),
        sbyte => Convert.ToSByte(value, CultureInfo.InvariantCulture),
        bool => Convert.ToBoolean(value, CultureInfo.InvariantCulture),
        _ => own.GetType() == value.GetType() ? value : throw new InvalidDataException($"a FogVolume value of type {own.GetType().Name}, not {value.GetType().Name}"),
    };
}
