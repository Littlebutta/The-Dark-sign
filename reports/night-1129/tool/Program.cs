// night1129: read-only dumps (vanilla ER gparam VolumetricFog, CutsceneMapIdParam, HitParts check, built mod collisions).
// Usage: night1129 <a|b|c|d|all> <out dir>
// Uses the built porter (DarkSignPorter.dll: PorterContext, GameArchives, ParamStore) and SoulsFormats (JKAnderson / soulsmods,
// SoulsFormatsNEXT); param field names from Paramdex (soulsmods). Pattern from Work\scratch\fogsurvey and csprobe.
using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using DarkSign.Porter;
using SoulsFormats;

static class P
{
    const string Root = @"D:\The Dark sign";
    const string Mod = @"D:\The Dark sign\TheDarkSign\Mods\ER";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static string Show(object v) => v switch
    {
        null => "null",
        float f => f.ToString("0.####", Inv),
        Vector2 a => FormattableString.Invariant($"({a.X:0.####},{a.Y:0.####})"),
        Vector3 a => FormattableString.Invariant($"({a.X:0.####},{a.Y:0.####},{a.Z:0.####})"),
        Vector4 a => FormattableString.Invariant($"({a.X:0.####},{a.Y:0.####},{a.Z:0.####},{a.W:0.####})"),
        System.Drawing.Color c => $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}",
        byte[] b => Convert.ToHexString(b),
        string s => s,
        IEnumerable e => string.Join(",", e.Cast<object>().Select(Show)),
        _ => Convert.ToString(v, Inv) ?? ""
    };

    static double[] Nums(object v) => v switch
    {
        null => Array.Empty<double>(),
        float f => new double[] { f },
        Vector2 a => new double[] { a.X, a.Y },
        Vector3 a => new double[] { a.X, a.Y, a.Z },
        Vector4 a => new double[] { a.X, a.Y, a.Z, a.W },
        System.Drawing.Color c => new double[] { c.R, c.G, c.B, c.A },
        bool b => new double[] { b ? 1 : 0 },
        IConvertible c when v is not string => new[] { c.ToDouble(Inv) },
        _ => Array.Empty<double>()
    };

    static byte[] Un(byte[] raw) => DCX.Is(raw) ? DCX.Decompress(raw) : raw;
    static string Hex(uint[] g) => g is null ? "null" : string.Join(" ", g.Select(x => x.ToString("X8")));

    static int Main(string[] a)
    {
        var ctx = new PorterContext(Root);
        var outDir = a[1];
        Directory.CreateDirectory(outDir);
        if (a[0] == "sky") { Sky.Run(ctx, outDir); return 0; }
        using var er = ctx.OpenArchives(PorterGame.EldenRing);
        var what = a[0];
        foreach (var (key, run) in new (string, Action)[] { ("a", () => A(er, outDir)), ("b", () => B(ctx, outDir)), ("c", () => C(ctx, er, outDir)), ("d", () => D(outDir)) })
            if (what == "all" || what == key)
            {
                try { run(); }
                catch (Exception ex) { Console.WriteLine($"DUMP {key} FAILED: {ex}"); File.WriteAllText(Path.Combine(outDir, $"FAILED-{key}.txt"), ex.ToString()); }
            }
        return 0;
    }

    // ---------------------------------------------------------------- A
    static List<int> Ids(GPARAM.Group g) => g.Params.SelectMany(p => p.ValueIDs ?? Enumerable.Range(0, p.Values.Count).ToList()).Distinct().OrderBy(i => i).ToList();

    static void A(GameArchives er, string outDir)
    {
        var rx = new Regex(@"^/param/drawparam/([^/]+)\.gparam\.dcx$", RegexOptions.IgnoreCase);
        var files = er.Entries.Where(e => e.Path != null && rx.IsMatch(e.Path.Replace('\\', '/'))).OrderBy(e => e.Path, StringComparer.OrdinalIgnoreCase).ToList();
        string[] wanted = { "VolumetricFog Global FixedDensity", "Global HeightFogDensity Scale", "Global HeightFogDistribution", "Global AbsorptionScale", "SkyLight SkyColor", "DirLight DirectColor", "DirLight OppositeColor", "FarDepth", "FogEndDepth", "EnableAnalyticalFog", "Global LocalLightScale" };
        var tsv = new StringBuilder("file\tid\tparams (name=value, in order)\n");
        var lineOf = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var samples = wanted.ToDictionary(w => w, _ => new List<(string File, int Id, object V)>());
        var matchedNames = wanted.ToDictionary(w => w, _ => new SortedSet<string>());
        var paramNameSets = new SortedDictionary<string, int>();
        var noGroup = new List<string>(); var emptyGroup = new List<string>(); var failed = new List<string>();
        int rows = 0;
        foreach (var f in files)
        {
            var name = rx.Match(f.Path.Replace('\\', '/')).Groups[1].Value.ToLowerInvariant();
            GPARAM g;
            try { g = GPARAM.Read(Un(er.ReadRaw(f))); }
            catch (Exception ex) { failed.Add($"{name}: {ex.Message}"); continue; }
            var grp = g.Groups.FirstOrDefault(x => string.Equals(x.Name1, "VolumetricFog", StringComparison.OrdinalIgnoreCase) || string.Equals(x.Name2?.Trim(), "VolumetricFog", StringComparison.OrdinalIgnoreCase))
                   ?? g.Groups.FirstOrDefault(x => (x.Name1 ?? "").Contains("VolumetricFog", StringComparison.OrdinalIgnoreCase) || (x.Name2 ?? "").Contains("VolumetricFog", StringComparison.OrdinalIgnoreCase));
            if (grp is null) { noGroup.Add(name); continue; }
            if (grp.Params.Count == 0 || Ids(grp).Count == 0) emptyGroup.Add(name);
            var sig = string.Join(" | ", grp.Params.Select(p => $"{p.Name1}/{p.Name2?.Trim()}"));
            paramNameSets[sig] = paramNameSets.GetValueOrDefault(sig) + 1;
            foreach (var id in Ids(grp))
            {
                var sb = new StringBuilder($"{name}\t{id}");
                foreach (var p in grp.Params)
                {
                    var ids = p.ValueIDs ?? Enumerable.Range(0, p.Values.Count).ToList();
                    var idx = Enumerable.Range(0, p.Values.Count).Where(i => ids[i] == id).ToList();
                    var pn = string.IsNullOrWhiteSpace(p.Name2) ? p.Name1 : p.Name2.Trim();
                    sb.Append($"\t{pn}={(idx.Count == 0 ? "-" : string.Join("|", idx.Select(i => Show(p.Values[i]))))}");
                    if (idx.Count == 0) continue;
                    foreach (var w in wanted)
                    {
                        bool hit = Eq(p.Name1, w) || Eq(p.Name2, w);
                        if (!hit) continue;
                        samples[w].Add((name, id, p.Values[idx[0]]));
                        matchedNames[w].Add($"{p.Name1}/{p.Name2?.Trim()}");
                    }
                }
                tsv.Append(sb).Append('\n');
                if (!lineOf.TryGetValue(name, out var l)) lineOf[name] = l = new();
                l.Add(sb.ToString());
                rows++;
            }
        }
        File.WriteAllText(Path.Combine(outDir, "er-volfog.tsv"), tsv.ToString());

        var sum = new StringBuilder();
        sum.AppendLine($"{files.Count} vanilla /param/drawparam/*.gparam.dcx files; {rows} VolumetricFog rows (file x value ID); {noGroup.Count} files without a VolumetricFog group; {failed.Count} failed to read");
        if (failed.Count > 0) sum.AppendLine("FAILED: " + string.Join("; ", failed));
        if (noGroup.Count > 0) sum.AppendLine("no VolumetricFog group: " + string.Join(" ", noGroup));
        sum.AppendLine($"{emptyGroup.Count} files have a VolumetricFog group with no params and no rows: {string.Join(" ", emptyGroup)}");
        sum.AppendLine("Colours are Vector4: X,Y,Z = red, green, blue (0..1); W = the strength multiplier.");
        sum.AppendLine();
        sum.AppendLine("== param lists of the VolumetricFog group (Name1/Name2), with the number of files that have exactly that list");
        foreach (var (sig, c) in paramNameSets) sum.AppendLine($"  x{c}: {sig}");
        sum.AppendLine();
        sum.AppendLine("== min / median / max over all rows (every file, every value ID). Vectors and colours: per component, then the largest of the first three components (\"strength\")");
        foreach (var w in wanted)
        {
            var s = samples[w];
            if (s.Count == 0) { sum.AppendLine($"{w}: NOT FOUND in any file"); continue; }
            var comps = s.Select(x => Nums(x.V)).Where(n => n.Length > 0).ToList();
            int dim = comps.Count == 0 ? 0 : comps.Max(n => n.Length);
            sum.AppendLine($"{w}  [matched {string.Join(", ", matchedNames[w])}; type {s[0].V?.GetType().Name}; {s.Count} rows]");
            for (int d = 0; d < dim; d++)
                sum.AppendLine($"    {(dim == 1 ? "value" : "component " + "XYZW"[d])}: {Stat(comps.Where(n => n.Length > d).Select(n => n[d]))}");
            if (dim >= 3) sum.AppendLine($"    max of first three: {Stat(comps.Where(n => n.Length >= 3).Select(n => Math.Max(n[0], Math.Max(n[1], n[2]))))}");
            var common = s.GroupBy(x => Show(x.V)).OrderByDescending(x => x.Count()).Take(6).Select(x => $"{x.Key} x{x.Count()}");
            sum.AppendLine($"    most common: {string.Join("; ", common)}");
        }
        sum.AppendLine();
        sum.AppendLine("== full lines of the indoor / cave / underground files");
        var picks = new[] { "m12_01_0000", "m12_02_0000", "m12_03_0000", "m13_00_0000", "m14_00_0000", "m16_00_0000", "m30_00_0000", "m30_10_0000", "m31_00_0000", "m31_05_0000", "m32_00_0000", "m35_00_0000", "m18_00_0000", "m11_10_0000" }
            .Concat(lineOf.Keys.Where(k => Regex.IsMatch(k, @"^m10_00_\d\d00$")).OrderBy(k => k)).Distinct().ToList();
        foreach (var pck in picks)
        {
            if (!lineOf.TryGetValue(pck, out var l)) { sum.AppendLine($"{pck}: {(noGroup.Contains(pck) ? "file exists, no VolumetricFog group" : emptyGroup.Contains(pck) ? "file exists, its VolumetricFog group is EMPTY (no params, no rows)" : "NO SUCH FILE in vanilla")}"); continue; }
            foreach (var line in l) sum.AppendLine(line);
        }
        sum.AppendLine();
        sum.AppendLine("== the wanted params only, for the same files (one line per file and value ID)");
        foreach (var pck in picks)
            foreach (var grp in wanted.SelectMany(w => samples[w].Where(x => x.File == pck).Select(x => (x.Id, W: w, x.V))).GroupBy(x => x.Id).OrderBy(x => x.Key))
                sum.AppendLine($"{pck} id {grp.Key}: {string.Join("; ", grp.Select(x => $"{x.W}={Show(x.V)}"))}");
        File.WriteAllText(Path.Combine(outDir, "er-volfog-summary.txt"), sum.ToString());
        Console.WriteLine($"A: {files.Count} files, {rows} rows, {noGroup.Count} without group, {failed.Count} failed");
    }

    static bool Eq(string have, string want)
    {
        if (string.IsNullOrWhiteSpace(have)) return false;
        string N(string s) => Regex.Replace(s, @"[\s_]+", "").ToLowerInvariant();
        var h = N(have); var w = N(want);
        return h == w || h == "volumetricfog" + w || "volumetricfog" + h == w;
    }

    static string Stat(IEnumerable<double> values)
    {
        var v = values.OrderBy(x => x).ToList();
        if (v.Count == 0) return "-";
        double med = v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
        return string.Create(Inv, $"min {v[0]:0.####}  median {med:0.####}  max {v[^1]:0.####}  (n={v.Count})");
    }

    // ---------------------------------------------------------------- B
    static void B(PorterContext ctx, string outDir)
    {
        var store = ctx.LoadParams(PorterGame.EldenRing);
        var param = store.Get("CutsceneMapIdParam");
        var sb = new StringBuilder("ID\tName");
        foreach (var f in param.AppliedParamdef.Fields) sb.Append('\t').Append(f.InternalName);
        sb.Append('\n');
        foreach (var row in param.Rows)
        {
            sb.Append($"{row.ID}\t{row.Name}");
            foreach (var c in row.Cells) sb.Append('\t').Append(Show(c.Value));
            sb.Append('\n');
        }
        File.WriteAllText(Path.Combine(outDir, "cutscene-mapid.tsv"), sb.ToString());
        Console.WriteLine($"B: {param.Rows.Count} CutsceneMapIdParam rows");
    }

    // ---------------------------------------------------------------- C
    static string Pm(MQB.Parameter p) => $"{p.Name}:{p.Type}={(p.Value is IEnumerable e && p.Value is not string ? string.Join(",", e.Cast<object>().Select(Show)) : Show(p.Value))}";
    static long? IntOf(MQB.Parameter p) { try { return p.Value is string or null or IEnumerable ? null : Convert.ToInt64(p.Value, Inv); } catch { return null; } }

    sealed record Hit(string Cutscene, string Cut, string Where, long Area, long Block, long MapNo, long Alt, long Parts, string All);

    static List<Hit> HitsOf(GameArchives er, string cs, StringBuilder detail)
    {
        var hits = new List<Hit>();
        var path = $"/cutscene/{cs}.cutscenebnd.dcx";
        if (!er.Contains(path)) { detail?.AppendLine($"== {cs}: NOT IN THE ARCHIVES"); return hits; }
        var bnd = BND4.Read(Un(er.ReadRaw(path)));
        var mqbFile = bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".mqb", StringComparison.OrdinalIgnoreCase));
        if (mqbFile is null) { detail?.AppendLine($"== {cs}: no .mqb in the binder"); return hits; }
        var mqb = MQB.Read(mqbFile.Bytes);
        detail?.AppendLine($"== {cs}: MQB \"{mqb.Name}\" {mqb.Cuts.Count} cuts, {mqb.Resources.Count} resources");
        void Take(string cut, string where, IEnumerable<MQB.Parameter> ps)
        {
            var list = ps.ToList();
            if (!list.Any(p => (p.Name ?? "").Contains("HitParts", StringComparison.OrdinalIgnoreCase))) return;
            long G(string n) => list.Where(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)).Select(IntOf).FirstOrDefault() ?? long.MinValue;
            var h = new Hit(cs, cut, where, G("areaNo"), G("blockNo"), G("mapNo"), G("altNo"), G("HitParts"), string.Join("; ", list.Select(Pm)));
            hits.Add(h);
            detail?.AppendLine($"  cut {cut}: {where}: {h.All}");
        }
        for (int i = 0; i < mqb.Resources.Count; i++)
        {
            var r = mqb.Resources[i];
            if ((r.Name ?? "").Contains("HitParts", StringComparison.OrdinalIgnoreCase) || r.Parameters.Any(p => (p.Name ?? "").Contains("HitParts", StringComparison.OrdinalIgnoreCase)))
            {
                detail?.AppendLine($"  resource {i} \"{r.Name}\" kind {r.Unk48} parent {r.ParentIndex}: {string.Join("; ", r.Parameters.Select(Pm))}");
                Take("(resource)", $"resource {i} \"{r.Name}\" kind {r.Unk48}", r.Parameters);
            }
        }
        foreach (var cut in mqb.Cuts)
        {
            int before = hits.Count;
            for (int t = 0; t < cut.Timelines.Count; t++)
            {
                var tl = cut.Timelines[t];
                Take(cut.Name, $"timeline {t} (unk10 {tl.Unk10}) parameters", tl.Parameters);
                foreach (var ev in tl.Events)
                {
                    var r = ev.ResourceIndex >= 0 && ev.ResourceIndex < mqb.Resources.Count ? mqb.Resources[ev.ResourceIndex] : null;
                    Take(cut.Name, $"timeline {t} event {ev.ID} (resource {ev.ResourceIndex} \"{r?.Name}\" kind {r?.Unk48}, start {ev.StartFrame} dur {ev.Duration})", ev.Parameters);
                }
            }
            if (hits.Count == before) detail?.AppendLine($"  cut {cut.Name}: no HitParts parameter");
        }
        return hits;
    }

    static void C(PorterContext ctx, GameArchives er, string outDir)
    {
        var sb = new StringBuilder();
        // CutsceneMapIdParam: row ID = the cutscene (s10_00_0010 -> 10000010); PlayMapId = the map it plays in (10000000 -> m10_00_00_00).
        var rowsById = new Dictionary<int, (int Play, int RefCam, int H0, int H1)>();
        foreach (var row in ctx.LoadParams(PorterGame.EldenRing).Get("CutsceneMapIdParam").Rows)
        {
            int V(string n) => Convert.ToInt32(row.Cells.First(c => c.Def.InternalName == n).Value, Inv);
            rowsById[row.ID] = (V("PlayMapId"), V("RefCamPosHitPartsID"), V("HitParts_0"), V("HitParts_1"));
        }
        (int Play, int RefCam, int H0, int H1)? RowOf(string cs) => rowsById.TryGetValue(int.Parse(cs.Substring(1, 2) + cs.Substring(4, 2) + cs.Substring(7, 4)), out var r) ? r : null;
        string MapOf(Hit h)
        {
            if (h.Area >= 0) return $"m{h.Area:D2}_{h.Block:D2}_{h.MapNo:D2}_{h.Alt:D2}";
            var r = RowOf(h.Cutscene);
            int id = r is { Play: > 0 } ? r.Value.Play : int.Parse(h.Cutscene.Substring(1, 2) + h.Cutscene.Substring(4, 2) + "0000");
            return $"m{id / 1000000:D2}_{id / 10000 % 100:D2}_{id / 100 % 100:D2}_{id % 100:D2}";
        }
        string RowText(string cs) => RowOf(cs) is { } r ? $"CutsceneMapIdParam row: PlayMapId {r.Play}, RefCamPosHitPartsID {r.RefCam}, HitParts_0 {r.H0}, HitParts_1 {r.H1}" : "CutsceneMapIdParam: NO ROW";
        sb.AppendLine("The timeline's areaNo/blockNo/mapNo/altNo are -1 in almost every cutscene (= the cutscene's own map); the map is then taken from the cutscene's CutsceneMapIdParam row (PlayMapId).");
        var rx = new Regex(@"^/cutscene/(s\d\d_\d\d_\d{4})\.cutscenebnd\.dcx$", RegexOptions.IgnoreCase);
        var all = er.Entries.Where(e => e.Path != null && rx.IsMatch(e.Path.Replace('\\', '/'))).Select(e => rx.Match(e.Path.Replace('\\', '/')).Groups[1].Value.ToLowerInvariant()).Distinct().OrderBy(x => x).ToList();
        sb.AppendLine($"{all.Count} vanilla cutscenes in /cutscene/");

        // Every cutscene: quick survey of the HitParts values (no detail text).
        var survey = new List<Hit>(); var surveyFail = new List<string>();
        foreach (var cs in all)
        {
            try { survey.AddRange(HitsOf(er, cs, null)); }
            catch (Exception ex) { surveyFail.Add($"{cs}: {ex.Message}"); }
        }
        var withHits = survey.Where(h => h.Parts != long.MinValue).ToList();
        // three more of other maps: first cutscene with a real HitParts value in each of three other areas
        var chosen = new List<string> { "s10_00_0010", "s10_00_0030", "s14_00_0000" };
        foreach (var g in withHits.Where(h => h.Parts > 0).GroupBy(h => h.Cutscene.Substring(0, 3)).Where(g => g.Key != "s10" && g.Key != "s14").OrderBy(g => g.Key))
        {
            if (chosen.Count >= 6) break;
            chosen.Add(g.First().Cutscene);
        }
        sb.AppendLine($"detailed below: {string.Join(", ", chosen)}");
        sb.AppendLine();

        var msbs = new Dictionary<string, MSBE>();
        MSBE Msb(string map)
        {
            if (msbs.TryGetValue(map, out var m)) return m;
            var p = $"/map/mapstudio/{map}.msb.dcx";
            try { m = er.Contains(p) ? MSBE.Read(Un(er.ReadRaw(p))) : null; } catch (Exception ex) { Console.WriteLine($"msb {map}: {ex.Message}"); m = null; }
            return msbs[map] = m;
        }
        string Coll(MSBE.Part.Collision c) =>
            $"name {c.Name} model {c.ModelName} InstanceID {c.InstanceID} EntityID {c.EntityID} pos {Show(c.Position)} | Unk1.DisplayGroups {Hex(c.Unk1?.DisplayGroups)} | Unk1.CollisionMask {Hex(c.Unk1?.CollisionMask)} | Unk2.Condition {c.Unk2?.Condition} Unk2.DispGroups {Hex(c.Unk2?.DispGroups)}";
        (string Verdict, List<MSBE.Part.Collision> ByName, List<MSBE.Part.Collision> ByInst, List<MSBE.Part.Collision> ByEntity) Check(Hit h)
        {
            var map = MapOf(h);
            var msb = Msb(map);
            if (msb is null) return ($"MSB {map} not found", new(), new(), new());
            var want = $"h{h.Parts:D6}";
            var byName = msb.Parts.Collisions.Where(c => c.Name.StartsWith(want, StringComparison.OrdinalIgnoreCase)).ToList();
            var byInst = msb.Parts.Collisions.Where(c => c.InstanceID == h.Parts).ToList();
            var byEnt = msb.Parts.Collisions.Where(c => c.EntityID == h.Parts && h.Parts > 0).ToList();
            return ($"{map}: name {want}* -> {byName.Count}; InstanceID=={h.Parts} -> {byInst.Count}; EntityID=={h.Parts} -> {byEnt.Count}", byName, byInst, byEnt);
        }

        foreach (var cs in chosen)
        {
            var detail = new StringBuilder();
            List<Hit> hits;
            try { hits = HitsOf(er, cs, detail); } catch (Exception ex) { sb.AppendLine($"== {cs}: FAILED {ex.Message}"); continue; }
            sb.Append(detail);
            sb.AppendLine($"  {RowText(cs)}");
            if (RowOf(cs) is { RefCam: > 0 } rr && hits.Count > 0)
            {
                var refHit = hits[0] with { Parts = rr.RefCam };
                var (rv, rn, _, _) = Check(refHit);
                sb.AppendLine($"  CHECK RefCamPosHitPartsID {rr.RefCam} -> {rv}");
                foreach (var c in rn) sb.AppendLine($"    by name: {Coll(c)}");
            }
            foreach (var g in hits.Where(h => h.Parts != long.MinValue).GroupBy(h => (h.Area, h.Block, h.MapNo, h.Alt, h.Parts)))
            {
                var h = g.First();
                var (verdict, byName, byInst, byEnt) = Check(h);
                sb.AppendLine($"  CHECK HitParts {h.Parts} (area {h.Area} block {h.Block} map {h.MapNo} alt {h.Alt}; in {g.Count()} places: cuts {string.Join(",", g.Select(x => x.Cut).Distinct())}) -> {verdict}");
                foreach (var c in byName) sb.AppendLine($"    by name: {Coll(c)}");
                foreach (var c in byInst.Except(byName)) sb.AppendLine($"    by InstanceID: {Coll(c)}");
                foreach (var c in byEnt.Except(byName)) sb.AppendLine($"    by EntityID: {Coll(c)}");
                var m = Msb(MapOf(h));
                if (m != null && byName.Count == 0)
                    sb.AppendLine($"    the map's {m.Parts.Collisions.Count} collisions: {string.Join(" ", m.Parts.Collisions.Select(c => c.Name).OrderBy(x => x).Take(60))}");
            }
            sb.AppendLine();
        }

        // Survey over every vanilla cutscene.
        sb.AppendLine("== survey: every vanilla cutscene with a HitParts parameter");
        sb.AppendLine($"{survey.Select(h => h.Cutscene).Distinct().Count()} of {all.Count} cutscenes have one; {withHits.Count} places; {surveyFail.Count} cutscenes failed to read");
        foreach (var f in surveyFail) sb.AppendLine($"  FAILED {f}");
        sb.AppendLine("where the parameter sits: " + string.Join("; ", survey.GroupBy(h => Regex.Replace(h.Where, @"\d+", "#")).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} x{g.Count()}")));
        int nameOk = 0, instOk = 0, entOk = 0, none = 0, noMsb = 0, zero = 0;
        var lines = new List<string>();
        foreach (var g in withHits.GroupBy(h => (h.Cutscene, h.Area, h.Block, h.MapNo, h.Alt, h.Parts)).OrderBy(g => g.Key.Cutscene))
        {
            var h = g.First();
            if (h.Parts <= 0) { zero++; lines.Add($"  {h.Cutscene}: m{h.Area:D2}_{h.Block:D2}_{h.MapNo:D2}_{h.Alt:D2} HitParts {h.Parts} (x{g.Count()}): none named"); continue; }
            var (verdict, byName, byInst, byEnt) = Check(h);
            if (verdict.StartsWith("MSB")) noMsb++;
            else { if (byName.Count > 0) nameOk++; if (byInst.Count > 0) instOk++; if (byEnt.Count > 0) entOk++; if (byName.Count + byInst.Count + byEnt.Count == 0) none++; }
            lines.Add($"  {h.Cutscene}: HitParts {h.Parts} (x{g.Count()}; row HitParts_0 {RowOf(h.Cutscene)?.H0}, HitParts_1 {RowOf(h.Cutscene)?.H1}) -> {verdict}{(byName.Count > 0 ? $" [{byName[0].Name} InstanceID {byName[0].InstanceID} EntityID {byName[0].EntityID}]" : "")}");
        }
        sb.AppendLine($"distinct (cutscene, map, HitParts) with a value > 0: matched by name h%06d: {nameOk}; by InstanceID: {instOk}; by EntityID: {entOk}; matched by nothing: {none}; MSB not found: {noMsb}; value <= 0: {zero}");
        foreach (var l in lines) sb.AppendLine(l);
        File.WriteAllText(Path.Combine(outDir, "hitparts-check.txt"), sb.ToString());
        Console.WriteLine($"C: {all.Count} cutscenes, {withHits.Count} HitParts places; name {nameOk} inst {instOk} ent {entOk} none {none} nomsb {noMsb} zero {zero}");
    }

    // ---------------------------------------------------------------- D
    static void D(string outDir)
    {
        var maps = new Dictionary<string, string>();   // DS3 map -> slot
        foreach (var l in File.ReadAllLines(Path.Combine(Mod, "darksign_maps.tsv")).Where(l => !l.StartsWith("#")))
        {
            var c = l.Split('\t');
            if (c.Length >= 2) maps[c[0]] = c[1];
        }
        var extract = new StringBuilder();
        MSBE Read(string slot) => MSBE.Read(Un(File.ReadAllBytes(Path.Combine(Mod, "map", "mapstudio", slot + ".msb.dcx"))));
        var ga = maps["m34_01_00_00"];
        var msb = Read(ga);
        var sb = new StringBuilder("name\tmodel\tposX\tposY\tposZ\trotX\trotY\trotZ\tInstanceID\tEntityID\tUnk1.DisplayGroups (hex words)\tUnk1.CollisionMask (hex words)\tUnk2.Condition\tUnk2.DispGroups (hex words)\n");
        foreach (var c in msb.Parts.Collisions)
            sb.Append(string.Create(Inv, $"{c.Name}\t{c.ModelName}\t{c.Position.X:0.###}\t{c.Position.Y:0.###}\t{c.Position.Z:0.###}\t{c.Rotation.X:0.###}\t{c.Rotation.Y:0.###}\t{c.Rotation.Z:0.###}\t{c.InstanceID}\t{c.EntityID}\t{Hex(c.Unk1?.DisplayGroups)}\t{Hex(c.Unk1?.CollisionMask)}\t{c.Unk2?.Condition}\t{Hex(c.Unk2?.DispGroups)}\n"));
        File.WriteAllText(Path.Combine(outDir, "mod-m34_01-collisions.tsv"), sb.ToString());

        var chk = new StringBuilder();
        chk.AppendLine($"Built mod ({Mod}), read-only. Slots from darksign_maps.tsv.");
        foreach (var (ds3, part, label) in new[] { ("m34_01_00_00", "h995000", "Grand Archives"), ("m30_00_00_00", "h995020", "High Wall of Lothric"), ("m33_00_00_00", "h010500", "Road of Sacrifices / Farron Keep"), ("m45_00_00_00", "h008100", "Painted World of Ariandel") })
        {
            var slot = maps[ds3];
            MSBE m;
            try { m = slot == ga ? msb : Read(slot); } catch (Exception ex) { chk.AppendLine($"{label} ({ds3} -> {slot}): MSB FAILED TO READ: {ex.Message}"); continue; }
            var found = m.Parts.Collisions.Where(c => c.Name.StartsWith(part, StringComparison.OrdinalIgnoreCase)).ToList();
            var other = m.Parts.GetEntries().Where(p => p.Name.Contains(part.Substring(1), StringComparison.OrdinalIgnoreCase) && p is not MSBE.Part.Collision).Select(p => $"{p.GetType().Name} {p.Name}").ToList();
            chk.AppendLine($"{label} ({ds3} -> {slot}): {part} is {(found.Count > 0 ? "THERE" : "NOT THERE")} ({m.Parts.Collisions.Count} collisions in the slot)" +
                string.Concat(found.Select(c => string.Create(Inv, $" | {c.Name} model {c.ModelName} pos ({c.Position.X:0.###},{c.Position.Y:0.###},{c.Position.Z:0.###}) rot ({c.Rotation.X:0.###},{c.Rotation.Y:0.###},{c.Rotation.Z:0.###}) InstanceID {c.InstanceID} EntityID {c.EntityID} Unk1.DisplayGroups {Hex(c.Unk1?.DisplayGroups)} Unk2.Condition {c.Unk2?.Condition} Unk2.DispGroups {Hex(c.Unk2?.DispGroups)}"))) +
                (other.Count > 0 ? $" | other parts with those digits: {string.Join(", ", other.Take(10))}" : ""));
            if (found.Count == 0)
                chk.AppendLine($"    collision names with 99xxxx or the same first 3 digits: {string.Join(" ", m.Parts.Collisions.Where(c => c.Name.StartsWith("h99") || c.Name.StartsWith(part.Substring(0, 4))).Select(c => c.Name).Take(40))}");
        }
        File.WriteAllText(Path.Combine(outDir, "mod-hitparts-collisions.txt"), chk.ToString());
        Console.Write(chk.ToString());

        var log = new DirectoryInfo(@"D:\The Dark sign\TheDarkSign\Work\logs").GetFiles("port-maps-*.txt").OrderBy(f => f.LastWriteTimeUtc).Last();
        extract.AppendLine($"# from {log.Name} ({log.LastWriteTime:yyyy-MM-dd HH:mm}); lines containing: \"boss arenas:\", \"s34_01_0010\", \"s33_00_0010\", \"cut offsets moved\", and lines starting with \"cutscenes\"");
        int n = 0;
        foreach (var line in File.ReadLines(log.FullName))
        {
            n++;
            if (line.Contains("boss arenas:") || line.Contains("s34_01_0010") || line.Contains("s33_00_0010") || line.Contains("cut offsets moved") || line.TrimStart().StartsWith("cutscenes", StringComparison.OrdinalIgnoreCase))
                extract.AppendLine($"{n}: {line}");
        }
        File.WriteAllText(Path.Combine(outDir, "portlog-extract.txt"), extract.ToString());
        Console.WriteLine($"D: {msb.Parts.Collisions.Count} collisions in {ga}; log {log.Name}");
    }
}
