using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's embers: glowing two-layer materials whose light a mask lets through in places that move or pulse
/// (M[ARSN]_m_em_Mask and _m_em_Mask2). The brick floors of the Demon Ruins and the roots on them are made of these: fire
/// in the joints that swells and fades, sparks that wander along the wood. Up to PR 537 the port drew the glow as evenly
/// and as still as a painting (<see cref="MapGlow"/>).
/// <para>
/// <b>DS3</b> (MultiBlend2_et1_em_Mask2, read 2026-12-24; e0 and e1 are the layers' glow maps, w the second one's weight):
/// <list type="bullet">
/// <item>_Mask: <c>lerp(e0, e1, w) * GXMD 91 * mask(uv + time * GXMD 95)</c>.</item>
/// <item>_Mask2: <c>lerp(e0, e1, w) * GXMD 91 * lerp(mask0, mask1, s)</c>, s = smoothstep(|2 frac(time * GXMD 153) - 1|). The
/// two masks drift too (GXMD 166 and 161), by a thousandth of a tile a second.</item>
/// </list>
/// In every material one of the two layers has a black glow map.
/// </para>
/// <para>
/// <b>Elden Ring</b>'s two-layer lava, M[AMSN_V][Mb2][Ov_N][magma] (57 materials of Leyndell), mixes its layers as [Mb3]
/// does and adds
/// <code>colour * m.r((uv + time * float2_1) * float2_2) * m.g(..) * (float_3 * v * m.b)^((m.g + 0.5) * float_8)</code>
/// with one texture m of three masks and v the third byte of the second UV set, at most 12. With green 1 and float_8 4/3
/// that is <c>colour * r(moving) * (float_3 * v * b(still))^2</c>: red takes DS3's mask, or for _Mask2 the pulse, blue the
/// root of the glow map's light, v the root of the share of the layer that glows. The square is there for the dark: BC7
/// can't store a 0 beside green's 255, and the 1 it puts there would lie over the floor as a brown veil.
/// </para>
/// <para>
/// <b>What is not there:</b> the glow has one hue for all of the picture (red to orange in DS3, 12 to 18% off in mean
/// square); _Mask2's two patterns don't change places, the floor swells and fades by as much as their means differ; the
/// share is a vertex's mean, not a pixel's.
/// </para>
/// </summary>
public static class MapEmbers
{
    /// <summary>The template kind.</summary>
    public const string Kind = "blend2-embers";
    private const string Shader = "M[AMSN_V][Mb2][Ov_N][magma]";

    /// <summary>Vanilla materials on that shader, tried in order.</summary>
    public static readonly string[] Matbins = ["m11_00_346", "m11_00_347", "m11_00_348"];

    // ---- DS3's side ----

    // GXMD's numbers: the strength, the one mask's drift, and the beats a second of the two.
    private const int StrengthId = 91, DriftId = 95, BeatId = 153;

    /// <summary>
    /// What a material's mask texture is made from: the glow map, the masks that stay on it, and in red the mask that
    /// moves or, without one, the pulse from <paramref name="Low"/> up to <paramref name="High"/> (one of them 1).
    /// </summary>
    public sealed record Recipe(string Glow, string? Moving, string? Still0, string? Still1, float Low = 1, float High = 1)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{Glow}|{Moving}|{Still0}|{Still1}|{Low:R}|{High:R}").ToLowerInvariant();
        public IEnumerable<string> Sources => new[] { Glow, Moving, Still0, Still1 }.OfType<string>();
    }

    /// <summary>
    /// One material's embers: their texture and its tiling, the hue (its strongest channel 1, linear) and strength of the
    /// light, how red moves (tiles a second) and is tiled over the rest, and which of the two layers glows.
    /// </summary>
    public sealed record Spec(string Texture, Vector2 Tiling, Vector3 Hue, float Strength, Vector2 Drift, Vector2 RedTiling, int Layer)
    {
        public string Key => string.Create(CultureInfo.InvariantCulture,
            $"{Texture}*{Tiling.X:R},{Tiling.Y:R}|{Hue.X:R},{Hue.Y:R},{Hue.Z:R}x{Strength:R}|{Drift.X:R},{Drift.Y:R}|{RedTiling.X:R},{RedTiling.Y:R}|{Layer}");

        /// <summary>DS3's mean share of the glow at a vertex, over the values of an edge texture, as the shader wants it (its root).</summary>
        /// <param name="weight">The second layer's weight there; the rest as in <see cref="MapBlendEdges.TerrainLayer"/>.</param>
        public float Share(float weight, float k, float sharpness)
        {
            float second = Enumerable.Range(0, 8).Average(i => MapBlendEdges.TerrainLayer(weight, (i + 0.5f) / 8, k, sharpness));
            return MathF.Sqrt(Layer == 0 ? 1 - second : second);
        }
    }

    // How much of a tile of red the pulse's own tile covers: so little that a floor's stones all beat together.
    private const float Still = 0.002f;

    // The power Elden Ring's shader raises blue to.
    private const float Power = 2;

    // A layer whose glow map is this dark has none (3 of 255; the embers' own are 0.004 and 0.008 in the mean).
    private const float Black = 1e-3f;

    /// <summary>The embers of a DS3 material's two layers, or null when it has none or the shader can't show them.</summary>
    /// <param name="first">The DS3 layer that is the port's first, and <paramref name="second"/> its second.</param>
    /// <param name="look">A texture's mean (<see cref="MapModelPort.TextureLook"/>).</param>
    public static Spec? Of(FLVER2.Material m, IReadOnlyList<FLVER2.GXList> gxLists, int first, int second, Func<string, MapWaters.Texel?>? look)
    {
        if (look is null || Slots(m, "_EmissiveMask") is not { Count: 1 or 2 } masks)
            return null;
        // One layer glows: this shader has room for one glow map.
        var glows = new[] { first, second }.Select(k => MapGlow.Slot(m, k) is { } t && look(t.Path) is { } mean && Most(mean.Colour) > Black ? (Texture: t, Mean: mean.Colour) : default).ToList();
        if (glows.Count(g => g.Texture is not null) != 1)
            return null;
        int layer = glows[0].Texture is null ? 1 : 0;
        var (glow, light) = glows[layer];
        var tiling = MapLayeredMaterials.Tiling(glow);
        var values = MapUnlitLight.ParamsOf(gxLists, m);
        float[] Read(int id, int type, params float[] missing) =>
            values.FirstOrDefault(p => p.Id == id && p.Type == type) is { Values: { } v } && v.Length >= missing.Length && v.All(float.IsFinite) ? v : missing;
        float strength = MathF.Max(0, Read(StrengthId, 1, 1)[0]);
        if (strength == 0)
            return null;
        var hue = light / Most(light);
        var name = MapLayeredMaterials.Name(glow);
        if (masks.Any(t => look(t.Path) is null))
            return null;
        if (masks.Count == 1)
        {
            var drift = Read(DriftId, 2, 0, 0);
            return new Spec(Register(new Recipe(name, MapLayeredMaterials.Name(masks[0]), null, null)), tiling, hue, strength,
                new Vector2(drift[0], drift[1]), MapLayeredMaterials.Tiling(masks[0]) / tiling, layer);
        }
        // Two masks take turns: blue holds the mean of the two and red the pulse, as strong as their means differ.
        if (masks.Any(t => MapLayeredMaterials.Tiling(t) != tiling) || look(masks[0].Path) is not { Red: > 0 } low || look(masks[1].Path) is not { Red: > 0 } high)
            return null;
        float most = MathF.Max(low.Red, high.Red), mean2 = (low.Red + high.Red) / 2;
        float beat = MathF.Max(0, Read(BeatId, 1, 0)[0]);
        return new Spec(Register(new Recipe(name, null, MapLayeredMaterials.Name(masks[0]), MapLayeredMaterials.Name(masks[1]), Round(low.Red / most), Round(high.Red / most))), tiling, hue,
            strength * most / mean2, new Vector2(beat / Still, 0), new Vector2(Still), layer);
    }

    // In steps of a hundredth, so that a texture's name doesn't hang on the last bit of a mean.
    private static float Round(float v) => MathF.Round(v * 100) / 100;

    private static float Most(Vector3 v) => MathF.Max(v.X, MathF.Max(v.Y, v.Z));

    // In DS3's own order: EmissiveMask, or EmissiveMask_0 and _1.
    private static List<FLVER2.Texture> Slots(FLVER2.Material m, string name) =>
        [.. m.Textures.Where(t => t.ParamName.Contains(name, StringComparison.OrdinalIgnoreCase) && MapGlow.IsNamed(t)).OrderBy(t => t.ParamName[t.ParamName.IndexOf(name, StringComparison.OrdinalIgnoreCase)..], StringComparer.OrdinalIgnoreCase)];

    /// <summary>The DS3 material's textures the embers stand for.</summary>
    public static IEnumerable<string> Reads(Spec embers) => Recipes.TryGetValue(embers.Texture, out var r) ? r.Sources : [];

    // ---- Elden Ring's side ----

    private static readonly string[] Floats = ["float_1", "float_3", "float_4", "float_8"], Pairs = ["float2_0", "float2_1", "float2_2", "float2_3", "float2_4"];

    /// <summary>What a sampler of the shader holds, by texture number, or null for one it doesn't have.</summary>
    public static (string Role, int Layer)? SlotOf(string sampler) => MapGlow.TextureNumberOf(sampler) switch
    {
        2 => ("albedo", 0),
        3 => ("albedo", 1),
        0 => ("normal", 0),
        1 => ("normal", 1),
        4 => ("edge", 0),
        5 => ("flat", 0),
        7 => ("embers", 0),
        _ => null,
    };

    /// <summary>The template these MATBINs have, laid out as the shader's inputs ask.</summary>
    public static MapModelPort.MaterialTemplate? Template(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var name in Matbins)
        {
            if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(matbin))
                continue;
            // Its numbers are in the MATBIN, so its GX list has no GXMD.
            var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
            gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
            return new MapModelPort.MaterialTemplate(Kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx,
                [.. MapSurfaces.Layout(), new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1)]);
        }
        return null;
    }

    private static bool Usable(MATBIN matbin) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shader, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(matbin.SourcePath)
        && matbin.Samplers.Count == 7 && matbin.Samplers.Select(s => SlotOf(s.Type)).ToHashSet().SetEquals(
            [("albedo", 0), ("albedo", 1), ("normal", 0), ("normal", 1), ("edge", 0), ("flat", 0), ("embers", 0)])
        && matbin.Params.Any(p => IsParam(p, "color_0") && p.Value is float[] { Length: 5 }) && Floats.All(n => matbin.Params.Any(p => IsParam(p, n) && p.Value is float))
        && Pairs.All(n => matbin.Params.Any(p => IsParam(p, n) && p.Value is float[] { Length: 2 }));

    private static bool IsParam(MATBIN.Param p, string name) => p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes the numbers into a copy of the template's MATBIN (its textures: <see cref="MapLayeredMaterials.Fill"/>).</summary>
    public static void Fill(MATBIN matbin, Spec embers, float slope, float scale)
    {
        foreach (var param in matbin.Params)
            if (IsParam(param, "color_0"))
            {
                // The strength is float_3, which the game takes as it is.
                var picked = MaterialColours.Picked(embers.Hue);
                param.Value = new[] { picked.X, picked.Y, picked.Z, 1f, 1f };
            }
            else if (IsParam(param, "float_1"))
                param.Value = slope;
            else if (IsParam(param, "float_3"))
                param.Value = MathF.Sqrt(embers.Strength * scale);
            // How strongly the third normal map shows.
            else if (IsParam(param, "float_4"))
                param.Value = 0f;
            else if (IsParam(param, "float_8"))
                // The power is (green + 0.5) times this, and green is 1.
                param.Value = Power / 1.5f;
            else if (IsParam(param, "float2_1"))
                param.Value = new[] { embers.Drift.X, embers.Drift.Y };
            else if (IsParam(param, "float2_2"))
                param.Value = new[] { embers.RedTiling.X, embers.RedTiling.Y };
            // How far red pushes blue about, and the drift and tiling of green.
            else if (IsParam(param, "float2_0") || IsParam(param, "float2_3"))
                param.Value = new[] { 0f, 0f };
            else if (IsParam(param, "float2_4"))
                param.Value = new[] { 1f, 1f };
    }

    // ---- The three masks ----

    /// <summary>The textures the embers read, by name.</summary>
    public static readonly ConcurrentDictionary<string, Recipe> Recipes = new(StringComparer.OrdinalIgnoreCase);

    private static string Register(Recipe recipe)
    {
        var name = "DKSf_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recipe.Key)), 0, 6).ToLowerInvariant() + "_3m";
        Recipes.TryAdd(name, recipe);
        return name;
    }

    // The sparks are finer than the lava's glow; the largest of DS3's maps is 4096 wide.
    private const int Widest = 2048;

    /// <summary>
    /// The texture: red = the moving mask or one beat of the pulse from left to right, green 1, blue = the root of the
    /// light of the glow map's strongest channel times the mean of the masks that stay on it. Null when a DS3 texture is
    /// missing. Its smaller copies are means of the light, not of its root, or sparks would go out a few metres away.
    /// </summary>
    public static TPF.Texture? Build(string name, Recipe recipe, Func<string, TPF.Texture?> find)
    {
        (byte[] Values, int W, int H)? Reds(string? source, bool light)
        {
            if (source is null || find(source) is not { } texture)
                return null;
            int levels = DdsMips.Read(texture.Bytes) is { } info ? Math.Max(0, (int)MathF.Ceiling(MathF.Log2(Math.Max(info.Width, info.Height) / (float)Widest))) : 0;
            var (pixels, w, h) = MapSkyFades.Decode(DdsMips.Drop(texture.Bytes, levels));
            if (pixels is null || w <= 0 || h <= 0 || pixels.Length < w * h)
                return null;
            if (!light)
                return (Array.ConvertAll(pixels, p => p.r), w, h);
            // The channel the hue is counted in, the same for every pixel (Of).
            double[] sums = [pixels.Sum(p => MapWaters.Linear(p.r)), pixels.Sum(p => MapWaters.Linear(p.g)), pixels.Sum(p => MapWaters.Linear(p.b))];
            int channel = Array.IndexOf(sums, sums.Max());
            return (Array.ConvertAll(pixels, p => channel switch { 0 => p.r, 1 => p.g, _ => p.b }), w, h);
        }
        if (Reds(recipe.Glow, true) is not { } glow)
            return null;
        var moving = Reds(recipe.Moving, false);
        (byte[] Values, int W, int H)?[] still = [Reds(recipe.Still0, false), Reds(recipe.Still1, false)];
        if (recipe.Moving is not null && moving is null || recipe.Still0 is not null && still[0] is null || recipe.Still1 is not null && still[1] is null)
            return null;
        // As fine as the finest of them.
        var all = new[] { glow, moving, still[0], still[1] }.OfType<(byte[] Values, int W, int H)>().ToList();
        int width = all.Max(t => t.W), height = all.Max(t => t.H);
        // Smaller ones are drawn larger by whole texels: the game's own filter smooths them, and all are powers of two.
        static byte At((byte[] Values, int W, int H) t, int x, int y, int width, int height) => t.Values[y * t.H / height * t.W + x * t.W / width];
        var beat = Enumerable.Range(0, width).Select(x => Pulse((x + 0.5f) / width, recipe.Low, recipe.High)).ToArray();
        var (red, blue) = (new float[width * height], new float[width * height]);
        for (int y = 0, i = 0; y < height; y++)
            for (int x = 0; x < width; x++, i++)
            {
                blue[i] = (float)MapWaters.Linear(At(glow, x, y, width, height));
                if (still[0] is { } a && still[1] is { } b)
                    blue[i] *= (At(a, x, y, width, height) + At(b, x, y, width, height)) / 510f;
                red[i] = moving is { } mask ? At(mask, x, y, width, height) / 255f : beat[x];
            }
        var levels = new List<(byte[] Rgba, int Width, int Height)>();
        for (int w = width, h = height; ; (red, blue, w, h) = (Half(red, w, h), Half(blue, w, h), Math.Max(1, w / 2), Math.Max(1, h / 2)))
        {
            var rgba = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
                (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = ((byte)MathF.Round(red[i] * 255), 255, (byte)MathF.Round(MathF.Pow(blue[i], 1 / Power) * 255), 255);
            levels.Add((rgba, w, h));
            if (w == 1 && h == 1)
                break;
        }
        return new TPF.Texture(name, MapSkyFades.TpfAlphaFormat, 0, WeaponTextures.Encode(levels, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
    }

    // The next smaller level: the mean of every two by two.
    private static float[] Half(float[] level, int w, int h)
    {
        int to = Math.Max(1, w / 2), tall = Math.Max(1, h / 2), dx = w > 1 ? 1 : 0, dy = h > 1 ? w : 0;
        var small = new float[to * tall];
        for (int y = 0; y < tall; y++)
            for (int x = 0; x < to; x++)
            {
                int at = y * (dy > 0 ? 2 : 1) * w + x * (dx + 1);
                small[y * to + x] = (level[at] + level[at + dx] + level[at + dy] + level[at + dx + dy]) / 4;
            }
        return small;
    }

    /// <summary>DS3's beat: from the second mask's level at its start to the first one's in the middle and back.</summary>
    internal static float Pulse(float phase, float low, float high)
    {
        float t = MathF.Abs(2 * (phase - MathF.Floor(phase)) - 1);
        return low + (high - low) * t * t * (3 - 2 * t);
    }

    /// <summary>What the embers of one map became, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>Material uses whose glow moves.</summary>
        public int Moving;

        /// <summary>DS3's numbers, by glow map.</summary>
        public readonly ConcurrentDictionary<string, string> Looks = new(StringComparer.OrdinalIgnoreCase);

        internal void Took(Spec e, float scale)
        {
            Interlocked.Increment(ref Moving);
            if (!Recipes.TryGetValue(e.Texture, out var r))
                return;
            var c = CultureInfo.InvariantCulture;
            string moves = r.Moving is not null ? string.Create(c, $"under {r.Moving} drifting {e.Drift.X:0.###} {e.Drift.Y:0.###} tiles a second")
                : string.Create(c, $"pulsing {r.Low:0.##} to {r.High:0.##} every {(e.Drift.X > 0 ? 1 / (e.Drift.X * Still) : 0):0.#} s");
            Looks[r.Glow] = string.Create(c, $"{r.Glow} {e.Hue.X:0.##} {e.Hue.Y:0.##} {e.Hue.Z:0.##} up to x{e.Strength:0.##} x{scale:0.###} for the port's exposure, {moves}");
        }

        public string Summary => $"embers: {Moving} material uses glow through DS3's moving masks on Elden Ring's {Shader} ("
            + string.Join("; ", Looks.OrderBy(l => l.Key, StringComparer.OrdinalIgnoreCase).Take(6).Select(l => l.Value)) + ")";
    }
}
