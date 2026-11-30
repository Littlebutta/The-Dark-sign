// Mb2Build (2026-11-30): builds the swap-test files for "DS3's baked lightmap through Elden Ring's two-layer blend shader".
// For the Firelink tunnel pieces, every wall_block_001/005/010 mesh becomes a vanilla M[AMSN_V][Mb2] material:
//   layer 0 = the wall's albedo + normal, layer 1 = the same albedo darkened (x DarkFactor) + same normal,
//   blend edge = a flat texture, mix per vertex = DS3's lightmap (g_DOLTexture1/2) at the vertex's DS3 lightmap UV.
// Variants differ only in which vertex channel carries the mix. Read-only on the game, Mods\ER and the DS3 extract;
// writes only under the output folder.
// Uses SoulsFormatsNEXT (TKGP and contributors), BCnEncoder.NET (Nominom), and the porter's GameArchives (UXM keys and
// file-name dictionary by Nordgaren et al.), MapModelPort.Conform/SetBoundingBox and WeaponTextures.Encode.
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;
using BCnEncoder.Shared.ImageFiles;
using DarkSign.Porter;
using DarkSign.Porter.Maps;
using SoulsFormats;

var opt = args.Select((a, i) => (a, i)).Where(x => x.a.StartsWith("--")).ToDictionary(x => x.a[2..], x => x.i + 1 < args.Length ? args[x.i + 1] : "");
string modDir = opt.GetValueOrDefault("mod", @"D:\The Dark sign\TheDarkSign\Mods\ER");
string outDir = opt.GetValueOrDefault("out", @"D:\The Dark sign\TheDarkSign\Work\scratch\grey-tunnels\mb2\out");
float dark = float.Parse(opt.GetValueOrDefault("dark", "0.15"), System.Globalization.CultureInfo.InvariantCulture);
float gain = float.Parse(opt.GetValueOrDefault("gain", "2.0"), System.Globalization.CultureInfo.InvariantCulture);
bool skipTpf = opt.ContainsKey("no-tpf");
var models = (opt.GetValueOrDefault("models", "m004200,m004511,m004530,m004540,m004550,m004555,m004560")).Split(',');
var wallAlbedos = new[] { "m40_00_wall_block_001_a", "m40_00_wall_block_005_a", "m40_00_wall_block_010_a" };
const string FlatEdge = "dks_mb2_flat_edge";
string Dark(string albedo) => albedo + "_dk";

var log = new StringBuilder();
void L(string s) { log.AppendLine(s); Console.WriteLine(s); }
string F(double d) => d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
static string Stem(string p) => Path.GetFileNameWithoutExtension((p ?? "").Replace('\\', '/').Split('/').Last());
static string ReplaceStem(string path, string oldStem, string newStem)
{
    var leaf = (path ?? "").Replace('\\', '/').Split('/').Last();
    return path[..^leaf.Length] + leaf.Replace(oldStem, newStem, StringComparison.OrdinalIgnoreCase);
}
Directory.CreateDirectory(outDir);
L($"Mb2Build {DateTime.Now:yyyy-MM-dd HH:mm}  mod {modDir}  dark x{F(dark)}  gain {F(gain)}");

var cache = new ExternalData(@"D:\The Dark sign\TheDarkSign\Work\cache");
var er = GameArchives.Open(PorterGame.EldenRing, @"D:\The Dark sign\ELDEN RING\Game", cache);
var ds3 = GameArchives.Open(PorterGame.DarkSouls3, @"D:\The Dark sign\DARK SOULS III\Game", cache);

// ---------- vanilla template: a m10 mesh on M[AMSN_V][Mb2] with two colour sets and the 8-bit blend UV ----------
var erMat = BND4.Read(er.Read("/material/allmaterial.matbinbnd.dcx"));
var erMatByStem = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
foreach (var f in erMat.Files) erMatByStem[Stem(f.Name)] = f;
FLVER2 tFlver = null; FLVER2.Mesh tMesh = null; string tStem = null, tPiece = null;
foreach (var path in er.Entries.Where(e => e.Path != null && e.Path.StartsWith("/map/m10/m10_00_00_00/") && e.Path.EndsWith(".mapbnd.dcx")).Select(e => e.Path).OrderBy(x => x))
{
    var fl = FLVER2.Read(BND4.Read(er.Read(path)).Files.First(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)).Bytes);
    foreach (var mesh in fl.Meshes)
    {
        var stem = Stem(fl.Materials[mesh.MaterialIndex].MTD);
        if (!erMatByStem.TryGetValue(stem, out var mf) || Stem(MATBIN.Read(mf.Bytes).ShaderPath) != "M[AMSN_V][Mb2]") continue;
        var lay = mesh.VertexBuffers.SelectMany(b => fl.BufferLayouts[b.LayoutIndex]).ToList();
        if (lay.Count(m => m.Semantic == FLVER.LayoutSemantic.VertexColor) == 2 && lay.Any(m => m.Semantic == FLVER.LayoutSemantic.UV && m.Type == FLVER.LayoutType.UByte4Norm))
        { tFlver = fl; tMesh = mesh; tStem = stem; tPiece = Stem(path); break; }
    }
    if (tMesh != null) break;
}
if (tMesh == null) throw new Exception("no vanilla M[AMSN_V][Mb2] template mesh in m10_00");
var tMaterial = tFlver.Materials[tMesh.MaterialIndex];
var tGx = tFlver.GXLists[tMaterial.GXIndex];
var tLayoutMembers = tMesh.VertexBuffers.SelectMany(b => tFlver.BufferLayouts[b.LayoutIndex]).ToList();
var tMatbinFile = erMatByStem[tStem];
var tMatbin = MATBIN.Read(tMatbinFile.Bytes);
L($"template: {tPiece} mesh {tFlver.Meshes.IndexOf(tMesh)} material `{tMaterial.Name}` MTD `{tMaterial.MTD}` matbin `{tStem}` layout [{string.Join(" ", tLayoutMembers.Select(m => $"{m.Semantic}{m.Index}:{m.Type}"))}] gx items {tGx.Count}");
L("template samplers: " + string.Join(", ", tMatbin.Samplers.Select(s => $"{s.Type}=`{s.Path}`")));
L("template params: " + string.Join("; ", tMatbin.Params.Select(p => $"{p.Name}={(p.Value is Array a ? string.Join(",", a.Cast<object>()) : p.Value)}")));

// ---------- DS3 lightmap inputs ----------
var ds3Tex = new Dictionary<string, (BXF4Reader r, BinderFileHeader h)>(StringComparer.OrdinalIgnoreCase);
foreach (var bhd in ds3.Entries.Where(e => e.Path != null && e.Path.StartsWith("/map/m40/") && e.Path.EndsWith(".tpfbhd")).Select(e => e.Path))
{
    var r = new BXF4Reader(ds3.Read(bhd), ds3.Read(bhd[..^3] + "bdt"));
    foreach (var h in r.Files) ds3Tex[Stem(Stem(h.Name))] = (r, h);
}
L($"DS3 m40 textures: {ds3Tex.Count}; gi atlas-like names: {string.Join(", ", ds3Tex.Keys.Where(k => k.Contains("_gi_") && !Regex.IsMatch(k, @"_m\d{6}_")).Take(12))}");
byte[] Ds3TexBytes(string name) { if (!ds3Tex.TryGetValue(name, out var e)) return null; var tpf = TPF.Read(e.r.ReadFile(e.h)); return (tpf.Textures.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? tpf.Textures[0]).Bytes; }
var pixCache = new Dictionary<string, (ColorRgba32[] px, int w, int h)?>(StringComparer.OrdinalIgnoreCase);
(ColorRgba32[] px, int w, int h)? Pixels(string name)
{
    if (pixCache.TryGetValue(name, out var c)) return c;
    var b = Ds3TexBytes(name); if (b == null) return pixCache[name] = null;
    using var ms = new MemoryStream(b);
    return pixCache[name] = (new BcDecoder().Decode(DdsFile.Load(ms)), BitConverter.ToInt32(b, 16), BitConverter.ToInt32(b, 12));
}
static double Lum((ColorRgba32[] px, int w, int h) img, Vector2 uv)
{
    // bilinear, wrapped
    double fx = (uv.X - Math.Floor(uv.X)) * img.w - 0.5, fy = (uv.Y - Math.Floor(uv.Y)) * img.h - 0.5;
    int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy); double ax = fx - x0, ay = fy - y0;
    double S(int x, int y) { x = ((x % img.w) + img.w) % img.w; y = ((y % img.h) + img.h) % img.h; var p = img.px[y * img.w + x]; return 0.299 * p.r + 0.587 * p.g + 0.114 * p.b; }
    return (S(x0, y0) * (1 - ax) + S(x0 + 1, y0) * ax) * (1 - ay) + (S(x0, y0 + 1) * (1 - ax) + S(x0 + 1, y0 + 1) * ax) * ay;
}
var msb = MSB3.Read(@"D:\The Dark sign\TheDarkSign\Work\extract\DS3\map\mapstudio\m40_00_00_00.msb");
var btab = BTAB.Read(@"D:\The Dark sign\TheDarkSign\Work\extract\DS3\map\m40_00_00_00\m40_00_00_00_0000.btab");

// ---------- build ----------
string[] variants = { "A_c0rgb", "B_c0alpha", "C_uv1", "D_c0rgb_inv" };
var newMats = new SortedDictionary<string, (string albedo, string normal)>(StringComparer.Ordinal);
var pieceFiles = new List<string>();
var plan = new StringBuilder();
foreach (var model in models)
{
    var parts = msb.Parts.MapPieces.Where(p => p.ModelName == model).ToList();
    var ds3Bnd = BND4.Read(Path.Combine(@"D:\The Dark sign\TheDarkSign\Work\extract\DS3\map\m40_00_00_00", $"m40_00_00_00_{model[1..]}.mapbnd"));
    var dfl = FLVER2.Read(ds3Bnd.Files.First(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)).Bytes);
    var livePath = Path.Combine(modDir, "map", "m45", "m45_00_00_00", $"m45_00_00_00_{model[1..]}.mapbnd.dcx");
    var liveBytes = File.ReadAllBytes(livePath);
    var ebnd0 = BND4.Read(liveBytes);
    var eflv0 = FLVER2.Read(ebnd0.Files.First(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)).Bytes);
    // the port can split or add meshes (blend layers), so DS3 meshes are matched to port meshes by vertex count + positions
    int MatchPort(FLVER2.Mesh dm) { for (int k = 0; k < eflv0.Meshes.Count; k++) { var em = eflv0.Meshes[k]; if (em.Vertices.Count != dm.Vertices.Count) continue; double md = 0; for (int i = 0; i < dm.Vertices.Count; i += Math.Max(1, dm.Vertices.Count / 500)) md = Math.Max(md, (dm.Vertices[i].Position - em.Vertices[i].Position).Length()); if (md < 0.01) return k; } return -1; }
    var part = parts.FirstOrDefault();
    L($"{model}: {parts.Count} msb part(s) ({string.Join(",", parts.Select(p => p.Name))}), {dfl.Meshes.Count} meshes");
    if (parts.Count != 1) L($"  WARNING: {parts.Count} parts share this model; one bake serves all of them");

    // per-mesh mix values (variant independent)
    var mixes = new Dictionary<int, float[]>(); var ds3Of = new Dictionary<int, int>();
    for (int mi = 0; mi < dfl.Meshes.Count; mi++)
    {
        var dm = dfl.Meshes[mi]; var mat = dfl.Materials[dm.MaterialIndex];
        var alb = Stem(mat.Textures.FirstOrDefault(t => t.ParamName == "g_DiffuseTexture")?.Path ?? "");
        if (!wallAlbedos.Contains(alb, StringComparer.OrdinalIgnoreCase)) continue;
        var pk = MatchPort(dm);
        if (pk < 0) { L($"  DS3 mesh {mi}: SKIP, no port mesh with the same vertices"); continue; }
        var dol0 = Stem(mat.Textures.FirstOrDefault(t => t.ParamName == "g_DOLTexture1")?.Path ?? "");
        var dol1 = Stem(mat.Textures.FirstOrDefault(t => t.ParamName == "g_DOLTexture2")?.Path ?? "");
        Vector2 off = Vector2.Zero, scl = Vector2.One;
        var be = part == null ? null : btab.Entries.FirstOrDefault(e => e.PartName == part.Name && e.MaterialName == mat.Name);
        if (be != null)
        {
            off = be.UVOffset; scl = be.UVScale;
            L($"  mesh {mi}: btab atlas {be.AtlasID} offset ({F(off.X)},{F(off.Y)}) scale ({F(scl.X)},{F(scl.Y)}) - atlas texture naming not resolved, SKIP");
            continue;
        }
        var p0 = Pixels(dol0); var p1 = Pixels(dol1);
        if (p0 == null) { L($"  mesh {mi}: SKIP, no lightmap {dol0}"); continue; }
        var mix = new float[dm.Vertices.Count];
        for (int i = 0; i < mix.Length; i++)
        {
            var luv = new Vector2(dm.Vertices[i].UVs[1].X, dm.Vertices[i].UVs[1].Y) * scl + off;
            double l = Lum(p0.Value, luv) + (p1 == null ? 0 : Lum(p1.Value, luv));
            mix[i] = (float)Math.Clamp(l / 255.0 * gain, 0, 1);
        }
        mixes[pk] = mix; ds3Of[pk] = mi;
        var sorted = mix.OrderBy(x => x).ToArray();
        var normal = Stem(mat.Textures.FirstOrDefault(t => t.ParamName == "g_BumpmapTexture")?.Path ?? "");
        var key = $"DKS_mb2_{alb.Replace("m40_00_", "")}";
        newMats[key] = (alb, normal);
        L($"  DS3 mesh {mi} -> port mesh {pk} `{mat.Name}` {alb}: {mix.Length} verts, mix mean {F(mix.Average())} p10 {F(sorted[mix.Length / 10])} p50 {F(sorted[mix.Length / 2])} p90 {F(sorted[mix.Length * 9 / 10])}, share at 1: {F(mix.Count(x => x >= 0.999f) / (double)mix.Length)}, at 0: {F(mix.Count(x => x <= 0.001f) / (double)mix.Length)}");
    }
    if (mixes.Count == 0) { L($"  {model}: no wall meshes baked"); continue; }

    foreach (var variant in variants)
    {
        var ebnd = BND4.Read(liveBytes);
        var ff = ebnd.Files.First(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase));
        var efl = FLVER2.Read(ff.Bytes);
        // template GX list + layout added once per flver
        efl.GXLists.Add(CloneGx(tGx)); int gxIndex = efl.GXLists.Count - 1;
        var layout = new FLVER2.BufferLayout(); layout.AddRange(tLayoutMembers.Select(m => new FLVER.LayoutMember(m.Type, m.Semantic, m.Index, 0, 0)));
        efl.BufferLayouts.Add(layout); int layoutIndex = efl.BufferLayouts.Count - 1;
        var matIndex = new Dictionary<string, int>();
        foreach (var (mi, mix) in mixes)
        {
            var dm = dfl.Meshes[ds3Of[mi]]; var alb = Stem(dfl.Materials[dm.MaterialIndex].Textures.First(t => t.ParamName == "g_DiffuseTexture").Path);
            var name = $"DKS_mb2_{alb.Replace("m40_00_", "")}";
            if (!matIndex.TryGetValue(name, out var idx))
            {
                efl.Materials.Add(new FLVER2.Material
                {
                    Name = name, MTD = ReplaceStem(tMaterial.MTD, tStem, name), GXIndex = gxIndex, Index = tMaterial.Index,
                    Textures = tMaterial.Textures.Select(t => new FLVER2.Texture(t.ParamName, "", t.TilingScale, t.TilingTypeU, t.TilingTypeV, t.Unk14, t.Unk18, t.Unk1C)).ToList(),
                });
                matIndex[name] = idx = efl.Materials.Count - 1;
            }
            var mesh = efl.Meshes[mi];
            mesh.MaterialIndex = idx;
            var uv0 = mesh.Vertices.Select(v => v.UVs.Count > 0 ? v.UVs[0] : Vector3.Zero).ToArray();
            MapModelPort.Conform(mesh, layout, layoutIndex);
            for (int i = 0; i < mesh.Vertices.Count; i++)
            {
                var v = mesh.Vertices[i]; float m = mix[i];
                v.UVs[0] = uv0[i];
                var c0 = new FLVER.VertexColor(1f, 1f, 1f, 1f);   // (a, r, g, b)
                var c1 = new FLVER.VertexColor(1f, 1f, 0f, 0f);   // ER's usual 1,0,0,1
                switch (variant)
                {
                    case "A_c0rgb": c0 = new FLVER.VertexColor(1f, m, m, m); break;
                    case "B_c0alpha": c0 = new FLVER.VertexColor(m, 1f, 1f, 1f); break;
                    case "C_uv1": v.UVs[1] = new Vector3(m, 0, 0); break;
                    case "D_c0rgb_inv": c0 = new FLVER.VertexColor(1f, 1 - m, 1 - m, 1 - m); break;
                }
                v.Colors[0] = c0; v.Colors[1] = c1;
            }
            MapModelPort.SetBoundingBox(mesh, efl.Header.Version);
        }
        ff.Bytes = efl.Write();
        var dst = Path.Combine(outDir, variant, "map", "m45", "m45_00_00_00", Path.GetFileName(livePath));
        Directory.CreateDirectory(Path.GetDirectoryName(dst));
        ebnd.Write(dst);
        // read-back check
        var chk = FLVER2.Read(BND4.Read(dst).Files.First(x => x.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)).Bytes);
        var cm = chk.Meshes[mixes.Keys.First()];
        if (cm.Vertices[0].Colors.Count != 2 || cm.Vertices[0].UVs.Count != 3) throw new Exception($"{variant} {model}: read-back layout wrong");
    }
    pieceFiles.Add($"map/m45/m45_00_00_00/{Path.GetFileName(livePath)}");
}

// ---------- matbins: copy of live allmaterial + one Mb2 matbin per wall albedo ----------
if (newMats.Count == 0) { File.WriteAllText(Path.Combine(outDir, "build.log"), log.ToString()); Console.WriteLine("nothing baked"); return; }
var liveMatPath = Path.Combine(modDir, "material", "allmaterial.matbinbnd.dcx");
var matbnd = BND4.Read(liveMatPath);
int nextId = matbnd.Files.Max(f => f.ID) + 1;
foreach (var (name, (alb, nrm)) in newMats)
{
    var mb = MATBIN.Read(tMatbinFile.Bytes);
    foreach (var s in mb.Samplers)
    {
        var t = s.Type;
        if (t.EndsWith("AlbedoMap_0")) s.Path = alb;
        else if (t.EndsWith("AlbedoMap_1")) s.Path = Dark(alb);
        else if (t.EndsWith("NormalMap_0") || t.EndsWith("NormalMap_1")) s.Path = nrm;
        else if (t.EndsWith("_BlendEdge")) s.Path = FlatEdge;
        s.Unk14 = Vector2.Zero;   // 1 x 1, as the port's plain materials
    }
    foreach (var p in mb.Params)
    {
        if (p.Name.StartsWith("group_") && p.Name.EndsWith("CommonUV-UVParam")) p.Value = new float[] { 1f, 1f };
        if (p.Name == "g_DiffuseMapColor") p.Value = new float[] { 1f, 1f, 1f };
    }
    mb.SourcePath = ReplaceStem(mb.SourcePath, tStem, name);
    matbnd.Files.RemoveAll(f => Stem(f.Name).Equals(name, StringComparison.OrdinalIgnoreCase));
    matbnd.Files.Add(new BinderFile(tMatbinFile.Flags, nextId++, ReplaceStem(tMatbinFile.Name, tStem, name), mb.Write()));
    L($"matbin {name}: albedo0 {alb}, albedo1 {Dark(alb)}, normals {nrm}, edge {FlatEdge}");
}
var matOut = Path.Combine(outDir, "shared", "material", "allmaterial.matbinbnd.dcx");
Directory.CreateDirectory(Path.GetDirectoryName(matOut));
matbnd.Write(matOut);

// ---------- textures: darkened albedos + flat edge, added to a copy of the live m45_0000 binder ----------
var liveBhd = Path.Combine(modDir, "map", "m45", "common", "m45_0000.tpfbhd");
var liveBdt = Path.ChangeExtension(liveBhd, ".tpfbdt");
var reader = new BXF4Reader(liveBhd, liveBdt);
var newTex = new List<TPF.Texture>();
foreach (var alb in newMats.Values.Select(x => x.albedo).Distinct())
{
    // pixels from DS3 (the port copies them byte for byte), darkened, written in DS3's own format
    var src = Ds3TexBytes(alb);
    var (px, w, h) = Decode(src);
    var rgba = new byte[w * h * 4];
    for (int i = 0; i < w * h; i++) { rgba[i * 4] = (byte)(px[i].r * dark); rgba[i * 4 + 1] = (byte)(px[i].g * dark); rgba[i * 4 + 2] = (byte)(px[i].b * dark); rgba[i * 4 + 3] = px[i].a; }
    int dxgi = BitConverter.ToInt32(src, 84) == 0x30315844 ? BitConverter.ToInt32(src, 128) : 72;
    newTex.Add(new TPF.Texture(Dark(alb), 0, 0, WeaponTextures.Encode(rgba, w, h, CompressionFormat.Bc1, dxgi), TPF.TPFPlatform.PC));
    L($"texture {Dark(alb)}: {w}x{h} BC1 DXGI {dxgi}, x{F(dark)}");
}
{
    var rgba = Enumerable.Repeat((byte)128, 64 * 64 * 4).ToArray(); for (int i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
    newTex.Add(new TPF.Texture(FlatEdge, 0, 0, WeaponTextures.Encode(rgba, 64, 64, CompressionFormat.Bc1, 71), TPF.TPFPlatform.PC));
    L($"texture {FlatEdge}: 64x64 BC1 linear, flat 128");
}
// entries exactly as the port writes them: "{name}.tpf.dcx" + low detail "{name}_l.tpf.dcx", Kraken
var built = MapTextures.BuildBinder(newTex, MapTextures.EntryCompression);
var texOutDir = Path.Combine(outDir, "shared", "map", "m45", "common");
Directory.CreateDirectory(texOutDir);
foreach (var f in built.Files) File.WriteAllBytes(Path.Combine(texOutDir, f.Name), f.Bytes);
if (!skipTpf)
{
    L("rewriting the texture binder copy (reads the whole live binder into memory) ...");
    var bxf = BXF4.Read(liveBhd, liveBdt);
    int id = bxf.Files.Max(f => f.ID) + 1;
    foreach (var f in built.Files)
    {
        bxf.Files.RemoveAll(x => x.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase));
        bxf.Files.Add(new BinderFile(bxf.Files[0].Flags, id++, f.Name, f.Bytes));
    }
    bxf.Write(Path.Combine(texOutDir, "m45_0000.tpfbhd"), Path.Combine(texOutDir, "m45_0000.tpfbdt"));
    var back = new BXF4Reader(Path.Combine(texOutDir, "m45_0000.tpfbhd"), Path.Combine(texOutDir, "m45_0000.tpfbdt"));
    L($"binder copy: {back.Files.Count} files (live {reader.Files.Count} + {built.Files.Count}); new entries read back: {string.Join(", ", back.Files.Where(x => built.Files.Any(b => b.Name == x.Name)).Select(x => x.Name))}");
}

// ---------- manifest ----------
var man = new StringBuilder("variant\trelative path\tsha256\n");
foreach (var v in variants) foreach (var p in pieceFiles) man.Append($"{v}\t{p}\t{Sha(Path.Combine(outDir, v, p))}\n");
foreach (var p in new[] { "material/allmaterial.matbinbnd.dcx" }.Concat(skipTpf ? [] : new[] { "map/m45/common/m45_0000.tpfbhd", "map/m45/common/m45_0000.tpfbdt" }))
    man.Append($"shared\t{p}\t{Sha(Path.Combine(outDir, "shared", p))}\n");
man.Append("# live inputs\n");
foreach (var p in pieceFiles.Concat(new[] { "material/allmaterial.matbinbnd.dcx", "map/m45/common/m45_0000.tpfbhd", "map/m45/common/m45_0000.tpfbdt" }))
    man.Append($"live\t{p}\t{Sha(Path.Combine(modDir, p))}\n");
File.WriteAllText(Path.Combine(outDir, "manifest.tsv"), man.ToString());
File.WriteAllText(Path.Combine(outDir, "build.log"), log.ToString());
Console.WriteLine("done");

static string Sha(string path) { using var s = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(s)); }
static (ColorRgba32[] px, int w, int h) Decode(byte[] dds) { using var ms = new MemoryStream(dds); return (new BcDecoder().Decode(DdsFile.Load(ms)), BitConverter.ToInt32(dds, 16), BitConverter.ToInt32(dds, 12)); }
static FLVER2.GXList CloneGx(FLVER2.GXList g)
{
    var n = new FLVER2.GXList();
    n.TerminatorID = g.TerminatorID; n.TerminatorLength = g.TerminatorLength;
    foreach (var it in g) n.Add(new FLVER2.GXItem(it.ID, it.Unk04, (byte[])it.Data.Clone()));
    return n;
}


