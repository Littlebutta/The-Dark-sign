using System.Text;
using BCnEncoder.Decoder;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using BCnEncoder.Shared.ImageFiles;

namespace DarkSign.Porter;

/// <summary>
/// Reading and writing DDS block-compressed textures as pixels. What a DS3 surface's maps become in Elden Ring is
/// <see cref="Ds3Surface"/>; it is kept apart so a change there doesn't empty the build cache of every encoded texture.
/// </summary>
public static class WeaponTextures
{
    internal static (ColorRgba32[] Pixels, int Width, int Height) Decode(byte[] ddsBytes)
    {
        using var ms = new MemoryStream(ddsBytes);
        var dds = DdsFile.Load(ms);
        var pixels = new BcDecoder().Decode(dds);
        return (pixels, (int)dds.header.dwWidth, (int)dds.header.dwHeight);
    }

    /// <summary>Every mip level of a DDS file, decoded, largest first.</summary>
    internal static List<(ColorRgba32[] Pixels, int Width, int Height)> DecodeLevels(byte[] ddsBytes)
    {
        using var ms = new MemoryStream(ddsBytes);
        var dds = DdsFile.Load(ms);
        int width = (int)dds.header.dwWidth, height = (int)dds.header.dwHeight;
        return [.. new BcDecoder().DecodeAllMipMaps(dds).Select((pixels, i) => (pixels, Math.Max(1, width >> i), Math.Max(1, height >> i)))];
    }

    /// <summary>The block format to write a rewritten albedo in, and its DXGI number, from the original.</summary>
    internal static (CompressionFormat Format, int Dxgi)? AlbedoFormat(byte[] dds)
    {
        if (dds.Length < 128)
            return null;
        var fourCc = Encoding.ASCII.GetString(dds, 84, 4);
        int dxgi = fourCc == "DX10" && dds.Length >= 148 ? BitConverter.ToInt32(dds, 128) : 0;
        return (fourCc, dxgi) switch
        {
            ("DXT1", _) => (CompressionFormat.Bc1, 71),
            ("DXT5", _) => (CompressionFormat.Bc3, 77),
            ("DX10", 71 or 72) => (CompressionFormat.Bc1, dxgi),
            ("DX10", 77 or 78) => (CompressionFormat.Bc3, dxgi),
            ("DX10", 98 or 99) => (CompressionFormat.Bc7, dxgi),
            _ => null, // anything else is left as DS3 made it
        };
    }

    /// <summary>A DX10 DDS with a full mip chain, from RGBA32 pixels.</summary>
    /// <remarks>Large textures come from the build cache (<see cref="BuildCache"/>) when the same pixels were encoded the
    /// same way before: BCnEncoder's BC7 is slow, and the map port re-encodes hundreds of DS3 normal maps per build
    /// (<see cref="Maps.MapTextures.OpaqueNormal"/>) whose pixels never change.</remarks>
    public static byte[] Encode(byte[] rgba, int width, int height, CompressionFormat format, int dxgi)
    {
        if (rgba.Length < BuildCache.MinInputBytes)
            return EncodeUncached(rgba, width, height, format, dxgi);
        return BuildCache.GetOrAdd("texture", key =>
        {
            key.Add(BuildCache.CodeFingerprint("Texture"));
            key.Add(typeof(BcEncoder).Assembly.ManifestModule.ModuleVersionId.ToString());
            key.Add($"{width}x{height}|{format}|{dxgi}");
            key.Add(rgba);
        }, () => EncodeUncached(rgba, width, height, format, dxgi));
    }

    private static byte[] EncodeUncached(byte[] rgba, int width, int height, CompressionFormat format, int dxgi)
    {
        var encoder = new BcEncoder(format);
        encoder.OutputOptions.GenerateMipMaps = true;
        encoder.OutputOptions.Quality = format == CompressionFormat.Bc7 ? CompressionQuality.Fast : CompressionQuality.Balanced;
        int mips = encoder.CalculateNumberOfMipLevels(width, height);
        using var data = new MemoryStream();
        for (int level = 0; level < mips; level++)
            data.Write(encoder.EncodeToRawBytes(rgba, width, height, PixelFormat.Rgba32, level, out _, out _));
        return Dds(width, height, mips, dxgi, data.ToArray());
    }

    /// <summary>A DX10 DDS from mip levels made by the caller (RGBA32 pixels, largest first), cached the same way.</summary>
    public static byte[] Encode(IReadOnlyList<(byte[] Rgba, int Width, int Height)> levels, CompressionFormat format, int dxgi)
    {
        var (rgba, width, height) = levels[0];
        byte[] Make()
        {
            var encoder = new BcEncoder(format);
            encoder.OutputOptions.Quality = format == CompressionFormat.Bc7 ? CompressionQuality.Fast : CompressionQuality.Balanced;
            using var data = new MemoryStream();
            foreach (var level in levels)
                data.Write(encoder.EncodeToRawBytes(level.Rgba, level.Width, level.Height, PixelFormat.Rgba32, 0, out _, out _));
            return Dds(width, height, levels.Count, dxgi, data.ToArray());
        }
        if (rgba.Length < BuildCache.MinInputBytes)
            return Make();
        return BuildCache.GetOrAdd("texture", key =>
        {
            key.Add(BuildCache.CodeFingerprint("Texture"));
            key.Add(typeof(BcEncoder).Assembly.ManifestModule.ModuleVersionId.ToString());
            key.Add($"{width}x{height}|{format}|{dxgi}|{levels.Count} levels");
            foreach (var level in levels)
                key.Add(level.Rgba);
        }, Make);
    }

    private static byte[] Dds(int width, int height, int mips, int dxgi, byte[] data)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes("DDS "));
        w.Write(124);                                          // header size
        w.Write(0x1 | 0x2 | 0x4 | 0x1000 | 0x20000 | 0x80000); // caps | height | width | pixelformat | mipcount | linearsize
        w.Write(height); w.Write(width);
        w.Write(data.Length);                                  // linear size
        w.Write(0); w.Write(mips);                             // depth, mip count
        for (int i = 0; i < 11; i++) w.Write(0);
        w.Write(32); w.Write(0x4);                             // pixel format: size, FOURCC
        w.Write(Encoding.ASCII.GetBytes("DX10"));
        for (int i = 0; i < 5; i++) w.Write(0);
        w.Write(0x1000 | (mips > 1 ? 0x400008 : 0));           // caps: texture (| mipmap | complex)
        for (int i = 0; i < 4; i++) w.Write(0);
        w.Write(dxgi);
        w.Write(3);                                            // D3D10_RESOURCE_DIMENSION_TEXTURE2D
        w.Write(0); w.Write(1); w.Write(0);                    // misc, array size, misc2
        w.Write(data);
        return ms.ToArray();
    }
}
