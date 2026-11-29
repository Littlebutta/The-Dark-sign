// BehProbe (2026-11-29, enemy glitch round 3; one-off diagnostic, not shipped). Offline look at behaviour graphs.
//   clip  <behbnd[.dcx]> <animId...>        every hkbClipGenerator named a00N_<id>: parent chain up to the state machine,
//                                           the state, every field of the selector above it, and every transition into it
//   tae   <anibnd[.dcx]...> -- <animId...>  TAE entries (per .tae file) and hkx files for those IDs
//   top   <missing-clips.txt> <chr> <n> <ds3 anibnd...>  most common IDs/sections of a chr's used-but-missing clips and
//                                           whether DS3's files have the ID (section 0 TAE / hkx)
// Credits: HKLib (soulsmods, ChromeBallz/Katalash; hk2018 types + binary serializer) reads the Havok behaviour;
// SoulsFormats (JKAnderson, soulsmods SoulsFormatsNEXT) reads BND/DCX/TAE.
using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using HKLib.hk2018;
using HKLib.Serialization.hk2018.Binary;
using SoulsFormats;

var mode = args[0];
if (mode == "clip") Clip(args[1], args.Skip(2).Select(int.Parse).ToArray());
else if (mode == "tae") { int sep = Array.IndexOf(args, "--"); Tae(args[1..sep], args[(sep + 1)..].Select(int.Parse).ToArray()); }
else if (mode == "node") Node(args[1], args[2]);
else if (mode == "miss") { int sep = Array.IndexOf(args, "--"); Miss(args[1], args[2..sep], args[(sep + 1)..]); }
else if (mode == "top") Top(args[1], args[2], int.Parse(args[3]), args[4..]);

static BND4 ReadBnd(string p) { var b = File.ReadAllBytes(p); return BND4.Read(DCX.Is(b) ? DCX.Decompress(b) : b); }

static void Clip(string path, int[] ids)
{
    var bnd = ReadBnd(path);
    var comp = bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
    foreach (var file in bnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)))
    {
        IHavokObject root;
        try { var s = new HavokBinarySerializer(); if (comp != null) s.LoadCompendium(new MemoryStream(comp)); root = s.Read(new MemoryStream(file.Bytes)); }
        catch (Exception ex) { Console.WriteLine($"# {file.Name}: not read ({ex.GetBaseException().Message})"); continue; }
        var parents = new Dictionary<IHavokObject, List<(IHavokObject P, string F)>>(ReferenceEqualityComparer.Instance);
        var all = Walk(root, parents);
        var strings = all.OfType<hkbBehaviorGraphStringData>().FirstOrDefault();
        var clips = all.OfType<hkbClipGenerator>().ToList();
        Console.WriteLine($"# {file.Name}: {all.Count} objects, {clips.Count} clip generators, {all.OfType<hkbStateMachine>().Count()} state machines, {all.OfType<CustomManualSelectorGenerator>().Count()} CMSGs, {strings?.m_eventNames.Count} events");
        foreach (int id in ids)
        {
            var hits = clips.Where(c => Regex.IsMatch(c.m_animationName ?? "", $@"^a\d{{3}}_{id:D6}$")).ToList();
            Console.WriteLine($"\n=== anim {id}: {hits.Count} clip generators ({string.Join(", ", hits.Select(h => h.m_animationName).Distinct().Order())})");
            // Selectors whose m_animId is the ID (even if a clip is absent)
            foreach (var sel in all.OfType<CustomManualSelectorGenerator>().Where(s => s.m_animId == id))
            {
                Console.WriteLine($"  CMSG '{sel.m_name}': {Fields(sel)}");
                Console.WriteLine($"    generators: {string.Join(", ", sel.m_generators.Select(g => g is hkbClipGenerator c ? c.m_animationName : g?.GetType().Name))}");
                foreach (var line in Chain(sel, parents, all, strings)) Console.WriteLine("    " + line);
            }
            foreach (var c in hits.Where(c => !Ancestors(c, parents).OfType<CustomManualSelectorGenerator>().Any(s => s.m_animId == id)))
            {
                Console.WriteLine($"  clip '{c.m_name}' anim {c.m_animationName} (no CMSG with animId {id} above): {Fields(c)}");
                foreach (var line in Chain(c, parents, all, strings)) Console.WriteLine("    " + line);
            }
            foreach (var c in hits.Take(2)) Console.WriteLine($"  sample clip fields {c.m_animationName}: {Fields(c)}");
        }
    }
}

static IEnumerable<IHavokObject> Ancestors(IHavokObject o, Dictionary<IHavokObject, List<(IHavokObject P, string F)>> parents)
{
    var seen = new HashSet<IHavokObject>(ReferenceEqualityComparer.Instance); var q = new Queue<IHavokObject>(); q.Enqueue(o);
    while (q.Count > 0) { var x = q.Dequeue(); if (!parents.TryGetValue(x, out var ps)) continue; foreach (var (p, _) in ps) if (seen.Add(p)) { yield return p; q.Enqueue(p); } }
}

// Parent chain(s) up to the first state machine(s): each path printed; states and transitions into them.
static IEnumerable<string> Chain(IHavokObject start, Dictionary<IHavokObject, List<(IHavokObject P, string F)>> parents, List<IHavokObject> all, hkbBehaviorGraphStringData strings)
{
    var paths = new List<List<(IHavokObject O, string F)>>(); var cur = new List<(IHavokObject, string)>();
    void Up(IHavokObject o, int depth)
    {
        if (paths.Count > 12) return;
        if (!parents.TryGetValue(o, out var ps) || depth > 25 || o is hkbStateMachine sm0 && depth > 0 && cur.Count(x => x.Item1 is hkbStateMachine) >= 2) { paths.Add(new(cur)); return; }
        foreach (var (p, f) in ps) { cur.Add((p, f)); Up(p, depth + 1); cur.RemoveAt(cur.Count - 1); }
    }
    Up(start, 0);
    foreach (var path in paths)
    {
        yield return "path: " + string.Join(" <- ", path.Select(x => $"{Short(x.O)}.{x.F}"));
        foreach (var x in path.Where(x => x.O is hkbLayer or hkbBlenderGeneratorChild or hkbBlenderGenerator or hkbLayerGenerator or hkbScriptGenerator))
            yield return $"  {Short(x.O)}: {Fields(x.O)}" + (x.O is hkbLayer ly ? $"; boneWeights {ly.m_boneWeights?.m_boneWeights.Count}" : "") + (x.O is hkbBlenderGeneratorChild bc ? $"; boneWeights {bc.m_boneWeights?.m_boneWeights.Count}" : "");
        for (int i = 0; i < path.Count; i++)
            if (path[i].O is hkbStateMachine.StateInfo st)
            {
                var sm = path.Skip(i + 1).Select(x => x.O).OfType<hkbStateMachine>().FirstOrDefault();
                yield return $"  state '{st.m_name}' id {st.m_stateId} probability {st.m_probability} enable {st.m_enable} in SM '{sm?.m_name}' (start state {sm?.m_startStateId}, mode {sm?.m_startStateMode}, wrap {sm?.m_wrapAroundStateId})";
                if (sm == null) continue;
                foreach (var t in sm.m_wildcardTransitions?.m_transitions ?? []) if (t.m_toStateId == st.m_stateId)
                    yield return $"    wildcard: event {Ev(strings, t.m_eventId)} flags {t.m_flags}";
                foreach (var other in sm.m_states) foreach (var t in other.m_transitions?.m_transitions ?? []) if (t.m_toStateId == st.m_stateId)
                    yield return $"    from state '{other.m_name}': event {Ev(strings, t.m_eventId)} flags {t.m_flags}";
                foreach (var e in st.m_enterNotifyEvents?.m_events ?? []) yield return $"    enter-notify: {Ev(strings, e.m_id)}";
                yield return $"    leaving: {string.Join("; ", (st.m_transitions?.m_transitions ?? []).Select(t => $"{Ev(strings, t.m_eventId)} -> {sm.m_states.FirstOrDefault(s => s.m_stateId == t.m_toStateId)?.m_name ?? t.m_toStateId.ToString()}").Take(20))}";
            }
    }
}

static string Ev(hkbBehaviorGraphStringData s, int id) => id < 0 || s == null || id >= s.m_eventNames.Count ? id.ToString() : $"{id} '{s.m_eventNames[id]}'";
static string Short(IHavokObject o) => o.GetType().Name + (o.GetType().GetField("m_name")?.GetValue(o) is string n ? $"'{n}'" : "");
static string Fields(object o) => string.Join("; ", o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)
    .Where(f => f.FieldType.IsPrimitive || f.FieldType.IsEnum || f.FieldType == typeof(string) || f.FieldType.IsValueType && f.FieldType.Namespace?.StartsWith("System") == true)
    .Select(f => $"{f.Name}={f.GetValue(o)}"));

static List<IHavokObject> Walk(IHavokObject root, Dictionary<IHavokObject, List<(IHavokObject P, string F)>> parents)
{
    var seen = new HashSet<IHavokObject>(ReferenceEqualityComparer.Instance); var stack = new Stack<IHavokObject>(); stack.Push(root);
    void Add(IHavokObject c, IHavokObject p, string f) { if (!parents.TryGetValue(c, out var l)) parents[c] = l = []; l.Add((p, f)); stack.Push(c); }
    while (stack.Count > 0)
    {
        var o = stack.Pop(); if (!seen.Add(o)) continue;
        foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var v = f.GetValue(o);
            if (v is IHavokObject c) Add(c, o, f.Name);
            else if (v is IList list) { int i = 0; foreach (var it in list) { if (it is IHavokObject li) Add(li, o, $"{f.Name}[{i}]"); i++; } }
        }
    }
    return seen.ToList();
}

static void Tae(string[] bnds, int[] ids)
{
    foreach (var p in bnds)
    {
        var bnd = ReadBnd(p); int taeCount = 0;
        foreach (var f in bnd.Files)
        {
            var n = Path.GetFileName(f.Name);
            if (n.EndsWith(".tae", StringComparison.OrdinalIgnoreCase))
            {
                taeCount++; var tae = TAE.Read(f.Bytes);
                foreach (var a in tae.Animations.Where(a => ids.Contains((int)(a.ID % 1000000))))
                {
                    var mh = a.MiniHeader; string h = mh is TAE.Animation.AnimMiniHeader.Standard st ? $"Standard ImportsHKX={st.ImportsHKX} src={st.ImportHKXSourceAnimID} loop={st.IsLoopByDefault}" : mh is TAE.Animation.AnimMiniHeader.ImportOtherAnim io ? $"ImportOtherAnim from {io.ImportFromAnimID}" : mh?.GetType().Name;
                    Console.WriteLine($"{Path.GetFileName(p)} {n} id {a.ID}: {h}, {a.Events.Count} events");
                }
            }
            else if (n.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) && ids.Any(id => n.Contains($"_{id:D6}.")))
                Console.WriteLine($"{Path.GetFileName(p)} hkx {f.Name} {f.Bytes.Length} bytes");
        }
        Console.WriteLine($"# {Path.GetFileName(p)}: {bnd.Files.Count} files, {taeCount} tae");
    }
}

static void Top(string missing, string chr, int n, string[] ds3)
{
    var names = File.ReadLines(missing).Select(l => Regex.Match(l, $@"^{chr} (a(\d{{3}})_(\d{{6}}))")).Where(m => m.Success).ToList();
    var ds3Tae = new HashSet<long>(); var ds3Hkx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var p in ds3)
        foreach (var f in ReadBnd(p).Files)
        {
            var fn = Path.GetFileName(f.Name);
            if (fn.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)) foreach (var a in TAE.Read(f.Bytes).Animations) ds3Tae.Add(a.ID);
            else if (fn.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)) ds3Hkx.Add(Path.GetFileNameWithoutExtension(fn));
        }
    Console.WriteLine($"# {chr}: {names.Count} used-but-missing clips; DS3 files: {ds3Tae.Count} TAE ids, {ds3Hkx.Count} hkx");
    Console.WriteLine("# by section: " + string.Join(", ", names.GroupBy(m => m.Groups[2].Value).OrderBy(g => g.Key).Select(g => $"a{g.Key} {g.Count()}")));
    var byId = names.GroupBy(m => int.Parse(m.Groups[3].Value)).ToList();
    int idsInDs3 = byId.Count(g => ds3Tae.Contains(g.Key) || ds3Hkx.Contains($"a000_{g.Key:D6}") || ds3Hkx.Contains($"a000_{g.Key:D6}"));
    Console.WriteLine($"# distinct IDs {byId.Count}, of which DS3 has in section 0 (TAE id or hkx): {idsInDs3}; clips whose ID DS3 has: {byId.Where(g => ds3Tae.Contains(g.Key) || ds3Hkx.Contains($"a000_{g.Key:D6}")).Sum(g => g.Count())}");
    var ranges = byId.GroupBy(g => g.Key / 1000 * 1000).OrderByDescending(r => r.Sum(g => g.Count())).Take(n);
    Console.WriteLine($"# top {n} ID ranges (thousands): range clips distinctIDs ds3HasIDs");
    foreach (var r in ranges) Console.WriteLine($"{r.Key,7} {r.Sum(g => g.Count()),5} {r.Count(),4} {r.Count(g => ds3Tae.Contains(g.Key) || ds3Hkx.Contains($"a000_{g.Key:D6}")),4}");
    Console.WriteLine($"# top {n} single IDs (most sections): id clips sections ds3");
    foreach (var g in byId.OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(n))
        Console.WriteLine($"{g.Key,7} {g.Count(),3} {string.Join(",", g.Select(m => m.Groups[2].Value).Order())} {(ds3Tae.Contains(g.Key) ? "TAE" : "-")}/{(ds3Hkx.Contains($"a000_{g.Key:D6}") ? "hkx" : "-")}");
    var a000 = names.Where(m => m.Groups[2].Value == "000").Select(m => int.Parse(m.Groups[3].Value)).ToList();
    var has = a000.Where(id => ds3Tae.Contains(id) || ds3Hkx.Contains($"a000_{id:D6}")).ToList();
    Console.WriteLine($"# section a000 missing in c7140: {a000.Count}; DS3 c6080 has {has.Count} of them in section 0: {string.Join(" ", has)}");
    Console.WriteLine($"# a000 missing, DS3 lacks too ({a000.Count - has.Count}), by thousand: " + string.Join(", ", a000.Except(has).GroupBy(x => x / 1000 * 1000).OrderByDescending(g => g.Count()).Take(20).Select(g => $"{g.Key}:{g.Count()}")));
}

static void Node(string path, string name)
{
    var bnd = ReadBnd(path);
    var comp = bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
    foreach (var file in bnd.Files.Where(f => f.Name.EndsWith("c9997.hkx", StringComparison.OrdinalIgnoreCase)))
    {
        var s = new HavokBinarySerializer(); if (comp != null) s.LoadCompendium(new MemoryStream(comp)); var root = s.Read(new MemoryStream(file.Bytes));
        var parents = new Dictionary<IHavokObject, List<(IHavokObject P, string F)>>(ReferenceEqualityComparer.Instance);
        var all = Walk(root, parents);
        foreach (var o in all.Where(o => o.GetType().GetField("m_name")?.GetValue(o) as string == name))
        {
            Console.WriteLine($"{Short(o)}: {Fields(o)}");
            foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var v = f.GetValue(o);
                if (v is IHavokObject c) Console.WriteLine($"  .{f.Name} = {Short(c)} {Sub(c)}");
                else if (v is IList list) { int i = 0; foreach (var it in list) { if (it is IHavokObject li) Console.WriteLine($"  .{f.Name}[{i}] = {Short(li)} {Fields(li)} {Sub(li)}"); else if (it != null && i < 40) Console.WriteLine($"  .{f.Name}[{i}] = {it}"); i++; } }
            }
        }
    }
}
static string Sub(IHavokObject c)
{
    foreach (var f in c.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        if (f.GetValue(c) is IHavokObject g && g is hkbGenerator) return $"-> {Short(g)}";
    return "";
}

// miss <behbnd> <anibnd...> -- <out.txt>: distinct clip names of the c9997 graph without TAE entry (sec*1e6+id) and without hkx
static void Miss(string beh, string[] anis, string[] outp)
{
    var bnd = ReadBnd(beh);
    var comp = bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
    var names = new SortedSet<string>();
    foreach (var file in bnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)))
    {
        var s = new HavokBinarySerializer(); if (comp != null) s.LoadCompendium(new MemoryStream(comp)); var root = s.Read(new MemoryStream(file.Bytes));
        foreach (var c in Walk(root, new(ReferenceEqualityComparer.Instance)).OfType<hkbClipGenerator>()) if (c.m_animationName != null) names.Add(c.m_animationName);
    }
    var tae = new Dictionary<long, string>(); var hkx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var p in anis) foreach (var f in ReadBnd(p).Files)
    {
        var fn = Path.GetFileName(f.Name);
        if (fn.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)) foreach (var a in TAE.Read(f.Bytes).Animations)
            tae[a.ID] = a.MiniHeader is TAE.Animation.AnimMiniHeader.Standard st && st.ImportsHKX ? $"imports {st.ImportHKXSourceAnimID}" : a.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim io ? $"other {io.ImportFromAnimID}" : "own";
        else if (fn.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)) hkx.Add(Path.GetFileNameWithoutExtension(fn));
    }
    var lines = new List<string>(); int miss = 0, taeOnly = 0, hkxOnly = 0, both = 0;
    foreach (var n in names)
    {
        var m = Regex.Match(n, @"^a(\d{3})_(\d{6})$"); if (!m.Success) continue;
        long id = long.Parse(m.Groups[1].Value) * 1000000 + long.Parse(m.Groups[2].Value);
        bool t = tae.TryGetValue(id, out var how), h = hkx.Contains(n);
        if (t && h) both++; else if (t) { taeOnly++; lines.Add($"{n} tae-only {how}"); } else if (h) hkxOnly++; else { miss++; lines.Add($"{n} missing"); }
    }
    File.WriteAllLines(outp[0], lines);
    Console.WriteLine($"{Path.GetFileName(beh)}: {names.Count} clip names; TAE+hkx {both}, TAE only {taeOnly}, hkx only {hkxOnly}, neither {miss}; TAE entries {tae.Count}, hkx files {hkx.Count}");
    Console.WriteLine("  tae-only by source: " + string.Join(", ", lines.Where(l => l.Contains("tae-only")).GroupBy(l => l.Split(' ')[2]).Select(g => $"{g.Key} {g.Count()}")));
}
