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
        if (_dir is null)
            return make();
        return GetOrAddAt(kind, KeyHex(kind, key), make);
    }

    // The entry's name: the SHA-256 of its kind and of everything the key feeds in.
    private static string KeyHex(string kind, Action<IncrementalHash> key)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(kind + "\0"));
        key(hash);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static byte[] GetOrAddAt(string kind, string hex, Func<byte[]> make)
    {
        var dir = _dir;
        if (dir is null)
            return make();
        var counter = Counters.GetOrAdd(kind, _ => new Counter());
        var path = Path.Combine(dir, kind, hex[..2], hex + ".bin");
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

    /// <summary>
    /// Small entries one step looks up together, kept as one file (Work\cache\build\bundle\NAME.bin) besides their
    /// own files: the enemy port reads about 290 animations and 100 template checks per character, and 62,000 files
    /// opened one by one cost far more than their 1.7 GB. A file not read since the last build waits for the disk and
    /// for the virus scanner on every open (about 3.5 ms on the build PC, 2026-12-22): cold, those reads were most of
    /// the enemy port's 230 s, warm the same port took 70 s.
    /// <para>
    /// An entry is found by the same key as <see cref="GetOrAdd"/> gives it, so a bundle only changes where an entry is
    /// read from: never what it holds. One not in the bundle is looked up (or made) as its own file and added. Saved
    /// once the step is done (<see cref="Save"/>), the bundle then holds exactly the entries this run used, so entries
    /// the step no longer asks for leave it, and the entries' own files, no longer read, go after <see cref="KeepDays"/>.
    /// A bundle is meant for one thread at a time (one character).
    /// </para>
    /// </summary>
    public sealed class Bundle
    {
        // The largest bundle written: past it the entries are only kept as their own files.
        private const long MaxBytes = 1L << 30;

        private readonly string? _path;
        private readonly Dictionary<string, byte[]> _loaded;
        private readonly Dictionary<string, byte[]> _used = new(StringComparer.Ordinal);
        private readonly object _gate = new();

        private Bundle(string? path, Dictionary<string, byte[]> loaded)
        {
            _path = path;
            _loaded = loaded;
        }

        /// <summary>Reads the bundle called <paramref name="name"/> (letters, digits, '-' and '_'), or starts an empty one.</summary>
        public static Bundle Open(string name)
        {
            if (_dir is null)
                return new Bundle(null, new Dictionary<string, byte[]>(StringComparer.Ordinal));
            if (name.Length == 0 || name.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_')))
                throw new ArgumentException($"bundle name \"{name}\": letters, digits, '-' and '_' only", nameof(name));
            var path = Path.Combine(_dir, "bundle", name + ".bin");
            var counter = Counters.GetOrAdd("bundle", _ => new Counter());
            var loaded = TryRead(path) is { } file && Unpack(file) is { } entries ? entries : null;
            if (loaded is not null)
            {
                Interlocked.Increment(ref counter.Hits);
                Interlocked.Add(ref counter.HitBytes, loaded.Values.Sum(v => (long)v.Length));
            }
            return new Bundle(path, loaded ?? new Dictionary<string, byte[]>(StringComparer.Ordinal));
        }

        /// <summary><see cref="BuildCache.GetOrAdd"/>, read from the bundle when it holds the entry.</summary>
        public byte[] GetOrAdd(string kind, Action<IncrementalHash> key, Func<byte[]> make)
        {
            if (_path is null)
                return BuildCache.GetOrAdd(kind, key, make);
            var hex = KeyHex(kind, key);
            byte[]? found;
            lock (_gate)
                found = _used.TryGetValue(hex, out var seen) ? seen : _loaded.GetValueOrDefault(hex);
            if (found is not null)
            {
                var counter = Counters.GetOrAdd(kind, _ => new Counter());
                Interlocked.Increment(ref counter.Hits);
                Interlocked.Add(ref counter.HitBytes, found.Length);
            }
            var value = found ?? GetOrAddAt(kind, hex, make);
            lock (_gate)
                _used[hex] = value;
            return value;
        }

        /// <summary>Writes the bundle with the entries used since it was opened, unless it already holds exactly those.</summary>
        public void Save()
        {
            if (_path is null)
                return;
            byte[] packed;
            lock (_gate)
            {
                if (_used.Count == _loaded.Count && _used.Keys.All(_loaded.ContainsKey))
                    return;
                if (_used.Values.Sum(v => (long)v.Length + 40) > MaxBytes)
                    return;
                packed = Pack(_used);
            }
            var counter = Counters.GetOrAdd("bundle", _ => new Counter());
            Interlocked.Increment(ref counter.Made);
            Interlocked.Add(ref counter.MadeBytes, packed.Length);
            if (!TryWrite(_path, packed))
                Interlocked.Increment(ref counter.Failed);
        }

        // Version 1: the entry count, then each entry's 32-byte key, length and bytes, in key order.
        internal static byte[] Pack(IReadOnlyDictionary<string, byte[]> entries)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write((byte)1);
            writer.Write(entries.Count);
            foreach (var (hex, value) in entries.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                writer.Write(Convert.FromHexString(hex));
                writer.Write(value.Length);
                writer.Write(value);
            }
            writer.Flush();
            return stream.ToArray();
        }

        // Null when the file is not a version 1 bundle or is cut short: the step then reads its entries one by one.
        internal static Dictionary<string, byte[]>? Unpack(byte[] file)
        {
            try
            {
                using var reader = new BinaryReader(new MemoryStream(file));
                if (reader.ReadByte() != 1)
                    return null;
                int count = reader.ReadInt32();
                var entries = new Dictionary<string, byte[]>(count, StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    var hex = Convert.ToHexString(reader.ReadBytes(32));
                    int length = reader.ReadInt32();
                    var value = reader.ReadBytes(length);
                    if (hex.Length != 64 || value.Length != length)
                        return null;
                    entries[hex] = value;
                }
                return reader.BaseStream.Position == file.Length ? entries : null;
            }
            catch (Exception ex) when (ex is EndOfStreamException or ArgumentException or IOException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Output files kept whole in the cache and hard-linked into the mod folder: <paramref name="outputs"/> come from the
    /// entry the key names when an earlier build made it, otherwise <paramref name="make"/> writes them (to the paths it
    /// is given, in a new entry) and they are linked from there. Returns what <paramref name="make"/> returned (the step's
    /// report), stored with the entry. A link costs no write and no space: the area texture binders are 12.7 GB that
    /// every build read from DS3, re-encoded and wrote again to a SATA disk (100-180 s of the maps job, and its peak of
    /// memory), the same bytes each time.
    /// <para>
    /// The mod folder's file and the entry are one file on disk. Nothing writes the mod's copy in place (full runs
    /// delete their outputs first, <see cref="Maps.MapPorter.CleanOutputs"/>), and an entry is read back only while its
    /// files have the size and last-write time stored with it: a file changed through either name is never linked
    /// again, the entry is made anew. Where links can't be made (another drive, a file system without them) the files
    /// are copied. One entry is kept per <paramref name="group"/> (the newest), so the cache holds at most one copy of
    /// each area's binders, the one the mod folder links to.
    /// </para>
    /// <para>
    /// <paramref name="make"/> may leave an output out (an area's second texture file, <see cref="Maps.MapTextureFiles"/>):
    /// the entry notes that, and the mod folder has no such file either.
    /// </para>
    /// </summary>
    public static string GetOrMakeFiles(string kind, string group, Action<IncrementalHash> key, IReadOnlyList<string> outputs,
        Func<IReadOnlyList<string>, string> make)
    {
        if (_dir is null)
            return make(outputs);
        return GetOrMakeFilesAt(_dir, kind, group, KeyHex(kind, key), outputs, make);
    }

    private const string FilesEntryName = "entry.txt";
    private const string FilesEntryHeader = "darksign build cache files 1";
    // In place of the size and time of an output the step didn't write.
    private const string LeftOut = "-";

    internal static string GetOrMakeFilesAt(string dir, string kind, string group, string hex, IReadOnlyList<string> outputs,
        Func<IReadOnlyList<string>, string> make)
    {
        var counter = Counters.GetOrAdd(kind, _ => new Counter());
        var names = outputs.Select(Path.GetFileName).ToList();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count || names.Any(string.IsNullOrEmpty))
            throw new ArgumentException("cached output files need distinct names", nameof(outputs));
        var kindDir = Path.Combine(dir, kind);
        var entry = Path.Combine(kindDir, $"{group}-{hex}");
        if (ReadFilesEntry(entry, names!) is { } stored)
        {
            if (LinkAll(entry, names!, outputs))
            {
                Interlocked.Increment(ref counter.Hits);
                Interlocked.Add(ref counter.HitBytes, names.Select(n => new FileInfo(Path.Combine(entry, n!))).Sum(f => f.Exists ? f.Length : 0));
                var marker = new FileInfo(Path.Combine(entry, FilesEntryName));
                if (DateTime.UtcNow - marker.LastWriteTimeUtc > TimeSpan.FromDays(1))
                    try { marker.LastWriteTimeUtc = DateTime.UtcNow; } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return stored;
            }
        }

        // Made in a folder of its own, then renamed into place: a build that is killed leaves no entry half written.
        var temp = Path.Combine(kindDir, $"{group}-{hex}.{Environment.ProcessId}-{Guid.NewGuid().ToString("N")[..8]}.tmp");
        string report;
        try
        {
            Directory.CreateDirectory(temp);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Interlocked.Increment(ref counter.Failed);
            return make(outputs);
        }
        var made = names.Select(n => Path.Combine(temp, n!)).ToList();
        try
        {
            report = make(made);
        }
        catch
        {
            TryDeleteFolder(temp);
            throw;
        }
        Interlocked.Increment(ref counter.Made);
        Interlocked.Add(ref counter.MadeBytes, made.Sum(f => File.Exists(f) ? new FileInfo(f).Length : 0));
        try
        {
            var lines = new List<string> { FilesEntryHeader };
            foreach (var f in made)
            {
                var info = new FileInfo(f);
                lines.Add(info.Exists ? $"{info.Name}\t{info.Length}\t{info.LastWriteTimeUtc.Ticks}" : $"{info.Name}\t{LeftOut}\t{LeftOut}");
            }
            lines.Add("");
            File.WriteAllText(Path.Combine(temp, FilesEntryName), string.Join("\n", lines) + report, new UTF8Encoding(false));
            // The older entries of this group go: the mod folder links to the new one from now on.
            foreach (var old in Directory.EnumerateDirectories(kindDir, group + "-*"))
                if (!old.Equals(temp, StringComparison.OrdinalIgnoreCase) && !old.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                    TryDeleteFolder(old);
            Directory.Move(temp, entry);
            if (LinkAll(entry, names!, outputs))
                return report;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        // Not stored (another process stored the same entry first, or the disk is full): the files still reach the mod.
        Interlocked.Increment(ref counter.Failed);
        var source = Directory.Exists(temp) ? temp : entry;
        for (int i = 0; i < outputs.Count; i++)
        {
            var from = Path.Combine(source, names[i]!);
            Directory.CreateDirectory(Path.GetDirectoryName(outputs[i])!);
            if (File.Exists(from))
                File.Copy(from, outputs[i], overwrite: true);
            else
                File.Delete(outputs[i]);
        }
        TryDeleteFolder(temp);
        return report;
    }

    // What an entry stored with its files, or null when it is missing, cut short or any of its files changed since.
    private static string? ReadFilesEntry(string entry, IReadOnlyList<string> names)
    {
        try
        {
            var marker = Path.Combine(entry, FilesEntryName);
            if (!File.Exists(marker))
                return null;
            var text = File.ReadAllText(marker);
            var lines = text.Split('\n');
            if (lines.Length < names.Count + 2 || lines[0] != FilesEntryHeader)
                return null;
            for (int i = 0; i < names.Count; i++)
            {
                var cols = lines[i + 1].Split('\t');
                if (cols.Length != 3 || !cols[0].Equals(names[i], StringComparison.OrdinalIgnoreCase))
                    return null;
                // The size and last-write time it was stored with: a write through the mod folder's link changes both
                // or at least the time, and that copy is never linked again.
                var info = new FileInfo(Path.Combine(entry, names[i]));
                if (cols[1] == LeftOut && !info.Exists)
                    continue;
                if (!info.Exists || info.Length.ToString() != cols[1] || info.LastWriteTimeUtc.Ticks.ToString() != cols[2])
                    return null;
            }
            // The report follows the header line and one line per file.
            var reportStart = 0;
            for (int i = 0; i < names.Count + 1; i++)
                reportStart = text.IndexOf('\n', reportStart) + 1;
            return reportStart > 0 ? text[reportStart..] : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Links (or copies) each of an entry's files to its output path, replacing a file already there.
    private static bool LinkAll(string entry, IReadOnlyList<string> names, IReadOnlyList<string> outputs)
    {
        try
        {
            for (int i = 0; i < outputs.Count; i++)
            {
                var from = Path.Combine(entry, names[i]);
                Directory.CreateDirectory(Path.GetDirectoryName(outputs[i])!);
                if (File.Exists(outputs[i]))
                    File.Delete(outputs[i]);
                // Left out by the step (ReadFilesEntry checked that this is so).
                if (!File.Exists(from))
                    continue;
                if (!OperatingSystem.IsWindows() || !CreateHardLink(outputs[i], from, IntPtr.Zero))
                    File.Copy(from, outputs[i]);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr securityAttributes);

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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
        // Whole-file entries (GetOrMakeFiles) go as a folder: by their marker's time of last use, or as a temporary
        // folder a killed build left. Their files are never touched, so file by file they would look unused.
        var fileEntries = new List<string>();
        foreach (var kindDir in Directory.EnumerateDirectories(_dir))
            foreach (var entry in Directory.EnumerateDirectories(kindDir))
            {
                var marker = Path.Combine(entry, FilesEntryName);
                bool temp = entry.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase);
                if (!temp && !File.Exists(marker))
                    continue;
                fileEntries.Add(entry + Path.DirectorySeparatorChar);
                try
                {
                    var size = new DirectoryInfo(entry).EnumerateFiles().Sum(f => f.Length);
                    var used = temp ? Directory.GetLastWriteTimeUtc(entry) : File.GetLastWriteTimeUtc(marker);
                    if (used < (temp ? DateTime.UtcNow - TimeSpan.FromHours(12) : cutoff))
                    {
                        Directory.Delete(entry, recursive: true);
                        freed += size;
                        removed++;
                    }
                    else
                        kept += size;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        foreach (var file in new DirectoryInfo(_dir).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (fileEntries.Any(e => file.FullName.StartsWith(e, StringComparison.OrdinalIgnoreCase)))
                continue;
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
