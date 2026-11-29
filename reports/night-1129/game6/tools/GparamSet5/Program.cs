// GparamSet5 <in.gparam.dcx> <out.gparam.dcx> [Name=value | Name*=factor | Name.w=value | Name.w*=factor ...]
// GparamSet (round 3) plus one component of a colour/vector value (x y z w; w = strength of SkyColor, DirectColor, OppositeColor).
// Changes VolumetricFog values in EVERY value ID. Swap-test tool, night 2026-11-29 game test round 5.
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads and writes the files.
using System.Collections; using System.Globalization; using System.Numerics; using SoulsFormats;
static object P(object o, params string[] names) { foreach (var n in names) { var p = o.GetType().GetProperty(n); if (p != null) return p.GetValue(o); var f = o.GetType().GetField(n); if (f != null) return f.GetValue(o); } return null; }
static void Set(object o, string name, object v) { var p = o.GetType().GetProperty(name); if (p != null) { p.SetValue(o, v); return; } o.GetType().GetField(name).SetValue(o, v); }
var g = GPARAM.Read(args[0]); int changed = 0;
foreach (var a in args.Skip(2))
{
    bool mul = a.Contains("*="); var kv = a.Split(mul ? "*=" : "=", 2); string key = kv[0], val = kv[1]; int hit = 0; char comp = '\0';
    if (key.Length > 2 && key[^2] == '.' && "xyzw".Contains(key[^1])) { comp = key[^1]; key = key[..^2]; }
    float fv = 0; bool isNum = float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out fv);
    // Round 6: Name=@Other*factor takes the current first value of another VolumetricFog float (assignments run in order).
    if (val.StartsWith("@")) { var ov = val.Substring(1).Split('*'); float fac = ov.Length > 1 ? float.Parse(ov[1], CultureInfo.InvariantCulture) : 1; bool found = false;
        foreach (var grp in (IEnumerable)P(g, "Groups", "Params")) { if (!$"{P(grp, "Name1", "Key", "Name")}/{P(grp, "Name2", "Name")}".Contains("VolumetricFog")) continue;
            foreach (var p in (IEnumerable)P(grp, "Params", "Fields")) { if ((string)P(p, "Name2", "Name") != ov[0]) continue; foreach (var v in (IList)P(p, "Values")) { object o = P(v, "Value") ?? v; if (o is float of) { fv = of * fac; found = true; } break; } } }
        if (!found) throw new Exception($"{ov[0]}: no such float"); val = fv.ToString(CultureInfo.InvariantCulture); }
    foreach (var grp in (IEnumerable)P(g, "Groups", "Params"))
    {
        string gn = $"{P(grp, "Name1", "Key", "Name")}/{P(grp, "Name2", "Name")}"; if (!gn.Contains(Environment.GetEnvironmentVariable("GP_GROUP") ?? "VolumetricFog")) continue;
        foreach (var p in (IEnumerable)P(grp, "Params", "Fields"))
        {
            string n1 = (string)P(p, "Name1", "Key"), n2 = (string)P(p, "Name2", "Name");
            if (n2 != key && n1 != key && n1 != "VolumetricFog " + key) continue;
            var list = (IList)P(p, "Values");
            for (int ix = 0; ix < list.Count; ix++)
            {
                object v = list[ix]; bool wrapped = P(v, "Value") != null; object old = wrapped ? P(v, "Value") : v; object nv;
                float F(float o) => mul ? o * fv : fv;
                if (comp != '\0')
                {
                    if (old is Vector4 q) { if (comp == 'x') q.X = F(q.X); else if (comp == 'y') q.Y = F(q.Y); else if (comp == 'z') q.Z = F(q.Z); else q.W = F(q.W); nv = q; }
                    else if (old is Vector3 t) { if (comp == 'x') t.X = F(t.X); else if (comp == 'y') t.Y = F(t.Y); else if (comp == 'z') t.Z = F(t.Z); else throw new Exception($"{key}: no w"); nv = t; }
                    else throw new Exception($"{key}: type {old?.GetType().Name} has no components");
                }
                else if (old is float f) nv = F(f);
                else if (old is bool) nv = bool.Parse(val);
                else if (old is int i) nv = mul ? (int)(i * fv) : int.Parse(val);
                else if (old is byte) nv = byte.Parse(val);
                else if (old is sbyte) nv = sbyte.Parse(val);
                else if (old is short) nv = short.Parse(val);
                else if (old is uint) nv = uint.Parse(val);
                else throw new Exception($"{key}: type {old?.GetType().Name} not handled");
                if (wrapped) Set(v, "Value", nv); else list[ix] = nv; Console.WriteLine($"  {n1} entry {ix}: {old} -> {nv}"); hit++; changed++;
            }
        }
    }
    if (hit == 0) throw new Exception($"{key}: no such VolumetricFog value");
}
g.Write(args[1]); Console.WriteLine($"{Path.GetFileName(args[1])}: {changed} values changed");

