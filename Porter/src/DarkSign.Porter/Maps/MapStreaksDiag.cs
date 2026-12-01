using System.Numerics;
using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// "map-diag streaks [DS3 map ID...]" (RULE 4): looks for stretched geometry in the built mod's map piece models,
/// the kind a wrong vertex or triangle list draws as streaks across the view (the Dreg Heap's "warped" buildings on
/// 1.0.863). Read-only. For every converted map piece binder of every slot it measures each triangle list of each
/// mesh (every level of detail), and the same model in DS3's own files beside it:
/// <list type="bullet">
/// <item>indices that point past the mesh's vertices;</item>
/// <item>long triangles: an edge over <see cref="LongEdge"/> metres that is also over <see cref="LongRatio"/> times
/// the list's median edge;</item>
/// <item>vertices that are not finite numbers or lie over <see cref="FarOff"/> metres from the model's origin.</item>
/// </list>
/// A model is listed when the converted file has more of any of these than DS3's. Writes
/// Work\reports\map-diag\streaks.txt.
/// </summary>
public static class MapStreaksDiag
{
    public const float LongEdge = 40f;
    public const float LongRatio = 30f;
    public const float FarOff = 20000f;

    /// <summary>One triangle list's figures.</summary>
    public sealed record Measure(int Mesh, int Set, int Level, bool Strip, int Vertices, int Triangles, int PastEnd, int Long, int BadVertices, float MedianEdge, float LongestEdge)
    {
        public bool Clean => PastEnd == 0 && Long == 0 && BadVertices == 0;
        public string Line => $"mesh {Mesh} list {Set} (level {Level}{(Strip ? ", strip" : "")}): {Vertices:N0} vertices, {Triangles:N0} triangles, "
                              + $"{PastEnd:N0} indices past the end, {Long:N0} long triangles (median edge {MedianEdge:0.##} m, longest {LongestEdge:0.#} m), {BadVertices:N0} bad vertices";
    }

    public static int Level(FLVER2.FaceSet set) =>
        (set.Flags & FLVER2.FaceSet.FSFlags.LodLevel2) != 0 ? 2 : (set.Flags & FLVER2.FaceSet.FSFlags.LodLevel1) != 0 ? 1 : 0;

    /// <summary>Measures every triangle list of a model.</summary>
    public static List<Measure> MeasureModel(FLVER2 flver)
    {
        var result = new List<Measure>();
        for (int m = 0; m < flver.Meshes.Count; m++)
        {
            var mesh = flver.Meshes[m];
            int bad = mesh.Vertices.Count(v => !float.IsFinite(v.Position.X + v.Position.Y + v.Position.Z) || v.Position.Length() > FarOff);
            for (int s = 0; s < mesh.FaceSets.Count; s++)
            {
                var set = mesh.FaceSets[s];
                List<int> tris;
                try { tris = set.TriangleStrip ? set.Triangulate(mesh.Vertices.Count < ushort.MaxValue) : set.Indices; }
                catch (Exception) { tris = set.Indices; }
                int past = tris.Count(i => i < 0 || i >= mesh.Vertices.Count);
                var edges = new List<float>(tris.Count);
                var longest = new List<float>(tris.Count / 3);
                for (int i = 0; i + 2 < tris.Count; i += 3)
                {
                    if (tris[i] < 0 || tris[i + 1] < 0 || tris[i + 2] < 0 || tris[i] >= mesh.Vertices.Count || tris[i + 1] >= mesh.Vertices.Count || tris[i + 2] >= mesh.Vertices.Count)
                        continue;
                    Vector3 a = mesh.Vertices[tris[i]].Position, b = mesh.Vertices[tris[i + 1]].Position, c = mesh.Vertices[tris[i + 2]].Position;
                    float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ca = Vector3.Distance(c, a);
                    float max = MathF.Max(ab, MathF.Max(bc, ca));
                    if (max <= 0 || !float.IsFinite(max))
                        continue;
                    edges.Add(max);
                    longest.Add(max);
                }
                edges.Sort();
                float median = edges.Count > 0 ? edges[edges.Count / 2] : 0;
                int longCount = longest.Count(e => e > LongEdge && e > LongRatio * median);
                result.Add(new Measure(m, s, Level(set), set.TriangleStrip, mesh.Vertices.Count, tris.Count / 3, past, longCount, bad, median, edges.Count > 0 ? edges[^1] : 0));
            }
        }
        return result;
    }

    public static int Run(PorterContext ctx, IReadOnlyList<string> args)
    {
        var maps = args.Select(MapId.Parse).ToList();
        var slots = MapSlots.All.Where(s => !s.Probe && (maps.Count == 0 || maps.Contains(s.Ds3))).ToList();
        var dir = ctx.WorkPath("reports", "map-diag");
        Directory.CreateDirectory(dir);
        var report = new StringBuilder();
        void Line(string text)
        {
            Console.WriteLine(text);
            report.AppendLine(text);
        }
        using var er = ctx.OpenArchives(PorterGame.EldenRing); // registers Oodle for the mod's files
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        foreach (var slot in slots)
        {
            var folder = Path.GetDirectoryName(ctx.ModPath(MapPorter.ModParts(MapPorter.ErMapBndPath(slot.Er, "000000"))))!;
            if (!Directory.Exists(folder))
            {
                Line($"=== {slot.Ds3} -> {slot.Er}: no built map pieces in {folder}");
                continue;
            }
            var files = Directory.GetFiles(folder, "*.mapbnd.dcx").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            int models = 0, listed = 0, unread = 0;
            long lists = 0, strips = 0;
            var lines = new List<string>();
            foreach (var file in files)
            {
                var leaf = Path.GetFileName(file);
                var number = leaf[(slot.Er.ToString().Length + 1)..leaf.IndexOf('.')];
                List<Measure> built;
                try
                {
                    built = BND4.Read(DCX.Decompress(File.ReadAllBytes(file))).Files.Where(f => FLVER2.Is(f.Bytes))
                        .SelectMany(f => MeasureModel(FLVER2.Read(f.Bytes))).ToList();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    unread++;
                    lines.Add($"  {number}: built file not read ({ex.Message})");
                    continue;
                }
                models++;
                lists += built.Count;
                strips += built.Count(b => b.Strip);
                if (built.All(b => b.Clean))
                    continue;
                List<Measure> source = [];
                try
                {
                    var path = MapPorter.Ds3MapBndPath(slot.Ds3, number);
                    if (ds3.Contains(path))
                        source = BND4.Read(ds3.Read(path)).Files.Where(f => FLVER2.Is(f.Bytes)).SelectMany(f => MeasureModel(FLVER2.Read(f.Bytes))).ToList();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    lines.Add($"  {number}: DS3 file not read ({ex.Message})");
                }
                int builtPast = built.Sum(b => b.PastEnd), builtLong = built.Sum(b => b.Long), builtBad = built.Sum(b => b.BadVertices);
                int srcPast = source.Sum(b => b.PastEnd), srcLong = source.Sum(b => b.Long), srcBad = source.Sum(b => b.BadVertices);
                // DS3's own long triangles (a sky dome's, a far plane's) are not the port's doing.
                if (builtPast <= srcPast && builtLong <= srcLong && builtBad <= srcBad)
                    continue;
                listed++;
                lines.Add($"  {number}: built {builtPast:N0} past the end, {builtLong:N0} long, {builtBad:N0} bad vertices; DS3 {srcPast:N0}, {srcLong:N0}, {srcBad:N0} "
                          + $"(DS3: {source.Count} lists in {source.Select(x => x.Mesh).Distinct().Count()} meshes; built: {built.Count} lists in {built.Select(x => x.Mesh).Distinct().Count()} meshes)");
                foreach (var b in built.Where(b => !b.Clean).Take(12))
                    lines.Add("    built " + b.Line);
                foreach (var b in source.Where(b => !b.Clean || b.Strip).Take(12))
                    lines.Add("    DS3   " + b.Line);
            }
            Line($"=== {slot.Ds3} -> {slot.Er}: {models:N0} built models ({unread} not read), {lists:N0} triangle lists ({strips:N0} strips); {listed} models with more stretched or broken triangles than DS3's");
            foreach (var l in lines)
                Line(l);
        }
        var target = Path.Combine(dir, "streaks.txt");
        File.WriteAllText(target, report.ToString());
        Console.WriteLine($"report: {target}");
        return 0;
    }
}
