// DsRender (2026-11-30): an offline software render of DS3's own map data around one spot: albedo x baked lightmap
// (g_DOLTexture1/2), from a third-person camera placed like Elden Ring's in the test shots. It is a render of DS3 data,
// not a game capture: no dynamic lights, fog, effects, objects, characters or post-processing.
// Reads the DS3 extract (msb, mapbnds) and DS3's archives (textures) through the porter's GameArchives; read-only.
// Uses SoulsFormatsNEXT (TKGP and contributors) and BCnEncoder.NET (Nominom).
//   DsRender --spot 269,-59.5,631 --yaw 0 --pitch -10 --out x.png [--fov 48 --dist 3.4 --height 1.5 --w 1280 --h 707
//            --exposure 2.2 --mirror --views "0,0;90,0;180,0;270,0;0,30;0,-40" --label text]
using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Text.RegularExpressions;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;
using BCnEncoder.Shared.ImageFiles;
using DarkSign.Porter;
using SoulsFormats;

var opt = new Dictionary<string, string>();
for (int i = 0; i < args.Length; i++) if (args[i].StartsWith("--")) opt[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "1";
float Fl(string k, float d) => opt.TryGetValue(k, out var v) ? float.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : d;
var spotParts = opt.GetValueOrDefault("spot", "269,-59.5,631").Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
var spot = new Vector3(spotParts[0], spotParts[1], spotParts[2]);
int W = (int)Fl("w", 1280), H = (int)Fl("h", 707);
float fov = Fl("fov", 48), dist = Fl("dist", 3.4f), height = Fl("height", 1.5f), exposure = Fl("exposure", 2.2f), radius = Fl("radius", 45);
bool mirror = opt.ContainsKey("mirror"); string mode = opt.GetValueOrDefault("mode", "both");
var views = (opt.GetValueOrDefault("views", $"{Fl("yaw", 0)},{Fl("pitch", -10)}")).Split(';').Select(v => v.Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToList();
string outPath = opt.GetValueOrDefault("out", "render.png");
string label = opt.GetValueOrDefault("label", "RENDER OF DS3 DATA, NOT A GAME CAPTURE (albedo x baked lightmap)");
string ds3Dir = @"D:\The Dark sign\TheDarkSign\Work\extract\DS3";
static string Stem(string p) => Path.GetFileNameWithoutExtension((p ?? "").Replace('\\', '/').Split('/').Last());

var game = GameArchives.Open(PorterGame.DarkSouls3, @"D:\The Dark sign\DARK SOULS III\Game", new ExternalData(@"D:\The Dark sign\TheDarkSign\Work\cache"));
var texIndex = new Dictionary<string, (BXF4Reader r, BinderFileHeader h)>(StringComparer.OrdinalIgnoreCase);
foreach (var bhd in game.Entries.Where(e => e.Path != null && e.Path.StartsWith("/map/m40/") && e.Path.EndsWith(".tpfbhd")).Select(e => e.Path))
{
    var r = new BXF4Reader(game.Read(bhd), game.Read(bhd[..^3] + "bdt"));
    foreach (var h in r.Files) texIndex[Stem(Stem(h.Name))] = (r, h);
}
var texCache = new Dictionary<string, Tex>(StringComparer.OrdinalIgnoreCase);
Tex GetTex(string name)
{
    if (string.IsNullOrEmpty(name)) return null;
    if (texCache.TryGetValue(name, out var t)) return t;
    if (!texIndex.TryGetValue(name, out var e)) return texCache[name] = null;
    try
    {
        var tpf = TPF.Read(e.r.ReadFile(e.h));
        var b = (tpf.Textures.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? tpf.Textures[0]).Bytes;
        using var ms = new MemoryStream(b);
        return texCache[name] = new Tex(new BcDecoder().Decode(DdsFile.Load(ms)), BitConverter.ToInt32(b, 16), BitConverter.ToInt32(b, 12));
    }
    catch { return texCache[name] = null; }
}

// ---------- scene: every map piece part whose box is within radius of the spot ----------
var msb = MSB3.Read(Path.Combine(ds3Dir, @"map\mapstudio\m40_00_00_00.msb"));
var tris = new List<Tri>();
int partsUsed = 0; var usedNames = new List<string>();
var onlyModels = opt.TryGetValue("models", out var om) ? om.Split(',').ToHashSet() : null;
foreach (var part in msb.Parts.MapPieces)
{
    if (onlyModels != null && !onlyModels.Contains(part.ModelName)) continue;
    var p = Path.Combine(ds3Dir, @"map\m40_00_00_00", $"m40_00_00_00_{part.ModelName[1..]}.mapbnd");
    if (!File.Exists(p)) continue;
    FLVER2 fl;
    try { fl = FLVER2.Read(BND4.Read(p).Files.First(f => f.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)).Bytes); } catch { continue; }
    var bmin = fl.Header.BoundingBoxMin; var bmax = fl.Header.BoundingBoxMax;
    if (bmin.X > bmax.X || (bmax - bmin).Length() > 2000) continue;
    const float D = MathF.PI / 180;
    var xf = Matrix4x4.CreateScale(part.Scale) * Matrix4x4.CreateRotationX(part.Rotation.X * D) * Matrix4x4.CreateRotationZ(part.Rotation.Z * D) * Matrix4x4.CreateRotationY(part.Rotation.Y * D) * Matrix4x4.CreateTranslation(part.Position);
    var corners = Enumerable.Range(0, 8).Select(k => Vector3.Transform(new Vector3((k & 1) == 0 ? bmin.X : bmax.X, (k & 2) == 0 ? bmin.Y : bmax.Y, (k & 4) == 0 ? bmin.Z : bmax.Z), xf)).ToList();
    var mn = corners.Aggregate(Vector3.Min); var mx = corners.Aggregate(Vector3.Max);
    if ((Vector3.Max(Vector3.Max(mn - spot, spot - mx), Vector3.Zero)).Length() > radius) continue;
    partsUsed++; usedNames.Add(part.Name);
    foreach (var mesh in fl.Meshes)
    {
        var mat = fl.Materials[mesh.MaterialIndex];
        var mtd = Stem(mat.MTD);
        if (Regex.IsMatch(mtd, "water|decal|_add|sky|nolight|blur", RegexOptions.IgnoreCase)) continue;
        var albName = Stem(mat.Textures.FirstOrDefault(t => t.ParamName == "g_DiffuseTexture" && t.Path.Length > 0)?.Path
                           ?? mat.Textures.FirstOrDefault(t => t.ParamName.EndsWith("AlbedoMap_0") && t.Path.Length > 0)?.Path ?? "");
        var dol0 = Stem(mat.Textures.FirstOrDefault(t => t.ParamName == "g_DOLTexture1")?.Path ?? "");
        var dol1 = Stem(mat.Textures.FirstOrDefault(t => t.ParamName == "g_DOLTexture2")?.Path ?? "");
        bool multi = mtd.Contains("m_l", StringComparison.OrdinalIgnoreCase) && mat.Textures.Any(t => t.ParamName.Contains("GSBlendMap"));
        int lmUv = 1;   // plain: second pair of UV0 Short4; MultiBlend: UV1 Float2 in short units (/2048), UV2 is the blend weights
        bool edge = Regex.IsMatch(mtd, @"_e(_|$)|_e\b|edg", RegexOptions.IgnoreCase);
        var m = new Mat(GetTex(albName), GetTex(dol0), GetTex(dol1), edge);
        if (mesh.Vertices.Count == 0) continue;
        // multi-layer ground keeps its UV0 in short units (the porter's Conform divides by 2048 too)
        bool shortUnits = mesh.Vertices.Any(v => v.UVs.Count > 0 && (MathF.Abs(v.UVs[0].X) > 64 || MathF.Abs(v.UVs[0].Y) > 64));
        bool lmShort = mesh.Vertices.Any(v => v.UVs.Count > 1 && (MathF.Abs(v.UVs[1].X) > 8 || MathF.Abs(v.UVs[1].Y) > 8));
        var vs = mesh.Vertices.Select(v => new Vtx(Vector3.Transform(v.Position, xf),
            v.UVs.Count > 0 ? new Vector2(v.UVs[0].X, v.UVs[0].Y) / (shortUnits ? 2048f : 1f) : Vector2.Zero,
            v.UVs.Count > lmUv ? new Vector2(v.UVs[lmUv].X, v.UVs[lmUv].Y) / (lmShort ? 2048f : 1f) : new Vector2(-1, -1))).ToArray();
        var fs = mesh.FaceSets.FirstOrDefault(f => f.Flags == 0) ?? mesh.FaceSets.FirstOrDefault();
        if (fs == null) continue;
        foreach (var (a, b, c) in Triangles(fs))
            if (a < vs.Length && b < vs.Length && c < vs.Length) tris.Add(new Tri(vs[a], vs[b], vs[c], m));
    }
}
Console.WriteLine(string.Join(" ", usedNames)); Console.WriteLine($"{partsUsed} parts, {tris.Count} triangles, {texCache.Count(x => x.Value != null)} textures");

// ---------- render each view ----------
var images = new List<Bitmap>();
foreach (var view in views)
{
    float yaw = view[0], pitch = view[1];
    var target = spot + new Vector3(0, height, 0);
    var f = new Vector3(MathF.Sin(yaw * MathF.PI / 180) * MathF.Cos(pitch * MathF.PI / 180), MathF.Sin(pitch * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180) * MathF.Cos(pitch * MathF.PI / 180));
    // pull the camera in front of any wall between it and the target, as the game's camera does
    float d = dist;
    foreach (var t in tris) { var hit = RayHit(target, -f, t.A.P, t.B.P, t.C.P); if (hit > 0 && hit < d) d = hit; }
    d = MathF.Max(0.3f, d - 0.25f);
    var cam = target - f * d;
    var img = Render(cam, f);
    using (var gg = Graphics.FromImage(img)) { var ft = new Font("Segoe UI", Math.Max(12, H / 40), FontStyle.Bold, GraphicsUnit.Pixel); gg.FillRectangle(new SolidBrush(Color.FromArgb(160, 0, 0, 0)), 0, H - H / 22 - 8, W, H / 22 + 8); gg.DrawString("Render of DS3 data, not a game capture (albedo x baked lightmap, no dynamic light/fog/objects)", ft, Brushes.White, 8, H - H / 22 - 4); }
    images.Add(img);
    Console.WriteLine($"view yaw {yaw} pitch {pitch}: camera {cam} (dist {d:0.00})");
}

// sheet: views side by side (3 per row), each with a label bar
int cols = Math.Min(3, images.Count), rows = (images.Count + cols - 1) / cols, bar = 40;
using (var sheet = new Bitmap(cols * W, rows * (H + bar)))
using (var g = Graphics.FromImage(sheet))
{
    g.Clear(Color.FromArgb(24, 24, 24));
    var font = new Font("Segoe UI", 18, FontStyle.Bold, GraphicsUnit.Pixel);
    for (int i = 0; i < images.Count; i++)
    {
        int x = (i % cols) * W, y = (i / cols) * (H + bar);
        g.FillRectangle(new SolidBrush(Color.FromArgb(70, 60, 110)), x, y, W, bar);
        g.DrawString($"{label} | yaw {views[i][0]} pitch {views[i][1]}", font, Brushes.White, x + 8, y + 9);
        g.DrawImage(images[i], x, y + bar, W, H);
    }
    sheet.Save(outPath, outPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Jpeg : ImageFormat.Png);
}
// single views too, when more than one
if (images.Count > 1)
    for (int i = 0; i < images.Count; i++)
        images[i].Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath)), Path.GetFileNameWithoutExtension(outPath) + $"-{i + 1}" + Path.GetExtension(outPath)),
            outPath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Jpeg : ImageFormat.Png);
Console.WriteLine($"wrote {outPath}");

Bitmap Render(Vector3 cam, Vector3 fwd)
{
    var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, fwd));
    if (mirror) right = -right;
    var up = Vector3.Cross(fwd, right);
    if (mirror) up = -up;
    float focal = (H / 2f) / MathF.Tan(fov * MathF.PI / 360);
    const float near = 0.05f;
    var zbuf = new float[W * H]; Array.Fill(zbuf, float.MaxValue);
    var px = new int[W * H];
    foreach (var t in tris)
    {
        // camera space
        Cv C(Vtx v) { var r = v.P - cam; return new Cv(Vector3.Dot(r, right), Vector3.Dot(r, up), Vector3.Dot(r, fwd), v.Uv, v.Lm); }
        var poly = new List<Cv> { C(t.A), C(t.B), C(t.C) };
        if (poly.All(v => v.Z < near)) continue;
        if (poly.Any(v => v.Z < near)) poly = ClipNear(poly, near);
        if (poly.Count < 3) continue;
        for (int k = 1; k + 1 < poly.Count; k++) Raster(poly[0], poly[k], poly[k + 1], t.M, focal, zbuf, px);
    }
    var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
    var data = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
    System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
    bmp.UnlockBits(data);
    return bmp;
}

void Raster(Cv a, Cv b, Cv c, Mat m, float focal, float[] zbuf, int[] px)
{
    Vector2 S(Cv v) => new(W / 2f + v.X / v.Z * focal, H / 2f - v.Y / v.Z * focal);
    var sa = S(a); var sb = S(b); var sc = S(c);
    float area = (sb.X - sa.X) * (sc.Y - sa.Y) - (sb.Y - sa.Y) * (sc.X - sa.X);
    if (MathF.Abs(area) < 1e-6f) return;
    int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(sa.X, MathF.Min(sb.X, sc.X)))), x1 = Math.Min(W - 1, (int)MathF.Ceiling(MathF.Max(sa.X, MathF.Max(sb.X, sc.X))));
    int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(sa.Y, MathF.Min(sb.Y, sc.Y)))), y1 = Math.Min(H - 1, (int)MathF.Ceiling(MathF.Max(sa.Y, MathF.Max(sb.Y, sc.Y))));
    if (x0 > x1 || y0 > y1) return;
    float ia = 1 / a.Z, ib = 1 / b.Z, ic = 1 / c.Z;
    for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            float qx = x + 0.5f, qy = y + 0.5f;
            float w0 = ((sb.X - qx) * (sc.Y - qy) - (sb.Y - qy) * (sc.X - qx)) / area;
            float w1 = ((sc.X - qx) * (sa.Y - qy) - (sc.Y - qy) * (sa.X - qx)) / area;
            float w2 = 1 - w0 - w1;
            if (w0 < 0 || w1 < 0 || w2 < 0) continue;
            float iz = w0 * ia + w1 * ib + w2 * ic; float z = 1 / iz;
            int idx = y * W + x;
            if (z >= zbuf[idx]) continue;
            var uv = (a.Uv * (w0 * ia) + b.Uv * (w1 * ib) + c.Uv * (w2 * ic)) * z;
            var lm = (a.Lm * (w0 * ia) + b.Lm * (w1 * ib) + c.Lm * (w2 * ic)) * z;
            var alb = m.Albedo?.Sample(uv) ?? new Vector4(0.5f, 0.5f, 0.5f, 1);
            if (m.Edge && alb.W < 0.5f) continue;
            Vector3 light;
            if (m.Dol0 != null && lm.X >= -0.5f)
            {
                var l0 = m.Dol0.Sample(lm); var l1 = m.Dol1?.Sample(lm) ?? Vector4.Zero;
                // dol_00 is grey; dol_01 is not plain colour (it reads green/purple as RGB), so only its luminance is used, as in Mb2Build
                float g1 = 0.299f * l1.X + 0.587f * l1.Y + 0.114f * l1.Z;
                light = new Vector3(l0.X + g1, l0.Y + g1, l0.Z + g1);
            }
            else light = new Vector3(0.25f);   // no lightmap (instanced/atlased pieces): flat ambient
            var col = mode == "albedo" ? new Vector3(alb.X, alb.Y, alb.Z) : mode == "light" ? Vector3.Clamp(light * exposure * 0.5f, Vector3.Zero, Vector3.One) : mode == "lmuv" ? new Vector3(lm.X - MathF.Floor(lm.X), lm.Y - MathF.Floor(lm.Y), 0) : Vector3.Clamp(new Vector3(alb.X, alb.Y, alb.Z) * light * exposure, Vector3.Zero, Vector3.One);
            zbuf[idx] = z;
            px[idx] = unchecked((int)0xFF000000) | ((int)(col.X * 255) << 16) | ((int)(col.Y * 255) << 8) | (int)(col.Z * 255);
        }
}

static List<Cv> ClipNear(List<Cv> poly, float near)
{
    var o = new List<Cv>();
    for (int i = 0; i < poly.Count; i++)
    {
        var p = poly[i]; var q = poly[(i + 1) % poly.Count];
        bool pin = p.Z >= near, qin = q.Z >= near;
        if (pin) o.Add(p);
        if (pin != qin)
        {
            float t = (near - p.Z) / (q.Z - p.Z);
            o.Add(new Cv(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t, near, Vector2.Lerp(p.Uv, q.Uv, t), Vector2.Lerp(p.Lm, q.Lm, t)));
        }
    }
    return o;
}

static float RayHit(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
{
    var e1 = b - a; var e2 = c - a; var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
    if (MathF.Abs(det) < 1e-8f) return -1;
    float inv = 1 / det; var s = o - a; float u = Vector3.Dot(s, p) * inv; if (u < 0 || u > 1) return -1;
    var q = Vector3.Cross(s, e1); float v = Vector3.Dot(d, q) * inv; if (v < 0 || u + v > 1) return -1;
    return Vector3.Dot(e2, q) * inv;
}

static IEnumerable<(int, int, int)> Triangles(FLVER2.FaceSet fs)
{
    var ix = fs.Indices;
    if (!fs.TriangleStrip) { for (int i = 0; i + 2 < ix.Count; i += 3) yield return (ix[i], ix[i + 1], ix[i + 2]); yield break; }
    bool flip = false;
    for (int i = 0; i + 2 < ix.Count; i++)
    {
        int a = ix[i], b = ix[i + 1], c = ix[i + 2];
        if (a == 0xFFFF || b == 0xFFFF || c == 0xFFFF) { flip = false; continue; }
        if (a != b && b != c && a != c) yield return flip ? (a, c, b) : (a, b, c);
        flip = !flip;
    }
}

record Vtx(Vector3 P, Vector2 Uv, Vector2 Lm);
record Tri(Vtx A, Vtx B, Vtx C, Mat M);
record Mat(Tex Albedo, Tex Dol0, Tex Dol1, bool Edge);
readonly record struct Cv(float X, float Y, float Z, Vector2 Uv, Vector2 Lm);
sealed class Tex(ColorRgba32[] px, int w, int h)
{
    // bilinear, wrapped; returns 0..1 RGBA
    public Vector4 Sample(Vector2 uv)
    {
        float fx = (uv.X - MathF.Floor(uv.X)) * w - 0.5f, fy = (uv.Y - MathF.Floor(uv.Y)) * h - 0.5f;
        int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy); float ax = fx - x0, ay = fy - y0;
        Vector4 P(int x, int y) { x = ((x % w) + w) % w; y = ((y % h) + h) % h; var c = px[y * w + x]; return new Vector4(c.r, c.g, c.b, c.a) / 255f; }
        return Vector4.Lerp(Vector4.Lerp(P(x0, y0), P(x0 + 1, y0), ax), Vector4.Lerp(P(x0, y0 + 1), P(x0 + 1, y0 + 1), ax), ay);
    }
}






