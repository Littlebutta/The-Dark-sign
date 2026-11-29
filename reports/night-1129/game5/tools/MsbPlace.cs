// MsbPlace <in.msb.dcx> <out.msb.dcx> <part name>=x,y,z[,rotY] ...: moves named parts of a built Elden Ring map (used to put the
// F1 warp landing points c0000_99xx at a test viewpoint). Swap-test tool, night 2026-11-29 game test round 5; the as-built file
// is restored afterwards. With no assignments it is a plain re-save (round-trip check).
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads and writes the map.
using System.Globalization; using System.Numerics; using SoulsFormats;
var bytes = File.ReadAllBytes(args[0]); var msb = MSBE.Read(DCX.Decompress(bytes, out DCX.CompressionInfo comp));
foreach (var a in args.Skip(2))
{
    var kv = a.Split('=', 2); var v = kv[1].Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
    var part = msb.Parts.GetEntries().FirstOrDefault(p => p.Name == kv[0]) ?? throw new Exception($"{kv[0]}: no such part");
    Console.WriteLine($"  {part.Name}: {part.Position} rot {part.Rotation} -> {v[0]} {v[1]} {v[2]}" + (v.Length > 3 ? $" rotY {v[3]}" : ""));
    part.Position = new Vector3(v[0], v[1], v[2]); if (v.Length > 3) part.Rotation = new Vector3(part.Rotation.X, v[3], part.Rotation.Z);
}
File.WriteAllBytes(args[1], DCX.Compress(msb.Write(), comp)); Console.WriteLine($"{Path.GetFileName(args[1])} written ({comp.GetType().Name})");
