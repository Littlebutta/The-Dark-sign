using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The texture files of an Elden Ring map area: map/mXX/common/mXX_0000 to mXX_0003 (.tpfbhd with the names and places,
/// .tpfbdt with the data). The game asks for all four for every map of the area (eldenring.exe 1.17.2, 0x2767e0 and
/// 0x2741a0: the four numbers are fixed in the program, each goes through the same call, one that isn't there is passed
/// over), as DS3 keeps its own maps' textures in up to four, and a texture is found by name in whichever holds it.
/// <para>
/// A place in the .tpfbhd is a 32-bit number: nothing past 4 GiB of one file can be named, and SoulsFormats writes such a
/// place without its upper bits and without a word. Up to the 24 Dec 2026 builds all of an area's textures went into
/// _0000. m38's (six maps) then passed 4 GiB and its last 341 entries pointed into other textures. The game waits for
/// ever for a texture it can't read, so the area's maps hung on their loading screen, and so did every map that loads one
/// of them beside it (Lothric Castle's first floor loads the Grand Archives).
/// </para>
/// <para>
/// _0000 is filled first, so an area that fits in one file is written as it always was; the rest goes into the next.
/// </para>
/// </summary>
public static class MapTextureFiles
{
    /// <summary>How many the game asks for.</summary>
    public const int Parts = 4;

    /// <summary>The end of what a .tpfbhd can point at.</summary>
    public const long MostBytes = 1L << 32;

    /// <summary>The .tpfbhd of an area's part, as an archive path.</summary>
    public static string Header(string areaFolder, int part) => $"/map/{areaFolder}/common/{areaFolder}_{part:D4}.tpfbhd";

    /// <summary>The data file beside a .tpfbhd.</summary>
    public static string DataOf(string header) => header[..^3] + "bdt";

    /// <summary>Every texture file an area can have, headers and data.</summary>
    public static IEnumerable<string> Paths(string areaFolder) =>
        Enumerable.Range(0, Parts).Select(n => Header(areaFolder, n)).SelectMany(h => new[] { h, DataOf(h) });

    /// <summary>
    /// How many of a binder's entries, in their order, go into each file: as many as its index can name, then on to the
    /// next. A texture and its low detail copy (the two entries <see cref="MapTextures.BuildBinder"/> writes for it) stay
    /// together.
    /// </summary>
    public static List<int> Share(IReadOnlyList<long> sizes)
    {
        const long header = 0x30;
        static long Padded(long size) => (size + 15) / 16 * 16;
        var counts = new List<int> { 0 };
        long used = header;
        for (int i = 0; i < sizes.Count; i += 2)
        {
            int entries = Math.Min(2, sizes.Count - i);
            long size = Padded(sizes[i]) + (entries > 1 ? Padded(sizes[i + 1]) : 0);
            if (used + size >= MostBytes && counts[^1] > 0)
            {
                counts.Add(0);
                used = header;
            }
            if (used + size >= MostBytes || counts.Count > Parts)
                throw new InvalidOperationException($"{sizes.Sum(Padded):N0} bytes of textures don't fit in the {Parts} files of {MostBytes:N0} the game reads for an area");
            counts[^1] += entries;
            used += size;
        }
        return counts;
    }

    /// <summary>
    /// Writes a binder's entries as an area's texture files, <paramref name="files"/> as <see cref="Paths"/> names them.
    /// The files after the last one needed are not written, and an earlier run's are deleted. Returns how many are.
    /// </summary>
    public static int Write(BXF4 whole, IReadOnlyList<string> files)
    {
        int next = 0, p = 0;
        foreach (int count in Share(whole.Files.Select(f => f.Bytes.LongLength).ToList()))
        {
            var part = new BXF4 { Version = whole.Version };
            foreach (var f in whole.Files.Skip(next).Take(count))
            {
                f.ID = part.Files.Count;
                part.Files.Add(f);
            }
            next += count;
            Directory.CreateDirectory(Path.GetDirectoryName(files[p * 2])!);
            part.Write(files[p * 2], files[p * 2 + 1]);
            p++;
        }
        foreach (var f in files.Skip(p * 2))
            File.Delete(f);
        return p;
    }

    /// <summary>One entry of a texture file: where it is and how long.</summary>
    public sealed record Entry(string Name, long Offset, long Size);

    /// <summary>What a texture file's index holds, and what is wrong with it ("" when nothing is).</summary>
    public sealed record Index(List<Entry> Entries, long DataBytes, string Problem);

    /// <summary>
    /// Reads a written texture file's index and tries every place it names: inside the data file, and the start of a
    /// compressed file there. Reads four bytes per texture, not the textures.
    /// </summary>
    public static Index Read(string header)
    {
        using var data = new FileStream(DataOf(header), FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
        List<Entry> entries;
        // The reader takes the data as a stream it leaves open.
        using (var reader = new BXF4Reader(header, data))
            entries = reader.Files.Select(f => new Entry(f.Name, f.DataOffset, f.CompressedSize)).ToList();
        var wrong = new List<string>();
        var start = new byte[4];
        foreach (var e in entries)
        {
            bool good = e.Offset >= 0 && e.Size >= 4 && e.Offset + e.Size <= data.Length;
            if (good)
            {
                data.Position = e.Offset;
                good = data.ReadAtLeast(start, 4, throwOnEndOfStream: false) == 4 && start.AsSpan().SequenceEqual("DCX\0"u8);
            }
            if (!good)
                wrong.Add(e.Name);
        }
        var problem = data.Length > MostBytes ? $"its data is {data.Length:N0} bytes, and its index reaches {MostBytes:N0}" : "";
        if (wrong.Count > 0)
            problem += (problem.Length > 0 ? "; " : "") + $"{wrong.Count} of {entries.Count} textures aren't where it says ({string.Join(", ", wrong.Take(6))}{(wrong.Count > 6 ? ", ..." : "")})";
        return new Index(entries, data.Length, problem);
    }

    /// <summary>Every split file of a mod folder (textures, icons, collisions: *bdt) longer than its index can reach.</summary>
    public static List<(string File, long Bytes)> TooLong(string modFolder) =>
        !Directory.Exists(modFolder) ? [] : new DirectoryInfo(modFolder).EnumerateFiles("*bdt", SearchOption.AllDirectories).Where(f => f.Length > MostBytes)
            .Select(f => (Path.GetRelativePath(modFolder, f.FullName), f.Length)).ToList();

    /// <summary>
    /// The true places of entries written one behind the other: SoulsFormats lost the bits above 4 GiB, so the count
    /// starts again wherever a place lies before the one ahead of it.
    /// </summary>
    public static List<Entry> TruePlaces(IEnumerable<Entry> entries)
    {
        var places = new List<Entry>();
        long added = 0, last = 0;
        foreach (var e in entries)
        {
            if (e.Offset + added < last)
                added += MostBytes;
            last = e.Offset + added;
            places.Add(e with { Offset = last });
        }
        return places;
    }

    /// <summary>
    /// "map-diag split-textures [area...]": repairs a finished build whose _0000 passed what its index can name, without a
    /// build, and checks every texture's place in each area's files. Returns the exit code.
    /// </summary>
    public static int Diag(PorterContext ctx, IReadOnlyList<string> args)
    {
        var areas = args.Count > 0 ? args.ToList() : MapSlots.All.Where(s => !s.Probe).Select(s => s.Er.AreaFolder).Distinct().Order(StringComparer.Ordinal).ToList();
        bool good = true;
        foreach (var area in areas)
        {
            var files = Paths(area).Select(p => ctx.ModPath(MapPorter.ModParts(p))).ToList();
            if (!File.Exists(files[0]) || !File.Exists(files[1]))
            {
                Console.WriteLine($"{area}: no texture file in the build");
                continue;
            }
            if (new FileInfo(files[1]).Length > MostBytes)
                Repair(files, line => Console.WriteLine($"{area}: {line}"));
            for (int p = 0; p < Parts; p++)
            {
                if (!File.Exists(files[p * 2]))
                    continue;
                var index = Read(files[p * 2]);
                good &= index.Problem.Length == 0;
                Console.WriteLine($"{area}: {Path.GetFileName(files[p * 2])}: {index.Entries.Count} entries, {index.DataBytes:N0} bytes, {(index.Problem.Length == 0 ? "every one where the index says" : "WRONG: " + index.Problem)}");
            }
        }
        return good ? 0 : 1;
    }

    /// <summary>
    /// Writes an area's files again from a _0000 whose index lost its upper bits (<see cref="TruePlaces"/>). The new
    /// files are written beside the old ones and only then take their names: the build's file is one with the build
    /// cache's (<see cref="BuildCache.GetOrMakeFiles"/>), which stays as it is. Every texture is read back from the new
    /// files and compared before that.
    /// </summary>
    public static void Repair(IReadOnlyList<string> files, Action<string> log)
    {
        var made = files.Select(f => f + ".new").ToList();
        try
        {
            var whole = new BXF4();
            using (var data = new FileStream(files[1], FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            {
                List<Entry> entries;
                using (var reader = new BXF4Reader(files[0], data))
                {
                    whole.Version = reader.Version;
                    entries = TruePlaces(reader.Files.Select(f => new Entry(f.Name, f.DataOffset, f.CompressedSize)));
                }
                log($"{entries.Count} entries, {data.Length:N0} bytes, {entries.Count(e => e.Offset >= MostBytes)} past what the index can name");
                foreach (var e in entries)
                {
                    var bytes = new byte[e.Size];
                    data.Position = e.Offset;
                    data.ReadExactly(bytes);
                    whole.Files.Add(new BinderFile { ID = whole.Files.Count, Name = e.Name, Bytes = bytes });
                }
            }
            int written = Write(whole, made), next = 0;
            for (int p = 0; p < written; p++)
                using (var back = new BXF4Reader(made[p * 2], made[p * 2 + 1]))
                    foreach (var f in back.Files)
                    {
                        var source = whole.Files[next++];
                        if (f.Name != source.Name || !back.ReadFile(f).AsSpan().SequenceEqual(source.Bytes))
                            throw new InvalidDataException($"{f.Name} doesn't read back from {Path.GetFileName(made[p * 2])}; the build is left as it was");
                    }
            if (next != whole.Files.Count)
                throw new InvalidDataException($"{next} of {whole.Files.Count} textures were written; the build is left as it was");
            for (int i = 0; i < files.Count; i++)
            {
                File.Delete(files[i]);
                if (i < written * 2)
                    File.Move(made[i], files[i]);
            }
            log($"written as {written} files, every texture read back the same");
        }
        finally
        {
            foreach (var f in made)
                File.Delete(f);
        }
    }
}
