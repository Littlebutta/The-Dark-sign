using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How the porter compresses every file it writes (in place of SoulsFormats' DCX.Compress): Kraken at a faster
/// effort level, and through the build cache (<see cref="BuildCache"/>), so a file whose bytes didn't change since
/// the last build is never compressed again.
/// <para>
/// Effort: Elden Ring's files declare Kraken level 6 (Optimal2), which compressed the ported map textures at about
/// 33 MB/s on 16 threads. Level 4 (Normal) did the same textures at 259 MB/s, 8 times faster, for files 3% larger;
/// Oodle's decoder doesn't depend on the level (same decode speed, byte-identical round trip; benchmark of 300 m45
/// texture entries, Work\loop\tools\dcxbench, 2026-12-21). The DCX header still declares the level the file asked
/// for, so the game reads exactly the header its own files have. DARKSIGN_DCX_LEVEL=6 restores full effort.
/// </para>
/// <para>
/// Zstandard (the Elden Ring regulation): the game's own file declares level 21, which took 21 s on one core for the
/// mod's 74 MB regulation; level 9 took 0.2 s for a file 6% larger (3.02 MB against 2.85 MB), and zstd's decoder
/// doesn't depend on the level either (byte-identical round trip, Work\loop zbench, 2026-12-22). The header keeps the
/// declared level the same way.
/// </para>
/// </summary>
public static class DcxPack
{
    /// <summary>The Kraken level the build compresses at (1-9); higher asked-for levels come down to it.</summary>
    public static readonly byte KrakenLevel = ReadLevel();

    /// <summary>The zstd level the build compresses at; higher asked-for levels come down to it.</summary>
    public const byte ZstdLevel = 9;

    // The DCX_KRAK header's level byte: "DCX\0", 5 ints, "DCS\0", 2 sizes, "DCP\0", "KRAK", 0x20, then the level.
    // DCX_ZSTD has the same layout with "ZSTD" in place of "KRAK".
    private const int KrakLevelOffset = 0x30;

    private static byte ReadLevel()
    {
        var value = Environment.GetEnvironmentVariable("DARKSIGN_DCX_LEVEL");
        return byte.TryParse(value, out var level) && level is >= 1 and <= 9 ? level : (byte)4;
    }

    /// <summary>DCX.Compress, faster (see the class remarks) and cached; the result decompresses to <paramref name="data"/>.</summary>
    public static byte[] Compress(byte[] data, DCX.CompressionInfo compression)
    {
        switch (compression)
        {
            case DCX.DcxKrakCompressionInfo krak:
            {
                byte declared = krak.CompressionLevel;
                var used = declared > KrakenLevel ? new DCX.DcxKrakCompressionInfo(KrakenLevel, krak.OodleCompressorType) : krak;
                byte[] Make()
                {
                    var packed = DCX.Compress(data, used);
                    if (packed.Length > KrakLevelOffset && packed[KrakLevelOffset] != declared)
                        packed[KrakLevelOffset] = declared;
                    return packed;
                }
                if (data.Length < BuildCache.MinInputBytes)
                    return Make();
                return BuildCache.GetOrAdd("dcx", key =>
                {
                    key.Add($"krak|{declared}|{used.CompressionLevel}|{(int)used.OodleCompressorType}");
                    key.Add(data);
                }, Make);
            }
            case DCX.DcxDfltCompressionInfo dflt when data.Length >= BuildCache.MinInputBytes:
                return BuildCache.GetOrAdd("dcx", key =>
                {
                    key.Add($"dflt|{dflt.Unk04}|{dflt.Unk10}|{dflt.Unk14}|{dflt.Unk30}|{dflt.Unk38}");
                    key.Add(data);
                }, () => DCX.Compress(data, compression));
            case DCX.DcxZstdCompressionInfo zstd:
            {
                byte declared = zstd.CompressionLevel;
                var used = declared > ZstdLevel ? new DCX.DcxZstdCompressionInfo(ZstdLevel) : zstd;
                byte[] Make()
                {
                    var packed = DCX.Compress(data, used);
                    if (packed.Length > KrakLevelOffset && packed[KrakLevelOffset] != declared)
                        packed[KrakLevelOffset] = declared;
                    return packed;
                }
                if (data.Length < BuildCache.MinInputBytes)
                    return Make();
                return BuildCache.GetOrAdd("dcx", key =>
                {
                    key.Add($"zstd|{declared}|{used.CompressionLevel}");
                    key.Add(data);
                }, Make);
            }
            default:
                return DCX.Compress(data, compression);
        }
    }

    /// <summary>
    /// What <see cref="Compress"/> does with <paramref name="compression"/>, as text for a build cache key: the bytes it
    /// writes depend on nothing else (for a step that keeps already compressed files in the cache).
    /// </summary>
    public static string KeyText(DCX.CompressionInfo compression) => compression switch
    {
        DCX.DcxKrakCompressionInfo krak => $"krak|{krak.CompressionLevel}|{Math.Min(krak.CompressionLevel, KrakenLevel)}|{(int)krak.OodleCompressorType}",
        DCX.DcxDfltCompressionInfo dflt => $"dflt|{dflt.Unk04}|{dflt.Unk10}|{dflt.Unk14}|{dflt.Unk30}|{dflt.Unk38}",
        DCX.DcxZstdCompressionInfo zstd => $"zstd|{zstd.CompressionLevel}|{Math.Min(zstd.CompressionLevel, ZstdLevel)}",
        _ => compression.GetType().FullName ?? "?",
    };
}
