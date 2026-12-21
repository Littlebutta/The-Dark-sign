using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// What a low-detail stand-in really stands for, measured on its surface instead of its box.
/// <para>
/// <b>Why.</b> <see cref="MapStandIns"/> leaves a low piece out when enough detailed pieces DS3 never draws with it
/// have their centre inside its box. A skyline piece's box is as big as the view: the High Wall's shells of Lothric
/// Castle and the far castle walls (m980006, m980016, m900200, m904000 in m30_00) "cover" 600 to 1,100 pieces of the
/// High Wall that merely stand under or in front of them, so they were left out and the skyline behind the High
/// Wall bonfire was empty (1.0.739; DS3 draws all of them from the bonfire's collision). Measured on the DS3 files
/// (reports/night-1129/skyline): of the 11 pieces left out there, only 2 lie on detail they are never drawn with
/// (87 and 100% of their vertices); the others have 51 to 100% of their vertices near nothing else.
/// </para>
/// <para>
/// <b>What is done (every map).</b> For every low piece the box test would leave out, the triangles of the detailed
/// pieces DS3 never draws with it are marked in a grid of <see cref="Cell"/> metre cells, and each of the stand-in's
/// own triangles is covered when its corners and centre are all in or next to a marked cell. A piece that is
/// covered almost everywhere (<see cref="AllCovered"/>) is a true stand-in and stays left out. Any other piece is
/// kept, and the covered triangles are cut from its converted model (<see cref="Trim"/>), so the part that stood
/// over the detailed geometry (the slabs of the 1.0.307 playtest) is gone and the part that is the only geometry
/// there (the skyline) shows.
/// </para>
/// <para>
/// <b>Measured on all 15 maps</b> (reports/night-1129/standins, 30 pieces in 5 maps): true stand-ins score 98 to 100%
/// (m900060 in m30_00, m900430 in m33_00, m910010-13 in m32_00) and three more 78 to 82%; skyline and far walls
/// 0 to 46%. <see cref="AllCovered"/> sits between the two groups.
/// </para>
/// </summary>
public static class MapStandInTrim
{
    /// <summary>Grid cell in metres; a corner is covered when a marked cell is within one cell of its own.</summary>
    public const float Cell = 3f;

    /// <summary>Covered share of its surface from which a piece is a true stand-in and is left out whole.</summary>
    public const double AllCovered = 0.75;

    /// <summary>Covered share below which the model is left as it is (nothing worth cutting).</summary>
    public const double NoneCovered = 0.02;

    /// <summary>One measured stand-in: its surface (m2) and the part of it on detail DS3 never draws with it.</summary>
    public sealed record Measure(string Part, int Triangles, int CoveredTriangles, double Area, double CoveredArea, int DetailPieces)
    {
        public double Share => Area > 0 ? CoveredArea / Area : 0;
        public bool LeftOut => Share >= AllCovered;
        public bool Cut => !LeftOut && Share >= NoneCovered;
        public string Line => $"{Part}: {Share:P0} of its surface ({CoveredTriangles:N0} of {Triangles:N0} triangles) lies on {DetailPieces} detailed pieces DS3 never draws with it; "
                              + (LeftOut ? "a stand-in, left out" : Cut ? "kept, that part cut from its model" : "kept whole");
    }

    /// <summary>A piece's matrix in the map (<see cref="MapStandIns.WorldBox"/>'s).</summary>
    public static Matrix4x4 World(MSB3.Part piece)
    {
        const float rad = MathF.PI / 180;
        var r = piece.Rotation;
        var scale = piece.Scale == Vector3.Zero ? Vector3.One : piece.Scale;
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationX(r.X * rad) * Matrix4x4.CreateRotationZ(r.Z * rad)
               * Matrix4x4.CreateRotationY(r.Y * rad) * Matrix4x4.CreateTranslation(piece.Position);
    }

    /// <summary>The face set a mesh is drawn with up close: the first with no detail level or blur flag, else the first.</summary>
    public static FLVER2.FaceSet? MainFaces(FLVER2.Mesh mesh) =>
        mesh.FaceSets.FirstOrDefault(f => f.Flags == FLVER2.FaceSet.FSFlags.None) ?? mesh.FaceSets.FirstOrDefault();

    /// <summary>A face set's triangles as corner indices (strips unrolled).</summary>
    public static List<int> Indices(FLVER2.Mesh mesh, FLVER2.FaceSet faces) =>
        faces.TriangleStrip ? faces.Triangulate(mesh.Vertices.Count < ushort.MaxValue) : faces.Indices;

    /// <summary>Every close-up triangle of a model placed by <paramref name="world"/>.</summary>
    public static IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Triangles(FLVER2 flver, Matrix4x4 world)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (MainFaces(mesh) is not { } faces)
                continue;
            var at = mesh.Vertices.Select(v => Vector3.Transform(v.Position, world)).ToArray();
            var idx = Indices(mesh, faces);
            for (int i = 0; i + 2 < idx.Count; i += 3)
                if (idx[i] < at.Length && idx[i + 1] < at.Length && idx[i + 2] < at.Length && idx[i] >= 0 && idx[i + 1] >= 0 && idx[i + 2] >= 0)
                    yield return (at[idx[i]], at[idx[i + 1]], at[idx[i + 2]]);
        }
    }

    private static long Key(int x, int y, int z) => ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);

    private static (int X, int Y, int Z) CellOf(Vector3 p) => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));

    /// <summary>Marks a triangle's surface (points no more than a cell apart) inside the box <paramref name="min"/>..<paramref name="max"/>.</summary>
    public static void Mark(HashSet<long> grid, (Vector3 A, Vector3 B, Vector3 C) t, Vector3 min, Vector3 max)
    {
        var lo = Vector3.Min(t.A, Vector3.Min(t.B, t.C));
        var hi = Vector3.Max(t.A, Vector3.Max(t.B, t.C));
        if (lo.X > max.X || hi.X < min.X || lo.Y > max.Y || hi.Y < min.Y || lo.Z > max.Z || hi.Z < min.Z)
            return;
        float edge = MathF.Max((t.B - t.A).Length(), MathF.Max((t.C - t.A).Length(), (t.C - t.B).Length()));
        int n = Math.Clamp((int)MathF.Ceiling(edge / Cell), 1, 256);
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n - i; j++)
            {
                var p = t.A + (t.B - t.A) * (i / (float)n) + (t.C - t.A) * (j / (float)n);
                if (p.X < min.X || p.X > max.X || p.Y < min.Y || p.Y > max.Y || p.Z < min.Z || p.Z > max.Z)
                    continue;
                var (x, y, z) = CellOf(p);
                grid.Add(Key(x, y, z));
            }
    }

    private static bool Near(HashSet<long> grid, Vector3 p)
    {
        var (x, y, z) = CellOf(p);
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                    if (grid.Contains(Key(x + dx, y + dy, z + dz)))
                        return true;
        return false;
    }

    /// <summary>True when the triangle's corners and centre are all in or next to a marked cell.</summary>
    public static bool Covered(HashSet<long> grid, (Vector3 A, Vector3 B, Vector3 C) t) =>
        grid.Count > 0 && Near(grid, t.A) && Near(grid, t.B) && Near(grid, t.C) && Near(grid, (t.A + t.B + t.C) / 3);

    private static double Area((Vector3 A, Vector3 B, Vector3 C) t) => Vector3.Cross(t.B - t.A, t.C - t.A).Length() / 2.0;

    /// <summary>Measures a stand-in's triangles against the marked grid.</summary>
    public static Measure Judge(string part, IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> standIn, HashSet<long> grid, int detailPieces)
    {
        int triangles = 0, covered = 0;
        double area = 0, coveredArea = 0;
        foreach (var t in standIn)
        {
            double a = Area(t);
            triangles++;
            area += a;
            if (Covered(grid, t))
            {
                covered++;
                coveredArea += a;
            }
        }
        return new Measure(part, triangles, covered, area, coveredArea, detailPieces);
    }

    /// <summary>
    /// Cuts the covered triangles from every face set of a converted model placed by <paramref name="world"/>. A face
    /// set left with nothing keeps one flat triangle, so the mesh and its material numbers stay as they are. Returns
    /// the close-up triangles cut.
    /// </summary>
    public static int Trim(FLVER2 flver, Matrix4x4 world, HashSet<long> grid)
    {
        int cut = 0;
        foreach (var mesh in flver.Meshes)
        {
            var at = mesh.Vertices.Select(v => Vector3.Transform(v.Position, world)).ToArray();
            var main = MainFaces(mesh);
            foreach (var faces in mesh.FaceSets)
            {
                var idx = Indices(mesh, faces);
                var kept = new List<int>(idx.Count);
                for (int i = 0; i + 2 < idx.Count; i += 3)
                {
                    int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                    bool inRange = a >= 0 && b >= 0 && c >= 0 && a < at.Length && b < at.Length && c < at.Length;
                    if (inRange && Covered(grid, (at[a], at[b], at[c])))
                    {
                        if (ReferenceEquals(faces, main))
                            cut++;
                        continue;
                    }
                    kept.Add(a);
                    kept.Add(b);
                    kept.Add(c);
                }
                if (kept.Count == idx.Count && !faces.TriangleStrip)
                    continue;
                if (kept.Count == 0)
                    kept.AddRange([0, 0, 0]);
                faces.TriangleStrip = false;
                faces.Indices = kept;
            }
        }
        return cut;
    }

    /// <summary>One judged stand-in with the grid its model is cut by.</summary>
    public sealed record Result(Measure Measure, Matrix4x4 World, HashSet<long> Grid, string ModelName);

    /// <summary>
    /// Measures every low piece <paramref name="judged"/> leaves out whose model no other piece uses.
    /// <paramref name="flversOf"/> reads a DS3 model's FLVERs by model name (null when it can't be read).
    /// </summary>
    public static List<Result> Find(MSB3 ds3, MapStandIns.Result judged, Func<string, IReadOnlyList<FLVER2>?> flversOf)
    {
        var collisions = ds3.Parts.Collisions;
        var boxes = judged.Pieces.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var parts = ds3.Parts.MapPieces.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var uses = ds3.Parts.MapPieces.GroupBy(p => p.ModelName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var margin = new Vector3(Cell * 2);
        var standIns = judged.Verdicts.Where(v => v.LeftOut && !v.FarView && parts.ContainsKey(v.Part) && boxes.ContainsKey(v.Part) && uses[parts[v.Part].ModelName] == 1)
            .Select(v => (Part: parts[v.Part], Box: boxes[v.Part], Shown: MapStandIns.ShownFrom(parts[v.Part], collisions), Grid: new HashSet<long>(), Detail: new int[1]))
            .ToList();
        if (standIns.Count == 0)
            return [];
        // One pass over the detailed pieces: each is read once and marked in every stand-in it is never drawn with.
        var detailed = judged.Pieces.Where(p => !p.Low && parts.ContainsKey(p.Name)).ToList();
        Parallel.ForEach(detailed, Parallelism.Options, d =>
        {
            var part = parts[d.Name];
            var shown = MapStandIns.ShownFrom(part, collisions);
            if (shown.All(b => b == 0))
                return;
            var mine = standIns.Where(s => !Meets(shown, s.Shown) && d.Min.X <= s.Box.Max.X + margin.X && s.Box.Min.X - margin.X <= d.Max.X
                                           && d.Min.Y <= s.Box.Max.Y + margin.Y && s.Box.Min.Y - margin.Y <= d.Max.Y
                                           && d.Min.Z <= s.Box.Max.Z + margin.Z && s.Box.Min.Z - margin.Z <= d.Max.Z).ToList();
            if (mine.Count == 0 || flversOf(part.ModelName) is not { } flvers)
                return;
            var world = World(part);
            var triangles = flvers.SelectMany(f => Triangles(f, world)).ToList();
            foreach (var s in mine)
                lock (s.Grid)
                {
                    foreach (var t in triangles)
                        Mark(s.Grid, t, s.Box.Min - margin, s.Box.Max + margin);
                    s.Detail[0]++;
                }
        });
        var results = new List<Result>();
        foreach (var s in standIns)
        {
            if (flversOf(s.Part.ModelName) is not { } flvers)
                continue;
            var world = World(s.Part);
            results.Add(new Result(Judge(s.Part.Name, flvers.SelectMany(f => Triangles(f, world)), s.Grid, s.Detail[0]), world, s.Grid, s.Part.ModelName));
        }
        return results;
    }

    /// <summary>A DS3 map piece model's FLVERs, or null when its binder isn't in the archives.</summary>
    public static IReadOnlyList<FLVER2>? ReadDs3(GameArchives ds3, MapId map, string modelName)
    {
        var path = MapPorter.Ds3MapBndPath(map, MapPorter.ModelNumber(modelName));
        if (!ds3.Contains(path))
            return null;
        return BND4.Read(ds3.Read(path)).Files.Where(f => FLVER2.Is(f.Bytes)).Select(f => FLVER2.Read(f.Bytes)).ToList();
    }

    /// <summary>
    /// The port's step: measures the map's left-out stand-ins, takes the kept ones out of <paramref name="leftOut"/>
    /// and cuts the covered part from each one's converted binder (<paramref name="binderPath"/> by model name).
    /// </summary>
    public static List<string> Apply(GameArchives ds3, MapId map, MSB3 msb, MapStandIns.Result judged, ISet<string> leftOut, Func<string, string> binderPath)
    {
        var lines = new List<string>();
        var results = Find(msb, judged, model => ReadDs3(ds3, map, model));
        foreach (var r in results)
        {
            if (r.Measure.LeftOut)
            {
                lines.Add(r.Measure.Line);
                continue;
            }
            string note = "";
            if (r.Measure.Cut)
            {
                var path = binderPath(r.ModelName);
                if (!File.Exists(path))
                {
                    // No converted model to cut: the piece stays left out rather than show over the detail.
                    lines.Add(r.Measure.Line + "; its converted model was not found, so it stays left out");
                    continue;
                }
                var bnd = BND4.Read(DCX.Decompress(File.ReadAllBytes(path), out var compression));
                int cut = 0;
                foreach (var file in bnd.Files.Where(f => FLVER2.Is(f.Bytes)))
                {
                    var flver = FLVER2.Read(file.Bytes);
                    cut += Trim(flver, r.World, r.Grid);
                    file.Bytes = flver.Write();
                }
                File.WriteAllBytes(path, DcxPack.Compress(bnd.Write(), compression));
                note = $" ({cut:N0} triangles cut from the converted model)";
            }
            leftOut.Remove(r.Measure.Part);
            lines.Add(r.Measure.Line + note);
        }
        return lines;
    }

    private static bool Meets(ulong[] a, ulong[] b)
    {
        for (int i = 0; i < a.Length && i < b.Length; i++)
            if ((a[i] & b[i]) != 0)
                return true;
        return false;
    }
}
