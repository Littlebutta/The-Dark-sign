using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's fur (C[Fur].mtd: the wolves of Ariandel, the Gravetender's Greatwolf, the Millwood Knights' cloaks) on Elden
/// Ring's fur material.
/// <para>What DS3 draws (Fur_FDP.spx, read from its compiled shaders 2026-12-24): <c>strand * tint * body * 5</c>. The
/// strands (their alpha cuts the fur cards out) lie on the first UV set, the body's own colour texture on the second,
/// the strands' normals and gloss carry the shape, and the body's normals are added to them at a share of their own.
/// The tint and that share are per material, in the model's GX list.</para>
/// <para>Elden Ring still has that shader under a new name: C[Fur].spx draws <c>strand * tint * body * 4.55</c>, with
/// the strands on the third UV set and the body on the first. Up to 1.0.1110 the port drew the strands alone on the
/// plain material, so all fur was the strands' mid grey: the Millwood Knights' dark brown cloaks came out three times
/// too bright, the brown wolves grey, the white ones too dark.</para>
/// </summary>
public static class ChrFur
{
    /// <summary>
    /// A fur material's body side: its colour and normal map (by their new names), how often each repeats, how much of
    /// the normal map is added to the strands', and DS3's tint.
    /// </summary>
    public sealed record Look(string Body, string? BodyNormal, Vector2 BodyScale, Vector2 BodyNormalScale, float BodyNormalShare, Vector3 Tint);

    /// <summary>
    /// The vanilla material it is copied from: C[Fur].spx without its second kind of fur (GXFT_SATStaticSwitch 0) and with
    /// neutral values, in the folder of the other character materials (C[Fur] itself lies in two folders of its own).
    /// </summary>
    public const string Matbin = "C[c2010]_HD_Hair";

    private const string Prefix = "C_Fur__snp_";
    private const string Body = Prefix + "Texture2D_8_AlbedoMap", BodyNormal = Prefix + "Texture2D_0_NormalMap", Metallic = Prefix + "Texture2D_3_MetallicMap";
    private const string Strand = Prefix + "Texture2D_1_AlbedoMap", StrandNormal = Prefix + "Texture2D_6_NormalMap";

    // The brightness each game's shader multiplies strand and body by.
    private const float Ds3Brightness = 5f, ErBrightness = 4.55f;

    // The IDs of the shader's own numbers in a model's GXMD item, and the shader's defaults for them.
    private const int TintId = 362, NormalShareId = 373;
    private const float DefaultNormalShare = 1f;

    /// <summary>The body side of a DS3 fur material, or null for another one. Read before its GX list and textures are replaced.</summary>
    /// <param name="held">Whether the character has a texture of that new name.</param>
    public static Look? Of(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, Func<string, string> rename, Func<string, bool> held)
    {
        if (!ChrModel.IsFur(material.MTD) || Slot(material, "_AlbedoMap_1") is not { } body || !held(NameOf(body, rename)))
            return null;
        var numbers = ChrFlow.Numbers(gxLists, material.GXIndex);
        var tint = ChrColour.Of(numbers, TintId) ?? Vector3.One;
        float share = numbers.GetValueOrDefault(NormalShareId) is { Length: 1 } n ? n[0] : DefaultNormalShare;
        var normal = Slot(material, "_NormalMap_1") is { } slot && held(NameOf(slot, rename)) ? slot : null;
        return new Look(NameOf(body, rename), normal is null ? null : NameOf(normal, rename), Scale(body), normal is null ? Vector2.One : Scale(normal), share, tint);
    }

    /// <summary>
    /// What DS3's fur multiplies its strands with, as one colour, for a shader that reads the strands alone (the furs among
    /// DS3's map objects). Null for another material.
    /// </summary>
    /// <param name="bodyOf">A texture's mean colour, linear; a brown coat's when it isn't known.</param>
    public static Vector3? OneColour(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, Func<string, Vector3?> bodyOf)
    {
        if (!ChrModel.IsFur(material.MTD ?? ""))
            return null;
        var body = (Slot(material, "_AlbedoMap_1") is { } slot ? bodyOf(slot.Path) : null) ?? new Vector3(0.12f, 0.1f, 0.08f);
        return Ds3Brightness * body * (ChrColour.Of(ChrFlow.Numbers(gxLists, material.GXIndex), TintId) ?? Vector3.One);
    }

    /// <summary>The FLVER textures of a fur material, in the order Elden Ring's own fur meshes list them (c2100, c4080).</summary>
    public static List<FLVER2.Texture> Textures() =>
        [.. new[] { Body, BodyNormal, Strand, Prefix + "Texture2D_2_AlbedoMap", Metallic, Prefix + "Texture2D_4_NormalMap", StrandNormal }
            .Select(name => new FLVER2.Texture(name, "", Vector2.One, 0, 0, 0, 0, 0))];

    /// <summary>
    /// Gives a mesh drawn with a fur material the vertices Elden Ring's fur shader reads: the body's UVs first (twice, the
    /// second is unused), the strands' third; a tangent for each normal map (DS3 has one for both); and white in the
    /// first vertex colour, whose alpha the shader multiplies the strands' cut by.
    /// </summary>
    public static void Vertices(FLVER2 flver, IEnumerable<FLVER2.Mesh> meshes)
    {
        int layout = -1;
        foreach (var mesh in meshes)
        {
            foreach (var vertex in mesh.Vertices)
            {
                var strand = vertex.UVs.Count > 0 ? vertex.UVs[0] : Vector3.Zero;
                var body = vertex.UVs.Count > 1 ? vertex.UVs[1] : strand;
                Refill(vertex.UVs, body, body, strand);
                var tangent = vertex.Tangents.Count > 0 ? vertex.Tangents[0] : new Vector4(1, 0, 0, 1);
                Refill(vertex.Tangents, tangent, tangent);
                Refill(vertex.Colors, new FLVER.VertexColor(1f, 1f, 1f, 1f), new FLVER.VertexColor(1f, 1f, 0f, 0f));
            }
            if (layout < 0)
            {
                layout = flver.BufferLayouts.Count;
                flver.BufferLayouts.Add(
                [
                    new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
                    new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 4),
                    new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0),
                    new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
                    new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0), new(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 1),
                ]);
            }
            mesh.VertexBuffers = [new FLVER2.VertexBuffer(layout)];
        }

        static void Refill<T>(List<T> list, params T[] values)
        {
            list.Clear();
            list.AddRange(values);
        }
    }

    /// <summary>
    /// The body's maps as the fur draws them, added to <paramref name="textures"/>. Elden Ring's gloss here is
    /// <c>2 * body gloss * strand gloss</c>, DS3's the strands' alone, so the body's normal map gets a copy with a flat
    /// gloss of a half. The body's colour is drawn as DS3 made it: where the body's own material recoloured it for its
    /// metal, a copy from <paramref name="before"/> is kept.
    /// </summary>
    public static Look Maps(TPF textures, Look look, IReadOnlyDictionary<string, TPF.Texture> before)
    {
        string Add(string name, TPF.Texture like, byte[] dds)
        {
            var copy = $"{name[..^2]}_fur{name[^2..]}";
            if (!textures.Textures.Any(t => t.Name.Equals(copy, StringComparison.OrdinalIgnoreCase)))
                textures.Textures.Add(new TPF.Texture(copy, like.Format, like.Flags1, dds, like.Platform));
            return copy;
        }

        var normal = look.BodyNormal is { } n && before.TryGetValue(n, out var map) && Ds3Surface.FlatGloss(map.Bytes) is { } flat ? Add(n, map, flat) : null;
        bool recoloured = before.TryGetValue(look.Body, out var body)
            && textures.Textures.FirstOrDefault(t => t.Name.Equals(look.Body, StringComparison.OrdinalIgnoreCase)) is { } now && !ReferenceEquals(now.Bytes, body.Bytes);
        return look with { Body = recoloured ? Add(look.Body, body!, body!.Bytes) : look.Body, BodyNormal = normal };
    }

    /// <summary>Fills a copy of <see cref="Matbin"/> with a DS3 material's maps and numbers, and returns how many samplers name a DS3 texture.</summary>
    public static int Apply(MATBIN matbin, ChrMaterial material, Look look)
    {
        int named = 0;
        foreach (var sampler in matbin.Samplers)
        {
            var texture = sampler.Type switch
            {
                Body => look.Body, BodyNormal => look.BodyNormal, Metallic => material.Metallic,
                Strand => material.Albedo, StrandNormal => material.Normal, _ => null,
            };
            sampler.Path = texture is null ? "" : $"{material.TextureFolder}{texture}.tif";
            // 0 0: the sampler repeats as its group does. The body's normals repeat on their own (once in 100 on the wolves).
            sampler.Unk14 = sampler.Type == BodyNormal && look.BodyNormalScale != look.BodyScale ? look.BodyNormalScale : Vector2.Zero;
            named += texture is null ? 0 : 1;
        }
        foreach (var p in matbin.Params)
            p.Value = p.Name switch
            {
                "g_AlphaRef" => new[] { material.AlphaRef, material.AlphaSpread },
                "group_1_CommonUV-UVParam" => new[] { material.UvScale.X, material.UvScale.Y },
                "group_2_CommonUV-UVParam" => new[] { look.BodyScale.X, look.BodyScale.Y },
                Prefix + "0_color_0" => ChrColour.Write(look.Tint * (Ds3Brightness / ErBrightness)),
                Prefix + "0_float_4" => look.BodyNormalShare,
                _ => p.Value,
            };
        return named;
    }

    private static FLVER2.Texture? Slot(FLVER2.Material material, string ending) =>
        material.Textures.FirstOrDefault(t => t.Path.Length > 0 && t.ParamName.EndsWith(ending, StringComparison.Ordinal));

    private static string NameOf(FLVER2.Texture texture, Func<string, string> rename) => rename(ChrSharedTextures.NameOf(texture.Path));

    private static Vector2 Scale(FLVER2.Texture texture) => texture.TilingScale is { X: > 0, Y: > 0 } scale ? scale : Vector2.One;
}
