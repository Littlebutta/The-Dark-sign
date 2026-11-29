// PieceMats <map dir (Mods\ER\map\mXX\mXX_YY_00_00)> <model number regex> [minSize]: per mesh of the built map pieces whose file name
// matches: bounding box, FLVER material, its MATBIN (shader, samplers, colour params) and whether each sampler texture is in the
// map's own tpfbnds. Night 2026-11-29 diagnostic. SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads every file.
using System.Text.RegularExpressions; using SoulsFormats;
string dir = args[0]; var rx = new Regex(args[1]); float min = args.Length > 2 ? float.Parse(args[2]) : 0;
string mod = Path.GetFullPath(Path.Combine(dir, "..", "..", ".."));
var tex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var f in Directory.GetFiles(dir, "*.tpfbnd.dcx")) foreach (var e in BND4.Read(f).Files) { try { foreach (var t in TPF.Read(e.Bytes).Textures) tex.Add(t.Name); } catch { } }
var matbins = new Dictionary<string, MATBIN>(StringComparer.OrdinalIgnoreCase);
foreach (var f in Directory.GetFiles(Path.Combine(mod, "material"), "*.matbinbnd.dcx")) foreach (var e in BND4.Read(f).Files) { try { matbins[Path.GetFileNameWithoutExtension(e.Name)] = MATBIN.Read(e.Bytes); } catch { } }
Console.WriteLine($"# {tex.Count} textures in the map's tpfbnds, {matbins.Count} matbins in the mod");
foreach (var f in Directory.GetFiles(dir, "*.mapbnd.dcx").Where(x => rx.IsMatch(Path.GetFileName(x))))
{
    var fl = BND4.Read(f).Files.FirstOrDefault(e => e.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)); if (fl == null) continue;
    var flver = FLVER2.Read(fl.Bytes); Console.WriteLine($"== {Path.GetFileName(f)}: {flver.Meshes.Count} meshes");
    for (int i = 0; i < flver.Meshes.Count; i++)
    {
        var m = flver.Meshes[i]; var mat = flver.Materials[m.MaterialIndex]; if (m.Vertices.Count == 0) continue; var bb = (Min: new System.Numerics.Vector3(m.Vertices.Min(v => v.Position.X), m.Vertices.Min(v => v.Position.Y), m.Vertices.Min(v => v.Position.Z)), Max: new System.Numerics.Vector3(m.Vertices.Max(v => v.Position.X), m.Vertices.Max(v => v.Position.Y), m.Vertices.Max(v => v.Position.Z)));
        var sz = bb.Max - bb.Min; if (Math.Max(sz.X, sz.Z) < min) continue;
        string key = Path.GetFileNameWithoutExtension(mat.MTD);
        Console.WriteLine($"mesh {i}\tbox x {bb.Min.X:F0}..{bb.Max.X:F0} y {bb.Min.Y:F0}..{bb.Max.Y:F0} z {bb.Min.Z:F0}..{bb.Max.Z:F0}\tv{m.Vertices.Count}\tmaterial {mat.Name}\tmtd {mat.MTD}");
        if (matbins.TryGetValue(key, out var mb))
        {
            Console.WriteLine($"\tmatbin shader {mb.ShaderPath} source {mb.SourcePath}");
            foreach (var s in mb.Samplers) Console.WriteLine($"\tsampler {s.Type} = {(string.IsNullOrEmpty(s.Path) ? "(empty: shader default)" : s.Path)}{(string.IsNullOrEmpty(s.Path) ? "" : tex.Contains(Path.GetFileNameWithoutExtension(s.Path)) ? "  [in map tpf]" : "  [NOT in map tpf]")}");
            foreach (var p in mb.Params.Where(p => Regex.IsMatch(p.Name, "(?i)color|albedo|tint|emissive|water|scatter"))) Console.WriteLine($"\tparam {p.Name} = {(p.Value is float[] fa ? string.Join(",", fa.Select(x => x.ToString("0.###"))) : p.Value is int[] ia ? string.Join(",", ia) : p.Value)}");
        }
        else { Console.WriteLine($"\tno matbin '{key}' in the mod (vanilla material)"); foreach (var t in mat.Textures) Console.WriteLine($"\tflver texture {t.ParamName} = {t.Path}"); }
    }
}

