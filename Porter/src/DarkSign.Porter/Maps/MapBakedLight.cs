using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The light a ported DS3 map's pieces get from around them, built from DS3's own baked light (Devin, 2026-11-12: "no
/// real shadows on any of the maps", tunnels as bright as outside). Up to now every DS3 map was lit by one even grey
/// light volume (<see cref="MapEnvironment"/>, PR #150): the same sky light in Firelink's tunnels as on the cliffs.
/// <para>What the two games keep (map-diag lightvol on Devin's PC, 2026-11-12):</para>
/// <list type="bullet">
/// <item>DS3 bakes light into per-piece lightmaps (g_DOLTexture1/2) and into light probes per map (.btpb: 14k to
/// 434k probes 1.5 to 2 m apart, each a first-order spherical harmonic in RGB plus the share of sun reaching it).
/// Elden Ring still has the DS3-style lightmap materials, but none of their shaders is in any shader binder, so DS3's
/// lightmaps cannot be drawn.</item>
/// <item>Elden Ring lights map pieces from light volumes (GIIV): per environment map point, four BC7 volume textures
/// W, X, Y and Z spanning the environment box of the same number (the colosseum's 120 x 172 x 156 texels span its
/// 246 x 350 x 316 m box: 2.05, 2.035, 2.026 m a texel; Stormveil's 4500 m box takes 75 m texels). Texture rows go up
/// (Stormveil's alpha rises from 7 in row 0 to 56 at the top). W's colour never drops below 127 and its brightest
/// channel sits at 250 on average while its alpha spreads 0 to 105; Y follows W (alpha correlation 0.87 to 0.99) at
/// about 0.87 of it in open arenas, which is exactly the up-facing first-order term of light from the sky: so each
/// texture holds one spherical harmonic coefficient, its colour as 128 + 127 * c / |c| and its size in alpha
/// (W = order 0, X/Y/Z = the x, y and z terms of order 1).</item>
/// </list>
/// So this fills a light volume of the map's own, in Elden Ring's encoding: next to walls, floors and rocks with the
/// light DS3's lightmaps give them (<see cref="MapSurfaceLight"/>), in the air between with DS3's probes, which light
/// DS3's objects and characters, on one scale (<see cref="LightScale"/>): a new environment point and box (number <see cref="PointNumber"/>) over
/// the area the probes cover, inside the catch-all box <see cref="MapLighting.AddAmbient"/> keeps for the far
/// scenery. Indoors and under roofs the volume is as dark as DS3 baked it; Elden Ring's sun and its shadows do the rest.
/// <para>Assumptions not yet seen in game: texture columns run along +x and slices
/// along +z; a smaller box with a higher UnkT34 wins over the catch-all box, as Stormveil's rooms
/// (UnkT34 11 to 22) sit inside its catch-all box (0). How the textures hold light is read from Elden Ring's
/// shader (<see cref="Encode"/>).</para>
/// </summary>
public static class MapBakedLight
{
    /// <summary>The environment point and box number of the baked volume (GIIV0900); no vanilla map uses 900.</summary>
    public const int PointNumber = 900;
    public static string PointName => $"Env_Point{PointNumber:D3}";
    public static string BoxName => $"Env_Box{PointNumber:D3}";
    public static string VolumeTag => $"GIIV{PointNumber:D4}";

    /// <summary>Texels in the high detail volume at most (the colosseum's holds 3.2 million).</summary>
    public const int MaxTexels = 3_300_000;
    public const float MinTexel = 2f;
    public const float Margin = 6f;

    /// <summary>One detail level of the baked volume: size in texels and the four textures' pixel data (BC7, slice by slice).</summary>
    public sealed record Level(int W, int H, int D, Dictionary<char, byte[]> Bc7);

    /// <summary>The baked volume of one map: its box and the three detail levels.</summary>
    public sealed class Volume
    {
        /// <summary>The environment point and box number the volume belongs to (its textures are GIIV{Number:D4}).</summary>
        public int Number { get; init; } = PointNumber;
        public string Tag => $"GIIV{Number:D4}";
        public required Vector3 Min { get; init; }
        public required Vector3 Size { get; init; }
        public required Dictionary<string, Level> Levels { get; init; }
        /// <summary>How bright the reflection cube is made, against the host's even grey (the probes' median).</summary>
        public float CubeScale { get; init; } = 1;
        /// <summary>DS3's own cube for the place (<see cref="MapReflections"/>), used instead of the even grey one.</summary>
        public MapReflections.Reflection? Reflection { get; set; }
        /// <summary>The map-wide volume only: its open sky against the host colosseum's, as light (<see cref="HostSky"/>). <see cref="MapEnvironment.Write"/> dims the host's even light for the far scenery and its
        /// reflection cube by it, so the map is lit on one scale inside and outside the probed area.</summary>
        public float HostDim { get; init; } = 1;
        public string Summary { get; init; } = "";
    }

    /// <summary>A DS3 light probe in Elden Ring's terms: position and the four coefficients W, X, Y, Z (RGB each).</summary>
    public readonly record struct Probe(Vector3 Position, float[] Sh, int SunMask);

    /// <summary>The DS3 map's probe file: the first of its .btpb files (m30 has a second, another state of the map).</summary>
    public static string? ProbePath(GameArchives ds3, MapId ds3Id)
    {
        var prefix = $"/map/{ds3Id}/";
        return ds3.Entries.Where(e => e.Path is not null && e.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                                      && e.Path.Contains(".btpb", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Path!).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    /// <summary>
    /// DS3's probes with their coefficients put in Elden Ring's order. DS3 writes the first-order terms in the standard
    /// order of real spherical harmonics, y z x, which with DS3's y up is: up, z, x. Measured on DS3's files: under
    /// Undead Settlement's open sky (map 3, mostly sky light) term 1 is 0.88 of order 0, the 0.87 an evenly lit sky
    /// gives the up term; on Firelink Shrine (map 1, strong low sun) terms 1 and 3 are 0.31 and 0.41, and only with
    /// term 1 as up does the light come from where DS3's light set 0 puts the sun (36 degrees above the horizon against
    /// its 33; with term 3 as up it would be 52). Builds up to 1.0.44x took whichever term was largest under open sky
    /// as up, which on map 1 was the sunward x term: its volumes lit walls facing the sun as if they were floors under
    /// the sky and the floors as walls.
    /// <para>
    /// The probe file is in the map's own space, like the map's collisions and light file: DS3's map offset
    /// (<see cref="MapNavmesh.MapOffset"/>) moves it into the layout's (world) space, its first-order terms turned
    /// with it. Measured on DS3's files, enemies and start points with a probe within about 4 m: m40 21 of 110 as
    /// written, 91 moved; m31 0 of 181, 179 moved (m30 has no offset). Up to 1.0.422 the volumes were left in the
    /// map's own space: map 1's turned 28 degrees and 200 m off, map 3's turned 156 degrees and some 600 m off, so
    /// the shade DS3 baked for rooms and cliffs fell on open ground and the other way round.
    /// Positions are then checked against the DS3 layout: if mirroring z holds more than twice as many of the map's
    /// enemies and start points, the probes are mirrored (from 1.0.299's reading of the header box; with the offset
    /// applied no DS3 map needs it).
    /// </para>
    /// </summary>
    public static List<Probe> ReadProbes(BTPB btpb, MSB3? ds3Msb, List<string> notes)
    {
        var raw = btpb.Groups.SelectMany(g => g.Probes).ToList();
        if (raw.Count == 0)
            return [];
        var offset = MapNavmesh.MapOffset(ds3Msb);
        var placed = raw.Select(p => offset is { } m ? Vector3.Transform(p.Position, m) : p.Position).ToList();
        if (offset is { } off)
            notes.Add(FormattableString.Invariant($"moved by DS3's map offset ({off.M41:0.#}, {off.M42:0.#}, {off.M43:0.#}, turned {MapLighting.OffsetDegrees(ds3Msb):0.#} degrees)"));
        bool mirrorZ = false;
        if (ds3Msb is not null)
        {
            var places = ds3Msb.Parts.Enemies.Select(e => e.Position).Concat(ds3Msb.Parts.Players.Select(p => p.Position)).ToList();
            var (min, max) = MapLighting.Bounds(placed);
            int Inside(bool mirror) => places.Count(p =>
            {
                var q = mirror ? p with { Z = -p.Z } : p;
                return q.X >= min.X - 10 && q.X <= max.X + 10 && q.Y >= min.Y - 10 && q.Y <= max.Y + 10 && q.Z >= min.Z - 10 && q.Z <= max.Z + 10;
            });
            int straight = Inside(false), mirrored = Inside(true);
            mirrorZ = mirrored > straight * 2 && mirrored > 3;
            notes.Add($"{straight} of {places.Count} enemies and start points inside the probes' box{(mirrorZ ? $", {mirrored} with z mirrored: mirrored" : "")}");
        }

        // Which first-order term points up: the largest mean (against order 0) under open sky.
        var open = raw.Where(p => p.LightMask >= 768).ToList();
        if (open.Count < 20)
            open = raw;
        static float Lum(short[] c, int k) => 0.2126f * c[k * 3] + 0.7152f * c[k * 3 + 1] + 0.0722f * c[k * 3 + 2];
        var means = new double[4];
        foreach (var p in open)
        {
            float l0 = MathF.Max(1, Lum(p.Coefficients, 0));
            for (int k = 1; k < 4; k++)
                means[k] += Lum(p.Coefficients, k) / l0;
        }
        for (int k = 1; k < 4; k++)
            means[k] /= open.Count;
        int guessed = Enumerable.Range(1, 3).OrderByDescending(k => Math.Abs(means[k])).First();
        const int up = 1;
        int ix = up == 1 ? 3 : 1;
        int iz = up == 1 ? 2 : up == 2 ? 3 : 2;
        float upSign = means[up] < 0 ? -1 : 1;
        // A negative up term is the Condon-Shortley sign, which also turns x around (y and x carry it, z doesn't).
        float xSign = up == 1 && upSign < 0 ? -1 : 1;
        float zSign = mirrorZ ? -1 : 1;
        notes.Add(FormattableString.Invariant($"first-order terms against order 0 under open sky: {means[1]:0.00} {means[2]:0.00} {means[3]:0.00}; up = term {up}{(upSign < 0 ? " (negative)" : "")}, x = term {ix}, z = term {iz}")
                  + (guessed != 1 ? $" (DS3's order; the old guess would have taken term {guessed} as up)" : " (DS3's order)"));

        var probes = new List<Probe>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            var p = raw[i];
            var sh = new float[12];
            var c = p.Coefficients;
            for (int ch = 0; ch < 3; ch++)
            {
                sh[ch] = c[ch] * Ds3EvenShare;
                var v = new Vector3(xSign * c[ix * 3 + ch], upSign * c[up * 3 + ch], zSign * c[iz * 3 + ch]) * Ds3DirectedShare;
                // The first-order terms are a direction: they turn with the map (the offset's translation doesn't apply).
                if (offset is { } m)
                    v = Vector3.TransformNormal(v, m);
                sh[3 + ch] = v.X;
                sh[6 + ch] = v.Y;
                sh[9 + ch] = v.Z;
            }
            var pos = mirrorZ ? placed[i] with { Z = -placed[i].Z } : placed[i];
            probes.Add(new Probe(pos, sh, p.LightMask));
        }
        return probes;
    }

    /// <summary>
    /// Where DS3's baked sunlight comes from, read off the probes (in whatever space they were read in): the yaw (radians,
    /// Elden Ring's convention, 0 along +z, pi/2 along +x) whose horizontal direction the probes' first-order terms lean
    /// towards most, summed over every probe that sees light, and how strongly (that lean against order 0, 0 to about
    /// 0.5; map 1's is 0.37, map 3's sky-lit probes 0.1). The map's sun should shine from about there: it is a check on
    /// <see cref="MapAtmosphere.SunTurn"/> for the port log. Null without probes.
    /// </summary>
    public static (float Yaw, float Strength)? SunYawFromProbes(IReadOnlyList<Probe> probes)
    {
        double x = 0, z = 0, l0 = 0;
        foreach (var p in probes)
        {
            float w = 0.2126f * p.Sh[0] + 0.7152f * p.Sh[1] + 0.0722f * p.Sh[2];
            if (w < 5 * Ds3EvenShare)
                continue;
            x += 0.2126f * p.Sh[3] + 0.7152f * p.Sh[4] + 0.0722f * p.Sh[5];
            z += 0.2126f * p.Sh[9] + 0.7152f * p.Sh[10] + 0.0722f * p.Sh[11];
            l0 += w;
        }
        if (l0 <= 0)
            return null;
        // Against the file's own numbers, order 1 over order 0.
        return ((float)Math.Atan2(x, z), (float)(Math.Sqrt(x * x + z * z) / l0) * Ds3EvenShare / Ds3DirectedShare);
    }

    /// <summary>
    /// How bright a probe's light is (largest channel): the light it gives a surface, max(n . XYZ + W, 0), averaged over
    /// every direction n. That is W while the direction is no larger than W, and (|XYZ| + W)^2 / (4 |XYZ|) past it, where
    /// surfaces turned away get none (DS3's open sky: W 0.28 and Y 0.98 times nearly equal numbers).
    /// </summary>
    public static float Brightness(float[] sh)
    {
        float most = 0;
        for (int ch = 0; ch < 3; ch++)
        {
            float w = MathF.Max(sh[ch], 0), v = MathF.Sqrt(sh[3 + ch] * sh[3 + ch] + sh[6 + ch] * sh[6 + ch] + sh[9 + ch] * sh[9 + ch]);
            most = MathF.Max(most, v <= w ? w : (v + w) * (v + w) / (4 * v));
        }
        return most;
    }

    /// <summary>
    /// Whether a probe is lit from below: its direction (as DS3's file has it) points down by more than half its even
    /// light. DS3's probes hold the sky's light only, no light a floor throws back, so light from below has come up
    /// through a hole in the map: under 88 rooms of all 15 maps the probes are lit (up against even -0.9 to -1.4, the
    /// open sky's is +0.5 to +1.4) while those above the same floor are black (cube-places.tsv, 2026-12-24). DS3 never
    /// shows it, as nobody stands there; spread over a volume it lit the floors and the foot of the walls.
    /// </summary>
    public static bool LitFromBelow(Probe p)
    {
        static float Lum(float[] c, int k) => 0.2126f * c[k] + 0.7152f * c[k + 1] + 0.0722f * c[k + 2];
        return Lum(p.Sh, 6) / Ds3DirectedShare < -0.5f * Lum(p.Sh, 0) / Ds3EvenShare;
    }

    /// <summary>The brightness (<see cref="Brightness"/>) DS3's open sky has: the 75th percentile under open sky.</summary>
    public static float OpenSky(IReadOnlyList<Probe> probes)
    {
        var open = probes.Where(p => p.SunMask >= 768).ToList();
        if (open.Count < 20)
            open = probes.ToList();
        var v = open.Select(p => Brightness(p.Sh)).Order().ToArray();
        return v.Length == 0 ? 1 : MathF.Max(1, v[(int)(v.Length * 0.75)]);
    }

    /// <summary>
    /// DS3 light per unit of a .btpb coefficient: the file's 16-bit whole numbers read as fixed point with 1024 = 1.
    /// Read from a DS3 frame (High Wall, bonfire 3001950, 2026-12-24): the player's probe light arrives in the shader as
    /// up 0.214 and even 0.0599 beside probes of about 449 and 435, which is 449 x <see cref="Ds3DirectedShare"/> and
    /// 435 x <see cref="Ds3EvenShare"/>, times the map's SH Color Scale 0.5, over 1024.
    /// </summary>
    public const float Ds3ProbeUnit = 1 / 1024f;

    /// <summary>
    /// What DS3 makes of a probe's coefficients before its shader adds them up as max(n . XYZ + W, 0): order 0 times the
    /// spherical harmonics constant 1/2 sqrt(1/pi) = 0.282 and order 1 times sqrt(3/pi) = 0.977 (twice its constant).
    /// Measured in the same frame: direction counts 3.46 times order 0 (3.1 to 3.6 over six objects); 0.977 / 0.282 =
    /// 3.46. Written with equal shares (7eecf80, never shipped) a wall sideways to the light got 3.5 times too much and
    /// a floor under open sky 1.6 times.
    /// </summary>
    public const float Ds3EvenShare = 0.28209479f, Ds3DirectedShare = 0.97720502f;

    /// <summary>
    /// Elden Ring volume light per unit of DS3 probe value, before the map's sky scale
    /// (<see cref="MapLightScale.Scale.Sky"/>): a texel's coefficients are DS3's probe coefficients times this times
    /// that scale, as plain numbers (<see cref="Encode"/>). It is the rule the lamps follow
    /// (<see cref="MapLampStrength.LampShare"/>): the light scale is set on the sun, Elden Ring divides its directional
    /// lights by pi and DS3 doesn't, and Elden Ring's volumes, like its lamps, aren't divided, so they take DS3's light
    /// over pi. The sky scale holds the map's SH Color Scale over the High Wall's, whose own comes back in here.
    /// <para>Up to now the scale was 0.17 alpha per DS3 unit with brightness written on a 2.2 curve
    /// (AlphaPerDs3Sky, VolumeGamma), both fitted in game while the alpha was taken for a linear or 2.2 value.
    /// Read back with the real curve that put DS3's open skies, which are within a factor of 3 of each other,
    /// a factor of 70 apart (Firelink 0.70, Farron Keep 0.11, the High Wall 0.010, the Cathedral 0.0096; now 0.111,
    /// 0.079, 0.040 and 0.038), so Firelink's lit halls came out several times too bright and every place on the High
    /// Wall and in the Cathedral too dark.</para>
    /// </summary>
    public const float LightPerDs3Probe = Ds3ProbeUnit * MapLightScale.Ds3ReferenceSh * MapLampStrength.LampShare;

    /// <summary>Elden Ring volume light per unit of DS3 probe value on a map with sky scale <paramref name="skyScale"/>.</summary>
    public static float LightScale(float skyScale) => skyScale * LightPerDs3Probe;

    /// <summary>Stops the alpha spans: alpha 0 is 2^-10 of light, 255 is 2^10 (Elden Ring's volume shader).</summary>
    public const float AlphaStops = 20;

    /// <summary>The size of light alpha byte <paramref name="alpha"/> stands for: 2^(20 (alpha / 255 - 0.5)).</summary>
    public static float SizeOf(float alpha) => MathF.Pow(2, AlphaStops * (alpha / 255f - 0.5f));

    /// <summary>The alpha (not rounded) for a size of light: 255 ((log2 size + 10) / 20).</summary>
    public static float AlphaOf(float size) => 255f * (MathF.Log2(size) / AlphaStops + 0.5f);

    /// <summary>One channel of a texel back as light: size of its alpha times 2 (colour / 255 - 0.5).</summary>
    public static float Decode(byte colour, byte alpha) => SizeOf(alpha) * 2 * (colour / 255f - 0.5f);

    /// <summary>The brightest channel of a W texel as light, the way <see cref="OpenSky"/> measures DS3's probes.</summary>
    public static float Light(BCnEncoder.Shared.ColorRgba32 p) =>
        MathF.Max(Decode(p.r, p.a), MathF.Max(Decode(p.g, p.a), Decode(p.b, p.a)));

    /// <summary>A texel count per axis that is a multiple of 4 (BC7 blocks) for width and height.</summary>
    private static int Round4(float v) => Math.Max(4, (int)MathF.Round(v / 4) * 4);

    /// <summary>
    /// Bakes the probes into the three detail levels of a volume over the area they cover. <paramref name="scale"/>
    /// is Elden Ring light per unit of DS3 probe value (<see cref="LightScale"/>); <paramref name="hostDim"/> is the
    /// map's open sky over the host volume's own, as light, kept on the volume for <see cref="MapEnvironment.Write"/>;
    /// <paramref name="surfaces"/> DS3's lightmap light, laid over the probes' next to the surfaces it was baked on
    /// (<see cref="LightVolumeMath.LaySurfaces"/>).
    /// </summary>
    public static Volume Bake(IReadOnlyList<Probe> probes, float scale, float hostDim = 1, MapSurfaceLight.Surfaces? surfaces = null)
    {
        var (min, size, texel) = Extent(probes);
        // The high level's texel counts fix the box: the other levels span the same box with fewer texels.
        int hw = Round4(size.X / texel), hh = Round4(size.Y / texel), hd = Math.Max(4, (int)MathF.Round(size.Z / texel));
        size = new Vector3(hw * texel, hh * texel, hd * texel);
        min -= size / 2;

        float sky = OpenSky(probes);
        var points = probes.Select(p => (p.Position, p.Sh)).ToList();
        var levels = new Dictionary<string, Level>();
        int laid = 0;
        foreach (var (name, div) in new[] { ("high", 1), ("middle", 2), ("low", 4) })
        {
            int w = Round4(hw / (float)div), h = Round4(hh / (float)div), d = Math.Max(1, (int)MathF.Round(hd / (float)div));
            var step = new Vector3(size.X / w, size.Y / h, size.Z / d);
            float radius = MathF.Max(3 * MathF.Max(step.X, MathF.Max(step.Y, step.Z)), 6);
            var (field, texels) = Field(points, scale, surfaces?.Points, surfaces?.Scale ?? 0, Matrix4x4.Identity, min, step, w, h, d, radius);
            laid = Math.Max(laid, texels);
            levels[name] = new Level(w, h, d, Encode(field, w, h, d, 1));
        }
        var l0 = probes.Select(p => Brightness(p.Sh)).Order().ToArray();
        float median = l0.Length == 0 ? sky : l0[l0.Length / 2];
        var high = levels["high"];
        return new Volume
        {
            Min = min,
            Size = size,
            Levels = levels,
            CubeScale = Math.Clamp(median / sky, 0.1f, 1f),
            HostDim = hostDim,
            Summary = FormattableString.Invariant(
                $"{probes.Count:N0} DS3 probes ({probes.Count(p => p.SunMask == 0):N0} without sun) baked into a {size.X:0} x {size.Y:0} x {size.Z:0} m volume at {min.X:0},{min.Y:0},{min.Z:0}, ")
                + FormattableString.Invariant($"{high.W} x {high.H} x {high.D} texels ({size.X / high.W:0.0} m); DS3 open sky {sky:0} = light {sky * scale:0.####} (alpha {AlphaOf(sky * scale):0}), median probe at {median / sky:0.00} of it")
                + (laid > 0 ? $"; {laid:N0} texels lit by DS3's lightmaps" : ""),
        };
    }

    /// <summary>The area the probes cover, with a margin: its centre, its size and the high detail volume's texel.</summary>
    private static (Vector3 Centre, Vector3 Size, float Texel) Extent(IReadOnlyList<Probe> probes)
    {
        var (min, max) = MapLighting.Bounds(probes.Select(p => p.Position).ToList());
        var size = max - min + new Vector3(2 * Margin);
        return ((min + max) / 2, size, MathF.Max(MinTexel, MathF.Cbrt(size.X * size.Y * size.Z / MaxTexels)));
    }

    /// <summary>
    /// A volume level's coefficients as Elden Ring light: the probes spread over it, and DS3's lightmap light laid over
    /// them next to the surfaces it lights. The texels surfaces lit are counted.
    /// </summary>
    internal static (float[] Field, int Laid) Field(IReadOnlyList<(Vector3 Position, float[] Sh)> probes, float probeScale,
        IReadOnlyList<MapSurfaceLight.Lit>? surfaces, float surfaceScale, Matrix4x4 toLocal, Vector3 origin, Vector3 texel, int w, int h, int d, float radius)
    {
        var field = LightVolumeMath.Spread(probes, origin, texel, w, h, d, 12, radius);
        for (int i = 0; i < field.Length; i++)
            field[i] *= probeScale;
        return (field, surfaces is null ? 0 : LightVolumeMath.LaySurfaces(field, surfaces, toLocal, origin, texel, w, h, d, surfaceScale));
    }

    /// <summary>
    /// The four textures of a level from the spread coefficients, in Elden Ring's own encoding, read from its volume
    /// shader GXEnvMapRegion[Box][Diff] (PC loop, 2026-12-24, reports/ds3-shaders on claude/blue-shade-ab-reports,
    /// "Baked light volumes"): per texture, with alpha and colour read as 0 to 1,
    /// <c>coefficient = 2^(20 (a - 0.5)) * 2 (rgb - 0.5)</c>, and the light on a surface with normal n is
    /// <c>max(n.x X + n.y Y + n.z Z + W, 0)</c> times the region's DiffuseColorScale and the frame's pre-exposure,
    /// with no division by pi and no spherical harmonics constant. DS3's own volume shader (GXEnvMapRegion_IvDiff)
    /// does the same with plain numbers, so DS3's probe coefficients go in as they are, times
    /// <paramref name="scale"/> (<see cref="LightScale"/>).
    /// <para>So per texel and coefficient c (r, g, b): size = its largest channel, alpha = 255 ((log2 size + 10) / 20)
    /// rounded up, colour = 127.5 + 127.5 c / the size that alpha stands for, which brings the light back to within
    /// a colour step. One alpha step is a factor of 1.056; light under 2^-10 (alpha 0) is written at alpha 0 with a
    /// smaller colour.</para>
    /// <para>Up to now the alpha was taken for linear (to 1.0.4xx) and then for brightness to the power 1/2.2
    /// (VolumeGamma, inferred from how Stormveil's room alphas spread against its open sky): on the real curve
    /// Stormveil's rooms (alpha 2 to 20 against 55 outdoors) are 1/17 to 1/6 of its open sky, the same range as their
    /// reflection cubes (1/15 to 1/150), so no curve was needed. Order 0 also no longer has a floor (3% of open sky in
    /// alpha, which on the real curve was 0.04% of Firelink's open sky but 10% of the High Wall's): DS3 has none, and
    /// DS3's lamps draw since #513.</para>
    /// </summary>
    internal static Dictionary<char, byte[]> Encode(float[] field, int w, int h, int d, float scale)
    {
        var result = new Dictionary<char, byte[]>();
        for (int k = 0; k < 4; k++)
        {
            var rgba = new byte[w * h * d * 4];
            Parallel.For(0, d, z =>
            {
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int src = ((z * h + y) * w + x) * 12 + k * 3;
                        float r = field[src] * scale, g = field[src + 1] * scale, b = field[src + 2] * scale;
                        var (cr, cg, cb, a) = Texel(r, g, b);
                        int o = ((z * h + y) * w + x) * 4;
                        (rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]) = (cr, cg, cb, a);
                    }
            });
            result["WXYZ"[k]] = LightVolumeMath.EncodeBc7Volume(rgba, w, h, d);
        }
        return result;
    }

    /// <summary>One coefficient (light, r g b) as an Elden Ring volume texel (<see cref="Encode"/>).</summary>
    public static (byte R, byte G, byte B, byte A) Texel(float r, float g, float b)
    {
        float m = MathF.Max(MathF.Abs(r), MathF.Max(MathF.Abs(g), MathF.Abs(b)));
        // Rounded up, so the colour of the largest channel stays within 255.
        int a = m <= SizeOf(0) ? 0 : Math.Clamp((int)MathF.Ceiling(AlphaOf(m) - 1e-3f), 0, 255);
        float size = SizeOf(a);
        byte C(float c) => (byte)Math.Clamp(MathF.Round(127.5f + 127.5f * c / size), 0, 255);
        return (C(r), C(g), C(b), (byte)a);
    }

    /// <summary>The host colosseum's open-sky light when its volume can't be read: alpha 56, colour 250.</summary>
    public const float DefaultHostSky = 0.0197f;

    /// <summary>The host light volume's open-sky light: its W texels' brightest channel as light
    /// (<see cref="Light"/>) at the 95th percentile (high detail, time 00).</summary>
    public static float HostSky(GameArchives er, MapId host)
    {
        var path = MapEnvironment.Binders(er, host).FirstOrDefault(p => p.Contains("_envmap_00_high_", StringComparison.OrdinalIgnoreCase));
        if (path is null)
            return DefaultHostSky;
        var bnd = BND4.Read(er.Read(path));
        foreach (var f in bnd.Files)
        {
            var inner = DCX.Is(f.Bytes) ? DCX.Decompress(f.Bytes) : f.Bytes;
            if (!TPF.Is(inner))
                continue;
            foreach (var t in TPF.Read(inner).Textures)
                if (t.Name.Contains("_GIIV", StringComparison.OrdinalIgnoreCase) && t.Name.EndsWith("_W", StringComparison.OrdinalIgnoreCase)
                    && MapLightDiag.DecodeVolume(t.Bytes) is { } v)
                {
                    var light = v.Px.Select(p => Light(p)).Order().ToArray();
                    return Math.Clamp(light[(int)(light.Length * 0.95)], SizeOf(20), SizeOf(200));
                }
        }
        return DefaultHostSky;
    }

    /// <summary>
    /// port-maps step: bakes the DS3 map's probes and adds the volume's environment point and box to the layout.
    /// Returns the volume (null when there is none) and a line for the log. Runs after <see cref="MapLighting.AddAmbient"/>.
    /// </summary>
    /// <para>Then every room DS3's layout marks out gets a volume and reflection cube of its own
    /// (<see cref="MapLightAreas"/>), over the map-wide one. The first volume returned is the map-wide one.</para>
    public static (List<Volume> Volumes, string Line) Build(GameArchives ds3, GameArchives er, MapId ds3Id, MapId hostId, MSBE msb, MSB3? ds3Msb)
    {
        var path = ProbePath(ds3, ds3Id);
        if (path is null)
            return ([], "baked light: the DS3 map has no light probe file; the map keeps one even light volume");
        var hostPoint = msb.Regions.EnvironmentMapPoints.FirstOrDefault();
        var hostBox = msb.Regions.EnvironmentMapEffectBoxes.FirstOrDefault();
        if (hostPoint is null || hostBox is null)
            return ([], "baked light: the layout has no environment region to copy (ambient light step failed?); none written");
        var notes = new List<string>();
        var probes = ReadProbes(BTPB.Read(ds3.Read(path)), ds3Msb, notes);
        if (SunYawFromProbes(probes) is { } sun)
            notes.Add(FormattableString.Invariant($"DS3's baked sunlight leans towards yaw {sun.Yaw * 180 / MathF.PI:0} degrees (strength {sun.Strength:0.00}; the sun line of 'atmosphere:' should be near it when the strength is 0.2 or more)"));
        if (probes.Count < 8)
            return ([], $"baked light: {ItemText.Leaf(path)} has {probes.Count} probes; the map keeps one even light volume");
        // DS3's sky against DS3's sun, on the scale the port's sun has (LightScale).
        float colosseumSky = HostSky(er, hostId);
        // One DS3 light scale for every map, with DS3's own share of its probes (MapLightScale).
        var lightScale = MapLightScale.For(ds3, er, ds3Id);
        float sunScale = lightScale.Sky;
        float scale = LightScale(sunScale);
        float openSky = OpenSky(probes) * scale;
        notes.Insert(0, FormattableString.Invariant($"open sky on DS3's one light scale: DS3's {OpenSky(probes):0} x sky scale {sunScale:0.###} x {LightPerDs3Probe} = light {openSky:0.####}, alpha {AlphaOf(openSky):0} (the colosseum's own is {colosseumSky:0.####}; the even light past the probes and the reflections are set to {openSky / colosseumSky:0.##} times the colosseum's)"));
        int all = probes.Count;
        probes.RemoveAll(LitFromBelow);
        if (all > probes.Count)
            notes.Add($"{all - probes.Count:N0} probes left out, lit from under a floor");
        MapSurfaceLight.Surfaces? surfaces = null;
        float ds3Sky = OpenSky(probes);
        if (ds3Msb is not null)
        {
            var (_, _, texel) = Extent(probes);
            var (places, placesLine) = MapLightPlaces.Read(ds3, ds3Id, ds3Msb);
            if (places is not null)
            {
                notes.Add(placesLine!);
                probes = [.. probes.Select(p => places.At(p.Position) is { } place && place.Probes != 1 ? p with { Sh = [.. p.Sh.Select(c => c * place.Probes)] } : p)];
            }
            var (read, surfaceLine) = MapSurfaceLight.Build(ds3, ds3Id, ds3Msb, MapLightAreas.AreaPerPoint(ds3Msb, texel), lightScale.Light, places);
            surfaces = read;
            notes.Add(surfaceLine);
        }
        var volume = Bake(probes, scale, openSky / colosseumSky, surfaces);
        var templatePoint = (MSBE.Region.EnvironmentMapPoint)hostPoint.DeepCopy();
        var templateBox = (MSBE.Region.EnvironmentMapEffectBox)hostBox.DeepCopy();

        var point = (MSBE.Region.EnvironmentMapPoint)hostPoint.DeepCopy();
        point.Name = PointName;
        var positions = probes.Select(p => p.Position).ToList();
        point.Position = new Vector3(Median(positions.Select(p => p.X)), Median(positions.Select(p => p.Y)), Median(positions.Select(p => p.Z)));
        var box = (MSBE.Region.EnvironmentMapEffectBox)hostBox.DeepCopy();
        box.Name = BoxName;
        box.Shape = new MSB.Shape.Box { Width = volume.Size.X, Height = volume.Size.Y, Depth = volume.Size.Z };
        // A box region stands on the centre of its bottom face.
        box.Position = new Vector3(volume.Min.X + volume.Size.X / 2, volume.Min.Y, volume.Min.Z + volume.Size.Z / 2);
        box.Rotation = Vector3.Zero;
        box.TransitionDist = 5;
        // Over the catch-all box (0), under DS3's rooms (MapLightAreas.PriorityBase and up): in Stormveil the box
        // with the larger UnkT34 wins (catch-all 0, areas 11 to 17, rooms 19 to 34). Up to 1.0.4xx this was 30.
        box.UnkT34 = MapAreaPriority;
        if (box.UnkT0A >= 0)
            box.UnkT0A = PointNumber;
        msb.Regions.EnvironmentMapPoints.RemoveAll(p => p.Name == PointName);
        msb.Regions.EnvironmentMapEffectBoxes.RemoveAll(b => b.Name == BoxName);
        msb.Regions.EnvironmentMapPoints.Add(point);
        msb.Regions.EnvironmentMapEffectBoxes.Add(box);
        var volumes = new List<Volume> { volume };
        var line = $"baked light: {ItemText.Leaf(path)}: {volume.Summary}; {string.Join("; ", notes)}";
        if (ds3Msb is null)
            line += "\n  light areas: no DS3 layout to read rooms from";
        else
        {
            var (areas, areaLine) = MapLightAreas.Build(ds3Msb, probes, msb, templatePoint, templateBox, scale, ds3Sky, surfaces);
            volumes.AddRange(areas);
            line += "\n  " + areaLine;
        }
        return (volumes, line);
    }

    /// <summary>UnkT34 of the map-wide volume's box: above the catch-all box's 0, below every ported room.</summary>
    public const short MapAreaPriority = 5;

    private static float Median(IEnumerable<float> values)
    {
        var v = values.Order().ToArray();
        return v.Length == 0 ? 0 : v[v.Length / 2];
    }

    /// <summary>The level a binder path is for ("high", "middle", "low"), or null.</summary>
    public static string? LevelOf(string binderPath) =>
        new[] { "high", "middle", "low" }.FirstOrDefault(l => binderPath.Contains($"_{l}_", StringComparison.OrdinalIgnoreCase));

    /// <summary>A copy of a host light volume texture (DDS with the DX10 header) holding another volume's BC7 data.</summary>
    public static byte[] VolumeDds(byte[] hostDds, int w, int h, int d, byte[] bc7)
    {
        var (offset, _) = MapEnvironment.Layout(hostDds);
        if (offset < 0)
            throw new InvalidDataException("the host light volume is not a DDS");
        var dds = new byte[offset + bc7.Length];
        Array.Copy(hostDds, dds, offset);
        void I(int at, int v) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(dds.AsSpan(at), v);
        I(12, h);
        I(16, w);
        I(20, (w / 4) * (h / 4) * 16);
        I(24, d);
        // DDSD_DEPTH, and the volume cap.
        I(8, BitConverter.ToInt32(dds, 8) | 0x800000);
        I(112, BitConverter.ToInt32(dds, 112) | 0x200000);
        bc7.CopyTo(dds, offset);
        return dds;
    }

    /// <summary>
    /// Adds the baked volume's textures to one environment map binder (after <see cref="MapEnvironment"/> has made the
    /// host's own even): for each host light volume texture W/X/Y/Z a copy named GIIV0900 holding the baked level, and
    /// a copy of the host's reflection cube, made <see cref="Volume.CubeScale"/> as bright. Returns files added.
    /// </summary>
    public static int AddTo(BND4 bnd, Volume volume, string binderPath, MapId hostId, MapId erId) =>
        AddTo(bnd, [volume], binderPath, hostId, erId);

    /// <summary>
    /// <see cref="AddTo(BND4, Volume, string, MapId, MapId)"/> for several volumes (the map-wide one and DS3's rooms):
    /// each gets copies of the host's first point's textures, named after its own number.
    /// </summary>
    public static int AddTo(BND4 bnd, IReadOnlyList<Volume> volumes, string binderPath, MapId hostId, MapId erId)
    {
        var level = LevelOf(binderPath);
        if (level is null)
            return 0;
        var ours = volumes.Select(v => v.Number.ToString("D4")).ToHashSet();
        // The host's own point (the first one in the binder that isn't one of ours): its textures are the templates.
        string? hostTag = null;
        foreach (var f in bnd.Files)
        {
            int i = f.Name.IndexOf("GIIV", StringComparison.OrdinalIgnoreCase);
            if (i >= 0 && i + 8 <= f.Name.Length && !ours.Contains(f.Name.Substring(i + 4, 4)))
            {
                hostTag = f.Name.Substring(i + 4, 4);
                break;
            }
        }
        if (hostTag is null)
            return 0;
        var added = new List<BinderFile>();
        foreach (var volume in volumes)
            if (volume.Levels.TryGetValue(level, out var lv) && !bnd.Files.Any(f => f.Name.Contains(volume.Tag, StringComparison.OrdinalIgnoreCase)))
                added.AddRange(Copies(bnd, volume, level, lv, hostTag));
        int id = bnd.Files.Count == 0 ? 0 : bnd.Files.Max(f => f.ID) + 1;
        foreach (var f in added)
        {
            f.ID = id++;
            bnd.Files.Add(f);
        }
        return added.Count;
    }

    /// <summary>One volume's copies of the host point's light volume textures and reflection cube.</summary>
    private static List<BinderFile> Copies(BND4 bnd, Volume volume, string level, Level lv, string hostTag)
    {
        var added = new List<BinderFile>();
        foreach (var file in bnd.Files)
        {
            var inner = DCX.Is(file.Bytes) ? GameArchives.SplitCompression(file.Bytes) : (file.Bytes, null!);
            if (!TPF.Is(inner.Item1))
                continue;
            var tpf = TPF.Read(inner.Item1);
            if (tpf.Textures.Count != 1)
                continue;
            var t = tpf.Textures[0];
            int at = t.Name.IndexOf("_GIIV", StringComparison.OrdinalIgnoreCase);
            int cube = t.Name.IndexOf("_GILM", StringComparison.OrdinalIgnoreCase);
            if (at < 0 && cube < 0)
                continue;
            var tag = t.Name.Substring((at >= 0 ? at : cube) + 1, 8);
            if (!tag.EndsWith(hostTag, StringComparison.Ordinal))
                continue;
            string Rename(string s) => s.Replace(tag, (at >= 0 ? "GIIV" : "GILM") + volume.Number.ToString("D4"), StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                char letter = char.ToUpperInvariant(t.Name[^1]);
                if (!lv.Bc7.TryGetValue(letter, out var data))
                    continue;
                t.Bytes = VolumeDds(t.Bytes, lv.W, lv.H, lv.D, data);
            }
            else if (volume.Reflection is { } reflection)
            {
                t.Bytes = reflection.Write(t.Bytes, level == "high" ? MapReflections.HighSize : MapReflections.LowSize, MapReflections.Levels);
                t.Mipmaps = MapReflections.Levels;
            }
            else
                ScaleCube(t, volume.CubeScale);
            t.Name = Rename(t.Name);
            var written = tpf.Write();
            added.Add(new BinderFile(file.Flags, 0, Rename(file.Name), inner.Item2 is null ? written : DcxPack.Compress(written, inner.Item2)));
        }
        return added;
    }

    /// <summary>Scales an even BC6H reflection cube (as <see cref="MapEnvironment.NeutraliseCube"/> left it).</summary>
    private static void ScaleCube(TPF.Texture t, float scale)
    {
        var (offset, dxgi) = MapEnvironment.Layout(t.Bytes);
        if (offset < 0 || dxgi != MapEnvironment.DxgiBc6hUf16 || scale >= 0.999f)
            return;
        float grey = MapEnvironment.DecodeGrey(t.Bytes);
        if (grey < 0)
            return;
        var block = MapEnvironment.Bc6hBlock(grey * scale);
        for (int i = offset; i + 16 <= t.Bytes.Length; i += 16)
            block.CopyTo(t.Bytes, i);
    }

    public static string IvInfoPath(MapId map, string level) => $"/map/{map.AreaFolder}/{map}/{map}_{level}.ivinfobnd.dcx";

    /// <summary>
    /// Writes the slot's irradiance volume info binders: the host's, renamed, plus one entry per time of day for the
    /// baked point (a copy of the host point's; 28 bytes, near zero in every host). Each environment point has one per
    /// time in each level (Stormveil: 128 points, 896 entries). Without a volume, removes an earlier build's copies.
    /// </summary>
    public static string WriteIvInfo(PorterContext ctx, GameArchives er, MapId hostId, MapId erId, Volume? volume) =>
        WriteIvInfo(ctx, er, hostId, erId, volume is null ? [] : [volume]);

    /// <summary>An entry of the volume info binder, compressed or not, for a point with DS3's cube (<see cref="MapReflections.NoLightRatio"/>).</summary>
    private static byte[] NoRatio(byte[] file)
    {
        if (!DCX.Is(file))
            return MapReflections.NoLightRatio(file);
        var (bytes, compression) = GameArchives.SplitCompression(file);
        return DcxPack.Compress(MapReflections.NoLightRatio(bytes), compression);
    }

    /// <summary><see cref="WriteIvInfo(PorterContext, GameArchives, MapId, MapId, Volume?)"/> with entries for every volume's point.</summary>
    public static string WriteIvInfo(PorterContext ctx, GameArchives er, MapId hostId, MapId erId, IReadOnlyList<Volume> volumes)
    {
        var volume = volumes.Count == 0 ? null : volumes[0];
        int written = 0, added = 0;
        foreach (var level in new[] { "high", "middle", "low" })
        {
            var target = ctx.ModPath(MapPorter.ModParts(IvInfoPath(erId, level)));
            var source = IvInfoPath(hostId, level);
            if (volume is null || !er.Contains(source))
            {
                // A new-ID slot gets the host's copy from NewIdFiles again; a colosseum slot reads the game's own.
                if (File.Exists(target))
                    File.Delete(target);
                continue;
            }
            var (bytes, compression) = er.ReadWithCompression(source);
            var bnd = BND4.Read(bytes);
            var copies = new List<BinderFile>();
            var ours = volumes.Select(v => v.Number.ToString("D4")).ToHashSet();
            foreach (var f in bnd.Files)
            {
                f.Name = NewIdFiles.Renamed(f.Name, hostId, erId);
                // The host's own point shows the map's cube too (MapEnvironment.Write).
                if (volume.Reflection is not null)
                    f.Bytes = NoRatio(f.Bytes);
            }
            foreach (var v in volumes)
                foreach (var f in bnd.Files.ToList())
                {
                    int at = f.Name.IndexOf("GIIV", StringComparison.OrdinalIgnoreCase);
                    if (at < 0 || at + 8 > f.Name.Length || ours.Contains(f.Name.Substring(at + 4, 4)))
                        continue;
                    // Only the first point's entries are copied (one set per time of day).
                    var first = bnd.Files[0].Name;
                    int fa = first.IndexOf("GIIV", StringComparison.OrdinalIgnoreCase);
                    if (fa < 0 || first.Substring(fa + 4, 4) != f.Name.Substring(at + 4, 4))
                        continue;
                    copies.Add(new BinderFile(f.Flags, 0, f.Name[..(at + 4)] + v.Number.ToString("D4") + f.Name[(at + 8)..], v.Reflection is null ? (byte[])f.Bytes.Clone() : NoRatio(f.Bytes)));
                }
            int id = bnd.Files.Count == 0 ? 0 : bnd.Files.Max(f => f.ID) + 1;
            foreach (var c in copies)
            {
                c.ID = id++;
                bnd.Files.Add(c);
            }
            added += copies.Count;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, DcxPack.Compress(bnd.Write(), compression));
            written++;
        }
        return volume is null ? "light volume info: the host's"
            : $"light volume info: {written} binders written with {added} entries for {string.Join(", ", volumes.Take(4).Select(v => v.Tag))}{(volumes.Count > 4 ? $" and {volumes.Count - 4} more" : "")}";
    }
}
