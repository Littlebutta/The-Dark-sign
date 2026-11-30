// EvTool (2026-11-30 Dreg Heap hang bisect): dump an EMEVD (one line per instruction) or write a copy without some events.
//   EvTool dump <in.emevd.dcx> <out.txt>
//   EvTool drop <in.emevd.dcx> <out.emevd.dcx> <id,id,...>   (drops those events, their 2000[00]/2000[06] init lines, and any init line in event 0 that starts event 0; keeps the DCX compression)
// Uses SoulsFormats (JKAnderson, Meowmaritus, TKGP et al., soulsmods/SoulsFormatsNEXT).
using SoulsFormats;
static class P {
  static string Fmt(EMEVD.Instruction i) {
    var a = i.ArgData ?? Array.Empty<byte>(); var ints = new List<string>();
    for (int k = 0; k + 4 <= a.Length; k += 4) ints.Add(BitConverter.ToInt32(a, k).ToString());
    return $"{i.Bank}[{i.ID:00}] ({string.Join(", ", ints)}) hex {Convert.ToHexString(a)}" + (i.Layer.HasValue ? $" layer {i.Layer}" : "");
  }
  static int Main(string[] args) {
    Oodle.SearchPaths.Add(@"D:\The Dark sign\ELDEN RING\Game");   // the game's own oo2core, read in place
    var (bytes, comp) = (File.ReadAllBytes(args[1]), (DCX.CompressionInfo)null);
    var raw = DCX.Decompress(bytes, out comp); var ev = EMEVD.Read(raw);
    if (args[0] == "dump") {
      using var w = new StreamWriter(args[2]);
      w.WriteLine($"# {args[1]}  format {ev.Format}  compression {comp?.Type}  events {ev.Events.Count}");
      foreach (var e in ev.Events) {
        w.WriteLine($"event {e.ID} rest {e.RestBehavior}  ({e.Instructions.Count} instr, {e.Parameters.Count} params)");
        for (int n = 0; n < e.Instructions.Count; n++) w.WriteLine($"  {n,3}: {Fmt(e.Instructions[n])}");
        foreach (var p in e.Parameters) w.WriteLine($"  param: instr {p.InstructionIndex} target {p.TargetStartByte} src {p.SourceStartByte} len {p.ByteCount}");
      }
      Console.WriteLine($"dumped {ev.Events.Count} events"); return 0;
    }
    if (args[0] == "drop") {
      var ids = args[3].Split(',').Select(long.Parse).ToHashSet(); int before = ev.Events.Count;
      ev.Events.RemoveAll(e => ids.Contains(e.ID)); int inits = 0;
      foreach (var e in ev.Events) {
        for (int n = e.Instructions.Count - 1; n >= 0; n--) { var i = e.Instructions[n]; var a = i.ArgData;
          if (i.Bank == 2000 && (i.ID == 0 || i.ID == 6) && a != null && a.Length >= 8 && (ids.Contains(BitConverter.ToUInt32(a, 4)) || (e.ID == 0 && BitConverter.ToUInt32(a, 4) == 0))) {   // also event 0 starting event 0 (malformed init)

            e.Instructions.RemoveAt(n); inits++;
            foreach (var p in e.Parameters.ToList()) { if (p.InstructionIndex == n) e.Parameters.Remove(p); else if (p.InstructionIndex > n) p.InstructionIndex--; } } } }
      ev.Compression = comp; ev.Write(args[2]);
      Console.WriteLine($"events {before} -> {ev.Events.Count}, init lines removed {inits}, compression {comp?.Type}"); return 0;
    }
    return 1;
  }
}


