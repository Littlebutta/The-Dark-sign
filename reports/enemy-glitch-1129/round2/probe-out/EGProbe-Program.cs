// EGProbe: one-off diagnostic for the 2026-11-29 map-placed enemy glitch (not shipped).
//   msb <ds3|er> <msb> <modelRegex>                       every field of matching Enemy parts
//   ev  <ds3|er> <msb> <emevd> <common_func> <modelRegex> [extra ids...]
//        every instruction naming a matching enemy's entity ID or group ID, directly or through an
//        InitializeEvent/InitializeCommonEvent argument (called body resolved with the arguments substituted, 3 levels)
//   tae <chr dir> <cXXXX> <animId...>                      section-0 TAE entry, import/own file, hkx clip files, behbnd strings
// Credits: SoulsFormats (JKAnderson, soulsmods SoulsFormatsNEXT) reads MSB/EMEVD/BND/TAE; instruction names and argument
// layouts come from DarkScript3's EMEDF json (AinTunez / thefifthmatt, soulsmods) in Work\cache\darkscript3.
using System.Collections; using System.Reflection; using System.Text; using System.Text.Json; using System.Text.RegularExpressions; using SoulsFormats;

static string Show(object v, int depth = 0) => v switch {
    null => "null", uint[] u => string.Join(" ", u), int[] ia => string.Join(" ", ia), byte[] b => Convert.ToHexString(b), string s => s,
    IEnumerable e => "[" + string.Join(",", e.Cast<object>().Select(x => Show(x, depth + 1))) + "]",
    _ when v.GetType().IsPrimitive || v.GetType().IsEnum || v is System.Numerics.Vector3 => v.ToString(),
    _ when depth < 3 => "{" + string.Join("; ", v.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0).Select(p => { try { return p.Name + "=" + Show(p.GetValue(v), depth + 1); } catch { return p.Name + "=?"; } })) + "}",
    _ => v.ToString() };

// Enemy parts of a map: (name, model, entityId, groups, object)
static List<(string name, string model, long id, List<long> groups, object part)> Enemies(string game, string path, Regex rx)
{
    var res = new List<(string, string, long, List<long>, object)>();
    IEnumerable<object> parts = game == "ds3" ? MSB3.Read(path).Parts.Enemies.Cast<object>() : MSBE.Read(path).Parts.Enemies.Cast<object>();
    foreach (var p in parts)
    {
        var t = p.GetType(); string name = (string)t.GetProperty("Name").GetValue(p); string model = (string)t.GetProperty("ModelName")?.GetValue(p) ?? "";
        if (!rx.IsMatch(model) && !rx.IsMatch(name)) continue;
        long id = Convert.ToInt64(t.GetProperty("EntityID").GetValue(p)); var groups = new List<long>();
        foreach (var pr in t.GetProperties().Where(q => q.Name.Contains("EntityGroup")))
        { var v = pr.GetValue(p); if (v is int[] a) groups.AddRange(a.Where(x => x > 0).Select(x => (long)x)); else if (v is uint[] b) groups.AddRange(b.Where(x => x > 0).Select(x => (long)x)); }
        res.Add((name, model, id, groups, p));
    }
    return res;
}

var mode = args[0];
if (mode == "msb")
{
    foreach (var e in Enemies(args[1], args[2], new Regex(args[3]))) Console.WriteLine($"{e.name}\tmodel={e.model}\tid={e.id}\tgroups={string.Join(" ", e.groups)}\n  {Show(e.part)}");
    return;
}
if (mode == "models" || mode == "events")
{   // models|events <ds3|er> <msb> <nameRegex>: every field of matching Models / Events entries
    var rx2 = new Regex(args[3]); object msb = args[1] == "ds3" ? MSB3.Read(args[2]) : MSBE.Read(args[2]);
    var sec = msb.GetType().GetProperty(mode == "models" ? "Models" : "Events").GetValue(msb);
    var all = (IEnumerable)sec.GetType().GetMethod("GetEntries").Invoke(sec, null);
    foreach (var o in all) { var n = (string)o.GetType().GetProperty("Name").GetValue(o); if (rx2.IsMatch(n)) Console.WriteLine($"{o.GetType().Name}\t{Show(o)}"); }
    return;
}
if (mode == "ev")
{
    string game = args[1]; var ens = Enemies(game, args[2], new Regex(args[5]));
    var targets = new Dictionary<long, string>();
    foreach (var e in ens) { if (e.id > 0) targets[e.id] = $"{e.name}({e.model})"; foreach (var g in e.groups) targets[g] = targets.TryGetValue(g, out var o) && o.StartsWith("group") ? o : $"group of {e.name}"; }
    for (int a = 6; a < args.Length; a++) targets[long.Parse(args[a])] = "extra";
    Console.WriteLine($"# {ens.Count} enemies, {targets.Count} target ids");
    foreach (var e in ens) Console.WriteLine($"#   {e.name} {e.model} id={e.id} groups={string.Join(" ", e.groups)}");
    var map = EMEVD.Read(args[3]); var cf = EMEVD.Read(args[4]);
    var byId = new Dictionary<long, (EMEVD.Event ev, string src)>();
    foreach (var ev in cf.Events) byId[ev.ID] = (ev, "common_func");
    foreach (var ev in map.Events) byId[ev.ID] = (ev, "map");
    using var doc = JsonDocument.Parse(File.ReadAllText($@"D:\The Dark sign\TheDarkSign\Work\cache\darkscript3\{game}-common.emedf.json"), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
    var defs = new Dictionary<(int, int), JsonElement>();
    foreach (var c in doc.RootElement.GetProperty("main_classes").EnumerateArray())
        foreach (var i in c.GetProperty("instrs").EnumerateArray()) defs[(c.GetProperty("index").GetInt32(), i.GetProperty("index").GetInt32())] = i;
    // decode -> (name, list of (argname, value text, raw int if 4-byte))
    (string name, List<(string n, string v, long? raw)> args) Decode(int bank, int id, byte[] d)
    {
        var parts = new List<(string, string, long?)>(); string name = "?";
        if (defs.TryGetValue((bank, id), out var def))
        {
            name = def.GetProperty("name").GetString(); int o = 0;
            foreach (var a in def.GetProperty("args").EnumerateArray())
            {
                int t = (int)a.GetProperty("type").GetInt64(); int sz = t switch { 0 or 3 => 1, 1 or 4 => 2, _ => 4 };
                o = (o + sz - 1) / sz * sz; if (o + sz > d.Length) break;
                long? raw = null; string v;
                switch (t) { case 0: v = d[o].ToString(); break; case 3: v = ((sbyte)d[o]).ToString(); break; case 1: v = BitConverter.ToUInt16(d, o).ToString(); break; case 4: v = BitConverter.ToInt16(d, o).ToString(); break;
                    case 2: raw = BitConverter.ToUInt32(d, o); v = raw.ToString(); break; case 6: v = BitConverter.ToSingle(d, o).ToString("0.###") + "f"; break; default: raw = BitConverter.ToInt32(d, o); v = raw.ToString(); break; }
                parts.Add((a.GetProperty("name").GetString(), v, raw)); o += sz;
            }
            for (o = (o + 3) / 4 * 4; o + 4 <= d.Length; o += 4) { long r = BitConverter.ToInt32(d, o); parts.Add(("+", r.ToString(), r)); }
        }
        else for (int o = 0; o + 4 <= d.Length; o += 4) { long r = BitConverter.ToInt32(d, o); parts.Add(("", r.ToString(), r)); }
        return (name, parts);
    }
    string Mark(long v) => targets.TryGetValue(v, out var w) ? $"{v}<<{w}>>" : v.ToString();
    string Fmt((string name, List<(string n, string v, long? raw)> args) x) => x.name + "(" + string.Join(", ", x.args.Select(a => (a.n == "" ? "" : a.n + "=") + (a.raw.HasValue ? Mark(a.raw.Value) : a.v))) + ")";
    var printedCalls = new HashSet<string>();
    // print a called event body with the caller's parameter bytes substituted
    void Body(long evId, byte[] pars, int depth, string indent)
    {
        if (!byId.TryGetValue(evId, out var b)) { Console.WriteLine($"{indent}(event {evId} not found)"); return; }
        string key = evId + ":" + Convert.ToHexString(pars); if (!printedCalls.Add(key)) { Console.WriteLine($"{indent}(event {evId} {b.src}: same call printed above)"); return; }
        Console.WriteLine($"{indent}event {evId} [{b.src}] rest={b.ev.RestBehavior}:");
        for (int n = 0; n < b.ev.Instructions.Count; n++)
        {
            var ins = b.ev.Instructions[n]; var d = (byte[])ins.ArgData.Clone(); bool sub = false;
            foreach (var q in b.ev.Parameters.Where(q => q.InstructionIndex == n))
                if (q.SourceStartByte + q.ByteCount <= pars.Length && q.TargetStartByte + q.ByteCount <= d.Length) { Array.Copy(pars, q.SourceStartByte, d, q.TargetStartByte, q.ByteCount); sub = true; }
            var x = Decode(ins.Bank, ins.ID, d);
            bool hit = x.args.Any(a => a.raw.HasValue && targets.ContainsKey(a.raw.Value));
            Console.WriteLine($"{indent}  #{n} {ins.Bank}[{ins.ID}]{(sub ? "*" : " ")}{(hit ? "!" : " ")} {Fmt(x)}");
            if (depth < 3 && ins.Bank == 2000 && (ins.ID == 0 || ins.ID == 6) && hit) Call(ins.ID, d, depth + 1, indent + "    ");
        }
    }
    void Call(int kind, byte[] d, int depth, string indent)
    {
        // InitializeEvent: slot, eventId, params. InitializeCommonEvent: [unk,] eventId, params (detect by which word is a known event)
        int hdr = 8; long evId = BitConverter.ToUInt32(d, 4);
        if (kind == 6) { long a0 = BitConverter.ToUInt32(d, 0); if (a0 != 0 && byId.ContainsKey(a0)) { hdr = 4; evId = a0; } }
        Body(evId, d.Skip(hdr).ToArray(), depth, indent);
    }
    foreach (var ev in map.Events)
        for (int n = 0; n < ev.Instructions.Count; n++)
        {
            var ins = ev.Instructions[n]; var x = Decode(ins.Bank, ins.ID, ins.ArgData);
            if (!x.args.Any(a => a.raw.HasValue && targets.ContainsKey(a.raw.Value))) continue;
            Console.WriteLine($"{ev.ID} #{n} {ins.Bank}[{ins.ID}] {Fmt(x)}");
            if (ins.Bank == 2000 && (ins.ID == 0 || ins.ID == 6)) Call(ins.ID, ins.ArgData, 1, "    ");
        }
    return;
}
if (mode == "behstr")
{   // behstr <behbnd.dcx> <regex>: printable strings of the behavior hkx matching regex, with the 2 strings before/after
    var rx3 = new Regex(args[2]);
    foreach (var bf in BND4.Read(args[1]).Files)
    {
        var strs = Regex.Matches(Encoding.ASCII.GetString(bf.Bytes.ToArray()), @"[\x20-\x7e]{4,}").Select(m => m.Value).ToList();
        for (int k = 0; k < strs.Count; k++) if (rx3.IsMatch(strs[k])) Console.WriteLine($"{Path.GetFileName(bf.Name)}: " + string.Join(" | ", strs.Skip(Math.Max(0, k - 2)).Take(5)));
    }
    return;
}
if (mode == "missing")
{   // missing <chr dir> <cXXXX>: a00N_xxxxxx clip names the behbnd uses that have neither a TAE entry nor an hkx file
    string dir = args[1], chr = args[2]; var have = new HashSet<string>(); var taeIds = new HashSet<long>(); var used = new SortedSet<string>();
    foreach (var f in Directory.GetFiles(dir, chr + "*.anibnd.dcx"))
        foreach (var bf in BND4.Read(f).Files)
        {
            string n = Path.GetFileName(bf.Name).ToLower();
            if (n.EndsWith(".hkx")) have.Add(Path.GetFileNameWithoutExtension(n));
            if (n.EndsWith(".tae")) foreach (var a in TAE.Read(bf.Bytes).Animations) taeIds.Add(a.ID);
        }
    foreach (var bf in BND4.Read(Path.Combine(dir, chr + ".behbnd.dcx")).Files)
        foreach (Match m in Regex.Matches(Encoding.ASCII.GetString(bf.Bytes.ToArray()), @"\ba(\d{3})_(\d{6})\b")) used.Add(m.Value);
    int miss = 0;
    foreach (var u in used)
    {
        long id = long.Parse(u.Substring(1, 3)) * 1000000 + long.Parse(u.Substring(5));
        bool t = taeIds.Contains(id), h = have.Contains(u);
        if (!t && !h) { miss++; Console.WriteLine($"{chr} {u}: behbnd uses it, no TAE entry, no hkx"); }
    }
    Console.WriteLine($"# {chr}: behbnd clip names {used.Count}, TAE entries {taeIds.Count}, hkx {have.Count}, used-but-missing {miss}");
    return;
}
if (mode == "tae")
{
    string dir = args[1], chr = args[2]; var ids = args.Skip(3).Select(long.Parse).ToList();
    var hkxNames = new Dictionary<string, List<string>>(); TAE tae0 = null; string taeName = null;
    var behStrings = new List<string>();
    foreach (var f in Directory.GetFiles(dir, chr + "*.anibnd.dcx").Concat(Directory.GetFiles(dir, chr + ".behbnd.dcx")).OrderBy(x => x))
    {
        var bnd = BND4.Read(f); string fn = Path.GetFileName(f);
        foreach (var bf in bnd.Files)
        {
            string n = Path.GetFileName(bf.Name);
            if (n.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)) { if (!hkxNames.TryGetValue(n.ToLower(), out var l)) hkxNames[n.ToLower()] = l = new(); l.Add($"{fn}({bf.Bytes.Length}b)"); }
            if (fn.Contains("behbnd")) behStrings.Add(fn + "|" + n + "|" + Encoding.ASCII.GetString(bf.Bytes.ToArray()));
            if (n.EndsWith(".tae", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(n, @"^a0*0\.tae$|a00\.tae|^c\d{4}\.tae$", RegexOptions.IgnoreCase)) { tae0 = TAE.Read(bf.Bytes); taeName = fn + "/" + n; }
        }
    }
    Console.WriteLine($"# {chr}: section-0 TAE {taeName ?? "NOT FOUND"}, {tae0?.Animations.Count ?? 0} entries; {hkxNames.Count} hkx files in anibnds; behbnd files {behStrings.Count}");
    foreach (var id in ids)
    {
        string clip = $"a000_{id:D6}";
        var sb = new StringBuilder($"{chr} anim {id} ({clip}): ");
        var a = tae0?.Animations.FirstOrDefault(x => x.ID == id);
        if (a == null) sb.Append("TAE entry MISSING");
        else
        {
            sb.Append($"TAE entry yes, {a.Events.Count} events");
            var mh = a.MiniHeader;
            if (mh is TAE.Animation.AnimMiniHeader.Standard st) sb.Append($", Standard ImportsHKX={st.ImportsHKX} ImportHKXSourceAnimID={st.ImportHKXSourceAnimID} AllowDelayLoad={st.AllowDelayLoad} IsLoopByDefault={st.IsLoopByDefault}");
            else if (mh is TAE.Animation.AnimMiniHeader.ImportOtherAnim io) sb.Append($", ImportOtherAnim from {io.ImportFromAnimID} unk={io.Unknown}");
            else sb.Append($", miniheader {mh?.GetType().Name}");
        }
        sb.Append(hkxNames.TryGetValue(clip + ".hkx", out var where) ? $"; hkx file in {string.Join(",", where)}" : "; hkx file NONE");
        var bh = behStrings.Where(s => s.Contains(clip)).Select(s => s.Split('|')[0] + "/" + s.Split('|')[1]).ToList();
        sb.Append(bh.Count > 0 ? $"; behbnd mentions {clip} in {string.Join(",", bh)}" : $"; behbnd has no '{clip}'");
        Console.WriteLine(sb.ToString());
    }
    return;
}
Console.WriteLine("modes: msb | ev | tae");
