using System.Collections.Concurrent;
using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// "enemy-diag looks" (RULE 4): every DS3 character's materials in one table, so what the port flattens can be ranked
/// across all of them instead of one character at a time. Work\reports\enemy-diag\looks.tsv, a line per material: the
/// material file, its shader and blending, meshes and vertices, the vertex colours (DS3 keeps layer weights there) and
/// each texture with the file it is in. part-looks.tsv is the same for DS3's armour and weapon models. Textures in no file the port looks in are then searched for in all of DS3's
/// character, part, object and shared files: looks-missing.txt. Reads DS3 only; a few minutes.
/// </summary>
public static class EnemyLooksDiag
{
    public static int Run(PorterContext ctx)
    {
        using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
        var paths = ds3.Entries.Select(e => e.Path).OfType<string>().ToList();
        var shaders = Shaders(ds3);
        var characters = ChrPort.Ds3Characters(ds3, ctx.LoadParams(PorterGame.DarkSouls3).Get("NpcParam"));
        var rows = new ConcurrentDictionary<int, List<string>>();
        var missing = new ConcurrentDictionary<string, ConcurrentBag<string>>(StringComparer.OrdinalIgnoreCase);
        Parallel.ForEach(characters, c =>
        {
            try
            {
                rows[c.Chr] = Character(ds3, paths, shaders, c, missing);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                rows[c.Chr] = [$"c{c.Chr:D4}\t{c.Name.Replace('\t', ' ')}\tFAIL {ChrPort.Describe(ex)}"];
            }
        });
        var file = ctx.WorkPath("reports", "enemy-diag", "looks.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, rows.OrderBy(r => r.Key).SelectMany(r => r.Value)
            .Prepend("chr" + Columns));
        Console.WriteLine($"{file}: {characters.Count} characters");

        // DS3's armour and weapon models the same way: people, and the player, wear them.
        var parts = paths.Where(p => System.Text.RegularExpressions.Regex.IsMatch(p, @"^/parts/[a-z]{2}_[a-z]_\d{4}\.partsbnd\.dcx$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
        var partRows = new ConcurrentDictionary<string, List<string>>(StringComparer.Ordinal);
        Parallel.ForEach(parts, path =>
        {
            var name = Path.GetFileName(path).Split('.')[0].ToLowerInvariant();
            try
            {
                partRows[name] = Part(ds3, path, name, shaders, missing);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                partRows[name] = [$"{name}\t\tFAIL {ChrPort.Describe(ex)}"];
            }
        });
        var partFile = ctx.WorkPath("reports", "enemy-diag", "part-looks.tsv");
        File.WriteAllLines(partFile, partRows.OrderBy(r => r.Key, StringComparer.Ordinal).SelectMany(r => r.Value).Prepend("part" + Columns));
        Console.WriteLine($"{partFile}: {parts.Count} armour and weapon models");

        var where = Search(ds3, paths, missing.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
        var missingFile = ctx.WorkPath("reports", "enemy-diag", "looks-missing.txt");
        File.WriteAllLines(missingFile, missing.OrderBy(m => m.Key, StringComparer.OrdinalIgnoreCase)
            .Select(m => $"{m.Key}\tnamed by {string.Join(", ", m.Value.Distinct().Order(StringComparer.Ordinal).Take(8))}\tin {(where.TryGetValue(ChrSharedTextures.NameOf(m.Key), out var f) ? string.Join(", ", f.Order(StringComparer.Ordinal).Take(6)) : "NO DS3 FILE")}"));
        Console.WriteLine($"{missingFile}: {missing.Count} textures in no file the port looks in, {missing.Keys.Count(k => where.ContainsKey(ChrSharedTextures.NameOf(k)))} of them found elsewhere");
        return 0;
    }

    private const string Columns = "\tname\tboss\tmaterial\tmtd\tshader\tblend\talpha ref\tmeshes\tvertices\tvertex colour (mean r g b a, least a)\ttextures (sampler=name@file, xTILING)";

    // Each DS3 material file's shader, by ChrBlend.Key.
    private static Dictionary<string, string> Shaders(GameArchives ds3)
    {
        var shaders = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var f in BND4.Read(ds3.Read(ChrBlend.MtdBinder)).Files)
            try { shaders.TryAdd(ChrBlend.Key(f.Name), Path.GetFileNameWithoutExtension(ItemText.Leaf(MTD.Read(f.Bytes).ShaderPath ?? ""))); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        return shaders;
    }

    private static List<string> Character(GameArchives ds3, List<string> paths, Dictionary<string, string> shaders, ChrPort.Ds3Chr c, ConcurrentDictionary<string, ConcurrentBag<string>> missing)
    {
        var chrbnd = BND4.Read(ds3.Read($"/chr/c{c.Chr:D4}.chrbnd.dcx"));
        if (chrbnd.Files.FirstOrDefault(f => FLVER2.Is(f.Bytes)) is not { } model)
            return [$"c{c.Chr:D4}\t{c.Name}\tno model"];
        var flver = FLVER2.Read(model.Bytes);
        var held = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in chrbnd.Files.Where(f => TPF.Is(f.Bytes)).SelectMany(f => TPF.Read(f.Bytes).Textures))
            held.TryAdd(t.Name, "own chrbnd");
        foreach (int owner in ChrModel.TextureOwners(flver, c.Chr).Prepend(c.Chr))
            foreach (var path in paths.Where(p => p.StartsWith($"/chr/c{owner:D4}", StringComparison.OrdinalIgnoreCase) && p.EndsWith(".texbnd.dcx", StringComparison.OrdinalIgnoreCase)))
                foreach (var t in ChrSharedTextures.Textures(ds3, path))
                    held.TryAdd(t.Name, owner == c.Chr ? "own" : $"c{owner:D4}");
        var drawn = ChrModel.DrawnTextures(flver).Where(p => !held.ContainsKey(ChrSharedTextures.NameOf(p))).ToList();
        foreach (var (texture, from) in ChrSharedTextures.Find(ds3, drawn, c.Chr))
            held.TryAdd(texture.Name, from);
        foreach (var path in drawn.Where(p => !held.ContainsKey(ChrSharedTextures.NameOf(p))))
            missing.GetOrAdd(path, _ => []).Add($"c{c.Chr:D4}");

        return Rows($"c{c.Chr:D4}", c.Name, c.Boss, flver, held, shaders, ChrBlend.Ds3Mtds(ds3));
    }

    private static List<string> Part(GameArchives ds3, string path, string name, Dictionary<string, string> shaders, ConcurrentDictionary<string, ConcurrentBag<string>> missing)
    {
        var binder = BND4.Read(ds3.Read(path));
        var rows = new List<string>();
        var held = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in binder.Files.Where(f => TPF.Is(f.Bytes)).SelectMany(f => TPF.Read(f.Bytes).Textures))
            held.TryAdd(t.Name, "own");
        foreach (var flver in binder.Files.Where(f => FLVER2.Is(f.Bytes)).Select(f => FLVER2.Read(f.Bytes)))
        {
            var drawn = ChrModel.DrawnTextures(flver).Where(p => !held.ContainsKey(ChrSharedTextures.NameOf(p))).ToList();
            foreach (var (texture, from) in ChrSharedTextures.Find(ds3, drawn))
                held.TryAdd(texture.Name, from);
            foreach (var lost in drawn.Where(p => !held.ContainsKey(ChrSharedTextures.NameOf(p))))
                missing.GetOrAdd(lost, _ => []).Add(name);
            rows.AddRange(Rows(name, "", false, flver, held, shaders, ChrBlend.Ds3Mtds(ds3)));
        }
        return rows;
    }

    private static List<string> Rows(string id, string name, bool boss, FLVER2 flver, Dictionary<string, string> held, Dictionary<string, string> shaders, IReadOnlyDictionary<string, ChrBlend.Ds3Draw> draws)
    {
        var rows = new List<string>();
        for (int i = 0; i < flver.Materials.Count; i++)
        {
            var m = flver.Materials[i];
            var meshes = flver.Meshes.Where(mesh => mesh.MaterialIndex == i).ToList();
            var colours = meshes.SelectMany(mesh => mesh.Vertices).Where(v => v.Colors.Count > 0).Select(v => v.Colors[0]).ToList();
            var key = ChrBlend.Key(m.MTD);
            var draw = draws.GetValueOrDefault(key);
            var textures = m.Textures.Where(t => t.Path.Length > 0).Select(t =>
            {
                var texture = ChrSharedTextures.NameOf(t.Path);
                var tiling = t.TilingScale == System.Numerics.Vector2.One ? "" : FormattableString.Invariant($" x{t.TilingScale.X:0.##},{t.TilingScale.Y:0.##}");
                return $"{t.ParamName}={texture}@{held.GetValueOrDefault(texture, "-")}{tiling}";
            });
            rows.Add(string.Join('\t', id, name.Replace('\t', ' '), boss ? 1 : 0, m.Name, Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD)),
                shaders.GetValueOrDefault(key, "?"), draw.BlendMode, draw.AlphaRef, meshes.Count, meshes.Sum(mesh => mesh.Vertices.Count),
                colours.Count == 0 ? "none" : string.Create(CultureInfo.InvariantCulture, $"{colours.Average(v => v.R):0.00} {colours.Average(v => v.G):0.00} {colours.Average(v => v.B):0.00} {colours.Average(v => v.A):0.00}, {colours.Min(v => v.A):0.00}"),
                string.Join(" | ", textures)));
        }
        return rows;
    }

    // Which of DS3's character, part, object and shared files hold a texture of these names.
    private static ConcurrentDictionary<string, ConcurrentBag<string>> Search(GameArchives ds3, List<string> paths, HashSet<string> texturePaths)
    {
        var names = texturePaths.Select(ChrSharedTextures.NameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new ConcurrentDictionary<string, ConcurrentBag<string>>(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0)
            return found;
        var files = paths.Where(p => !p.StartsWith("/map/", StringComparison.OrdinalIgnoreCase)
            && System.Text.RegularExpressions.Regex.IsMatch(p, @"\.(tpf|texbnd|chrbnd|partsbnd|objbnd|ffxbnd)\.dcx$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
        Parallel.ForEach(files, path =>
        {
            try
            {
                foreach (var t in ChrSharedTextures.Textures(ds3, path).Where(t => names.Contains(t.Name)))
                    found.GetOrAdd(t.Name, _ => []).Add(path);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Console.Error.WriteLine($"warning: {path} not read ({ex.GetType().Name})");
            }
        });
        return found;
    }
}
