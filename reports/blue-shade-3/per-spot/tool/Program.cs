// bs3: BS3-2 measurements for the blue-shade thread (2026-12-23), on the porter's own code (porter-main = main d6a1480).
//   probes <ds3 map> <entity> [r]        DS3 probes near the spot's bonfire part (world space, moved by the map offset with
//                                        MapBakedLight.ReadProbes): all within r (4) m plus the 8 nearest.
//   envspot <mod dir> <slot> <x> <y> <z> [binder index 00]
//                                        the slot's environment boxes holding the point (the winner: largest UnkT34), the
//                                        winner's and the map-wide 900 volume's W texel there, and their cube greys.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using DarkSign.Porter;
using DarkSign.Porter.Maps;
using SoulsFormats;

static class P
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string F(float v, string f = "0.###") => v.ToString(f, Inv);

    static int Main(string[] a)
    {
        var ds3 = GameArchives.Open(PorterGame.DarkSouls3, @"D:\The Dark sign\DARK SOULS III\Game", new ExternalData(@"D:\The Dark sign\TheDarkSign\Work\cache"));
        if (a[0] == "probes") { Probes(ds3, a[1], int.Parse(a[2]), a.Length > 3 ? float.Parse(a[3], Inv) : 4f); return 0; }
        if (a[0] == "envspot") { EnvSpot(a[1], a[2], new Vector3(float.Parse(a[3], Inv), float.Parse(a[4], Inv), float.Parse(a[5], Inv)), a.Length > 6 ? a[6] : "00", a.Length > 7 ? a[7] : null); return 0; }
        if (a[0] == "blackcubes") { BlackCubes(a[1], a[2]); return 0; }
        if (a[0] == "volfix") { foreach (var f in a.Skip(3)) VolFix(f, Path.Combine(a[2], Path.GetFileName(f)), a[1]); return 0; }
        if (a[0] == "nosfx") { // nosfx <msb.dcx> <out> [effect id]: the layout without its SFX regions (placed effects), or without that effect's
            var raw = File.ReadAllBytes(a[1]); var (inner, comp) = GameArchives.SplitCompression(raw);
            var m = MSBE.Read(inner); int n = a.Length > 3 ? m.Regions.SFX.RemoveAll(x => x.EffectID == int.Parse(a[3])) : m.Regions.SFX.Count; if (a.Length <= 3) m.Regions.SFX.Clear(); var w = m.Write();
            File.WriteAllBytes(a[2], comp is null ? w : DcxPack.Compress(w, comp)); Console.WriteLine($"{Path.GetFileName(a[1])}: {n} SFX regions removed, {raw.Length} -> {new FileInfo(a[2]).Length} bytes"); return 0; }
        if (a[0] == "sfxnear") { // sfxnear <msb.dcx> x y z r: SFX regions near a point
            var m = MSBE.Read(File.ReadAllBytes(a[1])); var at = new Vector3(float.Parse(a[2], Inv), float.Parse(a[3], Inv), float.Parse(a[4], Inv)); float r = float.Parse(a[5], Inv);
            var near = m.Regions.SFX.Select(x => (x, d: Vector3.Distance(x.Position, at))).Where(x => x.d <= r).OrderBy(x => x.d).ToList();
            Console.WriteLine($"{m.Regions.SFX.Count} SFX regions, {near.Count} within {r} m: " + string.Join(" ", near.GroupBy(x => x.x.EffectID).OrderByDescending(g => g.Count()).Select(g => $"{g.Key}x{g.Count()}({g.Min(y => y.d):0}m)"))); return 0; }
        if (a[0] == "alphas") { // alphas <envmap binder>...: per W volume, texels at alpha 0, 1, 2+
            foreach (var f in a.Skip(1)) { var b = BND4.Read(File.ReadAllBytes(f)); var line = new List<string>();
                foreach (var bf in b.Files) { var fb = DCX.Is(bf.Bytes) ? DCX.Decompress(bf.Bytes) : bf.Bytes; if (!TPF.Is(fb)) continue;
                    foreach (var t in TPF.Read(fb).Textures) if (t.Name.Contains("GIIV") && t.Name.EndsWith("_W") && MapLightDiag.DecodeVolume(t.Bytes) is { } v)
                        line.Add($"{t.Name[t.Name.IndexOf("GIIV")..]} a0 {v.Px.Count(c => c.a == 0)} a1 {v.Px.Count(c => c.a == 1)} of {v.Px.Length}"); }
                Console.WriteLine($"{Path.GetFileName(f)}: " + string.Join("; ", line)); } return 0; }
        if (a[0] == "tpfinfo") { // tpfinfo <ffxbnd(.dcx)> <name part>...: format and mean texel of the matching effect textures (first is the binder)
            var b = BND4.Read(DCX.Is(File.ReadAllBytes(a[1])) ? DCX.Decompress(File.ReadAllBytes(a[1])) : File.ReadAllBytes(a[1]));
            foreach (var f in b.Files.Where(f => a.Skip(2).Any(x => f.Name.Contains(x, StringComparison.OrdinalIgnoreCase)))) {
                var fb = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes; if (!TPF.Is(fb)) continue; var t0 = TPF.Read(fb);
                foreach (var t in t0.Textures) { var (off, dxgi) = MapEnvironment.Layout(t.Bytes); string four = System.Text.Encoding.ASCII.GetString(t.Bytes, 84, 4);
                    Console.WriteLine($"{t.Name}: tpf format {t.Format} flags {t.Flags1} platform {t0.Platform} enc {t0.Encoding} | dds {BitConverter.ToInt32(t.Bytes, 16)}x{BitConverter.ToInt32(t.Bytes, 12)} mips {BitConverter.ToInt32(t.Bytes, 28)} fourcc {four} dxgi {dxgi} bytes {t.Bytes.Length}"); } } return 0; }
        if (a[0] == "tpfpng") { // tpfpng <ffxbnd(.dcx)> <texture name> <out prefix>: decoded (BC7/BC1) as <prefix>-rgb.png and -a.png, with means
            var raw = File.ReadAllBytes(a[1]); var b = BND4.Read(DCX.Is(raw) ? DCX.Decompress(raw) : raw);
            foreach (var f in b.Files) { var fb = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes; if (!TPF.Is(fb)) continue;
                foreach (var t in TPF.Read(fb).Textures.Where(t => t.Name.Equals(a[2], StringComparison.OrdinalIgnoreCase))) {
                    File.WriteAllBytes(a[3] + ".dds", t.Bytes); var (off, dxgi) = MapEnvironment.Layout(t.Bytes); int w = BitConverter.ToInt32(t.Bytes, 16), h = BitConverter.ToInt32(t.Bytes, 12);
                    var fmt = dxgi is 98 or 99 ? BCnEncoder.Shared.CompressionFormat.Bc7 : BCnEncoder.Shared.CompressionFormat.Bc1WithAlpha; int size = ((w + 3) / 4) * ((h + 3) / 4) * (dxgi is 98 or 99 ? 16 : 8);
                    if (off < 0) off = 128; var px = new BCnEncoder.Decoder.BcDecoder().DecodeRaw(t.Bytes.AsSpan(off, size).ToArray(), w, h, fmt);
                    var rgb = new byte[w * h * 3]; var al = new byte[w * h]; for (int i = 0; i < px.Length; i++) { rgb[i * 3] = px[i].r; rgb[i * 3 + 1] = px[i].g; rgb[i * 3 + 2] = px[i].b; al[i] = px[i].a; }
                    File.WriteAllBytes(a[3] + "-rgb.ppm", System.Text.Encoding.ASCII.GetBytes($"P6 {w} {h} 255\n").Concat(rgb).ToArray()); File.WriteAllBytes(a[3] + "-a.pgm", System.Text.Encoding.ASCII.GetBytes($"P5 {w} {h} 255\n").Concat(al).ToArray());
                    double L(double v) => Math.Pow(v / 255.0, 2.2); Console.WriteLine($"{t.Name} {w}x{h} dxgi {dxgi}: mean rgb {px.Average(p => (p.r + p.g + p.b) / 3.0) / 255:0.000} alpha {px.Average(p => (double)p.a) / 255:0.000}; as rgb*a: read as stored {px.Average(p => (p.r + p.g + p.b) / 765.0 * p.a / 255.0):0.0000}, rgb from sRGB {px.Average(p => (L(p.r) + L(p.g) + L(p.b)) / 3 * p.a / 255.0):0.0000}; max a {px.Max(p => p.a)} max rgb {px.Max(p => p.r)}"); } } return 0; }
        if (a[0] == "tpfformats") { // tpfformats <ffxbnd(.dcx)>: how many effect textures per format
            var raw = File.ReadAllBytes(a[1]); var b = BND4.Read(DCX.Is(raw) ? DCX.Decompress(raw) : raw); var h = new Dictionary<string, int>();
            foreach (var f in b.Files) { var fb = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes; if (!TPF.Is(fb)) continue;
                foreach (var t in TPF.Read(fb).Textures) { var (off, dxgi) = MapEnvironment.Layout(t.Bytes); var sfx = System.Text.RegularExpressions.Regex.Match(t.Name, "_[a-z]+$").Value; var k = $"{(t.Name.StartsWith("s900") || t.Name.StartsWith("s90") && t.Name.Length >= 7 ? "s90xxxx" : "other  ")} {sfx,-4} fmt {t.Format} {System.Text.Encoding.ASCII.GetString(t.Bytes, 84, 4)} dxgi {dxgi}"; h[k] = h.GetValueOrDefault(k) + 1; } }
            foreach (var kv in h.OrderByDescending(x => x.Value)) Console.WriteLine($"{kv.Value,6}  {kv.Key}"); return 0; }
        if (a[0] == "gpall") { // gpall <param name part> <gparam.dcx>...: every value with its light set / value ID
            foreach (var f in a.Skip(2)) { var gp = GPARAM.Read(DCX.Decompress(File.ReadAllBytes(f)));
                foreach (var g in gp.Groups) foreach (var pr in g.Params.Where(x => x.Name1.Contains(a[1], StringComparison.OrdinalIgnoreCase)))
                    Console.WriteLine($"{Path.GetFileName(f)[..^11]} {pr.Name1} = " + string.Join(" ; ", pr.Values.Select((v, i) => $"{(pr.ValueIDs != null && i < pr.ValueIDs.Count ? pr.ValueIDs[i] : i)}:{v}"))); } return 0; }
        Console.WriteLine("modes: probes, envspot, blackcubes"); return 1;
    }

    static void Probes(GameArchives ds3, string map, int entity, float r)
    {
        var id = MapId.Parse(map);
        var mraw = ds3.Read($"/map/mapstudio/{map}.msb.dcx");
        var msb = MSB3.Read(DCX.Is(mraw) ? DCX.Decompress(mraw) : mraw);
        var at = msb.Parts.GetEntries().Cast<MSB3.Part>().First(p => p.EntityID == entity).Position;
        var path = MapBakedLight.ProbePath(ds3, id)!;
        var notes = new List<string>();
        var probes = MapBakedLight.ReadProbes(BTPB.Read(ds3.Read(path)), msb, notes);
        float sky = MapBakedLight.OpenSky(probes);
        Console.WriteLine($"{map} entity {entity} at {F(at.X, "0.0")} {F(at.Y, "0.0")} {F(at.Z, "0.0")} (world); {Path.GetFileName(path)}: {probes.Count} probes; {string.Join("; ", notes)}");
        Console.WriteLine($"open sky (MapBakedLight.OpenSky, 75th percentile of order-0 max channel under open sky) = {F(sky, "0.#")}");
        var byDist = probes.Select(p => (P: p, D: Vector3.Distance(p.Position, at))).OrderBy(x => x.D).ToList();
        var pick = byDist.Where(x => x.D <= r).ToList();
        foreach (var x in byDist.Take(8)) if (!pick.Contains(x)) pick.Add(x);
        Console.WriteLine($"{pick.Count(x => x.D <= r)} probes within {r} m, listed with the 8 nearest:");
        Console.WriteLine("  dist   position                 order-0 R G B              bright/sky  R/G    B/G    sun mask");
        float sr = 0, sg = 0, sb = 0;
        foreach (var (p, d) in pick.OrderBy(x => x.D))
        {
            float R = p.Sh[0], G = p.Sh[1], B = p.Sh[2], m = MathF.Max(R, MathF.Max(G, B));
            sr += R; sg += G; sb += B;
            Console.WriteLine($"  {F(d, "0.0"),5}  {F(p.Position.X, "0.0"),7} {F(p.Position.Y, "0.0"),7} {F(p.Position.Z, "0.0"),7}  {F(R, "0.0"),7} {F(G, "0.0"),7} {F(B, "0.0"),7}  {F(m / sky, "0.000"),8}   {F(G > 0 ? R / G : 0, "0.000")}  {F(G > 0 ? B / G : 0, "0.000")}  {p.SunMask}");
        }
        Console.WriteLine($"  mean of the listed: R/G {F(sg > 0 ? sr / sg : 0)} B/G {F(sg > 0 ? sb / sg : 0)}, brightness {F(MathF.Max(sr, MathF.Max(sg, sb)) / pick.Count / sky)} of open sky");
    }

    static void EnvSpot(string mod, string slot, Vector3 at, string binderIndex, string binderMod)
    {
        var msbPath = Path.Combine(mod, "map", "mapstudio", $"{slot}.msb.dcx");
        var msb = MSBE.Read(File.ReadAllBytes(msbPath));
        Console.WriteLine($"{slot} at {F(at.X, "0.0")} {F(at.Y, "0.0")} {F(at.Z, "0.0")}: {msb.Regions.EnvironmentMapEffectBoxes.Count} environment boxes, {msb.Regions.EnvironmentMapPoints.Count} points");
        var holding = new List<(MSBE.Region.EnvironmentMapEffectBox Box, Vector3 Local, Vector3 Size)>();
        foreach (var b in msb.Regions.EnvironmentMapEffectBoxes)
        {
            if (b.Shape is not MSB.Shape.Box s) continue;
            var size = new Vector3(s.Width, s.Height, s.Depth);
            var local = Vector3.Transform(at, MapLightAreas.ToLocal(b.Position, b.Rotation));
            if (MapLightAreas.Within(local, size)) holding.Add((b, local, size));
        }
        foreach (var h in holding.OrderByDescending(h => h.Box.UnkT34))
            Console.WriteLine($"  holds: {h.Box.Name} UnkT34 {h.Box.UnkT34} UnkT0A {h.Box.UnkT0A} size {F(h.Size.X, "0.#")} x {F(h.Size.Y, "0.#")} x {F(h.Size.Z, "0.#")} rot {F(h.Box.Rotation.Y, "0.#")}");
        var area = slot.Substring(0, 3);
        var binder = Path.Combine(mod, "map", area, slot, $"{slot}_envmap_{binderIndex}_high_00.tpfbnd.dcx");
        if (binderMod is not null && File.Exists(Path.Combine(binderMod, "map", area, slot, Path.GetFileName(binder)))) binder = Path.Combine(binderMod, "map", area, slot, Path.GetFileName(binder));
        Console.WriteLine($"  binder from {binder}");
        var bnd = BND4.Read(File.ReadAllBytes(binder));
        var tex = new Dictionary<string, TPF.Texture>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in bnd.Files)
        {
            var bytes = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes;
            if (!TPF.Is(bytes)) continue;
            foreach (var t in TPF.Read(bytes).Textures) tex[t.Name] = t;
        }
        Console.WriteLine($"  binder {Path.GetFileName(binder)}: {tex.Count} textures ({string.Join(" ", tex.Keys.Where(k => k.Contains("GIIV", StringComparison.OrdinalIgnoreCase) && k.EndsWith("_W", StringComparison.OrdinalIgnoreCase)).Select(k => k[(k.IndexOf("GIIV", StringComparison.OrdinalIgnoreCase))..]))})");
        void Report(string label, MSBE.Region.EnvironmentMapEffectBox box, Vector3 local, Vector3 size)
        {
            int n = MapLightAreas.NumberOf(box.Name);
            int point = box.UnkT0A >= 0 ? box.UnkT0A : n;
            TPF.Texture Vol(int num) => tex.FirstOrDefault(k => k.Key.Contains($"GIIV{num:D4}_", StringComparison.OrdinalIgnoreCase) && k.Key.EndsWith("_W", StringComparison.OrdinalIgnoreCase)).Value;
            var w = Vol(n) ?? Vol(point);
            var cube = tex.FirstOrDefault(k => k.Key.Contains($"GILM{point:D4}", StringComparison.OrdinalIgnoreCase)).Value
                    ?? tex.FirstOrDefault(k => k.Key.Contains($"GILM{n:D4}", StringComparison.OrdinalIgnoreCase)).Value;
            var line = $"  {label}: {box.Name} (UnkT34 {box.UnkT34}, point {point})";
            if (w is not null && MapLightDiag.DecodeVolume(w.Bytes) is { } v)
            {
                float fx = (local.X + size.X / 2) / size.X, fy = local.Y / size.Y, fz = (local.Z + size.Z / 2) / size.Z;
                int x = Math.Clamp((int)(fx * v.W), 0, v.W - 1), y = Math.Clamp((int)(fy * v.H), 0, v.H - 1), z = Math.Clamp((int)(fz * v.D), 0, v.D - 1);
                var c = v.At(x, y, z);
                line += $"; W {w.Name} {v.W}x{v.H}x{v.D}, texel {x},{y},{z}: RGBA {c.r} {c.g} {c.b} {c.a}";
                float rr = c.r - 127.5f, gg = c.g - 127.5f, bb = c.b - 127.5f;
                line += $" (colour about 127.5: {F(rr, "0")} {F(gg, "0")} {F(bb, "0")}; R/G {F(gg != 0 ? rr / gg : 0)} B/G {F(gg != 0 ? bb / gg : 0)})";
                _alpha[label] = c.a;
            }
            else line += "; no W texture found";
            if (cube is not null)
            {
                float grey = MapEnvironment.DecodeGrey(cube.Bytes);
                line += $"; cube {cube.Name} grey {F(grey, "0.0000")} (R = G = B)";
            }
            Console.WriteLine(line);
        }
        var ordered = holding.OrderByDescending(h => h.Box.UnkT34).ToList();
        for (int i = 0; i < ordered.Count; i++)
            if (ordered[i].Box.Name != MapBakedLight.BoxName)
                Report(i == 0 ? "winner" : "also holds", ordered[i].Box, ordered[i].Local, ordered[i].Size);
        var wide = msb.Regions.EnvironmentMapEffectBoxes.FirstOrDefault(b => b.Name == MapBakedLight.BoxName);
        if (wide is not null && wide.Shape is MSB.Shape.Box ws)
        {
            var size = new Vector3(ws.Width, ws.Height, ws.Depth);
            Report("map-wide 900", wide, Vector3.Transform(at, MapLightAreas.ToLocal(wide.Position, wide.Rotation)), size);
        }
    }
    static readonly Dictionary<string, byte> _alpha = new();

    // volfix zerohost|floor<N> <out dir> <in envmap tpfbnd.dcx>...
    //   zerohost: the host's catch-all volume GIIV0000, W texture: every texel alpha 0 (colour neutral 128; no size, no light).
    //   floor1:   every other volume's W texture (the port's rooms and map-wide 900): alpha-0 texels get alpha 1, colour
    //             kept, re-encoded with the porter's BC7 encoder (LightVolumeMath.EncodeBc7Volume); checked by decoding.
    static readonly Dictionary<string, byte[]> _fixCache = new();
    static void VolFix(string input, string output, string mode)
    {
        var raw = File.ReadAllBytes(input);
        var (inner, comp) = GameArchives.SplitCompression(raw);
        var bnd = BND4.Read(inner);
        var notes = new List<string>();
        foreach (var f in bnd.Files)
        {
            var (fb, fc) = DCX.Is(f.Bytes) ? GameArchives.SplitCompression(f.Bytes) : (f.Bytes, null);
            if (!TPF.Is(fb)) continue;
            var tpf = TPF.Read(fb);
            bool changed = false;
            foreach (var t in tpf.Textures)
            {
                int at = t.Name.IndexOf("GIIV", StringComparison.OrdinalIgnoreCase);
                if (at >= 0 && mode == "zeroall") {   // every volume, W X Y Z, the host's too: no size, no light
                    var (zo, zd) = MapEnvironment.Layout(t.Bytes); if (zo < 0 || zd is not (98 or 99)) { notes.Add($"{t.Name}: not BC7, kept"); continue; }
                    var zp = new byte[64]; for (int i = 0; i < 16; i++) zp[i * 4] = zp[i * 4 + 1] = zp[i * 4 + 2] = 128;
                    var zb = LightVolumeMath.EncodeBc7Volume(zp, 4, 4, 1); for (int i = zo; i + 16 <= t.Bytes.Length; i += 16) zb.CopyTo(t.Bytes, i);
                    changed = true; notes.Add(t.Name[at..]); continue; }
                if (at < 0 || !t.Name.EndsWith("_W", StringComparison.OrdinalIgnoreCase)) continue;
                bool host = t.Name.Substring(at, 8).Equals("GIIV0000", StringComparison.OrdinalIgnoreCase);
                if (host != (mode == "zerohost")) continue;
                var (offset, dxgi) = MapEnvironment.Layout(t.Bytes);
                if (offset < 0) continue;
                if (mode == "zerohost")
                {
                    var px = new byte[64];
                    for (int i = 0; i < 16; i++) { px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = 128; px[i * 4 + 3] = 0; }
                    var block = LightVolumeMath.EncodeBc7Volume(px, 4, 4, 1);
                    for (int i = offset; i + 16 <= t.Bytes.Length; i += 16) block.CopyTo(t.Bytes, i);
                    changed = true; notes.Add($"{t.Name}: alpha 0");
                    continue;
                }
                byte[] tint = mode.StartsWith("colour") ? mode.Substring(6).Split('-').Select(byte.Parse).ToArray() : null;   // colour170-170-255: W's colour replaced, alpha kept
                int floorAlpha = tint is null ? int.Parse(mode.Substring(5)) : 0;
                var key = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(t.Bytes));
                if (!_fixCache.TryGetValue(key, out var fixedBytes))
                {
                    var v = MapLightDiag.DecodeVolume(t.Bytes);
                    if (v is null) { notes.Add($"{t.Name}: not BC7"); continue; }
                    var vol = v.Value;
                    var rgba = new byte[vol.W * vol.H * vol.D * 4];
                    int zeros = 0;
                    for (int i = 0; i < vol.Px.Length; i++)
                    {
                        var c = vol.Px[i];
                        rgba[i * 4] = c.r; rgba[i * 4 + 1] = c.g; rgba[i * 4 + 2] = c.b; rgba[i * 4 + 3] = c.a;
                        if (tint is not null) { rgba[i * 4] = tint[0]; rgba[i * 4 + 1] = tint[1]; rgba[i * 4 + 2] = tint[2]; zeros++; }
                        else if (c.a == 0) { rgba[i * 4 + 3] = (byte)floorAlpha; zeros++; }
                    }
                    if (zeros == 0) { _fixCache[key] = null; notes.Add($"{t.Name}: no alpha-0 texels"); continue; }
                    var bc7 = LightVolumeMath.EncodeBc7Volume(rgba, vol.W, vol.H, vol.D);
                    fixedBytes = MapBakedLight.VolumeDds(t.Bytes, vol.W, vol.H, vol.D, bc7);
                    var check = MapLightDiag.DecodeVolume(fixedBytes)!.Value;
                    int still = check.Px.Count(c => c.a == 0);
                    if (tint is not null) { double da = 0, dc = 0; for (int i = 0; i < check.Px.Length; i++) { da = Math.Max(da, Math.Abs(check.Px[i].a - vol.Px[i].a)); dc = Math.Max(dc, Math.Max(Math.Abs(check.Px[i].r - tint[0]), Math.Abs(check.Px[i].b - tint[2]))); }
                        _fixCache[key] = fixedBytes; notes.Add($"{t.Name[at..]} {vol.W}x{vol.H}x{vol.D}: recoloured, largest alpha error {da}, largest colour error {dc}"); t.Bytes = fixedBytes; changed = true; continue; }
                    _fixCache[key] = fixedBytes;
                    notes.Add($"{t.Name} {vol.W}x{vol.H}x{vol.D}: {zeros} of {vol.Px.Length} texels alpha 0 -> {floorAlpha}; after encoding {still} still 0");
                }
                else notes.Add($"{t.Name}: same as an earlier one");
                if (fixedBytes is null) continue;
                t.Bytes = fixedBytes; changed = true;
            }
            if (changed) { var w = tpf.Write(); f.Bytes = fc is null ? w : DcxPack.Compress(w, fc); }
        }
        var outBytes = bnd.Write();
        File.WriteAllBytes(output, comp is null ? outBytes : DcxPack.Compress(outBytes, comp));
        Console.WriteLine($"{Path.GetFileName(input)}: " + string.Join("; ", notes));
    }

    // blackcubes <in envmap tpfbnd.dcx> <out>: every reflection cube (GILM, BC6H) in the binder made black; volumes kept.
    static void BlackCubes(string input, string output)
    {
        var raw = File.ReadAllBytes(input);
        var (inner, comp) = GameArchives.SplitCompression(raw);
        var bnd = BND4.Read(inner);
        int n = 0;
        foreach (var f in bnd.Files)
        {
            var (fb, fc) = DCX.Is(f.Bytes) ? GameArchives.SplitCompression(f.Bytes) : (f.Bytes, null);
            if (!TPF.Is(fb)) continue;
            var tpf = TPF.Read(fb);
            bool changed = false;
            foreach (var t in tpf.Textures)
            {
                if (!t.Name.Contains("GILM", StringComparison.OrdinalIgnoreCase)) continue;
                var (offset, dxgi) = MapEnvironment.Layout(t.Bytes);
                if (offset < 0 || dxgi != MapEnvironment.DxgiBc6hUf16) { Console.WriteLine($"  skip {t.Name}: dxgi {dxgi}"); continue; }
                var block = MapEnvironment.Bc6hBlock(0f);
                for (int i = offset; i + 16 <= t.Bytes.Length; i += 16) block.CopyTo(t.Bytes, i);
                changed = true; n++;
            }
            if (changed) { var w = tpf.Write(); f.Bytes = fc is null ? w : DcxPack.Compress(w, fc); }
        }
        var outBytes = bnd.Write();
        File.WriteAllBytes(output, comp is null ? outBytes : DcxPack.Compress(outBytes, comp));
        Console.WriteLine($"{Path.GetFileName(input)}: {n} cubes black");
    }
}
