// FogDepth: distances for screenshot pixels, so fog can be measured against distance. Night 2026-11-29 game test round 6.
//   cube  map=<Mods\ER\map\mXX\mXX_YY_00_00> msb=<msb.dcx> at=x,y,z out=<file.cube>
//         Draws every map piece of the built map (MSB transforms, best level of detail) into a 6-face distance cube around a point.
//   fit   cube= var=<fogged.png> clear=<no fog.png> [opaque=<opaque fog.png>] [yaw= range= pitch= prange= fov= cam= scale= gamma=]
//         Finds the camera (yaw, pitch, field of view, mirror) whose distances explain the fog difference best.
//   curve cube= yaw= pitch= fov= mirror= cam= clear= opaque= var=a.png,b.png [box=x0,y0,x1,y1] [gamma=2.2] [bands=..]
//         Fog share per distance band: least squares of (variant - clear) on (opaque - clear), in linear light.
//   view  cube= yaw= pitch= fov= mirror= cam= out=<png> : grey picture of log distance (to lay over a shot).
//   patch cube= yaw= pitch= fov= mirror= cam= box=x0,y0,x1,y1 shots=a.png,b.png : distance quartiles and mean colour of a box.
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads the map and the piece models. The PNG reader and the rasteriser are plain code.
using System.Globalization; using System.IO.Compression; using System.Numerics; using SoulsFormats;

var inv = CultureInfo.InvariantCulture;
var opt = args.Skip(1).Select(a => a.Split('=', 2)).Where(a => a.Length == 2).ToDictionary(a => a[0], a => a[1]);
string S(string k, string d = null) => opt.TryGetValue(k, out var v) ? v : d ?? throw new Exception($"missing {k}=");
float F(string k, float d = float.NaN) => opt.TryGetValue(k, out var v) ? float.Parse(v, inv) : float.IsNaN(d) ? throw new Exception($"missing {k}=") : d;
const int N = 1024; const float Near = 0.3f;
var faces = new (Vector3 f, Vector3 r, Vector3 u)[] {
    (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY), (Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY),
    (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY), (Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ), (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ) };

if (args[0] == "cube") BuildCube(); else if (args[0] == "fit") Fit(); else if (args[0] == "curve") Curve(); else if (args[0] == "view") View(); else if (args[0] == "patch") Patch(); else throw new Exception("mode?");

// ---------- cube ----------
void BuildCube()
{
    string dir = S("map"), name = Path.GetFileName(dir.TrimEnd('\\', '/')); var at = S("at").Split(',').Select(x => float.Parse(x, inv)).ToArray(); var centre = new Vector3(at[0], at[1], at[2]);
    var cube = new float[6][]; for (int i = 0; i < 6; i++) { cube[i] = new float[N * N]; Array.Fill(cube[i], float.PositiveInfinity); }
    var msb = MSBE.Read(S("msb")); var cache = new Dictionary<string, List<Vector3>>(); int pieces = 0, missing = 0; long tris = 0;
    foreach (var part in msb.Parts.MapPieces)
    {
        if (!cache.TryGetValue(part.ModelName, out var tri))
        {
            string f = Path.Combine(dir, $"{name}_{part.ModelName.Substring(1)}.mapbnd.dcx"); tri = File.Exists(f) ? LoadTris(f) : null; cache[part.ModelName] = tri;
            if (tri == null) missing++;
        }
        if (tri == null) continue; pieces++;
        var w = Matrix4x4.CreateScale(part.Scale) * Rot(part.Rotation * (MathF.PI / 180)) * Matrix4x4.CreateTranslation(part.Position);
        for (int i = 0; i + 2 < tri.Count; i += 3) { Raster(cube, Vector3.Transform(tri[i], w) - centre, Vector3.Transform(tri[i + 1], w) - centre, Vector3.Transform(tri[i + 2], w) - centre); tris++; }
    }
    using (var bw = new BinaryWriter(File.Create(S("out")))) { bw.Write(N); bw.Write(centre.X); bw.Write(centre.Y); bw.Write(centre.Z); foreach (var fc in cube) foreach (var v in fc) bw.Write(v); }
    var all = cube.SelectMany(x => x).Where(float.IsFinite).ToArray(); Array.Sort(all);
    Console.WriteLine($"{name}: {pieces} pieces ({cache.Count} models, {missing} model files missing), {tris} triangles; covered {100.0 * all.Length / (6.0 * N * N):0.0}% of all directions; distance median {all[all.Length / 2]:0.0} m, 90% {all[all.Length * 9 / 10]:0.0} m, max {all[^1]:0} m");
}
Matrix4x4 Rot(Vector3 r) => Matrix4x4.CreateRotationX(r.X) * Matrix4x4.CreateRotationZ(r.Z) * Matrix4x4.CreateRotationY(r.Y);
List<Vector3> LoadTris(string file)
{
    var list = new List<Vector3>();
    try
    {
        var fl = BND4.Read(file).Files.FirstOrDefault(e => e.Name.EndsWith(".flver", StringComparison.OrdinalIgnoreCase)); if (fl == null) return null;
        var flver = FLVER2.Read(fl.Bytes); dynamic dfl = flver; System.Collections.IList nodes = (System.Collections.IList)(flver.GetType().GetProperty("Nodes") ?? flver.GetType().GetProperty("Bones")).GetValue(flver);
        Matrix4x4 NodeWorld(int i) { var m = Matrix4x4.Identity; int guard = 0; while (i >= 0 && i < nodes.Count && guard++ < 64) { dynamic n = nodes[i]; Vector3 s = n.Scale, r = n.Rotation, t = n.Translation; m *= Matrix4x4.CreateScale(s) * Rot(r) * Matrix4x4.CreateTranslation(t); i = (int)n.ParentIndex; } return m; }
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.Vertices == null || mesh.Vertices.Count == 0 || mesh.FaceSets.Count == 0) continue;
            var pi = mesh.GetType().GetProperty("NodeIndex") ?? mesh.GetType().GetProperty("DefaultBoneIndex"); int ni = pi == null ? -1 : Convert.ToInt32(pi.GetValue(mesh));
            var w = NodeWorld(ni); bool ident = w.IsIdentity;
            var fs = mesh.FaceSets.FirstOrDefault(x => (int)x.Flags == 0) ?? mesh.FaceSets[0]; var ix = fs.Indices; int vc = mesh.Vertices.Count;
            Vector3 V(int i) { var p = mesh.Vertices[i].Position; return ident ? p : Vector3.Transform(p, w); }
            if (!fs.TriangleStrip) { for (int i = 0; i + 2 < ix.Count; i += 3) { if (ix[i] >= vc || ix[i + 1] >= vc || ix[i + 2] >= vc) continue; list.Add(V(ix[i])); list.Add(V(ix[i + 1])); list.Add(V(ix[i + 2])); } }
            else { for (int i = 0; i + 2 < ix.Count; i++) { int a = ix[i], b = ix[i + 1], c = ix[i + 2]; if (a >= vc || b >= vc || c >= vc || a == b || b == c || a == c) continue; list.Add(V(a)); list.Add(V(b)); list.Add(V(c)); } }
        }
    }
    catch (Exception e) { Console.WriteLine($"  {Path.GetFileName(file)}: {e.Message}"); return null; }
    return list;
}
void Raster(float[][] cube, Vector3 a, Vector3 b, Vector3 c)
{
    Span<Vector3> poly = stackalloc Vector3[8]; Span<Vector3> src = stackalloc Vector3[3];
    for (int fi = 0; fi < 6; fi++)
    {
        var (f, r, u) = faces[fi];
        src[0] = new Vector3(Vector3.Dot(a, r), Vector3.Dot(a, u), Vector3.Dot(a, f)); src[1] = new Vector3(Vector3.Dot(b, r), Vector3.Dot(b, u), Vector3.Dot(b, f)); src[2] = new Vector3(Vector3.Dot(c, r), Vector3.Dot(c, u), Vector3.Dot(c, f));
        if (src[0].Z < Near && src[1].Z < Near && src[2].Z < Near) continue;
        if ((src[0].X > src[0].Z && src[1].X > src[1].Z && src[2].X > src[2].Z) || (src[0].X < -src[0].Z && src[1].X < -src[1].Z && src[2].X < -src[2].Z)) continue;
        if ((src[0].Y > src[0].Z && src[1].Y > src[1].Z && src[2].Y > src[2].Z) || (src[0].Y < -src[0].Z && src[1].Y < -src[1].Z && src[2].Y < -src[2].Z)) continue;
        int n = 0;
        for (int i = 0; i < 3; i++)
        {
            var p = src[i]; var q = src[(i + 1) % 3]; bool pin = p.Z >= Near, qin = q.Z >= Near;
            if (pin) poly[n++] = p;
            if (pin != qin) { float t = (Near - p.Z) / (q.Z - p.Z); poly[n++] = p + (q - p) * t; }
        }
        if (n < 3) continue;
        var face = cube[fi];
        for (int k = 1; k + 1 < n; k++) Tri(face, poly[0], poly[k], poly[k + 1]);
    }
}
void Tri(float[] face, Vector3 p0, Vector3 p1, Vector3 p2)
{
    float w0 = 1 / p0.Z, w1 = 1 / p1.Z, w2 = 1 / p2.Z; float h = N * 0.5f;
    float x0 = (p0.X * w0 + 1) * h, y0 = (p0.Y * w0 + 1) * h, x1 = (p1.X * w1 + 1) * h, y1 = (p1.Y * w1 + 1) * h, x2 = (p2.X * w2 + 1) * h, y2 = (p2.Y * w2 + 1) * h;
    float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0); if (MathF.Abs(area) < 1e-9f) return;
    int minx = Math.Max(0, (int)MathF.Floor(MathF.Min(x0, MathF.Min(x1, x2)))), maxx = Math.Min(N - 1, (int)MathF.Ceiling(MathF.Max(x0, MathF.Max(x1, x2))));
    int miny = Math.Max(0, (int)MathF.Floor(MathF.Min(y0, MathF.Min(y1, y2)))), maxy = Math.Min(N - 1, (int)MathF.Ceiling(MathF.Max(y0, MathF.Max(y1, y2))));
    float ia = 1 / area;
    for (int y = miny; y <= maxy; y++)
    {
        float py = y + 0.5f;
        for (int x = minx; x <= maxx; x++)
        {
            float px = x + 0.5f;
            float e0 = ((x1 - px) * (y2 - py) - (x2 - px) * (y1 - py)) * ia, e1 = ((x2 - px) * (y0 - py) - (x0 - px) * (y2 - py)) * ia, e2 = 1 - e0 - e1;
            if (e0 < -0.001f || e1 < -0.001f || e2 < -0.001f) continue;
            float w = e0 * w0 + e1 * w1 + e2 * w2; if (w <= 0) continue; float z = 1 / w; float X = px / h - 1, Y = py / h - 1; float d = z * MathF.Sqrt(1 + X * X + Y * Y);
            int o = y * N + x; if (d < face[o]) face[o] = d;
        }
    }
}

// ---------- cube lookup and camera ----------
(float[][] cube, Vector3 centre) LoadCube(string path)
{
    using var br = new BinaryReader(File.OpenRead(path)); int n = br.ReadInt32(); if (n != N) throw new Exception("cube size"); var c = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
    var cube = new float[6][]; for (int i = 0; i < 6; i++) { var bytes = br.ReadBytes(N * N * 4); cube[i] = new float[N * N]; Buffer.BlockCopy(bytes, 0, cube[i], 0, bytes.Length); }
    return (cube, c);
}
float Look(float[][] cube, Vector3 d)
{
    int best = 0; float bd = float.NegativeInfinity; for (int i = 0; i < 6; i++) { float t = Vector3.Dot(d, faces[i].f); if (t > bd) { bd = t; best = i; } }
    var (f, r, u) = faces[best]; float x = Vector3.Dot(d, r) / bd, y = Vector3.Dot(d, u) / bd;
    int px = Math.Clamp((int)((x + 1) * 0.5f * N), 0, N - 1), py = Math.Clamp((int)((y + 1) * 0.5f * N), 0, N - 1); return cube[best][py * N + px];
}
// Distance from the camera (cam metres behind the cube centre along the view) for pixel (i, j) of a w x h picture.
float PixelDist(float[][] cube, float yaw, float pitch, float fov, int mirror, float cam, int i, int j, int w, int h)
{
    float cy = MathF.Cos(yaw), sy = MathF.Sin(yaw), cp = MathF.Cos(pitch), sp = MathF.Sin(pitch);
    var fwd = new Vector3(sy * cp, sp, cy * cp); var right = new Vector3(cy, 0, -sy) * mirror; var up = new Vector3(-sy * sp, cp, -cy * sp);
    float tv = MathF.Tan(fov * 0.5f), th = tv * w / h;
    var d = Vector3.Normalize(fwd + right * (th * (2 * (i + 0.5f) / w - 1)) + up * (tv * (1 - 2 * (j + 0.5f) / h)));
    var c = -fwd * cam; float t = Look(cube, d); if (!float.IsFinite(t)) return float.PositiveInfinity; t += cam;
    for (int k = 0; k < 3; k++) { var p = c + d * t; float dp = p.Length(); float dd = Look(cube, p / dp); if (!float.IsFinite(dd)) return float.PositiveInfinity; t += dd - dp; if (t < 0.5f) { t = 0.5f; break; } }
    return t;
}

// ---------- pictures ----------
(int w, int h, byte[] rgb) Png(string path)
{
    var data = File.ReadAllBytes(path); int pos = 8, w = 0, h = 0, ct = 0; var idat = new MemoryStream();
    while (pos < data.Length) { int len = (data[pos] << 24) | (data[pos + 1] << 16) | (data[pos + 2] << 8) | data[pos + 3]; string type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
        if (type == "IHDR") { w = (data[pos + 8] << 24) | (data[pos + 9] << 16) | (data[pos + 10] << 8) | data[pos + 11]; h = (data[pos + 12] << 24) | (data[pos + 13] << 16) | (data[pos + 14] << 8) | data[pos + 15]; if (data[pos + 16] != 8) throw new Exception("png bit depth"); ct = data[pos + 17]; if (data[pos + 20] != 0) throw new Exception("png interlaced"); }
        else if (type == "IDAT") idat.Write(data, pos + 8, len); else if (type == "IEND") break; pos += 12 + len; }
    int bpp = ct == 2 ? 3 : ct == 6 ? 4 : throw new Exception($"png colour type {ct}"); idat.Position = 0; var raw = new MemoryStream(); using (var z = new ZLibStream(idat, CompressionMode.Decompress)) z.CopyTo(raw);
    var r = raw.ToArray(); int stride = w * bpp; var cur = new byte[stride]; var prev = new byte[stride]; var rgb = new byte[w * h * 3];
    for (int y = 0; y < h; y++)
    {
        int o = y * (stride + 1); int ft = r[o]; Buffer.BlockCopy(r, o + 1, cur, 0, stride);
        for (int x = 0; x < stride; x++) { int a = x >= bpp ? cur[x - bpp] : 0, b = prev[x], c = x >= bpp ? prev[x - bpp] : 0; int v = cur[x];
            switch (ft) { case 1: v += a; break; case 2: v += b; break; case 3: v += (a + b) >> 1; break; case 4: { int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c); v += pa <= pb && pa <= pc ? a : pb <= pc ? b : c; break; } }
            cur[x] = (byte)v; }
        for (int x = 0; x < w; x++) { rgb[(y * w + x) * 3] = cur[x * bpp]; rgb[(y * w + x) * 3 + 1] = cur[x * bpp + 1]; rgb[(y * w + x) * 3 + 2] = cur[x * bpp + 2]; }
        (cur, prev) = (prev, cur);
    }
    return (w, h, rgb);
}
void WritePng(string path, int w, int h, byte[] grey)
{
    using var fs = File.Create(path); fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
    void Chunk(string type, byte[] body) { var len = BitConverter.GetBytes(body.Length); Array.Reverse(len); fs.Write(len); var tb = System.Text.Encoding.ASCII.GetBytes(type); fs.Write(tb); fs.Write(body); uint crc = Crc(tb.Concat(body).ToArray()); var cb = BitConverter.GetBytes(crc); Array.Reverse(cb); fs.Write(cb); }
    var ih = new byte[13]; ih[0] = (byte)(w >> 24); ih[1] = (byte)(w >> 16); ih[2] = (byte)(w >> 8); ih[3] = (byte)w; ih[4] = (byte)(h >> 24); ih[5] = (byte)(h >> 16); ih[6] = (byte)(h >> 8); ih[7] = (byte)h; ih[8] = 8; ih[9] = 0;
    Chunk("IHDR", ih); var raw = new MemoryStream(); using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true)) { for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(grey, y * w, w); } }
    Chunk("IDAT", raw.ToArray()); Chunk("IEND", Array.Empty<byte>());
}
uint Crc(byte[] d) { uint c = 0xFFFFFFFF; foreach (var b in d) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; } return ~c; }
// xfer=S0:L0,S1:L1,... (screen value : light, measured with opaque grey fog at fixed exposure) replaces the plain gamma curve:
// straight lines between the points in (screen/255)^2.2, a line through zero below the first point.
float[] Lin(byte[] rgb, float gamma) { var lut = new float[256]; for (int i = 0; i < 256; i++) lut[i] = MathF.Pow(i / 255f, gamma);
    if (opt.ContainsKey("xfer")) { var pts = S("xfer").Split(',').Select(x => x.Split(':')).Select(x => (p: MathF.Pow(float.Parse(x[0], inv) / 255f, 2.2f), l: float.Parse(x[1], inv))).OrderBy(x => x.p).ToArray();
        for (int i = 0; i < 256; i++) { float p = MathF.Pow(i / 255f, 2.2f); if (p <= pts[0].p) { lut[i] = pts[0].l * p / pts[0].p; continue; } int k = 0; while (k + 2 < pts.Length && p > pts[k + 1].p) k++; lut[i] = pts[k].l + (pts[k + 1].l - pts[k].l) * (p - pts[k].p) / (pts[k + 1].p - pts[k].p); } } var o = new float[rgb.Length]; for (int i = 0; i < rgb.Length; i++) o[i] = lut[rgb[i]]; return o; }

// ---------- fit ----------
void Fit()
{
    var (cube, _) = LoadCube(S("cube")); float gamma = F("gamma", 2.2f); var v = Png(S("var")); var c0 = Lin(Png(S("clear")).rgb, gamma); var cv = Lin(v.rgb, gamma); float[] cf = opt.ContainsKey("opaque") ? Lin(Png(S("opaque")).rgb, gamma) : null;
    int w = v.w, h = v.h, step = (int)F("step", 12); float scale = F("scale", 100), cam = F("cam", 4); int ymax = (int)F("ymax", 0.92f * h);
    float skyThr = F("sky", 0); var v0 = Png(S("clear"));   // sky=<brightness>: match bright sky in the clear shot against "no geometry within 3 km"
    var px = new List<(int i, int j, float s, float wt)>();
    for (int j = step / 2; j < ymax; j += step) for (int i = step / 2; i < w; i += step)
    {
        int o = (j * w + i) * 3; float s, wt;
        if (skyThr > 0) { s = (v0.rgb[o] + v0.rgb[o + 1] + v0.rgb[o + 2]) / 3f > skyThr ? 1 : 0; wt = 1; }
        else if (cf != null) { float num = 0, den = 0; for (int k = 0; k < 3; k++) { float df = cf[o + k] - c0[o + k]; num += (cv[o + k] - c0[o + k]) * df; den += df * df; } if (den < 1e-4f) continue; s = Math.Clamp(num / den, -0.5f, 1.5f); wt = MathF.Min(den, 0.05f); }
        else { s = 0; for (int k = 0; k < 3; k++) s += MathF.Abs(cv[o + k] - c0[o + k]); wt = 1; }
        px.Add((i, j, s, wt));
    }
    float y0 = F("yaw", 0), yr = F("range", 180), p0 = F("pitch", -8), pr = F("prange", 16); var fovs = opt.ContainsKey("fov") ? new[] { F("fov") } : new[] { 36f, 40, 44, 48, 52, 56, 60 }; var mirrors = opt.ContainsKey("mirror") ? new[] { (int)F("mirror") } : new[] { 1, -1 };
    double Score(float yaw, float pitch, float fov, int mir)
    {
        double sw = 0, sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0;
        foreach (var p in px) { float d = PixelDist(cube, yaw * MathF.PI / 180, pitch * MathF.PI / 180, fov * MathF.PI / 180, mir, cam, p.i, p.j, w, h); double x = skyThr > 0 ? (float.IsFinite(d) && d < 3000 ? 0 : 1) : float.IsFinite(d) ? 1 - Math.Exp(-d / scale) : 1; sw += p.wt; sx += p.wt * x; sy += p.wt * p.s; sxx += p.wt * x * x; syy += p.wt * p.s * p.s; sxy += p.wt * x * p.s; }
        double cov = sxy / sw - sx / sw * sy / sw, vx = sxx / sw - sx / sw * (sx / sw), vy = syy / sw - sy / sw * (sy / sw); return vx <= 0 || vy <= 0 ? -1 : cov / Math.Sqrt(vx * vy);
    }
    (double sc, float yaw, float pitch, float fov, int mir) best = (-2, 0, 0, 0, 1);
    float ys = yr > 30 ? 3 : 1.5f;
    foreach (int mir in mirrors) foreach (float fov in fovs) for (float pitch = p0 - pr; pitch <= p0 + pr; pitch += 4) for (float yaw = y0 - yr; yaw < y0 + yr; yaw += ys) { double sc = Score(yaw, pitch, fov, mir); if (sc > best.sc) best = (sc, yaw, pitch, fov, mir); }
    Console.WriteLine(string.Create(inv, $"coarse: corr {best.sc:0.000} yaw {best.yaw:0.0} pitch {best.pitch:0.0} fov {best.fov:0} mirror {best.mir}"));
    foreach (float st in new[] { 1.5f, 0.5f, 0.2f })
        for (int it = 0; it < 3; it++)
        {
            foreach (var (dy, dp, df) in new[] { (st, 0f, 0f), (-st, 0f, 0f), (0f, st, 0f), (0f, -st, 0f), (0f, 0f, st), (0f, 0f, -st) })
            { if (df != 0 && opt.ContainsKey("fov")) continue; double sc = Score(best.yaw + dy, best.pitch + dp, best.fov + df, best.mir); if (sc > best.sc) best = (sc, best.yaw + dy, best.pitch + dp, best.fov + df, best.mir); }
        }
    Console.WriteLine(string.Create(inv, $"fit: corr {best.sc:0.000} yaw={best.yaw:0.0} pitch={best.pitch:0.0} fov={best.fov:0.0} mirror={best.mir} ({px.Count} pixels)"));
}

float[] Depths(float[][] cube, int w, int h, int step)
{
    float yaw = F("yaw") * MathF.PI / 180, pitch = F("pitch") * MathF.PI / 180, fov = F("fov") * MathF.PI / 180, cam = F("cam", 4); int mir = (int)F("mirror", 1);
    var d = new float[w * h]; Array.Fill(d, float.NaN);
    for (int j = 0; j < h; j += step) for (int i = 0; i < w; i += step) d[j * w + i] = PixelDist(cube, yaw, pitch, fov, mir, cam, i, j, w, h);
    return d;
}

// ---------- curve ----------
void Curve()
{
    var (cube, _) = LoadCube(S("cube")); float gamma = F("gamma", 2.2f); var clear = Png(S("clear")); int w = clear.w, h = clear.h; var c0 = Lin(clear.rgb, gamma); var cf = Lin(Png(S("opaque")).rgb, gamma);
    if (opt.ContainsKey("fog") && !opt.ContainsKey("robe")) { var fb = Lin(S("fog").Split(',').Select(x => (byte)Math.Clamp(int.Parse(x), 0, 255)).ToArray(), gamma); for (int i = 0; i < cf.Length; i++) cf[i] = fb[i % 3]; }   // one fog colour for every pixel
    var names = S("var").Split(','); var vars = names.Select(n => Lin(Png(n).rgb, gamma)).ToArray(); int step = (int)F("step", 3); var d = Depths(cube, w, h, step);
    int[] box = opt.ContainsKey("box") ? S("box").Split(',').Select(int.Parse).ToArray() : new[] { 0, 0, w, (int)(0.92f * h) };
    float[] edges = S("bands", "0,5,10,15,20,30,40,50,60,70,85,100,125,150,200,250,300,400,500,700,1000,1500,3000").Split(',').Select(x => float.Parse(x, inv)).ToArray(); int nb = edges.Length;   // last band = sky (no geometry)
    var cnt = new int[nb]; var sd = new double[nb]; var den = new double[nb]; var num = new double[vars.Length, nb]; var col0 = new double[nb, 3]; var colf = new double[nb, 3]; var colv = new double[vars.Length, nb, 3];
    for (int j = box[1]; j < box[3]; j++) for (int i = box[0]; i < box[2]; i++)
    {
        float dist = d[j * w + i]; if (float.IsNaN(dist)) continue; int b = nb - 1; if (float.IsFinite(dist) && dist < edges[nb - 1]) { b = -1; for (int k = 0; k + 1 < nb; k++) if (dist >= edges[k] && dist < edges[k + 1]) { b = k; break; } if (b < 0) continue; }
        int o = (j * w + i) * 3; cnt[b]++; if (b < nb - 1) sd[b] += dist;
        for (int k = 0; k < 3; k++) { float df = cf[o + k] - c0[o + k]; den[b] += df * df; col0[b, k] += c0[o + k]; colf[b, k] += cf[o + k]; for (int v = 0; v < vars.Length; v++) { num[v, b] += (vars[v][o + k] - c0[o + k]) * df; colv[v, b, k] += vars[v][o + k]; } }
    }
    // Round 6 exposure correction: robe=box of the player's back (lit the same in every run) gives each run's exposure gain against the
    // clear run; rho=fog density per variant corrects the little fog between camera and player; fog=R,G,B is the opaque fog's screen
    // colour as seen in variant number fogvar. Shares are then (variant / gain - clear) on (fog / its gain - clear).
    if (opt.ContainsKey("robe"))
    {
        var rb = S("robe").Split(',').Select(int.Parse).ToArray(); var rho = S("rho").Split(',').Select(x => float.Parse(x, inv)).ToArray(); float camd = F("cam", 4); int fogvar = (int)F("fogvar");
        double Mean(float[] img) { double s = 0; int n = 0; for (int j = rb[1]; j < rb[3]; j++) for (int i = rb[0]; i < rb[2]; i++) { int o = (j * w + i) * 3; s += img[o] + img[o + 1] + img[o + 2]; n += 3; } return s / n; }
        var fs = S("fog").Split(',').Select(x => Math.Pow(float.Parse(x, inv) / 255, gamma)).ToArray(); double r0 = Mean(c0); var gain = new double[vars.Length]; double[] fogLin = null;
        for (int pass = 0; pass < 3; pass++)
        {
            for (int v = 0; v < vars.Length; v++) { double s4 = 1 - Math.Exp(-rho[v] * camd); double fm = fogLin == null ? r0 : (fogLin[0] + fogLin[1] + fogLin[2]) / 3; gain[v] = Mean(vars[v]) / (r0 * (1 - s4) + fm * s4); }
            fogLin = fs.Select(x => x / gain[fogvar]).ToArray();
        }
        Console.WriteLine("# exposure gain per variant: " + string.Join(" ", gain.Select(x => x.ToString("0.00", inv))) + "; fog colour at the clear run's exposure (screen): " + string.Join(" ", fogLin.Select(x => (255 * Math.Pow(x, 1 / gamma)).ToString("0", inv))));
        Array.Clear(den); Array.Clear(num);
        for (int j = box[1]; j < box[3]; j++) for (int i = box[0]; i < box[2]; i++)
        {
            float dist = d[j * w + i]; if (float.IsNaN(dist)) continue; int b = nb - 1; if (float.IsFinite(dist) && dist < edges[nb - 1]) { b = -1; for (int k = 0; k + 1 < nb; k++) if (dist >= edges[k] && dist < edges[k + 1]) { b = k; break; } if (b < 0) continue; }
            int o = (j * w + i) * 3;
            for (int k = 0; k < 3; k++) { double df = fogLin[k] - c0[o + k]; den[b] += df * df; for (int v = 0; v < vars.Length; v++) num[v, b] += (vars[v][o + k] / gain[v] - c0[o + k]) * df; }
        }
    }
    string Scr(double lin) => (255 * Math.Pow(Math.Max(lin, 0), 1 / gamma)).ToString("0", inv);
    Console.WriteLine("band m\tpixels\tmean m\tclear rgb\topaque rgb\t" + string.Join("\t", names.Select(n => Path.GetFileNameWithoutExtension(n) + " share\trgb")));
    for (int b = 0; b < nb; b++)
    {
        if (cnt[b] < 30) continue; string label = b == nb - 1 ? "sky" : $"{edges[b]:0}-{edges[b + 1]:0}";
        string line = $"{label}\t{cnt[b]}\t{(b == nb - 1 ? "-" : (sd[b] / cnt[b]).ToString("0", inv))}\t{Scr(col0[b, 0] / cnt[b])} {Scr(col0[b, 1] / cnt[b])} {Scr(col0[b, 2] / cnt[b])}\t{Scr(colf[b, 0] / cnt[b])} {Scr(colf[b, 1] / cnt[b])} {Scr(colf[b, 2] / cnt[b])}";
        for (int v = 0; v < vars.Length; v++) line += "\t" + (den[b] / cnt[b] < 1e-5 ? "n/a" : (num[v, b] / den[b]).ToString("0.000", inv)) + $"\t{Scr(colv[v, b, 0] / cnt[b])} {Scr(colv[v, b, 1] / cnt[b])} {Scr(colv[v, b, 2] / cnt[b])}";
        if (!opt.ContainsKey("raw")) Console.WriteLine(line);
        else { string rl = $"RAW\t{label}\t{cnt[b]}\t{(b == nb - 1 ? "inf" : (sd[b] / cnt[b]).ToString("0.0", inv))}\t{((col0[b, 0] + col0[b, 1] + col0[b, 2]) / (3 * cnt[b])).ToString("0.00000", inv)}"; for (int v = 0; v < vars.Length; v++) rl += "\t" + ((colv[v, b, 0] + colv[v, b, 1] + colv[v, b, 2]) / (3 * cnt[b])).ToString("0.00000", inv); Console.WriteLine(rl); }   // mean light per band: clear, then each variant
    }
}

void View()
{
    var (cube, _) = LoadCube(S("cube")); int w = 1280, h = 720; var d = Depths(cube, w, h, 1); var g = new byte[w * h];
    for (int i = 0; i < g.Length; i++) g[i] = float.IsFinite(d[i]) ? (byte)Math.Clamp(40 + 190 * (1 - Math.Log(Math.Max(d[i], 1)) / Math.Log(3000)), 0, 255) : (byte)0;
    for (int i = 0; i + w + 1 < g.Length; i++) { float a = d[i], b = d[i + 1], c = d[i + w]; if (float.IsFinite(a) != float.IsFinite(b) || float.IsFinite(a) != float.IsFinite(c) || (float.IsFinite(a) && (MathF.Abs(a - b) > 0.15f * a || MathF.Abs(a - c) > 0.15f * a))) g[i] = 255; }
    WritePng(S("out"), w, h, g); Console.WriteLine(S("out"));
}

void Patch()
{
    var (cube, _) = LoadCube(S("cube")); var box = S("box").Split(',').Select(int.Parse).ToArray(); var shots = S("shots").Split(','); var first = Png(shots[0]); int w = first.w, h = first.h; var d = Depths(cube, w, h, 2);
    var ds = new List<float>(); int sky = 0; for (int j = box[1]; j < box[3]; j++) for (int i = box[0]; i < box[2]; i++) { float x = d[j * w + i]; if (float.IsNaN(x)) continue; if (float.IsFinite(x)) ds.Add(x); else sky++; }
    ds.Sort(); string q = ds.Count == 0 ? "no geometry" : string.Create(inv, $"{ds[ds.Count / 4]:0} / {ds[ds.Count / 2]:0} / {ds[ds.Count * 3 / 4]:0} m"); Console.Write($"box {S("box")}: distance quartiles {q}, sky {100.0 * sky / Math.Max(1, sky + ds.Count):0}%");
    foreach (var s in shots) { var p = Png(s); double r = 0, g = 0, b = 0; int n = 0; for (int j = box[1]; j < box[3]; j += 2) for (int i = box[0]; i < box[2]; i += 2) { int o = (j * w + i) * 3; r += p.rgb[o]; g += p.rgb[o + 1]; b += p.rgb[o + 2]; n++; } Console.Write($"\t{Path.GetFileNameWithoutExtension(s)} {r / n:0} {g / n:0} {b / n:0}"); }
    Console.WriteLine();
}
