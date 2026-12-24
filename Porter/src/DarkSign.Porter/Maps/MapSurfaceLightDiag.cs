using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// "map-diag lightmaps [DS3 map...]": what DS3's lightmaps hold and whether <see cref="MapSurfaceLight"/> reads them
/// right, read-only, to Work\reports\map-diag\lightmaps.txt and lightmap-pieces.tsv.
/// <list type="bullet">
/// <item>The files: formats, HDR scales, how many placements find theirs.</item>
/// <item>The directions: light can only come from in front of the surface it was baked on, so the angle about the
/// vertical that best puts the stored directions in front of their surfaces is the turn DS3 gives them
/// (vDominantRotateParam). Measured on the directions the bake wrote (<see cref="Written"/>). Per piece in the table,
/// with every field of the piece that might decide it.</item>
/// <item>The size: the lightmap's light on floors against DS3's light probe just above, both by DS3's formulas.</item>
/// <item>The bonfires: the baked light on the floor around each, to compare with a DS3 frame.</item>
/// </list>
/// </summary>
public static class MapSurfaceLightDiag
{
    public static int Run(PorterContext ctx, List<string> args)
    {
        var maps = args.Count > 0 ? args.Select(MapId.Parse).ToList() : MapSlots.All.Select(s => s.Ds3).Distinct().ToList();
        var report = new StringBuilder();
        var pieces = new StringBuilder("map\tpart\tpoints\tturnFound\tleaning\tatNone\tatOffset\tverdict\tatlas\tbent\tcopies\tfields\n");
        void Line(string s) { report.AppendLine(s); Console.WriteLine(s); }
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        foreach (var area in maps.GroupBy(m => m.AreaFolder))
        {
            Try(Line, () => Files(ds3, area.Key, Line));
            foreach (var map in area)
                Try(Line, () => Map(ds3, map, Line, pieces));
        }
        var dir = ctx.WorkPath("reports", "map-diag");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "lightmaps.txt"), report.ToString());
        File.WriteAllText(Path.Combine(dir, "lightmap-pieces.tsv"), pieces.ToString());
        Console.WriteLine($"reports: {Path.Combine(dir, "lightmaps.txt")}, lightmap-pieces.tsv");
        return 0;
    }

    private static void Try(Action<string> line, Action body)
    {
        try { body(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { line($"  failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    private static string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
    private static string N(Vector3 v) => $"{N(v.X)} {N(v.Y)} {N(v.Z)}";
    private static float Lum(Vector3 v) => 0.2126f * v.X + 0.7152f * v.Y + 0.0722f * v.Z;

    private static string Spread(IEnumerable<float> values)
    {
        var v = values.Order().ToArray();
        return v.Length == 0 ? "none" : string.Join(" ", new[] { 0.05, 0.25, 0.5, 0.75, 0.95 }.Select(q => N(v[(int)((v.Length - 1) * q)])));
    }

    private static void Files(GameArchives ds3, string area, Action<string> line)
    {
        var store = new MapSurfaceLight.Store(ds3, area);
        line($"=== DS3 {area}: {store.Names.Count} lightmaps");
        line("  names: " + string.Join(", ", store.Names.Select(n => Regex.Replace(Regex.Replace(n, @"^\d+_m\d+", "N_mN"), @"atlas\d+", "atlasN"))
            .GroupBy(n => n).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key} x{g.Count()}")));
        var seen = new ConcurrentBag<(string Kind, bool First, Vector3? Hdr)>();
        Parallel.ForEach(store.Names, Parallelism.Options, name =>
        {
            if (store.Entry(name) is not { } t || t.Bytes.Length < 148)
                return;
            var four = Encoding.ASCII.GetString(t.Bytes, 84, 4);
            var kind = $"{(four == "DX10" ? "DXGI " + BitConverter.ToInt32(t.Bytes, 128) : four.TrimEnd('\0'))} (TPF {t.Format})";
            seen.Add((kind, name.Contains("_dol_00", StringComparison.OrdinalIgnoreCase), MapSurfaceLight.HdrScale(t)));
        });
        foreach (var first in new[] { true, false })
        {
            var of = seen.Where(s => s.First == first).ToList();
            line($"  dol_0{(first ? 0 : 1)}: {of.Count}; " + string.Join(", ", of.GroupBy(s => s.Kind).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} x{g.Count()}"))
                 + $"; HDR scale on {of.Count(s => s.Hdr is not null)}, 5/25/50/75/95%: {Spread(of.Where(s => s.Hdr is not null).Select(s => Lum(s.Hdr!.Value)))}");
        }
    }

    private static void Map(GameArchives ds3, MapId map, Action<string> line, StringBuilder table)
    {
        var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(map)));
        var gparam = MapLightScale.ReadDs3(ds3, map);
        var decode = MapSurfaceLight.DecodeOf(gparam);
        float sh = MapLightScale.ShOf(gparam) ?? 1;
        float offsetDegrees = MapLighting.OffsetDegrees(msb);
        line($"--- {map}: Dominant Light {N(decode.Scale)}, offset {N(decode.Offset)}, SH {N(sh)}; map offset {N(offsetDegrees)} degrees");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var pieces = MapSurfaceLight.Pieces(msb);
        var tally = new MapSurfaceLight.Tally();
        var points = MapSurfaceLight.Read(ds3, map, pieces, _ => 1f, tally);
        line($"  {tally.Line}; {points.Count:N0} points, {tally.Unlit} materials without a lightmap, {tally.NoUv} without a second UV; {clock.Elapsed.TotalSeconds:0} s");
        if (points.Count == 0)
            return;
        var lit = points.Where(p => Lum(p.Light) > 1e-5f).ToList();
        line($"  lit points {lit.Count:N0}; light before the map's scale 5/25/50/75/95%: {Spread(lit.Select(p => Lum(p.Light)))}");
        line($"  sharpness as stored: {Spread(lit.Select(p => p.Sharpness))}; sun mask: {Spread(points.Select(p => p.SunMask))}, 0 on {points.Count(p => p.SunMask < 0.01f) * 100.0 / points.Count:0}%");
        // (0, 0, 0) is no direction at all: it reads as (-1, -1, -1).
        static bool None(MapSurfaceLight.Point p) => p.Direction is { X: < -0.95f, Y: < -0.95f, Z: < -0.95f };
        var none = lit.Where(None).ToList();
        line($"  directions stored as black: {none.Count * 100.0 / lit.Count:0.0}% of lit points, holding {none.Sum(p => (double)Lum(p.Light)) * 100 / lit.Sum(p => (double)Lum(p.Light)):0.0}% of the light; length of the rest: {Spread(lit.Where(p => !None(p)).Select(p => p.Direction.Length()))}");
        static List<MapSurfaceLight.Point> Units(IEnumerable<MapSurfaceLight.Point> points) =>
            points.Where(p => p.Direction.Length() > 0.3f).Select(p => p with { Direction = Vector3.Normalize(p.Direction) }).ToList();
        var told = Units(lit.Where(p => !None(p)));
        line($"  mean direction on floors {N(Mean(told.Where(p => p.Normal.Y > 0.9f)))}; on ceilings {N(Mean(told.Where(p => p.Normal.Y < -0.9f)))}; on walls facing +x {N(Mean(told.Where(p => p.Normal.X > 0.9f)))}, +z {N(Mean(told.Where(p => p.Normal.Z > 0.9f)))}");
        var written = lit.Where(p => !None(p)).GroupBy(p => p.Part).Select(g => (Part: g.Key, Points: Written([.. g], out bool bent), Bent: bent)).ToList();
        var bentParts = written.Where(w => w.Bent).Select(w => w.Part).ToHashSet();
        told = Units(written.SelectMany(w => w.Points));
        line($"  directions that went through the sRGB curve: on {bentParts.Count} of {written.Count} pieces; as the bake wrote them, length {Spread(written.SelectMany(w => w.Points).Select(p => p.Direction.Length()))}; "
             + string.Join("; ", told.GroupBy(p => (p.Atlas, Bent: bentParts.Contains(p.Part))).OrderBy(g => g.Key).Select(g =>
                 $"{(g.Key.Atlas ? "atlas" : "own lightmap")}{(g.Key.Bent ? ", bent" : "")}: best turn {Best(g)}, in front with no turn {Front([.. g], Vector3.One, 0)}, with the offset {Front([.. g], Vector3.One, offsetDegrees)}")));
        foreach (var (name, flip) in new[] { ("as stored", Vector3.One), ("x mirrored", new Vector3(-1, 1, 1)), ("y mirrored", new Vector3(1, -1, 1)) })
        {
            var (turn, leaning) = Turn(told.Select(p => (p.Normal, p.Direction * flip)));
            line($"  {name}: best turn {turn:0} degrees (leaning {leaning:0.00}); in front of the surface, no turn {Front(told, flip, 0)}, the map's offset {Front(told, flip, offsetDegrees)}");
        }
        PieceTable(map, pieces, told, bentParts, offsetDegrees, line, table);
        Floors(ds3, map, msb, lit, decode, sh, offsetDegrees, line);
        var (places, placesLine) = MapLightPlaces.Read(ds3, map, msb);
        if (places is not null)
            line($"  {placesLine}; they hold on {points.Count(p => places.At(p.Position, p.Normal) is not null) * 100.0 / points.Count:0.0}% of the surfaces");
        Bonfires(msb, points, decode, places, offsetDegrees, line);
    }

    private static string Best(IEnumerable<MapSurfaceLight.Point> points)
    {
        var (turn, leaning) = Turn(points.Select(p => (p.Normal, p.Direction)));
        return $"{turn:0} degrees (leaning {leaning:0.00})";
    }

    /// <summary>
    /// A piece's directions as the bake wrote them. Some maps' went through the sRGB curve on the way into the texture,
    /// which bends them towards (-1, -1, -1); DS3's shaders read them so, but only the ones the bake meant tell which way
    /// they are turned. Directions have length 1, so the reading whose lengths are nearer to 1 is the bake's.
    /// </summary>
    public static List<MapSurfaceLight.Point> Written(List<MapSurfaceLight.Point> piece, out bool bent)
    {
        static float Curve(float c) => c <= 0.0031308f ? MathF.Max(c, 0) * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f;
        static float Off(List<MapSurfaceLight.Point> points) => points.Select(p => MathF.Abs(p.Direction.Length() - 1)).Order().ElementAt(points.Count / 2);
        var undone = piece.Select(p =>
        {
            var c = (p.Direction + Vector3.One) / 2;
            return p with { Direction = new Vector3(Curve(c.X), Curve(c.Y), Curve(c.Z)) * 2 - Vector3.One };
        }).ToList();
        bent = piece.Count > 0 && Off(undone) < Off(piece);
        return bent ? undone : piece;
    }

    private static Vector3 Mean(IEnumerable<MapSurfaceLight.Point> points)
    {
        var sum = Vector3.Zero;
        int n = 0;
        foreach (var p in points)
        {
            sum += p.Direction;
            n++;
        }
        return n == 0 ? sum : sum / n;
    }

    private static string Front(List<MapSurfaceLight.Point> points, Vector3 flip, float degrees)
    {
        var m = Matrix4x4.CreateRotationY(degrees * MathF.PI / 180);
        double sum = 0;
        int front = 0;
        foreach (var p in points)
        {
            float d = Vector3.Dot(p.Normal, Vector3.TransformNormal(p.Direction * flip, m));
            sum += d;
            front += d > 0 ? 1 : 0;
        }
        return points.Count == 0 ? "-" : $"{front * 100.0 / points.Count:0.0}% (mean cosine {sum / points.Count:0.000})";
    }

    /// <summary>The turn about the vertical that best lines directions up with the surfaces they light, and how much of their
    /// sideways parts then agree (0 to 1).</summary>
    public static (float Degrees, float Leaning) Turn(IEnumerable<(Vector3 Normal, Vector3 Direction)> points)
    {
        double along = 0, across = 0, size = 0;
        foreach (var (n, d) in points)
        {
            along += n.X * d.X + n.Z * d.Z;
            across += n.X * d.Z - n.Z * d.X;
            size += Math.Sqrt((n.X * n.X + n.Z * n.Z) * (d.X * d.X + d.Z * d.Z));
        }
        return size <= 0 ? (0, 0) : ((float)(Math.Atan2(across, along) * 180 / Math.PI), (float)(Math.Sqrt(along * along + across * across) / size));
    }

    /// <summary>Each piece's own turn, and which of its fields tells the turned pieces from the others.</summary>
    private static void PieceTable(MapId map, List<MSB3.Part.MapPiece> pieces, List<MapSurfaceLight.Point> told, HashSet<int> bentParts, float offsetDegrees,
        Action<string> line, StringBuilder table)
    {
        var copies = pieces.GroupBy(p => p.ModelName).ToDictionary(g => g.Key, g => g.Count());
        var turned = Matrix4x4.CreateRotationY(offsetDegrees * MathF.PI / 180);
        var known = new List<(bool Turned, Dictionary<string, string> Fields)>();
        foreach (var g in told.GroupBy(p => p.Part).OrderBy(g => g.Key))
        {
            var piece = pieces[g.Key];
            var (degrees, leaning) = Turn(g.Select(p => (p.Normal, p.Direction)));
            double none = g.Average(p => Vector3.Dot(p.Normal, p.Direction));
            double offset = g.Average(p => Vector3.Dot(p.Normal, Vector3.TransformNormal(p.Direction, turned)));
            float toNone = MathF.Abs(MathF.IEEERemainder(degrees, 360)), toOffset = MathF.Abs(MathF.IEEERemainder(degrees - offsetDegrees, 360));
            bool sure = MathF.Abs(offsetDegrees) > 5 && g.Count() >= 200 && leaning > 0.3f && MathF.Min(toNone, toOffset) < MathF.Abs(offsetDegrees) / 4;
            var fields = Fields(piece);
            fields["(copies of the model)"] = copies[piece.ModelName] > 1 ? "more" : "one";
            fields["(atlas)"] = g.Any(p => p.Atlas) ? "yes" : "no";
            fields["(directions bent)"] = bentParts.Contains(g.Key) ? "yes" : "no";
            fields["(turn y)"] = piece.Rotation.Y == 0 ? "0" : MathF.Abs(MathF.IEEERemainder(piece.Rotation.Y - offsetDegrees, 360)) < 0.5f ? "the offset's" : "other";
            fields["(name's last digits)"] = Regex.Match(piece.Name, @"_(\d+)$").Groups[1].Value is { Length: > 3 } s ? s[..1] + "xxx" : "none";
            fields["(at the origin)"] = piece.Position == Vector3.Zero ? "yes" : "no";
            if (sure)
                known.Add((toOffset < toNone, fields));
            table.AppendLine(string.Join('\t', map, piece.Name, g.Count(), N(MathF.Round(degrees, 1)), N(Math.Round(leaning, 2)), N(Math.Round(none, 3)), N(Math.Round(offset, 3)),
                sure ? toOffset < toNone ? "offset" : "none" : "", g.Any(p => p.Atlas) ? "yes" : "no", bentParts.Contains(g.Key) ? "yes" : "no", copies[piece.ModelName],
                string.Join(' ', fields.Where(f => !f.Key.StartsWith('(')).Select(f => $"{f.Key}={f.Value}"))));
        }
        line($"  pieces whose turn is clear: {known.Count(k => k.Turned)} by the map's offset, {known.Count(k => !k.Turned)} not at all");
        if (known.All(k => k.Turned) || known.All(k => !k.Turned))
            return;
        // How well each field alone tells the two apart: the share it gets right naming each value's majority.
        var scores = known.SelectMany(k => k.Fields.Keys).Distinct().Select(name =>
        {
            var values = known.GroupBy(k => k.Fields.GetValueOrDefault(name) ?? "").ToList();
            int right = values.Sum(v => Math.Max(v.Count(k => k.Turned), v.Count(k => !k.Turned)));
            return (Name: name, Right: right / (double)known.Count, Values: values);
        }).Where(s => s.Values.Count <= Math.Max(8, known.Count / 10)).OrderByDescending(s => s.Right).ThenBy(s => s.Values.Count).Take(8);
        foreach (var s in scores)
            line($"    {s.Name}: {s.Right:P0} right; " + string.Join(", ", s.Values.OrderByDescending(v => v.Count()).Take(6).Select(v => $"{v.Key}: {v.Count(k => k.Turned)} turned, {v.Count(k => !k.Turned)} not")));
    }

    private static Dictionary<string, string> Fields(MSB3.Part.MapPiece piece)
    {
        var result = new Dictionary<string, string>();
        void Add(string prefix, object o, int depth)
        {
            foreach (var p in o.GetType().GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0))
            {
                var v = p.GetValue(o);
                if (v is null || v is string && p.Name is "Name" or "ModelName" or "SibPath" or "Placeholder")
                    continue;
                if (v is Array a)
                    result[prefix + p.Name] = string.Join(',', a.Cast<object>());
                else if (v is Vector3 or string || p.PropertyType.IsPrimitive || p.PropertyType.IsEnum)
                    result[prefix + p.Name] = Convert.ToString(v, CultureInfo.InvariantCulture)!;
                else if (depth == 0 && p.PropertyType.IsClass)
                    Add(prefix + p.Name + ".", v, 1);
            }
        }
        Add("", piece, 0);
        return result;
    }

    /// <summary>The lightmap's light on floors against DS3's nearest probe above them.</summary>
    private static void Floors(GameArchives ds3, MapId map, MSB3 msb, List<MapSurfaceLight.Point> lit, MapSurfaceLight.Decode decode, float sh, float offsetDegrees, Action<string> line)
    {
        if (MapBakedLight.ProbePath(ds3, map) is not { } path)
            return;
        var probes = MapBakedLight.ReadProbes(BTPB.Read(ds3.Read(path)), msb, []);
        const float cell = 3;
        static (int, int, int) Cell(Vector3 p) => ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell), (int)MathF.Floor(p.Z / cell));
        var grid = probes.ToLookup(p => Cell(p.Position));
        var pairs = new List<(float Map, float Probe, int Sun)>();
        foreach (var p in lit.Where((p, i) => p.Normal.Y > 0.9f && i % 5 == 0))
        {
            var from = p.Position + new Vector3(0, 1, 0);
            var (cx, cy, cz) = Cell(from);
            MapBakedLight.Probe? best = null;
            float bestAt = 2.5f;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        foreach (var q in grid[(cx + x, cy + y, cz + z)])
                            if (q.Position.Y > p.Position.Y + 0.2f && Vector3.Distance(q.Position, from) is var d && d < bestAt)
                                (best, bestAt) = (q, d);
            if (best is not { } probe)
                continue;
            float Up(int ch) => MathF.Max(probe.Sh[6 + ch] + probe.Sh[ch], 0) * MapBakedLight.Ds3ProbeUnit * sh;
            pairs.Add((Lum(On(p, p.Normal, decode, 0)), Lum(new Vector3(Up(0), Up(1), Up(2))), probe.SunMask));
        }
        foreach (var (name, of) in new[] { ("open sun", pairs.Where(p => p.Sun >= 768).ToList()), ("part sun", pairs.Where(p => p.Sun is > 0 and < 768).ToList()), ("no sun", pairs.Where(p => p.Sun == 0).ToList()) })
            if (of.Count > 0)
                line($"  floors with a probe above ({name}, {of.Count:N0}): lightmap light {Spread(of.Select(p => p.Map))}; probe light {Spread(of.Select(p => p.Probe))}; ratio of the means {N(of.Average(p => (double)p.Map) / Math.Max(1e-9, of.Average(p => (double)p.Probe)))}");
    }

    /// <summary>A point's baked light on a surface with normal <paramref name="normal"/>, by DS3's formula.</summary>
    private static Vector3 On(MapSurfaceLight.Point p, Vector3 normal, MapSurfaceLight.Decode decode, float degrees)
    {
        var (light, s) = p.Decoded(decode);
        var d = p.Direction.Length() > 1e-4f ? Vector3.Normalize(p.Direction) : Vector3.Zero;
        d = Vector3.TransformNormal(d, Matrix4x4.CreateRotationY(degrees * MathF.PI / 180));
        return light * ((1 - s) + s * Math.Clamp(Vector3.Dot(normal, d), 0, 1));
    }

    private static void Bonfires(MSB3 msb, List<MapSurfaceLight.Point> points, MapSurfaceLight.Decode decode, MapLightPlaces? places, float offsetDegrees, Action<string> line)
    {
        foreach (var part in msb.Parts.GetEntries().Where(p => p.EntityID % 1000 is >= 950 and < 960 && p is not MSB3.Part.MapPiece).OrderBy(p => p.EntityID))
        {
            var near = points.Where(p => MathF.Abs(p.Position.Y - part.Position.Y) < 1.5f && Vector3.Distance(p.Position, part.Position) < 6).ToList();
            var floor = near.Where(p => p.Normal.Y > 0.8f).ToList();
            var wall = near.Where(p => MathF.Abs(p.Normal.Y) < 0.3f).ToList();
            string Of(List<MapSurfaceLight.Point> of)
            {
                if (of.Count == 0)
                    return "none";
                Vector3 light = Vector3.Zero, drawn = Vector3.Zero, d = Vector3.Zero;
                float s = 0, mask = 0, own = 0;
                foreach (var p in of)
                {
                    light += p.Light;
                    var place = places?.At(p.Position, p.Normal);
                    var here = On(p, p.Normal, place?.Decode ?? decode, p.Atlas ? offsetDegrees : 0) * (place?.Light ?? 1);
                    drawn += here;
                    own += place is null ? 0 : 1;
                    d += p.Direction;
                    s += p.Sharpness;
                    mask += p.SunMask;
                }
                float n = of.Count;
                return $"{of.Count} points, L {N(light / n)}, light {N(drawn / n)}{(own > 0 ? $" ({own / n:P0} by a place's own settings)" : "")}, direction {N(d / n)}, sharpness {N(s / n)}, mask {N(mask / n)}";
            }
            line($"  spot {part.EntityID} ({N(part.Position)}): floor {Of(floor)}; walls {Of(wall)}");
        }
    }
}
