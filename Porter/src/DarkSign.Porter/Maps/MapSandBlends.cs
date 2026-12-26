using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's SandBlend: Gael's desert, where the sand is one picture and everything else is in its normal maps. Six of them
/// are laid over each other, two drift, and gusts of wind run over the ground as bright and dark streaks. A second
/// version (SandBlend_2) adds blood or footprints by a vertex weight.
/// <para>
/// Until 2026-12-24 the port took it as a one-layer surface: the sand's picture with one of the six normal maps, nothing
/// moving, no blood. Elden Ring's M[AMSN_V][Mb3][3Mask_T][Ov_N2_T][desert] is made for the same thing. What both read was
/// taken from their compiled code:
/// <list type="bullet">
/// <item><b>DS3</b>, on the XY of its normal maps: ground = grain over rubble, which turns into waves by a share of the
/// first vertex weight and the patches texture (<see cref="Numbers.Waves"/>); dunes are laid over that. Ripples over a
/// swell, both drifting, turn into one fixed slope (<see cref="GustSlope"/>) where a gust is (<see cref="Numbers.Gust"/>:
/// the second weight times a second, fast drifting reading of the same texture). The ground is then laid over the ripples.
/// "Laid over" is Photoshop's overlay (<see cref="Over"/>), which near flat is a sum. The gloss is the grain's blue, and the
/// whole surface reflects 0.04, as ordinary stone does (written 0.235, a colour picked on a screen: <see cref="MaterialColours"/>).</item>
/// <item><b>Elden Ring</b>: three albedo and three drifting normal maps, mixed by the X and Y of a mask texture
/// (sat(1 - 1.4 K (2 (1 - mask) - noise))), plus two more normal maps added on top. No vertex weights, no reflectance.</item>
/// </list>
/// So the vertex weights go into the mask texture, and the layers into Elden Ring's places in one of two ways
/// (<see cref="Look.Print"/>):
/// <list type="bullet">
/// <item><b>Open sand</b>: the ground (grain and rubble in one texture), the waves over it, the gusts over both. Added on top:
/// the dunes and the swell, drawn over the mesh's own UV, and the ripples.</item>
/// <item><b>Sand with a print</b>: only the third layer can change the picture, so it is the print; the first two are the
/// ripples and the gusts, and the gusts run over the print at their average share. Added on top: the ground at the strength
/// it has on the average of the mesh, and a shape that holds the dunes, the swell, the waves and the rest of the ground.</item>
/// </list>
/// A gust's share is a product of what moves and what doesn't (<see cref="Gusts"/>). Both games' formulas worked out on
/// Gael's ground (m51_01 000010, five squares of 16 to 158 m) with these textures: Elden Ring's sand is as bright as DS3's
/// within 1% and as contrasted within 16%, and its slopes follow DS3's (correlation 0.56 to 0.76; the one normal map of
/// before: 0.29 to 0.40, a third too dark).
/// </para>
/// </summary>
public static class MapSandBlends
{
    /// <summary>The template kind, and the Elden Ring shader it stands for.</summary>
    public const string Kind = "sand";
    private const string Shader = "M[AMSN_V][Mb3][3Mask_T][Ov_N2_T][desert]";

    /// <summary>Vanilla materials on that shader, tried in order.</summary>
    public static readonly string[] Matbins = ["m11_00_404", "m11_00_914", "m12_05_050"];

    /// <summary>Whether a DS3 material is drawn by SandBlend (its texture slots carry the shader's name).</summary>
    public static bool Is(FLVER2.Material m) => m.Textures.Any(t => t.ParamName.StartsWith("SandBlend_", StringComparison.OrdinalIgnoreCase));

    // ---- DS3's formula ----

    /// <summary>The slope DS3 gives the sand in a gust, as a normal map's X and Y: the linear value of a mid grey.</summary>
    public const float GustSlope = 0.219557f;

    /// <summary>The shader's numbers, from the material's GXMD (what stands in for one that can't be read is Gael's floor's).</summary>
    public sealed record Numbers(float WaveEdge, float WaveSharp, float GustEdge, float GustSharp, float BloodEdge, float BloodSharp,
        Vector2 SwellDrift, Vector2 RippleDrift, Vector2 GustDrift, float Reflectance)
    {
        public static Numbers Of(IReadOnlyList<MapUnlitLight.Param> values)
        {
            float F(int id, float missing) => values.FirstOrDefault(p => p.Id == id && p.Type == 1) is { Values: { } v } && float.IsFinite(v[0]) ? v[0] : missing;
            Vector2 F2(int id, Vector2 missing) => values.FirstOrDefault(p => p.Id == id && p.Type == 2) is { Values: { } v } && float.IsFinite(v[0] + v[1]) ? new(v[0], v[1]) : missing;
            float reflectance = values.FirstOrDefault(p => p.Id == 83 && p.Type == 11) is { Values: { } c } && float.IsFinite(c[0]) ? MaterialColours.OfGxmd(c[0]) : MaterialColours.OfGxmd(0.235f);
            return new(F(141, 2), F(140, 0.75f), F(195, 0.5f), F(194, 0.8f), F(227, 1), F(228, 3.15f),
                F2(181, new(0.0008f, 0)), F2(182, new(0.0003f)), F2(207, new(0.01f, 0.011f)), Math.Clamp(reflectance, 0, 1));
        }

        /// <summary>The waves' share of the ground, by the first vertex weight and the patches texture.</summary>
        public float Waves(float weight, float patch) => Math.Clamp((1 + WaveSharp) * (weight - (patch + 0.01f) * WaveEdge * (1 - weight)), 0, 1);

        /// <summary>A gust's share, by the second vertex weight, the drifting gust texture and the patches texture.</summary>
        public float Gust(float weight, float gust, float patch) =>
            Math.Clamp((1 + GustSharp) * (gust * weight - GustEdge * (patch + 0.01f) * (1 - gust * weight)), 0, 1);

        /// <summary>The print's share, by the third vertex weight; the sand picture's alpha is 1.</summary>
        public float Blood(float weight) => Math.Clamp((1 + BloodSharp) * (weight - 1.01f * BloodEdge * (1 - weight)), 0, 1);

        public string Key => string.Create(CultureInfo.InvariantCulture, $"{WaveEdge:R}|{WaveSharp:R}|{GustEdge:R}|{GustSharp:R}|{BloodEdge:R}|{BloodSharp:R}");
    }

    /// <summary>Photoshop's overlay, as DS3 lays one normal map over another: <paramref name="below"/> decides which half.</summary>
    public static float Over(float below, float above) => below < 0.5f ? 2 * below * above : 1 - 2 * (1 - below) * (1 - above);

    /// <summary>
    /// The gusts, split into what drifts (a curve over the gust texture, drawn into a normal map) and what stays (a share by
    /// vertex weight and patches texture, drawn into the mask): the product closest to DS3's over both textures' values.
    /// </summary>
    public sealed class Gusts
    {
        // The highest second weight Gael's meshes hold; the drifting half is DS3's gust there.
        private const float FullWeight = 0.5f;
        private const int Steps = 65;
        private readonly float[] _curve = new float[256];
        private readonly float[] _share = new float[Steps * Steps], _mean = new float[Steps * Steps];

        /// <param name="patches">How often each value 0 to 255 is in the patches texture (sums to 1).</param>
        /// <param name="gusts">The same for the gust texture.</param>
        public Gusts(Numbers numbers, float[] patches, float[] gusts)
        {
            for (int g = 0; g < 256; g++)
                for (int p = 0; p < 256; p++)
                    if (patches[p] > 0)
                        _curve[g] += patches[p] * numbers.Gust(FullWeight, g / 255f, p / 255f);
            float power = 0;
            for (int g = 0; g < 256; g++)
                power += gusts[g] * _curve[g] * _curve[g];
            for (int p = 0; p < Steps; p++)
                for (int w = 0; w < Steps; w++)
                {
                    float sum = 0;
                    for (int g = 0; g < 256; g++)
                        if (gusts[g] > 0 && numbers.Gust(w / (Steps - 1f), g / 255f, p / (Steps - 1f)) is > 0 and var share)
                        {
                            sum += gusts[g] * _curve[g] * share;
                            _mean[p * Steps + w] += gusts[g] * share;
                        }
                    _share[p * Steps + w] = power > 0 ? sum / power : 0;
                }
            // As steep in the normal map as it can hold (0), so that its share is small: between two gusts it hides the rest by its share.
            float lift = 0.5f / (0.5f - GustSlope) / MathF.Max(_curve.Max(), 1e-3f);
            for (int g = 0; g < 256; g++)
                _curve[g] *= lift;
            for (int i = 0; i < _share.Length; i++)
                _share[i] = Math.Clamp(_share[i] / lift, 0, 1);
        }

        /// <summary>The slope of the drifting normal map (X and Y alike) where the gust texture has this value.</summary>
        public float Slope(float gust) => 0.5f + (GustSlope - 0.5f) * _curve[(int)MathF.Round(Math.Clamp(gust, 0, 1) * 255)];

        /// <summary>Its share where a mesh has this second weight and the patches texture this value.</summary>
        public float Share(float weight, float patch) => At(_share, weight, patch);

        /// <summary>DS3's gust there, averaged over the time.</summary>
        public float Mean(float weight, float patch) => At(_mean, weight, patch);

        private static float At(float[] table, float weight, float patch)
        {
            float x = Math.Clamp(weight, 0, 1) * (Steps - 1), y = Math.Clamp(patch, 0, 1) * (Steps - 1);
            int x0 = Math.Min((int)x, Steps - 2), y0 = Math.Min((int)y, Steps - 2);
            float T(int i, int j) => table[j * Steps + i];
            return float.Lerp(float.Lerp(T(x0, y0), T(x0 + 1, y0), x - x0), float.Lerp(T(x0, y0 + 1), T(x0 + 1, y0 + 1), x - x0), y - y0);
        }
    }

    // ---- The models ----

    /// <summary>What <see cref="Apply"/> did, for the port log.</summary>
    public sealed class Stats
    {
        public int Meshes, Vertices, Printed, Plain;

        public string Summary =>
            $"desert sand: {Meshes} meshes ({Vertices:N0} vertices) on Elden Ring's desert shader with DS3's ripples, waves and drifting gusts" + (Printed > 0 ? $", {Printed} with blood or footprints on them" : "")
            + (Plain > 0 ? $"; {Plain} meshes drawn with the sand's picture alone (no template, or a texture or weight missing)" : "");
    }

    /// <summary>One DS3 texture and how often it repeats over the mesh's first UV set.</summary>
    public readonly record struct Map(string Name, Vector2 Tiling)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{Name.ToLowerInvariant()}*{Tiling.X:R},{Tiling.Y:R}");
    }

    /// <summary>The DS3 textures of one sand material, but its pictures.</summary>
    public sealed record Look(Map Grain, Map Rubble, Map Waves, Map? Dunes, Map Ripples, Map Swell, Map Patches, Map Gusts, Map? Print, Numbers Numbers);

    /// <summary>
    /// A mesh's three vertex weights (waves, gusts, blood) over a square of its UV, 3 bytes a texel. A texture drawn over
    /// that square repeats <paramref name="Tiling"/> times over the UV: more than once when the mesh covers a small part
    /// of it (the bloody ground in the middle of Gael's kilometre of sand), so its texels are finer there.
    /// <paramref name="Print"/>: the print's own UV over the same square, two numbers a texel, when it is turned (a trail of
    /// footprints follows its strip of ground); null when the print lies straight on the first UV.
    /// </summary>
    public sealed record Weights(Vector2 Min, int Tiling, byte[] Texels, float[]? Print = null)
    {
        public const int Size = 1024;

        /// <summary>
        /// The ground's strength on the average of the mesh, with a middling patches texture: what the waves leave of it.
        /// </summary>
        public float Ground(Numbers numbers)
        {
            var by = Enumerable.Range(0, 256).Select(w => 1 - numbers.Waves(w / 255f, 0.5f)).ToArray();
            double sum = 0;
            int n = 0;
            for (int i = 0; i < Texels.Length; i += 3)
                if (Texels[i] > 0)
                    (sum, n) = (sum + by[Texels[i]], n + 1);
            return n > 0 ? MathF.Round((float)(sum / n), 3) : 1;
        }

        /// <summary>The gusts' share on the average of what the print covers, with a middling patches texture.</summary>
        public float UnderPrint(Numbers numbers, Gusts gusts)
        {
            double sum = 0, all = 0;
            for (int i = 0; i < Texels.Length; i += 3)
                if (Texels[i + 2] > 0 && numbers.Blood(Texels[i + 2] / 255f) is > 0 and var print)
                    (sum, all) = (sum + print * gusts.Share(Texels[i + 1] / 255f, 0.5f), all + print);
            return all > 0 ? (float)(sum / all) : 0;
        }

        public string Key => string.Create(CultureInfo.InvariantCulture, $"{Min.X:R},{Min.Y:R}*{Tiling}|") + Convert.ToHexString(SHA256.HashData(Texels), 0, 8)
            + (Print is null ? "" : "|" + Convert.ToHexString(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(Print.AsSpan())), 0, 8));

        /// <summary>The UV of a point (0 to 1) of a texture drawn over the mesh's square.</summary>
        public Vector2 Uv(float x, float y)
        {
            static float Wrap(float v) => v - MathF.Floor(v);
            return Min + new Vector2(Wrap(x - Min.X * Tiling), Wrap(y - Min.Y * Tiling)) / Tiling;
        }

        /// <summary>The three weights at a UV.</summary>
        public Vector3 At(Vector2 uv) => Between(uv, i => new Vector3(Texels[i * 3], Texels[i * 3 + 1], Texels[i * 3 + 2]) / 255f);

        /// <summary>The print's own UV at a UV.</summary>
        public Vector2 PrintAt(Vector2 uv) => Print is { } own && Between(uv, i => new Vector3(own[i * 2], own[i * 2 + 1], 0)) is var at ? new Vector2(at.X, at.Y) : uv;

        /// <summary>How often the print's own UV goes round while the first goes round once: the middle of all texels where both are.</summary>
        public float Turns()
        {
            if (Print is not { } own)
                return 1;
            var steps = new List<float>();
            for (int i = 0; i + Size + 1 < Size * Size; i++)
                if (Texels[i * 3] > 0 && Texels[(i + 1) * 3] > 0 && Texels[(i + Size) * 3] > 0)
                {
                    var (a, b, c) = (new Vector2(own[i * 2], own[i * 2 + 1]), new Vector2(own[i * 2 + 2], own[i * 2 + 3]), new Vector2(own[(i + Size) * 2], own[(i + Size) * 2 + 1]));
                    var (p, q) = (b - a, c - a);
                    steps.Add(MathF.Sqrt(MathF.Abs(p.X * q.Y - p.Y * q.X)));
                }
            steps.Sort();
            return steps.Count > 0 ? MathF.Max(steps[steps.Count / 2] * Size * Tiling, 1e-3f) : 1;
        }

        private Vector3 Between(Vector2 uv, Func<int, Vector3> texel)
        {
            float fx = Math.Clamp((uv.X - Min.X) * Tiling, 0, 1) * Size - 0.5f, fy = Math.Clamp((uv.Y - Min.Y) * Tiling, 0, 1) * Size - 0.5f;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
            Vector3 T(int x, int y) => texel(Math.Clamp(y, 0, Size - 1) * Size + Math.Clamp(x, 0, Size - 1));
            return Vector3.Lerp(Vector3.Lerp(T(x0, y0), T(x0 + 1, y0), fx - x0), Vector3.Lerp(T(x0, y0 + 1), T(x0 + 1, y0 + 1), fx - x0), fy - y0);
        }
    }

    /// <summary>
    /// What a sand material holds besides its three layers and its mask (<see cref="MapLayeredMaterials.Spec"/>): the two
    /// normal maps added on top, the strength of the second, how each layer's normal map drifts, and the colour's tint.
    /// </summary>
    public sealed record Sand(Map Shape, Map Detail, float DetailStrength, Vector2 Drift0, Vector2 Drift1, Vector2 Drift2, Vector3 Tint)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture,
            $"{Shape.Key}|{Detail.Key}*{DetailStrength:R}|{Drift0.X:R},{Drift0.Y:R}|{Drift1.X:R},{Drift1.Y:R}|{Drift2.X:R},{Drift2.Y:R}|{Tint.X:R},{Tint.Y:R},{Tint.Z:R}");
    }

    /// <summary>Puts every SandBlend mesh of a DS3 model on the desert shader (before the materials are converted).</summary>
    public static void Apply(FLVER2 flver, Stats stats, MapLayeredMaterials.Plan plan)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || mesh.Vertices.Count == 0)
                continue;
            var material = flver.Materials[mesh.MaterialIndex];
            if (plan.Materials.ContainsKey(material) || !Is(material))
                continue;
            if (!plan.Takes(Kind) || SpecOf(flver, mesh, material, plan.TextureLook) is not { } spec)
            {
                Interlocked.Increment(ref stats.Plain);
                continue;
            }
            Interlocked.Increment(ref stats.Meshes);
            Interlocked.Add(ref stats.Vertices, mesh.Vertices.Count);
            if (spec.Layers[2].Albedo != spec.Layers[0].Albedo)
                Interlocked.Increment(ref stats.Printed);
            plan.Keep(flver, mesh, spec, null);
        }
    }

    private static MapLayeredMaterials.Spec? SpecOf(FLVER2 flver, FLVER2.Mesh mesh, FLVER2.Material material, Func<string, MapWaters.Texel?>? look)
    {
        // By texture number: DS3 names the normal maps in another order than it uses them.
        Map? Slot(int number, Vector2? rate = null) => material.Textures.FirstOrDefault(t => t.ParamName.Contains($"_Texture2D_{number}_", StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0) is { } t
            ? new Map(MapLayeredMaterials.Name(t), MapLayeredMaterials.Tiling(t) * (rate ?? Vector2.One)) : null;
        int entry = MapTerrainBlends.WeightEntry(flver, mesh);
        if (entry < 1 || mesh.Vertices.Any(v => v.UVs.Count < entry + 4))
            return null;
        // The grain lies on the second UV set, the print (blood, footprints) on the last one before the weights; Elden Ring's
        // shader has one set.
        if (Slot(1) is not { } picture || Slot(3, entry > 1 ? RateOf(mesh, 1).Times : Vector2.One) is not { } grain || Slot(14) is not { } rubble || Slot(5) is not { } waves
            || Slot(0) is not { } ripples || Slot(6) is not { } swell || Slot(4) is not { } patches || Slot(2) is not { } gusts)
            return null;
        bool printed = Slot(8) is not null && mesh.Vertices.All(v => v.UVs.Count >= entry + 6);
        var (times, turned) = printed ? RateOf(mesh, entry - 1) : default;
        var print = printed ? Slot(8, turned ? null : times) : null;
        var numbers = Numbers.Of(MapUnlitLight.ParamsOf(flver.GXLists, material));
        var source = new Look(grain, rubble, waves, Slot(13), ripples, swell, patches, gusts, print, numbers);
        var weights = WeightsOf(mesh, entry, printed, turned);
        var once = new Vector2(weights.Tiling);
        var tint = Tint(look?.Invoke(picture.Name)?.Colour ?? new Vector3(0.28f, 0.255f, 0.224f), numbers.Reflectance);
        var (ground, gust, shape, mask) = (new Map(Register("ground", source, null), rubble.Tiling), new Map(Register("gusts", source, null), gusts.Tiling),
            new Map(Register("shape", source, weights), once), Register("mask", source, weights));
        MapLayeredMaterials.Layer Layer(Map colour, Map normal, string shown) => new(colour.Name, normal.Name, colour.Tiling, normal.Tiling, shown);
        if (print is null)
            return new([Layer(picture, ground, "DKS_tint_blue"), Layer(picture, waves, "DKS_tint_orange"), Layer(picture, gust, "DKS_tint_white")], mask, once, 1, 0, 1,
                Sand: new Sand(shape, ripples, 1, Vector2.Zero, Vector2.Zero, numbers.GustDrift, tint));
        var over = turned ? new Map(Register("print", source, weights), once) : print.Value;
        var under = new Map(Register("gusts", source, weights), gusts.Tiling);
        return new([Layer(picture, ripples, "DKS_tint_blue"), Layer(picture, gust, "DKS_tint_white"), Layer(over, under, "DKS_tint_red")], mask, once, 1, 0, 1,
            Sand: new Sand(shape, ground, weights.Ground(numbers), numbers.RippleDrift, numbers.GustDrift, numbers.GustDrift, tint));
    }

    /// <summary>
    /// How much brighter Elden Ring's sand has to be painted. Its shader reflects 0.04 and no more. DS3's sand can reflect
    /// more by its number (none of the game's does), in a highlight so broad (gloss 0.2, Blinn-Phong power 6) that it is a
    /// second diffuse light more than a shine: about three quarters of it come back over the hemisphere. That light goes
    /// into the colour, and what DS3 takes from the colour for what is reflected comes off.
    /// </summary>
    public static Vector3 Tint(Vector3 colour, float reflectance)
    {
        const float Broad = 0.75f;
        colour = Vector3.Max(colour, new Vector3(0.02f));
        return Vector3.Clamp((colour * (1 - reflectance) + new Vector3(Broad * MathF.Max(0, reflectance - Ds3Surface.NonMetal))) / colour, new Vector3(0.5f), new Vector3(2.5f));
    }

    private static float Unit(FLVER2.Mesh mesh) => mesh.Vertices.Max(v => MathF.Max(MathF.Abs(v.UVs[0].X), MathF.Abs(v.UVs[0].Y))) > MapModelPort.ShortUvLimit ? 1 / 2048f : 1;

    /// <summary>
    /// How often another UV set repeats, across and down, while the first goes round once, over the whole mesh; and whether
    /// it is turned against the first by more than a few degrees, so that no tiling of the first is the same.
    /// </summary>
    private static (Vector2 Times, bool Turned) RateOf(FLVER2.Mesh mesh, int set)
    {
        // The second set's change along the first's U and V, averaged by area, without its sign.
        double all = 0, uu = 0, uv = 0, vu = 0, vv = 0;
        if (mesh.FaceSets.Count > 0)
        {
            var faces = mesh.FaceSets[0].Triangulate(mesh.Vertices.Count < ushort.MaxValue);
            for (int i = 0; i + 2 < faces.Count; i += 3)
            {
                if (faces[i] >= mesh.Vertices.Count || faces[i + 1] >= mesh.Vertices.Count || faces[i + 2] >= mesh.Vertices.Count)
                    continue;
                var (a, b, c) = (mesh.Vertices[faces[i]].UVs, mesh.Vertices[faces[i + 1]].UVs, mesh.Vertices[faces[i + 2]].UVs);
                var (p, q, r, s) = (b[0] - a[0], c[0] - a[0], b[set] - a[set], c[set] - a[set]);
                double area = (double)p.X * q.Y - (double)p.Y * q.X, sign = Math.Sign(area);
                all += Math.Abs(area);
                uu += sign * ((double)r.X * q.Y - (double)s.X * p.Y);
                uv += sign * ((double)s.X * p.X - (double)r.X * q.X);
                vu += sign * ((double)r.Y * q.Y - (double)s.Y * p.Y);
                vv += sign * ((double)s.Y * p.X - (double)r.Y * q.X);
            }
        }
        if (all <= 0 || uu == 0 || vv == 0)
            return (Vector2.One, false);
        // DS3's UVs are whole 2048ths: ten times is ten, not 9.9987.
        static float Times(double v) => Math.Abs(v - Math.Round(v)) < 0.01 * v ? (float)Math.Round(v) : (float)Math.Clamp(v, 0.01, 1000);
        return (new(Times(Math.Abs(uu / all)), Times(Math.Abs(vv / all))), Math.Abs(uv) + Math.Abs(vu) > 0.2 * (Math.Abs(uu) + Math.Abs(vv)));
    }

    private static Weights WeightsOf(FLVER2.Mesh mesh, int entry, bool printed, bool turned)
    {
        float unit = Unit(mesh);
        var uvs = mesh.Vertices.Select(v => new Vector2(v.UVs[0].X, v.UVs[0].Y) * unit).ToArray();
        var (low, high) = (uvs.Aggregate(Vector2.Min), uvs.Aggregate(Vector2.Max));
        float span = MathF.Max(high.X - low.X, high.Y - low.Y);
        int tiling = Math.Clamp((int)(0.97f / MathF.Max(span, 1e-3f)), 1, 16);
        // The mesh in the middle of its square; a mesh that takes the whole UV begins where the UV does.
        var min = span * tiling > 0.97f ? new Vector2(MathF.Round(low.X), MathF.Round(low.Y)) : (low + high) / 2 - new Vector2(0.5f / tiling);
        var texels = new byte[Weights.Size * Weights.Size * 3];
        float[] Raster(Func<FLVER.Vertex, float> value) => MapSkyFades.RasteriseValues(mesh, uvs, mesh.Vertices.Select(value).ToArray(), min, new Vector2(1f / tiling), Weights.Size);
        for (int k = 0; k < (printed ? 3 : 2); k++)
        {
            var values = Raster(v => Math.Clamp(v.UVs[entry + 2 * k].X, 0f, 1f));
            for (int i = 0; i < values.Length; i++)
                texels[i * 3 + k] = (byte)MathF.Round(Math.Clamp(values[i], 0, 1) * 255);
        }
        if (!turned)
            return new Weights(min, tiling, texels);
        var (x, y) = (Raster(v => v.UVs[entry - 1].X * unit), Raster(v => v.UVs[entry - 1].Y * unit));
        var own = new float[x.Length * 2];
        for (int i = 0; i < x.Length; i++)
            (own[i * 2], own[i * 2 + 1]) = (x[i], y[i]);
        return new Weights(min, tiling, texels, own);
    }

    // ---- Elden Ring's side ----

    /// <summary>What a sampler of the shader holds, by texture number, or null for one it doesn't have.</summary>
    public static (string Role, int Layer)? SlotOf(string sampler)
    {
        int at = sampler.IndexOf("_Texture2D_", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
            return null;
        var digits = new string(sampler[(at + "_Texture2D_".Length)..].TakeWhile(char.IsAsciiDigit).ToArray());
        return digits switch
        {
            "1" => ("albedo", 0), "2" => ("albedo", 1), "8" => ("albedo", 2),
            "5" => ("normal", 0), "6" => ("normal", 1), "15" => ("normal", 2),
            "0" => ("edge", 0), "3" => ("noise", 0), "4" => ("shape", 0), "7" => ("detail", 0),
            _ => null,
        };
    }

    /// <summary>The template these MATBINs have, laid out as the shader's inputs ask (they are the plain map material's).</summary>
    public static MapModelPort.MaterialTemplate? Template(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var name in Matbins)
        {
            if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(matbin))
                continue;
            // Its numbers are in the MATBIN, so its GX list has no GXMD, like [Mb3]'s.
            var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
            gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
            return new MapModelPort.MaterialTemplate(Kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx, MapSurfaces.Layout());
        }
        return null;
    }

    private static bool Usable(MATBIN matbin) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shader, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(matbin.SourcePath) && matbin.Samplers.Count == 10 && matbin.Samplers.Select(s => SlotOf(s.Type)).OfType<(string, int)>().Distinct().Count() == 10
        && Values(new Sand(default, default, 1, default, default, default, Vector3.One)).All(v => matbin.Params.Any(p => IsParam(p, v.Name) && (v.Value is float ? p.Value is float : p.Value is float[] { Length: 2 })));

    private static bool IsParam(MATBIN.Param p, string name) => p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    // The shader's steps are sat(1 - 1.4 K (2 (1 - mask) - noise strength * noise)): at this K, without noise, the mask itself.
    private const float Straight = 1 / 2.8f;

    /// <summary>
    /// The shader's numbers: the two steps (float_0, float_4) without noise (float_7), the shape's and the detail's strength
    /// (float_1, float_3), the detail at full strength from the camera on (float_10 to float_9: its fade-in, in metres), the
    /// time as it is (float_5) and a drift per layer.
    /// </summary>
    private static (string Name, object Value)[] Values(Sand sand)
    {
        static float[] V(Vector2 v) => [v.X, v.Y];
        return [("float_0", Straight), ("float_4", Straight), ("float_7", 0f), ("float_1", 1f), ("float_3", sand.DetailStrength), ("float_10", 0f), ("float_9", 0.001f), ("float_5", 1f),
            ("float2_3", V(sand.Drift0)), ("float2_2", V(sand.Drift1)), ("float2_1", V(sand.Drift2))];
    }

    /// <summary>Writes a material's numbers into a copy of the template's MATBIN (its layers: <see cref="MapLayeredMaterials.Fill"/>).</summary>
    public static void Fill(MATBIN matbin, Sand sand)
    {
        foreach (var sampler in matbin.Samplers)
            if (SlotOf(sampler.Type) is ("shape" or "detail", _) and var (role, _))
                (sampler.Path, sampler.Unk14) = role == "shape" ? (sand.Shape.Name, sand.Shape.Tiling) : (sand.Detail.Name, sand.Detail.Tiling);
            else if (SlotOf(sampler.Type) is ("noise", _))
                (sampler.Path, sampler.Unk14) = (MapModelPort.LightmapEdge, Vector2.One);
        var values = Values(sand);
        foreach (var param in matbin.Params)
            if (param.Name == "g_DiffuseMapColor" && param.Value is float[] { Length: 3 })
                param.Value = new[] { sand.Tint.X, sand.Tint.Y, sand.Tint.Z };
            else if (values.FirstOrDefault(v => IsParam(param, v.Name)) is { Name: not null } value)
                param.Value = value.Value;
    }

    // ---- The textures ----

    /// <summary>
    /// One texture made for the sand. <paramref name="Part"/>: "ground" (the grain over the rubble, at the rubble's size),
    /// "gusts" (the drifting slope; with a mesh's weights, as strong as it is on the average under that mesh's print), and over
    /// the mesh's square "shape" (what is added on top, see the class), "mask" (the
    /// second and third layer's share) and "print" (a print turned against the first UV).
    /// </summary>
    public sealed record Recipe(string Part, Look Look, Weights? Weights)
    {
        public string Key => Part + "|" + string.Join("|", Maps.Select(m => m.Key)) + (Part is "ground" or "print" ? "" : "|" + Look.Numbers.Key)
            + (Weights is null ? "" : $"|{(Look.Print is null ? "open" : "print")}|" + Weights.Key);

        /// <summary>The DS3 textures it is made from.</summary>
        public Map[] Maps => Part switch
        {
            "ground" => [Look.Grain, Look.Rubble],
            "print" => Look.Print is { } print ? [print] : [],
            "shape" => [Look.Swell, Look.Patches, Look.Gusts, .. Look.Dunes is { } dunes ? new[] { dunes } : [], .. Look.Print is null ? [] : new[] { Look.Waves, Look.Rubble }],
            _ => [Look.Patches, Look.Gusts],
        };
    }

    /// <summary>Every such texture some ported material reads, by name.</summary>
    public static readonly ConcurrentDictionary<string, Recipe> Recipes = new(StringComparer.OrdinalIgnoreCase);

    private static string Register(string part, Look look, Weights? weights)
    {
        var recipe = new Recipe(part, look, weights);
        var name = "DKSs_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recipe.Key)), 0, 6).ToLowerInvariant() + part switch { "mask" => "_3m", "print" => "_a", _ => "_n" };
        Recipes.TryAdd(name, recipe);
        return name;
    }

    /// <summary>The DS3 textures a recipe is made from, under every name they can have.</summary>
    public static IEnumerable<string> SourceNames(Recipe recipe, MapId map) => recipe.Maps.SelectMany(m => MapSurfaces.SourceNames(m.Name, map));

    // Texels per turn of the UV: the shape's finest is the waves', the mask's the patches', the print's a footprint.
    private const int ShapeTexels = 16384, MaskTexels = 8192, PrintTexels = 28000;

    /// <summary>The side of a texture drawn over a mesh's square that has as many texels per turn of the UV, or the most there may be.</summary>
    private static int Side(Weights weights, int texels, int most) => Math.Min(most, (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(1, texels / weights.Tiling)));

    /// <summary>Makes one texture; null when a DS3 texture it needs can't be read.</summary>
    public static TPF.Texture? Build(string name, Recipe recipe, Func<string, TPF.Texture?> find)
    {
        var sources = recipe.Maps.DistinctBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(m => m.Name, m => find(m.Name), StringComparer.OrdinalIgnoreCase);
        if (sources.Values.Any(t => t is null) || Draw(recipe, m => sources[m.Name]!) is not var (rgba, w, h))
            return null;
        // Two channels are enough: with a reflectance of 0.04 the gloss in a normal map's blue is hardly seen.
        // BC5 keeps two better than BC7 does, and a 4096 texture of it is coded in seconds, not minutes.
        var (format, dxgi, tpf) = recipe.Part == "print" ? (CompressionFormat.Bc1, 72, (byte)0) : (CompressionFormat.Bc5, 83, TpfTwoChannels);
        return new TPF.Texture(name, tpf, 0, WeaponTextures.Encode(rgba, w, h, format, dxgi), TPF.TPFPlatform.PC);
    }

    private const byte TpfTwoChannels = 104;

    private static (byte[] Rgba, int Width, int Height)? Draw(Recipe recipe, Func<Map, TPF.Texture> source)
    {
        var look = recipe.Look;
        static byte B(float v) => (byte)MathF.Round(Math.Clamp(v, 0, 1) * 255);
        static (byte[], int, int) Paint(int w, int h, Func<float, float, Vector3> colour)
        {
            var rgba = new byte[w * h * 4];
            Parallel.For(0, h, Parallelism.Options, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    var c = colour((x + 0.5f) / w, (y + 0.5f) / h);
                    int i = (y * w + x) * 4;
                    (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (B(c.X), B(c.Y), B(c.Z), 255);
                }
            });
            return (rgba, w, h);
        }
        // Whole tiles only, or the texture would not repeat.
        static Vector2 Whole(Vector2 many, Vector2 one) => new(MathF.Max(1, MathF.Round(many.X / one.X)), MathF.Max(1, MathF.Round(many.Y / one.Y)));
        static bool Size(TPF.Texture t, out int w, out int h) { (w, h) = DdsMips.Read(t.Bytes) is { } i ? (i.Width, i.Height) : (0, 0); return w > 0 && h > 0; }

        // The gusts' two halves, by how often each value is in the two textures.
        Gusts? Split() => Picture.Of(source(look.Patches), 1024) is { } p && Picture.Of(source(look.Gusts), 1024) is { } g ? new Gusts(look.Numbers, p.Values(), g.Values()) : null;

        switch (recipe.Part)
        {
            case "ground":
            {
                if (!Size(source(look.Rubble), out int w, out int h))
                    return null;
                var times = Whole(look.Grain.Tiling, look.Rubble.Tiling);
                if (Picture.Of(source(look.Rubble), w) is not { } rubble || Picture.Of(source(look.Grain), w / times.X) is not { } grain)
                    return null;
                return Paint(w, h, (x, y) =>
                {
                    var (below, above) = (grain.At(new Vector2(x, y) * times), rubble.At(new Vector2(x, y)));
                    return new Vector3(Over(below.X, above.X), Over(below.Y, above.Y), 0);
                });
            }
            case "gusts":
            {
                const int N = 1024;
                if (Picture.Of(source(look.Gusts), N) is not { } gusts || Split() is not { } split)
                    return null;
                float strength = recipe.Weights?.UnderPrint(look.Numbers, split) ?? 1;
                return Paint(N, N, (x, y) => 0.5f + strength * (split.Slope(gusts.At(new Vector2(x, y)).X) - 0.5f) is var slope ? new Vector3(slope, slope, 0) : default);
            }
            case "shape" when recipe.Weights is { } weights:
            {
                int n = Side(weights, ShapeTexels, 4096);
                Picture? At(Map m) => Picture.Of(source(m), n * weights.Tiling / MathF.Max(m.Tiling.X, m.Tiling.Y));
                if (At(look.Swell) is not { } swell || At(look.Patches) is not { } patches || Split() is not { } split)
                    return null;
                Picture? dunes = null, waves = null, rubble = null;
                if (look.Dunes is { } carved && (dunes = At(carved)) is null || look.Print is not null && ((waves = At(look.Waves)) is null || (rubble = At(look.Rubble)) is null))
                    return null;
                float onTop = look.Print is null ? 0 : weights.Ground(look.Numbers);
                var half = new Vector3(0.5f);
                return Paint(n, n, (x, y) =>
                {
                    var uv = weights.Uv(x, y);
                    var weight = weights.At(uv);
                    float patch = patches.At(uv * look.Patches.Tiling).X;
                    // A gust takes the place of the ripples and flattens the ground: by its mean, since it moves and this doesn't.
                    float gust = split.Mean(weight.Y, patch), left = 1 - (1 - 2 * GustSlope) * gust;
                    var slope = (swell.At(uv * look.Swell.Tiling) - half) * (1 - gust);
                    if (dunes is not null)
                        slope += (dunes.At(uv * look.Dunes!.Value.Tiling) - half) * left;
                    if (waves is not null && rubble is not null)
                    {
                        // The ground is on top at one strength everywhere: what it has too much or too little here.
                        float share = look.Numbers.Waves(weight.X, patch);
                        slope += (waves.At(uv * look.Waves.Tiling) - half) * (share * left) + (rubble.At(uv * look.Rubble.Tiling) - half) * ((1 - share) * left - onTop);
                    }
                    return slope + half;
                });
            }
            case "mask" when recipe.Weights is { } weights:
            {
                int n = Side(weights, MaskTexels, 2048);
                if (Picture.Of(source(look.Patches), n * weights.Tiling / MathF.Max(look.Patches.Tiling.X, look.Patches.Tiling.Y)) is not { } patches || Split() is not { } split)
                    return null;
                return Paint(n, n, (x, y) =>
                {
                    var uv = weights.Uv(x, y);
                    var weight = weights.At(uv);
                    float patch = patches.At(uv * look.Patches.Tiling).X, gust = split.Share(weight.Y, patch);
                    return look.Print is null ? new Vector3(look.Numbers.Waves(weight.X, patch), gust, 0) : new Vector3(gust, look.Numbers.Blood(weight.Z), 0);
                });
            }
            case "print" when recipe.Weights is { } weights && look.Print is { } print:
            {
                int n = Side(weights, PrintTexels, 4096);
                // How often the print's own UV goes round while the first goes round once.
                float times = weights.Turns() * MathF.Sqrt(print.Tiling.X * print.Tiling.Y);
                if (Picture.Of(source(print), n * weights.Tiling / times) is not { } picture)
                    return null;
                return Paint(n, n, (x, y) => picture.At(weights.PrintAt(weights.Uv(x, y)) * print.Tiling));
            }
        }
        return null;
    }

    /// <summary>A DS3 texture, repeating, at the mip level that fits the texels it is drawn with.</summary>
    private sealed class Picture
    {
        private readonly ColorRgba32[] _pixels;
        private readonly int _w, _h;

        private Picture(ColorRgba32[] pixels, int w, int h) => (_pixels, _w, _h) = (pixels, w, h);

        public static Picture? Of(TPF.Texture t, float texels)
        {
            int levels = DdsMips.Read(t.Bytes) is { } info ? Math.Max(0, (int)MathF.Round(MathF.Log2(info.Width / MathF.Max(texels, 1)))) : 0;
            var (pixels, w, h) = MapSkyFades.Decode(DdsMips.Drop(t.Bytes, levels));
            return pixels is null || w <= 0 || h <= 0 || pixels.Length < w * h ? null : new Picture(pixels, w, h);
        }

        public Vector3 At(Vector2 uv)
        {
            float fx = (uv.X - MathF.Floor(uv.X)) * _w - 0.5f, fy = (uv.Y - MathF.Floor(uv.Y)) * _h - 0.5f;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
            float tx = fx - x0, ty = fy - y0;
            Vector3 T(int x, int y)
            {
                var c = _pixels[(y + _h) % _h * _w + (x + _w) % _w];
                return new Vector3(c.r, c.g, c.b) / 255f;
            }
            return Vector3.Lerp(Vector3.Lerp(T(x0, y0), T(x0 + 1, y0), tx), Vector3.Lerp(T(x0, y0 + 1), T(x0 + 1, y0 + 1), tx), ty);
        }

        /// <summary>How often each value is in its red channel, summing to 1.</summary>
        public float[] Values()
        {
            var count = new int[256];
            foreach (var p in _pixels)
                count[p.r]++;
            return [.. count.Select(n => n / (float)_pixels.Length)];
        }
    }
}
