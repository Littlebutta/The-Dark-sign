using DarkSign.Porter.Havok;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// A map's collision binders. Both games keep a map's collision in split binders (h = high detail, used for
/// physics; l = low detail), one .hkx.dcx per collision model, named after the map and model
/// (h40_00_00_00_000100.hkx.dcx). Each DS3 file is converted with <see cref="CollisionPort"/>, using the host slot's
/// first vanilla collision as the template for Elden Ring-only settings, renamed to the host map and written into a
/// binder made from the host's own, which keeps its .compendium (the type information its binary files need).
/// </summary>
public static class MapCollisions
{
    /// <summary>Peak memory of converting a DS3 collision file to a binary tagfile, per byte of the file: the converted
    /// object graph alone (an estimate; an XML tagfile peaked at 1000 per byte).</summary>
    private const long BinaryBytesPerDs3Byte = 100;

    /// <param name="Empty">Model numbers whose DS3 file holds no collision at all (<see cref="EmptyCollisionException"/>)
    /// and that got nothing in its place.</param>
    /// <param name="Failed">DS3 files that hold collision but didn't convert.</param>
    /// <param name="Borrowed">Model numbers whose DS3 file here is empty and that were given the other binder's collision
    /// for the same model; they are in <paramref name="Ported"/> too.</param>
    public sealed record Result(string Summary, HashSet<string> Ported, HashSet<string>? Empty = null, int Failed = 0,
        HashSet<string>? Borrowed = null);

    // A collision part whose DS3 file for its model is an empty placeholder in one binder (h or l) and holds real
    // collision in the other gets the other binder's collision on its empty side: the same collision in h and l, as
    // JortPob writes every collision it makes. The Painted World has 28 such models (h45_00 502300, 502701, ...
    // 509900; read 2026-11-12). Up to 1.0.460 every one of those parts was left out of the map, so its enemies died
    // as the map loaded (Devin, 2026-11-19).

    /// <summary>The Elden Ring collision settings the last map's collision was converted with, for the object port.</summary>
    public static ErCollisionTemplate? LastTemplate { get; private set; }

    public static string Ds3BinderPath(MapId id, string kind) => $"/map/{id}/{kind}{id.Digits}.hkxbhd";
    public static string ErBinderPath(MapId id, string kind) => $"/map/{id.AreaFolder}/{id}/{kind}{id.Digits}.hkxbhd";

    public static Result Port(PorterContext ctx, GameArchives ds3, GameArchives er, MapId ds3Id, MapId erId, string kind,
        MapId? hostId = null)
    {
        var host0 = hostId ?? erId;
        var ported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var source = Ds3BinderPath(ds3Id, kind);
        if (!ds3.Contains(source))
            return new Result($"DS3 has no {ItemText.Leaf(source)}; skipped", ported);

        // The host binder of the same kind, else the high-detail one, gives the format and the template.
        var hostPath = ErBinderPath(host0, kind);
        if (!er.Contains(hostPath))
            hostPath = ErBinderPath(host0, "h");
        if (!er.Contains(hostPath))
            return new Result($"Elden Ring has no {ItemText.Leaf(hostPath)} to copy the format from; skipped", ported);
        var host = BXF4.Read(er.Read(hostPath), er.Read(hostPath[..^3] + "bdt"));
        var compendiumFile = host.Files.FirstOrDefault(f => f.Name.Contains(".compendium", StringComparison.OrdinalIgnoreCase));
        var compendium = compendiumFile is null ? null : MaybeDecompress(compendiumFile.Bytes);
        var templateFile = host.Files.FirstOrDefault(f => f.Name.EndsWith(".hkx.dcx", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"{hostPath} holds no .hkx.dcx");
        var hostHkx = DCX.Decompress(templateFile.Bytes, out var compression);
        // What every file's conversion here depends on besides its own bytes (see ConvertFile).
        string inputs;
        using (var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256))
        {
            hash.Add(hostHkx);
            hash.Add(compendium ?? []);
            inputs = $"template {Convert.ToHexString(hash.GetHashAndReset())}|{(compendium is null ? "no compendium" : "compendium")}|{DcxPack.KeyText(compression)}";
        }

        ErCollisionTemplate? template = null;
        var templateNote = "";
        try
        {
            template = ErCollisionTemplate.FromFile(hostHkx, compendium);
        }
        catch (Exception ex)
        {
            templateNote = $"; host template unreadable ({ex.Message}), defaults used";
        }
        templateNote = template is null && templateNote.Length == 0 ? "; no host template body, defaults used" : templateNote;
        if (template is not null)
            LastTemplate = template;

        var folder = templateFile.Name[..^ItemText.Leaf(templateFile.Name).Length]
            .Replace(host0.ToString(), erId.ToString(), StringComparison.OrdinalIgnoreCase);
        var output = new BXF4
        {
            Version = host.Version, Format = host.Format, BigEndian = host.BigEndian, BitBigEndian = host.BitBigEndian,
            Unicode = host.Unicode, Extended = host.Extended, Unk04 = host.Unk04, Unk05 = host.Unk05,
        };
        if (compendiumFile is not null)
            output.Files.Add(compendiumFile);
        var nextId = output.Files.Count == 0 ? 0 : output.Files.Max(f => f.ID) + 1;

        var ds3Binder = BXF4.Read(ds3.Read(source), ds3.Read(source[..^3] + "bdt"));
        // The other binder (l for h, h for l), read only if a file here is an empty placeholder.
        var otherSource = Ds3BinderPath(ds3Id, kind == "h" ? "l" : "h");
        int triangles = 0;
        var failed = new List<string>();
        var emptyModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Each collision file converts on its own thread; they're added in DS3's order, so every build is the same.
        var files = ds3Binder.Files.Where(f => f.Name.EndsWith(".hkx.dcx", StringComparison.OrdinalIgnoreCase)).ToList();
        var results = new (byte[]? Bytes, int Triangles, string? Error, long Written)[files.Count];
        var empty = new bool[files.Count];
        // Serializing is the slow part and HKLib can only do it on every core once its caches are warm (see
        // CollisionPort.WarmUp). Big files go first, so the end of the stage isn't one core finishing a large file
        // alone, and the memory budget keeps the XML of the files in flight (about 800 times the DS3 file's size)
        // within a share of the PC's memory.
        var warmNote = CollisionPort.WarmUp(template, xml: false, keepSimdTree: false);
        var cachesBefore = HavokCaches.Count;
        var order = Enumerable.Range(0, files.Count).OrderByDescending(i => files[i].Bytes.Length).ToList();
        var budget = MemoryBudget.Share();
        Parallel.ForEach(order, Parallelism.Options, i =>
        {
            try
            {
                var file = ConvertFile(files[i].Bytes, template, inputs, compression, budget);
                results[i] = (file.Packed, file.Triangles, null, file.Written);
            }
            catch (EmptyCollisionException ex)
            {
                empty[i] = true;
                results[i] = (null, 0, ex.Message, 0);
            }
            catch (Exception ex)
            {
                results[i] = (null, 0, ex.Message, 0);
            }
        });
        // DS3 files that are empty placeholders here take the same model's collision from the other binder, so the part
        // keeps the ground DS3 gives it there. Few files (28 on the Painted World), on every core.
        var borrowed = new bool[files.Count];
        var emptyIndices = Enumerable.Range(0, files.Count).Where(i => empty[i]).ToList();
        if (emptyIndices.Count > 0 && ds3.Contains(otherSource))
        {
            var other = BXF4.Read(ds3.Read(otherSource), ds3.Read(otherSource[..^3] + "bdt"));
            var byModel = new Dictionary<string, BinderFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in other.Files.Where(f => f.Name.EndsWith(".hkx.dcx", StringComparison.OrdinalIgnoreCase)))
                byModel.TryAdd(ModelNumberOf(ItemText.Leaf(f.Name)), f);
            Parallel.ForEach(emptyIndices, Parallelism.Options, i =>
            {
                if (!byModel.TryGetValue(ModelNumberOf(ItemText.Leaf(files[i].Name)), out var otherFile))
                    return;
                try
                {
                    var file = ConvertFile(otherFile.Bytes, template, inputs, compression, budget);
                    results[i] = (file.Packed, file.Triangles, null, file.Written);
                    borrowed[i] = true;
                    empty[i] = false;
                }
                catch (Exception)
                {
                    // Empty in both binders (or the other one didn't convert either): nothing to give it.
                }
            });
        }
        var borrowedModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // A cache that grew while files serialized on every core means a type the warm-up missed: the files still
        // read back and compared, but the race is possible, so say so.
        var cachesAfter = HavokCaches.Count;
        if (warmNote is not null && cachesAfter != cachesBefore)
            Console.WriteLine($"collision: WARN HKLib cached {cachesAfter - cachesBefore} more types while converting {ItemText.Leaf(source)} in parallel; "
                              + "the warm-up (CollisionPort.WarmUp) misses a type; report it if a map's collision misbehaves.");
        for (int i = 0; i < files.Count; i++)
        {
            var leaf = ItemText.Leaf(files[i].Name);
            if (results[i].Bytes is not { } bytes)
            {
                if (empty[i])
                    emptyModels.Add(ModelNumberOf(leaf));
                else
                    failed.Add($"{leaf} ({results[i].Error})");
                continue;
            }
            var name = leaf.Replace(ds3Id.Digits, erId.Digits, StringComparison.OrdinalIgnoreCase);
            output.Files.Add(new BinderFile(templateFile.Flags, nextId++, folder + name, bytes));
            ported.Add(ModelNumberOf(leaf));
            if (borrowed[i])
                borrowedModels.Add(ModelNumberOf(leaf));
            triangles += results[i].Triangles;
        }

        var target = ErBinderPath(erId, kind);
        output.Write(ctx.ModPath(MapPorter.ModParts(target)), ctx.ModPath(MapPorter.ModParts(target[..^3] + "bdt")));
        var summary = $"{ported.Count} files, {triangles} triangles into {ItemText.Leaf(target)}"
                      + $" (binary tagfiles, {(warmNote is null ? "serialized one at a time" : $"on {Parallelism.Threads} threads")}){templateNote}";
        // The size the game reads: a binary tagfile is about its DS3 file's size, an XML one some 55 times it.
        var written = results.Where(r => r.Bytes is not null).Select(r => r.Written).ToList();
        if (written.Count > 0)
            summary += $"; {written.Sum() / 1048576.0:F0} MB for the game to read, the largest file {written.Max() / 1048576.0:F0} MB";
        if (borrowedModels.Count > 0)
            summary += $"; {borrowedModels.Count} empty in DS3's {kind} binder given the same model's collision from DS3's {(kind == "h" ? "l" : "h")} binder"
                       + $" (the part keeps its ground): {string.Join(", ", borrowedModels.Order().Take(8))}{(borrowedModels.Count > 8 ? ", ..." : "")}";
        if (emptyModels.Count > 0)
            summary += $"; {emptyModels.Count} empty in DS3 (no collision in the file, nothing to convert): {string.Join(", ", emptyModels.Order().Take(8))}{(emptyModels.Count > 8 ? ", ..." : "")}";
        if (failed.Count > 0)
            summary += $"; {failed.Count} failed: {string.Join("; ", failed.Take(5))}{(failed.Count > 5 ? "; ..." : "")}";
        return new Result(summary, ported, emptyModels, failed.Count, borrowedModels);
    }

    /// <summary>
    /// One DS3 collision file (as stored, DCX) converted (<see cref="CollisionPort.Convert(byte[], ErCollisionTemplate?, bool, bool)"/>)
    /// and packed for Elden Ring, with its triangle count and unpacked size. Converting is nearly all of a map's
    /// collision time, and it runs while the map holds the shared turn, so every map after it waits (MapTurns). A file
    /// gives the same result for the same inputs, so the result is kept in the build cache under the DS3 file's bytes,
    /// <paramref name="inputs"/> (the host template, its compendium, the compression) and the code that converts it
    /// ("Collision": CollisionPort, CollisionHulls, HitMaterials, the HKLib hooks, Smithbox's HKX2 reader; "AnimLibraries": HKLib
    /// and SoulsFormats). An empty DS3 file throws <see cref="EmptyCollisionException"/> every time (nothing is kept).
    /// </summary>
    internal static (byte[] Packed, int Triangles, long Written) ConvertFile(byte[] ds3File, ErCollisionTemplate? template, string inputs,
        DCX.CompressionInfo compression, MemoryBudget budget)
    {
        byte[] Make()
        {
            var raw = DCX.Decompress(ds3File);
            using var _ = budget.Take(raw.LongLength * BinaryBytesPerDs3Byte);
            var result = CollisionPort.Convert(raw, template, xml: false, keepSimdTree: false);
            return PackResult(DcxPack.Compress(result.Bytes, compression), result.Triangles, result.Bytes.LongLength);
        }
        var packed = BuildCache.GetOrAdd("collision", key =>
        {
            key.Add(BuildCache.CodeFingerprint("Collision"));
            key.Add(BuildCache.CodeFingerprint("AnimLibraries"));
            key.Add(inputs);
            key.Add("binary tagfile, no SIMD tree");
            key.Add(ds3File);
        }, Make);
        return UnpackResult(packed);
    }

    // A converted file in the cache: triangles (4 bytes), unpacked size (8 bytes), then the packed file.
    internal static byte[] PackResult(byte[] packed, int triangles, long written)
    {
        var bytes = new byte[12 + packed.Length];
        BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), triangles);
        BitConverter.TryWriteBytes(bytes.AsSpan(4, 8), written);
        packed.CopyTo(bytes, 12);
        return bytes;
    }

    internal static (byte[] Packed, int Triangles, long Written) UnpackResult(byte[] bytes)
    {
        if (bytes.Length < 12)
            throw new InvalidDataException("collision cache entry cut short");
        return (bytes[12..], BitConverter.ToInt32(bytes, 0), BitConverter.ToInt64(bytes, 4));
    }

    // "h40_00_00_00_000100.hkx.dcx" -> "000100"
    public static string ModelNumberOf(string leaf)
    {
        var stem = leaf;
        var dot = stem.IndexOf('.');
        if (dot >= 0)
            stem = stem[..dot];
        var underscore = stem.LastIndexOf('_');
        return underscore >= 0 ? stem[(underscore + 1)..] : MapPorter.ModelNumber(stem);
    }

    private static byte[] MaybeDecompress(byte[] bytes) => DCX.Is(bytes) ? DCX.Decompress(bytes) : bytes;
}
