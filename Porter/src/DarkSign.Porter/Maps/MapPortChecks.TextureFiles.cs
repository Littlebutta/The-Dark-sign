using SoulsFormats;

namespace DarkSign.Porter.Maps;

public static partial class MapPortChecks
{
    /// <summary>An area's textures over the files the game reads (<see cref="MapTextureFiles"/>), and the repair of a build with one file that is too long.</summary>
    private static void TextureFiles()
    {
        Expect(MapTextureFiles.Paths("m38").SequenceEqual(Enumerable.Range(0, 4).SelectMany(n => new[]
            { $"/map/m38/common/m38_000{n}.tpfbhd", $"/map/m38/common/m38_000{n}.tpfbdt" })), "an area's four texture files, headers and data");

        // Sizes alone: one file while they fit, then the next; a texture and its low copy stay together.
        Expect(MapTextureFiles.Share([]).SequenceEqual([0]) && MapTextureFiles.Share([100, 20, 50, 10]).SequenceEqual([4]), "textures that fit stay in one file");
        const long limit = MapTextureFiles.MostBytes;
        Expect(MapTextureFiles.Share([limit / 2, 16, limit / 2 - 0x30 - 48, 16]).SequenceEqual([4]), "a file is filled up to what its index can name");
        Expect(MapTextureFiles.Share([limit / 2, 16, limit / 2 - 0x30 - 32, 16]).SequenceEqual([2, 2]), "and no further");
        // The 24 Dec build's m38: 10,478 entries, 4,428,745,536 bytes.
        var m38 = MapTextureFiles.Share(Enumerable.Repeat(0, 5239).SelectMany(_ => new[] { 676_300L, 169_050L }).ToList());
        Expect(m38.Count == 2 && m38.Sum() == 10478 && m38.All(c => c % 2 == 0) && m38[0] > 10000, "an area over 4 GiB takes a second file: " + string.Join(" ", m38));
        foreach (var tooMuch in new[] { Enumerable.Repeat(20_000_000L, 1000).ToList(), [limit, 16] })
            try
            {
                MapTextureFiles.Share(tooMuch);
                throw new Exception("more than the game's files can hold was shared out");
            }
            catch (InvalidOperationException) { }

        // Places written without the bits above 4 GiB are found again.
        var places = MapTextureFiles.TruePlaces([new("a", 0x40, 10), new("b", 4_294_967_280, 32), new("c", 16, 8), new("d", 32, 16), new("e", 48, 4)]);
        Expect(places.Select(e => e.Offset).SequenceEqual([0x40, 4_294_967_280, 4_294_967_312, 4_294_967_328, 4_294_967_344]), "the lost bits of a place come back: " + string.Join(" ", places.Select(e => e.Offset)));

        var folder = Path.Combine(Path.GetTempPath(), $"darksign-texture-files-{Environment.ProcessId}");
        try
        {
            var deflate = new DCX.DcxDfltCompressionInfo(DCX.DfltCompressionPreset.DCX_DFLT_11000_44_9);
            BXF4 Whole() => MapTextures.BuildBinder(Enumerable.Range(0, 9).Select(i => new TPF.Texture($"m38_00_wall_{i}_a", 0, 0, ModelPort.SolidDxt1((ushort)(i * 500)), TPF.TPFPlatform.PC)), deflate);
            var files = MapTextureFiles.Paths("m38").Select(p => Path.Combine(folder, Path.GetFileName(p))).ToList();
            void Same(string what)
            {
                var index = MapTextureFiles.Read(files[0]);
                Expect(index.Problem == "" && index.Entries.Select(e => e.Name).SequenceEqual(Whole().Files.Select(f => f.Name)), $"{what}: every texture is where the index says ({index.Problem})");
                Expect(BXF4.Read(files[0], files[1]).Files.Zip(Whole().Files).All(x => x.First.Bytes.AsSpan().SequenceEqual(x.Second.Bytes)), $"{what}: the same textures");
                Expect(Directory.GetFiles(folder).Order().SequenceEqual(files.Take(2).Order()), $"{what}: one file for what fits in one, and no other left");
            }
            Directory.CreateDirectory(folder);
            foreach (var f in files.Skip(2))
                File.WriteAllText(f, "an earlier run's");
            Expect(MapTextureFiles.Write(Whole(), files) == 1, "nine small textures are one file");
            Same("written");
            Whole().Write(out var plain, out byte[] plainData);
            Expect(File.ReadAllBytes(files[0]).SequenceEqual(plain) && File.ReadAllBytes(files[1]).SequenceEqual(plainData), "an area that fits is written as it always was");
            MapTextureFiles.Repair(files, _ => { });
            Same("repaired");

            // A place that points somewhere else is found, and so is a data file cut short.
            var bytes = File.ReadAllBytes(files[0]);
            bytes[0x40 + 24] += 0x20;
            File.WriteAllBytes(files[0], bytes);
            Expect(MapTextureFiles.Read(files[0]).Problem.StartsWith("1 of 18 "), "a texture that isn't where the index says is found: " + MapTextureFiles.Read(files[0]).Problem);
            bytes[0x40 + 24] -= 0x20;
            File.WriteAllBytes(files[0], bytes);
            using (var cut = new FileStream(files[1], FileMode.Open))
                cut.SetLength(cut.Length - 40);
            Expect(MapTextureFiles.Read(files[0]).Problem.StartsWith("1 of 18 "), "a texture past the end of its file is found: " + MapTextureFiles.Read(files[0]).Problem);
            Expect(MapTextureFiles.TooLong(folder).Count == 0, "nothing here is over 4 GiB");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
