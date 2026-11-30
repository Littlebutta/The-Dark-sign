// MatProbe (2026-11-30): read-only material/texture/vertex dump of DS3 Firelink tunnel pieces vs the port's m45 pieces.
// Uses SoulsFormatsNEXT (SoulsFormats by TKGP and contributors) and BCnEncoder.NET (Nominom) from the porter build.
using System.Numerics;
using System.Text;
using SoulsFormats;
using BCnEncoder.Decoder;
using BCnEncoder.Shared.ImageFiles;

var ds3 = @"D:\The Dark sign\TheDarkSign\Work\extract\DS3";
if (args.Length > 1 && args[1] == "find") { foreach (var bhd in Directory.GetFiles(ds3, "*.tpfbhd", SearchOption.AllDirectories)) { var r0 = new BXF4Reader(bhd, Path.ChangeExtension(bhd, ".tpfbdt")); foreach (var h in r0.Files) if (args.Skip(2).Any(k => h.Name.Contains(k, StringComparison.OrdinalIgnoreCase))) Console.WriteLine($"{bhd} :: {h.Name} {h.CompressedSize}"); } foreach (var t in Directory.GetFiles(ds3, "*.tpf*", SearchOption.AllDirectories).Where(f => !f.EndsWith("bhd") && !f.EndsWith("bdt")).Where(f => args.Skip(2).Any(k => f.Contains(k, StringComparison.OrdinalIgnoreCase)))) Console.WriteLine("loose " + t); return; }
var er = @"D:\The Dark sign\TheDarkSign\Mods\ER";
var outDir = args.Length > 0 ? args[0] : ".";
var named = new[] { "m004320", "m004511", "m004540", "m004560" };
var pts = new[] { new Vector3(269, -60, 631), new Vector3(280, -60, 580) };
var wallKeys = new[] { "m40_00_wall_011", "m40_00_wall_012", "m40_00_wall_013", "m40_00_wall_block_001", "m40_00_wall_block_005", "m40_00_wall_block_010" };
var floorKeys = new[] { "ground_002" };
var sb = new StringBuilder();
void W(string s = "") { sb.AppendLine(s); }
string F(double d) => d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
string V(Vector3 v) => $"({F(v.X)},{F(v.Y)},{F(v.Z)})";

// ---------- MSB: pieces near the two spots ----------
var msb = MSB3.Read(Path.Combine(ds3, @"map\mapstudio\m40_00_00_00.msb"));
var mapDir = Path.Combine(ds3, @"map\m40_00_00_00");
var flvers = new Dictionary<string, FLVER2>();
FLVER2 LoadDs3(string model)
{
    if (flvers.TryGetValue(model, out var f)) return f;
    var p = Path.Combine(mapDir, $"m40_00_00_00_{model[1..]}.mapbnd");
    if (!File.Exists(p)) return flvers[model] = null;
    var bnd = BND4.Read(p);
    var file = bnd.Files.FirstOrDefault(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase));
    return flvers[model] = file == null ? null : FLVER2.Read(file.Bytes);
}
static float BoxDist(Vector3 p, Vector3 mn, Vector3 mx)
{
    var d = Vector3.Max(Vector3.Max(mn - p, p - mx), Vector3.Zero);
    return d.Length();
}
var near = new List<string>();
W("## Pieces near the spots (DS3 msb m40_00_00_00)");
foreach (var part in msb.Parts.MapPieces)
{
    var fl = LoadDs3(part.ModelName);
    if (fl == null) continue;
    var bmin = fl.Header.BoundingBoxMin; var bmax = fl.Header.BoundingBoxMax;
    if (bmin.X > bmax.X || (bmax - bmin).Length() > 2000) continue; // sky domes / empty boxes
    const float D2R = MathF.PI / 180;
    var xf = Matrix4x4.CreateScale(part.Scale) * Matrix4x4.CreateRotationX(part.Rotation.X * D2R) * Matrix4x4.CreateRotationZ(part.Rotation.Z * D2R) * Matrix4x4.CreateRotationY(part.Rotation.Y * D2R) * Matrix4x4.CreateTranslation(part.Position);
    var corners = Enumerable.Range(0, 8).Select(k => Vector3.Transform(new Vector3((k & 1) == 0 ? bmin.X : bmax.X, (k & 2) == 0 ? bmin.Y : bmax.Y, (k & 4) == 0 ? bmin.Z : bmax.Z), xf)).ToList();
    var mn = corners.Aggregate(Vector3.Min); var mx = corners.Aggregate(Vector3.Max);
    var d = pts.Select(p => BoxDist(p, Vector3.Min(mn, mx), Vector3.Max(mn, mx))).ToArray();
    if (d.Min() <= 15 || named.Contains(part.ModelName))
    {
        W($"- {part.Name} model {part.ModelName} pos {V(part.Position)} rot {V(part.Rotation)} scale {V(part.Scale)} box {V(mn)}-{V(mx)} dist Irina {F(d[0])} m, Yoel {F(d[1])} m");
        if (!near.Contains(part.ModelName)) near.Add(part.ModelName);
    }
}
W();

// ---------- MTD binder ----------
var mtdBnd = BND4.Read(Path.Combine(ds3, @"mtd\allmaterialbnd.mtdbnd"));
var mtds = mtdBnd.Files.ToDictionary(x => Path.GetFileName(x.Name).ToLowerInvariant(), x => x);

// ---------- Texture binders ----------
var ds3Tex = new List<(BXF4Reader r, BinderFileHeader h)>();
var game = DarkSign.Porter.GameArchives.Open(DarkSign.Porter.PorterGame.DarkSouls3, @"D:\The Dark sign\DARK SOULS III\Game", new DarkSign.Porter.ExternalData(@"D:\The Dark sign\TheDarkSign\Work\cache"));
var binders = game.Entries.Where(e => e.Path != null && e.Path.EndsWith(".tpfbhd", StringComparison.OrdinalIgnoreCase) && (e.Path.StartsWith("/map/m40/") || e.Path.Contains("m40_00_00_00"))).Select(e => e.Path).OrderBy(x => x).ToList();
W("DS3 texture binders read from the game archives: " + string.Join(", ", binders));
foreach (var bhd in binders)
{
    var r = new BXF4Reader(game.Read(bhd), game.Read(bhd[..^3] + "bdt"));
    foreach (var h in r.Files) ds3Tex.Add((r, h));
}
var erReader = new BXF4Reader(Path.Combine(er, @"map\m45\common\m45_0000.tpfbhd"), Path.Combine(er, @"map\m45\common\m45_0000.tpfbdt"));
var erTex = erReader.Files.Select(h => (r: erReader, h)).ToList();
W($"DS3 m40 texture binders: {ds3Tex.Count} tpfs; ER m45_0000: {erTex.Count} tpfs");
W();

static string Leaf(string p) => Path.GetFileNameWithoutExtension((p ?? "").Replace('\\', '/').Split('/').Last()).ToLowerInvariant();
TPF.Texture FindTex(List<(BXF4Reader r, BinderFileHeader h)> list, string leaf, out string where)
{
    where = null;
    foreach (var (r, h) in list)
    {
        var n = Path.GetFileName(h.Name).ToLowerInvariant();
        if (!n.StartsWith(leaf + ".tpf")) continue;
        var tpf = TPF.Read(r.ReadFile(h));
        where = Path.GetFileName(h.Name);
        return tpf.Textures.FirstOrDefault(t => t.Name.ToLowerInvariant() == leaf) ?? tpf.Textures.FirstOrDefault();
    }
    return null;
}
string DdsInfo(byte[] dds)
{
    if (dds.Length < 128 || BitConverter.ToInt32(dds, 0) != 0x20534444) return "(not DDS)";
    var four = Encoding.ASCII.GetString(dds, 84, 4);
    var fmt = four == "DX10" ? $"DXGI{BitConverter.ToInt32(dds, 128)}" : four.Trim('\0');
    return $"{BitConverter.ToInt32(dds, 16)}x{BitConverter.ToInt32(dds, 12)} {fmt} mips {BitConverter.ToInt32(dds, 28)}";
}
string Stats(byte[] dds)
{
    try
    {
        using var ms = new MemoryStream(dds);
        var px = new BcDecoder().Decode(DdsFile.Load(ms));
        double[] s = new double[4], q = new double[4];
        foreach (var c in px) { double[] v = { c.r, c.g, c.b, c.a }; for (int i = 0; i < 4; i++) { s[i] += v[i]; q[i] += v[i] * v[i]; } }
        int n = px.Length;
        var parts = "RGBA".Select((ch, i) => { var m = s[i] / n; return $"{ch} {m:0.0}Â sd {Math.Sqrt(Math.Max(0, q[i] / n - m * m)):0.0}"; });
        return string.Join("  ", parts);
    }
    catch (Exception ex) { return $"(not decoded: {ex.GetType().Name}: {ex.Message})"; }
}
var pixCache = new Dictionary<string, (BCnEncoder.Shared.ColorRgba32[] px, int w, int h)?>();
(BCnEncoder.Shared.ColorRgba32[] px, int w, int h)? Pixels(string path)
{
    var leaf = Leaf(path);
    if (pixCache.TryGetValue(leaf, out var c)) return c;
    var t = FindTex(ds3Tex, leaf, out _);
    if (t == null) return pixCache[leaf] = null;
    try { using var ms = new MemoryStream(t.Bytes); var px = new BcDecoder().Decode(DdsFile.Load(ms)); int w = BitConverter.ToInt32(t.Bytes, 16), h = BitConverter.ToInt32(t.Bytes, 12); return pixCache[leaf] = (px, w, h); }
    catch { return pixCache[leaf] = null; }
}
static double Lum((BCnEncoder.Shared.ColorRgba32[] px, int w, int h) img, float u, float v)
{
    int x = (int)Math.Floor((u - Math.Floor(u)) * img.w) % img.w, y = (int)Math.Floor((v - Math.Floor(v)) * img.h) % img.h;
    var p = img.px[y * img.w + x];
    return 0.299 * p.r + 0.587 * p.g + 0.114 * p.b;
}
var texDone = new Dictionary<string, string>();
string TexLine(string path, List<(BXF4Reader r, BinderFileHeader h)> list, string tag)
{
    var leaf = Leaf(path);
    if (leaf.Length == 0) return "(empty)";
    var key = tag + ":" + leaf;
    if (texDone.TryGetValue(key, out var done)) return done;
    var t = FindTex(list, leaf, out var where);
    var res = t == null ? $"{leaf}: NOT FOUND in {tag} binder"
        : $"{leaf} [{where}] fmtbyte {t.Format} {DdsInfo(t.Bytes)} bytes {t.Bytes.Length} sha {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(t.Bytes))[..16]} | top mip {Stats(t.Bytes)}";
    return texDone[key] = res;
}

// ---------- DS3 meshes ----------
var mtdUsed = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
var interesting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
W("## DS3 pieces: all materials (summary)");
foreach (var model in near)
{
    var fl = LoadDs3(model);
    W($"### {model}: {fl.Meshes.Count} meshes, {fl.Materials.Count} materials");
    foreach (var (m, i) in fl.Materials.Select((m, i) => (m, i)))
    {
        var verts = fl.Meshes.Where(x => x.MaterialIndex == i).Sum(x => x.Vertices.Count);
        var texs = string.Join(", ", m.Textures.Where(t => t.Path.Length > 0).Select(t => $"{t.ParamName}={Leaf(t.Path)}"));
        var hit = m.Textures.Any(t => wallKeys.Any(k => Leaf(t.Path).Contains(k))) ? " **WALL**" : m.Textures.Any(t => floorKeys.Any(k => Leaf(t.Path).Contains(k))) ? " **FLOOR**" : "";
        W($"- mat{i} `{m.Name}` MTD `{Path.GetFileName(m.MTD)}` verts {verts}{hit}: {texs}");
        mtdUsed.Add(Path.GetFileName(m.MTD));
        if (hit.Length > 0) interesting.Add($"{model}|{i}");
    }
    W();
}

W("## DS3 wall/floor materials in detail");
foreach (var key in interesting.OrderBy(x => x))
{
    var (model, i) = (key.Split('|')[0], int.Parse(key.Split('|')[1]));
    var fl = LoadDs3(model);
    var m = fl.Materials[i];
    W($"### {model} mat{i} `{m.Name}` MTD `{m.MTD}`");
    foreach (var t in m.Textures)
        W($"- slot `{t.ParamName}` path `{t.Path}` scale ({F(t.TilingScale.X)},{F(t.TilingScale.Y)}) tiling {t.TilingTypeU}/{t.TilingTypeV} unk14 {F(t.Unk14)} unk18 {F(t.Unk18)} unk1C {F(t.Unk1C)}");
    foreach (var mesh in fl.Meshes.Where(x => x.MaterialIndex == i))
    {
        var layouts = mesh.VertexBuffers.Select(vb => string.Join(" ", fl.BufferLayouts[vb.LayoutIndex].Select(lm => $"{lm.Semantic}{lm.Index}:{lm.Type}")));
        W($"- mesh {fl.Meshes.IndexOf(mesh)}: {mesh.Vertices.Count} verts, layout [{string.Join(" | ", layouts)}]");
        int nc = mesh.Vertices.Max(v => v.Colors.Count), nu = mesh.Vertices.Max(v => v.UVs.Count);
        for (int c = 0; c < nc; c++)
        {
            var cols = mesh.Vertices.Where(v => v.Colors.Count > c).Select(v => v.Colors[c]).ToList();
            string ch(Func<FLVER.VertexColor, float> f) { var a = cols.Select(f).ToList(); var mean = a.Average(); var sd = Math.Sqrt(a.Average(x => (x - mean) * (x - mean))); return $"{F(a.Min())}/{F(mean)}/{F(a.Max())} sd {F(sd)}"; }
            var distinct = cols.Select(x => (x.R, x.G, x.B, x.A)).Distinct().Count();
            W($"  - colour{c} (min/mean/max): R {ch(x => x.R)}; G {ch(x => x.G)}; B {ch(x => x.B)}; A {ch(x => x.A)}; distinct {distinct}");
        }
        for (int u = 0; u < nu; u++)
        {
            var uv = mesh.Vertices.Where(v => v.UVs.Count > u).Select(v => v.UVs[u]).ToList();
            W($"  - uv{u}: U {F(uv.Min(x => x.X))}..{F(uv.Max(x => x.X))} V {F(uv.Min(x => x.Y))}..{F(uv.Max(x => x.Y))} distinct {uv.Select(x => (x.X, x.Y)).Distinct().Count()}");
        }
        var pos = mesh.Vertices.Select(v => v.Position).ToList();
        W($"  - position box {V(pos.Aggregate(Vector3.Min))}-{V(pos.Aggregate(Vector3.Max))}; mean normal Y {F(mesh.Vertices.Average(v => v.Normal.Y))}");
        // What DS3 multiplies in: the baked lightmap (g_DOLTexture1) at the lightmap UV, and the albedo at uv0, per vertex.
        var dolPath = m.Textures.FirstOrDefault(t => t.ParamName == "g_DOLTexture1")?.Path;
        var albPath = m.Textures.FirstOrDefault(t => t.ParamName == "g_DiffuseTexture" || t.ParamName.EndsWith("AlbedoMap_0"))?.Path;
        if (dolPath != null && nu >= 2)
        {
            var dol = Pixels(dolPath); var alb = albPath == null ? null : Pixels(albPath);
            int lu = m.MTD.Contains("MultiBlend", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
            var L = new List<double>(); var A = new List<double>(); var P = new List<double>();
            foreach (var v in mesh.Vertices.Where(v => v.UVs.Count > lu))
            {
                double l = dol == null ? double.NaN : Lum(dol.Value, v.UVs[lu].X, v.UVs[lu].Y);
                double a = alb == null ? double.NaN : Lum(alb.Value, v.UVs[0].X, v.UVs[0].Y);
                L.Add(l); A.Add(a); P.Add(l * a / 255);
            }
            string st(List<double> x) => x.Count == 0 || double.IsNaN(x[0]) ? "n/a" : $"mean {x.Average():0.0} sd {Math.Sqrt(x.Average(y => (y - x.Average()) * (y - x.Average()))):0.0} p10 {x.OrderBy(y => y).ElementAt(x.Count / 10):0} p90 {x.OrderBy(y => y).ElementAt(x.Count * 9 / 10):0}";
            W($"  - per-vertex samples (0-255): lightmap dol_00 @uv{lu}: {st(L)}; albedo @uv0: {st(A)}; albedo x lightmap: {st(P)}");
        }
    }
    foreach (var t in m.Textures.Where(t => t.Path.Length > 0))
        W($"- tex `{t.ParamName}`: {TexLine(t.Path, ds3Tex, "DS3")}");
    W();
}

W("## MTDs used by these pieces");
foreach (var name in mtdUsed)
{
    if (!mtds.TryGetValue(name.ToLowerInvariant(), out var f)) { W($"### {name}: not in allmaterialbnd"); continue; }
    var mtd = MTD.Read(f.Bytes);
    W($"### {name}  shader `{mtd.ShaderPath}`  desc `{mtd.Description}`");
    W("- params: " + string.Join("; ", mtd.Params.Select(p => $"{p.Name}={(p.Value is Array a ? string.Join(",", a.Cast<object>()) : p.Value)}")));
    W("- textures: " + string.Join("; ", mtd.Textures.Select(t => $"{t.Type} uv{t.UVNumber} sdi{t.ShaderDataIndex}{(string.IsNullOrEmpty(t.Path) ? "" : " path " + t.Path)}{(t.UnkFloats?.Count > 0 ? " floats " + string.Join(",", t.UnkFloats) : "")}")));
}
W();

// ---------- ER port ----------
var matbnd = BND4.Read(Path.Combine(er, @"material\allmaterial.matbinbnd.dcx"));
var matbins = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
foreach (var f in matbnd.Files) matbins[Path.GetFileNameWithoutExtension(f.Name)] = f;
W("## Port (live Mods\\ER m45_00_00_00) same pieces");
foreach (var model in near)
{
    var p = Path.Combine(er, $@"map\m45\m45_00_00_00\m45_00_00_00_{model[1..]}.mapbnd.dcx");
    if (!File.Exists(p)) { W($"### {model}: no port file"); continue; }
    var bnd = BND4.Read(p);
    var file = bnd.Files.First(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase));
    var fl = FLVER2.Read(file.Bytes);
    W($"### {model}: {fl.Meshes.Count} meshes, {fl.Materials.Count} materials, layouts {fl.BufferLayouts.Count}");
    foreach (var (m, i) in fl.Materials.Select((m, i) => (m, i)))
    {
        var meshes = fl.Meshes.Where(x => x.MaterialIndex == i).ToList();
        var lay = meshes.Count == 0 ? "" : string.Join(" ", fl.BufferLayouts[meshes[0].VertexBuffers[0].LayoutIndex].Select(lm => $"{lm.Semantic}{lm.Index}:{lm.Type}"));
        var stem = Path.GetFileNameWithoutExtension(m.MTD);
        W($"- mat{i} `{m.Name}` MTD `{m.MTD}` verts {meshes.Sum(x => x.Vertices.Count)} layout [{lay}]");
        if (m.Textures.Any(t => t.Path.Length > 0)) W("  - flver textures: " + string.Join(", ", m.Textures.Where(t => t.Path.Length > 0).Select(t => $"{t.ParamName}={Leaf(t.Path)} scale ({F(t.TilingScale.X)},{F(t.TilingScale.Y)})")));
        if (meshes.Count > 0) { var uvs = meshes.SelectMany(x => x.Vertices).Where(v => v.UVs.Count > 0).Select(v => v.UVs[0]).ToList(); if (uvs.Count > 0) W($"  - uv0: U {F(uvs.Min(x => x.X))}..{F(uvs.Max(x => x.X))} V {F(uvs.Min(x => x.Y))}..{F(uvs.Max(x => x.Y))} distinct {uvs.Select(x => (x.X, x.Y)).Distinct().Count()} (uv sets {meshes[0].Vertices[0].UVs.Count})"); }
        if (meshes.Count > 0 && meshes[0].Vertices[0].Colors.Count > 0)
        {
            var cols = meshes.SelectMany(x => x.Vertices).Where(v => v.Colors.Count > 0).Select(v => v.Colors[0]).ToList();
            W($"  - colour0 mean R {F(cols.Average(c => c.R))} G {F(cols.Average(c => c.G))} B {F(cols.Average(c => c.B))} A {F(cols.Average(c => c.A))} distinct {cols.Select(c => (c.R, c.G, c.B, c.A)).Distinct().Count()}");
        }
        if (!matbins.TryGetValue(stem, out var mf)) { W($"  - matbin `{stem}` NOT in allmaterial"); continue; }
        var mb = MATBIN.Read(mf.Bytes);
        W($"  - matbin shader `{Path.GetFileName(mb.ShaderPath)}` source `{Path.GetFileName(mb.SourcePath)}`; params: {string.Join("; ", mb.Params.Select(x => $"{x.Name}={(x.Value is Array a ? string.Join(",", a.Cast<object>().Select(o => o is float ff ? F(ff) : o)) : x.Value)}"))}");
        foreach (var s in mb.Samplers)
            W($"  - sampler `{s.Type}` path `{s.Path}` scale ({F(s.Unk14.X)},{F(s.Unk14.Y)}) {(s.Path.Length > 0 ? TexLine(s.Path, erTex, "ER") : "")}");
    }
    W();
}
var outPath = Path.Combine(outDir, "B-raw.md");
File.WriteAllText(outPath, sb.ToString());
Console.WriteLine($"wrote {outPath} ({sb.Length} chars)");





