using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// "map-diag cubes [DS3 map...]": what porting DS3's own reflection cubes needs to know, read-only, to
/// Work\reports\map-diag\cubes.txt.
/// <list type="bullet">
/// <item>DS3: every texture of the area's light binder (map/mXX/gi_env_mXX.tpfbhd) that isn't a lightmap, with its format,
/// levels and light, beside the map's environment points and boxes and the draw params' "Env Map" rows.</item>
/// <item>Elden Ring (Stormveil and the slots' hosts): each point's cube beside the light volume of the same number.</item>
/// <item>Elden Ring's volume info (ivinfo, one 28-byte entry per point and time): whether it holds the light of the volume at
/// the point, which its shader's reference brightness for the cube (g_ivShLuminance0) would be. Elden Ring multiplies a cube by
/// the volume's light at the spot over that reference, or by nothing when the reference's fourth number is 0.</item>
/// <item>Both: each cube against the light the same game baked at the same place (DS3's probes, Elden Ring's volume):
/// the ratio of the two (so a DS3 cube can be written in Elden Ring's units without reading either shader's scale),
/// whether they lean the same way (which axes and turn a cube uses), and how each level is blurred.</item>
/// </list>
/// </summary>
public static class MapCubeDiag
{
    /// <summary>One cube with the light baked at its point: W, X, Y, Z as brightness.</summary>
    private readonly record struct Pair(string Name, EnvironmentCube.Sum Cube, Vector4 Baked);

    public static int Run(PorterContext ctx, List<string> args)
    {
        var maps = args.Count > 0 ? args.Select(MapId.Parse).ToList() : MapSlots.All.Select(s => s.Ds3).Distinct().ToList();
        var r = new StringBuilder();
        void Line(string s) { r.AppendLine(s); Console.WriteLine(s); }
        void Section(string title, Action body)
        {
            Line($"=== {title}");
            try { body(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Line($"  failed: {ex.GetType().Name}: {ex.Message}"); }
        }

        using (var er = ctx.OpenArchives(PorterGame.EldenRing))
            foreach (var map in MapSlots.All.Select(s => s.Host).Distinct().Prepend(MapId.Parse("m10_00_00_00")))
                Section($"ER {map}", () => ErMap(er, map, Line));
        using (var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3))
            foreach (var area in maps.GroupBy(m => m.AreaFolder))
                Section($"DS3 {area.Key}", () => Ds3Area(ds3, area.Key, [.. area], Line));

        var dir = ctx.WorkPath("reports", "map-diag");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "cubes.txt");
        File.WriteAllText(path, r.ToString());
        Console.WriteLine($"report: {path}");
        return 0;
    }

    private static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    private static string N(Vector3 v) => $"{N(v.X)} {N(v.Y)} {N(v.Z)}";

    /// <summary>A light volume's coefficient as Elden Ring's shader decodes it (GXEnvMapRegion[Diff]).</summary>
    public static Vector3 Coefficient(ColorRgba32 p) =>
        new Vector3(p.r / 255f - 0.5f, p.g / 255f - 0.5f, p.b / 255f - 0.5f) * (2 * MathF.Pow(2, 20 * (p.a / 255f - 0.5f)));

    /// <summary>
    /// The number of the environment point a texture belongs to: the first run of three or four digits after the map's own
    /// name, or -1.
    /// </summary>
    public static int PointOf(string texture)
    {
        var rest = Regex.Replace(texture, @"^m\d\d(_\d\d)*_?", "", RegexOptions.IgnoreCase);
        var m = Regex.Match(rest, @"(?<!\d)\d{3,4}(?!\d)");
        return m.Success ? int.Parse(m.Value, CultureInfo.InvariantCulture) : -1;
    }

    private static string CubeText(EnvironmentCube cube, out EnvironmentCube.Sum sum)
    {
        sum = cube.Measure(cube.LevelNear(32));
        var levels = Enumerable.Range(0, cube.Levels).Where(l => cube.SizeOf(l) <= 128).Select(l =>
        {
            var s = cube.Measure(l);
            return $"{cube.SizeOf(l)}:{N(EnvironmentCube.Sum.Lum(s.Mean))}/{s.Spread:0.00}";
        });
        return $"{cube.Size} px format {cube.Dxgi} {cube.Levels} levels, mean {N(sum.Mean)}, lean {N(sum.Lean)}; level:mean/spread {string.Join(" ", levels)}";
    }

    private static void ErMap(GameArchives er, MapId map, Action<string> line)
    {
        var msb = MSBE.Read(er.Read(MapPorter.MsbPath(map)));
        var boxes = msb.Regions.EnvironmentMapEffectBoxes.Where(b => b.Shape is MSB.Shape.Box).ToLookup(b => MapLightAreas.NumberOf(b.Name));
        var points = msb.Regions.EnvironmentMapPoints.GroupBy(p => MapLightAreas.NumberOf(p.Name)).ToDictionary(g => g.Key, g => g.First());
        var path = $"/map/{map.AreaFolder}/{map}/{map}_envmap_00_high_00.tpfbnd.dcx";
        if (!er.Contains(path))
        {
            line("  no environment map binder");
            return;
        }
        var textures = new Dictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in BND4.Read(er.Read(path)).Files)
        {
            var inner = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes;
            if (TPF.Is(inner))
                foreach (var t in TPF.Read(inner).Textures)
                    textures[t.Name] = t;
        }
        var info = IvInfo(er, map, line);
        var pairs = new List<Pair>();
        var infoPairs = new List<(float[] Info, Vector4 Baked)>();
        int shown = 0;
        foreach (var (name, t) in textures.Where(x => x.Key.Contains("_GILM", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if (EnvironmentCube.Read(t.Bytes, out var why) is not { } cube)
            {
                line($"  {name}: {why}");
                continue;
            }
            var text = CubeText(cube, out var sum);
            int number = PointOf(name);
            var baked = points.TryGetValue(number, out var point) && boxes[number].FirstOrDefault() is { } box
                ? At(textures, name.Replace("GILM", "GIIV", StringComparison.OrdinalIgnoreCase).Replace("_rem", "", StringComparison.OrdinalIgnoreCase), box, point.Position) : null;
            var words = info.GetValueOrDefault(number);
            if (baked is { } b)
            {
                pairs.Add(new Pair(name, sum, b));
                if (words is not null)
                    infoPairs.Add((words.Select(x => BitConverter.Int32BitsToSingle(x)).ToArray(), b));
            }
            if (shown++ < 12)
                line($"  {name}: {text}" + (baked is { } v ? $"; volume at the point {N(v.X)} (x y z {N(v.Y)} {N(v.Z)} {N(v.W)})" : "")
                     + (words is null ? "" : $"; volume info {string.Join(" ", words.Select(Word))}"));
        }
        line($"  {shown} cubes");
        // Which of an entry's numbers follow which of the volume's four (W, x, y, z), over the points: 1 = in step.
        for (int i = 0; i < (infoPairs.Count < 4 ? 0 : infoPairs.Min(p => p.Info.Length)); i++)
        {
            var values = infoPairs.Select(p => (double)p.Info[i]).ToArray();
            if (values.Any(x => !double.IsFinite(x)) || values.Max() - values.Min() < 1e-9)
                continue;
            line($"  volume info number {i}: in step with W x y z {string.Join(" ", Enumerable.Range(0, 4).Select(k => N(Correlation(values, infoPairs.Select(p => (double)p.Baked[k]).ToArray()))))}, "
                 + $"over it {string.Join(" ", Enumerable.Range(0, 4).Select(k => N(Slope(values, infoPairs.Select(p => (double)p.Baked[k]).ToArray()))))}");
        }
        Compare(pairs, "volume", line);
    }

    /// <summary>Each point's volume info entry for time 00 (high detail) as 32-bit words.</summary>
    private static Dictionary<int, int[]> IvInfo(GameArchives er, MapId map, Action<string> line)
    {
        var found = new Dictionary<int, int[]>();
        var path = MapBakedLight.IvInfoPath(map, "high");
        if (!er.Contains(path))
        {
            line("  no volume info");
            return found;
        }
        var files = BND4.Read(er.Read(path)).Files;
        foreach (var f in files)
        {
            var m = Regex.Match(ItemText.Leaf(f.Name), @"GIIV(\d{4})_(\d\d)", RegexOptions.IgnoreCase);
            if (!m.Success || m.Groups[2].Value != "00")
                continue;
            var bytes = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes;
            found[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)] = [.. Enumerable.Range(0, bytes.Length / 4).Select(i => BitConverter.ToInt32(bytes, i * 4))];
        }
        line($"  volume info: {files.Count} entries, {found.Count} of time 00, e.g. {(files.Count > 0 ? ItemText.Leaf(files[0].Name) : "none")}");
        return found;
    }

    /// <summary>A 32-bit word as the number it most likely is: a small whole number, else a float.</summary>
    private static string Word(int w) => Math.Abs((long)w) < 65536 ? w.ToString(CultureInfo.InvariantCulture)
        : BitConverter.Int32BitsToSingle(w).ToString("0.#####", CultureInfo.InvariantCulture);

    private static double Correlation(double[] a, double[] b)
    {
        double ma = a.Average(), mb = b.Average();
        double ab = a.Zip(b, (x, y) => (x - ma) * (y - mb)).Sum(), aa = a.Sum(x => (x - ma) * (x - ma)), bb = b.Sum(y => (y - mb) * (y - mb));
        return aa <= 0 || bb <= 0 ? 0 : ab / Math.Sqrt(aa * bb);
    }

    /// <summary>The factor that brings <paramref name="b"/> closest to <paramref name="a"/>.</summary>
    private static double Slope(double[] a, double[] b)
    {
        double bb = b.Sum(y => y * y);
        return bb <= 0 ? 0 : a.Zip(b, (x, y) => x * y).Sum() / bb;
    }

    /// <summary>The light volume <paramref name="stem"/> (_W, _X, _Y, _Z) at a place, as brightness; null outside the box.</summary>
    private static Vector4? At(Dictionary<string, TPF.Texture> textures, string stem, MSBE.Region.EnvironmentMapEffectBox box, Vector3 position)
    {
        var shape = (MSB.Shape.Box)box.Shape;
        var q = Vector3.Transform(position, MapLightAreas.ToLocal(box.Position, box.Rotation));
        var at = new Vector3(q.X / shape.Width + 0.5f, q.Y / shape.Height, q.Z / shape.Depth + 0.5f);
        if (at.X is < 0 or >= 1 || at.Y is < 0 or >= 1 || at.Z is < 0 or >= 1)
            return null;
        Span<float> c = stackalloc float[4];
        for (int i = 0; i < 4; i++)
        {
            if (!textures.TryGetValue($"{stem}_{"WXYZ"[i]}", out var t) || Texel(t.Bytes, at) is not { } p)
                return null;
            c[i] = EnvironmentCube.Sum.Lum(Coefficient(p));
        }
        return new Vector4(c[0], c[1], c[2], c[3]);
    }

    /// <summary>One texel of a BC7 volume texture, from its own block only (a whole room volume is too slow to decode).</summary>
    private static ColorRgba32? Texel(byte[] dds, Vector3 at)
    {
        var (offset, dxgi) = MapEnvironment.Layout(dds);
        if (offset < 0 || dxgi is not (MapEnvironment.DxgiBc7 or MapEnvironment.DxgiBc7Srgb))
            return null;
        int h = BitConverter.ToInt32(dds, 12), w = BitConverter.ToInt32(dds, 16);
        int bw = (w + 3) / 4, bh = (h + 3) / 4, d = (dds.Length - offset) / (bw * bh * 16);
        int x = (int)(at.X * w), y = (int)(at.Y * h), z = (int)(at.Z * d);
        if (d <= 0)
            return null;
        var block = dds.AsSpan(offset + (z * bh * bw + y / 4 * bw + x / 4) * 16, 16).ToArray();
        return new BCnEncoder.Decoder.BcDecoder().DecodeRaw(block, 4, 4, CompressionFormat.Bc7)[y % 4 * 4 + x % 4];
    }

    private static void Ds3Area(GameArchives ds3, string area, List<MapId> maps, Action<string> line)
    {
        var bhd = $"/map/{area}/gi_env_{area}.tpfbhd";
        var others = new[] { $"/map/{area}/{area}_envmap.tpf.dcx", $"/map/{area}/{area}_envmap.tpfbhd", $"/map/{area}/gi_envm_{area}.tpfbhd" }.Where(ds3.Contains).ToList();
        line($"  {bhd}: {(ds3.Contains(bhd) ? "there" : "missing")}{(others.Count > 0 ? "; also " + string.Join(", ", others) : "")}");
        var cubes = new List<(string Name, EnvironmentCube.Sum Sum)>();
        if (ds3.Contains(bhd))
        {
            var files = BXF4.Read(ds3.Read(bhd), ds3.Read(bhd[..^3] + "bdt")).Files;
            var rest = files.Where(f => !f.Name.Contains("_dol_", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
            line($"  {files.Count} files, {rest.Count} of them not lightmaps");
            foreach (var f in rest)
            {
                var bytes = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes;
                if (!TPF.Is(bytes))
                {
                    line($"  {ItemText.Leaf(f.Name)}: not a TPF ({bytes.Length} bytes)");
                    continue;
                }
                foreach (var t in TPF.Read(bytes).Textures)
                    Add(t);
            }
        }
        // The cubes themselves (found 2026-12-24 on the real files): /map/mXX/mXX_envmap.tpf.dcx, mXX_YY_GILMnnnn, 14 to 89 per area.
        var envmap = $"/map/{area}/{area}_envmap.tpf.dcx";
        if (ds3.Contains(envmap))
        {
            var raw = ds3.Read(envmap);
            foreach (var t in TPF.Read(DCX.Is(raw) ? DCX.Decompress(raw) : raw).Textures.OrderBy(t => t.Name, StringComparer.Ordinal))
                Add(t);
        }
        foreach (var map in maps)
            Ds3Map(ds3, map, cubes, maps.Count > 1, line);

        void Add(TPF.Texture t)
        {
            if (EnvironmentCube.Read(t.Bytes, out var why) is not { } cube)
            {
                line($"  {t.Name}: TPF format {t.Format} type {t.Type}, {why}");
                return;
            }
            line($"  {t.Name}: TPF format {t.Format}, point {PointOf(t.Name)}, {CubeText(cube, out var sum)}");
            cubes.Add((t.Name, sum));
        }
    }

    private static void Ds3Map(GameArchives ds3, MapId map, List<(string Name, EnvironmentCube.Sum Sum)> cubes, bool several, Action<string> line)
    {
        line($"  -- {map}");
        var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(map)));
        var points = new Dictionary<int, MSB3.Region.EnvironmentMapPoint>();
        foreach (var p in msb.Regions.EnvironmentMapPoints)
            points.TryAdd(MapLightAreas.NumberOf(p.Name), p);
        line($"  {points.Count} points (number:UnkT00) {string.Join(" ", points.OrderBy(p => p.Key).Select(p => $"{p.Key}:{p.Value.UnkT00}"))}");
        line($"  boxes (number:order>shared point) {string.Join(" ", MapLightAreas.Read(msb).OrderBy(a => a.Number).Select(a => $"{a.Number}:{a.Order}{(a.SharesPoint >= 0 ? ">" + a.SharesPoint : "")}"))}");
        line($"  map pieces by Env Map ID: {string.Join(" ", msb.Parts.MapPieces.GroupBy(p => p.Gparam.EnvMapID).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key} x{g.Count()}"))}");
        if (MapLightScale.ReadDs3(ds3, map) is { } gparam)
            foreach (var p in gparam.Groups.Where(g => g.Name1.Contains("Env Map", StringComparison.OrdinalIgnoreCase)).SelectMany(g => g.Params))
                line($"  {p.Name1}: {string.Join(" ", p.ValueIDs.Zip(p.Values).Take(16).Select(v => $"{v.First}={Convert.ToString(v.Second, CultureInfo.InvariantCulture)}"))}");

        if (MapBakedLight.ProbePath(ds3, map) is not { } probePath)
            return;
        var probes = MapBakedLight.ReadProbes(BTPB.Read(ds3.Read(probePath)), msb, []);
        line($"  probes turned {MapLighting.OffsetDegrees(msb):0.#} degrees by the map offset");
        var pairs = new List<Pair>();
        var mine = cubes.Where(c => !several || c.Name.Contains(map.ToString()[..6], StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var (name, sum) in mine)
        {
            if (!points.TryGetValue(PointOf(name), out var point))
                continue;
            var near = probes.Select(p => (p, d: Vector3.Distance(p.Position, point.Position))).Where(x => x.d < 4).OrderBy(x => x.d).Take(8).Select(x => x.p).ToList();
            if (near.Count == 0)
                continue;
            float Part(int k) => near.Average(p => EnvironmentCube.Sum.Lum(new Vector3(p.Sh[k], p.Sh[k + 1], p.Sh[k + 2])));
            pairs.Add(new Pair(name, sum, new Vector4(Part(0), Part(3), Part(6), Part(9))));
        }
        line($"  {mine.Count} cubes, {pairs.Count} with a point and probes within 4 m");
        Compare(pairs, "probes", line);
    }

    /// <summary>The baked light over the cube's mean, and how the two lean, over all pairs with light in both.</summary>
    private static void Compare(List<Pair> pairs, string what, Action<string> line)
    {
        var lit = pairs.Where(p => p.Baked.X > 0 && EnvironmentCube.Sum.Lum(p.Cube.Mean) > 1e-5f).ToList();
        if (lit.Count == 0)
        {
            line($"  no cube to compare with the {what}");
            return;
        }
        var ratios = lit.Select(p => (double)p.Baked.X / EnvironmentCube.Sum.Lum(p.Cube.Mean)).Order().ToArray();
        double P(double q) => ratios[(int)Math.Round(q * (ratios.Length - 1))];
        line($"  {what} over cube mean, {lit.Count} pairs: p10 {N(P(0.1))} p25 {N(P(0.25))} median {N(P(0.5))} p75 {N(P(0.75))} p90 {N(P(0.9))}");
        foreach (var p in lit.OrderByDescending(p => p.Baked.X).Take(6))
            line($"    {p.Name}: cube {N(EnvironmentCube.Sum.Lum(p.Cube.Mean))}, {what} {N(p.Baked.X)}");
        // A surface facing n gets Mean + 2 * Lean.n from the cube and W + XYZ.n from the baked light.
        var cube = lit.Select(p => 2 * p.Cube.Lean / EnvironmentCube.Sum.Lum(p.Cube.Mean)).ToList();
        var baked = lit.Select(p => new Vector3(p.Baked.Y, p.Baked.Z, p.Baked.W) / p.Baked.X).ToList();
        line($"  lean up: cube {N(cube.Average(v => v.Y))}, {what} {N(baked.Average(v => v.Y))}; same place, cube against {what}: {N(Fit(cube, baked, 0))} (1 = the same way)");
        var turns = Enumerable.Range(0, 72).SelectMany(i => new[] { (Degrees: i * 5, Mirror: false), (Degrees: i * 5, Mirror: true) })
            .Select(t => (t, fit: Fit(t.Mirror ? cube.Select(v => v with { X = -v.X }).ToList() : cube, baked, t.Degrees))).OrderByDescending(x => x.fit).Take(3);
        line($"  best turn about the vertical: {string.Join("; ", turns.Select(t => $"{t.t.Degrees} degrees{(t.t.Mirror ? " mirrored" : "")} ({N(t.fit)})"))}");
    }

    /// <summary>How alike two sets of horizontal directions are once the first is turned (-1 to 1).</summary>
    private static double Fit(List<Vector3> a, List<Vector3> b, float degrees)
    {
        var turn = Matrix4x4.CreateRotationY(degrees * MathF.PI / 180);
        double ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Count; i++)
        {
            var v = Vector3.TransformNormal(a[i], turn);
            ab += v.X * b[i].X + v.Z * b[i].Z;
            aa += v.X * v.X + v.Z * v.Z;
            bb += b[i].X * b[i].X + b[i].Z * b[i].Z;
        }
        return aa <= 0 || bb <= 0 ? 0 : ab / Math.Sqrt(aa * bb);
    }
}
