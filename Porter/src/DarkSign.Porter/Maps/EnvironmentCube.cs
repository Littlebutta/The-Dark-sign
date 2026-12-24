using System.Buffers.Binary;
using System.Numerics;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;

namespace DarkSign.Porter.Maps;

/// <summary>
/// A reflection cube read from a DDS file: six faces (+X, -X, +Y, -Y, +Z, -Z, each with its mip levels in turn, as
/// Direct3D stores a cube) of HDR light. Elden Ring's (GILM..._rem) are BC6H, 256 or 128 texels wide with 6 levels.
/// </summary>
public sealed class EnvironmentCube
{
    private const int Dxgi16F = 10, Dxgi11F = 26, DxgiBc6hSf16 = 96;

    private readonly byte[] _dds;
    private readonly int[] _levelOffsets;
    private readonly int _faceBytes;

    public int Size { get; }
    public int Levels { get; }
    public int Dxgi { get; }
    /// <summary>Where the pixel data starts: the header before it can be kept for a cube of the same shape.</summary>
    public int Offset { get; }

    private EnvironmentCube(byte[] dds, int offset, int dxgi, int size, int levels)
    {
        (_dds, Offset, Dxgi, Size, Levels) = (dds, offset, dxgi, size, levels);
        _levelOffsets = new int[levels];
        for (int l = 0; l < levels; l++)
        {
            _levelOffsets[l] = _faceBytes;
            _faceBytes += LevelBytes(dxgi, SizeOf(l));
        }
    }

    public int SizeOf(int level) => Math.Max(1, Size >> level);

    private static int LevelBytes(int dxgi, int size) => dxgi switch
    {
        MapEnvironment.DxgiBc6hUf16 or DxgiBc6hSf16 => (size + 3) / 4 * ((size + 3) / 4) * 16,
        Dxgi16F => size * size * 8,
        Dxgi11F => size * size * 4,
        _ => 0,
    };

    /// <summary>The cube in <paramref name="dds"/>, or null with the reason: not a cube, an unread format, or data missing.</summary>
    public static EnvironmentCube? Read(byte[] dds, out string why)
    {
        var (offset, dxgi) = MapEnvironment.Layout(dds);
        if (offset < 0)
            return Fail("not a DDS", out why);
        int h = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(12)), w = BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(16));
        int levels = Math.Max(1, BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(28)));
        bool cube = (BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(112)) & 0x200) != 0
                    || (offset == 148 && (BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(136)) & 0x4) != 0);
        // Files without the DX10 header name their format by its old Direct3D 9 number (113 = 16-bit floats).
        if (offset == 128 && BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(84)) == 113)
            dxgi = Dxgi16F;
        if (!cube || w != h)
            return Fail($"{w} x {h}, not a cube", out why);
        if (LevelBytes(dxgi, 4) == 0)
            return Fail($"{w} x {h} cube in format {dxgi} (code {BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(84)):X8}), not read", out why);
        var result = new EnvironmentCube(dds, offset, dxgi, w, levels);
        if (dds.Length - offset < result._faceBytes * 6)
            return Fail($"{w} x {h} cube with {dds.Length - offset} of {result._faceBytes * 6} bytes", out why);
        why = "";
        return result;

        static EnvironmentCube? Fail(string reason, out string why)
        {
            why = reason;
            return null;
        }
    }

    /// <summary>One level of one face as linear light, rows from the top.</summary>
    public Vector3[] Face(int face, int level)
    {
        int size = SizeOf(level);
        var data = _dds.AsSpan(Offset + face * _faceBytes + _levelOffsets[level], LevelBytes(Dxgi, size));
        var px = new Vector3[size * size];
        switch (Dxgi)
        {
            case Dxgi16F:
                for (int i = 0; i < px.Length; i++)
                    px[i] = new Vector3((float)BinaryPrimitives.ReadHalfLittleEndian(data[(i * 8)..]),
                        (float)BinaryPrimitives.ReadHalfLittleEndian(data[(i * 8 + 2)..]), (float)BinaryPrimitives.ReadHalfLittleEndian(data[(i * 8 + 4)..]));
                break;
            case Dxgi11F:
                for (int i = 0; i < px.Length; i++)
                    px[i] = Unpack11(BinaryPrimitives.ReadUInt32LittleEndian(data[(i * 4)..]));
                break;
            default:
                var format = Dxgi == DxgiBc6hSf16 ? CompressionFormat.Bc6S : CompressionFormat.Bc6U;
                var decoded = new BcDecoder().DecodeRawHdr(data.ToArray(), size, size, format);
                for (int i = 0; i < px.Length; i++)
                    px[i] = new Vector3(decoded[i].r, decoded[i].g, decoded[i].b);
                break;
        }
        return px;
    }

    /// <summary>R11G11B10: unsigned floats with 5 exponent bits and 6, 6 and 5 mantissa bits.</summary>
    private static Vector3 Unpack11(uint v)
    {
        static float Part(uint bits, int mantissa) => (float)BitConverter.UInt16BitsToHalf((ushort)(bits << (10 - mantissa)));
        return new Vector3(Part(v & 0x7FF, 6), Part((v >> 11) & 0x7FF, 6), Part(v >> 22, 5));
    }

    /// <summary>The direction a texel looks along (Direct3D's cube faces), and how much of the sphere it covers.</summary>
    public static (Vector3 Direction, float Weight) Texel(int face, int x, int y, int size)
    {
        float u = (2 * (x + 0.5f) / size) - 1, v = (2 * (y + 0.5f) / size) - 1;
        var d = face switch
        {
            0 => new Vector3(1, -v, -u),
            1 => new Vector3(-1, -v, u),
            2 => new Vector3(u, 1, v),
            3 => new Vector3(u, -1, -v),
            4 => new Vector3(u, -v, 1),
            _ => new Vector3(-u, -v, -1),
        };
        float length = d.Length();
        return (d / length, 1 / (length * length * length));
    }

    /// <summary>
    /// What a cube's light amounts to: its mean over the sphere, the mean of light times direction (<c>Lean</c>, per
    /// channel: x, y and z), and how uneven it is (the spread of its brightness over its mean).
    /// <para>A surface facing n gets, over pi, <c>Mean + 2 * dot(Lean, n)</c> from it (the first two orders of the light),
    /// which is what a light volume's W and X, Y, Z hold.</para>
    /// </summary>
    public readonly record struct Sum(Vector3 Mean, Vector3 LeanX, Vector3 LeanY, Vector3 LeanZ, float Spread)
    {
        public static float Lum(Vector3 v) => 0.2126f * v.X + 0.7152f * v.Y + 0.0722f * v.Z;
        public Vector3 Lean => new(Lum(LeanX), Lum(LeanY), Lum(LeanZ));
    }

    public Sum Measure(int level)
    {
        int size = SizeOf(level);
        Vector3 mean = default, x = default, y = default, z = default;
        double weight = 0, squares = 0;
        for (int f = 0; f < 6; f++)
        {
            var px = Face(f, level);
            for (int i = 0; i < px.Length; i++)
            {
                var (d, w) = Texel(f, i % size, i / size, size);
                mean += px[i] * w;
                x += px[i] * (w * d.X);
                y += px[i] * (w * d.Y);
                z += px[i] * (w * d.Z);
                weight += w;
                squares += w * Sum.Lum(px[i]) * Sum.Lum(px[i]);
            }
        }
        float k = (float)(1 / weight);
        double m = Sum.Lum(mean * k);
        return new Sum(mean * k, x * k, y * k, z * k, m <= 0 ? 0 : (float)(Math.Sqrt(Math.Max(0, squares * k - m * m)) / m));
    }

    /// <summary>The first level no wider than <paramref name="size"/> texels (the last one when all are wider).</summary>
    public int LevelNear(int size)
    {
        int l = 0;
        while (l < Levels - 1 && SizeOf(l) > size)
            l++;
        return l;
    }

    /// <summary>The light seen along <paramref name="direction"/> at one level, blended between its face's texels.</summary>
    private static Vector3 Sample(Vector3[][] faces, int size, Vector3 direction)
    {
        var (face, u, v) = FaceOf(direction);
        float x = Math.Clamp((u + 1) / 2 * size - 0.5f, 0, size - 1), y = Math.Clamp((v + 1) / 2 * size - 0.5f, 0, size - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(size - 1, x0 + 1), y1 = Math.Min(size - 1, y0 + 1);
        var px = faces[face];
        return Vector3.Lerp(Vector3.Lerp(px[y0 * size + x0], px[y0 * size + x1], x - x0),
            Vector3.Lerp(px[y1 * size + x0], px[y1 * size + x1], x - x0), y - y0);
    }

    /// <summary>The face a direction looks at and where on it (-1 to 1): the other way round of <see cref="Texel"/>.</summary>
    public static (int Face, float U, float V) FaceOf(Vector3 d)
    {
        var a = Vector3.Abs(d);
        if (a.X >= a.Y && a.X >= a.Z)
            return d.X > 0 ? (0, -d.Z / a.X, -d.Y / a.X) : (1, d.Z / a.X, -d.Y / a.X);
        if (a.Y >= a.Z)
            return d.Y > 0 ? (2, d.X / a.Y, d.Z / a.Y) : (3, d.X / a.Y, -d.Z / a.Y);
        return d.Z > 0 ? (4, d.X / a.Z, -d.Y / a.Z) : (5, -d.X / a.Z, -d.Y / a.Z);
    }

    /// <summary>An empty BC6H cube of another size and number of levels, with <paramref name="host"/>'s header otherwise.</summary>
    public static byte[] Shaped(byte[] host, int size, int levels)
    {
        var (offset, dxgi) = MapEnvironment.Layout(host);
        if (offset < 0 || dxgi != MapEnvironment.DxgiBc6hUf16)
            throw new InvalidDataException($"the host's reflection cube isn't BC6H (format {dxgi})");
        var dds = new byte[offset + 6 * Enumerable.Range(0, levels).Sum(l => LevelBytes(dxgi, Math.Max(1, size >> l)))];
        host.AsSpan(0, offset).CopyTo(dds);
        void Set(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(dds.AsSpan(at), value);
        Set(12, size);
        Set(16, size);
        Set(20, LevelBytes(dxgi, size));
        Set(28, levels);
        return dds;
    }

    /// <summary>
    /// This cube written in the shape (size, levels, BC6H) of <paramref name="host"/>, a DDS file of one of Elden Ring's:
    /// turned by <paramref name="degrees"/> about the vertical, as the map it belongs to is, and its light times
    /// <paramref name="scale"/>. <paramref name="sourceLevel"/> names the level of this cube each host level is taken from;
    /// between two levels the two are mixed, as a shader mixes them.
    /// </summary>
    public byte[] WriteAs(byte[] host, float degrees, Vector3 scale, Func<int, float> sourceLevel)
    {
        if (Read(host, out var why) is not { } shape || shape.Dxgi != MapEnvironment.DxgiBc6hUf16)
            throw new InvalidDataException($"the host's reflection cube can't be written: {(why.Length > 0 ? why : $"format {MapEnvironment.Layout(host).Dxgi}")}");
        // From the port's directions back into the cube's own.
        var back = Matrix4x4.CreateRotationY(-degrees * MathF.PI / 180);
        var result = (byte[])host.Clone();
        for (int l = 0; l < shape.Levels; l++)
        {
            float wanted = Math.Clamp(sourceLevel(l), 0, Levels - 1);
            int level = (int)wanted, size = shape.SizeOf(l), side = Math.Max(1, (int)MathF.Ceiling(SizeOf(level) / (float)size));
            var sharp = Enumerable.Range(0, 6).Select(f => Face(f, level)).ToArray();
            var soft = wanted > level ? Enumerable.Range(0, 6).Select(f => Face(f, level + 1)).ToArray() : null;
            int start = shape.Offset + shape._levelOffsets[l];
            Parallel.For(0, 6, f =>
            {
                var px = new Vector3[size * size];
                for (int i = 0; i < px.Length; i++)
                {
                    // Several looks per texel when this cube is finer, so nothing small is stepped over.
                    var sum = Vector3.Zero;
                    for (int s = 0; s < side * side; s++)
                    {
                        var look = Vector3.TransformNormal(Texel(f, i % size * side + s % side, i / size * side + s / side, size * side).Direction, back);
                        var light = Sample(sharp, SizeOf(level), look);
                        sum += soft is null ? light : Vector3.Lerp(light, Sample(soft, SizeOf(level + 1), look), wanted - level);
                    }
                    px[i] = sum / (side * side) * scale;
                }
                Bc6hEncoder.Encode(px, size).CopyTo(result, start + f * shape._faceBytes);
            });
        }
        return result;
    }
}
