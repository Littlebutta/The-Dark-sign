// MsbDump <ds3|er> <msb> <name regex>: every field of the parts whose name matches (groups as hex words). Night 2026-11-29 diagnostic.
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads the maps.
using System.Collections; using System.Reflection; using System.Text.RegularExpressions; using SoulsFormats;
static string Show(object v, int depth = 0) => v switch {
    null => "null", uint[] u => string.Join(" ", u.Select(x => x.ToString("X8"))), byte[] b => Convert.ToHexString(b), string s => s,
    IEnumerable e => "[" + string.Join(",", e.Cast<object>().Select(x => Show(x, depth + 1))) + "]",
    _ when v.GetType().IsPrimitive || v.GetType().IsEnum || v is System.Numerics.Vector3 => v.ToString(),
    _ when depth < 3 => "{" + string.Join("; ", v.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0).Select(p => { try { return p.Name + "=" + Show(p.GetValue(v), depth + 1); } catch { return p.Name + "=?"; } })) + "}",
    _ => v.ToString() };
var rx = new Regex(args[2]);
IEnumerable<object> parts = args[0] == "ds3" ? MSB3.Read(args[1]).Parts.GetEntries().Where(p => rx.IsMatch(p.Name)) : MSBE.Read(args[1]).Parts.GetEntries().Where(p => rx.IsMatch(p.Name));
if (args.Length > 3 && args[3] == "regions") parts = args[0] == "ds3" ? MSB3.Read(args[1]).Regions.GetEntries().Where(p => rx.IsMatch(p.EntityID.ToString())) : MSBE.Read(args[1]).Regions.GetEntries().Where(p => rx.IsMatch(p.EntityID.ToString()));
foreach (var p in parts) Console.WriteLine(Show(p));

