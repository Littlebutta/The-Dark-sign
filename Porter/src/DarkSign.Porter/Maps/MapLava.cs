using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's lava (M[FlowVertexOffset]_em, the pools of the Demon Ruins under the Smouldering Lake). Up to 1.0.112x the port drew
/// its picture alone, as a stone floor painted orange that lies in the dark.
/// <para>
/// <b>DS3</b> (FlowmapVertexOffset_em.spx, read 2026-12-24) adds a glow map to the lit surface,
/// <c>glow map * GXMD 125 * the third UV set</c>, whose numbers let the glow die away toward the shore, and moves every map:
/// all of them drift by GXMD 204 tiles a second, and a flow map pushes them to and fro by up to GXMD 38 / 4 of a tile. Two
/// waves lift the surface by up to a tenth of a metre.
/// </para>
/// <para>
/// <b>Elden Ring</b>'s cooling lava, M[AMSN][magma] (Stormveil's burnt Leyndell materials), adds
/// <code>colour * m.r(uv + time * float2_1) * m.g(uv + time * float2_3) * (float_1 * w * m.b)^((m.g + 0.5) * float_2)</code>
/// with one texture m of three masks and w the third byte of the second UV set, at most 4. The port gives it DS3's glow map
/// as m.r (<see cref="Recipe"/>), 1 as the other two, and 2/3 as float_2, which leaves
/// <c>colour * glow(uv + time * drift) * strength * w</c>: DS3's own glow with its drift and its shore.
/// </para>
/// <para>
/// <b>What is not there:</b> the glow has one hue for all of the picture (DS3's glow map has little more: black to orange), the
/// lit surface under it lies still, and the push of the flow map and the waves are left out.
/// </para>
/// </summary>
public static class MapLava
{
    /// <summary>The template kind.</summary>
    public const string Kind = "lava";
    private const string Shader = "M[AMSN][magma]";

    /// <summary>Vanilla materials on that shader, tried in order.</summary>
    public static readonly string[] Matbins = ["m11_00_563", "m11_00_524"];

    // ---- DS3's side ----

    // GXMD's numbers for the shader's parameters.
    private const int StrengthId = 125, DriftId = 204;

    /// <summary>One lava: its pictures, the glow's hue (its strongest channel 1, linear) and strength, and its drift in tiles a second.</summary>
    public sealed record Spec(string Albedo, Vector2 AlbedoTiling, string? Normal, Vector2 NormalTiling, string Glow, Vector2 GlowTiling, Vector3 Hue, float Strength, Vector2 Drift)
    {
        /// <summary>The strength of the port's unlit light over DS3's (<see cref="MapUnlitLight.Scale(float?, float)"/>).</summary>
        public float Scale { get; init; } = 1;

        public string Key => string.Create(CultureInfo.InvariantCulture,
            $"{Albedo}*{AlbedoTiling.X:R},{AlbedoTiling.Y:R}|{Normal}*{NormalTiling.X:R},{NormalTiling.Y:R}|{Glow}*{GlowTiling.X:R},{GlowTiling.Y:R}|{Hue.X:R},{Hue.Y:R},{Hue.Z:R}x{Strength:R}*{Scale:R}|{Drift.X:R},{Drift.Y:R}").ToLowerInvariant();
    }

    /// <summary>Whether a DS3 material is lava, with its picture and glow map named.</summary>
    public static bool Is(FLVER2.Material m) =>
        Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? "")).Equals("M[FlowVertexOffset]_em", StringComparison.OrdinalIgnoreCase)
        && Slot(m, "AlbedoMap_0") is not null && Slot(m, "EmissiveMap_0") is not null;

    private static FLVER2.Texture? Slot(FLVER2.Material m, string name) =>
        m.Textures.FirstOrDefault(t => t.ParamName.EndsWith(name, StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0);

    /// <summary>A lava's numbers; what its GX list doesn't say is full strength, lying still.</summary>
    /// <param name="look">A texture's mean, for the glow's hue (<see cref="MapModelPort.TextureLook"/>).</param>
    public static Spec Of(FLVER2.Material m, IReadOnlyList<FLVER2.GXList> gxLists, Func<string, MapWaters.Texel?>? look = null)
    {
        var values = MapUnlitLight.ParamsOf(gxLists, m);
        float[] Read(int id, int type, params float[] missing) =>
            values.FirstOrDefault(p => p.Id == id && p.Type == type) is { Values: { } v } && v.Length >= missing.Length && v.All(float.IsFinite) ? v : missing;
        var (albedo, normal, glow) = (Slot(m, "AlbedoMap_0")!, Slot(m, "NormalMap_0"), Slot(m, "EmissiveMap_0")!);
        // The mean of the light itself, so that the whole surface gives off as much of each colour as DS3's.
        var hue = look?.Invoke(glow.Path)?.Colour ?? Orange;
        float most = Math.Max(hue.X, Math.Max(hue.Y, hue.Z));
        hue = most > 0 && float.IsFinite(most) ? hue / most : Orange;
        var drift = Read(DriftId, 2, 0, 0);
        return new Spec(MapLayeredMaterials.Name(albedo), MapLayeredMaterials.Tiling(albedo), normal is null ? null : MapLayeredMaterials.Name(normal),
            normal is null ? Vector2.One : MapLayeredMaterials.Tiling(normal), Register(MapLayeredMaterials.Name(glow)), MapLayeredMaterials.Tiling(glow),
            hue, MathF.Max(0, Read(StrengthId, 1, 1)[0]), new Vector2(drift[0], drift[1]));
    }

    // The hue of DS3's own lava (m38_00_magma_01_e), for a glow map that can't be read.
    private static readonly Vector3 Orange = new(1, 0.09f, 0.01f);

    /// <summary>How much of the glow each vertex of a DS3 lava lets through (red of the third UV set, whose green and blue are the same).</summary>
    public static float[] Shares(FLVER2.Mesh mesh) =>
        [.. mesh.Vertices.Select(v => v.UVs.Count > 3 ? Math.Clamp(v.UVs[3].X, 0, 1) : 1)];

    /// <summary>Writes the shares where Elden Ring's shader reads them, once the mesh has its layout.</summary>
    public static void Write(FLVER2.Mesh mesh, float[] shares)
    {
        for (int i = 0; i < mesh.Vertices.Count; i++)
            // The second UV set's four bytes are two of SoulsFormats' UVs: xy, zw.
            mesh.Vertices[i].UVs[2] = new Vector3(i < shares.Length ? shares[i] : 1, 0, 0);
    }

    // ---- Elden Ring's side ----

    // By texture number.
    private const string MaskSlot = "_Texture2D_0_", MetalSlot = "_Texture2D_1_", NormalSlot = "_Texture2D_7_", AlbedoSlot = "_Texture2D_8_";
    private static readonly string[] Pairs = ["float2_0", "float2_1", "float2_2", "float2_3", "float2_4"];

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
        && matbin.Samplers.Count == 4 && new[] { MaskSlot, MetalSlot, NormalSlot, AlbedoSlot }.All(s => matbin.Samplers.Any(x => x.Type.Contains(s, StringComparison.Ordinal)))
        && matbin.Params.Any(p => IsParam(p, "color_0") && p.Value is float[] { Length: 5 }) && new[] { "float_1", "float_2" }.All(n => matbin.Params.Any(p => IsParam(p, n) && p.Value is float))
        && Pairs.All(n => matbin.Params.Any(p => IsParam(p, n) && p.Value is float[] { Length: 2 }));

    private static bool IsParam(MATBIN.Param p, string name) => p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Writes a lava into a copy of the template's MATBIN.</summary>
    public static void Fill(MATBIN matbin, Spec lava)
    {
        foreach (var sampler in matbin.Samplers)
            (sampler.Path, sampler.Unk14) = sampler.Type.Contains(MaskSlot, StringComparison.Ordinal) ? (lava.Glow, lava.GlowTiling)
                : sampler.Type.Contains(NormalSlot, StringComparison.Ordinal) ? (lava.Normal ?? MapModelPort.FlatNormal, lava.NormalTiling)
                : sampler.Type.Contains(AlbedoSlot, StringComparison.Ordinal) ? (lava.Albedo, lava.AlbedoTiling)
                : (MapModelPort.BlackMetallic, Vector2.One);
        foreach (var param in matbin.Params)
            if (param.Name.StartsWith("group_", StringComparison.Ordinal) && param.Name.EndsWith("CommonUV-UVParam", StringComparison.Ordinal) && param.Value is float[] { Length: 2 })
                param.Value = new[] { 1f, 1f };
            else if (param.Name == "g_BlendMode" && param.Value is int)
                param.Value = 0;
            else if (param.Name == "g_DiffuseMapColor" && param.Value is float[] { Length: 3 })
                param.Value = new[] { 1f, 1f, 1f };
            else if (IsParam(param, "color_0"))
                // The game reads it as a colour picked on a screen; the strength is float_1, which it takes as it is.
                param.Value = new[] { Srgb(lava.Hue.X), Srgb(lava.Hue.Y), Srgb(lava.Hue.Z), 1f, 1f };
            else if (IsParam(param, "float_1"))
                param.Value = lava.Strength * lava.Scale;
            else if (IsParam(param, "float_2"))
                // The power is (green + 0.5) times this, and green is 1.
                param.Value = 1 / 1.5f;
            else if (IsParam(param, "float2_1"))
                param.Value = new[] { lava.Drift.X, lava.Drift.Y };
            // How far red pushes blue about, the drift of green, and the tiling of the two.
            else if (IsParam(param, "float2_0") || IsParam(param, "float2_3"))
                param.Value = new[] { 0f, 0f };
            else if (IsParam(param, "float2_2") || IsParam(param, "float2_4"))
                param.Value = new[] { 1f, 1f };
    }

    private static float Srgb(float linear)
    {
        linear = Math.Clamp(linear, 0, 1);
        return linear <= 0.0031308f ? linear * 12.92f : 1.055f * MathF.Pow(linear, 1 / 2.4f) - 0.055f;
    }

    // ---- The glow as a mask ----

    /// <summary>The masks made from DS3's glow maps, by name: the glow map each is made from.</summary>
    public static readonly ConcurrentDictionary<string, string> Recipes = new(StringComparer.OrdinalIgnoreCase);

    private static string Register(string glow)
    {
        var name = "DKSl_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(glow.ToLowerInvariant())), 0, 6).ToLowerInvariant() + "_3m";
        Recipes.TryAdd(name, glow);
        return name;
    }

    // The game's masks are about this wide, and DS3's glow maps hold nothing finer.
    private const int Widest = 1024;

    /// <summary>
    /// The mask: red = the glow map's strongest channel as light (Elden Ring reads masks as plain numbers), green and blue 1.
    /// Null when there is no glow map.
    /// </summary>
    public static TPF.Texture? Build(string name, TPF.Texture? glow)
    {
        if (glow is null)
            return null;
        int levels = DdsMips.Read(glow.Bytes) is { } info ? Math.Max(0, (int)MathF.Ceiling(MathF.Log2(Math.Max(info.Width, info.Height) / (float)Widest))) : 0;
        var (pixels, w, h) = MapSkyFades.Decode(DdsMips.Drop(glow.Bytes, levels));
        if (pixels is null || w <= 0 || h <= 0 || pixels.Length < w * h)
            return null;
        // The channel the hue is counted in, the same for every pixel (Of).
        double[] sums = [pixels.Sum(p => MapWaters.Linear(p.r)), pixels.Sum(p => MapWaters.Linear(p.g)), pixels.Sum(p => MapWaters.Linear(p.b))];
        int channel = Array.IndexOf(sums, sums.Max());
        var table = Enumerable.Range(0, 256).Select(i => (byte)Math.Round(MapWaters.Linear((byte)i) * 255)).ToArray();
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
            (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = (table[channel switch { 0 => pixels[i].r, 1 => pixels[i].g, _ => pixels[i].b }], 255, 255, 255);
        return new TPF.Texture(name, MapSkyFades.TpfAlphaFormat, 0, WeaponTextures.Encode(rgba, w, h, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
    }

    /// <summary>What the lava of one map became, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>Material uses that glow and drift.</summary>
        public int Glowing;

        /// <summary>DS3's numbers, by picture.</summary>
        public readonly ConcurrentDictionary<string, string> Looks = new(StringComparer.OrdinalIgnoreCase);

        internal void Took(Spec l)
        {
            Interlocked.Increment(ref Glowing);
            Looks[l.Albedo] = string.Create(CultureInfo.InvariantCulture,
                $"{l.Albedo} {l.Hue.X:0.##} {l.Hue.Y:0.##} {l.Hue.Z:0.##} x{l.Strength:0.##} x{l.Scale:0.###} for the port's exposure, drifting {l.Drift.X:0.###} {l.Drift.Y:0.###} tiles a second");
        }

        public string Summary => $"lava: {Glowing} material uses glow and drift on Elden Ring's {Shader} ("
            + string.Join("; ", Looks.OrderBy(l => l.Key, StringComparer.OrdinalIgnoreCase).Take(6).Select(l => l.Value)) + ")";
    }
}
