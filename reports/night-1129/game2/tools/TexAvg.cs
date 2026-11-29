// TexAvg <bhd> <bdt> <texture name> [...]: size/format of textures in a map texture archive and, for BC1/BC3 (DXT1/DXT5) ones, the
// colour of the smallest mip (its two block end-point colours). Night 2026-11-29 diagnostic. SoulsFormats (JKAnderson / soulsmods).
using SoulsFormats;
using var bxf = new BXF4Reader(args[0], args[1]);
foreach (var name in args.Skip(2))
{
    var h = bxf.Files.FirstOrDefault(f => Path.GetFileName(f.Name).StartsWith(name + ".", StringComparison.OrdinalIgnoreCase));
    if (h == null) { Console.WriteLine($"{name}\tNOT IN ARCHIVE"); continue; }
    var tpf = TPF.Read(bxf.ReadFile(h).ToArray());
    foreach (var t in tpf.Textures)
    {
        var d = t.Bytes; int height = BitConverter.ToInt32(d, 12), width = BitConverter.ToInt32(d, 16), mips = BitConverter.ToInt32(d, 28);
        string fourcc = System.Text.Encoding.ASCII.GetString(d, 84, 4); int dxgi = fourcc == "DX10" ? BitConverter.ToInt32(d, 128) : -1; int hdr = fourcc == "DX10" ? 148 : 128;
        bool bc1 = fourcc == "DXT1" || dxgi is 71 or 72, bc3 = fourcc == "DXT5" || dxgi is 77 or 78; string col = "";
        if (bc1 || bc3)
        {
            int o = d.Length - (bc1 ? 8 : 16) + (bc1 ? 0 : 8); ushort c0 = BitConverter.ToUInt16(d, o), c1 = BitConverter.ToUInt16(d, o + 2);
            (int, int, int) Rgb(ushort c) => (((c >> 11) & 31) * 255 / 31, ((c >> 5) & 63) * 255 / 63, (c & 31) * 255 / 31);
            col = $"smallest mip end colours rgb{Rgb(c0)} rgb{Rgb(c1)}";
        }
        Console.WriteLine($"{t.Name}\t{width}x{height}\tmips {mips}\tformat {fourcc}{(dxgi >= 0 ? " dxgi " + dxgi : "")}\ttpf fmt {t.Format}\t{d.Length} bytes\t{col}");
    }
}
