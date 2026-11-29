// ChrProbe <entityId> [...]: read-only look at loaded characters of the running eldenring.exe by event entity ID
// (night 2026-11-29 diagnostic, not shipped). Finds each ChrIns by scanning the game's heap for the entity ID at
// ChrIns+0x1E8 and checking the object starts with a vtable inside the game image. Prints HP, position, the two
// animation ID fields the F1 menu's spawn watch logs (a?/b?), SpEffect IDs and raw bytes 0x1C0..0x200 (flags).
// Offsets are the ones TestMenu/src/spawn.c uses, which credits fromsoftware-rs (vswarte et al., chr_ins.rs,
// world_chr_man.rs) and EldenRingTool (Nordgaren / kh0nsu). Only ReadProcessMemory is used.
using System.Diagnostics;
using System.Runtime.InteropServices;

static class P
{
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, ulong addr, byte[] buf, nint size, out nint read);
    [DllImport("kernel32.dll")] static extern nint VirtualQueryEx(IntPtr h, ulong addr, out MBI mbi, nint len);
    [StructLayout(LayoutKind.Sequential)] struct MBI { public ulong Base, AllocBase; public uint AllocProtect; public ulong Size; public uint State, Protect, Type; }
    static IntPtr h;
    static byte[] Rd(ulong a, int n) { var b = new byte[n]; return ReadProcessMemory(h, a, b, n, out var r) && r == n ? b : null; }
    static ulong Ptr(ulong a) { var b = a > 0x10000 ? Rd(a, 8) : null; return b == null ? 0 : BitConverter.ToUInt64(b); }
    static int I32(ulong a) { var b = a > 0x10000 ? Rd(a, 4) : null; return b == null ? int.MinValue : BitConverter.ToInt32(b); }
    static float F32(ulong a) { var b = a > 0x10000 ? Rd(a, 4) : null; return b == null ? float.NaN : BitConverter.ToSingle(b); }

    static int Main(string[] args)
    {
        var want = args.Select(uint.Parse).ToHashSet();
        var p = Process.GetProcessesByName("eldenring").FirstOrDefault(); if (p == null) { Console.WriteLine("no eldenring"); return 1; }
        h = OpenProcess(0x0410, false, p.Id); if (h == IntPtr.Zero) { Console.WriteLine("OpenProcess failed"); return 1; }
        ulong imgLo = (ulong)p.MainModule.BaseAddress, imgHi = imgLo + (ulong)p.MainModule.ModuleMemorySize;
        var found = new List<(uint id, ulong chr)>(); ulong addr = 0x10000; var buf = new byte[1 << 24];
        while (VirtualQueryEx(h, addr, out var m, Marshal.SizeOf<MBI>()) != 0)
        {
            if (m.State == 0x1000 && m.Protect == 0x04 && m.Type == 0x20000)
                for (ulong off = 0; off < m.Size; off += (ulong)buf.Length)
                {
                    int n = (int)Math.Min((ulong)buf.Length, m.Size - off);
                    if (!ReadProcessMemory(h, m.Base + off, buf, n, out var got) || got < 8) continue;
                    var u = MemoryMarshal.Cast<byte, uint>(buf.AsSpan(0, (int)got & ~3));
                    for (int i = 0; i < u.Length; i += 2)   // +0x1E8 of an 8-aligned object
                        if (want.Contains(u[i]))
                        {
                            ulong chr = m.Base + off + (ulong)i * 4 - 0x1E8; ulong vt = Ptr(chr);
                            if (vt >= imgLo && vt < imgHi && Ptr(chr + 0x190) > 0x10000 && Ptr(Ptr(chr + 0x190)) > 0x10000) found.Add((u[i], chr));
                        }
                }
            addr = m.Base + m.Size; if (addr >= 0x7FFFFFFF0000) break;
        }
        foreach (var id in want.OrderBy(x => x))
        {
            var hits = found.Where(f => f.id == id).ToList();
            if (hits.Count == 0) { Console.WriteLine($"{id}\tNOT LOADED (no character object with this entity ID)"); continue; }
            foreach (var (_, chr) in hits)
            {
                ulong mods = Ptr(chr + 0x190), data = Ptr(mods), phys = Ptr(mods + 0x68);
                var fx = new List<int>(); ulong e = Ptr(Ptr(chr + 0x178) + 0x8);
                for (int k = 0; k < 40 && e > 0x10000; k++) { fx.Add(I32(e + 0x8)); e = Ptr(e + 0x30); }
                var raw = Rd(chr + 0x1C0, 0x40);
                Console.WriteLine($"{id}\tchr {chr:X}\tvt +{Ptr(chr) - imgLo:X}\thp {I32(data + 0x138)}/{I32(data + 0x13C)}\tpos {F32(phys + 0x70):F1} {F32(phys + 0x74):F1} {F32(phys + 0x78):F1}" +
                    $"\tanim a {I32(Ptr(mods + 0x18) + 0x20)} b {I32(Ptr(mods + 0x58) + 0xC8)}\tfx {string.Join(",", fx)}\traw1C0 {Convert.ToHexString(raw ?? Array.Empty<byte>())}");
            }
        }
        return 0;
    }
}
