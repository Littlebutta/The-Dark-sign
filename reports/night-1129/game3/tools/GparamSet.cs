// GparamSet <in.gparam.dcx> <out.gparam.dcx> [Name=value | Name*=factor ...]
// Writes a copy of a gparam with VolumetricFog values changed in EVERY value ID / time-of-day entry. Swap-test tool,
// night 2026-11-29 game test round 3. Name = the short name (after the slash in GparamFog's dump), e.g. FogEndDepth=2000,
// EnableAnalyticalFog=true, "HeightFogDensity Scale*=2". With no assignments it is a plain re-save (round-trip check).
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads and writes the files.
using System.Collections; using System.Globalization; using SoulsFormats;
static object P(object o, params string[] names) { foreach (var n in names) { var p = o.GetType().GetProperty(n); if (p != null) return p.GetValue(o); var f = o.GetType().GetField(n); if (f != null) return f.GetValue(o); } return null; }
static void Set(object o, string name, object v) { var p = o.GetType().GetProperty(name); if (p != null) { p.SetValue(o, v); return; } o.GetType().GetField(name).SetValue(o, v); }
var g = GPARAM.Read(args[0]); int changed = 0;
foreach (var a in args.Skip(2))
{
    bool mul = a.Contains("*="); var kv = a.Split(mul ? "*=" : "=", 2); string key = kv[0], val = kv[1]; int hit = 0;
    foreach (var grp in (IEnumerable)P(g, "Groups", "Params"))
    {
        string gn = $"{P(grp, "Name1", "Key", "Name")}/{P(grp, "Name2", "Name")}"; if (!gn.Contains("VolumetricFog")) continue;
        foreach (var p in (IEnumerable)P(grp, "Params", "Fields"))
        {
            if ((string)P(p, "Name2", "Name") != key && (string)P(p, "Name1", "Key") != key) continue;
            var list = (IList)P(p, "Values");
            for (int ix = 0; ix < list.Count; ix++)
            {
                object v = list[ix]; bool wrapped = P(v, "Value") != null; object old = wrapped ? P(v, "Value") : v; object nv;
                if (old is float f) nv = mul ? f * float.Parse(val, CultureInfo.InvariantCulture) : float.Parse(val, CultureInfo.InvariantCulture);
                else if (old is bool) nv = bool.Parse(val);
                else if (old is int i) nv = mul ? (int)(i * float.Parse(val, CultureInfo.InvariantCulture)) : int.Parse(val);
                else throw new Exception($"{key}: type {old?.GetType().Name} not handled");
                if (wrapped) Set(v, "Value", nv); else list[ix] = nv; Console.WriteLine($"  {key} entry {ix}: {old} -> {nv}"); hit++; changed++;
            }
        }
    }
    if (hit == 0) throw new Exception($"{key}: no such VolumetricFog value");
}
g.Write(args[1]); Console.WriteLine($"{Path.GetFileName(args[1])}: {changed} values changed");

