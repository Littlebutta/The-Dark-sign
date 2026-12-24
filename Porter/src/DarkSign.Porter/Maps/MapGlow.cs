using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The light DS3's map surfaces give off by themselves: the ice and snow of the Painted World, the demon roots under the
/// Smouldering Lake, the corpses of the Profaned Capital, the thrones of Firelink Shrine. Up to 1.0.112x the port left all of it out.
/// <para>
/// <b>DS3</b> (its shaders, read 2026-12-24) adds a glow map to the lit surface, unlit, at a strength from the model's GX list:
/// <list type="bullet">
/// <item>GXFlver_ColDifSpcBumpEmi (M[ARSN]_em, _l_em): <c>g_EmissiveTexture * GX03[0]</c>, at the map's own tiling.</item>
/// <item>The same with "Glow" in its name: it blooms too, by the material file's g_GlowScale (1 in every map material).</item>
/// <item>MultiBlend2_et1_em (M[ARSN]_m_em, _l_m_em): <c>lerp(EmissiveMap_0, EmissiveMap_1, w) * GXMD 91</c>, w = the terrain
/// blends' own weight of the second layer (<see cref="MapBlendEdges.TerrainLayer"/>). Its _Mask versions multiply that by
/// one or two mask textures that drift and pulse (<see cref="MapEmbers"/>; without its shader, the masks' mean).</item>
/// </list>
/// Those two-layer materials don't say "2m" as the terrain blends do, so the port also drew them with their first layer
/// alone: over a thousand pieces of the Painted World and the Smouldering Lake had lost the snow on their stone
/// (<see cref="MapTerrainBlends.LayerCount"/>).
/// </para>
/// <para>
/// <b>Elden Ring</b> has the same three: M[AMSN]_Emissive adds <c>glow map * GXMD 244</c> and reads a metal map as M[AMSN]
/// does, M[AMSN_V]_Emissive_Glow also blooms by g_GlowScale's fourth value, M[AMSN_V][Mb2]_Emissive mixes two layers with a
/// glow map each (float_3 and float_7 of the MATBIN) by the curve of [Mb3] (<see cref="MapBlendEdges.TerrainFit"/>). It has
/// a third glow by another weight, which the port leaves at 0.
/// </para>
/// <para>
/// The light of both games is multiplied by the exposure, which differs, so the strength is DS3's times
/// <see cref="MapUnlitLight.Scale(float?, float)"/>, the rule of the skies and of the characters' glow (<see cref="Ds3Glow"/>).
/// </para>
/// </summary>
public static class MapGlow
{
    /// <summary>The template kinds: one layer, one layer that blooms, two layers.</summary>
    public const string Kind = "opaque-glow", BloomKind = "opaque-bloom", LayeredKind = "blend2-glow";

    /// <summary>The glow map of a surface or of one of its layers, and DS3's strength of it.</summary>
    public sealed record Map(string Texture, Vector2 Tiling, float Strength)
    {
        /// <summary>Whether DS3's shader lets it bloom.</summary>
        public bool Blooms { get; init; }

        /// <summary>What a MATBIN is made from, as text.</summary>
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{Texture}|{Tiling.X:R},{Tiling.Y:R}");
    }

    public static bool Is(string kind) => kind is Kind or BloomKind;

    // ---- DS3's side ----

    private const int StrengthId = 91;

    /// <summary>
    /// The glow of a DS3 material's one layer (a terrain blend's first), or null when it has none.
    /// </summary>
    /// <param name="gxLists">The DS3 model's own GX lists.</param>
    /// <param name="look">A texture's mean, for the masks (<see cref="MapModelPort.TextureLook"/>).</param>
    public static Map? Of(FLVER2.Material m, IReadOnlyList<FLVER2.GXList> gxLists, Func<string, MapWaters.Texel?>? look = null)
    {
        if (Layer(m, gxLists, 0, look) is { } first)
            return first;
        if (Named(m.Textures.FirstOrDefault(t => t.ParamName == "g_EmissiveTexture")) is not { } map)
            return null;
        float strength = Ds3Glow.Gx03(gxLists, m.GXIndex) ?? 1;
        return strength > 0 ? new Map(MapLayeredMaterials.Name(map), MapLayeredMaterials.Tiling(map), strength)
            { Blooms = Path.GetFileNameWithoutExtension(ItemText.Leaf(m.MTD ?? "")).Contains("Glow", StringComparison.OrdinalIgnoreCase) } : null;
    }

    /// <summary>The glow of layer <paramref name="k"/> of a DS3 MultiBlend2_et1_em material, or null when it is none or the layer has no glow map.</summary>
    public static Map? Layer(FLVER2.Material m, IReadOnlyList<FLVER2.GXList> gxLists, int k, Func<string, MapWaters.Texel?>? look = null)
    {
        if (Slot(m, k) is not { } map)
            return null;
        float strength = MapUnlitLight.ParamsOf(gxLists, m).FirstOrDefault(p => p.Id == StrengthId && p.Type == 1) is { Values: { } v } && float.IsFinite(v[0]) ? v[0] : 1;
        var masks = m.Textures.Where(t => t.ParamName.Contains("_EmissiveMask", StringComparison.OrdinalIgnoreCase) && Named(t) is not null)
            .Select(t => look?.Invoke(t.Path)?.Red).OfType<float>().ToList();
        if (masks.Count > 0)
            strength *= masks.Average();
        return strength > 0 ? new Map(MapLayeredMaterials.Name(map), MapLayeredMaterials.Tiling(map), strength) : null;
    }

    /// <summary>The glow map of layer <paramref name="k"/> of a two-layer material, or null.</summary>
    internal static FLVER2.Texture? Slot(FLVER2.Material m, int k) =>
        Named(m.Textures.FirstOrDefault(t => t.ParamName.EndsWith($"GSBlendMap_EmissiveMap_{k}", StringComparison.OrdinalIgnoreCase)));

    private static FLVER2.Texture? Named(FLVER2.Texture? t) => t is not null && IsNamed(t) ? t : null;

    /// <summary>Whether a slot holds a texture of its own: DS3 fills one that has nothing to say with a SYSTEX dummy.</summary>
    internal static bool IsNamed(FLVER2.Texture t) =>
        t.Path.Length > 0 && !MapLayeredMaterials.Name(t).StartsWith("SYSTEX", StringComparison.OrdinalIgnoreCase);

    // ---- Elden Ring's side: the templates ----

    /// <summary>Vanilla materials on each shader, tried in order, taken by name from allmaterial.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Matbins = new Dictionary<string, string[]>
    {
        [Kind] = ["m16_00_267", "m39_12_812"],
        [BloomKind] = ["m10_00_335", "m11_00_138", "m12_04_275"],
        [LayeredKind] = ["m12_06_657", "m12_06_659", "m12_06_660"],
    };

    // Tint, metal offset and strength are GXMD's numbers for the shader's color_0 and floats; Number is the shader's own
    // (word 18 of its metaparam), which the GXMD item carries. The two-layer one has its numbers in the MATBIN.
    private static readonly IReadOnlyDictionary<string, (string Shader, int Number, int Tint, int Metal, int Strength)> Shaders =
        new Dictionary<string, (string, int, int, int, int)>
        {
            [Kind] = ("M[AMSN]_Emissive", 141, 248, 239, 244),
            [BloomKind] = ("M[AMSN_V]_Emissive_Glow", 143, 249, 246, 244),
            [LayeredKind] = ("M[AMSN_V][Mb2]_Emissive", 0, 0, 0, 0),
        };

    /// <summary>The glowing templates these MATBINs have, laid out as their shaders' inputs ask.</summary>
    public static IEnumerable<MapModelPort.MaterialTemplate> Templates(IReadOnlyDictionary<string, BinderFile> matbins, FLVER2.GXList terminatorFrom)
    {
        foreach (var (kind, names) in Matbins)
            foreach (var name in names)
            {
                if (!matbins.TryGetValue(name, out var file) || MapLayeredMaterials.Read(file) is not { } matbin || !Usable(kind, matbin))
                    continue;
                var gx = new FLVER2.GXList { TerminatorID = terminatorFrom.TerminatorID, TerminatorLength = terminatorFrom.TerminatorLength };
                if (kind != LayeredKind)
                    gx.Add(new FLVER2.GXItem("GXMD", Shaders[kind].Number, Numbers(kind, 1)));
                gx.Add(new FLVER2.GXItem("GX00", 102, MapLayeredMaterials.Gx00()));
                yield return new MapModelPort.MaterialTemplate(kind, name, file, MapLayeredMaterials.Slot(name, matbin), gx,
                    kind == LayeredKind ? LayeredLayout() : MapSurfaces.Layout());
                break;
            }
    }

    private static byte[] Numbers(string kind, float strength)
    {
        var s = Shaders[kind];
        return MapLayeredMaterials.Gxmd((s.Tint, [1, 1, 1, 1, 1]), (s.Metal, [0]), (s.Strength, [strength]));
    }

    private static bool Usable(string kind, MATBIN matbin)
    {
        if (!Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? "")).Equals(Shaders[kind].Shader, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(matbin.SourcePath))
            return false;
        if (kind != LayeredKind)
            return matbin.Samplers.Select(s => GlowSampler.IsMatch(s.Type) ? ("glow", 0) : MapModelPort.Role(s.Type)).ToHashSet()
                .SetEquals([("albedo", 0), ("normal", 0), ("glow", 0), .. kind == Kind ? new (string, int)?[] { ("metallic", 0) } : []]);
        return matbin.Samplers.Count == 8 && matbin.Samplers.Select(s => SlotOf(s.Type)).ToHashSet().SetEquals(
                   [("albedo", 0), ("albedo", 1), ("normal", 0), ("normal", 1), ("edge", 0), ("glow", 0), ("glow", 1), ("glow", 2)])
               && Off.Keys.Concat(["float_1", "float_3", "float_7"]).All(n => matbin.Params.Any(p => IsParam(p, n) && p.Value is float));
    }

    // [Mb3]'s layout and four more normalized bytes, whose third is taken off the third glow.
    private static FLVER2.BufferLayout LayeredLayout() =>
        [.. MapSurfaces.Layout(), new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1), new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 2)];

    private static readonly Regex GlowSampler = new(@"_EmissiveMap_0$", RegexOptions.IgnoreCase), TextureNumber = new(@"_Texture2D_(\d+)_");

    /// <summary>What a sampler of the two-layer shader holds, by texture number (its three glow maps are all named "AlbedoMap"), or null for one it doesn't have.</summary>
    public static (string Role, int Layer)? SlotOf(string sampler) => TextureNumberOf(sampler) switch
    {
        2 => ("albedo", 0),
        3 => ("albedo", 1),
        0 => ("normal", 0),
        1 => ("normal", 1),
        4 => ("edge", 0),
        6 => ("glow", 0),
        7 => ("glow", 1),
        8 => ("glow", 2),
        _ => null,
    };

    /// <summary>The number in a sampler's name ("..._Texture2D_8_AlbedoMap_1" is 8), or -1.</summary>
    internal static int TextureNumberOf(string sampler) =>
        TextureNumber.Match(sampler) is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1;

    // The third glow (float_6, its step float_10) and a term of the surface DS3 has nothing for (float_5, 8 and 11).
    private static readonly IReadOnlyDictionary<string, float> Off = new Dictionary<string, float>
        { ["float_5"] = 0, ["float_6"] = 0, ["float_8"] = 0, ["float_10"] = 1, ["float_11"] = 0 };

    private static bool IsParam(MATBIN.Param p, string name) => p.Name.EndsWith("_snp_0_" + name, StringComparison.OrdinalIgnoreCase);

    // ---- One material ----

    /// <summary>The GX list of one glowing material: the template's, with this material's strength.</summary>
    /// <param name="scale">The strength of the port's unlit light over DS3's (<see cref="MapModelPort.UnlitScale"/>).</param>
    public static FLVER2.GXList GxList(MapModelPort.MaterialTemplate template, Map glow, float scale)
    {
        var list = new FLVER2.GXList { TerminatorID = template.GxList.TerminatorID, TerminatorLength = template.GxList.TerminatorLength };
        foreach (var item in template.GxList)
            list.Add(new FLVER2.GXItem(item.ID, item.Unk04, item.ID == "GXMD" ? Numbers(template.Kind, glow.Strength * scale) : (byte[])item.Data.Clone()));
        return list;
    }

    /// <summary>Points a copy of a one-layer template's MATBIN at a glow map (its other textures: <see cref="MapModelPort.MatbinFiles"/>).</summary>
    public static void Fill(MATBIN matbin, Map glow)
    {
        foreach (var sampler in matbin.Samplers.Where(s => GlowSampler.IsMatch(s.Type)))
        {
            sampler.Path = glow.Texture;
            sampler.Unk14 = glow.Tiling;
        }
        foreach (var param in matbin.Params.Where(p => p.Name == "g_GlowScale" && p.Value is float[] { Length: 4 }))
            param.Value = new[] { 1f, 1f, 1f, glow.Blooms ? 1f : 0f };
    }

    /// <summary>The same for the two-layer shader's glow maps and numbers (its layers: <see cref="MapLayeredMaterials.Fill"/>).</summary>
    public static void Fill(MATBIN matbin, MapLayeredMaterials.Spec spec)
    {
        foreach (var param in matbin.Params.Where(p => p.Value is float))
            if (IsParam(param, "float_1"))
                param.Value = spec.K;
            else if (IsParam(param, "float_3"))
                param.Value = (spec.Layers[0].Glow?.Strength ?? 0) * spec.GlowScale;
            else if (IsParam(param, "float_7"))
                param.Value = (spec.Layers[1].Glow?.Strength ?? 0) * spec.GlowScale;
            else if (Off.FirstOrDefault(o => IsParam(param, o.Key)) is { Key: not null } off)
                param.Value = off.Value;
    }

    /// <summary>What the materials of one map (or of the objects) took, for the port log.</summary>
    public sealed class Stats
    {
        /// <summary>Glowing materials on each shader, and shiny ones of two layers that lost DS3's metal for their glow.</summary>
        public int Single, Blooming, Layered, Dull;

        /// <summary>The glowing materials drawn without their glow, by the kind they took instead.</summary>
        public readonly ConcurrentDictionary<string, int> Without = new(StringComparer.Ordinal);

        /// <summary>DS3's strengths, by glow map.</summary>
        public readonly ConcurrentDictionary<string, float> Strengths = new(StringComparer.OrdinalIgnoreCase);

        public bool Any => Single + Blooming + Layered + Without.Count > 0;

        public string Summary(float scale) => string.Create(CultureInfo.InvariantCulture,
            $"glow: {Single + Blooming + Layered} material uses give off DS3's own light ({Single} of one layer, {Blooming} that bloom, {Layered} of two layers), x{scale:0.###} for the port's exposure")
            + (Strengths.IsEmpty ? "" : " (" + string.Join(", ", Strengths.OrderBy(s => s.Key, StringComparer.OrdinalIgnoreCase).Take(12)
                .Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Key} {s.Value:0.##}"))) + (Strengths.Count > 12 ? ", ..." : "") + ")")
            + (Dull > 0 ? $"; {Dull} of two layers keep their glow instead of their metal (Elden Ring has no shader with both)" : "")
            + (Without.IsEmpty ? "" : "; without their glow: " + string.Join(", ", Without.OrderBy(w => w.Key, StringComparer.Ordinal).Select(w => $"{w.Value} drawn as {w.Key}")));

        internal void Took(string kind, params Map?[] glows)
        {
            Interlocked.Increment(ref (kind == BloomKind ? ref Blooming : ref kind == Kind ? ref Single : ref Layered));
            foreach (var glow in glows.OfType<Map>())
                Strengths[glow.Texture] = glow.Strength;
        }
    }
}
