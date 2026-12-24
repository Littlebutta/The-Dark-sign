using System.Numerics;
using BCnEncoder.Encoder;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3 surface colours, reflectance and gloss as Elden Ring's shaders need them, read from both games' own shader code
/// (no tuning by eye). Used for characters, armour and weapons; the per-texel functions are for any DS3 surface.
/// <para>
/// DS3 (GXFlver_ColDifSpcBumpIbl_Bloody, GXLightAcc_*) adds the reflectance map as is: reflected light = _r, diffuse
/// light = _a * (1 - _r). Elden Ring (GXLightCmbAlbedo, GXLightAcc_*) has one colour and a metal share m: reflected
/// = 0.04 * (1 - m) + colour * m, diffuse = colour * (1 - m). <see cref="Solve"/> is the m and colour that give both of
/// DS3's numbers; Elden Ring's own shader for DS3-style materials (GXFlver_ColDifSpcBumpIbl) solves the same equation.
/// Up to PR #519 metal was a curve over the reflectance (0 below 0.06, 1 above 0.25), which is right only at its two
/// ends: DS3 paints worn steel, leather and wet skin in between (68% of Pontiff Sulyvahn's sword, 96% of Lorian's
/// helmet), and there the metal reflected half of what DS3's does and the colour under it was up to twice too bright.
/// </para>
/// <para>
/// Gloss is the normal map's blue channel in both games, written to the G-buffer unchanged by both, but the lights
/// read it differently: DS3 as a Blinn-Phong power 2^(13 * gloss), Elden Ring as a GGX roughness 1 - sqrt(gloss). Left
/// as DS3 painted it (0.1 to 0.35 on most characters), highlights came out up to three times too tight and bright: a
/// chalky glint on every edge. <see cref="Gloss"/> is the blue that gives DS3's highlight.
/// </para>
/// </summary>
public static class Ds3Surface
{
    /// <summary>What Elden Ring's lights take a non-metal to reflect (GXLightAcc_*: lerp(0.04, albedo, metal)).</summary>
    public const float NonMetal = 0.04f;

    // Below this share of metal everywhere a texture is left as DS3 made it: the difference is under one colour step.
    private const float MetalNoise = 0.02f;

    private const int DxgiBc4Unorm = 80;

    /// <summary>
    /// The metal share and base colour (linear) with which Elden Ring reflects <paramref name="reflectance"/> and
    /// scatters <paramref name="diffuse"/> as DS3 does. A grey reflectance has one exact answer. A coloured one has an
    /// answer per channel but only one metal share, so the channel answer that leaves the least visible error is taken
    /// and the colour is the best fit for it.
    /// </summary>
    public static (float Metal, Vector3 Colour) Solve(Vector3 diffuse, Vector3 reflectance)
    {
        var scattered = diffuse * (Vector3.One - reflectance);
        float peak = MathF.Max(reflectance.X, MathF.Max(reflectance.Y, reflectance.Z));
        if (peak <= NonMetal)
            return (0f, scattered);
        float best = 0f, bestError = float.MaxValue;
        var bestColour = scattered;
        for (int i = 0; i < 4; i++)
        {
            float d = i switch { 0 => scattered.X, 1 => scattered.Y, 2 => scattered.Z, _ => Luminance(scattered) };
            float s = i switch { 0 => reflectance.X, 1 => reflectance.Y, 2 => reflectance.Z, _ => Luminance(reflectance) };
            float m = MetalShare(d, s);
            var colour = Colour(scattered, reflectance, m);
            var offDiffuse = Vector3.SquareRoot(colour * (1f - m)) - Vector3.SquareRoot(scattered);
            var offReflected = Vector3.SquareRoot(new Vector3(NonMetal * (1f - m)) + colour * m) - Vector3.SquareRoot(Vector3.Max(reflectance, new Vector3(NonMetal)));
            float error = Vector3.Dot(offDiffuse, offDiffuse) + Vector3.Dot(offReflected, offReflected);
            if (error < bestError)
                (best, bestError, bestColour) = (m, error, colour);
        }
        return (best, bestColour);
    }

    /// <summary>The metal share m (0-1) that solves 0.04 (1-m) + m d/(1-m) = s: one channel's diffuse and reflectance.</summary>
    private static float MetalShare(float diffuse, float reflectance)
    {
        float c = NonMetal - reflectance;
        if (c >= 0f)
            return 0f;
        float b = reflectance + diffuse - 2f * NonMetal;
        return Math.Clamp((-b + MathF.Sqrt(MathF.Max(0f, b * b - 4f * NonMetal * c))) / (2f * NonMetal), 0f, 1f);
    }

    /// <summary>The base colour closest to giving both the diffuse and the reflected light at metal share m.</summary>
    private static Vector3 Colour(Vector3 scattered, Vector3 reflectance, float m)
    {
        if (m <= 0f)
            return scattered;
        float rest = 1f - m;
        var reflected = Vector3.Max(Vector3.Zero, reflectance - new Vector3(NonMetal * rest));
        return Vector3.Clamp((scattered * rest + reflected * m) / (rest * rest + m * m), Vector3.Zero, Vector3.One);
    }

    /// <summary>
    /// Elden Ring's gloss for a DS3 gloss (both 0-1, the normal map's blue). DS3's power n = 2^(13 gloss) and GGX's
    /// alpha give equally high peaks at alpha = (2 / (n + 2))^0.5; GGX's longer tail makes the whole highlight match
    /// best a little tighter, at ^0.575 (fitted over a lit sphere at four light angles, both games' light shaders).
    /// A surface DS3 paints less reflective than Elden Ring's 0.04 floor (black hair, horn: 0.002-0.01) gets the same
    /// highlight height by spreading it wider, as its reflectance can't go lower.
    /// </summary>
    public static float Gloss(float ds3Gloss, float reflectance = NonMetal)
    {
        float power = MathF.Pow(2f, 13f * Math.Clamp(ds3Gloss, 0f, 1f));
        float alpha = MathF.Pow(2f / (power + 2f), 0.575f);
        if (reflectance < NonMetal)
            alpha = MathF.Min(1f, alpha * MathF.Sqrt(NonMetal / MathF.Max(reflectance, 0.0004f)));
        float smooth = 1f - MathF.Sqrt(alpha);
        return smooth * smooth;
    }

    /// <summary>
    /// Converts a DS3 texture file's surfaces in place: an _m (metal) map for every _r, the matching _a recoloured, and
    /// every normal map's gloss. Textures are replaced, never changed in place, so a shared one is not converted twice.
    /// A texture that can't be read keeps what DS3 gave it, and is named in the log.
    /// </summary>
    public static void Convert(TPF tpf)
    {
        var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tpf.Textures.Count; i++)
            byName.TryAdd(tpf.Textures[i].Name, i);
        int count = tpf.Textures.Count;
        var reflectances = new Dictionary<string, List<Level>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            // A LOD texture carries the LOD mark after the map letter (WP_A_9020_r_l -> WP_A_9020_m_l), as Elden Ring's do.
            if (Split(tpf.Textures[i].Name, 'r') is not { } name || byName.ContainsKey($"{name.Stem}_m{name.Lod}"))
                continue;
            byte[] metal = ModelPort.BlackBc4Dds();
            try
            {
                var reflectance = Read(tpf.Textures[i].Bytes);
                reflectances[name.Stem + name.Lod] = reflectance;
                // The two maps are one answer: without a colour texture to write, the surface stays a non-metal.
                if (byName.TryGetValue($"{name.Stem}_a{name.Lod}", out int a) && WeaponTextures.AlbedoFormat(tpf.Textures[a].Bytes) is { } format
                    && MetalMaps(Read(tpf.Textures[a].Bytes), reflectance, format) is { } maps)
                {
                    metal = maps.Metal;
                    tpf.Textures[a] = With(tpf.Textures[a], maps.Albedo);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Console.Error.WriteLine($"warning: {tpf.Textures[i].Name}: kept a flat metallic map ({ex.GetType().Name}: {ex.Message})");
            }
            tpf.Textures.Add(new TPF.Texture($"{name.Stem}_m{name.Lod}", 103, 0, metal, TPF.TPFPlatform.PC));
        }
        for (int i = 0; i < count; i++)
        {
            if (Split(tpf.Textures[i].Name, 'n') is not { } name)
                continue;
            try
            {
                if (GlossMap(tpf.Textures[i].Bytes, reflectances.GetValueOrDefault(name.Stem + name.Lod)) is { } glossed)
                    tpf.Textures[i] = With(tpf.Textures[i], glossed);
                else
                    Console.Error.WriteLine($"warning: {tpf.Textures[i].Name}: DS3's gloss kept as it is (unknown texture format)");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Console.Error.WriteLine($"warning: {tpf.Textures[i].Name}: DS3's gloss kept as it is ({ex.GetType().Name}: {ex.Message})");
            }
        }
    }

    private static TPF.Texture With(TPF.Texture t, byte[] dds) => new(t.Name, t.Format, t.Flags1, dds, t.Platform);

    /// <summary>"WP_A_9020_r_l" with letter 'r' -> ("WP_A_9020", "_l"); null for another map.</summary>
    private static (string Stem, string Lod)? Split(string name, char letter)
    {
        var lod = name.EndsWith("_l", StringComparison.OrdinalIgnoreCase) ? name[^2..] : "";
        var rest = name[..^lod.Length];
        return rest.EndsWith($"_{letter}", StringComparison.OrdinalIgnoreCase) ? (rest[..^2], lod) : null;
    }

    /// <summary>One mip level of a DS3 map, decoded.</summary>
    private sealed record Level(ColorRgba32[] Pixels, int Width, int Height)
    {
        /// <summary>The texel at the place (x, y) has in a w by h map, in linear light.</summary>
        public Vector3 At(int x, int y, int w, int h) => Linear(Pixels[Scale(y, h, Height) * Width + Scale(x, w, Width)]);
    }

    /// <summary>A DS3 map's own mip levels, largest first. A map without them stands for all of its sizes.</summary>
    private static List<Level> Read(byte[] dds) => [.. WeaponTextures.DecodeLevels(dds).Select(l => new Level(l.Pixels, l.Width, l.Height))];

    /// <summary>
    /// The _m map and the recoloured _a for a reflectance map. The metal share depends on both maps, and DS3's
    /// reflectance maps are often far smaller than the colour (64 against 2048), so _m is made at half the colour's size
    /// when that is larger. Every mip level is solved from DS3's own at that size: averaging the solved maps instead loses
    /// the product colour * metal, a quarter of the light on a worn blade a few metres away. Null for a map that
    /// needs no change (nothing on it reflects more than a non-metal does).
    /// </summary>
    private static (byte[] Metal, byte[] Albedo)? MetalMaps(List<Level> colours, List<Level> reflectances, (CompressionFormat Format, int Dxgi) format)
    {
        int w = Math.Max(reflectances[0].Width, colours[0].Width / 2), h = Math.Max(reflectances[0].Height, colours[0].Height / 2);
        var metals = new List<Shares>();
        do
        {
            metals.Add(Share(colours, reflectances, w, h));
            (w, h) = (w / 2, h / 2);
        } while (Math.Max(w, h) > 0);
        if (metals[0].Values.Max() < MetalNoise * 255f)
            return null;
        var metalDds = WeaponTextures.Encode([.. metals.Select(m => (Grey(m.Values), m.Width, m.Height))], CompressionFormat.Bc4, DxgiBc4Unorm);
        var levels = new List<(byte[] Rgba, int Width, int Height)>();
        foreach (var colour in colours)
        {
            // This size's own metal shares, or the largest there are when _m stops short of the colour's size.
            var metal = metals.FirstOrDefault(m => m.Width <= colour.Width && m.Height <= colour.Height) ?? metals[^1];
            var reflected = LevelFor(reflectances, colour.Width, colour.Height);
            var px = new byte[colour.Width * colour.Height * 4];
            Parallel.For(0, colour.Height, Parallelism.Options, y =>
            {
                for (int x = 0; x < colour.Width; x++)
                {
                    int i = (y * colour.Width + x) * 4;
                    var s = reflected.At(x, y, colour.Width, colour.Height);
                    var solved = Colour(Linear(colour.Pixels[y * colour.Width + x]) * (Vector3.One - s), s, metal.Values[Scale(y, colour.Height, metal.Height) * metal.Width + Scale(x, colour.Width, metal.Width)] / 255f);
                    px[i] = ToByte(ToSrgb(solved.X));
                    px[i + 1] = ToByte(ToSrgb(solved.Y));
                    px[i + 2] = ToByte(ToSrgb(solved.Z));
                    px[i + 3] = colour.Pixels[y * colour.Width + x].a;
                }
            });
            levels.Add((px, colour.Width, colour.Height));
        }
        bool alpha = format.Format == CompressionFormat.Bc1 && colours[0].Pixels.Any(c => c.a < 128);
        return (metalDds, WeaponTextures.Encode(levels, alpha ? CompressionFormat.Bc1WithAlpha : format.Format, format.Dxgi));
    }

    /// <summary>The metal share of every texel of a w by h map (0-255), solved from DS3's maps at that size.</summary>
    private sealed record Shares(byte[] Values, int Width, int Height);

    private static Shares Share(List<Level> colours, List<Level> reflectances, int w, int h)
    {
        (w, h) = (Math.Max(1, w), Math.Max(1, h));
        var colour = LevelFor(colours, w, h);
        var reflected = LevelFor(reflectances, w, h);
        var values = new byte[w * h];
        Parallel.For(0, h, Parallelism.Options, y =>
        {
            for (int x = 0; x < w; x++)
                values[y * w + x] = ToByte(Solve(colour.At(x, y, w, h), reflected.At(x, y, w, h)).Metal);
        });
        return new Shares(values, w, h);
    }

    private static int Scale(int at, int from, int to) => Math.Min(to - 1, at * to / from);

    // The largest level no bigger than w by h, so a smaller map is read as its mean and a larger one is stretched.
    private static Level LevelFor(List<Level> levels, int w, int h) => levels.FirstOrDefault(l => l.Width <= w && l.Height <= h) ?? levels[^1];

    private static byte[] Grey(byte[] values)
    {
        var px = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
        {
            px[i * 4] = px[i * 4 + 1] = px[i * 4 + 2] = values[i];
            px[i * 4 + 3] = 255;
        }
        return px;
    }

    /// <summary>
    /// A normal map with its blue channel turned into Elden Ring's gloss, or null for a format this can't change. BC7
    /// and BC3 blocks keep DS3's own compression: only the two blue end colours of each block move, so the normals stay
    /// exactly DS3's and nothing is encoded again.
    /// </summary>
    private static byte[]? GlossMap(byte[] dds, List<Level>? reflectances)
    {
        if (dds.Length < 128)
            return null;
        var result = (byte[])dds.Clone();
        int width = BitConverter.ToInt32(dds, 16), height = BitConverter.ToInt32(dds, 12), mips = Math.Max(1, BitConverter.ToInt32(dds, 28));
        if (WeaponTextures.AlbedoFormat(dds) is not { } format)
            return null;
        int header = System.Text.Encoding.ASCII.GetString(dds, 84, 4) == "DX10" ? 148 : 128;
        int size = format.Format == CompressionFormat.Bc1 ? 8 : 16;
        int at = header;
        for (int level = 0; level < mips && at < result.Length; level++)
        {
            int bw = Math.Max(1, (width + 3) / 4), bh = Math.Max(1, (height + 3) / 4);
            var reflected = reflectances is null ? null : LevelFor(reflectances, bw, bh);
            for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++, at += size)
                {
                    if (at + size > result.Length)
                        return result;
                    int curve = reflected is null ? 0 : Curve(Peak(reflected.At(x, y, bw, bh)));
                    var block = result.AsSpan(at, size);
                    if (format.Format == CompressionFormat.Bc7)
                        Bc7Blue(block, curve);
                    else
                        ColourBlockBlue(size == 16 ? block[8..] : block, curve, size == 16);
                }
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
        }
        return result;
    }

    // Gloss curves by reflectance: 0 for 0.04 and up, then one for each halving down to 0.0025 and less.
    private static readonly float[] CurveReflectance = [NonMetal, 0.028f, 0.02f, 0.014f, 0.01f, 0.007f, 0.005f, 0.0035f, 0.0025f];
    private static readonly byte[][] Curves = [.. CurveReflectance.Select(r => Enumerable.Range(0, 256).Select(g => ToByte(Gloss(g / 255f, r))).ToArray())];

    private static int Curve(float reflectance) =>
        reflectance >= NonMetal ? 0 : Math.Clamp((int)MathF.Round(2f * MathF.Log2(NonMetal / MathF.Max(reflectance, 0.0001f))), 0, CurveReflectance.Length - 1);

    private static float Peak(Vector3 v) => MathF.Max(v.X, MathF.Max(v.Y, v.Z));

    // BC7's modes: subsets, partition bits, rotation bits, index selection bits, colour bits, alpha bits, and whether each
    // end colour (1) or each subset (2) has a shared lowest bit.
    private static readonly (int Subsets, int Partition, int Rotation, int Selection, int Colour, int Alpha, int Shared)[] Bc7Modes =
        [(3, 4, 0, 0, 4, 0, 1), (2, 6, 0, 0, 6, 0, 2), (3, 6, 0, 0, 5, 0, 0), (2, 6, 0, 0, 7, 0, 1), (1, 0, 2, 1, 5, 6, 0), (1, 0, 2, 0, 7, 8, 0), (1, 0, 0, 0, 7, 7, 1), (2, 6, 0, 0, 5, 5, 1)];

    private static void Bc7Blue(Span<byte> block, int curve)
    {
        int mode = BitOperations.TrailingZeroCount(block[0] | 0x100);
        if (mode > 7)
            return; // reserved: decodes to black whatever it holds
        var m = Bc7Modes[mode];
        int ends = m.Subsets * 2;
        int start = mode + 1 + m.Partition;
        // Rotation 3 swaps blue with alpha, so blue is held where alpha is written.
        bool swapped = m.Rotation > 0 && Bits(block, start, 2) == 3;
        start += m.Rotation + m.Selection;
        int bits = swapped ? m.Alpha : m.Colour;
        int blue = start + ends * m.Colour * (swapped ? 3 : 2);
        int shared = start + ends * (3 * m.Colour + m.Alpha);
        for (int e = 0; e < ends; e++)
        {
            int low = m.Shared == 0 ? -1 : Bits(block, shared + (m.Shared == 2 ? e / 2 : e), 1);
            int held = Bits(block, blue + e * bits, bits);
            SetBits(block, blue + e * bits, bits, Nearest(Curves[curve][Expand(held, bits, low)], bits, low));
        }
    }

    // An end colour's 8-bit value: its bits, the shared lowest bit if it has one, and the top bits repeated below.
    private static int Expand(int value, int bits, int low)
    {
        if (low >= 0)
            (value, bits) = (value << 1 | low, bits + 1);
        return bits >= 8 ? value : (value << (8 - bits) | value >> (2 * bits - 8)) & 0xFF;
    }

    // The stored value whose 8-bit value comes closest to a target.
    private static int Nearest(int target, int bits, int low)
    {
        int top = (1 << bits) - 1, guess = Math.Clamp((int)MathF.Round(target * top / 255f), 0, top), best = guess;
        for (int v = Math.Max(0, guess - 1); v <= Math.Min(top, guess + 1); v++)
            if (Math.Abs(Expand(v, bits, low) - target) < Math.Abs(Expand(best, bits, low) - target))
                best = v;
        return best;
    }

    private static int Bits(ReadOnlySpan<byte> block, int at, int count)
    {
        int value = 0;
        for (int i = 0; i < count; i++)
            value |= (block[(at + i) >> 3] >> ((at + i) & 7) & 1) << i;
        return value;
    }

    private static void SetBits(Span<byte> block, int at, int count, int value)
    {
        for (int i = 0; i < count; i++)
        {
            int bit = (at + i) & 7;
            block[(at + i) >> 3] = (byte)(block[(at + i) >> 3] & ~(1 << bit) | (value >> i & 1) << bit);
        }
    }

    // A BC1 block (or BC3's colour half): two 5-6-5 end colours, blue in the low five bits. BC1 reads the order of the
    // two as a mode, so a block whose order the new blue would turn round keeps DS3's.
    private static void ColourBlockBlue(Span<byte> block, int curve, bool orderFree)
    {
        ushort a = BitConverter.ToUInt16(block), b = BitConverter.ToUInt16(block[2..]);
        ushort Turn(ushort c) => (ushort)(c & 0xFFE0 | Nearest(Curves[curve][Expand(c & 31, 5, -1)], 5, -1));
        ushort na = Turn(a), nb = Turn(b);
        if (!orderFree && a > b != na > nb)
            return;
        BitConverter.TryWriteBytes(block, na);
        BitConverter.TryWriteBytes(block[2..], nb);
    }

    private static float Luminance(Vector3 v) => 0.299f * v.X + 0.587f * v.Y + 0.114f * v.Z;

    private static readonly float[] LinearOf = [.. Enumerable.Range(0, 256).Select(c => ToLinear(c / 255f))];

    private static Vector3 Linear(ColorRgba32 c) => new(LinearOf[c.r], LinearOf[c.g], LinearOf[c.b]);

    private static float ToLinear(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);

    private static float ToSrgb(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;

    private static byte ToByte(float v) => (byte)Math.Clamp(MathF.Round(v * 255f), 0, 255);

    /// <summary>Offline check (no game files): the solved surfaces reflect and scatter what DS3's do, and a normal map's
    /// gloss changes while its normals don't.</summary>
    public static int SelfTest()
    {
        int fails = 0;
        void Check(bool ok, string what) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) fails++; }

        // What Elden Ring's lights make of a solved surface, against DS3's reflectance and diffuse * (1 - reflectance).
        static (float Reflected, float Scattered) Off(Vector3 d, Vector3 s)
        {
            var (m, c) = Solve(d, s);
            var reflected = Vector3.Abs(new Vector3(NonMetal * (1f - m)) + c * m - s);
            var scattered = Vector3.Abs(c * (1f - m) - d * (Vector3.One - s));
            return (Peak(reflected), Peak(scattered));
        }
        foreach (var (d, s, what) in new[] { (0.1f, 0.15f, "worn steel"), (0.02f, 0.5f, "a bright blade"), (0.2f, 0.06f, "wet skin"), (0.3f, NonMetal, "a non-metal"), (0.01f, 0.2f, "dark iron") })
        {
            var (reflected, scattered) = Off(new Vector3(d), new Vector3(s));
            Check(reflected < 0.001f && scattered < 0.001f, $"{what} (diffuse {d}, reflectance {s}) reflects and scatters what DS3's does (off by {reflected:F4}, {scattered:F4})");
        }
        Check(Solve(new Vector3(0.3f), new Vector3(NonMetal)).Metal == 0f, "DS3's non-metal reflectance is no metal");
        // Darkeater Midir's crystals (c6211_crystal_r, 97 99 142: the purple DS3 shows), over a dark diffuse.
        var lavender = Linear(new ColorRgba32(97, 99, 142, 255));
        var crystal = Solve(new Vector3(0.01f), lavender);
        var shown = new Vector3(NonMetal * (1f - crystal.Metal)) + crystal.Colour * crystal.Metal;
        Check(shown.Z / shown.X > 0.8f * lavender.Z / lavender.X && shown.Z > 0.8f * lavender.Z, $"Midir's lavender crystal reflectance keeps its colour ({shown.X:F2} {shown.Y:F2} {shown.Z:F2} for {lavender.X:F2} {lavender.Y:F2} {lavender.Z:F2})");

        Check(Gloss(0f) < 0.02f && MathF.Abs(Gloss(0.3f) - 0.21f) < 0.02f && MathF.Abs(Gloss(0.5f) - 0.45f) < 0.03f && Enumerable.Range(1, 100).All(i => Gloss(i / 100f) > Gloss((i - 1) / 100f)),
            $"DS3's gloss 0, 0.3, 0.5 is Elden Ring's {Gloss(0f):F2}, {Gloss(0.3f):F2}, {Gloss(0.5f):F2}, rising all the way");
        Check(Gloss(0.3f, 0.004f) < Gloss(0.3f), "a surface DS3 paints under Elden Ring's reflectance floor is spread wider");

        // Every BC7 mode: a random block decodes to the same red, green and alpha, and to the curve's blue at its ends.
        var random = new Random(3);
        var blocks = new byte[8 * 64 * 16];
        random.NextBytes(blocks);
        for (int i = 0; i < 8 * 64; i++)
            blocks[i * 16] = (byte)(blocks[i * 16] & ~((2 << i / 64) - 1) | 1 << i / 64);
        var dds = WeaponTextures.Encode(new byte[4 * 64 * 4 * 8 * 4], 4 * 64, 4 * 8, CompressionFormat.Bc7, 98);
        BitConverter.GetBytes(1).CopyTo(dds, 28);
        dds = [.. dds.AsSpan(0, 148), .. blocks];
        var before = WeaponTextures.Decode(dds).Pixels;
        var after = WeaponTextures.Decode(GlossMap(dds, null)!).Pixels;
        for (int mode = 0; mode < 8; mode++)
        {
            var rows = Enumerable.Range(mode * 4 * 256, 4 * 256).ToList();
            bool kept = rows.All(i => before[i].r == after[i].r && before[i].g == after[i].g && before[i].a == after[i].a);
            double off = rows.Where(i => before[i].b is < 8 or > 247).Select(i => Math.Abs(after[i].b - Gloss(before[i].b / 255f) * 255.0)).DefaultIfEmpty(0).Average();
            Check(kept && off < 30, $"BC7 mode {mode}: the normals are untouched and the blue follows the curve (off by {off:F0} of 255 at the ends)");
        }

        // A character's texture file: left half dark diffuse over bright reflectance (metal), right half coloured
        // diffuse over dull, and a normal map of one gloss.
        const int n = 8;
        var a = new byte[n * n * 4];
        var r = new byte[n * n * 4];
        var normal = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int i = (y * n + x) * 4;
                bool metal = x < n / 2;
                a[i] = a[i + 1] = a[i + 2] = metal ? (byte)25 : (byte)0; if (!metal) a[i] = 180; a[i + 3] = 255;
                r[i] = r[i + 1] = r[i + 2] = metal ? (byte)190 : (byte)50; r[i + 3] = 255;
                normal[i] = 128; normal[i + 1] = 128; normal[i + 2] = 77; normal[i + 3] = 255;
            }
        var tpf = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
        tpf.Textures.Add(new TPF.Texture("WP_A_9999_a", 0, 0, WeaponTextures.Encode(a, n, n, CompressionFormat.Bc1, 72), TPF.TPFPlatform.PC));
        tpf.Textures.Add(new TPF.Texture("WP_A_9999_r", 0, 0, WeaponTextures.Encode(r, n, n, CompressionFormat.Bc1, 72), TPF.TPFPlatform.PC));
        foreach (var (suffix, format, dxgi) in new[] { ("", CompressionFormat.Bc7, 98), ("_1", CompressionFormat.Bc3, 77), ("_2", CompressionFormat.Bc1, 71) })
            tpf.Textures.Add(new TPF.Texture($"WP_A_9999{suffix}_n", 0, 0, WeaponTextures.Encode(normal, n, n, format, dxgi), TPF.TPFPlatform.PC));
        var original = tpf.Textures.ToList();
        var originalNormal = (byte[])original[2].Bytes.Clone();
        Convert(tpf);
        Check(original[2].Bytes.AsSpan().SequenceEqual(originalNormal) && !ReferenceEquals(original[2], tpf.Textures[2]), "the DS3 textures given are not changed in place");
        var m = tpf.Textures.FirstOrDefault(t => t.Name == "WP_A_9999_m");
        Check(m is not null && m.Format == 103, "an _m (BC4, format 103) is added");
        if (m is not null)
        {
            var (mp, _, _) = WeaponTextures.Decode(m.Bytes);
            Check(mp[0].r > 240 && mp[n - 1].r < 15, $"metal half is metallic ({mp[0].r}), dull half isn't ({mp[n - 1].r})");
        }
        var (ap, _, _) = WeaponTextures.Decode(tpf.Textures.First(t => t.Name == "WP_A_9999_a").Bytes);
        Check(ap[0].r > 150, $"metal albedo lifted to the reflectance colour ({ap[0].r})");
        Check(ap[n - 1].r > 160 && ap[n - 1].g < 30, $"non-metal albedo kept ({ap[n - 1].r},{ap[n - 1].g})");
        foreach (var t in tpf.Textures.Where(t => t.Name.EndsWith("_n")))
        {
            var p = WeaponTextures.Decode(t.Bytes).Pixels[n - 1];
            float expected = Gloss(77 / 255f, t.Name == "WP_A_9999_n" ? 0.028f : NonMetal) * 255; // over the dull half's reflectance, 0.03
            Check(Math.Abs(p.b - expected) < 6 && Math.Abs(p.r - 128) < 5 && Math.Abs(p.g - 128) < 5, $"{t.Name}: DS3's gloss 77 is Elden Ring's {p.b}, its normal kept ({p.r},{p.g})");
        }
        var reread = TPF.Read(tpf.Write());
        Check(reread.Textures.Count == 6, "TPF round-trips with 6 textures");

        // LOD layout: Elden Ring's LOD binders name textures <main name>_l and draw with
        // the main model's MATBIN.
        var lodTpf = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
        lodTpf.Textures.Add(new TPF.Texture("WP_A_9020_r_l", 0, 0, WeaponTextures.Encode(r, n, n, CompressionFormat.Bc1, 72), TPF.TPFPlatform.PC));
        Convert(lodTpf);
        Check(lodTpf.Textures.Any(t => t.Name == "WP_A_9020_m_l"), "a LOD _r_l gets an _m_l");
        Check(ModelPort.TextureName("WP_A_0201_a_l", "WP_A_0201", "WP_A_9020") == "WP_A_9020_a_l", "a LOD texture keeps _l at the end (WP_A_9020_a_l)");
        Check(ModelPort.TextureName("WP_A_0201_1_n_l", "WP_A_0201", "WP_A_9020") == "WP_A_9020_1_n_l", "a LOD part texture keeps _l at the end");
        string[] main = ["P[WP_A_9020]_Metal", "P[WP_A_9020_1]_Leather"];
        Check(ModelPort.LodMatbin("P[WP_A_9020_L]_Metal", "WP_A_9020_L", "", main) == "P[WP_A_9020]_Metal", "a LOD material draws with the main MATBIN");
        Check(ModelPort.LodMatbin("P[WP_A_9020_1_L]_Metal", "WP_A_9020_1_L", "", main) == "P[WP_A_9020_1]_Leather", "a LOD part draws with its main part's MATBIN");
        Check(ModelPort.LodMatbin("P[WP_A_9020_2_L]_Metal", "WP_A_9020_2_L", "", main) is null, "a LOD part the main model lacks keeps a MATBIN of its own");
        Console.WriteLine(fails == 0 ? "texture-selftest: all passed" : $"texture-selftest: {fails} failed");
        return fails == 0 ? 0 : 1;
    }
}
