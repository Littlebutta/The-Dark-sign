// EvDump <ds3|er> <file.emevd[.dcx]> [minEvent maxEvent] [-grep text]: every instruction with its EMEDF name and typed
// arguments (night 2026-11-29 diagnostic, not shipped). Instruction names/argument layouts come from DarkScript3's
// EMEDF json (AinTunez / thefifthmatt, soulsmods) in Work\cache\darkscript3; file reading is SoulsFormats (JKAnderson, soulsmods).
using System.Text.Json;
using SoulsFormats;

string game = args[0]; var ev = EMEVD.Read(args[1]);
long lo = 0, hi = long.MaxValue; string grep = null;
for (int a = 2; a < args.Length; a++) { if (args[a] == "-grep") grep = args[++a]; else if (lo == 0 && hi == long.MaxValue && a + 1 < args.Length) { lo = long.Parse(args[a]); hi = long.Parse(args[++a]); } }
using var doc = JsonDocument.Parse(File.ReadAllText($@"D:\The Dark sign\TheDarkSign\Work\cache\darkscript3\{game}-common.emedf.json"), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
var defs = new Dictionary<(int, int), JsonElement>();
foreach (var c in doc.RootElement.GetProperty("main_classes").EnumerateArray())
    foreach (var i in c.GetProperty("instrs").EnumerateArray()) defs[(c.GetProperty("index").GetInt32(), i.GetProperty("index").GetInt32())] = i;
foreach (var e in ev.Events)
{
    if (e.ID < lo || e.ID > hi) continue;
    var lines = new List<string>();
    for (int n = 0; n < e.Instructions.Count; n++)
    {
        var ins = e.Instructions[n]; var d = ins.ArgData; string name = "?"; var parts = new List<string>();
        if (defs.TryGetValue((ins.Bank, ins.ID), out var def))
        {
            name = def.GetProperty("name").GetString(); int o = 0;
            foreach (var a in def.GetProperty("args").EnumerateArray())
            {
                int t = (int)a.GetProperty("type").GetInt64(); int sz = t switch { 0 or 3 => 1, 1 or 4 => 2, _ => 4 };
                o = (o + sz - 1) / sz * sz; if (o + sz > d.Length) break;
                string v = t switch { 0 => d[o].ToString(), 3 => ((sbyte)d[o]).ToString(), 1 => BitConverter.ToUInt16(d, o).ToString(), 4 => BitConverter.ToInt16(d, o).ToString(),
                    2 => BitConverter.ToUInt32(d, o).ToString(), 6 => BitConverter.ToSingle(d, o).ToString("0.###") + "f", _ => BitConverter.ToInt32(d, o).ToString() };
                parts.Add($"{a.GetProperty("name").GetString()}={v}"); o += sz;
            }
            if (o < d.Length - 3) for (; o + 4 <= d.Length; o += 4) parts.Add("+" + BitConverter.ToInt32(d, o));
        }
        else for (int o = 0; o + 4 <= d.Length; o += 4) parts.Add(BitConverter.ToInt32(d, o).ToString());
        var pars = string.Join(",", e.Parameters.Where(q => q.InstructionIndex == n).Select(q => $"X{q.SourceStartByte}_{q.ByteCount}->@{q.TargetStartByte}"));
        lines.Add($"{e.ID}\t#{n}\t{ins.Bank}[{ins.ID}]\t{name}\t{string.Join(", ", parts)}\t{pars}");
    }
    foreach (var l in lines) if (grep == null || l.Contains(grep)) Console.WriteLine(l);
}

