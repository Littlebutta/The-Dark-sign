using System.Text.RegularExpressions;
using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How brightly DS3 draws the glowing parts of characters, armour and weapons, and the numbers that make Elden Ring's
/// plain glowing shader draw the same. One rule for every model.
/// <para><b>DS3</b> (its compiled shaders, read 2026-12-24) adds <c>glow map * strength</c> to the lit surface:
/// <list type="bullet">
/// <item>GXFlver_..EmiIbl: the strength is the first value of the material's GX03 item, in the model (0.05 on the Crystal
/// Lizard, 0.15 on the Outrider's sword, 0.35 on the Jailer's lantern, 2 on the Soul of Cinder's weapons, 5 on Gundyr's
/// eyes).</item>
/// <item>The ember shaders (SAT_Equip_em, C_ARSN_cinder_em, c5280LastBoss_em): GXMD value 338 times a number of the material
/// file (float_2, 1). Their glow map is EmissiveMap_1; EmissiveMap_0 is the ramp their embers scroll through, which is
/// animated and has no Elden Ring counterpart. A SpEffect's EmissiveIntensityScale takes the place of value 338 while it
/// lasts (the Abyss Watchers' swords: 0 in the model, 3 in their second phase; Friede's robe: 0, 16 as Blackflame).</item>
/// <item>C_ARSN_em: GXMD value 351 times the material file's float_1 (8).</item>
/// </list>
/// How much of it blooms is apart: the fourth value of the material file's g_GlowScale (1 on most, 0.5 on glowing skin), and
/// nothing at all in the shaders without "Glow" in their name.</para>
/// <para><b>Elden Ring</b> (C[AMSN]_Glow and C[AMSN]_Glow[Int], the same formula) adds <c>glow map * color_1 * float_1</c>
/// and blooms by g_GlowScale's fourth value. Its light is multiplied by another exposure than DS3's, so the strength is
/// too (<see cref="MapUnlitLight.Scale(float?, float)"/>, the same rule the skies follow).</para>
/// <para><b>While a SpEffect lasts</b> Elden Ring can set a number of a character's materials: SpEffectVfxParam names a
/// MaterialExParam row, that row a label ("C[AMSN]EmissiveInt", row 10000, on 19 of Elden Ring's own effects), and a shader
/// carries labels on its numbers as the CRC32 of their UTF-16 text (in its .metaparam, read 2026-12-24). C[AMSN]_Glow[Int]
/// has that label on float_1; C[AMSN]_Glow has none. So ember maps go on the first, with value 338 alone in float_1 and
/// everything else in color_1, and an effect's own value can take its place (<see cref="VfxPort"/>).</para>
/// <para>Up to 1.0.111x every glowing part was drawn at the strength of the Elden Ring material it was copied from, and
/// DS3's number was taken for the bloom: the Crystal Lizard (0.05) shone as strongly as the Soul of Cinder's armour (1).</para>
/// </summary>
public static class Ds3Glow
{
    private const int EmberId = 338, MapId = 351;

    /// <summary>What a glowing material needs on Elden Ring's glowing shader: the glow map's strength and its bloom.</summary>
    /// <param name="Strength">float_1, which a SpEffect can change.</param>
    /// <param name="Unit">The brightness of color_1: what the strength is multiplied by whatever a SpEffect makes of it.</param>
    public readonly record struct Look(float Strength, float Bloom, float Unit = 1);

    /// <summary>Elden Ring's shader whose glow strength a SpEffect can change, and the MaterialExParam row that names it.</summary>
    public const string LiveShader = "C[AMSN]_Glow[Int]";
    public const int LiveParam = 10_000;

    /// <summary>Whether a DS3 material is one of the ember shaders', whose glow strength a DS3 SpEffect can change.</summary>
    public static bool IsEmber(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists) => ChrFlow.Values(gxLists, material.GXIndex).ContainsKey(EmberId);

    /// <summary>The glow strength a DS3 SpEffectVfxParam row gives the ember maps of its character while it lasts, or null when it sets none (-1, or 0 on rows from before the field).</summary>
    public static float? Lit(PARAM.Row vfx) => Scale(vfx, "EmissiveIntensityScale");

    /// <summary>The amount of crawling embers (<see cref="Enemies.ChrEmber"/>) such a row gives its character while it lasts, or null when it sets none.</summary>
    public static float? Burning(PARAM.Row vfx) => Scale(vfx, "CinderIntensityScale");

    private static float? Scale(PARAM.Row vfx, string field) =>
        vfx.Cells.FirstOrDefault(c => c.Def.InternalName.StartsWith(field, StringComparison.OrdinalIgnoreCase))?.Value is float f && f > 0 ? f : null;

    /// <summary>The slot of a DS3 material that names its steady glow map, or null when it has none of its own (a SYSTEX dummy is none).</summary>
    public static FLVER2.Texture? Slot(FLVER2.Material material)
    {
        var slots = material.Textures.Where(t => t.ParamName.Equals("g_EmissiveTexture", StringComparison.Ordinal)
                                                 || t.ParamName.Contains("_EmissiveMap", StringComparison.Ordinal)).ToList();
        // An ember material names two, and its first is the embers' ramp whether or not the second is there.
        bool ember = slots.Any(t => t.ParamName.EndsWith("_EmissiveMap_1", StringComparison.Ordinal))
                     || material.Textures.Any(t => t.ParamName.EndsWith("_BlendMask", StringComparison.Ordinal));
        return slots.FirstOrDefault(t => t.Path.Length > 0 && !ItemText.Leaf(t.Path).StartsWith("SYSTEX", StringComparison.OrdinalIgnoreCase)
                                         && (!ember || t.ParamName.EndsWith("_EmissiveMap_1", StringComparison.Ordinal)));
    }

    /// <param name="gxLists">The DS3 model's own GX lists.</param>
    /// <param name="draw">What the DS3 material file says (<see cref="ChrBlend.Read"/>), or null when it was not read.</param>
    public static Look Of(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, ChrBlend.Ds3Draw? draw)
    {
        var values = ChrFlow.Values(gxLists, material.GXIndex);
        bool ember = values.TryGetValue(EmberId, out var own);
        if (!ember)
            own = values.TryGetValue(MapId, out var m) ? m : Gx03(gxLists, material.GXIndex) ?? 1f;
        float unit = (draw?.Emission ?? 1f) * MapUnlitLight.Scale(null);
        // A material file that was not read: only the MTDs named "Glow" bloom.
        float bloom = draw?.Bloom ?? (ChrBlend.Key(material.MTD).Contains("glow", StringComparison.Ordinal) ? 1f : 0f);
        return ember ? new Look(MathF.Max(0, own), bloom, unit) : new Look(MathF.Max(0, own) * unit, bloom);
    }

    /// <summary>The first value of the GX03 item of a DS3 material's GX list, or null.</summary>
    public static float? Gx03(IReadOnlyList<FLVER2.GXList> lists, int index)
    {
        if (index < 0 || index >= lists.Count || lists[index].FirstOrDefault(g => g.ID == "GX03")?.Data is not { Length: >= 4 } data)
            return null;
        return BitConverter.ToSingle(data, 0) is var value && float.IsFinite(value) ? value : null;
    }

    /// <summary>What a DS3 material file adds: the factor its shader puts on the glow, and how much of the glow blooms.</summary>
    public static (float Emission, float Bloom) Read(MTD mtd)
    {
        float emission = 1, bloom = 0;
        foreach (var p in mtd.Params)
            if (p.Value is float f && (p.Name.Equals("C_ARSN_em_snp_0_float_1", StringComparison.Ordinal)
                                       || (p.Name.EndsWith("_em_snp_0_float_2", StringComparison.Ordinal) && !p.Name.StartsWith("C_ARSN_em_", StringComparison.Ordinal))))
                emission = f;
            else if (p.Name == "g_GlowScale" && p.Value is float[] { Length: 4 } scale)
                bloom = scale[3];
        var shader = Path.GetFileNameWithoutExtension(ItemText.Leaf((mtd.ShaderPath ?? "").Replace('/', '\\')));
        bool blooms = shader.Contains("Glow", StringComparison.OrdinalIgnoreCase) || shader.Equals("RecursiveCrystal", StringComparison.OrdinalIgnoreCase)
                      || (!shader.StartsWith("GXFlver", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(shader, "_em(_cloth)?$", RegexOptions.IgnoreCase));
        return (emission, blooms ? bloom : 0);
    }

    private static readonly Regex OwnNumber = new(@"^C_AMSN__(Glow_(?:Int__)?|Alpha_)?snp_0_(color|float)_(\d)$", RegexOptions.Compiled);

    /// <summary>
    /// Sets the numbers of a copy of one of Elden Ring's plain materials (C[AMSN], C[AMSN]_Alpha, C[AMSN]_Glow and
    /// C[AMSN]_Glow[Int]) so that it draws DS3's textures as they are, and its glow map at <paramref name="look"/>'s
    /// strength. The shaders draw <c>colour map * color_0</c>, <c>metal map + float_0</c>, and either
    /// <c>shine + float_1</c> or, on the glowing ones, <c>glow map * color_1 * float_1</c>; a colour's fifth value is a
    /// brightness the game multiplies into it (2 to 4 on many of Elden Ring's weapons). Returns how many it set.
    /// </summary>
    public static int Neutral(MATBIN matbin, Look look = default)
    {
        int set = 0;
        foreach (var p in matbin.Params)
        {
            if (OwnNumber.Match(p.Name) is { Success: true } own)
            {
                bool glow = own.Groups[3].Value == "1" && own.Groups[1].Value.StartsWith("Glow", StringComparison.Ordinal);
                if (own.Groups[2].Value == "color")
                    p.Value = new[] { 1f, 1f, 1f, 1f, glow ? look.Unit : 1f };
                else
                    p.Value = glow ? look.Strength : 0f;
            }
            else if (p.Name == "g_DiffuseMapColor")
                p.Value = new[] { 1f, 1f, 1f };
            else if (p.Name == "g_GlowScale")
                p.Value = new[] { 1f, 1f, 1f, look.Bloom };
            else
                continue;
            set++;
        }
        return set;
    }
}
