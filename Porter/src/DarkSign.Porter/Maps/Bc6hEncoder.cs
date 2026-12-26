using System.Buffers.Binary;
using System.Numerics;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Writes HDR light as BC6H (unsigned), the format of Elden Ring's reflection cubes. Every block uses mode 11: two
/// colours of 10 bits a channel and a 4-bit step between them per texel, chosen and measured in half-float bits, where
/// equal steps are equal ratios of light, so dark rooms keep the same detail as bright ones.
/// </summary>
public static class Bc6hEncoder
{
    private static readonly int[] Weights = [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

    /// <summary>Encodes a square image (rows from the top); sides below 4 repeat their last row and column.</summary>
    public static byte[] Encode(Vector3[] px, int size)
    {
        int blocks = (size + 3) / 4;
        var data = new byte[blocks * blocks * 16];
        Span<Vector3> texels = stackalloc Vector3[16];
        for (int by = 0; by < blocks; by++)
            for (int bx = 0; bx < blocks; bx++)
            {
                for (int i = 0; i < 16; i++)
                    texels[i] = px[Math.Min(size - 1, by * 4 + i / 4) * size + Math.Min(size - 1, bx * 4 + i % 4)];
                EncodeBlock(texels, data.AsSpan((by * blocks + bx) * 16, 16));
            }
        return data;
    }

    private static float Bits(float v) => BitConverter.HalfToUInt16Bits((Half)Math.Clamp(float.IsNaN(v) ? 0 : v, 0f, 65000f));

    public static void EncodeBlock(ReadOnlySpan<Vector3> light, Span<byte> block)
    {
        Span<Vector3> v = stackalloc Vector3[16];
        var mean = Vector3.Zero;
        for (int i = 0; i < 16; i++)
        {
            v[i] = new Vector3(Bits(light[i].X), Bits(light[i].Y), Bits(light[i].Z));
            mean += v[i] / 16;
        }

        // The line through the block's colours along which they spread most (power iteration on their covariance).
        Vector3 rx = default, ry = default, rz = default;
        foreach (var p in v)
        {
            var d = p - mean;
            rx += d.X * d;
            ry += d.Y * d;
            rz += d.Z * d;
        }
        var axis = new Vector3(1, 1, 1);
        for (int k = 0; k < 8; k++)
        {
            var next = new Vector3(Vector3.Dot(rx, axis), Vector3.Dot(ry, axis), Vector3.Dot(rz, axis));
            float length = next.Length();
            if (length < 1e-3f)
                break;
            axis = next / length;
        }
        axis = Vector3.Normalize(axis);
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var p in v)
        {
            float t = Vector3.Dot(p - mean, axis);
            lo = MathF.Min(lo, t);
            hi = MathF.Max(hi, t);
        }

        Span<int> best = stackalloc int[16], steps = stackalloc int[16];
        var (a, b) = (Quantise(mean + axis * lo), Quantise(mean + axis * hi));
        float error = Fit(v, a, b, best);
        // One least-squares pass: the end colours that suit the steps just chosen.
        float aa = 0, ab = 0, bb = 0;
        Vector3 av = default, bv = default;
        for (int i = 0; i < 16; i++)
        {
            float w = Weights[best[i]] / 64f, u = 1 - w;
            aa += u * u;
            ab += u * w;
            bb += w * w;
            av += u * v[i];
            bv += w * v[i];
        }
        float det = aa * bb - ab * ab;
        if (det > 1e-4f)
        {
            var (a2, b2) = (Quantise((av * bb - bv * ab) / det), Quantise((bv * aa - av * ab) / det));
            if (Fit(v, a2, b2, steps) < error)
            {
                (a, b) = (a2, b2);
                steps.CopyTo(best);
            }
        }
        // The first texel's step is stored in 3 bits, so it must be in the lower half.
        if (best[0] >= 8)
        {
            (a, b) = (b, a);
            for (int i = 0; i < 16; i++)
                best[i] = 15 - best[i];
        }

        UInt128 bits = 0b00011;
        int at = 5;
        foreach (int c in new[] { (int)a.X, (int)a.Y, (int)a.Z, (int)b.X, (int)b.Y, (int)b.Z })
        {
            bits |= (UInt128)(uint)c << at;
            at += 10;
        }
        for (int i = 0; i < 16; i++)
        {
            bits |= (UInt128)(uint)best[i] << at;
            at += i == 0 ? 3 : 4;
        }
        BinaryPrimitives.WriteUInt128LittleEndian(block, bits);
    }

    /// <summary>Half-float bits to the 10-bit number that decodes nearest (see <see cref="MapEnvironment.Bc6hBlock"/>).</summary>
    private static Vector3 Quantise(Vector3 v)
    {
        static float Q(float h) => h < 8 ? 0 : Math.Clamp(MathF.Round((h - 15.5f) / 31f), 0, 1022);
        return new Vector3(Q(v.X), Q(v.Y), Q(v.Z));
    }

    private static Vector3 Unquantise(Vector3 c)
    {
        static float U(float x) => x <= 0 ? 0 : ((((int)x) << 16) + 0x8000) >> 10;
        return new Vector3(U(c.X), U(c.Y), U(c.Z));
    }

    /// <summary>Each texel's nearest step between two end colours, and the summed squared error in half-float bits.</summary>
    private static float Fit(ReadOnlySpan<Vector3> v, Vector3 a, Vector3 b, Span<int> steps)
    {
        Vector3 ua = Unquantise(a) * (31f / 64f), ub = Unquantise(b) * (31f / 64f);
        float total = 0;
        for (int i = 0; i < 16; i++)
        {
            float least = float.MaxValue;
            for (int s = 0; s < 16; s++)
            {
                float d = Vector3.DistanceSquared(v[i], ua + (ub - ua) * (Weights[s] / 64f));
                if (d < least)
                    (least, steps[i]) = (d, s);
            }
            total += least;
        }
        return total;
    }
}
