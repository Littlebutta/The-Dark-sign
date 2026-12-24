using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for DS3's height fog as fog boxes (<see cref="Ds3FogBoxes"/>, <see cref="MapMistDiag"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> FogBoxChecks()
    {
        yield return ("fog boxes: what a box lets through is its shader's density added up step by step", FogBoxSum);
        yield return ("fog boxes: a pit gets a box in DS3's height colour that comes closer than the layer", FogBoxFit);
        yield return ("fog boxes: one box per height, thick in its own place's draw params and thin air in the others", FogBoxRows);
        yield return ("fog boxes: the file made from Elden Ring's holds the boxes and keeps the rest", FogBoxFile);
        yield return ("fog boxes: the whole step on a mod's files: rows in every file of the slot, one box file, or neither", MistStep);
        yield return ("fog boxes: map-diag mist puts back what was there, and leaves a newer build alone", MistPutsBack);
        yield return ("fog boxes: the test boxes stand round the spot and change one thing each", FogBoxProbe);
    }

    private static void FogBoxSum()
    {
        var air = new Ds3FogBoxes.Air(0.03f, 25, default);
        foreach (var (eye, y, distance) in new[] { (10.0, -80.0, 120.0), (-60, 40, 150), (-30, -30, 90), (-12, -12.00001, 60), (50, 60, 70), (-5, -9, 40) })
        {
            const int steps = 200_000;
            const float top = -4;
            double sum = 0;
            for (int i = 0; i < steps; i++)
                sum += Math.Clamp((top - (eye + (y - eye) * (i + 0.5) / steps)) / air.Fade, 0, 1) * air.Density * distance / steps;
            double got = air.Through(top, eye, y, distance);
            Expect(Math.Abs(got - Math.Exp(-sum)) < 1e-4, $"from {eye} to {y} over {distance} m: {got}, step by step {Math.Exp(-sum)}");
        }
    }

    private static void FogBoxFit()
    {
        var places = Pit(80);
        var (distance, height) = (ChasmFog with { DistOffset = 5, Dist = 120 }, ChasmMist with { Offset = -10, Dist = 0.7f });
        var layer = Ds3HeightFog.Fit(places, places.Eyes[0], distance, height, 2.2f, 0.15f);
        var box = Ds3FogBoxes.Fit(places, places.Eyes[0], distance, height, 2.2f, 0.15f);
        Expect(box.Air is not null && box.Top == -10, box.Note ?? "none");
        Expect(box.With.Mist < layer.With.Mist && Near((float)box.Without.Mist, (float)layer.Without.Mist, 1e-3f), $"box {box.With}, layer {layer.With}");
        // The height colour, not the distance fog's: brightest channel 1, the others as DS3's squares.
        var lit = box.Air!.Value.Light;
        Expect(lit.Z == 1 && lit.X < lit.Y && lit == Ds3Fog.Light(height.Colour, distance.Contrast, 2.2f, 0.15f), $"lit {lit}");
        // Left out for the same reasons as the layer.
        Expect(Ds3FogBoxes.Fit(places, places.Eyes[0], distance, SnowfieldHeight, 2.2f, 0.15f) is { Air: null, Note: { } up } && up.Contains("upwards"), "a fog that grows upwards");
        Expect(Ds3FogBoxes.Fit(places, places.Eyes[0], distance, height with { Dist = 0 }, 2.2f, 0.15f) is { Air: null, Note: null }, "none in DS3, nothing to say");
    }

    private static GPARAM FogVolumes(params int[] ids)
    {
        var gparam = new GPARAM { Game = GPARAM.GPGame.Sekiro };
        var group = new GPARAM.Group("FogVolume", "FogVolume");
        foreach (var (name, value) in Ds3FogBoxes.Values(null).Append(new("PerlinNoise Lacunarity", 0f)))
        {
            var (type, own) = value switch
            {
                bool => (GPARAM.ParamType.BoolA, (object)false),
                int => (GPARAM.ParamType.Short, (short)16),
                Vector4 => (GPARAM.ParamType.Float4, new Vector4(0, 0, 0, 1)),
                _ => (GPARAM.ParamType.Float, 3.7f),
            };
            group.Params.Add(new GPARAM.Param("FogVolume " + name, "", type) { TimeOfDay = [.. ids.Select(_ => 0f)] });
            group.Params[^1].Values.AddRange(ids.Select(_ => own));
            group.Params[^1].ValueIDs.AddRange(ids);
        }
        group.Comments.AddRange(ids.Select(i => $"row {i}"));
        gparam.Groups.Add(group);
        gparam.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [.. ids] });
        return gparam;
    }

    private static void FogBoxRows()
    {
        var places = Pit(80) with { Bounds = (new(-50, -300, 0), new(150, 60, 90)) };
        var lit = new Vector4(0.8f, 0.9f, 1, 0.2f);
        Ds3FogBoxes.Result[] here = [new(new(0.02f, 40, lit), -10, "a"), new(new(0.05f, 20, lit), -10, "b"), new(new(0.01f, 60, lit), 25, "c"), new(null, -70, "d")];
        var boxes = Ds3FogBoxes.Boxes(places, here);
        Expect(boxes.Count == 2 && boxes[0].Top == 25 && boxes[1].Top == -10 && boxes[0].Row != boxes[1].Row, string.Join(" ", boxes));
        foreach (var box in boxes)
            Expect(box.Centre.Y - box.Half.Y < -400 && box.Centre.X - box.Half.X < -150 && box.Centre.Z + box.Half.Z > 190, $"{box} reaches past the map by more than its fade");

        string? Rows(GPARAM gparam, Ds3FogBoxes.Result place) => Ds3FogBoxes.WriteRows(gparam, FogVolumes(100), boxes.Select(b => (b.Row, place.In(b))).ToList());
        foreach (var ids in new int[][] { [], [110, 111], [110, 2000] })
            for (int i = 0; i < here.Length; i++)
            {
                var gparam = FogVolumes(ids);
                Expect(Rows(gparam, here[i]) is null, "written");
                var group = gparam.Groups[0];
                int[] all = [.. (ids.Length == 0 ? [100] : ids), .. boxes.Select(b => b.Row)];
                Expect(group.Params.All(p => p.ValueIDs.SequenceEqual(all.Order()) && p.Values.Count == all.Length && p.TimeOfDay.Count == all.Length), "a row in every setting, in order");
                Expect(gparam.Unk3s[0].ValueIDs.SequenceEqual(all.Order()) && group.Comments.Count == all.Length, "the group's list and comments follow");
                object Of(int row, string name) => group.Params.Single(p => p.Name1 == "FogVolume " + name) is var p ? p.Values[p.ValueIDs.IndexOf(row)] : null!;
                foreach (var box in boxes)
                {
                    bool own = here[i].Air is not null && here[i].Top == box.Top;
                    float density = (float)Of(box.Row, "Density Intensity") * (float)Of(box.Row, "PerlinNoise Offset");
                    Expect(Near(density, own ? here[i].Air!.Value.Density : 0, 1e-6f), $"place {i}, box {box.Row}: {density} per metre");
                    Expect(Of(box.Row, "Light Overwrite") is true && Of(box.Row, "RayMarching MaxSampleCount") is short and 64 && Of(box.Row, "PerlinNoise Lacunarity") is 3.7f, "values in the file's own types, the rest as the host's first row");
                    Expect(!own || (Vector4)Of(box.Row, "Light AmbientColor") == lit && (float)Of(box.Row, "DrawArea EdgeFadeDistance") == here[i].Air!.Value.Fade, "its light and fade");
                }
                var back = GPARAM.Read(gparam.Write());
                Expect(back.Groups[0].Params[0].ValueIDs.SequenceEqual(all.Order()), "the file reads back");
            }
        var bare = FogVolumes(110);
        bare.Groups[0].Params.RemoveAll(p => p.Name1.EndsWith("Light Overwrite", StringComparison.Ordinal));
        Expect(Rows(bare, here[0])!.Contains("the host's FogVolume lacks Light Overwrite") && bare.Groups[0].Params[0].Values.Count == 1, "all or nothing");
        Expect(Rows(FogVolumes(110, 910), here[0])!.Contains("910 of its own"), "a row of the host's isn't overwritten");
    }

    /// <summary>A fog volume file as m19_70's is laid out: header, names up to 0x170, then entries of 0x60 bytes.</summary>
    private static byte[] FogVolumeFile(int count)
    {
        var file = new byte[0x170 + count * 0x60];
        for (int i = 0x3C; i < file.Length; i++)
            file[i] = (byte)(i * 7);
        foreach (var (at, value) in new[] { (0, 1), (4, 1), (8, count), (0xC, 0x134), (0x14, 0x60) })
            BitConverter.GetBytes(value).CopyTo(file, at);
        return file;
    }

    private static void FogBoxFile()
    {
        var template = FogVolumeFile(5);
        Ds3FogBoxes.Box[] boxes = [new(910, new(1, 2, 3), new(40, 50, 60)), new(911, new(-7, -8, -9), new(10, 11, 12))];
        var file = MapFogVolumes.With(template, boxes);
        Expect(MapFogVolumes.Count(file) == 2 && MapFogVolumes.Read(file).SequenceEqual(boxes), string.Join(" ", MapFogVolumes.Read(file)));
        Expect(file.Length == template.Length && file.AsSpan(0x170 + 2 * 0x60).SequenceEqual(template.AsSpan(0x170 + 2 * 0x60)) && file.AsSpan(0x14, 0x170 - 0x14).SequenceEqual(template.AsSpan(0x14, 0x170 - 0x14)), "names and the other entries stay");
        Expect(BitConverter.ToSingle(file, 0x170 + 0x40) == 0 && file[0x170 + 0x3C] == template[0x170 + 0x3C], "unturned");
        Expect(MapFogVolumes.Count(MapFogVolumes.Empty(file)) == 0, "and it can be emptied again");
        try
        {
            MapFogVolumes.With(FogVolumeFile(1), boxes);
            Expect(false, "two boxes in a file with one");
        }
        catch (InvalidDataException) { }
    }

    private static void MistStep()
    {
        // A ledge over a pit, whose floor names the map's own file at one end and place 3 at the other.
        var msb = SyntheticDs3();
        msb.Parts.Collisions.Clear();
        msb.Parts.Enemies.Clear();
        msb.Parts.MapPieces.Clear();
        msb.Parts.Objects.Clear();
        foreach (var (name, place) in new[] { ("h000100", (sbyte)-1), ("h000200", (sbyte)3) })
        {
            var floor = new MSB3.Part.Collision { Name = name, ModelName = name };
            new sbyte[] { 0, place, -1, -1 }.CopyTo(floor.SceneGparam.EventIDs, 0);
            msb.Parts.Collisions.Add(floor);
        }
        for (int i = 0; i < 20; i++)
            msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = $"c1000_{i:0000}", ModelName = "c1000", CollisionName = i < 10 ? "h000100" : "h000200", Position = new Vector3(i * 4, 0.1f, 0.1f) });
        for (int i = 0; i < 40; i++)
            msb.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = $"m000100_{i:0000}", ModelName = "m000100", Position = new Vector3(i * 2, -2 * i, 20 + i % 5 * 12) });

        GPARAM Ds3(float offset)
        {
            var ds3 = FogDs3(ChasmFog);
            ds3.Game = GPARAM.GPGame.DarkSouls3;
            var fog = MapAtmosphere.Group(ds3, "Fog")!;
            fog.Params.Add(P("Fog-heightColor", GPARAM.ParamType.Float4, ChasmMist.Colour));
            foreach (var (name, value) in new[] { ("heightDist", 0.7f), ("HeightOffset", offset), ("heightFogIntencity", ChasmMist.Intensity) })
                fog.Params.Add(P("Fog-" + name, GPARAM.ParamType.Float, value));
            return ds3;
        }
        GPARAM Er(params int[] ids)
        {
            var er = FogVolumes(ids);
            er.Game = GPARAM.GPGame.DarkSouls3;
            er.Groups.Add(FogHost().Groups[0]);
            AddHeightSettings(er.Groups[^1]);
            return er;
        }
        MapId from = MapId.Parse("m31_00_00_00"), slot = MapId.Parse("m45_02_00_00");
        var packed = new DCX.DcxDfltCompressionInfo(DCX.DfltCompressionPreset.DCX_DFLT_10000_44_9);
        var ds3Files = new Dictionary<string, byte[]> { [MapAtmosphere.Ds3GparamPaths(from).First()] = Ds3(-10).Write(), [MapAtmosphere.Ds3GparamPaths(from, 3).Last()] = Ds3(-14).Write() };
        var erFiles = new Dictionary<string, byte[]> { [MapAtmosphere.GparamPath(Ds3FogBoxes.RowsFrom)] = Er(110).Write(), [MapFogVolumes.Template] = FogVolumeFile(5) };
        MapMist.Source Of(Dictionary<string, byte[]> files) => path => files.TryGetValue(path, out var bytes) ? (bytes, packed) : null;

        var root = Path.Combine(Path.GetTempPath(), "darksign-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var ctx = new PorterContext(root);
            string Mod(int place) => ctx.ModPath(MapPorter.ModParts(MapAtmosphere.GparamPath(slot, place)));
            void Build()
            {
                foreach (int place in new[] { 0, 3, 5 })
                    File.WriteAllBytes(Mod(place), DCX.Compress(Er(place == 3 ? [] : [100, 101]).Write(), packed));
                File.Delete(MapMist.BoxFile(ctx, slot));
            }
            List<string> Write(MapMist.Form form) => MapMist.Write(ctx, Of(ds3Files), Of(erFiles), from, slot, msb, form, File.WriteAllBytes);
            float Volume(int place, int row)
            {
                var p = MapAtmosphere.Group(GPARAM.Read(DCX.Decompress(File.ReadAllBytes(Mod(place)))), "FogVolume")!.Params.Single(x => x.Name1 == "FogVolume Density Intensity");
                return p.ValueIDs.Contains(row) ? (float)p.Values[p.ValueIDs.IndexOf(row)] : float.NaN;
            }
            float Layer(int place) => MapAtmosphere.Value<float>(MapAtmosphere.Group(GPARAM.Read(DCX.Decompress(File.ReadAllBytes(Mod(place)))), "VolumetricFog"), "VolumetricFog Global HeightFogDensity Scale") ?? float.NaN;

            Build();
            var before = File.ReadAllBytes(Mod(0));
            Expect(Write(MapMist.Form.None).Count == 0 && File.ReadAllBytes(Mod(0)).SequenceEqual(before), "off changes nothing");

            var said = string.Join(" | ", Write(MapMist.Form.Box));
            var boxes = MapFogVolumes.Read(DCX.Decompress(File.ReadAllBytes(MapMist.BoxFile(ctx, slot))));
            Expect(boxes.Count == 2 && Near(boxes[0].Top, -10, 1e-3f) && Near(boxes[1].Top, -14, 1e-3f), said);
            Expect(Volume(0, 910) > 0 && Volume(0, 911) == 0 && Volume(3, 910) == 0 && Volume(3, 911) > 0, $"each place's own box: {said}");
            // Place 5 is not one of DS3's: its file still has to say that both boxes are thin air there.
            Expect(Volume(5, 910) == 0 && Volume(5, 911) == 0 && said.Contains("rows in 3 draw params files") && said.Contains("no such file for this map"), said);
            Expect(new[] { 0, 3, 5 }.All(p => Layer(p) == 0.003f), "the layer stays out");

            Build();
            said = string.Join(" | ", Write(MapMist.Form.Layer));
            Expect(Layer(0) != 0.003f && Layer(3) != 0.003f && Layer(5) == 0.003f && !File.Exists(MapMist.BoxFile(ctx, slot)) && float.IsNaN(Volume(0, 910)), said);

            // One file that can't take the rows: no boxes at all, nothing half written.
            Build();
            var bad = Er(100);
            MapAtmosphere.Group(bad, "FogVolume")!.Params.RemoveAll(p => p.Name1.EndsWith("Overwrite", StringComparison.Ordinal));
            File.WriteAllBytes(Mod(5), DCX.Compress(bad.Write(), packed));
            said = string.Join(" | ", Write(MapMist.Form.Box));
            Expect(said.Contains("place 5 NO FOG BOXES") && float.IsNaN(Volume(0, 910)) && !File.Exists(MapMist.BoxFile(ctx, slot)), said);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void MistPutsBack()
    {
        var root = Path.Combine(Path.GetTempPath(), "darksign-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var ctx = new PorterContext(root);
            string had = ctx.ModPath("param", "a.dcx"), none = ctx.ModPath("map", "b.dcx");
            File.WriteAllBytes(had, [1]);
            for (int run = 0; run < 2; run++)
            {
                foreach (var (path, now) in new[] { (had, (byte)2), (none, (byte)3) })
                {
                    MapMistDiag.Restore(ctx, path);
                    MapMistDiag.Keep(ctx, path, [now]);
                }
                Expect(File.ReadAllBytes(had)[0] == 2 && File.ReadAllBytes(none)[0] == 3, "written");
            }
            MapMistDiag.Restore(ctx, had);
            MapMistDiag.Restore(ctx, none);
            Expect(File.ReadAllBytes(had)[0] == 1 && !File.Exists(none), "as built after two runs");
            MapMistDiag.Restore(ctx, had);
            Expect(File.ReadAllBytes(had)[0] == 1, "taking it off twice changes nothing");
            MapMistDiag.Keep(ctx, had, [2]);
            File.WriteAllBytes(had, [9]);
            MapMistDiag.Restore(ctx, had);
            Expect(File.ReadAllBytes(had)[0] == 9, "a build since then stays");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void FogBoxProbe()
    {
        var spot = new Vector3(10, -157, 300);
        double exposure = MapAtmosphere.FixedExposure, contrast = 0.32;
        var tests = MapMistDiag.Probe(spot, exposure, contrast);
        Expect(tests.Count == 5 && tests.All(t => Near(Vector2.Distance(new(t.Box.Centre.X, t.Box.Centre.Z), new(spot.X, spot.Z)), 40, 1e-3f) && t.Box.Centre.Y > spot.Y + 30), "round the spot, in the air");
        Expect(tests.Skip(1).SelectMany((t, i) => tests.Take(i + 1).Select(o => Vector3.Distance(t.Box.Centre, o.Box.Centre))).Min() > 28, "apart from each other");
        int Changed(int a, int b) => tests[a].Values.Count(v => !Equals(v.Value, tests[b].Values[v.Key]));
        Expect(Changed(1, 0) == 1 && Changed(2, 0) == 1 && Changed(3, 0) == 1 && Changed(4, 3) == 2, "one thing changed in each");
        var lit = (Vector4)tests[0].Values["Light AmbientColor"];
        double green = 255 * ToneCurves.ToScreen(ToneCurves.Port(Ds3Fog.PortExposure(exposure) * lit.W * ToneCurves.Decode(lit.Y), contrast));
        Expect(Math.Abs(green - MapMistDiag.Shade) < 1, $"a solid one shows {green:0.0}");
    }
}
