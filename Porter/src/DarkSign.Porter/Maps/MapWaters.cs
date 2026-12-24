using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's water: swamps, lakes, pools, sludge and wet floors, each with its own colour, murk, ripples and shine.
/// <para>
/// Until 2026-12-24 every one of them was Elden Ring's small brown pool (m35_00_400) as it is: Farron's swamp, the lake
/// below Irithyll, Smouldering Lake's black mirror and the Painted World's ice water looked the same. DS3 draws them with one shader
/// (GXFlver_WaterBumpTri) and 29 numbers per surface, item GX07 of the model's GX lists (<see cref="Numbers"/>). Elden
/// Ring's M[MuddyWater] has grown out of that shader: refraction with the same bend over distance, ripples from
/// scrolling normal maps, a lit body colour, an edge that fades with depth. Both were read from their compiled code:
/// <list type="bullet">
/// <item><b>DS3</b> (<see cref="Surface.At"/>): the scene behind, tinted by an unlit murk of the depth (d metres of water hide
/// 1 - 1 / (1 + k d) of it), then a share z of it replaced by the lit picture, plus reflection and highlight. Where the
/// water is shallower than its edge depth, all but the murk fades out. The murk's colour is squared like every DS3 light
/// colour: a frame of DS3 holds the squares of what the file of Firelink's pool (m40 000011) says, and one over its edge depths.</item>
/// <item><b>Elden Ring</b> (<see cref="Fit.At"/>): the scene behind times exp(-absorption d), a share of it replaced by a lit
/// colour, plus reflection and highlight, all fading in with depth.</item>
/// </list>
/// The two curves are not the same functions, so Elden Ring's numbers are the ones that come closest to DS3's result over
/// depths from 15 cm to 6 m (<see cref="Solve"/>). Two things have no counterpart: DS3's picture on the water (its mean
/// colour stands for it; the pictures are nearly flat, 4 to 11 levels of 255 deep) and its third ripple map (the two strongest are kept).
/// </para>
/// </summary>
public static class MapWaters
{
    /// <summary>The template kind, and the Elden Ring shader it stands for.</summary>
    public const string Kind = "water";
    private const string Shader = "M[MuddyWater]";

    // ---- DS3's side ----

    /// <summary>
    /// What item GX07 of a DS3 water material holds. The meaning of each number is from the shader's constants and from what
    /// the maps write there: an edge depth is in metres (0.01 on a sludge, 0 on a wet marble floor, 10 on a lake
    /// seen from above, always more seen from above than along the surface).
    /// </summary>
    public sealed record Numbers(Vector2 Scroll1, Vector2 Scroll2, Vector2 Scroll3, float ReflectFacing, float ReflectGrazing, float Bend,
        Vector3 Murk, float MurkPerMetre, float Lit, float EdgeGrazing, float EdgeFacing)
    {
        public const string Item = "GX07";

        /// <summary>Reads the item, or null when it is too short to be one.</summary>
        public static Numbers? Read(byte[] data)
        {
            if (data.Length < 22 * 4)
                return null;
            float F(int i) => BitConverter.ToSingle(data, i * 4) is var v && float.IsFinite(v) ? v : 0;
            static float Square(float v) => MathF.Max(v, 0) * MathF.Max(v, 0);
            return new(new(F(0), F(1)), new(F(2), F(3)), new(F(20), F(21)), Math.Clamp(F(8), 0, 1), Math.Clamp(F(9), 0, 1), F(11),
                new Vector3(Square(F(12)), Square(F(13)), Square(F(14))) * MathF.Max(F(15), 0), MathF.Max(F(16), 0), Math.Clamp(F(17), 0, 1),
                MathF.Max(F(18), 0), MathF.Max(F(19), 0));
        }

        /// <summary>The share of a mirror's light the surface throws back, seen at a slope (1 = straight down).</summary>
        public float Reflects(float facing) => Math.Clamp(MathF.Pow(1 - facing, 5) * ReflectGrazing + ReflectFacing, 0, 1);

        /// <summary>How much of the water itself shows over the murk at a depth: less where it is shallower than its edge.</summary>
        public float Edge(float depth, float facing)
        {
            static float Rate(float metres) => 1 / MathF.Max(metres, 0.001f);
            return Math.Clamp((Rate(EdgeGrazing) + (Rate(EdgeFacing) - Rate(EdgeGrazing)) * facing) * depth, 0, 1);
        }
    }

    /// <summary>A texture's mean: colour (linear) and alpha, and how far its red and green stray from it (a normal map's strength).</summary>
    public readonly record struct Texel(Vector3 Colour, float Alpha, float Relief)
    {
        /// <summary>The mean of red as a plain number, as the shaders read a mask.</summary>
        public float Red { get; init; }
    }

    /// <summary>The light a byte of a colour texture stands for (sRGB).</summary>
    internal static double Linear(byte v) => v <= 10 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);

    /// <summary>A texture's <see cref="Texel"/>, read from a level of about 256 texels.</summary>
    public static Texel? LookOf(byte[] dds)
    {
        int levels = DdsMips.Read(dds) is { } info ? Math.Max(0, (int)MathF.Ceiling(MathF.Log2(Math.Max(info.Width, info.Height) / 256f))) : 0;
        var (pixels, w, h) = MapSkyFades.Decode(DdsMips.Drop(dds, levels));
        if (pixels is null || w <= 0 || h <= 0)
            return null;
        var linear = Enumerable.Range(0, 256).Select(i => Linear((byte)i)).ToArray();
        double r = 0, g = 0, b = 0, a = 0, x = 0, y = 0, xx = 0, yy = 0;
        foreach (var p in pixels)
        {
            (r, g, b, a) = (r + linear[p.r], g + linear[p.g], b + linear[p.b], a + p.a);
            (x, y, xx, yy) = (x + p.r, y + p.g, xx + p.r * p.r, yy + p.g * p.g);
        }
        double n = pixels.Length;
        double spread = xx / n - x / n * (x / n) + yy / n - y / n * (y / n);
        return new(new((float)(r / n), (float)(g / n), (float)(b / n)), (float)(a / n / 255), (float)(Math.Sqrt(Math.Max(spread, 0)) / 127.5)) { Red = (float)(x / n / 255) };
    }

    /// <summary>The light on a map's floors in DS3: its sun on level ground, and the rest.</summary>
    public readonly record struct Light(float Sun, float Rest)
    {
        /// <summary>The High Wall's, for models that belong to no one map.</summary>
        public static readonly Light Usual = new(0.8f, 0.15f);

        /// <summary>DS3's draw params: the sun's strength, colour and height, and the size of its probes' light.</summary>
        public static Light Of(GPARAM? g)
        {
            var set = g is null ? null : MapAtmosphere.Group(g, "LightSet");
            if (set is null || MapAtmosphere.Value<Vector4>(set, "Directional Light DiffColor0") is not { } sun)
                return Usual;
            float luminance = 0.2126f * sun.X * sun.X + 0.7152f * sun.Y * sun.Y + 0.0722f * sun.Z * sun.Z;
            float height = MapAtmosphere.Value<Vector2>(set, "Directional Light Angle0") is { } a ? MathF.Abs(MathF.Sin(a.X)) : 0.6f;
            return new(Math.Clamp(sun.W * luminance * height, 0, 4), 0.15f * Math.Clamp(MapLightScale.ShOf(g) is { } sh ? sh / MapLightScale.Ds3ReferenceSh : 1, 0.5f, 3));
        }
    }

    /// <summary>One DS3 water surface: its numbers, its picture's mean colour, how opaque its vertices are and its light.</summary>
    public sealed record Surface(Numbers Numbers, Vector3 Picture, float Alpha, float Opacity, float Light)
    {
        /// <summary>
        /// DS3's result at a depth and a slope: the share of the scene behind that stays, and the light the water adds
        /// (without what it reflects), per colour. The reference <see cref="Solve"/> is held to.
        /// </summary>
        public (float Behind, Vector3 Own) At(float depth, float facing)
        {
            float murk = Alpha * (1 - 1 / (1 + Numbers.MurkPerMetre * depth));
            float edge = Numbers.Edge(depth, facing);
            float through = 1 - edge + edge * (1 - Numbers.Lit) * (1 - Numbers.Reflects(facing));
            var own = Numbers.Murk * (murk * through) + Picture * (edge * Numbers.Lit * Light);
            return (1 - Opacity + Opacity * through * (1 - murk), own * Opacity);
        }
    }

    // ---- Elden Ring's side ----

    /// <summary>
    /// The numbers of M[MuddyWater] that carry a surface: the lit colour and its share, the absorption per metre, how fast it
    /// fades in with depth, the gloss, and the vertex red that holds back reflections (and the light of the sky).
    /// </summary>
    public sealed record Fit(Vector3 Colour, float Share, Vector3 Absorb, float FadeIn, float Gloss, float Hold)
    {
        /// <summary>Elden Ring's result, as <see cref="Surface.At"/> gives DS3's.</summary>
        public (Vector3 Behind, Vector3 Own, float Alpha) At(float depth, float facing, float light)
        {
            float alpha = Math.Clamp(depth * FadeIn, 0, 1);
            float clear = 0.96f - 0.96f * MathF.Pow(1 - facing, 5);
            Vector3 left = new(MathF.Exp(-Absorb.X * depth), MathF.Exp(-Absorb.Y * depth), MathF.Exp(-Absorb.Z * depth));
            return (new Vector3(1 - alpha) + left * (alpha * (1 - Share) * clear), Colour * (alpha * Share * light), alpha);
        }
    }

    /// <summary>The share of a mirror's light M[MuddyWater] throws back at a gloss, seen at a slope.</summary>
    public static float Reflects(float gloss, float facing)
    {
        float root = MathF.Sqrt(Math.Clamp(gloss, 0, 1));
        float grazing = MathF.Pow(1 - facing * 0.999f, 5 * root) / (4 - 3 * root);
        return (1 - grazing) * (root * 0.6f + 0.4f) * 0.04f + grazing * root;
    }

    // A person looks along water, seldom straight down: 5 to 30 degrees at 3 to 20 m.
    private static readonly float[] Facings = [0.1f, 0.2f, 0.35f, 0.55f];
    private const float Facing = 0.35f;
    private static readonly float[] Depths = [0.15f, 0.4f, 0.8f, 1.5f, 3, 6];

    // Below this the held vertices would take too much of the sky's light off the water's own colour; a duller gloss does the rest.
    private const float LeastHold = 0.35f;

    // A scene behind the water is about this bright under light 1: DS3's floors (0.05 to 0.2).
    private const float FloorColour = 0.12f;

    private static readonly float[] ShareSteps = [0, 0.05f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1];
    private static readonly float[] FadeSteps = [0.15f, 0.25f, 0.4f, 0.7f, 1, 1.5f, 2.5f, 4, 7, 15, 50];
    private static readonly float[] AbsorbSteps = [0, 0.05f, 0.1f, 0.2f, 0.4f, 0.8f, 1.5f, 3, 6];

    /// <summary>The numbers of M[MuddyWater] closest to a DS3 surface.</summary>
    public static Fit Solve(Surface s)
    {
        var (gloss, hold) = Shine(s.Numbers, s.Opacity);
        float light = MathF.Max(s.Light, 0.02f), back = FloorColour * light;
        var want = Depths.Select(d => s.At(d, Facing)).ToArray();
        // What the water reflects fades in with it: the mean reflection of a sky about as bright as a lit white surface half in shade.
        float mirrored = Facings.Average(s.Numbers.Reflects) * s.Opacity * 0.5f * light;
        var edges = Depths.Select(d => s.Numbers.Edge(d, Facing)).ToArray();
        float clear = 0.96f - 0.96f * MathF.Pow(1 - Facing, 5);

        static float Part(Vector3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;
        (double Error, Fit Fit)? best = null;
        foreach (float fade in FadeSteps)
        {
            var alphas = Depths.Select(d => Math.Clamp(d * fade, 0, 1)).ToArray();
            double sheen = alphas.Zip(edges, (a, e) => (double)((a - e) * mirrored) * ((a - e) * mirrored)).Sum() * 3;
            foreach (float share in ShareSteps)
            {
                double error = sheen;
                var colour = new float[3];
                var absorb = new float[3];
                for (int c = 0; c < 3; c++)
                {
                    // The colour that gives DS3's light best at this share and fade.
                    double top = 0, bottom = 0;
                    for (int i = 0; i < Depths.Length; i++)
                    {
                        double gain = alphas[i] * share * light;
                        top += gain * Part(want[i].Own, c);
                        bottom += gain * gain;
                    }
                    colour[c] = bottom > 1e-9 ? (float)Math.Clamp(top / bottom, 0, 1) : 0;
                    double least = double.MaxValue;
                    foreach (float k in AbsorbSteps)
                    {
                        double off = 0;
                        for (int i = 0; i < Depths.Length; i++)
                        {
                            double behind = 1 - alphas[i] + alphas[i] * (1 - share) * clear * Math.Exp(-k * Depths[i]);
                            double a = (behind - want[i].Behind) * back, b = alphas[i] * share * light * colour[c] - Part(want[i].Own, c);
                            off += a * a + b * b;
                        }
                        if (off < least)
                            (least, absorb[c]) = (off, k);
                    }
                    error += least;
                }
                if (best is null || error < best.Value.Error)
                    best = (error, new Fit(new(colour[0], colour[1], colour[2]), share, new(absorb[0], absorb[1], absorb[2]), fade, gloss, hold));
            }
        }
        // The held vertices dim the sky's light on the water too, about half of its light.
        var fit = best!.Value.Fit;
        return fit with { Colour = Vector3.Min(fit.Colour / ((1 + hold) / 2), Vector3.One) };
    }

    /// <summary>The gloss and the hold that throw back as much as DS3's water does, over the slopes a person sees it at.</summary>
    public static (float Gloss, float Hold) Shine(Numbers n, float opacity)
    {
        float want = Facings.Average(n.Reflects) * opacity, full = Facings.Average(f => Reflects(1, f));
        float ratio = want / full;
        if (ratio >= LeastHold)
            return (1, MathF.Min(ratio, 1));
        // Nothing to mirror: a dull surface.
        float hold = ratio < 0.05f ? 1 : LeastHold;
        float low = 0, high = 1;
        for (int i = 0; i < 20; i++)
        {
            float middle = (low + high) / 2;
            if (Facings.Average(f => Reflects(middle, f)) * hold < want)
                low = middle;
            else
                high = middle;
        }
        return (MathF.Round(low, 3), hold);
    }

    /// <summary>One ripple map: how often it repeats on the mesh's first UV and how far it drifts in a second.</summary>
    public sealed record Ripple(string Normal, Vector2 Tiling, Vector2 Drift);

    /// <summary>A water material of the port.</summary>
    /// <param name="Second">The weaker ripples, laid over the first with <paramref name="SecondStrength"/>.</param>
    public sealed record Spec(Fit Fit, Ripple First, Ripple Second, float SecondStrength, float Bend)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture,
            $"water|{Fit.Colour}|{Fit.Share}|{Fit.Absorb}|{Fit.FadeIn}|{Fit.Gloss}|{Fit.Hold}|{First}|{Second}|{SecondStrength}|{Bend}");
    }

    // ---- The models ----

    /// <summary>What <see cref="SpecOf"/> made, for the port log.</summary>
    public sealed class Stats
    {
        public int Surfaces, AsVanilla;
        public readonly ConcurrentDictionary<string, string> Looks = new(StringComparer.OrdinalIgnoreCase);

        public string Summary =>
            $"water: {Surfaces} surfaces with DS3's own colour, murk and ripples on Elden Ring's {Shader}"
            + (Looks.IsEmpty ? "" : $" ({string.Join("; ", Looks.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Take(6).Select(x => $"{x.Key} {x.Value}"))}{(Looks.Count > 6 ? "; ..." : "")})")
            + (AsVanilla > 0 ? $"; {AsVanilla} as Elden Ring's own pool (DS3's numbers or the shader's missing)" : "");
    }

    /// <summary>Whether a template can take DS3's numbers (the shader with every one of its parameters).</summary>
    public static bool Fits(MapModelPort.MaterialTemplate template) =>
        template.Kind == Kind && MapLayeredMaterials.Read(template.File) is { } matbin
        && Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shader, StringComparison.OrdinalIgnoreCase)
        && matbin.Samplers.Count(s => SlotOf(s.Type) is not null) == 2 && Params(new(Vector3.One, 0, Vector3.Zero, 1, 1, 1), 0, Vector2.Zero, Vector2.Zero, 0)
            .All(p => matbin.Params.Any(q => Named(q, p.Name) && q.Value?.GetType() == p.Value.GetType()));

    /// <summary>A material's ripple maps with their drift and UV set, as DS3's shader takes them; an empty slot has no texture.</summary>
    private static (FLVER2.Texture? Texture, Vector2 Drift, int Uv)[] Waves(FLVER2.Material material, Numbers numbers) =>
    [
        (TextureOf(material, "g_BumpmapTexture"), numbers.Scroll1, 0), (TextureOf(material, "g_BumpmapTexture2"), numbers.Scroll2, 1),
        (TextureOf(material, "g_BumpmapTexture3"), numbers.Scroll3, 2),
    ];

    private static FLVER2.Texture? TextureOf(FLVER2.Material material, string name) => material.Textures.FirstOrDefault(t =>
        t.ParamName.Equals(name, StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0 && !MapLayeredMaterials.Name(t).StartsWith("SYSTEX", StringComparison.OrdinalIgnoreCase));

    /// <summary>What DS3 draws with a water material on <paramref name="vertices"/>; null when its numbers can't be read.</summary>
    /// <param name="look">The means of its textures; a picture it can't find counts as plain dark water.</param>
    public static Surface? SurfaceOf(IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material material, IReadOnlyList<FLVER.Vertex> vertices, Func<string, Texel?>? look, Light light)
    {
        if (NumbersOf(gxLists, material) is not { } numbers)
            return null;
        Texel? Look(FLVER2.Texture? t) => t is null ? null : look?.Invoke(t.Path);
        float Mean(Func<FLVER.VertexColor, float> part, float none) => vertices.Count == 0 ? none : vertices.Average(v => v.Colors.Count > 0 ? part(v.Colors[0]) : none);

        // DS3's own weight of the second picture: where the three ripple maps' alphas are high, and the vertex blue.
        float open = 1;
        foreach (var wave in Waves(material, numbers))
            open *= 1 - (Look(wave.Texture)?.Alpha ?? 1);
        float second = 1 - (1 - (1 - open) * (1 - open)) * (1 - Mean(c => c.B, 0));
        var one = Look(TextureOf(material, "g_DiffuseTexture")) ?? DarkWater;
        var two = Look(TextureOf(material, "g_DiffuseTexture2")) ?? one;
        var picture = Vector3.Lerp(one.Colour, two.Colour, second);
        float alpha = one.Alpha + (two.Alpha - one.Alpha) * second;

        // Vertex alpha: over the scene for blended water, squared; an opaque one only thins its murk by it. What is all but
        // gone is left out (Prepare), so it doesn't count; Elden Ring's water has no such fade per vertex.
        float faded = vertices.Select(v => v.Colors.Count > 0 ? v.Colors[0].A : 1).Where(a => a > Faint).DefaultIfEmpty(1).Average(a => a * a);
        // Vertex red: where DS3's sun reaches the water.
        return new Surface(numbers, picture, alpha * faded, IsOpaque(material) ? 1 : faded, light.Sun * Mean(c => c.R, 1) + light.Rest);
    }

    /// <summary>The port's version of a DS3 water material, or null when its numbers can't be read.</summary>
    public static Spec? SpecOf(FLVER2 flver, IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material material, Func<string, Texel?>? look, Light light)
    {
        int slot = flver.Materials.IndexOf(material);
        var meshes = flver.Meshes.Where(m => m.MaterialIndex == slot).ToList();
        if (SurfaceOf(gxLists, material, meshes.SelectMany(m => m.Vertices).ToList(), look, light) is not { } surface)
            return null;
        var ripples = new List<(Ripple Ripple, float Relief)>();
        foreach (var (texture, drift, uv) in Waves(material, surface.Numbers))
            if (texture is not null)
            {
                // Each has a UV set of its own in DS3; Elden Ring's share the first, so a set that runs faster is a finer tiling.
                float rate = UvRate(meshes, uv);
                ripples.Add((new Ripple(MapLayeredMaterials.Name(texture), Short(MapLayeredMaterials.Tiling(texture) * rate, 2), Short(drift / rate, 5)),
                    look?.Invoke(texture.Path)?.Relief ?? UsualRelief));
            }
        if (ripples.Count == 0)
            ripples.Add((new Ripple(MapModelPort.FlatNormal, Vector2.One, Vector2.Zero), 0));
        ripples = ripples.OrderByDescending(r => r.Relief).ToList();
        // The second carries what the third would have added: strengths of unlike ripples add up squared.
        float rest = MathF.Sqrt(ripples.Skip(1).Sum(r => r.Relief * r.Relief));
        var other = ripples.Count > 1 ? ripples[1] : ripples[0];
        return new Spec(Solve(surface), ripples[0].Ripple, other.Ripple,
            ripples.Count > 1 && other.Relief > 0 ? MathF.Round(MathF.Min(rest / other.Relief, 1.5f), 2) : 0, surface.Numbers.Bend);
    }

    private static readonly Texel DarkWater = new(new(0.03f, 0.05f, 0.04f), 1, 0);
    private const float UsualRelief = 0.1f;
    private static Vector2 Short(Vector2 v, int digits) => new(MathF.Round(v.X, digits), MathF.Round(v.Y, digits));

    /// <summary>Vertices of blended water below this alpha can't be seen.</summary>
    public const float Faint = 0.08f;

    /// <summary>Leaves out the triangles of blended DS3 water that DS3 fades away entirely.</summary>
    public static void TrimFaded(FLVER2.Mesh mesh)
    {
        if (mesh.Vertices.All(v => v.Colors.Count == 0 || v.Colors[0].A > Faint))
            return;
        foreach (var faces in mesh.FaceSets)
        {
            var all = faces.Triangulate(mesh.Vertices.Count < ushort.MaxValue);
            var kept = new List<int>(all.Count);
            for (int i = 0; i + 2 < all.Count; i += 3)
                if (Enumerable.Range(i, 3).Any(k => all[k] < mesh.Vertices.Count && (mesh.Vertices[all[k]].Colors.Count == 0 || mesh.Vertices[all[k]].Colors[0].A > Faint)))
                    kept.AddRange([all[i], all[i + 1], all[i + 2]]);
            if (kept.Count == all.Count || kept.Count == 0)
                continue;
            (faces.Indices, faces.TriangleStrip) = (kept, false);
        }
    }

    /// <summary>How much faster a mesh's other UV set runs than its first (DS3's ripples each have their own; Elden Ring's share one).</summary>
    public static float UvRate(IEnumerable<FLVER2.Mesh> meshes, int uv)
    {
        double first = 0, other = 0;
        foreach (var mesh in uv == 0 ? [] : meshes)
        {
            if (mesh.FaceSets.Count == 0 || mesh.Vertices.Any(v => v.UVs.Count <= uv))
                continue;
            var faces = mesh.FaceSets[0].Triangulate(mesh.Vertices.Count < ushort.MaxValue);
            for (int i = 0; i + 2 < faces.Count; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = faces[i + k], b = faces[i + (k + 1) % 3];
                    if (a >= mesh.Vertices.Count || b >= mesh.Vertices.Count)
                        continue;
                    first += (mesh.Vertices[a].UVs[0] - mesh.Vertices[b].UVs[0]).Length();
                    other += (mesh.Vertices[a].UVs[uv] - mesh.Vertices[b].UVs[uv]).Length();
                }
        }
        double rate = first > 1e-6 ? other / first : 1;
        return rate is > 0.02 and < 50 ? (float)rate : 1;
    }

    /// <summary>Writes the hold on reflections into a converted water mesh's vertices.</summary>
    public static void HoldBack(FLVER2.Mesh mesh, float hold)
    {
        foreach (var v in mesh.Vertices)
            for (int i = 0; i < v.Colors.Count; i++)
                v.Colors[i] = new FLVER.VertexColor(v.Colors[i].A, hold, v.Colors[i].G, v.Colors[i].B);
    }

    /// <summary>
    /// Before the materials are converted: a DS3 "water" that is no water but a floor with a mirror in it (all of it its
    /// lit picture, opaque at any depth: Irithyll's wet marble) becomes the plain surface it shows, faded by its vertices
    /// where they fade; and what a blended water fades away entirely is left out.
    /// </summary>
    public static void Prepare(FLVER2 flver, HashSet<FLVER2.Mesh> keepAlpha)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || flver.Materials[mesh.MaterialIndex] is not { } material
                || MapModelPort.Ds3Kind(material) != Kind)
                continue;
            if (NumbersOf(flver.GXLists, material) is { Lit: >= 0.99f, EdgeFacing: 0, EdgeGrazing: 0 })
            {
                bool fades = mesh.Vertices.Any(v => v.Colors.Count > 0 && v.Colors[0].A < 0.99f);
                var mtd = "M[ARSN]" + (fades ? "_al" : "");
                int index = flver.Materials.FindIndex(m => m.Name == material.Name + "_floor" && m.MTD.Contains(mtd + ".mtd", StringComparison.Ordinal));
                if (index < 0)
                {
                    flver.Materials.Add(new FLVER2.Material
                    {
                        Name = material.Name + "_floor", MTD = @"N:\FDP\data\Material\mtd\map\" + mtd + ".mtd", GXIndex = material.GXIndex, Index = material.Index,
                        Textures = material.Textures.Where(t => !t.ParamName.EndsWith('2') && !t.ParamName.EndsWith('3')).Select(t => MapOverlays.Clone(t, t.ParamName)).ToList(),
                    });
                    index = flver.Materials.Count - 1;
                }
                mesh.MaterialIndex = index;
                if (fades)
                    keepAlpha.Add(mesh);
            }
            else if (!IsOpaque(material))
                TrimFaded(mesh);
        }
    }

    private static Numbers? NumbersOf(IReadOnlyList<FLVER2.GXList> gxLists, FLVER2.Material material) =>
        material.GXIndex >= 0 && material.GXIndex < gxLists.Count && gxLists[material.GXIndex].FirstOrDefault(i => i.ID == Numbers.Item) is { } item
            ? Numbers.Read(item.Data) : null;

    // M[ARSN]_Water has blend mode 0 in DS3's MTD, the other two 2.
    private static bool IsOpaque(FLVER2.Material material) =>
        Regex.IsMatch(Path.GetFileNameWithoutExtension(ItemText.Leaf(material.MTD ?? "")), @"_Water$", RegexOptions.IgnoreCase);

    // ---- The MATBIN ----

    /// <summary>Which ripple a sampler of the shader is: 0 the full ones, 1 the ones laid over them.</summary>
    public static int? SlotOf(string sampler) =>
        sampler.Contains("_Texture2D_2_", StringComparison.OrdinalIgnoreCase) ? 0
        : sampler.Contains("_Texture2D_0_", StringComparison.OrdinalIgnoreCase) ? 1 : null;

    private static bool Named(MATBIN.Param p, string name) =>
        p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<(string Name, object Value)> Params(Fit fit, float secondStrength, Vector2 firstDrift, Vector2 secondDrift, float bend) =>
    [
        // This shader takes its colour as the light it is (its metaparam's IsSrgb is off, MaterialColours).
        ("color_0", new[] { fit.Colour.X, fit.Colour.Y, fit.Colour.Z, 1f, 1f }),
        ("float_5", fit.Share),
        ("float3_0", new[] { fit.Absorb.X, fit.Absorb.Y, fit.Absorb.Z }),
        ("float3_2", new[] { 0f, 0f, 0f }),
        ("float_3", fit.FadeIn),
        ("float_0", fit.Gloss),
        ("float_15", MathF.Min(fit.Gloss, 0.5f)),
        ("float_1", bend),
        ("float_9", secondStrength),
        // Drifts are per second, as DS3 has them.
        ("float_11", 1f),
        ("float2_2", new[] { firstDrift.X, firstDrift.Y }),
        ("float2_4", new[] { secondDrift.X, secondDrift.Y }),
        ("float2_5", new[] { 1f, 1f }),
        ("group_10_CommonUV-UVParam", new[] { 1f, 1f }),
        ("group_11_CommonUV-UVParam", new[] { 1f, 1f }),
    ];

    /// <summary>Writes a water material into a copy of the template's MATBIN. Each ripple map's tiling is in its UV group.</summary>
    public static void Fill(MATBIN matbin, Spec spec)
    {
        foreach (var (name, value) in Params(spec.Fit, spec.SecondStrength, spec.First.Drift, spec.Second.Drift, spec.Bend))
            foreach (var param in matbin.Params.Where(p => Named(p, name)))
                param.Value = name switch
                {
                    "group_10_CommonUV-UVParam" => new[] { spec.First.Tiling.X, spec.First.Tiling.Y },
                    "group_11_CommonUV-UVParam" => new[] { spec.Second.Tiling.X, spec.Second.Tiling.Y },
                    _ => value,
                };
        foreach (var sampler in matbin.Samplers)
            if (SlotOf(sampler.Type) is { } slot)
                (sampler.Path, sampler.Unk14) = ((slot == 0 ? spec.First : spec.Second).Normal, Vector2.Zero);
    }
}
