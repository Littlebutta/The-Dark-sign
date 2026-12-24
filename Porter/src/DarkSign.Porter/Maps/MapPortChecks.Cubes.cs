using System.Buffers.Binary;
using System.Numerics;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for reading reflection cubes (<see cref="EnvironmentCube"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> CubeChecks()
    {
        yield return ("reflection cubes: faces, levels and light directions read back, float and BC6H", CubeRead);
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
