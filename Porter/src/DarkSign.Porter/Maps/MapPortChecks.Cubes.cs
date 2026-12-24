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
