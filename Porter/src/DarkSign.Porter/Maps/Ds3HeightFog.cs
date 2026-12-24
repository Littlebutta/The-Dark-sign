using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's height fog, the mist that fills its pits and chasms, as a layer of Elden Ring's fog.
/// <para>
/// <b>DS3</b> covers whatever lies below a height by a share that grows evenly with depth, however near it is
/// (<see cref="Ds3Fog.HeightCurve"/>), in a colour of its own. <b>Elden Ring's</b> fog has one height term, a density
/// (GXVolumetricFog, reports/ds3-shaders on claude/blue-shade-ab-reports):
/// <code>
/// density / 2 * exp(-falloff * h)              above the offset (h over 0)
/// density / 2 * (2 - exp(-falloff * |h|))      below it
/// </code>
/// With a steep falloff that is an even layer: <c>density</c> per metre below the offset, next to nothing above. How much it hides
/// depends on the way through it, so on where the view comes from, which DS3's does not. No one density is right for every
/// view: straight down a pit the way is as long as the pit is deep, across a valley it is many times that.
/// </para>
/// <para>
/// <b>The rule.</b> For each place, the layer whose picture comes closest to DS3's own formula over that place's views
/// (<see cref="Fit"/>): from where the map's enemies, people and bonfires stand on that place's floors, to the map's
/// pieces, objects and enemies. Nothing is fitted to a screenshot. A layer that doesn't bring the views into the mist
/// clearly closer to DS3, or that costs the others more than that, is not written.
/// </para>
/// <para>
/// <b>What it can't do.</b> It has the distance fog's colour, start and end (a view past the end has the mist up to there), and
/// it can't fill what lies above a height (the Painted World's cliff tops, tower tops): those rows stay out.
/// Walls between the eye and the piece are not looked at.
/// </para>
/// </summary>
public static class Ds3HeightFog
{
    /// <summary>What the shader gets of the draw param "HeightFogDensity Scale": half (the port's frame captures, 2026-12-24).
    /// A layer's <see cref="Layer.Density"/> is the value written, which is also the density deep in the layer.</summary>
    public const float DensityArrives = 0.5f;

    /// <summary>Elden Ring's height term, as written.</summary>
    /// <param name="Density">Per metre, well below the offset.</param>
    /// <param name="Falloff">How fast it fades above the offset, per metre.</param>
    public readonly record struct Layer(float Density, float Falloff, float Offset)
    {
        /// <summary>The density at a height, per metre.</summary>
        public double At(double y)
        {
            double h = y - Offset;
            return Density * DensityArrives * (h >= 0 ? Math.Exp(-Falloff * h) : 2 - Math.Exp(Falloff * h));
        }

        /// <summary>The density summed along a straight view from one height to another, over its part from
        /// <paramref name="start"/> to <paramref name="end"/> metres.</summary>
        public double Along(double eyeY, double y, double distance, double start, double end)
        {
            (start, end) = (Math.Clamp(start, 0, distance), Math.Clamp(end, 0, distance));
            if (end <= start)
                return 0;
            double climb = (y - eyeY) / distance, from = eyeY + climb * start, to = eyeY + climb * end;
            return Math.Abs(to - from) < 1e-3 ? At((from + to) / 2) * (end - start) : (Below(to) - Below(from)) / climb;
        }

        /// <summary>The density summed upwards from the offset.</summary>
        private double Below(double y)
        {
            double h = y - Offset;
            return Density * DensityArrives * (h >= 0 ? (1 - Math.Exp(-Falloff * h)) / Falloff : 2 * h + (1 - Math.Exp(Falloff * h)) / Falloff);
        }
    }

    /// <summary>What Elden Ring's fog hides of something at a distance and height: the distance fog and the layer together.</summary>
    public static double Hidden(Ds3Fog.ErFog fog, Layer? layer, double eyeY, double y, double distance) =>
        1 - Math.Exp(-fog.Density * Math.Clamp(distance - fog.Start, 0, fog.End - fog.Start) - (layer?.Along(eyeY, y, distance, fog.Start, fog.End) ?? 0));

    /// <summary>A view: from an eye to something, in the layout's space.</summary>
    public readonly record struct View(Vector3 Eye, Vector3 Seen)
    {
        public float Distance => Vector3.Distance(Eye, Seen);
        /// <summary>DS3 measures its distance fog on the ground plan.</summary>
        public float Across => new Vector2(Seen.X - Eye.X, Seen.Z - Eye.Z).Length();
    }

    /// <summary>A map's places: where the player can stand in each, and what there is to see.</summary>
    /// <param name="Eyes">Eye positions by place, 0 for the map's own file.</param>
    public sealed record Places(IReadOnlyDictionary<int, List<Vector3>> Eyes, List<Vector3> Seen, float MapHeight)
    {
        /// <summary>The corners of the played map: everything placed but scenery with a fog row of its own (<see cref="MapFarFog"/>).</summary>
        public (Vector3 Min, Vector3 Max) Bounds { get; init; }

        /// <summary>The player's eyes over the ground.</summary>
        public const float EyeHeight = 1.7f;

        /// <summary>From a DS3 layout: enemies, people and bonfires (all enemy parts) stand on a collision that names its place
        /// (<see cref="MapAtmosphere.SceneSubs"/>, the last one, as the port names it).</summary>
        public static Places Of(MSB3 ds3Msb)
        {
            var place = ds3Msb.Parts.Collisions.GroupBy(c => c.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => MapAtmosphere.SceneSubs(g.First()).LastOrDefault(), StringComparer.Ordinal);
            var eyes = new Dictionary<int, List<Vector3>>();
            foreach (var enemy in ds3Msb.Parts.Enemies.Where(e => e.Position != Vector3.Zero))
            {
                int at = enemy.CollisionName is { } floor ? place.GetValueOrDefault(floor) : 0;
                if (!eyes.TryGetValue(at, out var list))
                    eyes[at] = list = [];
                list.Add(enemy.Position + new Vector3(0, EyeHeight, 0));
            }
            // A piece modelled in the map's own space stands at the origin, which says nothing of where it is.
            var seen = ds3Msb.Parts.MapPieces.Cast<MSB3.Part>().Concat(ds3Msb.Parts.Objects).Concat(ds3Msb.Parts.Enemies)
                .Select(p => p.Position).Where(p => p.LengthSquared() > 1).ToList();
            var near = ds3Msb.Parts.MapPieces.Where(p => p.Gparam.FogParamID <= 0).Cast<MSB3.Part>().Concat(ds3Msb.Parts.Objects.Where(o => o.Gparam.FogParamID <= 0)).Concat(ds3Msb.Parts.Enemies)
                .Select(p => p.Position).Where(p => p.LengthSquared() > 1).DefaultIfEmpty(Vector3.Zero).ToList();
            return new Places(eyes, seen, MapNavmesh.MapOffset(ds3Msb)?.Translation.Y ?? 0) { Bounds = (near.Aggregate(Vector3.Min), near.Aggregate(Vector3.Max)) };
        }

        /// <summary>Up to <see cref="Views"/> views of a place, evenly drawn and the same every time, 3 to 400 m long.</summary>
        public List<View> From(IReadOnlyList<Vector3> eyes)
        {
            var views = new List<View>();
            if (eyes.Count == 0 || Seen.Count == 0)
                return views;
            var random = new Random(1);
            for (int i = 0; i < Views * 20 && views.Count < Views; i++)
                if (new View(eyes[random.Next(eyes.Count)], Seen[random.Next(Seen.Count)]) is { Distance: >= 3 and <= 400 } view)
                    views.Add(view);
            return views;
        }
    }

    /// <summary>How many views a place's layer is worked out on.</summary>
    public const int Views = 3000;

    /// <summary>DS3 hiding this much of the ground a spot stands on would show the player nothing: the spot belongs to a place of
    /// its own, not to this file.</summary>
    public const float Blind = 0.9f;

    /// <summary>The share of DS3's height fog from which a view counts as one into the mist.</summary>
    public const float InMist = 0.05f;

    /// <summary>The least gain on the views into the mist: their distance from DS3 must fall by this share.</summary>
    public const double Worth = 0.1;

    /// <summary>What was tried: the density as a multiple of DS3's slope times its strength, the falloff as a multiple of the
    /// slope (0: <see cref="Steep"/>), and how far below DS3's height the layer starts, in shares of the way to its full fog.</summary>
    private static readonly float[] Densities = [0.2f, 0.35f, 0.5f, 0.7f, 1, 1.4f], Falloffs = [4, 20, 0], Lowered = [0, 0.15f, 0.3f];

    /// <summary>A layer with a sharp top: it fades within a metre or two.</summary>
    public const float Steep = 1;

    /// <summary>The mean distance from DS3's picture, in steps of 255: over all views, those into DS3's mist, and the rest.</summary>
    public readonly record struct Gap(double All, double Mist, double Clear);

    /// <summary>The layer for a place and why, or no layer and why not.</summary>
    /// <param name="InDs3">Whether DS3 has a height fog there at all.</param>
    public readonly record struct Result(Layer? Layer, string Note, Gap Without = default, Gap With = default, bool InDs3 = true);

    /// <summary>Writes a place's layer into Elden Ring draw params that have DS3's distance fog already (<see cref="Ds3Fog.Apply"/>).
    /// Returns a note for the log, null when DS3 has no height fog there.</summary>
    public static string? Apply(GPARAM gparam, GPARAM ds3, Places places, int place)
    {
        var result = For(places, place, ds3);
        string? failed = result.Layer is { } layer && !Write(gparam, layer) ? "; NOT WRITTEN: the host's fog has no height settings, or none to count from the world's zero" : null;
        return result.InDs3 ? result.Note + failed : null;
    }

    /// <summary>
    /// Writes a layer into Elden Ring draw params, in every row. False, and nothing written, when the host's fog lacks one of the
    /// settings.
    /// <para>
    /// <b>The height it counts from.</b> At HeightFogReferenceModeRate 1, as every host and every Elden Ring map looked at has it,
    /// the shader's height is the point's over the CAMERA less the offset (three frames of the port, reports/fog5): a layer
    /// "below -215" would hang 215 m under the player and never show. At 0 it should be the world's height. UNPROVEN: no frame at 0
    /// was seen yet (job FOG5, step 3).
    /// </para>
    /// </summary>
    public static bool Write(GPARAM gparam, Layer layer)
    {
        (string Name, float Value)[] values = [("Density Scale", layer.Density), ("Distribution", layer.Falloff), ("Offset", layer.Offset), ("ReferenceOffset", layer.Offset), ("ReferenceModeRate", 0)];
        if (MapAtmosphere.Group(gparam, "VolumetricFog") is not { } fog || !values.All(v => MapAtmosphere.Value<float>(fog, Param(v.Name)) is not null))
            return false;
        foreach (var (name, value) in values)
            MapAtmosphere.SetAll(fog, Param(name), _ => value);
        return true;

        static string Param(string name) => "VolumetricFog Global HeightFog" + name;
    }

    private static readonly Result None = new(null, "height fog: none in DS3", InDs3: false);

    /// <summary>The layer of a place (<paramref name="place"/>, 0 for the map's own file) with these DS3 draw params.</summary>
    public static Result For(Places places, int place, GPARAM ds3)
    {
        var group = MapAtmosphere.Group(ds3, "Fog");
        if (Ds3Fog.Read(group) is not { } row || Ds3Fog.ReadHeight(group) is not { } height)
            return None;
        var (exposure, filmic) = Ds3Fog.ToneOf(ds3);
        return Fit(places, places.Eyes.GetValueOrDefault(place) ?? [], row, height, exposure, filmic);
    }

    public static Result Fit(Places places, IReadOnlyList<Vector3> eyes, Ds3Fog.Row row, Ds3Fog.HeightRow height, float exposure, float filmicContrast)
    {
        var inv = CultureInfo.InvariantCulture;
        var mist = Ds3Fog.Height(height, places.MapHeight);
        var (measure, of, gone) = Look(places, eyes, row, height, mist, exposure, filmicContrast);
        if (measure is null)
            return gone;
        var without = measure.Of(null);
        (Layer Layer, Gap Gap)? best = null;
        foreach (float d in Densities)
            foreach (float f in Falloffs)
                foreach (float low in Lowered)
                {
                    var layer = new Layer(d * -mist.Slope * mist.Strength, f > 0 ? f * -mist.Slope : Steep, mist.Offset + low / mist.Slope);
                    var gap = measure.Of(layer);
                    if (best is null || gap.All < best.Value.Gap.All)
                        best = (layer, gap);
                }
        var (chosen, with) = best!.Value;
        string gaps = measure.Compare(without, with);
        if (!Better(without, with))
            return new(null, $"{of}; no layer of Elden Ring's comes closer: {gaps}", without, with);
        return new(chosen, string.Create(inv, $"{of} -> a layer of {chosen.Density:0.#####} per metre below {chosen.Offset:0.#} m, fading by {chosen.Falloff:0.###} per metre above; {gaps}"), without, with);
    }

    /// <summary>Whether a stand-in for DS3's mist is worth writing.</summary>
    internal static bool Better(Gap without, Gap with) => with.All < without.All && with.Mist <= without.Mist * (1 - Worth);

    /// <summary>The views that DS3's height fog is matched over at a place, or null with the reason why there is nothing to match.
    /// <c>Of</c> says what DS3 has, for the log.</summary>
    internal static (Measure? Measure, string Of, Result Gone) Look(Places places, IReadOnlyList<Vector3> eyes, Ds3Fog.Row row, Ds3Fog.HeightRow height, Ds3Fog.HeightCurve mist, float exposure, float filmicContrast)
    {
        var inv = CultureInfo.InvariantCulture;
        if (mist.Strength < InMist || mist.Slope == 0)
            return (null, "", None);
        string of = string.Create(inv, $"height fog: DS3 hides {mist.Strength:0.##} from {mist.Offset:0} to {mist.Offset + 1 / mist.Slope:0} m");
        if (mist.Slope > 0)
            return Left(", upwards; left out");
        var standing = eyes.Where(e => mist.Amount(e.Y - Places.EyeHeight) < Blind).ToList();
        if (standing.Count * 2 <= eyes.Count)
            return Left(eyes.Count == 0 ? "; no spot stands in this place, left out"
                : string.Create(inv, $"; {eyes.Count - standing.Count} of {eyes.Count} spots would see nothing at all in it, so they belong to other places; left out"));
        var views = places.From(standing);
        if (!views.Any(v => mist.Amount(v.Seen.Y) > InMist))
            return Left(", below everything there is to see; left out");
        return (new Measure(views, standing.Count, row, height, mist, Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(row)), exposure, filmicContrast), of, default);

        (Measure?, string, Result) Left(string why) => (null, of, new Result(null, of + why));
    }

    /// <summary>How far a stand-in's picture is from DS3's over a place's views, in what the screen shows.</summary>
    internal sealed class Measure
    {
        private readonly int _spots;
        private readonly (double Eye, double Seen, double Distance, double Weight, bool Mist, double[] Want)[] _views;
        private readonly double[] _scenes;
        private readonly double _fogLight;
        private readonly Ds3Fog.ErFog _fog;
        private readonly Func<double, double> _screen;

        public Measure(List<View> views, int spots, Ds3Fog.Row row, Ds3Fog.HeightRow height, Ds3Fog.HeightCurve mist, Ds3Fog.ErFog fog, float exposure, float filmicContrast)
        {
            // Dark, median and bright things to see: one brightness could be as bright as the fog and hide what is wrong.
            double median = Ds3Fog.MedianLight(exposure, filmicContrast);
            _scenes = [median / 4, median, median * 4];
            _fog = fog;
            _spots = spots;
            _screen = light => 255 * ToneCurves.ToScreen(ToneCurves.Ds3(exposure * Math.Max(0, light), filmicContrast));
            _fogLight = Luma(Ds3Fog.Target(row.Colour, row.Contrast, (float)median));
            var curve = Ds3Fog.CurveOf(row);
            _views = [.. views.Select(v =>
            {
                double far = curve.Amount(v.Across), deep = mist.Amount(v.Seen.Y);
                var want = _scenes.Select(scene => _screen((scene * (1 - far) + Luma(Ds3Fog.Target(row.Colour, row.Contrast, (float)scene)) * far) * (1 - deep)
                    + Luma(Ds3Fog.Target(height.Colour, row.Contrast, (float)scene)) * deep)).ToArray();
                // Near things fill more of the picture.
                return ((double)v.Eye.Y, (double)v.Seen.Y, (double)v.Distance, 1.0 / Math.Max(10, v.Distance), deep > InMist, want);
            })];
        }

        private static double Luma(Vector3 light) => Vector3.Dot(light, new Vector3(0.2126f, 0.7152f, 0.0722f));

        /// <summary>For the log.</summary>
        public string Compare(Gap without, Gap with) => string.Create(CultureInfo.InvariantCulture,
            $"views into it {without.Mist:0.0} of 255 from DS3 -> {with.Mist:0.0}, the others {without.Clear:0.0} -> {with.Clear:0.0} ({_views.Count(v => v.Mist)} of {_views.Length} views from {_spots} spots)");

        /// <summary>With a layer in the map's own fog.</summary>
        public Gap Of(Layer? layer) => Of((eye, seen, distance) => Hidden(_fog, layer, eye, seen, distance), null, 0);

        /// <summary>With something of its own colour drawn over the map's fog: <paramref name="through"/> says what it lets through of
        /// a view (from height, to height, distance), <paramref name="light"/> what it gives where it lets nothing through.</summary>
        public Gap Over(Func<double, double, double, double> through, Vector3 light) => Of((_, _, distance) => _fog.Amount((float)distance), through, Luma(light));

        private Gap Of(Func<double, double, double, double> hides, Func<double, double, double, double>? through, double light)
        {
            double mist = 0, clear = 0, mistWeight = 0, clearWeight = 0;
            foreach (var (eye, seen, distance, weight, inMist, want) in _views)
            {
                double hidden = hides(eye, seen, distance), clearing = through?.Invoke(eye, seen, distance) ?? 1, gap = 0;
                for (int i = 0; i < _scenes.Length; i++)
                    gap += Math.Abs(_screen((_scenes[i] * (1 - hidden) + _fogLight * hidden) * clearing + light * (1 - clearing)) - want[i]) / _scenes.Length;
                if (inMist)
                    (mist, mistWeight) = (mist + gap * weight, mistWeight + weight);
                else
                    (clear, clearWeight) = (clear + gap * weight, clearWeight + weight);
            }
            return new Gap((mist + clear) / Math.Max(1e-9, mistWeight + clearWeight), mistWeight > 0 ? mist / mistWeight : 0, clearWeight > 0 ? clear / clearWeight : 0);
        }
    }
}
