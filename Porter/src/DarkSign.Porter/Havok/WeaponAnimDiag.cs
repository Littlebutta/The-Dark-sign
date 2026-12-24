using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// "weapon-diag anims": the animations both games' weapons carry themselves, read only. A weapon's parts binder can hold
/// a skeleton and animations of its own (.anibnd, ID 400 + model number): a whip's lash, a bow's bend, the Lothric War
/// Banner's flag. The game plays the one numbered like the player's move, else a999_000000 (DarkSoulsIII.exe 0xc39300,
/// eldenring.exe 0x9f6ee0). Written to Work\reports\weapon-anims.tsv: a line for each binder with its bones, its
/// animations and how the model's meshes hang on the bones.
/// </summary>
public static partial class WeaponAnimDiag
{
    [GeneratedRegex(@"^/parts/(wp_a_\d{4})\.partsbnd\.dcx$", RegexOptions.IgnoreCase)]
    private static partial Regex WeaponFile();

    public static int Run(PorterContext ctx)
    {
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var lines = new List<string> { "game\tweapon\tbinder\tID\tbones\tanimations\tother files\tcloth\tmodel\tnodes turned\tmeshes (node, vertices, bones a vertex)" };
        int failed = 0;
        foreach (var (game, files) in new[] { ("ER", er), ("DS3", ds3) })
        {
            int weapons = 0;
            var with = new List<string>();
            foreach (var (path, part) in files.Entries.Select(e => e.Path).OfType<string>().Select(p => (Path: p, Match: WeaponFile().Match(p)))
                         .Where(p => p.Match.Success).Select(p => (p.Path, Part: p.Match.Groups[1].Value.ToLowerInvariant())).DistinctBy(p => p.Part).OrderBy(p => p.Part, StringComparer.Ordinal))
                try
                {
                    weapons++;
                    var bnd = BND4.Read(files.Read(path));
                    var own = Of(game, part, bnd).ToList();
                    if (own.Count == 0)
                        continue;
                    with.Add(part[5..]);
                    lines.AddRange(own);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    failed++;
                    Console.WriteLine($"weapon anims: {path}: {ex.GetType().Name} {ex.Message}");
                }
            Console.WriteLine($"weapon anims: {game}: {with.Count} of {weapons} weapons have an animation binder: {string.Join(" ", with)}");
        }
        var report = ctx.WorkPath("reports", "weapon-anims.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllLines(report, lines, new UTF8Encoding(false));
        Console.WriteLine($"weapon anims: {lines.Count - 1} binders written to {report}, {failed} files failed");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>A line for each animation binder of a weapon's parts binder.</summary>
    public static IEnumerable<string> Of(string game, string part, BND4 bnd)
    {
        foreach (var file in bnd.Files.Where(f => f.Name.EndsWith(".anibnd", StringComparison.OrdinalIgnoreCase)))
        {
            var anibnd = BND4.Read(DCX.Is(file.Bytes) ? DCX.Decompress(file.Bytes).ToArray() : file.Bytes);
            var leaves = anibnd.Files.Select(f => ItemText.Leaf(f.Name)).ToList();
            var moves = leaves.Where(l => l.StartsWith('a') && l.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)).Select(l => l[1..^4]).Order(StringComparer.Ordinal);
            string bones = "none";
            if (anibnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase)) is { } skeleton)
                try
                {
                    var names = game == "DS3" ? AnimPort.ReadDs3Skeleton(skeleton.Bytes).Names
                        : AnimPort.ReadErSkeleton(skeleton.Bytes, anibnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes).Names;
                    bones = $"{names.Count}: {string.Join(" ", names)}";
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    bones = $"not read ({ex.GetType().Name})";
                }
            var model = bnd.Files.FirstOrDefault(f => f.ID == file.ID - 200 && FLVER2.Is(f.Bytes));
            var flver = model is null ? null : FLVER2.Read(model.Bytes);
            yield return string.Join('\t', game, part, ItemText.Leaf(file.Name), file.ID, bones, string.Join(" ", moves),
                string.Join(" ", leaves.Where(l => !l.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))),
                Enemies.ClothPort.FilesOf(bnd).Hkx is null ? 0 : 1, model is null ? "none" : ItemText.Leaf(model.Name),
                flver is null ? "" : flver.Nodes.Count(n => n.Rotation != default || n.Translation != default || n.Scale != System.Numerics.Vector3.One).ToString(CultureInfo.InvariantCulture),
                flver is null ? "" : string.Join("; ", flver.Meshes.Select(m => $"{(m.NodeIndex >= 0 && m.NodeIndex < flver.Nodes.Count ? flver.Nodes[m.NodeIndex].Name : m.NodeIndex)} {m.Vertices.Count} {Influences(flver, m)}")));
        }
    }

    // "rigid", or how many bones move the vertices of a weighted mesh and how many each vertex at most.
    private static string Influences(FLVER2 flver, FLVER2.Mesh mesh)
    {
        bool weighted = mesh.VertexBuffers.Any(b => flver.BufferLayouts[b.LayoutIndex].Any(l => l.Semantic == FLVER.LayoutSemantic.BoneWeights));
        var used = new HashSet<int>();
        int most = 0;
        foreach (var v in mesh.Vertices)
        {
            int here = 0;
            for (int i = 0; i < 4; i++)
                if (weighted ? v.BoneWeights[i] > 0 : i == 0)
                {
                    used.Add(v.BoneIndices[i]);
                    here++;
                }
            most = Math.Max(most, here);
        }
        return $"{(mesh.UseBoneWeights ? "dynamic" : "static")} {(weighted ? "weights" : "no weights")} {used.Count} bones, {most} a vertex";
    }
}
