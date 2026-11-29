// HazeTable <ds3-rows.tsv> <darksign_maps.tsv> <mod drawparam dir> <out.tsv>: the far-haze rule (MapAtmosphere.FarHaze on
// branch claude/project-thread-2zbwup) worked out for every ported DS3 map from the fog survey's DS3 rows and the built
// mod gparams. Game test round 4, 2026-11-29. Read-only. SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT).
using System.Globalization; using System.Text; using System.Text.RegularExpressions; using SoulsFormats;
var inv = CultureInfo.InvariantCulture;
static float? Fog(string file, string name) {
    var g = GPARAM.Read(file); var grp = g.Groups.FirstOrDefault(x => (x.Name1 + "/" + x.Name2).Contains("VolumetricFog")); if (grp == null) return null;
    var p = grp.Params.FirstOrDefault(x => x.Name2 == name || x.Name1 == name); if (p == null || p.Values.Count == 0) return null;
    return p.Values[0] is float f ? f : null; }
var rows = new Dictionary<string, List<(int id, float s, float dist, float off, int parts)>>();
foreach (var l in File.ReadLines(args[0]).Skip(1)) {
    var c = l.Split('\t'); if (c.Length < 6 || c[1] != "Fog") continue;
    float V(string n) { var m = Regex.Match(c[5], Regex.Escape(n) + @" = ([-\d.eE]+)"); return m.Success ? float.Parse(m.Groups[1].Value, inv) : 0; }
    var col = Regex.Match(c[5], @"Fog-Color = \(([^)]*)\)"); if (!col.Success) continue; /* rows parts name that the gparam lacks */ float s = float.Parse(col.Groups[1].Value.Split(',')[3], inv);
    if (!rows.TryGetValue(c[0], out var list)) rows[c[0]] = list = new();
    list.Add((int.Parse(c[2]), s, V("Fog-Dist"), V("Fog-DistOffset"), int.TryParse(c[3], out int n) ? n : 0)); }
var sb = new StringBuilder("ds3 map\tslot\tname\tfog 0 S / far\tother rows id:S@far(parts)\tfar row\tS\trow far m\tk\treach\traw end\tnew end\thalf step\tfiles to change\tother files in slot (end depth)\n");
foreach (var l in File.ReadLines(args[1]).Where(x => !x.StartsWith("#"))) {
    var c = l.Split('\t'); string ds3 = c[0], slot = c[1].Substring(0, 6), name = c[2];
    var list = rows.TryGetValue(ds3, out var r) ? r : new();
    string main = Path.Combine(args[2], slot + "_0000.gparam.dcx"); float k = Fog(main, "HeightFogDensity Scale") ?? 0, reach = Fog(main, "FogEndDepth") ?? 0;
    (int id, float s, float far)? best = null;
    foreach (var x in list.Where(x => x.id != 0)) { float far = x.dist + Math.Max(0, x.off); if (far < 800 || x.s <= 0 || (best is { } b && b.far >= far)) continue; best = (x.id, x.s, far); }
    var r0 = list.FirstOrDefault(x => x.id == 0);
    string others = string.Join(" ", list.Where(x => x.id != 0).Select(x => string.Format(inv, "{0}:{1:0.##}@{2:0}({3})", x.id, x.s, x.dist + Math.Max(0, x.off), x.parts)));
    string far0 = string.Format(inv, "{0:0.###} / {1:0}", r0.s, r0.dist + Math.Max(0, r0.off));
    var slotFiles = Directory.GetFiles(args[2], "*.gparam.dcx").Where(f => Regex.IsMatch(Path.GetFileName(f), "^[ms]" + slot.Substring(1) + "_")).OrderBy(f => f).ToList();
    var same = new List<string>(); var other = new List<string>();
    foreach (var f in slotFiles) { float? e = Fog(f, "FogEndDepth"); string n = Path.GetFileName(f).Replace(".gparam.dcx", ""); if (e == reach) same.Add(n); else other.Add(string.Format(inv, "{0}={1:0.#}", n, e)); }
    if (best is not { } row) { sb.AppendLine(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\tno far row\t\t\t{5:0.######}\t{6:0.#}\t\t\t\t\t{7}", ds3, slot, name, far0, others, k, reach, string.Join(" ", same.Concat(other)))); continue; }
    float raw = -MathF.Log(1 - Math.Clamp(row.s, 0.02f, 0.9f)) / k, end = Math.Clamp(raw, reach, Math.Max(reach, 500));
    sb.AppendLine(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6:0.###}\t{7:0}\t{8:0.######}\t{9:0.#}\t{10:0.#}\t{11}\t{12}\t{13}\t{14}", ds3, slot, name, far0, others, row.id, row.s, row.far, k, reach, raw,
        end > reach ? end.ToString("0.#", inv) : "unchanged (" + (raw <= reach ? "below reach" : "reach past 500") + ")", end > reach ? (reach + (end - reach) / 2).ToString("0.#", inv) : "", end > reach ? string.Join(" ", same) : "", string.Join(" ", other))); }
File.WriteAllText(args[3], sb.ToString()); Console.Write(sb.ToString());
