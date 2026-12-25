using System.Collections.Concurrent;
using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's see-through sky layers drawn with DS3's fade baked into the texture's alpha. The layers are the cloud bands,
/// haze and far mountain rings around a DS3 sky dome (M[A]_al_NoLight), its additive sun glows (M[A]_add,
/// M[A]_Add_NoLight) and its soft cloud cards (M[A]_al_m_NoLight_Opacity).
/// <para>
/// <b>Why (measured 2026-11-25 on DS3 m30 m009000 and m45 m091020 and on Elden Ring's allmaterial.matbinbnd):</b>
/// DS3 draws these layers with shaders that multiply in a per-vertex fade. That is the vertex colour alpha on the
/// al_NoLight and add meshes (red 1, green 0, blue 1, alpha = fade), and UV channel 3 on the Opacity cards. Their
/// albedos are BC1 with no alpha. Elden Ring's unlit map shader M[A]_NoLight blends only by its albedo's alpha.
/// Vanilla m15_00_865 is M[A]_NoLight with g_BlendMode 2 and an albedo with alpha. It has no vertex-colour input
/// (#258's lookup). So every layer drew as a solid sheet of its RGB. Up to the 1.0.62x builds the port cut the
/// triangles DS3 shows under half visible (<see cref="MapUnlitBlends"/>), which left hard polygon edges.
/// The 2026-11-24 sky audit (reports/sky-audit) saw these on 1.0.628:
/// <list type="bullet">
/// <item>High Wall / Undead Settlement / Lothric Castle: a dark grey disc overhead. On High Wall that is the sky_02
/// ring 2.0 to 3.3 km up, which DS3 shows at alpha 0 to 0.5 (mean 0.2).</item>
/// <item>The Kiln's grey triangle and the Ringed City's flat blue and pink panels.</item>
/// <item>The High Wall horizon seam: its sky_05 haze (alpha at most 0.11) was cut away whole.</item>
/// </list>
/// Baking didn't help either (1.0.636 still drew High Wall's layers solid): no vanilla model draws M[A]_NoLight blended
/// at all. Since 2026-11-25 the cloud bands, haze and glows are drawn by Elden Ring's own DS3-style sky material
/// instead (map\matxml\M[A]_al_NoLight on GXFlver_Col, the shader vanilla effect model s83200 uses with DS3's sky
/// layout; see <see cref="MapModelPort.LegacyBlendMatbin"/>), which multiplies in DS3's vertex fade as DS3 did. They
/// aren't baked then; only the Opacity cards (UV fade and masks) still are, onto that material.
/// </para>
/// <para>
/// <b>The cloud cards.</b> 83 of them on 10 maps: Archdragon Peak's sea of clouds (31), the Ringed City's cloud banks
/// (12), the Dreg Heap's (8), the mist in Irithyll's valley, the clouds below the High Wall. They were left out from PR
/// 317 to 2026-12-24, as the Painted World's "cloud tower" was taken for one; that was Elden Ring's own fog volume (PR
/// 392). They are drawn as DS3's shader does (Fujir_Nolight_OpacityBlend, read 2026-12-24): albedo * colour * power, seen
/// through mask 1 * mask 2 * the vertex's fade. Each of the three textures has texture coordinates of its own
/// (<see cref="UvShift"/>), and up to PR 317 the bake read all three at the first's. The colour and power
/// (<see cref="MapUnlitLight"/>), 0.3 to 4 times, were missing too. Since then they drift (<see cref="MapCloudDrift"/>): the
/// fade is the vertices' and the texture, without it, repeats. A card that can't be drawn so keeps the bake described below.
/// </para>
/// <para>
/// <b>What it does:</b> each such mesh gets a texture of its own that covers the mesh's UV range once. Its RGB is the
/// DS3 albedo at DS3's tiling, and its alpha is albedo alpha × the mesh's fade, rasterised in UV space. The Opacity
/// cards also multiply in both opacity masks, at rest (DS3 scrolls them). The mesh's UVs are moved to 0..1 over that
/// texture and its tiling becomes 1 x 1. The layer then draws through the unlit template, blended for al_NoLight and
/// Opacity (<see cref="MapModelPort.UnlitBlendParams"/>) and added for add (<see cref="MapModelPort.UnlitAddParams"/>).
/// Nothing is cut, so the fade stays as soft as DS3's. A mesh whose UVs span more than <see cref="MaxSpan"/> tiles
/// can't be covered by one texture. It keeps the old cut rule (al_NoLight) or is left out (the others), and the log
/// counts it.
/// </para>
/// </summary>
public static class MapSkyFades
{
    /// <summary>The derived textures' names: DS3 albedo + this + a hash of what they're made from.</summary>
    public const string Suffix = "_dkfade_";

    /// <summary>The most tiles of UV range one baked texture covers on either axis.</summary>
    public const float MaxSpan = 8f;

    /// <summary>The fade raster's size (the fade is a vertex interpolation, so it is smooth).</summary>
    public const int FadeSize = 256;

    /// <summary>The DS3 kinds whose fade is baked.</summary>
    public static bool Bakes(string kind) => kind is "nolight-blend" or "nolight-add" or "nolight-opacity";

    /// <summary>
    /// How far a mask's texture coordinates are from the albedo's: the same everywhere on most cards (0, or 614 of 2048), a
    /// raster over the mesh (<see cref="FadeSize"/> square, x and y in turn) where they differ in shape.
    /// </summary>
    public sealed record UvShift(Vector2 Same, float[]? Raster = null)
    {
        public Vector2 At(Vector2 t) => Raster is null ? Same : new Vector2(SampleRaster(Raster, 2, 0, t), SampleRaster(Raster, 2, 1, t));
    }

    /// <summary>How one baked texture is made, from DS3 textures read when the area's textures are written.</summary>
    public sealed record Recipe(string Kind, string Albedo, Vector2 AlbedoScale, string? Mask1, Vector2 Mask1Scale,
        string? Mask2, Vector2 Mask2Scale, Vector2 UvMin, Vector2 UvSpan, byte[] Fade)
    {
        /// <summary>How far the albedo's texture coordinates are from those the texture is laid out in.</summary>
        public Vector2 AlbedoOffset { get; init; }
        public UvShift Mask1Uv { get; init; } = new(Vector2.Zero);
        public UvShift Mask2Uv { get; init; } = new(Vector2.Zero);

        /// <summary>A drifting card's texture (<see cref="MapCloudDrift"/>): it repeats and holds no fade.</summary>
        public bool Repeats => Fade.Length == 0;
    }

    /// <summary>Every baked texture any map port asked for, by name (the names hash their recipe, so maps share them).</summary>
    public static readonly ConcurrentDictionary<string, Recipe> Recipes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What <see cref="Apply"/> did, for the port log.</summary>
    public sealed class Stats
    {
        public int Meshes, Baked, Empty, TooWide, VertexFaded, Cards;
        public readonly SortedDictionary<string, int> Kinds = new(StringComparer.Ordinal);
        /// <summary>The drifting cloud cards' textures, each with its drift (<see cref="MapCloudDrift.Describe"/>).</summary>
        public readonly List<string> Drifting = [];
        public readonly List<string> Textures = [];

        public void Add(Stats other)
        {
            lock (this)
            {
                Meshes += other.Meshes;
                Baked += other.Baked;
                Empty += other.Empty;
                TooWide += other.TooWide;
                VertexFaded += other.VertexFaded;
                Cards += other.Cards;
                foreach (var (k, n) in other.Kinds)
                    Kinds[k] = Kinds.GetValueOrDefault(k) + n;
                Textures.AddRange(other.Textures);
                Drifting.AddRange(other.Drifting);
            }
        }

        public string Summary =>
            $"sky fades: {Meshes} see-through sky meshes ({string.Join(", ", Kinds.Select(k => $"{k.Key} {k.Value}"))}); "
            + (VertexFaded > 0 ? $"{VertexFaded} drawn by Elden Ring's legacy sky material ({MapModelPort.LegacyBlendMatbin}) with DS3's own vertex fade, " : "")
            + (Drifting.Count > 0 ? $"{Drifting.Count} soft cloud cards drift ({string.Join(", ", Drifting.Distinct().OrderBy(t => t, StringComparer.Ordinal))}), " : "")
            + $"{Baked} drawn with DS3's fade baked into a texture of their own"
            + (Cards > 0 ? $" ({Cards} of them soft cloud cards, M[A]_al_m_NoLight_Opacity)" : "") + $", {Empty} wholly faded out in DS3 and left out"
            + (TooWide > 0 ? $", {TooWide} with UVs over {MaxSpan:0} tiles (al_NoLight keeps the half-visible cut, others left out)" : "")
            + (Textures.Count > 0 ? " (" + string.Join(", ", Textures.Distinct().OrderBy(t => t, StringComparer.Ordinal).Take(16)) + ")" : "");
    }

    /// <summary>
    /// The fade DS3 multiplies into a vertex of a layer of this kind: the vertex colour alpha, or for an Opacity card
    /// the first value of its UByte4Norm UV member (m45 m091020: UV3 = fade, fade, 0, 0 after three float UVs), at
    /// <paramref name="fadeUv"/> in the vertex's UV list.
    /// </summary>
    public static float Fade(FLVER.Vertex v, string kind, int fadeUv) =>
        kind == "nolight-opacity" ? (fadeUv >= 0 && v.UVs.Count > fadeUv ? Math.Clamp(v.UVs[fadeUv].X, 0f, 1f) : 1f)
        : Math.Clamp(MapOverlays.Alpha(v), 0f, 1f);

    /// <summary>Where a mesh's UByte4Norm UV member starts in its vertices' UV lists (SoulsFormats lists UVs in layout order), or -1.</summary>
    public static int FadeUvIndex(FLVER2 flver, FLVER2.Mesh mesh)
    {
        int index = 0;
        foreach (var member in mesh.VertexBuffers.Where(b => b.LayoutIndex >= 0 && b.LayoutIndex < flver.BufferLayouts.Count)
                     .SelectMany(b => flver.BufferLayouts[b.LayoutIndex]).Where(m => m.Semantic == FLVER.LayoutSemantic.UV))
        {
            if (member.Type == FLVER.LayoutType.UByte4Norm)
                return index;
            index += MapModelPort.UvCount(member.Type);
        }
        return -1;
    }

    /// <summary>
    /// Bakes every see-through sky mesh of a DS3 FLVER (still with DS3's materials, vertex colours and UVs). Each
    /// baked mesh gets its own copy of its material, naming its derived texture. Returns the al_NoLight meshes too
    /// wide to bake, which are left to <see cref="MapUnlitBlends"/>.
    /// </summary>
    /// <param name="vertexFade">The kinds drawn by <see cref="MapModelPort.LegacyBlendMatbin"/>, which multiplies in the
    /// vertex colour alpha as DS3 does: those meshes aren't baked. They keep DS3's texture and fade, their UVs take the
    /// material's tiling (set to 1 x 1), and they're added to <paramref name="keepFade"/>. Null bakes every kind.</param>
    /// <param name="cardsDrift">Whether that material draws the soft cloud cards too, which then drift
    /// (<see cref="MapCloudDrift"/>) with their fade in the vertex colour, added to <paramref name="keepFade"/> as well.</param>
    /// <param name="find">DS3's textures by name, to weigh a card's three speeds.</param>
    public static HashSet<FLVER2.Mesh> Apply(FLVER2 flver, Stats stats, Func<string, bool>? vertexFade = null,
        HashSet<FLVER2.Mesh>? keepFade = null, bool cardsDrift = false, Func<string, MapMasks.Mask?>? find = null)
    {
        var tooWide = new HashSet<FLVER2.Mesh>();
        var tiled = new HashSet<FLVER2.Material>();
        foreach (var mesh in flver.Meshes.ToList())
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || mesh.Vertices.Count == 0)
                continue;
            var material = flver.Materials[mesh.MaterialIndex];
            var kind = MapModelPort.Ds3Kind(material);
            if (!Bakes(kind))
                continue;
            stats.Meshes++;
            stats.Kinds[kind] = stats.Kinds.GetValueOrDefault(kind) + 1;
            var albedoTexture = MapModelPort.Ds3Texture(material, "albedo");
            int fadeUv = FadeUvIndex(flver, mesh);
            var fades = mesh.Vertices.Select(v => Fade(v, kind, fadeUv)).ToArray();
            if (albedoTexture is null || fades.All(f => f < 1f / 255))
            {
                flver.Meshes.Remove(mesh);
                stats.Empty++;
                continue;
            }
            if (vertexFade?.Invoke(kind) == true && kind != "nolight-opacity")
            {
                stats.VertexFaded++;
                stats.Textures.Add(Path.GetFileNameWithoutExtension(ItemText.Leaf(albedoTexture.Path)));
                keepFade?.Add(mesh);
                // DS3's tiling into the UVs: the legacy sampler's scale isn't known to apply (vanilla leaves it at 1).
                var tiling = albedoTexture.TilingScale.X > 0 && albedoTexture.TilingScale.Y > 0 ? albedoTexture.TilingScale : Vector2.One;
                if (tiling != Vector2.One)
                    foreach (var v in mesh.Vertices)
                        if (v.UVs.Count > 0)
                            v.UVs[0] = new Vector3(v.UVs[0].X * tiling.X, v.UVs[0].Y * tiling.Y, v.UVs[0].Z);
                tiled.Add(material);
                continue;
            }

            // DS3's float UVs are in short units on some meshes (the Opacity cards' 1..2047), as Conform reads them.
            Vector2[] Uvs(int k)
            {
                var list = mesh.Vertices.Select(v => v.UVs.Count > k ? new Vector2(v.UVs[k].X, v.UVs[k].Y) : Vector2.Zero).ToArray();
                if (list.Max(u => MathF.Max(MathF.Abs(u.X), MathF.Abs(u.Y))) > MapModelPort.ShortUvLimit)
                    for (int i = 0; i < list.Length; i++)
                        list[i] /= 2048f;
                return list;
            }
            var uvs = Uvs(0);
            if (cardsDrift && kind == "nolight-opacity" && Drift(flver, mesh, material, fadeUv >= 3 ? [uvs, Uvs(1), Uvs(2)] : [uvs, uvs, uvs], fades, find) is { } drifting)
            {
                keepFade?.Add(mesh);
                stats.Drifting.Add(drifting);
                continue;
            }
            var min = new Vector2(uvs.Min(u => u.X), uvs.Min(u => u.Y));
            var max = new Vector2(uvs.Max(u => u.X), uvs.Max(u => u.Y));
            var span = Vector2.Max(max - min, new Vector2(1e-3f));
            if (span.X > MaxSpan || span.Y > MaxSpan)
            {
                stats.TooWide++;
                if (kind == "nolight-blend")
                    tooWide.Add(mesh);
                else
                    flver.Meshes.Remove(mesh);
                continue;
            }

            var fade = Rasterise(mesh, uvs, fades, min, span);
            var mask1 = kind == "nolight-opacity" ? OpacityMask(material, 1) : null;
            var mask2 = kind == "nolight-opacity" ? OpacityMask(material, 2) : null;
            var recipe = new Recipe(kind, Name(albedoTexture), Scale(albedoTexture), mask1 is null ? null : Name(mask1), Scale(mask1),
                mask2 is null ? null : Name(mask2), Scale(mask2), min, span, fade);
            // The masks' own texture coordinates: the vertex's second and third, when the fade comes after them.
            if (kind == "nolight-opacity" && fadeUv >= 3)
                recipe = recipe with { Mask1Uv = Shift(mesh, uvs, Uvs(1), min, span), Mask2Uv = Shift(mesh, uvs, Uvs(2), min, span) };
            var name = NameFor(recipe);
            Recipes.TryAdd(name, recipe);
            stats.Baked++;
            if (kind == "nolight-opacity")
                stats.Cards++;
            stats.Textures.Add(recipe.Albedo);

            // The mesh's UVs over its own texture, once.
            for (int i = 0; i < mesh.Vertices.Count; i++)
            {
                var v = mesh.Vertices[i];
                var uv = (uvs[i] - min) / span;
                if (v.UVs.Count == 0)
                    v.UVs.Add(Vector3.Zero);
                v.UVs[0] = new Vector3(uv.X, uv.Y, 0);
            }
            mesh.MaterialIndex = OwnMaterial(flver, material, albedoTexture, name, name[^8..], () => material.GXIndex);
        }
        foreach (var material in tiled)
            if (MapModelPort.Ds3Texture(material, "albedo") is { } t)
                t.TilingScale = Vector2.One;
        return tooWide;
    }

    private static string Name(FLVER2.Texture? t) => t is null ? "" : Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path));

    private static Vector2 Scale(FLVER2.Texture? t) => t is null || t.TilingScale.X <= 0 || t.TilingScale.Y <= 0 ? Vector2.One : t.TilingScale;

    private static FLVER2.Texture? OpacityMask(FLVER2.Material material, int number) =>
        material.Textures.FirstOrDefault(t => t.ParamName.Contains("OpacityTexture" + number, StringComparison.OrdinalIgnoreCase) && t.Path.Length > 0);

    /// <summary>The DS3 material with a texture made here in the albedo slot, tiling 1 x 1, and no other textures: its index.</summary>
    private static int OwnMaterial(FLVER2 flver, FLVER2.Material material, FLVER2.Texture albedo, string texture, string mark, Func<int> gxIndex)
    {
        var name = material.Name + Suffix + mark;
        int index = flver.Materials.FindIndex(m => m.Name == name);
        if (index >= 0)
            return index;
        flver.Materials.Add(new FLVER2.Material
        {
            Name = name, MTD = material.MTD, GXIndex = gxIndex(), Index = material.Index,
            Textures = [new FLVER2.Texture(albedo.ParamName, texture + ".tif", Vector2.One, albedo.TilingTypeU, albedo.TilingTypeV, albedo.Unk14, albedo.Unk18, albedo.Unk1C)],
        });
        return flver.Materials.Count - 1;
    }

    /// <summary>
    /// Lets a soft cloud card drift (<see cref="MapCloudDrift"/>): its texture repeats, its fade goes into the vertex colour's
    /// alpha and its drift into the GX list of a material of its own. Returns what the log says of it, or null when the card
    /// stays baked.
    /// </summary>
    /// <param name="uvs">The albedo's, the first and the second mask's texture coordinates.</param>
    private static string? Drift(FLVER2 flver, FLVER2.Mesh mesh, FLVER2.Material material, Vector2[][] uvs, float[] fades, Func<string, MapMasks.Mask?>? find)
    {
        if (MapModelPort.Ds3Texture(material, "albedo") is not { } albedo || OpacityMask(material, 1) is not { } first || OpacityMask(material, 2) is not { } second)
            return null;
        // The masks' coordinates carry the card, as they cut the cloud out. The albedo is all but plain; where it lies on the
        // card differently, it follows the masks.
        var at = uvs[1];
        if (Even(at, uvs[2]) is not { } apart)
            return null;
        var speeds = MapTextureDrift.CardSpeeds(MapUnlitLight.ParamsOf(flver.GXLists, material));
        MapCloudDrift.Layer[] layers = [new(Name(albedo), Scale(albedo), Even(at, uvs[0]) ?? Vector2.Zero, speeds[0]),
            new(Name(first), Scale(first), Vector2.Zero, speeds[1]), new(Name(second), Scale(second), apart, speeds[2])];
        if (MapCloudDrift.For(layers, find) is not { } plan)
            return null;
        // Near zero: a texture coordinate is a short of 1/2048 in the file.
        var start = new Vector2(MathF.Floor(at.Min(u => u.X) / plan.Size.X), MathF.Floor(at.Min(u => u.Y) / plan.Size.Y));
        var placed = at.Select(u => u / plan.Size - start).ToArray();
        if (placed.Max(u => MathF.Max(u.X, u.Y)) > MaxSpan)
            return null;

        var recipe = new Recipe("nolight-opacity", layers[0].Name, plan.Scales[0], layers[1].Name, plan.Scales[1], layers[2].Name, plan.Scales[2], Vector2.Zero, plan.Size, [])
            { AlbedoOffset = layers[0].Offset, Mask2Uv = new UvShift(apart) };
        var name = NameFor(recipe);
        Recipes.TryAdd(name, recipe);
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            var v = mesh.Vertices[i];
            if (v.UVs.Count == 0)
                v.UVs.Add(Vector3.Zero);
            v.UVs[0] = new Vector3(placed[i].X, placed[i].Y, 0);
            v.Colors.Clear();
            v.Colors.Add(new FLVER.VertexColor(fades[i], 1f, 1f, 1f));
        }
        // Cards of one texture can move at speeds of their own.
        var mark = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name[^8..]}_{plan.Drift.X:R}_{plan.Drift.Y:R}");
        mesh.MaterialIndex = OwnMaterial(flver, material, albedo, name, mark, () =>
        {
            flver.GXLists.Add(MapTextureDrift.With(flver.GXLists[material.GXIndex], plan.Drift));
            return flver.GXLists.Count - 1;
        });
        return $"{layers[0].Name} {MapCloudDrift.Describe(plan)}";
    }

    /// <summary>How far some texture coordinates are from others, when that is the same everywhere (<see cref="Shift"/>).</summary>
    private static Vector2? Even(Vector2[] from, Vector2[] to)
    {
        var off = to.Select((u, i) => u - from[i]).ToArray();
        var (least, most) = (off.Aggregate(Vector2.Min), off.Aggregate(Vector2.Max));
        // A unit or two of 2048 is DS3's own rounding.
        if (most.X - least.X >= 0.002f || most.Y - least.Y >= 0.002f)
            return null;
        var same = (least + most) / 2;
        return same.LengthSquared() < 1e-6f ? Vector2.Zero : same;
    }

    /// <summary>Whether a texture made here repeats, so that its layer may drift.</summary>
    public static bool Repeats(string? texture) => texture is not null && Recipes.TryGetValue(texture, out var r) && r.Repeats;

    /// <summary>A recipe's texture name: its albedo + <see cref="Suffix"/> + 8 hex digits of everything it is made from.</summary>
    public static string NameFor(Recipe r)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
        {
            w.Write(r.Kind); w.Write(r.Albedo); w.Write(r.Mask1 ?? ""); w.Write(r.Mask2 ?? "");
            foreach (var f in new[] { r.AlbedoScale.X, r.AlbedoScale.Y, r.Mask1Scale.X, r.Mask1Scale.Y, r.Mask2Scale.X, r.Mask2Scale.Y,
                         r.UvMin.X, r.UvMin.Y, r.UvSpan.X, r.UvSpan.Y })
                w.Write(f);
            w.Write(r.Fade);
            if (r.AlbedoOffset != Vector2.Zero)
            {
                w.Write(r.AlbedoOffset.X);
                w.Write(r.AlbedoOffset.Y);
            }
            foreach (var shift in new[] { r.Mask1Uv, r.Mask2Uv })
                if (shift.Raster is not null || shift.Same != Vector2.Zero)
                {
                    w.Write(shift.Same.X);
                    w.Write(shift.Same.Y);
                    foreach (var f in shift.Raster ?? [])
                        w.Write(f);
                }
        }
        var hash = System.Security.Cryptography.SHA256.HashData(ms.ToArray());
        return r.Albedo + Suffix + Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
    }

    /// <summary>
    /// The mesh's fade over its UV range, <see cref="FadeSize"/> square: each triangle filled by its corners' fades
    /// (the highest where triangles overlap), then the gaps between triangles filled from their neighbours, so the
    /// texture's filtering at a triangle's edge doesn't pull in zero.
    /// </summary>
    public static byte[] Rasterise(FLVER2.Mesh mesh, Vector2[] uvs, float[] fades, Vector2 min, Vector2 span) =>
        RasteriseValues(mesh, uvs, fades.Select(f => Math.Clamp(f, 0f, 1f)).ToArray(), min, span)
            .Select(f => (byte)Math.Clamp(MathF.Round(f * 255f), 0, 255)).ToArray();

    /// <summary>How far <paramref name="own"/> texture coordinates are from <paramref name="uvs"/> over a mesh.</summary>
    public static UvShift Shift(FLVER2.Mesh mesh, Vector2[] uvs, Vector2[] own, Vector2 min, Vector2 span)
    {
        var x = own.Select((u, i) => u.X - uvs[i].X).ToArray();
        var y = own.Select((u, i) => u.Y - uvs[i].Y).ToArray();
        // A unit or two of 2048 is DS3's own rounding.
        if (x.Max() - x.Min() < 0.002f && y.Max() - y.Min() < 0.002f)
        {
            var same = new Vector2((x.Max() + x.Min()) / 2, (y.Max() + y.Min()) / 2);
            return new UvShift(same.LengthSquared() < 1e-6f ? Vector2.Zero : same);
        }
        var rx = RasteriseValues(mesh, uvs, x, min, span);
        var ry = RasteriseValues(mesh, uvs, y, min, span);
        var both = new float[rx.Length * 2];
        for (int i = 0; i < rx.Length; i++)
            (both[2 * i], both[2 * i + 1]) = (rx[i], ry[i]);
        return new UvShift(Vector2.Zero, both);
    }

    /// <summary>A value of a mesh's vertices over its UV range, as <see cref="Rasterise"/> describes.</summary>
    private static float[] RasteriseValues(FLVER2.Mesh mesh, Vector2[] uvs, float[] fades, Vector2 min, Vector2 span)
    {
        const int N = FadeSize;
        var value = new float[N * N];
        var covered = new bool[N * N];
        bool restarts = mesh.Vertices.Count < 0xFFFF;
        foreach (var set in mesh.FaceSets.Where(s => s.Flags == FLVER2.FaceSet.FSFlags.None).DefaultIfEmpty(mesh.FaceSets.FirstOrDefault()))
        {
            if (set is null)
                continue;
            var tris = set.Triangulate(restarts);
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                if (a < 0 || b < 0 || c < 0 || a >= uvs.Length || b >= uvs.Length || c >= uvs.Length)
                    continue;
                Vector2 P(int i) => (uvs[i] - min) / span * N - new Vector2(0.5f);
                Fill(P(a), P(b), P(c), fades[a], fades[b], fades[c], value, covered, N);
            }
        }
        // Grow the covered area outwards a few texels (nearest neighbour), so edges keep their fade under filtering.
        for (int pass = 0; pass < 4; pass++)
        {
            var next = (bool[])covered.Clone();
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    if (covered[y * N + x])
                        continue;
                    float best = float.NegativeInfinity;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= N || yy >= N || !covered[yy * N + xx])
                                continue;
                            best = MathF.Max(best, value[yy * N + xx]);
                        }
                    if (best > float.NegativeInfinity)
                    {
                        value[y * N + x] = best;
                        next[y * N + x] = true;
                    }
                }
            covered = next;
        }
        return value;
    }

    private static void Fill(Vector2 p0, Vector2 p1, Vector2 p2, float f0, float f1, float f2, float[] value, bool[] covered, int n)
    {
        float area = (p1.X - p0.X) * (p2.Y - p0.Y) - (p2.X - p0.X) * (p1.Y - p0.Y);
        int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(p0.X, MathF.Min(p1.X, p2.X))));
        int x1 = Math.Min(n - 1, (int)MathF.Ceiling(MathF.Max(p0.X, MathF.Max(p1.X, p2.X))));
        int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(p0.Y, MathF.Min(p1.Y, p2.Y))));
        int y1 = Math.Min(n - 1, (int)MathF.Ceiling(MathF.Max(p0.Y, MathF.Max(p1.Y, p2.Y))));
        if (MathF.Abs(area) < 1e-6f)
        {
            // A sliver: its corners still mark their texels.
            foreach (var (p, f) in new[] { (p0, f0), (p1, f1), (p2, f2) })
            {
                int x = Math.Clamp((int)MathF.Round(p.X), 0, n - 1), y = Math.Clamp((int)MathF.Round(p.Y), 0, n - 1);
                value[y * n + x] = covered[y * n + x] ? MathF.Max(value[y * n + x], f) : f;
                covered[y * n + x] = true;
            }
            return;
        }
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x, y);
                float w0 = ((p1.X - p.X) * (p2.Y - p.Y) - (p2.X - p.X) * (p1.Y - p.Y)) / area;
                float w1 = ((p2.X - p.X) * (p0.Y - p.Y) - (p0.X - p.X) * (p2.Y - p.Y)) / area;
                float w2 = 1 - w0 - w1;
                const float Eps = -0.02f;
                if (w0 < Eps || w1 < Eps || w2 < Eps)
                    continue;
                float f = Math.Clamp(w0 * f0 + w1 * f1 + w2 * f2, MathF.Min(f0, MathF.Min(f1, f2)), MathF.Max(f0, MathF.Max(f1, f2)));
                int i = y * n + x;
                value[i] = covered[i] ? MathF.Max(value[i], f) : f;
                covered[i] = true;
            }
    }

    /// <summary>
    /// The largest baked texture: 2048 x 1024 (2 MB as BC7 plus mips). The layers are soft clouds and haze seen
    /// kilometres away, and a map can have 20 of them (Archdragon Peak's cloud cards). DS3's own 4096 panoramas
    /// (m45 kumo_30 at 4 x 1 tiling) would otherwise bake at 16 MB each.
    /// </summary>
    public const int MaxWidth = 2048, MaxHeight = 1024, MaxPixels = 2 << 20;

    /// <summary>The longest side of a texture that repeats (<see cref="MapCloudDrift"/>). The cards of a map share theirs, as
    /// it holds no card's fade, so it may be twice as high.</summary>
    public const int RepeatSide = 2048;

    /// <summary>
    /// Makes a recipe's texture from its DS3 textures. Returns null when the albedo can't be read, and the caller
    /// then writes its usual stand-in.
    /// </summary>
    public static TPF.Texture? Build(string name, Recipe r, Func<string, TPF.Texture?> find)
    {
        var albedoTex = find(r.Albedo);
        if (albedoTex is null)
            return null;
        var (albedo, aw, ah) = Decode(albedoTex.Bytes);
        if (albedo is null)
            return null;
        (ColorRgba32[] P, int W, int H, bool Srgb)? Mask(string? m)
        {
            if (m is null || find(m) is not { } t)
                return null;
            var (p, w, h) = Decode(t.Bytes);
            return p is null ? null : (p, w, h, IsSrgb(t.Bytes));
        }
        // What the shader reads of a mask: the first channel, made linear when a colour texture serves as one.
        static float Seen((ColorRgba32[] P, int W, int H, bool Srgb) m, Vector2 uv)
        {
            float x = Sample(m.P, m.W, m.H, uv).X;
            return !m.Srgb ? x : x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f);
        }
        var m1 = Mask(r.Mask1);
        var m2 = Mask(r.Mask2);

        // As many texels per tile as DS3's albedo has, over the mesh's UV range, within the size limits.
        var want = new Vector2(aw, ah) * r.UvSpan * r.AlbedoScale;
        int w, h, samples = 1;
        if (r.Repeats)
        {
            // The masks' texels count too. A repeat can hold more of them than fit (6 tiles of 2048), so each of its own takes
            // several samples; it is a power of two on each side, as DS3's textures that repeat are.
            foreach (var (m, scale) in new[] { (m1, r.Mask1Scale), (m2, r.Mask2Scale) })
                if (m is { } own)
                    want = Vector2.Max(want, new Vector2(own.W, own.H) * r.UvSpan * scale);
            static int Side(float x) => (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(x, 4, RepeatSide));
            (w, h) = (Side(want.X), Side(want.Y));
            samples = Math.Clamp((int)MathF.Ceiling(MathF.Max(want.X / w, want.Y / h)), 1, 4);
        }
        else
        {
            float shrink = MathF.Min(1f, MathF.Min(MaxWidth / MathF.Max(want.X, 1), MaxHeight / MathF.Max(want.Y, 1)));
            shrink = MathF.Min(shrink, MathF.Sqrt(MaxPixels / MathF.Max(want.X * want.Y * shrink * shrink, 1)) * shrink);
            w = Math.Max(4, (int)MathF.Round(want.X * shrink / 4) * 4);
            h = Math.Max(4, (int)MathF.Round(want.Y * shrink / 4) * 4);
        }

        var rgba = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                var c = Vector4.Zero;
                float a = 0;
                for (int k = 0; k < samples * samples; k++)
                {
                    var at = new Vector2((x + (k % samples + 0.5f) / samples) / w, (y + (k / samples + 0.5f) / samples) / h);
                    var uv = r.UvMin + at * r.UvSpan;
                    var colour = Sample(albedo, aw, ah, (uv + r.AlbedoOffset) * r.AlbedoScale);
                    float seen = colour.W * (r.Repeats ? 1 : SampleFade(r.Fade, at));
                    if (m1 is { } mm1)
                        seen *= Seen(mm1, (uv + r.Mask1Uv.At(at)) * r.Mask1Scale);
                    if (m2 is { } mm2)
                        seen *= Seen(mm2, (uv + r.Mask2Uv.At(at)) * r.Mask2Scale);
                    (c, a) = (c + colour, a + seen);
                }
                (c, a) = (c / (samples * samples), a / (samples * samples));
                int i = (y * w + x) * 4;
                rgba[i] = (byte)Math.Clamp(MathF.Round(c.X * 255), 0, 255);
                rgba[i + 1] = (byte)Math.Clamp(MathF.Round(c.Y * 255), 0, 255);
                rgba[i + 2] = (byte)Math.Clamp(MathF.Round(c.Z * 255), 0, 255);
                rgba[i + 3] = (byte)Math.Clamp(MathF.Round(a * 255), 0, 255);
            }
        });
        // BC7 keeps a smooth alpha; sRGB when DS3's albedo was (BC1_UNORM_SRGB 72 and the like).
        int dxgi = IsSrgb(albedoTex.Bytes) ? 99 : 98;
        var dds = WeaponTextures.Encode(rgba, w, h, CompressionFormat.Bc7, dxgi);
        return new TPF.Texture(name, TpfAlphaFormat, 0, dds, TPF.TPFPlatform.PC);
    }

    /// <summary>
    /// The TPF format byte of a baked texture: 102, Elden Ring's own byte for BC7 colour textures with alpha
    /// (c3000_em_a, DXGI 99; read from Elden Ring's chr, effect and menu texture binders 2026-11-25). The game takes
    /// the byte, not the DDS header, as what the texture holds: up to 1.0.632 the bakes were BC3 under byte 0
    /// (Elden Ring's BC1 without alpha, c3000_am_a) and drew solid wherever they weren't fully clear, under every
    /// unlit shader tried (M[A]_NoLight, S[A]_Soft_NoLight, S[A]_NoLight, M[DistantClouds]_001): the High Wall
    /// ring's hard edge and the white sheet of cloud cards. Elden Ring's sample has no BC3 at all (no DXGI 77/78),
    /// and BC1 with one-bit alpha is byte 1 (c3000_Thorn_a), so the byte means "alpha used", hence BC7 at 102.
    /// </summary>
    public const byte TpfAlphaFormat = 102;

    /// <summary>Whether a DDS is a DX10 sRGB block format.</summary>
    public static bool IsSrgb(byte[] dds)
    {
        if (dds.Length < 148 || System.Text.Encoding.ASCII.GetString(dds, 84, 4) != "DX10")
            return false;
        return BitConverter.ToInt32(dds, 128) is 29 or 72 or 75 or 78 or 91 or 93 or 99;
    }

    /// <summary>Decodes a DDS (an sRGB DX10 format is read as its UNORM twin; only the numbers matter here).</summary>
    public static (ColorRgba32[]? Pixels, int Width, int Height) Decode(byte[] dds)
    {
        try
        {
            var bytes = (byte[])dds.Clone();
            if (bytes.Length >= 148 && System.Text.Encoding.ASCII.GetString(bytes, 84, 4) == "DX10")
            {
                int dxgi = BitConverter.ToInt32(bytes, 128);
                int unorm = dxgi switch { 72 => 71, 75 => 74, 78 => 77, 99 => 98, 29 => 28, 91 => 87, 93 => 88, _ => dxgi };
                BitConverter.GetBytes(unorm).CopyTo(bytes, 128);
            }
            var (p, w, h) = WeaponTextures.Decode(bytes);
            return (p, w, h);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return (null, 0, 0);
        }
    }

    /// <summary>Bilinear, wrapping (DS3's sky textures tile), as 0..1 floats.</summary>
    public static Vector4 Sample(ColorRgba32[] p, int w, int h, Vector2 uv)
    {
        float fx = (uv.X - MathF.Floor(uv.X)) * w - 0.5f, fy = (uv.Y - MathF.Floor(uv.Y)) * h - 0.5f;
        int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
        float tx = fx - x0, ty = fy - y0;
        Vector4 At(int x, int y)
        {
            x = ((x % w) + w) % w;
            y = ((y % h) + h) % h;
            var c = p[y * w + x];
            return new Vector4(c.r, c.g, c.b, c.a) / 255f;
        }
        return Vector4.Lerp(Vector4.Lerp(At(x0, y0), At(x0 + 1, y0), tx), Vector4.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx), ty);
    }

    /// <summary>Bilinear, clamped, over the fade raster (0..1 across the mesh's UV range).</summary>
    public static float SampleFade(byte[] fade, Vector2 t) => SampleGrid((x, y) => fade[y * FadeSize + x] / 255f, t);

    /// <summary><see cref="SampleFade"/> of one of several values a raster holds per point.</summary>
    private static float SampleRaster(float[] raster, int values, int k, Vector2 t) => SampleGrid((x, y) => raster[(y * FadeSize + x) * values + k], t);

    private static float SampleGrid(Func<int, int, float> grid, Vector2 t)
    {
        const int N = FadeSize;
        float fx = Math.Clamp(t.X, 0, 1) * N - 0.5f, fy = Math.Clamp(t.Y, 0, 1) * N - 0.5f;
        int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
        float tx = fx - x0, ty = fy - y0;
        float At(int x, int y) => grid(Math.Clamp(x, 0, N - 1), Math.Clamp(y, 0, N - 1));
        return float.Lerp(float.Lerp(At(x0, y0), At(x0 + 1, y0), tx), float.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx), ty);
    }
}
