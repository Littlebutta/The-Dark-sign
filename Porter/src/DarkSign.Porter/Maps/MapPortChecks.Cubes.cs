using System.Buffers.Binary;
using System.Numerics;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for reading reflection cubes (<see cref="EnvironmentCube"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> CubeChecks()
    {
        yield return ("reflection cubes: faces, levels and light directions read back, float and BC6H", CubeRead);
        yield return ("reflection cubes: BC6H writing keeps light within a few percent, bright or dark", CubeBc6h);
        yield return ("reflection cubes: written in the host's shape, turned with the map and scaled", CubeWrite);
        yield return ("reflection cubes: a texture's name gives its environment point", CubePoints);
        yield return ("reflection cubes: every room gets the cube DS3's draw params name, on the light scale, in Stormveil's shape", CubesGiven);
    }

    /// <summary>A cube DDS (DX10 header) from each level's pixel data, written face by face.</summary>
    private static byte[] CubeDds(int dxgi, int size, int levels, Func<int, int, byte[]> face)
    {
        using var ms = new MemoryStream();
        ms.Write(MapEnvironment.TestDds(dxgi, new byte[16]).AsSpan(0, 148));
        for (int f = 0; f < 6; f++)
            for (int l = 0; l < levels; l++)
                ms.Write(face(f, l));
        var dds = ms.ToArray();
        void I(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(dds.AsSpan(at), v);
        I(12, size); I(16, size); I(28, levels); I(112, 0xFE00); I(136, 4);
        return dds;
    }

    private static void CubeRead()
    {
        // Light that grows towards +x, twice as much towards +y (up) and shrinks towards +z.
        var light = new Vector3(0.2f, 0.4f, -0.3f);
        const int size = 32, levels = 3;
        var floats = CubeDds(10, size, levels, (f, l) =>
        {
            int s = size >> l;
            var px = new byte[s * s * 8];
            for (int i = 0; i < s * s; i++)
            {
                float v = (l + 1) * (1 + Vector3.Dot(EnvironmentCube.Texel(f, i % s, i / s, s).Direction, light));
                for (int c = 0; c < 3; c++)
                    BinaryPrimitives.WriteHalfLittleEndian(px.AsSpan(i * 8 + c * 2), (Half)(v * (c + 1)));
            }
            return px;
        });
        var cube = EnvironmentCube.Read(floats, out var why);
        Expect(cube is not null, $"float cube not read: {why}");
        for (int l = 0; l < levels; l++)
        {
            var sum = cube!.Measure(l);
            Expect(Vector3.Distance(sum.Mean, new Vector3(1, 2, 3) * (l + 1)) < 0.02f * (l + 1), $"level {l} mean {sum.Mean}");
            var lean = new Vector3(sum.LeanX.X, sum.LeanY.X, sum.LeanZ.X) * 3 / (l + 1);
            Expect(Vector3.Distance(lean, light) < 0.01f, $"level {l} leans {lean}, not {light}");
        }

        // BC6H, one grey per face and level, down to levels smaller than a block.
        var bc6 = CubeDds(MapEnvironment.DxgiBc6hUf16, 8, 4, (f, l) =>
            [.. Enumerable.Repeat(MapEnvironment.Bc6hBlock(0.01f * (f + 1) * (l + 1)), l == 0 ? 4 : 1).SelectMany(b => b)]);
        cube = EnvironmentCube.Read(bc6, out why);
        Expect(cube is not null, $"BC6H cube not read: {why}");
        for (int f = 0; f < 6; f++)
            for (int l = 0; l < 4; l++)
            {
                var px = cube!.Face(f, l);
                float want = 0.01f * (f + 1) * (l + 1);
                Expect(px.Length == (8 >> l) * (8 >> l) && px.All(p => MathF.Abs(p.Y - want) < want * 0.03f), $"face {f} level {l}: {px[0].Y}, not {want}");
            }
        Expect(cube!.LevelNear(3) == 2 && cube.LevelNear(100) == 0, "the level near a size");

        Expect(EnvironmentCube.Read(MapEnvironment.TestDds(MapEnvironment.DxgiBc6hUf16, MapEnvironment.Bc6hBlock(1)), out why) is null && why.Contains("not a cube"), $"a flat texture read as a cube: {why}");
        Expect(EnvironmentCube.Read(bc6[..^16], out why) is null, "a cut-off cube is refused");
    }

    private static void CubeBc6h()
    {
        // Smooth light with a small bright lamp, at a lit room's level and at a dark one's, in a face the size of Elden Ring's.
        foreach (float level in new[] { 4f, 0.05f, 0.0004f })
        {
            const int size = 128;
            var px = new Vector3[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                float x = i % size / (float)size, y = i / size / (float)size;
                float lamp = 20 * MathF.Exp(-60 * ((x - 0.7f) * (x - 0.7f) + (y - 0.3f) * (y - 0.3f)));
                px[i] = new Vector3(0.3f + x + lamp, 0.4f + 0.6f * y + 0.7f * lamp, 0.8f - 0.5f * x + 0.3f * lamp) * level;
            }
            var back = new BCnEncoder.Decoder.BcDecoder().DecodeRawHdr(Bc6hEncoder.Encode(px, size), size, size, BCnEncoder.Shared.CompressionFormat.Bc6U);
            var errors = px.Select((p, i) => new[] { MathF.Abs(back[i].r / p.X - 1), MathF.Abs(back[i].g / p.Y - 1), MathF.Abs(back[i].b / p.Z - 1) }.Max()).Order().ToArray();
            Expect(errors.Average() < 0.015f && errors[^1] < 0.08f, $"at {level}: off by {errors.Average():0.000} on average, {errors[^1]:0.000} at worst");
        }
        var black = new BCnEncoder.Decoder.BcDecoder().DecodeRawHdr(Bc6hEncoder.Encode(new Vector3[16], 4), 4, 4, BCnEncoder.Shared.CompressionFormat.Bc6U);
        Expect(black.All(c => c is { r: 0, g: 0, b: 0 }), "black stays black");
    }

    private static void CubeWrite()
    {
        for (int f = 0; f < 6; f++)
        {
            var (d, _) = EnvironmentCube.Texel(f, 3, 5, 8);
            var (face, u, v) = EnvironmentCube.FaceOf(d);
            Expect(face == f && MathF.Abs(u - (2 * 3.5f / 8 - 1)) < 1e-5f && MathF.Abs(v - (2 * 5.5f / 8 - 1)) < 1e-5f, $"face {f} read back as {face} at {u}, {v}");
        }

        // A light towards +z and a little up, in a map turned 90 degrees: it must come from where the map's own +z now points.
        var light = new Vector3(0, 0.3f, 0.6f);
        byte[] Lit(int size, int levels) => CubeDds(10, size, levels, (f, l) =>
        {
            int s = size >> l;
            var px = new byte[s * s * 8];
            for (int i = 0; i < s * s; i++)
                for (int c = 0; c < 3; c++)
                    BinaryPrimitives.WriteHalfLittleEndian(px.AsSpan(i * 8 + c * 2), (Half)((l + 1) * (1 + Vector3.Dot(EnvironmentCube.Texel(f, i % s, i / s, s).Direction, light))));
            return px;
        });
        var host = CubeDds(MapEnvironment.DxgiBc6hUf16, 32, 6, (_, l) => new byte[Math.Max(1, (32 >> l) / 4) * Math.Max(1, (32 >> l) / 4) * 16]);
        foreach (int size in new[] { 16, 64 })
        {
            var cube = EnvironmentCube.Read(Lit(size, 3), out _)!;
            var written = cube.WriteAs(host, 90, new Vector3(0.5f, 0.25f, 0.1f), l => l);
            Expect(written.Length == host.Length && written.AsSpan(0, 148).SequenceEqual(host.AsSpan(0, 148)), "the host's header and size are kept");
            var result = EnvironmentCube.Read(written, out var why);
            Expect(result is { Size: 32, Levels: 6 }, $"written cube not read: {why}");
            var turned = Vector3.TransformNormal(light, Matrix4x4.CreateRotationY(MathF.PI / 2));
            for (int l = 0; l < 4; l++)
            {
                var sum = result!.Measure(l);
                float want = Math.Min(l, 2) + 1;
                Expect(Vector3.Distance(sum.Mean / want, new Vector3(0.5f, 0.25f, 0.1f)) < 0.02f, $"{size} px, level {l}: mean {sum.Mean}, not {want} scaled");
                var lean = new Vector3(sum.LeanX.X, sum.LeanY.X, sum.LeanZ.X) * 3 / sum.Mean.X;
                Expect(Vector3.Distance(lean, turned) < 0.05f, $"{size} px, level {l}: leans {lean}, not {turned}");
            }
        }
    }

    private static void CubesGiven()
    {
        // DS3's levels on Elden Ring's: ends together, DS3's last used level is 6.
        Expect(Enumerable.Range(0, 6).Select(l => MapReflections.SourceLevel(l, 6)).SequenceEqual([0, 1.3f, 2.6f, 3.9f, 5.2f, 6]), "levels of a 6-level cube");
        Expect(MapReflections.SourceLevel(4, 5) == 6 && MathF.Abs(MapReflections.SourceLevel(2, 5) - 3.25f) < 1e-5f, "levels of a 5-level cube");

        // One even light per level (1 to 8), so a written level shows which of DS3's it came from.
        EnvironmentCube Even(float light) => EnvironmentCube.Read(CubeDds(10, 128, 8, (_, l) =>
        {
            int s = 128 >> l;
            var px = new byte[s * s * 8];
            for (int i = 0; i < s * s * 4; i++)
                BinaryPrimitives.WriteHalfLittleEndian(px.AsSpan(i * 2), (Half)(light * (l + 1)));
            return px;
        }), out _)!;
        var (volumes, _, msb) = BuildAreas();
        volumes.Insert(0, MapBakedLight.Bake(SyntheticProbes(), 56));
        msb.Regions.EnvironmentMapPoints.Add(new SoulsFormats.MSBE.Region.EnvironmentMapPoint { Name = MapBakedLight.PointName, UnkT24 = 128, UnkT28 = 6 });
        var cubes = new Dictionary<int, EnvironmentCube> { [100] = Even(1), [200] = Even(10) };
        // Box 101 has no cube of its own: DS3 names 100's, at half strength.
        var rows = new Dictionary<int, (int, float)> { [100] = (100, 1), [101] = (100, 0.5f), [200] = (200, 1) };
        var line = MapReflections.Give(volumes, msb, AreaLayout(), cubes, rows, 0.4f, 0);
        var given = volumes.ToDictionary(v => v.Number, v => v.Reflection!);
        Expect(given.Values.All(r => r is not null) && given[100].Number == 100 && given[101].Number == 100 && given[200].Number == 200, line);
        float scale = 0.4f / MathF.PI;
        Expect(MathF.Abs(given[100].Scale - scale) < 1e-6f && MathF.Abs(given[101].Scale - scale / 2) < 1e-6f, $"on DS3's light scale over pi, times the box's own strength: {given[101].Scale}");
        var points = msb.Regions.EnvironmentMapPoints.ToDictionary(p => MapLightAreas.NumberOf(p.Name));
        Expect(points[101].Position == new Vector3(31, 1, 5) && points[101].UnkT24 == 64 && points[101].UnkT28 == 5, "the point stands where DS3 took the cube, and names its size");

        var host = MapEnvironment.TestDds(MapEnvironment.DxgiBc6hUf16, MapEnvironment.Bc6hBlock(0.5f));
        BinaryPrimitives.WriteInt32LittleEndian(host.AsSpan(112), 0xFE00);
        BinaryPrimitives.WriteInt32LittleEndian(host.AsSpan(136), 4);
        foreach (var (level, size) in new[] { ("high", 128), ("low", 64) })
        {
            var bnd = new SoulsFormats.BND4();
            SoulsFormats.TPF One(string name, byte[] dds, byte format) => new() { Textures = { new SoulsFormats.TPF.Texture(name, format, 0, dds, SoulsFormats.TPF.TPFPlatform.PC) } };
            foreach (var (name, dds, format) in new[] { ("m45_00_00_00_GIIV0000_00_W", HostVolumeDds(250, 230, 170, 50), (byte)102), ("m45_00_00_00_GILM0000_00_rem", host, (byte)115) })
                bnd.Files.Add(new SoulsFormats.BinderFile(SoulsFormats.Binder.FileFlags.Flag1, bnd.Files.Count, $@"N:\GR\data\INTERROOT_win64\map\m45_00_00_00\tex\Envmap\{level}\00\{name}.tpf", One(name, dds, format).Write()));
            MapBakedLight.AddTo(bnd, volumes, $"/map/m45/m45_00_00_00/m45_00_00_00_envmap_00_{level}_00.tpfbnd.dcx", MapId.Parse("m45_00_00_00"), MapId.Parse("m11_70_00_00"));
            var t = SoulsFormats.TPF.Read(bnd.Files.Single(f => f.Name.Contains("GILM0200")).Bytes).Textures[0];
            var cube = EnvironmentCube.Read(t.Bytes, out var why);
            Expect(cube is not null && cube.Size == size && cube.Levels == 5 && t.Mipmaps == 5, $"{level}: {why} {cube?.Size} px, {t.Mipmaps} levels");
            for (int l = 0; l < 5; l++)
            {
                float got = cube!.Measure(l).Mean.X, want = 10 * (MapReflections.SourceLevel(l, 5) + 1) * scale;
                Expect(MathF.Abs(got / want - 1) < 0.03f, $"{level} level {l}: {got}, not {want}");
            }
        }

        var entry = new byte[28];
        foreach (var (at, v) in new[] { (8, 0.1f), (12, 0.2f), (16, 0.3f), (20, 0.02f), (24, 1f) })
            BinaryPrimitives.WriteSingleLittleEndian(entry.AsSpan(at), v);
        entry[0] = 1;
        var off = MapReflections.NoLightRatio(entry);
        Expect(off[0] == 1 && off.AsSpan(8, 16).IndexOfAnyExcept((byte)0) < 0 && BinaryPrimitives.ReadSingleLittleEndian(off.AsSpan(24)) == 1, "only the light's four numbers go");

        Expect(MapReflections.Give(volumes, msb, AreaLayout(), new Dictionary<int, EnvironmentCube>(), rows, 0.4f, 0).Contains("no reflection cubes"), "a map without cubes keeps the even grey ones");
    }

    private static void CubePoints()
    {
        foreach (var (name, point) in new[]
                 {
                     ("m45_00_00_00_GILM0010_03_rem", 10), ("m40_00_00_00_giem0100_00_rem", 100), ("m30_01_GI_EnvM_104", 104),
                     ("m31_00_00_00_env", -1), ("systex_dummy", -1),
                 })
            Expect(MapCubeDiag.PointOf(name) == point, $"{name}: point {MapCubeDiag.PointOf(name)}, not {point}");
    }
}
