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
    internal static Vector3 Colour(Vector3 scattered, Vector3 reflectance, float m)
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

    /// <summary>One DS3 material's maps, by texture name: its colour, reflectance (null: a plain non-metal) and normal map.</summary>
    public readonly record struct Surface(string Colour, string? Reflectance, string? Normal);

    /// <summary>
    /// Converts a DS3 texture file whose materials use maps of one name together (weapons: WP_A_0201_a with
    /// WP_A_0201_r): an _m (metal) map for every _r, the matching _a recoloured, and every normal map's gloss.
    /// </summary>
    public static void Convert(TPF tpf)
    {
        var names = tpf.Textures.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stems = tpf.Textures.Select(t => Split(t.Name, 'r')).OfType<(string Stem, string Lod)>().Where(n => !names.Contains($"{n.Stem}_m{n.Lod}")).ToList();
        Convert(tpf, stems.Select(n => new Surface($"{n.Stem}_a{n.Lod}", $"{n.Stem}_r{n.Lod}", $"{n.Stem}_n{n.Lod}")));
    }

    /// <summary>
    /// Converts a DS3 texture file for the materials that draw with it, and gives the colour and metal texture each of
    /// them now uses. The two are one answer (<see cref="Solve"/>), so they are made per pair of DS3 maps: DS3 often draws
    /// several outfits over one reflectance map (c1240's three bodies), and now and then one colour over two. Textures are
    /// replaced, never changed in place, so a shared one is not converted twice. One that can't be read keeps what DS3
    /// gave it, as a non-metal, and is named in the log.
    /// </summary>
    public static Dictionary<Surface, (string Colour, string Metal)> Convert(TPF tpf, IEnumerable<Surface> surfaces)
    {
        var at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tpf.Textures.Count; i++)
            at.TryAdd(tpf.Textures[i].Name, i);
        var original = tpf.Textures.ToList();
        var read = new Dictionary<string, List<Level>>(StringComparer.OrdinalIgnoreCase);
        List<Level>? Map(string? name)
        {
            if (name is null)
                return null;
            if (read.TryGetValue(name, out var known))
                return known;
            if (!at.TryGetValue(name, out int i))
                return Flat(name) is { } flat ? read[name] = flat : null;
            return read[name] = Read(original[i].Bytes);
        }

        var made = new Dictionary<Surface, (string, string)>();
        var glossed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var taken = original.Select(t => t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = surfaces.Distinct().ToList();
        foreach (var colour in all.GroupBy(s => s.Colour, StringComparer.OrdinalIgnoreCase))
        {
            var (stem, lod) = Split(colour.Key, 'a') ?? (colour.Key, "");
            bool first = true;
            foreach (var pair in colour.GroupBy(s => s.Reflectance, StringComparer.OrdinalIgnoreCase))
            {
                // The first keeps the colour's name; a second reflectance under the same colour is a pair of its own.
                string metalName = $"{stem}_m{lod}", colourName = colour.Key;
                for (int number = 2; !taken.Add(metalName) || (!first && taken.Contains(colourName)); number++)
                    (metalName, colourName) = ($"{stem}_{number}_m{lod}", first ? colour.Key : $"{stem}_{number}_a{lod}");
                bool keeps = first;
                first = false;
                taken.Add(colourName);
                (byte[] Metal, byte[] Colour)? maps = null;
                if (at.TryGetValue(colour.Key, out int a))
                {
                    try
                    {
                        if (Map(pair.Key) is { } reflectance && WeaponTextures.AlbedoFormat(original[a].Bytes) is { } format)
                            maps = MetalMaps(Map(colour.Key)!, reflectance, format);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        Console.Error.WriteLine($"warning: {colour.Key} over {pair.Key}: drawn as a non-metal ({ex.GetType().Name}: {ex.Message})");
                    }
                    var recoloured = new TPF.Texture(colourName, original[a].Format, original[a].Flags1, maps?.Colour ?? original[a].Bytes, original[a].Platform);
                    if (keeps)
                        tpf.Textures[a] = recoloured;
                    else
                        tpf.Textures.Add(recoloured);
                }
                tpf.Textures.Add(new TPF.Texture(metalName, 103, 0, maps?.Metal ?? ModelPort.BlackBc4Dds(), TPF.TPFPlatform.PC));
                foreach (var surface in pair)
                    made[surface] = (at.ContainsKey(colour.Key) ? colourName : colour.Key, metalName);
            }
        }

        // Every normal map's gloss, over the reflectance of the first material that draws with it.
        var over = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var surface in all.Where(s => s.Normal is not null))
            over.TryAdd(surface.Normal!, surface.Reflectance);
        foreach (var t in original)
        {
            if ((!over.ContainsKey(t.Name) && Split(t.Name, 'n') is null) || !glossed.Add(t.Name))
                continue;
            int i = tpf.Textures.FindIndex(x => ReferenceEquals(x, t));
            if (i < 0)
                continue;
            try
            {
                if (GlossMap(t.Bytes, Map(over.GetValueOrDefault(t.Name))) is { } dds)
                    tpf.Textures[i] = new TPF.Texture(t.Name, t.Format, t.Flags1, dds, t.Platform);
                else
                    Console.Error.WriteLine($"warning: {t.Name}: DS3's gloss kept as it is (unknown texture format)");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Console.Error.WriteLine($"warning: {t.Name}: DS3's gloss kept as it is ({ex.GetType().Name}: {ex.Message})");
            }
        }
        return made;
    }

    /// <summary>
    /// One colour map's metal map and recoloured copy under one reflectance map, for a caller that keeps and names its
    /// textures itself (the maps, <see cref="Maps.MapSurfaces"/>). Null when nothing on it reflects more than a non-metal,
    /// or when there is no reflectance (no map, and no colour in its <paramref name="name"/>). An uncompressed colour map (DS3
    /// has a few small ones) comes back as BC7.
    /// </summary>
    public static (byte[] Metal, byte[] Colour)? Pair(byte[] colour, byte[]? reflectance, string? name) =>
        (reflectance is null ? name is null ? null : Flat(name) : Read(reflectance)) is { } reflected
            ? MetalMaps(Read(colour), reflected, WeaponTextures.AlbedoFormat(colour) ?? (CompressionFormat.Bc7, 98)) : null;

    /// <summary>
    /// One normal map with Elden Ring's gloss, over the reflectance map (or flat reflectance by <paramref name="name"/>) it
    /// is drawn with; null for a format this can't change.
    /// </summary>
    public static byte[]? Normal(byte[] normal, byte[]? reflectance, string? name)
    {
        List<Level>? reflected = null;
        if (reflectance is not null)
        {
            // One reflectance per block of the normal map is all that is read: DS3's larger levels need no decoding.
            int blocks = normal.Length < 128 ? 1 : Math.Max(1, Math.Max(BitConverter.ToInt32(normal, 16), BitConverter.ToInt32(normal, 12)) / 4);
            int drop = Maps.DdsMips.Read(reflectance) is { } info ? Math.Max(0, (int)MathF.Ceiling(MathF.Log2(Math.Max(info.Width, info.Height) / (float)blocks))) : 0;
            reflected = Read(Maps.DdsMips.Drop(reflectance, drop, 4));
        }
        else if (name is not null)
            reflected = Flat(name);
        return GlossMap(normal, reflected);
    }

    /// <summary>DS3's flat reflectance maps say their colour in their name (Reflectance_060_060_060_r, the Pus of Man's) and are in no character's files.</summary>
    private static List<Level>? Flat(string name) => FlatColour(name) is { } c ? [new Level([c], 1, 1)] : null;

    /// <summary>The colour a flat reflectance map has in its name, or null for another map.</summary>
    internal static ColorRgba32? FlatColour(string name) =>
        System.Text.RegularExpressions.Regex.Match(name, @"Reflectance_(\d{3})_(\d{3})_(\d{3})", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m
            ? new ColorRgba32((byte)int.Parse(m.Groups[1].Value), (byte)int.Parse(m.Groups[2].Value), (byte)int.Parse(m.Groups[3].Value), 255)
            : null;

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
    private static List<Level> Read(byte[] dds) =>
        Maps.DdsMips.Read(dds) is { BlockBytes: 0, PixelBytes: 4, Faces: 1 } info ? Uncompressed(dds, info)
        : [.. WeaponTextures.DecodeLevels(dds).Select(l => new Level(l.Pixels, l.Width, l.Height))];

    /// <summary>A DS3 map's largest level, decoded.</summary>
    internal static (ColorRgba32[] Pixels, int Width, int Height) Decode(byte[] dds)
    {
        var top = Read(dds)[0];
        return (top.Pixels, top.Width, top.Height);
    }

    /// <summary>All of a DS3 map's levels, decoded, largest first.</summary>
    internal static IEnumerable<(ColorRgba32[] Pixels, int Width, int Height)> Levels(byte[] dds) => Read(dds).Select(l => (l.Pixels, l.Width, l.Height));

    /// <summary>The levels of a map with four plain bytes per texel (BCnEncoder reads only the first level of those).</summary>
    private static List<Level> Uncompressed(byte[] dds, Maps.DdsMips.Info info)
    {
        // Red comes first unless the header says otherwise: DXGI's B8G8R8 formats, or red's mask in the old header.
        bool blueFirst = info.DataOffset == 148 ? BitConverter.ToInt32(dds, 128) is >= 87 and <= 93 : BitConverter.ToUInt32(dds, 92) == 0x00FF0000;
        var levels = new List<Level>();
        int at = info.DataOffset;
        for (int level = 0; level < info.Mips; level++)
        {
            int w = Math.Max(1, info.Width >> level), h = Math.Max(1, info.Height >> level);
            var pixels = new ColorRgba32[w * h];
            for (int i = 0; i < pixels.Length; i++, at += 4)
                pixels[i] = blueFirst ? new ColorRgba32(dds[at + 2], dds[at + 1], dds[at], dds[at + 3]) : new ColorRgba32(dds[at], dds[at + 1], dds[at + 2], dds[at + 3]);
            levels.Add(new Level(pixels, w, h));
        }
        return levels;
    }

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
    private static byte[]? GlossMap(byte[] dds, List<Level>? reflectances, int always = 0)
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
                    int curve = reflected is null ? always : Curve(Peak(reflected.At(x, y, bw, bh)));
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
    // The one after them gives every gloss a half (FlatGloss).
    private static readonly byte[][] Curves = [.. CurveReflectance.Select(r => Enumerable.Range(0, 256).Select(g => ToByte(Gloss(g / 255f, r))).ToArray()),
        [.. Enumerable.Repeat((byte)128, 256)]];

    /// <summary>A normal map whose gloss is a half everywhere, for a shader that multiplies it into another one's (<see cref="Enemies.ChrFur"/>); null for a format this can't change.</summary>
    internal static byte[]? FlatGloss(byte[] normal) => GlossMap(normal, null, CurveReflectance.Length);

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

    internal static float ToLinear(float v) => v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);

    internal static float ToSrgb(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;

    internal static byte ToByte(float v) => (byte)Math.Clamp(MathF.Round(v * 255f), 0, 255);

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

        // Materials that share maps, as c1240's three bodies do one reflectance: a metal map for each colour, one colour
        // over two reflectances twice, a flat reflectance DS3 gives by name only, and one no file has.
        var shared = new TPF { Platform = TPF.TPFPlatform.PC, Encoding = 1, Flag2 = 3 };
        foreach (var name in new[] { "body_a", "body2_a" })
            shared.Textures.Add(new TPF.Texture(name, 0, 0, WeaponTextures.Encode(a, n, n, CompressionFormat.Bc1, 72), TPF.TPFPlatform.PC));
        shared.Textures.Add(new TPF.Texture("body_r", 0, 0, WeaponTextures.Encode(r, n, n, CompressionFormat.Bc1, 72), TPF.TPFPlatform.PC));
        shared.Textures.Add(new TPF.Texture("body_n", 0, 0, WeaponTextures.Encode(normal, n, n, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC));
        Surface one = new("body_a", "body_r", "body_n"), two = new("body2_a", "body_r", "body_n"), flat = new("body_a", "Reflectance_060_060_060_r", "body_n"), lost = new("skin_a", "skin_r", null);
        var made = Convert(shared, [one, two, one, flat, lost]);
        byte First(string name) => WeaponTextures.Decode(shared.Textures.Single(t => t.Name == name).Bytes).Pixels[0].r;
        Check(made[one] == ("body_a", "body_m") && made[two] == ("body2_a", "body2_m") && First("body_m") > 240 && First("body2_m") > 240 && First("body_a") > 150 && First("body2_a") > 150,
            "two colours over one reflectance each get their own metal map and colour");
        Check(made[flat] == ("body_2_a", "body_2_m") && First("body_2_a") < 100, $"the same colour over a second reflectance, given by name only (60 60 60), is a pair of its own ({First("body_2_a")})");
        Check(made[lost] == ("skin_a", "skin_m") && First("skin_m") == 0 && !shared.Textures.Any(t => t.Name == "skin_a"), "a colour no file has still gets a (non-metal) metal map");
        Check(shared.Textures.Select(t => t.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == shared.Textures.Count, "no texture name twice");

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
