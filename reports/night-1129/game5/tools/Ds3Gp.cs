// Ds3Gp <map prefix e.g. m38_00> [group regex]: every DS3 draw param file of a map (m38_00_0000, _0100, ...) with the rows of its
// fog-related groups, and the map's collisions with the draw param sub ID each names. Night 2026-11-29 round 5 diagnostic.
// Uses the built porter (PorterContext, GameArchives) and SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT).
using System.Globalization; using System.Numerics; using System.Reflection; using System.Text.RegularExpressions; using DarkSign.Porter; using SoulsFormats;
static string S(object v) => v switch { null => "null", float f => f.ToString("0.####", CultureInfo.InvariantCulture), Vector4 a => FormattableString.Invariant($"({a.X:0.###},{a.Y:0.###},{a.Z:0.###},{a.W:0.###})"), Vector3 a => FormattableString.Invariant($"({a.X:0.###},{a.Y:0.###},{a.Z:0.###})"), Vector2 a => FormattableString.Invariant($"({a.X:0.###},{a.Y:0.###})"), System.Drawing.Color c => $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}", byte[] b => Convert.ToHexString(b), _ => Convert.ToString(v, CultureInfo.InvariantCulture) };
var ctx = new PorterContext(@"D:\The Dark sign"); using var ds3 = ctx.OpenArchives(PorterGame.DarkSouls3);
string map = args[0]; var grx = new Regex(args.Length > 1 ? args[1] : "Fog", RegexOptions.IgnoreCase);
var rx = new Regex($@"^/param/drawparam/{map}_(\d{{4}})\.gparam(\.dcx)?$", RegexOptions.IgnoreCase);
foreach (var e in ds3.Entries.Where(e => e.Path != null && rx.IsMatch(e.Path.Replace((char)92, '/'))).OrderBy(e => e.Path))
{
    var gp = GPARAM.Read(ds3.Read(e.Path)); Console.WriteLine($"== {Path.GetFileName(e.Path)}: groups {string.Join(", ", gp.Groups.Select(g => g.Name1))}");
    foreach (var g in gp.Groups.Where(g => grx.IsMatch(g.Name1 ?? "") || grx.IsMatch(g.Name2 ?? "")))
        foreach (var p in g.Params)
        {
            var ids = p.ValueIDs ?? Enumerable.Range(0, p.Values.Count).ToList(); var parts = new List<string>(); int k = 0;
            foreach (var v in (System.Collections.IEnumerable)p.Values) { parts.Add($"{ids[k]}={S(v)}"); k++; }
            Console.WriteLine($"  {g.Name1}/{p.Name1}: {string.Join(" ", parts)}");
        }
}
var msbPath = $"/map/mapstudio/{map}_00_00.msb.dcx";
if (ds3.Contains(msbPath))
{
    var msb = MSB3.Read(ds3.Read(msbPath)); Console.WriteLine($"== {map}_00_00 collisions: {msb.Parts.Collisions.Count}");
    foreach (var c in msb.Parts.Collisions)
    {
        var fs = new List<string>();
        foreach (var pr in c.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!Regex.IsMatch(pr.Name, "Gparam|MapStudio|Scene|Fog|Light|Env", RegexOptions.IgnoreCase)) continue; var val = pr.GetValue(c);
            if (val != null && !val.GetType().IsPrimitive && val is not string) fs.Add(pr.Name + "{" + string.Join(",", val.GetType().GetProperties().Where(q => q.GetIndexParameters().Length == 0).Select(q => { try { return q.Name + "=" + S(q.GetValue(val)); } catch { return ""; } })) + "}");
            else fs.Add(pr.Name + "=" + S(val));
        }
        Console.WriteLine($"{c.Name}\t{string.Join("\t", fs)}");
    }
}
