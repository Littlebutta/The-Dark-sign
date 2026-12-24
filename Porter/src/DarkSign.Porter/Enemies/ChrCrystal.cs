using System.Numerics;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's crystals (C[Crystal].mtd: the Ravenous Crystal Lizard's back and head, the ice on Friede's scythes) on Elden
/// Ring's crystal material.
/// <para>What DS3 draws (RecursiveCrystal.spx, read from its compiled shaders 2026-12-24): glass. Behind the shine it
/// shows <c>lerp(lit surface, (1 - reflection) * the scene behind, colour map's alpha * float_0)</c>, the scene moved by
/// the normal times float_2, and adds the glow map (its "ShininessMap_0" of sampler 5) times color_1. The lizard's
/// crystals are 79 % see-through, Friede's ice 30 %.</para>
/// <para>Elden Ring still has that shader: C[Crystal]_Glow.spx mixes in the scene the same way, by a mask map and
/// float_6, moved by float_7, and adds a glow map. It also draws a second colour texture inside the crystal and a rim,
/// which are left out here (<see cref="Apply"/>).</para>
/// <para>DS3's shader takes the normal it has just turned to the world for one read from a texture and applies it
/// again. That is why its crystals glitter: most of their faces shade as if seen from the side, and mirror what is
/// around them. The port gives the model those normals (<see cref="Facets"/>).</para>
/// <para>Up to 1.0.1110 the port drew all of this on the plain material: solid grey stone, without the glow.</para>
/// </summary>
public static class ChrCrystal
{
    /// <summary>
    /// How a crystal is drawn: how much of the scene shows through where its colour map's alpha is 1, how far that is
    /// moved, its tint, and its glow map (by its new name, null for none) with its colour and bloom.
    /// </summary>
    public sealed record Look(float Clear, float Bend, Vector3 Tint, string? Glow, Vector3 GlowColour, float Bloom)
    {
        /// <summary>The maps made for it (<see cref="Maps"/>): how clear it is, its normals with an even gloss, and white.</summary>
        public string? ClearMap { get; init; }
        public string? Normal { get; init; }
        public string? White { get; init; }
    }

    /// <summary>The vanilla material it is copied from: C[Crystal]_Glow.spx, casting shadows like DS3's.</summary>
    public const string Matbin = "C[c2110]_MedalCrystal";

    private const string Ds3 = "RecursiveCrystal_snp_", Prefix = "C_Crystal__Glow_snp_";
    private const string Albedo = Prefix + "Texture2D_5_AlbedoMap", Inside = Prefix + "Texture2D_1_AlbedoMap", Clear = Prefix + "Texture2D_3_Mask1Map",
        Glow = Prefix + "Texture2D_4_EmissiveMap", Metallic = Prefix + "Texture2D_6_MetallicMap", Normals = Prefix + "Texture2D_7_NormalMap";

    // The IDs of the shader's own numbers in a model's GXMD item (from its metaparam), and the shader's defaults for them.
    private const int TintId = 113, GlowId = 118, ClearId = 111, BendId = 57;
    private const float DefaultClear = 1f, DefaultBend = 0.13f;

    // Elden Ring's shader multiplies the crystal's colour by the texture inside it and this.
    private const float InsideBrightness = 4.55f;

    // DS3's gloss here is how far a face points along the world's Z: any value, half of them 0. One for all of them:
    private const float Gloss = 0.5f, DullShine = 0.04f;

    /// <summary>The look of a DS3 crystal, or null for another material. Read before its GX list and textures are replaced.</summary>
    /// <param name="held">Whether the character has a texture of that new name.</param>
    public static Look? Of(FLVER2.Material material, IReadOnlyList<FLVER2.GXList> gxLists, ChrBlend.Ds3Draw? draw, Func<string, string> rename, Func<string, bool> held)
    {
        if (!material.Textures.Any(t => t.ParamName.StartsWith(Ds3, StringComparison.Ordinal)))
            return null;
        var numbers = ChrFlow.Numbers(gxLists, material.GXIndex);
        Vector3 Colour(int id) => numbers.GetValueOrDefault(id) is { Length: 5 } c ? new Vector3(c[0], c[1], c[2]) * c[4] : Vector3.One;
        float One(int id, float otherwise) => numbers.GetValueOrDefault(id) is { Length: 1 } n ? n[0] : otherwise;
        var glowSlot = material.Textures.FirstOrDefault(t => t.Path.Length > 0 && t.ParamName == Ds3 + "Texture2D_5_ShininessMap_0");
        var colour = Colour(GlowId);
        var glow = glowSlot is not null && colour != Vector3.Zero && rename(ChrSharedTextures.NameOf(glowSlot.Path)) is { } name && held(name) ? name : null;
        return new Look(One(ClearId, DefaultClear), One(BendId, DefaultBend), Colour(TintId), glow, glow is null ? Vector3.Zero : colour, draw?.Bloom ?? 1f);
    }

    /// <summary>The FLVER textures of a crystal, in the order Elden Ring's shader lists them.</summary>
    public static List<FLVER2.Texture> Textures() =>
        [.. new[] { Albedo, Inside, Prefix + "Texture2D_2__DistortionDepth", Clear, Glow, Metallic, Normals }
            .Select(name => new FLVER2.Texture(name, "", Vector2.One, 0, 0, 0, 0, 0))];

    /// <summary>
    /// Gives a crystal's meshes DS3's normals and the vertices Elden Ring's crystal shader reads: like every character's,
    /// and white in a first vertex colour.
    /// </summary>
    public static void Vertices(FLVER2 flver, IEnumerable<FLVER2.Mesh> meshes)
    {
        var crystals = meshes.ToList();
        foreach (var vertex in crystals.SelectMany(mesh => mesh.Vertices))
            Facets(vertex);
        White(flver, crystals);
    }

    /// <summary>The vertices Elden Ring's crystal shader reads, without a change to the normals.</summary>
    internal static void White(FLVER2 flver, IEnumerable<FLVER2.Mesh> meshes)
    {
        int layout = -1;
        foreach (var mesh in meshes)
        {
            foreach (var vertex in mesh.Vertices)
            {
                vertex.Colors.Clear();
                vertex.Colors.AddRange([new FLVER.VertexColor(1f, 1f, 1f, 1f), new FLVER.VertexColor(1f, 1f, 0f, 0f)]);
                while (vertex.UVs.Count < 2)
                    vertex.UVs.Add(vertex.UVs.Count > 0 ? vertex.UVs[0] : Vector3.Zero);
                vertex.UVs.RemoveRange(2, vertex.UVs.Count - 2);
            }
            if (layout < 0)
            {
                layout = flver.BufferLayouts.Count;
                flver.BufferLayouts.Add(
                [
                    new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
                    new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
                    new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 0),
                    new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1), new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0),
                ]);
            }
            mesh.VertexBuffers = [new FLVER2.VertexBuffer(layout)];
        }
    }

    /// <summary>
    /// Turns a vertex's normal as DS3's crystal shader does: the normal's X and Y are read as a normal map's red and green
    /// (<c>2 * value - 1</c>) and applied to the vertex's own axes. In the pose the model is made in; DS3 does it in the
    /// world, so there a face changes its glint as the lizard turns.
    /// </summary>
    internal static void Facets(FLVER.Vertex vertex)
    {
        if (vertex.Normals.Count == 0 || vertex.Normal.LengthSquared() < 1e-6f || vertex.Tangents.Count == 0)
            return;
        var normal = Vector3.Normalize(vertex.Normal);
        var held = vertex.Tangents[0];
        var tangent = new Vector3(held.X, held.Y, held.Z);
        if (tangent.LengthSquared() < 1e-6f)
            return;
        tangent = Vector3.Normalize(tangent);
        var across = Vector3.Cross(normal, tangent) * held.W;
        float x = 2 * normal.X - 1, y = 2 * normal.Y - 1, z = MathF.Sqrt(1 - MathF.Min(1, x * x + y * y));
        var turned = across * x + tangent * y + normal * z;
        if (turned.LengthSquared() < 1e-6f)
            return;
        turned = Vector3.Normalize(turned);
        // The normal map lies on the new normal: a tangent at right angles to it, nearest to where the old normal was.
        var side = normal - turned * Vector3.Dot(normal, turned);
        if (side.LengthSquared() < 1e-4f)
            side = tangent - turned * Vector3.Dot(tangent, turned);
        vertex.Normals[0] = turned;
        vertex.Tangents[0] = new Vector4(Vector3.Normalize(side), held.W);
    }

    /// <summary>The maps a crystal draws with besides the plain ones, added to <paramref name="textures"/>.</summary>
    /// <param name="material">The material as it was before its surface was converted.</param>
    /// <param name="before">The character's textures as DS3 made them.</param>
    public static Look Maps(TPF textures, Look look, ChrMaterial material, IReadOnlyDictionary<string, TPF.Texture> before)
    {
        var white = ChrMaps.White(textures, material.Character);
        var clear = material.Albedo is { } colour && before.TryGetValue(colour, out var map) ? ChrMaps.Alpha(textures, colour, map, "_clear_m") : white;
        var normal = material.Normal;
        if (normal is not null && before.TryGetValue(normal, out var normals) && Ds3Surface.FlatGloss(normals.Bytes) is { } even)
        {
            normal = $"{(normal.EndsWith("_n", StringComparison.OrdinalIgnoreCase) ? normal[..^2] : normal)}_crystal_n";
            if (!textures.Textures.Any(t => t.Name.Equals(normal, StringComparison.OrdinalIgnoreCase)))
                textures.Textures.Add(new TPF.Texture(normal, normals.Format, normals.Flags1, even, normals.Platform));
        }
        return look with { ClearMap = clear, Normal = normal, White = white };
    }

    /// <summary>Fills a copy of <see cref="Matbin"/> with a DS3 crystal's maps and numbers, and returns how many samplers name a DS3 texture.</summary>
    public static int Apply(MATBIN matbin, ChrMaterial material, Look look)
    {
        int named = 0;
        foreach (var sampler in matbin.Samplers)
        {
            var texture = sampler.Type switch
            {
                Albedo => material.Albedo, Metallic => material.Metallic, Normals => look.Normal, Clear => look.ClearMap,
                Glow => look.Glow ?? look.White, Inside => look.White, _ => null,
            };
            if (texture is null)
                continue;
            sampler.Path = $"{material.TextureFolder}{texture}.tif";
            sampler.Unk14 = material.UvScale;
            named++;
        }
        var glow = look.GlowColour * MapUnlitLight.Scale(null);
        foreach (var p in matbin.Params)
            p.Value = p.Name switch
            {
                "g_BlendMode" => 0,
                "g_AlphaRef" => new[] { 0, 0 },
                "g_DiffuseMapColor" => new[] { 1f, 1f, 1f },
                "g_GlowScale" => new[] { 1f, 1f, 1f, look.Bloom },
                Prefix + "0_color_5" => new[] { look.Tint.X, look.Tint.Y, look.Tint.Z, 1f, 1 / InsideBrightness },
                Prefix + "0_color_3" => new[] { glow.X, glow.Y, glow.Z, 1f, 1f },
                // The rim, and how deep the texture inside lies.
                Prefix + "0_color_2" => new[] { 0f, 0f, 0f, 1f, 0f },
                Prefix + "0_float_0" => 0f,
                // How clear: float_6 * mask, plus a share of its own from the front (20) and at the outline (19).
                Prefix + "0_float_6" => look.Clear,
                Prefix + "0_float_19" or Prefix + "0_float_20" => 0f,
                Prefix + "0_float_7" => look.Bend,
                // Added to the metal and the gloss map.
                Prefix + "0_float_3" => 0f,
                Prefix + "0_float_4" => Ds3Surface.Gloss(Gloss, DullShine) - 128 / 255f,
                _ => p.Value,
            };
        return named;
    }
}
