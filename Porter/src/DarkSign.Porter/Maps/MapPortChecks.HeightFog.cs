using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for DS3's height fog as a layer of Elden Ring's fog (<see cref="Ds3HeightFog"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> HeightFogChecks()
    {
        yield return ("height fog: the layer's sum along a view is Elden Ring's formula added up step by step", HeightFogSum);
        yield return ("height fog: a pit gets a layer that brings its views closer to DS3 and leaves the others alone", HeightFogFit);
        yield return ("height fog: no layer for a fog that grows upwards, lies under everything, or whose spots belong to other places", HeightFogLeftOut);
        yield return ("height fog: spots go to the place their floor names, and the layer lands in that file alone", HeightFogPlaces);
    }

    // The Undead Settlement's chasm and the Painted World's place 5, as DS3's files have them.
    private static readonly Ds3Fog.Row ChasmFog = new(new(0.358f, 0.414f, 0.456f, 0.268f), 50, 15, 1, 0.4f);
    private static readonly Ds3Fog.HeightRow ChasmMist = new(new(0.447f, 0.514f, 0.529f, 0.864f), 0.62f, -60, -0.01f, 1);

    /// <summary>A ledge at height 0 with spots along it, over a pit <paramref name="deep"/> metres deep with things all the way down.</summary>
    private static Ds3HeightFog.Places Pit(float deep, float mapHeight = 0)
    {
        var eyes = Enumerable.Range(0, 20).Select(i => new Vector3(i * 4, Ds3HeightFog.Places.EyeHeight, 0)).ToList();
        var seen = Enumerable.Range(0, 40).Select(i => new Vector3(i * 2, -deep * i / 39, 20 + i % 5 * 12)).ToList();
        return new(new Dictionary<int, List<Vector3>> { [0] = eyes }, seen, mapHeight);
    }

    private static void HeightFogSum()
    {
        foreach (var layer in new[] { new Ds3HeightFog.Layer(0.03f, 0.3f, -20), new Ds3HeightFog.Layer(0.01f, 5, 3), new Ds3HeightFog.Layer(0.02f, 0.01f, 0) })
            foreach (var (eye, y, distance) in new[] { (10.0, -80.0, 120.0), (-60, 40, 150), (-30, -30, 90), (-20, -20.00001, 60), (50, 60, 70) })
            {
                double sum = 0;
                const int steps = 200_000;
                double start = 12, end = Math.Min(100, distance), step = (end - start) / steps;
                for (int i = 0; i < steps; i++)
                    sum += layer.At(eye + (y - eye) * (start + step * (i + 0.5)) / distance) * step;
                double got = layer.Along(eye, y, distance, 12, 100);
                Expect(Math.Abs(got - sum) < 1e-4 + sum * 1e-3, $"{layer}, from {eye} to {y} over {distance} m: {got}, step by step {sum}");
            }
        // Written 0.029 is 0.0145 at the offset, 0.029 well below it and nothing above (half arrives, then up to twice that).
        var deep = new Ds3HeightFog.Layer(0.029f, 1, -215);
        Expect(Near((float)deep.At(-215), 0.0145f, 1e-6f) && Near((float)deep.At(-250), 0.029f, 1e-6f) && deep.At(-200) < 1e-7, "half of it at the offset, all of it below");
        Expect(deep.Along(-200, -200, 50, 60, 100) == 0 && deep.Along(-250, -250, 0.001, 15, 99) == 0, "nothing before the fog starts");
        Expect(Math.Abs(Ds3HeightFog.Hidden(new Ds3Fog.ErFog(0.004f, 15, 99), null, 0, 0, 60) - new Ds3Fog.ErFog(0.004f, 15, 99).Amount(60)) < 1e-6, "without a layer it is the distance fog");
    }

    private static void HeightFogFit()
    {
        foreach (var (name, distance, height, deep) in new[]
        {
            ("a pit 80 m deep", ChasmFog with { DistOffset = 5, Dist = 120 }, ChasmMist with { Offset = -10, Dist = 0.7f }, 80f),
            ("a chasm 150 m deep", ChasmFog, ChasmMist with { Offset = -15, Dist = 1.5f }, 150f),
        })
        {
            var places = Pit(deep);
            var got = Ds3HeightFog.Fit(places, places.Eyes[0], distance, height, 2.2f, 0.15f);
            Expect(got.Layer is not null && got.InDs3, $"{name}: {got.Note}");
            var layer = got.Layer!.Value;
            Expect(got.With.Mist < got.Without.Mist * 0.6 && got.With.All < got.Without.All, $"{name}: {got.Note}");
            Expect(layer.Offset <= height.Offset && layer.Density > 0 && layer.Falloff > 0, $"{name}: the layer lies under DS3's height ({layer})");
            // On the ledge nothing changes.
            var fog = Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(distance));
            double before = Ds3HeightFog.Hidden(fog, null, 1.7, 1, 40), after = Ds3HeightFog.Hidden(fog, layer, 1.7, 1, 40);
            Expect(after - before < 0.05, $"{name}: along the ledge {before:0.000} -> {after:0.000}");
            Expect(Ds3HeightFog.Fit(places, places.Eyes[0], distance, height, 2.2f, 0.15f).Layer == got.Layer, "the same every time");
        }
    }

    private static void HeightFogLeftOut()
    {
        var places = Pit(80);
        Ds3HeightFog.Result Fit(Ds3HeightFog.Places p, Ds3Fog.HeightRow height) => Ds3HeightFog.Fit(p, p.Eyes.GetValueOrDefault(0) ?? [], ChasmFog, height, 2.2f, 0.15f);
        Expect(Fit(places, SnowfieldHeight) is { Layer: null, InDs3: true } up && up.Note.Contains("upwards"), "the snowfield's cliff tops");
        Expect(Fit(places, ChasmMist with { Offset = -800 }) is { Layer: null } under && under.Note.Contains("below everything"), "Firelink's lies 800 m down");
        Expect(Fit(places, ChasmMist with { Colour = new(1, 1, 1, 0) }) is { Layer: null, InDs3: false }, "strength 0 is none");
        Expect(Fit(places, ChasmMist with { Dist = 0 }) is { Layer: null, InDs3: false }, "no heightDist is none");
        // The Dreg Heap's low floors under its base file: DS3 would hide the ground under the player's feet.
        Expect(Fit(places, new Ds3Fog.HeightRow(new(0.51f, 0.57f, 0.63f, 1), 80, 100, -1, 1)) is { Layer: null } blind && blind.Note.Contains("belong to other places"), "spots in full mist");
        Expect(Fit(places with { Eyes = new Dictionary<int, List<Vector3>>() }, ChasmMist with { Offset = -10 }) is { Layer: null } none && none.Note.Contains("no spot"), "a place nobody stands in");
        // The map's own offset moves the fog, not the pieces.
        Expect(Fit(Pit(80, mapHeight: -800), ChasmMist with { Offset = 790 }).Layer is { } moved && Fit(places, ChasmMist with { Offset = -10 }).Layer is { } own && Near(moved.Offset, own.Offset, 1e-3f),
            "a fog height counts from the map's offset");
    }

    /// <summary>The height settings of the colosseums' fog (m45_00_0000): counted from the camera.</summary>
    private static void AddHeightSettings(GPARAM.Group fog)
    {
        foreach (var (name, value) in new[] { ("Distribution", 7f), ("Offset", 7f), ("ReferenceOffset", 7f), ("ReferenceModeRate", 1f) })
            fog.Params.Add(P($"VolumetricFog Global HeightFog{name}", GPARAM.ParamType.Float, value, value));
    }

    private static void HeightFogPlaces()
    {
        var msb = SyntheticDs3();
        msb.Parts.Collisions.Clear();
        msb.Parts.Enemies.Clear();
        msb.Parts.MapPieces.Clear();
        msb.Parts.Objects.Clear();
        foreach (var (name, scene) in new[] { ("h000100", new sbyte[] { 0, -1, -1, -1 }), ("h000200", [0, 3, -1, -1]), ("h000300", [2, -1, -1, -1]) })
        {
            var floor = new MSB3.Part.Collision { Name = name, ModelName = name };
            scene.CopyTo(floor.SceneGparam.EventIDs, 0);
            msb.Parts.Collisions.Add(floor);
        }
        foreach (var (floor, y) in new[] { ("h000100", 1f), ("h000200", 2f), ("h000200", 3f), ("h000300", 4f), ((string?)null, 5f) })
            msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = $"c1000_{y:0000}", ModelName = "c1000", CollisionName = floor, Position = new Vector3(3, y, 0) });
        msb.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = "m000100_0000", ModelName = "m000100" });
        var places = Ds3HeightFog.Places.Of(msb);
        Expect(string.Join(" ", places.Eyes.OrderBy(e => e.Key).Select(e => $"{e.Key}:{e.Value.Count}")) == "0:2 2:1 3:2", $"spots by place: {string.Join(" ", places.Eyes.Select(e => $"{e.Key}:{e.Value.Count}"))}");
        Expect(places.Seen.Count == 5, "a piece at the origin says nothing of where it is");

        // The draw params: the layer where there is one, the height term off where not.
        var ds3 = FogDs3(ChasmFog);
        var layer = new Ds3HeightFog.Layer(0.0175f, 0.4f, -55);
        foreach (var mist in new Ds3HeightFog.Layer?[] { layer, null })
        {
            var host = FogHost();
            var fog = MapAtmosphere.Group(host, "VolumetricFog")!;
            AddHeightSettings(fog);
            MapAtmosphere.Apply(host, ds3);
            if (mist is { } written)
                Ds3HeightFog.Write(host, written);
            float[] All(string name) => fog.Params.Single(p => p.Name1 == "VolumetricFog Global HeightFog" + name).Values.Cast<float>().ToArray();
            Expect(All("Density Scale").All(v => v == (mist?.Density ?? 0)), $"density {All("Density Scale")[0]}");
            Expect(mist is null || All("Distribution").All(v => v == 0.4f) && All("Offset").All(v => v == -55) && All("ReferenceOffset").All(v => v == -55), "falloff and height, in every row");
            // At rate 1 the layer would hang under the camera.
            Expect(All("ReferenceModeRate").All(v => v == (mist is null ? 1 : 0)), "the layer counts its height from the world's zero, not from the camera");
            Expect(MapAtmosphere.Value<float>(fog, "VolumetricFog Global FixedDensity") == Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(ChasmFog)).Density, "the distance fog is the same with and without");
        }

        // From DS3's own values to the draw params: the place with spots over a pit gets the layer, the one without keeps none.
        var row = MapAtmosphere.Group(ds3, "Fog")!;
        row.Params.Add(P("Fog-heightColor", GPARAM.ParamType.Float4, ChasmMist.Colour));
        foreach (var (name, value) in new[] { ("heightDist", ChasmMist.Dist), ("HeightOffset", -10f), ("heightFogIntencity", ChasmMist.Intensity) })
            row.Params.Add(P("Fog-" + name, GPARAM.ParamType.Float, value));
        foreach (int place in new[] { 0, 4 })
        {
            var host = FogHost();
            var bare = Ds3HeightFog.Apply(host, ds3, Pit(80), place);
            Expect(bare!.Contains("NOT WRITTEN") == (place == 0) && MapAtmosphere.Value<float>(MapAtmosphere.Group(host, "VolumetricFog"), "VolumetricFog Global HeightFogDensity Scale") == 0.003f, $"a host without the settings keeps its fog: {bare}");
            AddHeightSettings(MapAtmosphere.Group(host, "VolumetricFog")!);
            var note = Ds3HeightFog.Apply(host, ds3, Pit(80), place);
            float density = MapAtmosphere.Value<float>(MapAtmosphere.Group(host, "VolumetricFog"), "VolumetricFog Global HeightFogDensity Scale") ?? float.NaN;
            Expect(note is not null && note.StartsWith("height fog: DS3 hides 0.86 from -10") && (density != 0.003f) == (place == 0), $"place {place}: density {density}, {note}");
        }

        // Far scenery takes the layer into what the map's fog lets through.
        var piece = FarPiece(DomeFog, IrithyllMapFog, 500);
        Expect(Near((piece with { Mist = layer }).Through(500, 100), piece.Through(500), 1e-4f) && (piece with { Mist = layer }).Through(500, -400) < 0.5f * piece.Through(500), "a far piece in the mist is hidden more, one over it isn't");
    }
}
