using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace DarkSign.Porter;

/// <summary>
/// A content-addressed cache of the build's slow, pure steps (compressing files, converting animations, re-encoding
/// textures), kept in Work\cache\build.
/// <para>
/// A step's result is filed under the SHA-256 of everything it is computed from: its input bytes, its settings and,
/// for steps whose code is the porter's own, a fingerprint of that code (<see cref="CodeFingerprint"/>). The same
/// inputs always give the same output, so a rebuild reads results the last build made instead of redoing them, and a
/// file that two parts of one build both write (the same DS3 texture in every Elden Ring area binder) is made once.
/// A change to any input, setting or fingerprinted code gives a new key: nothing stale is ever read back.
/// </para>
/// <para>
/// Why: a full content build took 87 minutes (1.0.1027), most of it compressing ~20 GB of output with Kraken and
/// converting 45,000 enemy animations, almost all of it identical from one build to the next (Devin, 2026-12-21:
/// "its taking almost 2 hours to rebuild and that makes testing very difficult").
/// </para>
/// <para>
/// Results are written to a temporary file and renamed into place, so a build that is killed never leaves a half
/// written entry; port-weapons and port-maps share the cache while they run side by side. Entries no build has used
/// for <see cref="KeepDays"/> days are deleted when port-maps starts (<see cref="Prune"/>).
/// DARKSIGN_BUILD_CACHE=off turns it off (every step is computed, nothing is read or written).
/// </para>
/// </summary>
public static class BuildCache
{
    /// <summary>Entries unused this long are deleted by <see cref="Prune"/>.</summary>
    public const int KeepDays = 21;

    /// <summary>Inputs smaller than this are cheaper to recompute than to look up (a file per entry).</summary>
    public const int MinInputBytes = 64 * 1024;

    private const uint Magic = 0x43425344; // "DSBC"

    private static string? _dir;
    private static readonly ConcurrentDictionary<string, Counter> Counters = new();

    private sealed class Counter
    {
        public long Hits, Made, HitBytes, MadeBytes, Failed;
    }

    /// <summary>Where the cache lives, or null when it is off.</summary>
    public static string? Dir => _dir;

    /// <summary>Opens the cache under the work folder (called once per porter run, from <see cref="PorterContext"/>).</summary>
    public static void Open(string workDir)
    {
        var setting = Environment.GetEnvironmentVariable("DARKSIGN_BUILD_CACHE");
        if (setting is not null && (setting.Equals("off", StringComparison.OrdinalIgnoreCase) || setting == "0"))
        {
            _dir = null;
            return;
        }
        try
        {
            var dir = Path.Combine(workDir, "cache", "build");
            Directory.CreateDirectory(dir);
            _dir = dir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"build cache: off, the folder can't be made ({ex.Message})");
            _dir = null;
        }
    }

    /// <summary>
    /// The result of <paramref name="make"/>, read from the cache when an earlier run (or an earlier call in this run)
    /// made it from the same key. <paramref name="key"/> feeds every input of the step into the hash.
    /// </summary>
    public static byte[] GetOrAdd(string kind, Action<IncrementalHash> key, Func<byte[]> make)
    {
        var dir = _dir;
        if (dir is null)
            return make();
        var counter = Counters.GetOrAdd(kind, _ => new Counter());
        string path;
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(kind + "\0"));
            key(hash);
            var hex = Convert.ToHexString(hash.GetHashAndReset());
            path = Path.Combine(dir, kind, hex[..2], hex + ".bin");
        }
        if (TryRead(path) is { } cached)
        {
            Interlocked.Increment(ref counter.Hits);
            Interlocked.Add(ref counter.HitBytes, cached.Length);
            return cached;
        }
        var made = make();
        Interlocked.Increment(ref counter.Made);
        Interlocked.Add(ref counter.MadeBytes, made.Length);
        if (!TryWrite(path, made))
            Interlocked.Increment(ref counter.Failed);
        return made;
    }

    /// <summary>Feeds a string into a key (length first, so "ab"+"c" and "a"+"bc" differ).</summary>
    public static void Add(this IncrementalHash hash, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        hash.AppendData(BitConverter.GetBytes(bytes.Length));
        hash.AppendData(bytes);
    }

    /// <summary>Feeds bytes into a key (length first).</summary>
    public static void Add(this IncrementalHash hash, ReadOnlySpan<byte> bytes)
    {
        hash.AppendData(BitConverter.GetBytes(bytes.Length));
        hash.AppendData(bytes);
    }

    private static byte[]? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            var file = File.ReadAllBytes(path);
            if (file.Length < 8 || BitConverter.ToUInt32(file, 0) != Magic || BitConverter.ToInt32(file, 4) != file.Length - 8)
                return null;   // not one of ours, or cut short: made again and overwritten
            // Used again: pruning goes by the time of last use (only touched once a day, to keep reads cheap).
            var info = new FileInfo(path);
            if (DateTime.UtcNow - info.LastWriteTimeUtc > TimeSpan.FromDays(1))
                try { info.LastWriteTimeUtc = DateTime.UtcNow; } catch (IOException) { }
            return file[8..];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool TryWrite(string path, byte[] data)
    {
        string? temp = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            temp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
            {
                stream.Write(BitConverter.GetBytes(Magic));
                stream.Write(BitConverter.GetBytes(data.Length));
                stream.Write(data);
            }
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another process wrote the same entry first, or the disk is full: the result is still returned.
            if (temp is not null)
                try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return false;
        }
    }

    /// <summary>One line per kind: entries read back and made this run, for the build log.</summary>
    public static string Summary()
    {
        if (_dir is null)
            return "build cache: off (DARKSIGN_BUILD_CACHE=off)";
        if (Counters.IsEmpty)
            return "build cache: not used";
        var parts = Counters.OrderBy(c => c.Key).Select(c =>
            $"{c.Key} {c.Value.Hits} read ({Gb(c.Value.HitBytes)}), {c.Value.Made} made ({Gb(c.Value.MadeBytes)})"
            + (c.Value.Failed > 0 ? $", {c.Value.Failed} not stored" : ""));
        return "build cache: " + string.Join("; ", parts) + $" (Work\\cache\\build)";
    }

    private static string Gb(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):F1} GB" : $"{bytes / (double)(1 << 20):F0} MB";

    /// <summary>Deletes entries no build has used for <see cref="KeepDays"/> days, and stray temporary files.</summary>
    public static string Prune()
    {
        if (_dir is null || !Directory.Exists(_dir))
            return "build cache: off";
        long kept = 0, removed = 0, freed = 0;
        var cutoff = DateTime.UtcNow - TimeSpan.FromDays(KeepDays);
        foreach (var file in new DirectoryInfo(_dir).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            try
            {
                bool stale = file.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                    ? file.LastWriteTimeUtc < DateTime.UtcNow - TimeSpan.FromHours(12)
                    : file.LastWriteTimeUtc < cutoff;
                if (stale)
                {
                    freed += file.Length;
                    file.Delete();
                    removed++;
                }
                else
                    kept += file.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return $"build cache: {Gb(kept)} kept, {removed} entries unused for {KeepDays} days removed ({Gb(freed)})";
    }

    /// <summary>
    /// A fingerprint of the code a cached step runs: the SHA-256 of the porter source files named by the
    /// "CacheFingerprint" assembly metadata items (see the .csproj); "AnimLibraries" is one digest of the source of the
    /// libraries built with the porter (SoulsFormats, HKLib). Changing any of those files gives every entry of that step
    /// a new key. Assembly IDs are no fingerprint for code built from source: the SDK stamps the commit into each build.
    /// </summary>
    public static string CodeFingerprint(string name) => Fingerprints.GetOrAdd(name, n =>
    {
        var attr = typeof(BuildCache).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "CacheFingerprint." + n);
        // No fingerprint compiled in (a build outside the .csproj): the whole porter's identity stands in, which
        // still never reads a stale entry, it only shares less between builds. The files' "name=hash" entries are
        // sorted: the order a file system lists them in is no part of the code.
        return attr?.Value is { } value
            ? string.Join(";", value.Split(';', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal))
            : typeof(BuildCache).Assembly.ManifestModule.ModuleVersionId.ToString();
    });

    private static readonly ConcurrentDictionary<string, string> Fingerprints = new();
}
