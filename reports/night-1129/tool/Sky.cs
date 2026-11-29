// night1129 sky <out dir>: read-only. What m30_00's mostly-"low" pieces stand for (own map, m30_01, m34_01).
// Same inputs as the porter's MapStandIns.Find (MapStandInsDiag.Report): DS3 MSB + MapModelPort.Describe of every mapbnd FLVER.
// Uses the built porter (DarkSign.Porter.Maps) and SoulsFormats (JKAnderson / soulsmods, SoulsFormatsNEXT).
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using DarkSign.Porter;
using DarkSign.Porter.Maps;
using SoulsFormats;

static class Sky
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const float Near = 3f;          // metres, part 2
    const float SmallSide = 60f;    // part 2, second set of columns: only boxes whose longest side is at most this

    sealed class Map
    {
        public MapId Id; public MSB3 Msb; public MapStandIns.Result Result;
        public Dictionary<string, List<MapModelPort.MeshInfo>> Meshes;
        public Dictionary<string, MapStandIns.PieceBox> Box;
    }

    static readonly MethodInfo DescribeM = typeof(MapModelPort).GetMethod("Describe", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public, new[] { typeof(FLVER2) });
    static List<MapModelPort.MeshInfo> Describe(FLVER2 f) => (List<MapModelPort.MeshInfo>)DescribeM.Invoke(null, new object[] { f });

    static Map Load(GameArchives ds3, string id)
    {
        var map = MapId.Parse(id);
        var msb = MSB3.Read(ds3.Read(MapPorter.MsbPath(map)));
        var meshes = new Dictionary<string, List<MapModelPort.MeshInfo>>(StringComparer.OrdinalIgnoreCase);
        foreach (var model in msb.Parts.MapPieces.Select(p => p.ModelName).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var number = MapPorter.ModelNumber(model);
            var path = MapPorter.Ds3MapBndPath(map, number);
            if (!ds3.Contains(path)) continue;
            var list = new List<MapModelPort.MeshInfo>();
            foreach (var file in BND4.Read(ds3.Read(path)).Files.Where(f => FLVER2.Is(f.Bytes)))
                list.AddRange(Describe(FLVER2.Read(file.Bytes)));
            meshes[number] = list;
        }
        bool layerOk = MsbPort.BaseLayerMeans(msb);
        var skip = msb.Parts.MapPieces.Where(p => MsbPort.HelperKind(p, layerOk) is not null).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var result = MapStandIns.Find(msb, meshes, skip);     // no floor: it only matters for far views / backdrops, not for low pieces
        Console.WriteLine($"{id}: {msb.Parts.MapPieces.Count} pieces, {meshes.Count} models, {skip.Count} helpers, {result.Pieces.Count} boxes ({result.Pieces.Count(p => p.Low)} low), {msb.Parts.Collisions.Count} collisions");
        return new Map { Id = map, Msb = msb, Result = result, Meshes = meshes, Box = result.Pieces.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First()) };
    }

    static bool Bit(ulong[] b, int i) => (b[i / 64] & (1UL << (i % 64))) != 0;
    static int Count(ulong[] bits) => bits.Sum(b => BitOperations.PopCount(b));
    static bool Overlaps(ulong[] a, ulong[] b) { for (int i = 0; i < a.Length && i < b.Length; i++) if ((a[i] & b[i]) != 0) return true; return false; }
    static string V(Vector3 v) => string.Create(Inv, $"{v.X:0.0}\t{v.Y:0.0}\t{v.Z:0.0}");
    static string Pc(long n, long of) => of == 0 ? "-" : (100.0 * n / of).ToString("0.0", Inv);

    // MapNeighbourCopies.Inside (private there): detailed pieces whose centre is inside s's box grown by 1 m.
    static long Inside(MapStandIns.PieceBox s, IReadOnlyList<MapStandIns.PieceBox> pieces, out int count)
    {
        count = 0; long vertices = 0;
        foreach (var d in pieces)
        {
            if (d.Low || ReferenceEquals(d, s) || d.Name == s.Name && d.Min == s.Min) continue;
            var centre = (d.Min + d.Max) / 2;
            if (Vector3.Clamp(centre, s.Min - Vector3.One, s.Max + Vector3.One) != centre) continue;
            count++; vertices += d.Vertices;
        }
        return vertices;
    }

    static Matrix4x4 World(MSB3.Part piece)     // MapStandIns.WorldBox's matrix
    {
        const float rad = MathF.PI / 180;
        var r = piece.Rotation;
        var scale = piece.Scale == Vector3.Zero ? Vector3.One : piece.Scale;
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationX(r.X * rad) * Matrix4x4.CreateRotationZ(r.Z * rad)
               * Matrix4x4.CreateRotationY(r.Y * rad) * Matrix4x4.CreateTranslation(piece.Position);
    }

    sealed class Boxes
    {
        public Vector3[] Min, Max; public bool[] Small;
        public Boxes(IEnumerable<MapStandIns.PieceBox> p)
        {
            var l = p.ToList();
            Min = l.Select(x => x.Min - new Vector3(Near)).ToArray(); Max = l.Select(x => x.Max + new Vector3(Near)).ToArray();
            Small = l.Select(x => { var s = x.Max - x.Min; return MathF.Max(s.X, MathF.Max(s.Y, s.Z)) <= SmallSide; }).ToArray();
        }
        // returns 0 none, 1 only a big box, 2 a small box
        public int Hit(Vector3 v)
        {
            int best = 0;
            for (int i = 0; i < Min.Length; i++)
            {
                var a = Min[i]; var b = Max[i];
                if (v.X < a.X || v.X > b.X || v.Y < a.Y || v.Y > b.Y || v.Z < a.Z || v.Z > b.Z) continue;
                if (Small[i]) return 2;
                best = 1;
            }
            return best;
        }
        public Boxes Around(Vector3 min, Vector3 max)
        {
            var keep = Enumerable.Range(0, Min.Length).Where(i => Min[i].X <= max.X && min.X <= Max[i].X && Min[i].Y <= max.Y && min.Y <= Max[i].Y && Min[i].Z <= max.Z && min.Z <= Max[i].Z).ToArray();
            return new Boxes(Array.Empty<MapStandIns.PieceBox>()) { Min = keep.Select(i => Min[i]).ToArray(), Max = keep.Select(i => Max[i]).ToArray(), Small = keep.Select(i => Small[i]).ToArray() };
        }
    }

    public static void Run(PorterContext ctx, string outDir)
    {
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var hw = Load(ds3, "m30_00_00_00");
        var lc = Load(ds3, "m30_01_00_00");
        var ga = Load(ds3, "m34_01_00_00");
        var cols = hw.Msb.Parts.Collisions;
        var parts = hw.Msb.Parts.MapPieces.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        var shown = hw.Result.Pieces.ToDictionary(p => p.Name, p => MapStandIns.ShownFrom(parts[p.Name], cols));
        var verdict = hw.Result.Verdicts.Where(v => !v.FarView).ToDictionary(v => v.Part);
        var low = hw.Result.Pieces.Where(p => p.Low).OrderBy(p => p.Name, StringComparer.Ordinal).ToList();
        // Find's detailed set: not low, drawn from at least one collision.
        var detailed = hw.Result.Pieces.Where(p => !p.Low && Count(shown[p.Name]) > 0).ToList();

        // ---- 1
        var t1 = new StringBuilder("piece\tmodel\tminX\tminY\tminZ\tmaxX\tmaxY\tmaxZ\tvertices\tcollisions DS3 draws it from\tcovered (own detailed inside, never drawn with it)\tcoveredVertices\tinsideVertices (own detailed inside, drawn with it or not)\tverdict\treason\town inside by the neighbour test: pieces\town inside by the neighbour test: vertices\tm30_01 detailed inside: pieces\tm30_01 detailed inside: vertices\tm34_01 detailed inside: pieces\tm34_01 detailed inside: vertices\tneighbour-copy test (3 maps only)\n");
        foreach (var s in low)
        {
            verdict.TryGetValue(s.Name, out var v);
            long insideV = 0;
            if (Count(shown[s.Name]) > 0)
                foreach (var d in detailed)
                {
                    if (d.Name == s.Name) continue;
                    var c = (d.Min + d.Max) / 2;
                    if (Vector3.Clamp(c, s.Min - Vector3.One, s.Max + Vector3.One) == c) insideV += d.Vertices;
                }
            long own = Inside(s, hw.Result.Pieces, out int ownN);
            long l1 = Inside(s, lc.Result.Pieces, out int n1);
            long l2 = Inside(s, ga.Result.Pieces, out int n2);
            string Copy(string name, long cv, int n) => n >= MapStandIns.MinCovered && cv * 4 >= s.Vertices && cv > own ? name : null;
            var copy = new[] { (Copy("m30_01", l1, n1), l1), (Copy("m34_01", l2, n2), l2) }.Where(x => x.Item1 != null).OrderByDescending(x => x.Item2).Select(x => x.Item1).FirstOrDefault() ?? "no";
            t1.Append($"{s.Name}\t{parts[s.Name].ModelName}\t{V(s.Min)}\t{V(s.Max)}\t{s.Vertices}\t{v?.Collisions ?? Count(shown[s.Name])}\t{v?.Covered}\t{v?.CoveredVertices}\t{insideV}\t{(v is null ? "not judged" : v.LeftOut ? "left out" : "kept")}\t{v?.Reason}\t{ownN}\t{own}\t{n1}\t{l1}\t{n2}\t{l2}\t{(copy == "no" ? "no" : "copy of " + copy)}\n");
        }
        File.WriteAllText(Path.Combine(outDir, "m30_00-low-pieces.tsv"), t1.ToString());

        // ---- 2
        var lcBoxes = new Boxes(lc.Result.Pieces.Where(p => !p.Low));
        var gaBoxes = new Boxes(ga.Result.Pieces.Where(p => !p.Low));
        var t2 = new StringBuilder("piece\tverdict\tvertices read\t% near (a) own detailed never drawn with it\t% near (b) own detailed drawn with it\t% near (c) m30_01 detailed\t% near (d) m34_01 detailed\t% (e) none\t% only a\t% only b\t% only c\t% only d\t% a or b (own map)\t% c or d and not a or b\t"
            + $"SMALL BOXES ONLY (longest side <= {SmallSide:0} m): % a\t% b\t% c\t% d\t% e none\t% c or d and not a or b\n");
        var flvers = new Dictionary<string, List<Vector3[]>>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in low)
        {
            var part = parts[s.Name];
            var number = MapPorter.ModelNumber(part.ModelName);
            if (!flvers.TryGetValue(number, out var meshVerts))
            {
                meshVerts = new();
                foreach (var file in BND4.Read(ds3.Read(MapPorter.Ds3MapBndPath(hw.Id, number))).Files.Where(f => FLVER2.Is(f.Bytes)))
                    foreach (var mesh in FLVER2.Read(file.Bytes).Meshes)
                        meshVerts.Add(mesh.Vertices.Select(x => x.Position).ToArray());
                flvers[number] = meshVerts;
            }
            var m = World(part);
            var verts = meshVerts.SelectMany(x => x).Select(p => Vector3.Transform(p, m)).ToArray();
            var mine = shown[s.Name];
            var a = new Boxes(detailed.Where(d => d.Name != s.Name && !Overlaps(shown[d.Name], mine))).Around(s.Min, s.Max);
            var b = new Boxes(detailed.Where(d => d.Name != s.Name && Overlaps(shown[d.Name], mine))).Around(s.Min, s.Max);
            var c = lcBoxes.Around(s.Min, s.Max); var d2 = gaBoxes.Around(s.Min, s.Max);
            var hits = new byte[verts.Length][];
            Parallel.For(0, verts.Length, i => hits[i] = new[] { (byte)a.Hit(verts[i]), (byte)b.Hit(verts[i]), (byte)c.Hit(verts[i]), (byte)d2.Hit(verts[i]) });
            long N(Func<byte[], bool> f) => hits.LongCount(f);
            long n = verts.Length;
            string Row(int min) => string.Join("\t", new[] {
                N(h => h[0] >= min), N(h => h[1] >= min), N(h => h[2] >= min), N(h => h[3] >= min), N(h => h.All(x => x < min)) }.Select(x => Pc(x, n)));
            verdict.TryGetValue(s.Name, out var v);
            t2.Append($"{s.Name}\t{(v is null ? "not judged" : v.LeftOut ? "left out" : "kept")}\t{n}\t{Row(1)}\t"
                + $"{Pc(N(h => h[0] > 0 && h[1] == 0 && h[2] == 0 && h[3] == 0), n)}\t{Pc(N(h => h[1] > 0 && h[0] == 0 && h[2] == 0 && h[3] == 0), n)}\t{Pc(N(h => h[2] > 0 && h[0] == 0 && h[1] == 0 && h[3] == 0), n)}\t{Pc(N(h => h[3] > 0 && h[0] == 0 && h[1] == 0 && h[2] == 0), n)}\t"
                + $"{Pc(N(h => h[0] > 0 || h[1] > 0), n)}\t{Pc(N(h => (h[2] > 0 || h[3] > 0) && h[0] == 0 && h[1] == 0), n)}\t"
                + $"{Row(2)}\t{Pc(N(h => (h[2] == 2 || h[3] == 2) && h[0] < 2 && h[1] < 2), n)}\n");
            if (n != s.Vertices) Console.WriteLine($"  note {s.Name}: read {n} vertices, box list says {s.Vertices}");
        }
        File.WriteAllText(Path.Combine(outDir, "m30_00-low-pieces-by-vertex.tsv"), t2.ToString());

        // ---- 3
        var t3 = new StringBuilder();
        string Prop(object o, string name) => o.GetType().GetProperty(name)?.GetValue(o)?.ToString();
        t3.AppendLine("== m30_00 bonfire parts (talker c1000 with a bonfire entity ..095n, and objects of the bonfire model), with the collision the MSB puts each on");
        foreach (var e in hw.Msb.Parts.Enemies.Where(e => e.ModelName.StartsWith("c1000", StringComparison.OrdinalIgnoreCase)))
            t3.AppendLine(string.Create(Inv, $"  enemy {e.Name} entity {e.EntityID} pos ({e.Position.X:0.00},{e.Position.Y:0.00},{e.Position.Z:0.00}) collision {Prop(e, "CollisionName") ?? Prop(e, "CollisionPartName")} talk {Prop(e, "TalkID")}"));
        foreach (var o in hw.Msb.Parts.Objects.Where(o => o.ModelName.StartsWith("o000100", StringComparison.OrdinalIgnoreCase) || (o.EntityID % 10000 >= 1950 && o.EntityID % 10000 < 1970)))
            t3.AppendLine(string.Create(Inv, $"  object {o.Name} model {o.ModelName} entity {o.EntityID} pos ({o.Position.X:0.00},{o.Position.Y:0.00},{o.Position.Z:0.00}) collision {Prop(o, "CollisionName") ?? Prop(o, "CollisionPartName")}"));
        try
        {
            var rows = ctx.LoadParams(PorterGame.DarkSouls3).Get("BonfireWarpParam").Rows;
            t3.AppendLine("== DS3 BonfireWarpParam rows whose cells mention a 300xxxx entity");
            foreach (var row in rows)
            {
                var cells = row.Cells.Select(c => $"{c.Def.InternalName}={Convert.ToString(c.Value, Inv)}").ToList();
                if (cells.Any(c => System.Text.RegularExpressions.Regex.IsMatch(c, @"=300\d{4}$")))
                    t3.AppendLine($"  row {row.ID} \"{row.Name}\": {string.Join("; ", cells.Where(c => !c.EndsWith("=0") && !c.EndsWith("=-1")))}");
            }
        }
        catch (Exception ex) { t3.AppendLine($"BonfireWarpParam not read: {ex.Message}"); }
        t3.AppendLine();
        foreach (var name in new[] { "m980016_9500", "m980006_9500", "m900065_4000", "m900200_1000" })
        {
            if (!parts.TryGetValue(name, out var p)) { t3.AppendLine($"== {name}: NOT in m30_00's MSB"); continue; }
            var bits = MapStandIns.ShownFrom(p, cols);
            var from = Enumerable.Range(0, cols.Count).Where(i => Bit(bits, i)).Select(i => cols[i].Name).ToList();
            hw.Box.TryGetValue(name, out var box);
            verdict.TryGetValue(name, out var v);
            t3.AppendLine($"== {name} (model {p.ModelName}; {(box is null ? "no box" : $"{box.Vertices} vertices, low {box.Low}")}; verdict {(v is null ? "not judged as a low piece" : v.LeftOut ? "left out" : "kept")}; draw groups {string.Join(" ", p.DrawGroups.Select(x => x.ToString("X8")))})");
            t3.AppendLine($"  drawn from {from.Count} of {cols.Count} collisions: {string.Join(" ", from)}");
            t3.AppendLine($"  NOT drawn from {cols.Count - from.Count}: {string.Join(" ", cols.Select(c => c.Name).Except(from))}");
        }
        t3.AppendLine();
        t3.AppendLine("== all m30_00 collisions: name, position, display groups");
        foreach (var c in cols)
            t3.AppendLine(string.Create(Inv, $"  {c.Name} model {c.ModelName} pos ({c.Position.X:0.0},{c.Position.Y:0.0},{c.Position.Z:0.0}) disp {string.Join(" ", c.DispGroups.Select(x => x.ToString("X8")))}"));
        File.WriteAllText(Path.Combine(outDir, "m30_00-drawn-from.txt"), t3.ToString());

        // ---- 4
        var log = new DirectoryInfo(@"D:\The Dark sign\TheDarkSign\Work\logs").GetFiles("port-maps-*.txt").OrderBy(f => f.LastWriteTimeUtc).Last();
        var t4 = new StringBuilder($"# from {log.Name} ({log.LastWriteTime:yyyy-MM-dd HH:mm}); every line containing \"neighbour\" or \"low-detail copies\"\n");
        int ln = 0;
        foreach (var line in File.ReadLines(log.FullName))
        {
            ln++;
            if (line.Contains("neighbour", StringComparison.OrdinalIgnoreCase) || line.Contains("low-detail copies", StringComparison.OrdinalIgnoreCase))
                t4.Append($"{ln}: {line}\n");
        }
        File.WriteAllText(Path.Combine(outDir, "portlog-neighbour-lines.txt"), t4.ToString());
        Console.WriteLine($"sky: {low.Count} low pieces of m30_00; log {log.Name}");
    }
}

