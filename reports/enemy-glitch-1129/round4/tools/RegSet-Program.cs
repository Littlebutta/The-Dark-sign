// RegSet <in regulation.bin> <out regulation.bin> <minRow> <maxRow> <speffect>: copy of the regulation with every NpcParam
// row in [min,max] that carries the resident SpEffect <speffect> (spEffectID0..31) set to -1 in that slot. Enemy glitch
// round 4 swap test (2026-11-29, not shipped). Pattern from ThinkSet. SoulsFormats (JKAnderson / soulsmods SoulsFormatsNEXT)
// reads and writes; field names from Paramdex (soulsmods).
using SoulsFormats; using SoulsFormats.Cryptography;
var reg = RegulationDecryptor.DecryptERRegulation(args[0]);
var file = reg.Files.First(f => f.Name.EndsWith("NpcParam.param", StringComparison.OrdinalIgnoreCase) && !f.Name.Contains("Think"));
var def = PARAMDEF.XmlDeserialize(@"D:\The Dark sign\TheDarkSign\Work\cache\paramdex\ER\Defs\NpcParam.xml", versionAware: true);
var p = PARAM.Read(file.Bytes); if (!p.ApplyParamdefCarefully(def)) throw new InvalidDataException("def does not fit");
int min = int.Parse(args[2]), max = int.Parse(args[3]), sp = int.Parse(args[4]), n = 0;
foreach (var row in p.Rows.Where(r => r.ID >= min && r.ID <= max))
  foreach (var c in row.Cells.Where(c => c.Def.InternalName.StartsWith("spEffectID")))
    if (Convert.ToInt32(c.Value) == sp) { c.Value = -1; n++; Console.WriteLine($"{row.ID} {row.Name} {c.Def.InternalName}: {sp} -> -1"); }
file.Bytes = p.Write(); RegulationDecryptor.EncryptERRegulation(args[1], reg);
var a0 = RegulationDecryptor.DecryptERRegulation(args[0]); var b0 = RegulationDecryptor.DecryptERRegulation(args[1]); int other = 0;
foreach (var f in a0.Files) if (f.Name != file.Name && !f.Bytes.AsSpan().SequenceEqual(b0.Files.First(x => x.Name == f.Name).Bytes)) other++;
Console.WriteLine($"{n} cells changed; verify: {other} other files differ");
