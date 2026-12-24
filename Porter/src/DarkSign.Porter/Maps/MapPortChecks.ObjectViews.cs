using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for what of an object's look belongs to the map it stands in (<see cref="MapObjectViews"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> ObjectViewChecks()
    {
        yield return ("object views: brightness from the maps an object stands in; far scenery with a fog row of its own per map", ObjectViewPlan);
        yield return ("object views: far scenery is drawn in DS3's fog row at its map's brightness, and its map's parts take it", ObjectViewModel);
    }

    private static readonly MapId Irithyll = MapId.Parse("m37_00_00_00"), HighWall = MapId.Parse("m30_00_00_00");

    /// <summary>Irithyll's draw params (exposure 1.52, a thick map fog) with a fog row 9 that has no fog.</summary>
    private static GPARAM ObjectViewParams()
    {
        var ds3 = FogDs3(IrithyllMapFog);
        foreach (var p in MapAtmosphere.Group(ds3, "Fog")!.Params)
        {
            p.ValueIDs = [0, 9];
            p.Values.Add(p.Name1 == "Fog-Color" ? new Vector4(0.588f, 0.863f, 1, 0) : p.Values[0]);
        }
        return ds3;
    }

    private static MSB3 ObjectViewMap(params (string Model, int Row, int Pose)[] objects)
    {
        var msb = new MSB3();
        foreach (var (model, row, pose) in objects)
            msb.Parts.Objects.Add(new MSB3.Part.Object
            {
                Name = $"{model}_{msb.Parts.Objects.Count:0000}", ModelName = model, Position = new Vector3(9000, 0, 0), Gparam = { FogParamID = row },
                AnimIDs = { [0] = (short)pose },
            });
        return msb;
    }

    private static void ObjectViewPlan()
    {
        var irithyll = new MapObjectViews.Map(Irithyll, ObjectViewMap(("O008961", 9, -1), ("o000250", 9, 10), ("o000100", 0, -1), ("o000100", 0, -1), ("o370001", -1, -1)), ObjectViewParams());
        var wall = FogDs3(HighWallFog);
        MapAtmosphere.Group(wall, "Tone Map")!.Params.Single(p => p.Name1 == "Yebis-ToneMapExposure").Values[0] = 2.3f;
        var highWall = new MapObjectViews.Map(HighWall, ObjectViewMap(("o000100", 0, -1), ("o008961", 0, -1)), wall);
        MapObjectViews.Map[] maps = [irithyll, highWall, new(MapId.Parse("m31_00_00_00"), ObjectViewMap(("o310001", 9, -1)), null)];

        var plain = MapObjectViews.Plain(maps);
        Expect(Near(plain["o370001"].UnlitScale, MapUnlitLight.Scale(1.52f), 1e-4f), $"an object of one map takes its exposure: {plain["o370001"].UnlitScale}");
        Expect(Near(plain["o000100"].UnlitScale, MapUnlitLight.Scale((1.52f + 1.52f + 2.3f) / 3), 1e-4f), $"one of several maps the mean over its parts: {plain["o000100"].UnlitScale}");
        Expect(plain.Values.All(v => v.Fog is null) && !plain.ContainsKey("o310001"), "no fog in the plain look, and none at all for a map without draw params");

        var far = MapObjectViews.Far(maps);
        Expect(far is [{ Model: "o008961", View: { Fog: { RowId: 9, Place.Translation: { X: 9000 } } } } only] && only.Map.Equals(Irithyll) && Near(only.View.UnlitScale, MapUnlitLight.Scale(1.52f), 1e-4f),
            $"only the dome in the map that gives it a row, and no posed corpse: {string.Join(", ", far.Select(f => f.View.Name))}");
    }

    private static void ObjectViewModel()
    {
        var (port, _) = VisualPort(legacy: true);
        var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_NoLight.mtd", ("g_DiffuseTexture", @"N:\x\o008961_sky_a.tif"));
        // The root stands 500 m up, as the sky objects' roots stand away from the origin.
        ds3.Nodes[0].Translation = new Vector3(0, 500, 0);
        var objbnd = new BND4();
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\FDP\data\INTERROOT_win64\obj\o008961\o008961.flver", ds3.Write()));
        var view = MapObjectViews.Far([new(Irithyll, ObjectViewMap(("o008961", 9, -1)), ObjectViewParams())]).Single().View;
        FLVER2 Build(MapObjectViews.View? with) =>
            FLVER2.Read(BND4.Read(ObjectPort.ConvertBinder(objbnd, "o008961", "AEG920_064", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1, with).Binder.Write()).Files.Single().Bytes);
        float[] Powers(FLVER2 flver)
        {
            var bins = port.MatbinFiles(0).Select(f => MATBIN.Read(f.Bytes)).ToDictionary(b => ModelPort.MatbinName(b.SourcePath), StringComparer.OrdinalIgnoreCase);
            return flver.Meshes.Select(m => bins[ModelPort.MatbinName(flver.Materials[m.MaterialIndex].MTD)].Params)
                .Select(ps => ps.FirstOrDefault(p => p.Name.EndsWith("_color_0"))?.Value is float[] c ? c[4] : (float)ps.Single(p => p.Name == "g_DiffuseColorPower").Value).ToArray();
        }

        var plain = Build(view with { Name = "plain", Fog = null });
        Expect(Powers(plain) is [var own] && Near(own, view.UnlitScale, 1e-3f) && !port.InOwnFog("plain"), "the plain asset: one mesh at its map's brightness");
        Expect(Powers(Build(null)) is [var other] && Near(other, port.UnlitScale, 1e-3f), "an asset without a view keeps the port's own");

        var far = Build(view);
        float through = view.Fog!.Through(9000);
        // DS3's row has no distance fog here, so the dome gets the take-off alone: a black copy.
        Expect(Powers(far) is [var lifted, 0] && Near(lifted, view.UnlitScale / through, 1e-2f) && port.InOwnFog(view.Name), $"far scenery: stronger by what the map's fog hides, and that fog taken off: {string.Join(" ", Powers(far))}");
        // The copy lies on the way to the eye, which the root's own place has a part in.
        var root = MapModelPort.WorldTransforms(far)[0];
        foreach (var (a, b) in far.Meshes[0].Vertices.Zip(far.Meshes[1].Vertices))
        {
            Vector3 At(FLVER.Vertex v) => Vector3.Transform(v.Position, root * view.Fog.Place) - view.Fog.Eye;
            Expect(Vector3.Distance(At(a) * (1 - 2 * MapFarFog.Closer), At(b)) < 0.1f, $"the copy at {At(b)} before {At(a)}");
        }

        // Which asset a part takes: its map's far one when that was built, else the plain one.
        var part = ObjectViewMap(("o008961", 9, -1)).Parts.Objects[0];
        var table = new Dictionary<string, ObjectPort.Asset>
        {
            ["o008961"] = new() { Ds3Model = "o008961", Index = 1, Name = "AEG920_001", Converted = true },
            [MapObjectViews.Key("o008961", Irithyll)] = new() { Ds3Model = "o008961", Index = 2, Name = "AEG920_002", View = view },
        };
        string Taken(MapId map) => ObjectPort.AssetFor(part, k => table.GetValueOrDefault(k), map)!.Name;
        Expect(Taken(Irithyll) == "AEG920_001", "a far asset that wasn't needed leaves the plain one");
        table[MapObjectViews.Key("o008961", Irithyll)].Converted = true;
        Expect(Taken(Irithyll) == "AEG920_002" && Taken(HighWall) == "AEG920_001", "the far asset, in its own map only");
    }
}
