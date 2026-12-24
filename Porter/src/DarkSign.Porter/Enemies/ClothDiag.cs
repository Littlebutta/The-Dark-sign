using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// "enemy-diag cloth": the cloth port (<see cref="ClothPort"/>) on every cloth file of both games, read only.
/// Elden Ring's own files: whether the rules for what an operator reads and writes give the file's numbers, and whether
/// its drawn meshes are found by node and place. DS3's characters and armour: whether each converts, reads back and
/// finds its meshes. A line for each file that fails, then the counts.
/// </summary>
public static class ClothDiag
{
    public static int Run(PorterContext ctx)
    {
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        int failed = 0;
        foreach (var (game, files) in new[] { ("Elden Ring", er), ("DS3", ds3) })
        {
            int cloths = 0, operators = 0, read = 0;
            foreach (var path in files.Entries.Select(e => e.Path).OfType<string>().Where(IsModel).Order(StringComparer.Ordinal))
                try
                {
                    var bnd = BND4.Read(files.Read(path));
                    var hkx = bnd.Files.FirstOrDefault(f => ChrPort.IsClothFile(f.Name) && f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))?.Bytes;
                    if (hkx is null || bnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) is not { } model)
                        continue;
                    read++;
                    var bytes = game == "DS3" ? ClothPort.Convert(Maps.CollisionPort.ReadDs3(hkx)).Bytes : hkx;
                    var root = Maps.CollisionPort.Read(bytes);
                    var wrong = ClothPort.Differs(root);
                    ClothPort.MeshesOf(FLVER2.Read(model.Bytes), ClothPort.DrawnBy(root), out var lost);
                    cloths += ClothPort.Cloths(root).Count();
                    operators += ClothPort.Cloths(root).Sum(c => c.m_operators.Count);
                    if (wrong.Count == 0 && lost.Count == 0)
                        continue;
                    failed++;
                    Console.WriteLine($"cloth: {path}: {wrong.Count} operators against the rules{(wrong.Count > 0 ? $" ({wrong[0]})" : "")}, {lost.Count} meshes not found{(lost.Count > 0 ? $" ({lost[0]})" : "")}");
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    failed++;
                    Console.WriteLine($"cloth: {path}: {ex.GetType().Name} {ex.Message}");
                }
            Console.WriteLine($"cloth: {game}: {read} cloth files, {cloths} cloths, {operators} operators");
        }
        Console.WriteLine($"cloth: {failed} files failed");
        return failed == 0 ? 0 : 1;
    }

    private static bool IsModel(string path) =>
        (path.StartsWith("/chr/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".chrbnd.dcx", StringComparison.OrdinalIgnoreCase))
        || (path.StartsWith("/parts/", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".partsbnd.dcx", StringComparison.OrdinalIgnoreCase));
}
