// GparamFog <file.gparam.dcx> [...]: the fog groups of built gparam files with every value. Night 2026-11-29 diagnostic.
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads the files.
using System.Collections; using System.Reflection; using SoulsFormats;
static string S(object v) => v switch { null => "null", float f => f.ToString("0.####"), System.Numerics.Vector4 a => $"({a.X:0.###},{a.Y:0.###},{a.Z:0.###},{a.W:0.###})", System.Numerics.Vector3 a => $"({a.X:0.###},{a.Y:0.###},{a.Z:0.###})", System.Numerics.Vector2 a => $"({a.X:0.###},{a.Y:0.###})", byte[] b => Convert.ToHexString(b), _ => v.ToString() };
static object P(object o, params string[] names) { foreach (var n in names) { var p = o.GetType().GetProperty(n); if (p != null) return p.GetValue(o); var f = o.GetType().GetField(n); if (f != null) return f.GetValue(o); } return null; }
foreach (var path in args)
{
    var g = GPARAM.Read(path); Console.WriteLine($"== {Path.GetFileName(path)}");
    foreach (var grp in (IEnumerable)P(g, "Groups", "Params"))
    {
        string gn = $"{P(grp, "Name1", "Key", "Name")}/{P(grp, "Name2", "Name")}"; if (!gn.Contains("Fog", StringComparison.OrdinalIgnoreCase)) continue;
        var ps = ((IEnumerable)P(grp, "Params", "Fields")).Cast<object>().ToList(); Console.WriteLine($"group {gn}: {ps.Count} params");
        foreach (var p in ps)
        {
            var vals = (IEnumerable)P(p, "Values"); var ids = P(p, "ValueIDs") as IEnumerable; var idl = ids?.Cast<object>().ToList(); int k = 0; var parts = new List<string>();
            foreach (var v in vals) { object val = P(v, "Value") ?? v; object id = P(v, "ID", "Id") ?? (idl != null && k < idl.Count ? idl[k] : k); parts.Add($"{id}={S(val)}"); k++; }
            Console.WriteLine($"  {P(p, "Name1", "Key", "Name")}/{P(p, "Name2", "Name")}: {string.Join(" ", parts)}");
        }
    }
}
