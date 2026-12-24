using System.Globalization;
using System.Numerics;
using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// "map-diag mist &lt;DS3 map|all&gt; ...": puts DS3's height fog on the built mod in one of its two forms, or takes it off again, so the
/// two can be compared in game without building the content anew. It changes draw params and fog box files under Mods\ER and nothing
/// else, and keeps what was there under Work\mist (<see cref="Keep"/>).
/// <list type="bullet">
/// <item><c>box</c>: <see cref="Ds3FogBoxes"/>.</item>
/// <item><c>layer</c>: <see cref="Ds3HeightFog"/>.</item>
/// <item><c>probe x,y,z</c>: five test boxes in the air round a spot (<see cref="Probe"/>), for what is unproven about the boxes.</item>
/// <item><c>off</c>: as built.</item>
/// </list>
/// </summary>
public static class MapMistDiag
{
    private const string Usage = "usage: map-diag mist <DS3 map|all> <box | layer | probe x,y,z | off>";

    public static int Run(PorterContext ctx, IReadOnlyList<string> args)
    {
        string mode = args.Count > 1 ? args[1].ToLowerInvariant() : "";
        if (mode is not ("box" or "layer" or "probe" or "off") || mode == "probe" && args.Count != 3)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        bool all = args[0].Equals("all", StringComparison.OrdinalIgnoreCase);
        var slots = MapSlots.All.Where(s => !s.Probe && (all || s.Ds3 == MapId.Parse(args[0]))).ToList();
        if (slots.Count == 0)
        {
            Console.Error.WriteLine($"no slot has {args[0]}");
            return 2;
        }
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var report = new StringBuilder();
        foreach (var slot in slots)
        {
            var text = string.Join(Environment.NewLine, new[] { $"{slot.Ds3} -> {slot.Er} ({slot.Name}): {mode}" }.Concat(One(ctx, ds3, er, slot, mode, args)));
            Console.WriteLine(text);
            report.AppendLine(text);
        }
        var file = ctx.WorkPath("reports", "map-diag", $"mist-{mode}.txt");
        File.WriteAllText(file, report.ToString());
        Console.WriteLine(file);
        return 0;
    }

    private static IEnumerable<string> One(PorterContext ctx, GameArchives ds3, GameArchives er, MapSlots.Slot slot, string mode, IReadOnlyList<string> args)
    {
        // Always from the files as built: a second run doesn't stack on the first.
        var files = MapMist.Files(ctx, slot.Er);
        foreach (var path in files.Select(f => f.File).Append(MapMist.BoxFile(ctx, slot.Er)))
            Restore(ctx, path);
        if (mode == "off")
            return ["  as built"];
        if (files.Count == 0 || files[0].Place != 0)
            return ["  the mod has no draw params for it: build the content first"];
        void Save(string path, byte[] bytes) => Keep(ctx, path, bytes);
        if (mode != "probe")
        {
            var said = MapMist.Write(ctx, MapMist.From(ds3), MapMist.From(er), slot.Ds3, slot.Er, MSB3.Read(ds3.Read(MapPorter.MsbPath(slot.Ds3))), mode == "box" ? MapMist.Form.Box : MapMist.Form.Layer, Save);
            return said.Count == 0 ? ["  DS3 has no height fog here"] : said.Select(s => "  " + s);
        }
        var spot = args[2].Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        var tone = MapAtmosphere.Group(GPARAM.Read(DCX.Decompress(File.ReadAllBytes(files[0].File))), "Tone Map");
        var tests = Probe(new(spot[0], spot[1], spot[2]), MapAtmosphere.Value<float>(tone, "GS Presents - ToneMap-Exposure") ?? MapAtmosphere.FixedExposure,
            MapAtmosphere.Value<float>(tone, "GS Presents - ToneMap-Contrast") ?? ToneCurves.FitOf(ToneCurves.ReferenceContrast).Contrast);
        return MapMist.WriteBoxes(ctx, MapMist.From(er), slot.Er, tests.Select(t => t.Box).ToList(), _ => tests.Select(t => (t.Box.Row, t.Values)).ToList(), Save)
            .Concat(tests.Select(t => t.Say)).Select(s => "  " + s);
    }

    /// <summary>The green of a solid test box on screen, of 255.</summary>
    public const int Shade = 128;

    /// <summary>One test box: its settings, and what to look at.</summary>
    public readonly record struct Test(Ds3FogBoxes.Box Box, Dictionary<string, object> Values, string Say);

    /// <summary>
    /// Five boxes of 16 m in the air round a spot, 40 m off and 30 m up, one per 72 degrees, each with one thing changed from the first.
    /// They are lit green, at a level that a solid one shows as <see cref="Shade"/> at the map's exposure and contrast.
    /// </summary>
    public static List<Test> Probe(Vector3 spot, double exposure, double contrast)
    {
        var inv = CultureInfo.InvariantCulture;
        const float side = 16, away = 40, up = 30, solid = 0.5f, thin = 0.05f;
        double wanted = ToneCurves.FromScreen(Shade / 255.0), light = 0;
        while (ToneCurves.Port(Ds3Fog.PortExposure(exposure) * light, contrast) < wanted)
            light += 1e-4;
        var green = Ds3Fog.Written(new Vector3(0.05f, 1, 0.05f) * (float)light);
        Dictionary<string, object> Values(float density) => Ds3FogBoxes.Values(new Ds3FogBoxes.Air(density, 0.5f, green));
        double part = 1 - Math.Exp(-thin * side);
        var tests = new (string Say, Dictionary<string, object> Values)[]
        {
            ($"as the port writes its boxes, solid: expect {Shade} of 255 in green, flat", Values(solid)),
            ("the same with noise of 100 m waves: any holes in it say that the noise threshold doesn't follow the offset", new(Values(solid)) { ["PerlinNoise Frequency"] = 0.01f }),
            ("the same with Light Overwrite off: another colour than the first says that Overwrite is the switch", new(Values(solid)) { ["Light Overwrite"] = false }),
            (string.Create(inv, $"thin, {Ds3FogBoxes.Steps} steps of {Ds3FogBoxes.StepLength:0} m: expect {part:0%} of the picture behind it hidden"), Values(thin)),
            ("thin, with Elden Ring's own 16 steps of 0.2 m: clearer than the fourth says that the ray ends after steps x length", new(Values(thin)) { ["RayMarching MaxSampleCount"] = 16, ["RayMarching SteppingDistance"] = 0.2f }),
        };
        return tests.Select((t, i) =>
        {
            float turn = i * MathF.Tau / tests.Length;
            var centre = spot + new Vector3(MathF.Sin(turn) * away, Ds3HeightFog.Places.EyeHeight + up, MathF.Cos(turn) * away);
            return new Test(new(Ds3FogBoxes.FirstRow + i, centre, new(side / 2)), t.Values,
                string.Create(inv, $"box {i + 1} at {centre.X:0.#},{centre.Y:0.#},{centre.Z:0.#}: {t.Say}"));
        }).ToList();
    }

    /// <summary>Writes a mod file, keeping what was there before the first change.</summary>
    internal static void Keep(PorterContext ctx, string path, byte[] bytes)
    {
        var (was, ours) = Kept(ctx, path);
        if (File.Exists(path))
            File.Copy(path, was, overwrite: true);
        File.WriteAllBytes(path, bytes);
        File.WriteAllBytes(ours, bytes);
    }

    /// <summary>Puts back what a file was before <see cref="Keep"/>, unless a build has written it since.</summary>
    internal static void Restore(PorterContext ctx, string path)
    {
        var (was, ours) = Kept(ctx, path);
        if (!File.Exists(ours))
            return;
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(ours)))
        {
            if (File.Exists(was))
                File.Copy(was, path, overwrite: true);
            else
                File.Delete(path);
        }
        File.Delete(ours);
        File.Delete(was);
    }

    private static (string Was, string Ours) Kept(PorterContext ctx, string path) =>
        (ctx.WorkPath("mist", Path.GetFileName(path) + ".was"), ctx.WorkPath("mist", Path.GetFileName(path) + ".ours"));
}
