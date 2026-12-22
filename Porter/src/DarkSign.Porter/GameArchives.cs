using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.OpenSsl;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>One file inside a game's dvdbnd archives.</summary>
public sealed record ArchiveEntry(string Archive, string? Path, ulong Hash, BHD5.FileHeader Header);

/// <summary>
/// Read-only access to a game's packed archives (DataN.bhd/.bdt). Headers are RSA-decrypted in memory and file
/// data is read straight from the .bdt, so nothing in the game folder is ever written.
/// </summary>
public sealed class GameArchives : IDisposable
{
    private readonly Dictionary<ulong, ArchiveEntry> _byHash = [];
    private readonly Dictionary<string, SafeFileHandle> _bdts = new(StringComparer.OrdinalIgnoreCase);

    public PorterGame Game { get; }
    public string GameDir { get; }
    public IReadOnlyCollection<ArchiveEntry> Entries => _byHash.Values;

    private readonly List<string> _archives = [];

    /// <summary>
    /// The archives read, as file sizes and last-write times (each DataN.bhd and .bdt): any change to the game's files
    /// (an update, a repair, another install) changes it. Keys build cache entries made from many of the game's files
    /// (<see cref="Maps.MapTextures"/>' area binders) without reading them all to hash them.
    /// </summary>
    public string Stamp => _stamp ??= string.Join(";", _archives.Select(a =>
    {
        var bhd = new FileInfo(System.IO.Path.Combine(GameDir, a + ".bhd"));
        var bdt = new FileInfo(System.IO.Path.Combine(GameDir, a + ".bdt"));
        return $"{a}:{bhd.Length}:{bhd.LastWriteTimeUtc.Ticks}:{(bdt.Exists ? bdt.Length : -1)}:{(bdt.Exists ? bdt.LastWriteTimeUtc.Ticks : 0)}";
    }));
    private string? _stamp;

    private GameArchives(PorterGame game, string gameDir)
    {
        Game = game;
        GameDir = gameDir;
    }

    public static GameArchives Open(PorterGame game, string gameDir, ExternalData data)
    {
        var keys = ArchiveKeyStore.Load(data.UxmKeysFile(), game);
        var names = LoadDictionary(data.UxmDictionary(game), game);
        var archives = new GameArchives(game, gameDir);

        foreach (var archive in game.Archives)
        {
            var bhdPath = System.IO.Path.Combine(gameDir, archive + ".bhd");
            if (!File.Exists(bhdPath))
                continue;
            if (!keys.TryGetValue(archive, out var pem))
                throw new InvalidDataException($"No archive key for {game.ShortName} {archive}.");

            var bhd = BHD5.Read(DecryptRsa(File.ReadAllBytes(bhdPath), pem), game.ArchiveFormat);
            archives._archives.Add(archive);
            foreach (var file in bhd.Buckets.SelectMany(b => b))
            {
                names.TryGetValue(file.FileNameHash, out var path);
                archives._byHash[file.FileNameHash] = new ArchiveEntry(archive, path, file.FileNameHash, file);
            }
        }
        return archives;
    }

    public static ulong Hash(string path, PorterGame game)
    {
        var s = path.Trim().Replace('\\', '/').ToLowerInvariant();
        if (!s.StartsWith('/'))
            s = "/" + s;
        if (game.ArchiveFormat >= BHD5.Game.EldenRing)
            return s.Aggregate(0ul, (h, c) => h * 0x85ul + c);
        return s.Aggregate(0u, (h, c) => h * 37u + c);
    }

    public bool Contains(string path) => _byHash.ContainsKey(Hash(path, Game));

    /// <summary>The file's bytes as stored (still DCX-compressed where the game compresses it).</summary>
    public byte[] ReadRaw(string path)
    {
        if (!_byHash.TryGetValue(Hash(path, Game), out var entry))
            throw new FileNotFoundException($"{path} is not in the {Game.ShortName} archives.");
        return ReadRaw(entry);
    }

    // Each .bdt is opened once, read-only. Up to 1.0.1074 every read (seek, read and AES decryption with
    // SoulsFormats' shared AES object, BHD5.FileHeader.ReadFile) took one lock for all archives: in a warm port-maps
    // run threads waited 406 s for it in all (its holders 196 s), most of it while the maps' 16 threads read their
    // pieces. Reads are now positional (RandomAccess), so they need no shared file position, and each decrypts with
    // its own AES object: nothing but opening a .bdt is shared.
    private static readonly object OpenLock = new();

    /// <remarks>Safe to call from several threads.</remarks>
    public byte[] ReadRaw(ArchiveEntry entry)
    {
        SafeFileHandle? bdt;
        lock (OpenLock)
        {
            if (!_bdts.TryGetValue(entry.Archive, out bdt))
            {
                bdt = File.OpenHandle(System.IO.Path.Combine(GameDir, entry.Archive + ".bdt"), FileMode.Open, FileAccess.Read,
                    FileShare.Read, FileOptions.RandomAccess);
                _bdts[entry.Archive] = bdt;
            }
        }
        var bytes = ReadEntry(bdt, entry.Header);
        var size = entry.Header.UnpaddedFileSize;
        return size > 0 && size < bytes.Length ? bytes[..(int)size] : bytes;
    }

    /// <summary>
    /// What BHD5.FileHeader.ReadFile reads (the padded size from the file's offset, decrypted), from any thread: a
    /// positional read, and an AES object of its own (<see cref="Decrypt"/>).
    /// </summary>
    internal static byte[] ReadEntry(SafeFileHandle bdt, BHD5.FileHeader header)
    {
        var bytes = new byte[header.PaddedFileSize];
        // A short read at the end of the .bdt leaves zeros, as ReadFile's single FileStream read does.
        for (int done = 0; done < bytes.Length;)
        {
            int n = RandomAccess.Read(bdt, bytes.AsSpan(done), header.FileOffset + done);
            if (n <= 0)
                break;
            done += n;
        }
        if (header.AESKey is { } key)
            Decrypt(key, bytes);
        return bytes;
    }

    /// <summary>
    /// BHD5.AESKey.Decrypt with an AES object of the caller's own (that one shares a static object between threads):
    /// AES-128 in ECB mode without padding over each encrypted range, in place.
    /// </summary>
    internal static void Decrypt(BHD5.AESKey key, byte[] bytes)
    {
        using var aes = Aes.Create();
        aes.Mode = CipherMode.ECB;
        aes.Padding = PaddingMode.None;
        aes.KeySize = 128;
        using var decryptor = aes.CreateDecryptor(key.Key, new byte[16]);
        foreach (var range in key.Ranges.Where(r => r.StartOffset != -1 && r.EndOffset != -1 && r.StartOffset != r.EndOffset))
        {
            int start = (int)range.StartOffset;
            int count = (int)(range.EndOffset - range.StartOffset);
            decryptor.TransformBlock(bytes, start, count, bytes, start);
        }
    }

    /// <summary>The file's bytes with any DCX compression removed.</summary>
    public byte[] Read(string path)
    {
        var raw = ReadRaw(path);
        return DCX.Is(raw) ? DCX.Decompress(raw) : raw;
    }

    /// <summary>The file's bytes without DCX compression, plus the compression to use when writing it back.</summary>
    public (byte[] Bytes, DCX.CompressionInfo Compression) ReadWithCompression(string path) => SplitCompression(ReadRaw(path));

    /// <summary>
    /// A stored file as its plain bytes and the compression it was stored with: none (<see cref="DCX.Type.None"/>)
    /// for a file the game keeps uncompressed, such as a behaviour script (action\script\cXXXX.hks). DCX.Decompress
    /// throws "Unknown DCX format Unknown" on those: from 1.0.234 to 1.0.242 that failed every ported enemy on its
    /// template's script, so all of them fell back to Elden Ring bodies.
    /// </summary>
    public static (byte[] Bytes, DCX.CompressionInfo Compression) SplitCompression(byte[] raw)
    {
        if (!DCX.Is(raw))
            return (raw, new DCX.NoCompressionInfo());
        var bytes = DCX.Decompress(raw, out var compression);
        return (bytes, compression);
    }

    public void Dispose()
    {
        lock (OpenLock)
        {
            foreach (var s in _bdts.Values)
                s.Dispose();
            _bdts.Clear();
        }
    }

    private static Dictionary<ulong, string> LoadDictionary(string file, PorterGame game)
    {
        var map = new Dictionary<ulong, string>();
        foreach (var line in File.ReadLines(file))
        {
            var path = line.Trim();
            if (path.Length == 0 || path.StartsWith('#'))
                continue;
            map[Hash(path, game)] = path;
        }
        return map;
    }

    /// <summary>Raw RSA public-key decryption, block by block, as the game does for its archive headers.</summary>
    private static byte[] DecryptRsa(byte[] encrypted, string pem)
    {
        var key = (AsymmetricKeyParameter)new PemReader(new StringReader(pem)).ReadObject();
        var engine = new RsaEngine();
        engine.Init(false, key);

        int inSize = engine.GetInputBlockSize(), outSize = engine.GetOutputBlockSize();
        using var output = new MemoryStream();
        for (int offset = 0; offset < encrypted.Length; offset += inSize)
        {
            var block = engine.ProcessBlock(encrypted, offset, Math.Min(inSize, encrypted.Length - offset));
            output.Write(new byte[outSize - block.Length]);
            output.Write(block);
        }
        return output.ToArray();
    }
}
