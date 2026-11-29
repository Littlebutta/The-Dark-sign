// ThinkSet <in regulation.bin> <out regulation.bin> <rowId> field=value [...]: copy of the regulation with some NpcThinkParam cells
// of one row changed, for an in-game swap test (night 2026-11-29 diagnostic, not shipped). Pattern from GlitchProbe Round29.
// SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT) reads and writes; field names from Paramdex (soulsmods).
using SoulsFormats; using SoulsFormats.Cryptography;
var reg = RegulationDecryptor.DecryptERRegulation(args[0]);
var file = reg.Files.First(f => f.Name.EndsWith("NpcThinkParam.param", StringComparison.OrdinalIgnoreCase));
var def = PARAMDEF.XmlDeserialize(@"D:\The Dark sign\TheDarkSign\Work\cache\paramdex\ER\Defs\NpcThinkParam.xml", versionAware: true);
var p = PARAM.Read(file.Bytes); if (!p.ApplyParamdefCarefully(def)) throw new InvalidDataException("def does not fit");
var row = p[int.Parse(args[2])] ?? throw new InvalidDataException("no row");
foreach (var a in args.Skip(3)) { var kv = a.Split('='); var c = row.Cells.First(x => x.Def.InternalName.Equals(kv[0], StringComparison.OrdinalIgnoreCase));
  var old = c.Value; c.Value = Convert.ChangeType(kv[1], old.GetType(), System.Globalization.CultureInfo.InvariantCulture); Console.WriteLine($"{row.ID} {c.Def.InternalName}: {old} -> {c.Value}"); }
file.Bytes = p.Write(); RegulationDecryptor.EncryptERRegulation(args[1], reg);
var a0 = RegulationDecryptor.DecryptERRegulation(args[0]); var b0 = RegulationDecryptor.DecryptERRegulation(args[1]); int other = 0;
foreach (var f in a0.Files) if (f.Name != file.Name && !f.Bytes.AsSpan().SequenceEqual(b0.Files.First(x => x.Name == f.Name).Bytes)) other++;
Console.WriteLine($"verify: {other} other files differ");
