using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// "enemy-diag parts": which numbers ("#NN#" in a material's name) the meshes of both games' armour, bodies, faces and
/// hair are shown and hidden by, read only. A piece hides other pieces' meshes by these numbers (EquipParamProtector,
/// <see cref="Maps.PeopleArmour"/>), and the two games don't use all of them for the same things. Written to
/// Work\reports\enemy-diag\parts.tsv: a line for each file and number with its meshes, vertices and the box they fill,
/// and whether the file has moving cloth. The console gets, per game and kind of part, each number and how many files have it.
/// </summary>
public static partial class PartsDiag
{
    [GeneratedRegex(@"^/parts/((am|bd|hd|lg|fc|fg|hr|wp)_[a-z]_\d{4})\.partsbnd\.dcx$", RegexOptions.IgnoreCase)]
    private static partial Regex PartFile();

    [GeneratedRegex(@"#(\d{1,2})_?#")]
    private static partial Regex Number();

    /// <summary>One file's meshes under one number (-1: always shown).</summary>
    public sealed record Line(int Number, int Meshes, int Vertices, Vector3 Min, Vector3 Max, string Names);

    /// <summary>A model's meshes by number. A name can hold several: the mesh is then listed under each.</summary>
    public static List<Line> Of(FLVER2 flver) =>
        [.. flver.Meshes.Where(m => m.Vertices.Count > 0)
            .SelectMany(m => Numbers(flver.Materials[m.MaterialIndex].Name).Select(n => (Number: n, Mesh: m)))
            .GroupBy(p => p.Number).OrderBy(g => g.Key).Select(g =>
            {
                var points = g.SelectMany(p => p.Mesh.Vertices).Select(v => v.Position).ToList();
                return new Line(g.Key, g.Count(), points.Count, points.Aggregate(Vector3.Min), points.Aggregate(Vector3.Max),
                    string.Join(", ", g.Select(p => flver.Materials[p.Mesh.MaterialIndex].Name).Distinct().Take(3)));
            })];

    public static IEnumerable<int> Numbers(string? name) =>
        Number().Matches(name ?? "").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).Distinct().DefaultIfEmpty(-1);

    public static int Run(PorterContext ctx)
    {
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var lines = new List<string> { "game\tpart\tcloth\tnumber\tmeshes\tvertices\tmin\tmax\tnames" };
        int failed = 0;
        foreach (var (game, files) in new[] { ("ER", er), ("DS3", ds3) })
        {
            var used = new SortedDictionary<(string Kind, int Number), int>();
            var cloth = new List<string>();
            int read = 0;
            foreach (var (path, part) in files.Entries.Select(e => e.Path).OfType<string>().Select(p => (Path: p, Match: PartFile().Match(p)))
                         .Where(p => p.Match.Success).Select(p => (p.Path, Part: p.Match.Groups[1].Value.ToLowerInvariant())).DistinctBy(p => p.Part).OrderBy(p => p.Part, StringComparer.Ordinal))
                try
                {
                    var bnd = BND4.Read(files.Read(path));
                    bool moves = ClothPort.FilesOf(bnd).Hkx is not null;
                    if (moves)
                        cloth.Add(part);
                    if (part.StartsWith("wp", StringComparison.Ordinal) || bnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) is not { } model)
                        continue;
                    read++;
                    foreach (var line in Of(FLVER2.Read(model.Bytes)))
                    {
                        used[(part[..2], line.Number)] = used.GetValueOrDefault((part[..2], line.Number)) + 1;
                        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{game}\t{part}\t{(moves ? 1 : 0)}\t{line.Number}\t{line.Meshes}\t{line.Vertices}\t{Text(line.Min)}\t{Text(line.Max)}\t{line.Names}"));
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    failed++;
                    Console.WriteLine($"parts: {path}: {ex.GetType().Name} {ex.Message}");
                }
            Console.WriteLine($"parts: {game}: {read} files");
            foreach (var kind in used.GroupBy(u => u.Key.Kind))
                Console.WriteLine($"parts: {game} {kind.Key}: {string.Join(" ", kind.Where(k => k.Key.Number >= 0).Select(k => $"#{k.Key.Number}#x{k.Value}"))}");
            Console.WriteLine($"parts: {game}: moving cloth in {string.Join(" ", cloth)}");
        }
        var report = ctx.WorkPath("reports", "enemy-diag", "parts.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllLines(report, lines, new UTF8Encoding(false));
        Console.WriteLine($"parts: {lines.Count - 1} lines written to {report}, {failed} files failed");
        return failed == 0 ? 0 : 1;
    }

    private static string Text(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"{v.X:0.00} {v.Y:0.00} {v.Z:0.00}");
}
