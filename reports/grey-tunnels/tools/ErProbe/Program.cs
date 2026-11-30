// ErProbe (2026-11-30): read-only survey of vanilla Elden Ring map shaders for a way to carry DS3's baked lightmap.
// Reads ER's archives through the porter's GameArchives (UXM keys + dictionary by Nordgaren et al.), parses with
// SoulsFormatsNEXT (TKGP and contributors). Writes C-raw.md.
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using SoulsFormats;
using DarkSign.Porter;

var outDir = args.Length > 0 ? args[0] : ".";
var sb = new StringBuilder();
void W(string s = "") => sb.AppendLine(s);
string F(double d) => double.IsNaN(d) ? "nan" : d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
static string Stem(string p) => Path.GetFileNameWithoutExtension((p ?? "").Replace('\\', '/').Split('/').Last());

var er = GameArchives.Open(PorterGame.EldenRing, @"D:\The Dark sign\ELDEN RING\Game", new ExternalData(@"D:\The Dark sign\TheDarkSign\Work\cache"));
var matbnd = BND4.Read(er.Read("/material/allmaterial.matbinbnd.dcx"));
var matFiles = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
foreach (var f in matbnd.Files) matFiles[Stem(f.Name)] = f;
var matCache = new Dictionary<string, MATBIN>(StringComparer.OrdinalIgnoreCase);
MATBIN Mat(string stem) { if (matCache.TryGetValue(stem, out var m)) return m; return matCache[stem] = matFiles.TryGetValue(stem, out var f) ? MATBIN.Read(f.Bytes) : null; }
string Shader(MATBIN m) => m == null ? "(no matbin)" : Stem(m.ShaderPath);
string Val(object v) => v is Array a ? string.Join(",", a.Cast<object>().Select(o => o is float x ? F(x) : o?.ToString())) : v is float y ? F(y) : v?.ToString();

// ---------- 2. matbin survey: second-UV-ish samplers ----------
var rx = new Regex("mask|ao|occl|light|dol|detail|blend|lm_|_lm", RegexOptions.IgnoreCase);
var byShader = new Dictionary<string, (int n, Dictionary<string, int> samplers)>();
foreach (var stem in matFiles.Keys)
{
    var m = Mat(stem); var sh = Shader(m);
    if (!byShader.TryGetValue(sh, out var e)) byShader[sh] = e = (0, new Dictionary<string, int>());
    e.n++;
    foreach (var s in m.Samplers)
    {
        var t = Regex.Replace(s.Type, @"^.*?__snp_", "");
        e.samplers[t] = e.samplers.GetValueOrDefault(t) + 1;
    }
    byShader[sh] = e;
}

if (args.Length > 1 && args[1] == "extra")
{
    foreach (var sh in new[] { "M[AMSN_V][Mb2]", "M[AMSN_V][Mb2][Ov_N]", "M[AMSN_V][Ov_N]", "M[AMSN_V][Ov_AN]", "M[AMSN_V][Mb3][VC][3Mask][Ov_N][Cover]", "M[AMSN_V][Mb3][3Mask][Ov_N]" })
    {
        var stems = matFiles.Keys.Where(s => Shader(Mat(s)) == sh).OrderBy(s => s).ToList();
        var stem = stems.FirstOrDefault(s => s.StartsWith("m10", StringComparison.OrdinalIgnoreCase)) ?? stems.FirstOrDefault();
        var m = stem == null ? null : Mat(stem);
        if (m == null) { W($"### {sh}: none"); continue; }
        W($"### {sh} (`{stem}`, {stems.Count} matbins)");
        W("- params: " + string.Join("; ", m.Params.Select(p => $"{p.Name}={Val(p.Value)}")));
        foreach (var s in m.Samplers) W($"- sampler {Regex.Replace(s.Type, @"^.*?__snp_", "")} = `{Stem(s.Path)}` unk14 ({F(s.Unk14.X)},{F(s.Unk14.Y)})");
        // params that differ across this shader's matbins
        var allp = stems.Select(Mat).SelectMany(mm => mm.Params.Select(p => (p.Name, V: Val(p.Value)))).GroupBy(x => x.Name).Where(g => g.Select(x => x.V).Distinct().Count() > 1).Select(g => $"{g.Key} ({g.Select(x => x.V).Distinct().Count()} values, e.g. {string.Join(" | ", g.Select(x => x.V).Distinct().Take(3))})");
        W("- params that vary across its matbins: " + string.Join("; ", allp));
    }
    // UV stats of blend meshes in m10
    int shown = 0;
    foreach (var path in er.Entries.Where(e => e.Path != null && e.Path.StartsWith("/map/m10/m10_00_00_00/") && e.Path.EndsWith(".mapbnd.dcx")).Select(e => e.Path).OrderBy(x => x))
    {
        var bnd = BND4.Read(er.Read(path)); var file = bnd.Files.FirstOrDefault(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)); if (file == null) continue;
        var fl = FLVER2.Read(file.Bytes);
        foreach (var mesh in fl.Meshes.Where(x => x.Vertices.Count > 200 && x.Vertices[0].UVs.Count >= 3))
        {
            var mat = fl.Materials[mesh.MaterialIndex]; var sh = Shader(Mat(Stem(mat.MTD)));
            var parts = Enumerable.Range(0, mesh.Vertices[0].UVs.Count).Select(u => { var uv = mesh.Vertices.Select(v => v.UVs[u]).ToList(); return $"uv{u} U {F(uv.Min(x => x.X))}..{F(uv.Max(x => x.X))} V {F(uv.Min(x => x.Y))}..{F(uv.Max(x => x.Y))} distinct {uv.Select(x => (x.X, x.Y)).Distinct().Count()}"; });
            W($"- {Stem(path)} mesh {fl.Meshes.IndexOf(mesh)} {sh} {mesh.Vertices.Count} verts: {string.Join("; ", parts)}");
            if (++shown >= 25) break;
        }
        if (shown >= 25) break;
    }
    var bt = BTAB.Read(@"D:\The Dark sign\TheDarkSign\Work\extract\DS3\map\m40_00_00_00\m40_00_00_00_0000.btab");
    W("btab first entries: " + string.Join("; ", bt.Entries.Take(6).Select(e => $"{e.PartName}/{e.MaterialName} atlas {e.AtlasID} off ({F(e.UVOffset.X)},{F(e.UVOffset.Y)}) scale ({F(e.UVScale.X)},{F(e.UVScale.Y)})")));
    foreach (var e in bt.Entries.Where(e => e.PartName.Contains("4560") || e.PartName.Contains("4555")).Take(30))
        W($"- `{e.PartName}` `{e.MaterialName}` atlas {e.AtlasID} off ({F(e.UVOffset.X)},{F(e.UVOffset.Y)}) scale ({F(e.UVScale.X)},{F(e.UVScale.Y)})");
    W($"atlas ids: {string.Join(", ", bt.Entries.GroupBy(e => e.AtlasID).Select(g => $"{g.Key} x{g.Count()}"))}; part names distinct {bt.Entries.Select(e => e.PartName).Distinct().Count()}");
    File.WriteAllText(Path.Combine(outDir, "C-extra.md"), sb.ToString()); Console.WriteLine("wrote C-extra.md"); return;
}

// ---------- 1. vanilla map pieces ----------
var maps = new[] { "m10_00_00_00", "m11_00_00_00", "m12_01_00_00", "m16_00_00_00" };
var pieces = new List<string>();
foreach (var map in maps)
    pieces.AddRange(er.Entries.Where(e => e.Path != null && e.Path.StartsWith($"/map/{map[..3]}/{map}/") && e.Path.EndsWith(".mapbnd.dcx")).Select(e => e.Path).OrderBy(x => x));
pieces.AddRange(er.Entries.Where(e => e.Path != null && Regex.IsMatch(e.Path, @"^/map/m60/m60_4[0-4]_3[6-9]_00/m60_4\d_3\d_00_\d+\.mapbnd\.dcx$")).Select(e => e.Path).OrderBy(x => x).Take(400));
W($"Pieces read: {pieces.Count} ({string.Join(", ", maps)} + up to 400 m60_40-44_36-39_00 pieces)");

// per shader family + colour index
var agg = new Dictionary<string, Acc>();
var layoutsBy = new Dictionary<string, Dictionary<string, int>>();
var examples = new List<(double sd, string text)>();
int readFail = 0;
foreach (var path in pieces)
{
    FLVER2 fl;
    try
    {
        var bnd = BND4.Read(er.Read(path));
        var file = bnd.Files.FirstOrDefault(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase));
        if (file == null) continue;
        fl = FLVER2.Read(file.Bytes);
    }
    catch { readFail++; continue; }
    foreach (var mesh in fl.Meshes)
    {
        if (mesh.Vertices.Count == 0) continue;
        var mat = fl.Materials[mesh.MaterialIndex];
        var mb = Mat(Stem(mat.MTD)); var sh = Shader(mb);
        var lay = string.Join(" ", mesh.VertexBuffers.SelectMany(vb => fl.BufferLayouts[vb.LayoutIndex]).Select(lm => $"{lm.Semantic}{lm.Index}:{lm.Type}"));
        if (!layoutsBy.TryGetValue(sh, out var ld)) layoutsBy[sh] = ld = new();
        var uvc = mesh.Vertices[0].UVs.Count; var cc = mesh.Vertices[0].Colors.Count;
        var key = $"uv{uvc} col{cc} | {lay}";
        ld[key] = ld.GetValueOrDefault(key) + 1;
        for (int c = 0; c < cc; c++)
        {
            var k = $"{sh} | colour{c}";
            if (!agg.TryGetValue(k, out var a)) agg[k] = a = new Acc();
            a.Add(mesh, c);
            // remember strongly varying lit meshes as examples
            var rs = mesh.Vertices.Select(v => (double)v.Colors[c].R).ToList(); var mr = rs.Average(); var sd = Math.Sqrt(rs.Average(x => (x - mr) * (x - mr)));
            if (sd > 0.05) examples.Add((sd, $"{Stem(path)} mesh {fl.Meshes.IndexOf(mesh)} `{Stem(mat.MTD)}` {sh} colour{c}: R mean {F(mr)} sd {F(sd)}, G {F(mesh.Vertices.Average(v => v.Colors[c].G))}, B {F(mesh.Vertices.Average(v => v.Colors[c].B))}, A {F(mesh.Vertices.Average(v => v.Colors[c].A))}, corr(R, normal.y) {F(Acc.Corr(mesh.Vertices.Select(v => (double)v.Colors[c].R), mesh.Vertices.Select(v => (double)v.Normal.Y)))}, {mesh.Vertices.Count} verts, uv sets {uvc}, samplers {string.Join("/", mb?.Samplers.Select(s => Regex.Replace(s.Type, @"^.*?__snp_", "")) ?? [])}"));
        }
        if (cc == 0) { var k = $"{sh} | (no colour)"; if (!agg.TryGetValue(k, out var a)) agg[k] = a = new Acc(); a.Meshes++; a.Verts += mesh.Vertices.Count; }
    }
}
W($"read failures: {readFail}");
W();
W("## 1. Vertex colour per shader family (vanilla map pieces)");
W("| shader | colour set | meshes | verts | R min/mean/max | G | B | A | meshes with R sd>0.05 | corr(R, normal.y) | corr(A, normal.y) |");
W("|---|---|---|---|---|---|---|---|---|---|---|");
foreach (var (k, a) in agg.OrderByDescending(x => x.Value.Verts))
{
    var p = k.Split(" | ");
    W(a.N == 0 ? $"| {p[0]} | none | {a.Meshes} | {a.Verts} | | | | | | | |"
        : $"| {p[0]} | {p[1]} | {a.Meshes} | {a.Verts} | {a.Ch(0)} | {a.Ch(1)} | {a.Ch(2)} | {a.Ch(3)} | {a.VaryR} | {F(a.CorrR())} | {F(a.CorrA())} |");
}
W();
W("### Most varying meshes (R sd > 0.05), top 40");
foreach (var e in examples.OrderByDescending(x => x.sd).Take(40)) W("- " + e.text);
W();
W("### Vertex layouts per shader family (count of meshes)");
foreach (var (sh, ld) in layoutsBy.OrderByDescending(x => x.Value.Values.Sum()))
{
    W($"- **{sh}**");
    foreach (var (l, n) in ld.OrderByDescending(x => x.Value).Take(4)) W($"  - {n}x {l}");
}
W();

W("## 2. Matbin shaders with mask / AO / light / detail / blend samplers (whole allmaterial)");
foreach (var (sh, e) in byShader.OrderByDescending(x => x.Value.n))
{
    var hits = e.samplers.Where(s => rx.IsMatch(s.Key)).ToList();
    if (hits.Count == 0) continue;
    var used = agg.Keys.Where(k => k.StartsWith(sh + " |")).Sum(k => agg[k].Meshes);
    W($"- **{sh}** ({e.n} matbins, {used} meshes in the pieces read): all samplers: {string.Join(", ", e.samplers.OrderByDescending(s => s.Value).Select(s => $"{s.Key} x{s.Value}"))}");
}
W();
W("### Every shader in allmaterial (matbin count)");
W(string.Join(", ", byShader.OrderByDescending(x => x.Value.n).Select(x => $"{x.Key} {x.Value.n}")));
W();

// ---------- 3. params ----------
W("## 3. Matbin params");
void Dump(string label, MATBIN m, string name)
{
    if (m == null) { W($"### {label}: not found"); return; }
    W($"### {label}: `{name}` shader `{m.ShaderPath}` source `{m.SourcePath}`");
    foreach (var p in m.Params) W($"- {p.Name} = {Val(p.Value)}");
    foreach (var s in m.Samplers) W($"- sampler {s.Type} = `{s.Path}` key {s.Key} unk14 ({F(s.Unk14.X)},{F(s.Unk14.Y)})");
}
var livePath = @"D:\The Dark sign\TheDarkSign\Mods\ER\material\allmaterial.matbinbnd.dcx"; if (!File.Exists(livePath)) { livePath = @"D:\The Dark sign\TheDarkSign\Work\scratch\grey-tunnels\root\TheDarkSign\Mods\ER\material\allmaterial.matbinbnd.dcx"; W("(live Mods\\ER allmaterial is absent right now - another thread has it out; using the scratch one-map port built from the same commit with --tint-plain, so its albedo sampler points at a checker)"); }
var live = BND4.Read(livePath);
var portWall = live.Files.FirstOrDefault(f => Stem(f.Name) == "DKS_40_00_00_00_A82B3792");
Dump("Port's plain wall (wall_block_001, live Mods\\ER)", portWall == null ? null : MATBIN.Read(portWall.Bytes), "DKS_40_00_00_00_A82B3792");
foreach (var want in new[] { "M[AMSN_V]", "M[AMSN]", "M[ARSN]" })
{
    var stem = matFiles.Keys.Where(s => Shader(Mat(s)) == want && s.StartsWith("m10", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s).FirstOrDefault()
               ?? matFiles.Keys.Where(s => Shader(Mat(s)) == want).OrderBy(s => s).FirstOrDefault();
    Dump($"Vanilla {want}", stem == null ? null : Mat(stem), stem);
}
foreach (var sh in byShader.Keys.Where(s => s.StartsWith("Mb2", StringComparison.OrdinalIgnoreCase) || s.StartsWith("Mb3", StringComparison.OrdinalIgnoreCase)).OrderByDescending(s => byShader[s].n).Take(2))
{
    var stem = matFiles.Keys.Where(s => Shader(Mat(s)) == sh && s.StartsWith("m10", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s).FirstOrDefault()
               ?? matFiles.Keys.Where(s => Shader(Mat(s)) == sh).OrderBy(s => s).FirstOrDefault();
    Dump($"Vanilla blend {sh}", stem == null ? null : Mat(stem), stem);
}
W();

// ---------- 4. DS3 btab ----------
W("## 4. DS3 lightmap atlas (m40_00_00_00_0000.btab)");
var btabPath = @"D:\The Dark sign\TheDarkSign\Work\extract\DS3\map\m40_00_00_00\m40_00_00_00_0000.btab";
var btab = BTAB.Read(btabPath);
W($"entries {btab.Entries.Count}, LongFormat {btab.LongFormat}, distinct atlas ids {btab.Entries.Select(e => e.AtlasID).Distinct().Count()}, entries with offset/scale != (0,0)/(1,1): {btab.Entries.Count(e => e.UVOffset != Vector2.Zero || e.UVScale != Vector2.One)}");
foreach (var e in btab.Entries.Where(e => Regex.IsMatch(e.PartName, "m00(4511|4530|4540|4550|4555|4560)")).Take(40))
    W($"- part `{e.PartName}` material `{e.MaterialName}` atlas {e.AtlasID} offset ({F(e.UVOffset.X)},{F(e.UVOffset.Y)}) scale ({F(e.UVScale.X)},{F(e.UVScale.Y)})");

File.WriteAllText(Path.Combine(outDir, "C-raw.md"), sb.ToString());
Console.WriteLine($"wrote C-raw.md ({sb.Length} chars)");

sealed class Acc
{
    public int Meshes, Verts, N, VaryR;
    double[] mn = { 9, 9, 9, 9 }, mx = { -9, -9, -9, -9 }, sum = new double[4];
    double sr, sy, srr, syy, sry, sa, saa, say;
    public void Add(FLVER2.Mesh mesh, int c)
    {
        Meshes++; Verts += mesh.Vertices.Count;
        var rs = new List<double>();
        foreach (var v in mesh.Vertices)
        {
            var col = v.Colors[c]; double[] ch = { col.R, col.G, col.B, col.A };
            for (int i = 0; i < 4; i++) { mn[i] = Math.Min(mn[i], ch[i]); mx[i] = Math.Max(mx[i], ch[i]); sum[i] += ch[i]; }
            double y = v.Normal.Y; N++;
            sr += col.R; srr += col.R * col.R; sy += y; syy += y * y; sry += col.R * y; sa += col.A; saa += col.A * col.A; say += col.A * y;
            rs.Add(col.R);
        }
        var m = rs.Average(); if (Math.Sqrt(rs.Average(x => (x - m) * (x - m))) > 0.05) VaryR++;
    }
    public string Ch(int i) => N == 0 ? "" : $"{mn[i]:0.##}/{sum[i] / N:0.##}/{mx[i]:0.##}";
    static double C(double n, double sx, double sxx, double sy, double syy, double sxy) { var d = Math.Sqrt((n * sxx - sx * sx) * (n * syy - sy * sy)); return d < 1e-9 ? double.NaN : (n * sxy - sx * sy) / d; }
    public double CorrR() => C(N, sr, srr, sy, syy, sry);
    public double CorrA() => C(N, sa, saa, sy, syy, say);
    public static double Corr(IEnumerable<double> a, IEnumerable<double> b)
    {
        var x = a.ToList(); var y = b.ToList(); double n = x.Count, sx = x.Sum(), sy = y.Sum(), sxx = x.Sum(v => v * v), syy = y.Sum(v => v * v), sxy = x.Zip(y, (p, q) => p * q).Sum();
        return C(n, sx, sxx, sy, syy, sxy);
    }
}




