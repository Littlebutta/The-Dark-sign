using System.Numerics;
using BCnEncoder.Shared;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's chain mail (P_BD[Tillable][ARSN]BlendOpacity_e.mtd and its like: the Hollow Soldiers' shirts and hoods, the
/// Millwood Knights' arms, the Ringed Knights' skirts, many armours) on Elden Ring's own chain mail material.
/// <para>What DS3 draws (SAT_MultiBlend2_BlendOpacity_Equip_Cm.spx, read from its compiled shaders 2026-12-24): links
/// tiled up to 480 times over the UVs, as clean steel and as rust, mixed by a share per texel; the folds of the piece from a
/// normal map of its own; and a cut from an opacity map of its own. The rust's share is
/// <c>sat((v - e (1 - v)) * (a * float_1 + 1))</c>, with v the third UV pair's X, a the vertex alpha, and
/// e = (edge map + 0.01) * float_0.</para>
/// <para>Elden Ring's C[DetailBlend].spx is made for this (its c3100's mail): <c>tiled colour * 4.55 * the piece's own
/// colour</c>, the piece's own metal, the piece's normals plus float_10 times the tiled ones, the gloss 2 * own * tiled,
/// cut by the product of both alphas. So the share is worked out over the piece's UVs and becomes its own maps.</para>
/// <para>Up to 1.0.111x the port drew the steel links alone on the plain material: no rust, no folds, no gaps.</para>
/// </summary>
public static class ChrMail
{
    /// <summary>What a mail material draws besides its own maps: the links' colour and normals, and how often each map repeats.</summary>
    public sealed record Look(string Links, string LinkNormals, Vector2 LinkScale, Vector2 CutScale, Vector2 FoldScale);

    /// <summary>The vanilla material it is copied from: C[DetailBlend].spx with the maps above and no others.</summary>
    public const string Matbin = "C[c3100]_LG_Chainmail_02";

    private const string Ds3 = "SAT_MultiBlend2_BlendOpacity_Equip_Cm_snp_Texture2D_", Prefix = "C_DetailBlend__snp_";
    // DS3's slots. Once baked, the first layer's hold the piece's own maps, the second's the links', the edge map's the metal.
    private const string Colour0 = Ds3 + "1_GSBlendMap_AlbedoMap_0", Colour1 = Ds3 + "2_GSBlendMap_AlbedoMap_1",
        Reflectance0 = Ds3 + "5_GSBlendMap_ReflectanceMap_0", Reflectance1 = Ds3 + "6_GSBlendMap_ReflectanceMap_1",
        Normal0 = Ds3 + "13_GSBlendMap_NormalMap_0", Normal1 = Ds3 + "14_GSBlendMap_NormalMap_1", Folds = Ds3 + "7_GSBlendMap_NormalMap_2",
        Cut = Ds3 + "3_GSBlendMap_OpacityTexture", Edge = Ds3 + "0_GSBlendMap_BlendEdgeTexture";
    private const string Albedo = Prefix + "Texture2D_7_AlbedoMap", OwnNormal = Prefix + "Texture2D_0_NormalMap", Links = Prefix + "Texture2D_1_AlbedoMap",
        Metallic = Prefix + "Texture2D_3_MetallicMap", LinkNormal = Prefix + "Texture2D_6_NormalMap";

    // The IDs of the shader's own numbers in a model's GXMD item: float_0 to float_2, and the shader's defaults.
    private const int EdgeId = 27, SharpId = 28, EdgeScaleId = 53;
    private const float DefaultSharp = 3.15f;

    // Elden Ring's shader multiplies the tiled colour by this, so a tile of this mean leaves the piece's own colour as it is.
    private const float LinkBrightness = 4.55f;
    // The links' slopes are stored at a half and drawn at twice (float_10): DS3's lie on their own height, Elden Ring's on the folds'.
    private const float LinkSlope = 2f;
    private const int ShareSize = 1024;
    private const float Half = 128 / 255f;

    /// <summary>The rust's share of a texel (see the summary).</summary>
    public static float Share(float v, float alpha, float edge, float strength = 1, float sharp = DefaultSharp) =>
        Math.Clamp((v - (edge + 0.01f) * strength * (1 - v)) * (alpha * sharp + 1), 0, 1);

    /// <summary>
    /// Works out the maps of every chain mail material of <paramref name="flver"/>, added to <paramref name="made"/> under
    /// DS3-like names, and points the material at them (<see cref="Of"/> then knows it). One this can't be done for keeps
    /// DS3's and goes on the plain material. Returns a line per material for the report.
    /// </summary>
    /// <param name="texture">A DS3 texture by its DS3 name, or null.</param>
    public static List<string> Bake(FLVER2 flver, Func<string, TPF.Texture?> texture, List<TPF.Texture> made)
    {
        var report = new List<string>();
        for (int i = 0; i < flver.Materials.Count; i++)
        {
            var m = flver.Materials[i];
            FLVER2.Texture? Slot(string name) => m.Textures.FirstOrDefault(t => t.ParamName == name && t.Path.Length > 0);
            if (Slot(Colour0) is not { } linkSlot)
                continue;
            string label = ChrSharedTextures.NameOf(linkSlot.Path);
            Map? Held(string name) => Slot(name) is { } t && texture(ChrSharedTextures.NameOf(t.Path)) is { } held ? Map.Of(held.Bytes) : null;
            var meshes = flver.Meshes.Where(mesh => mesh.MaterialIndex == i).ToList();
            if (Held(Colour0) is not { } links || Held(Reflectance0) is not { } shine || Held(Normal0) is not { } bumps)
            {
                report.Add($"{label} left plain: its links are in no DS3 file");
                continue;
            }
            var numbers = ChrFlow.Values(flver.GXLists, m.GXIndex);
            // The two layers' means: over a tile this small only they matter for how the piece looks as a whole.
            var steel = new Layer(links.Mean, shine.Mean, bumps.MeanGloss);
            var rust = Held(Colour1) is { } colour1 && Held(Reflectance1) is { } reflectance1 ? new Layer(colour1.Mean, reflectance1.Mean, Held(Normal1)?.MeanGloss ?? steel.Gloss) : steel;
            var (cut, folds) = (Held(Cut), Held(Folds));
            var (cutScale, foldScale) = (cut is null ? Vector2.One : Scale(Slot(Cut)!), folds is null ? Vector2.One : Scale(Slot(Folds)!));

            var shares = Shares(meshes, Held(Edge), Slot(Edge) is { } edgeSlot ? Scale(edgeSlot) * numbers.GetValueOrDefault(EdgeScaleId, 1) : Vector2.One,
                numbers.GetValueOrDefault(EdgeId, 1), numbers.GetValueOrDefault(SharpId, DefaultSharp), out float mean);
            var answers = Enumerable.Range(0, 256).Select(s => Answer(steel, rust, s / 255f)).ToArray();
            var even = Answer(steel, rust, mean);
            Final At(Vector2 scale, int x, int y, int width, int height) =>
                shares is null || scale != Vector2.One ? even : answers[Ds3Surface.ToByte(shares[y * ShareSize / height * ShareSize + x * ShareSize / width])];

            var stem = Stem(ChrSharedTextures.NameOf((folds is null ? linkSlot : Slot(Folds)!).Path)) + "_mail";
            for (int number = 2; made.Any(t => t.Name.Equals(stem + "_a", StringComparison.OrdinalIgnoreCase)); number++)
                stem = $"{Stem(stem[..stem.LastIndexOf("_mail", StringComparison.Ordinal)])}_mail{number}";
            void Add(string name, byte tpfFormat, int width, int height, CompressionFormat format, int dxgi, Func<int, int, Vector4> texel) =>
                made.Add(new TPF.Texture(name, tpfFormat, 0, WeaponTextures.Encode(Draw(width, height, texel), width, height, format, dxgi), TPF.TPFPlatform.PC));

            bool own = shares is not null;
            var (w, h) = (Math.Max(cut?.Width ?? 4, own && cutScale == Vector2.One ? ShareSize : 4), Math.Max(cut?.Height ?? 4, own && cutScale == Vector2.One ? ShareSize : 4));
            var (tpfFormat, format, dxgi) = cut is null ? ((byte)0, CompressionFormat.Bc1, 71) : ((byte)5, CompressionFormat.Bc3, 77);
            Add(stem + "_a", tpfFormat, w, h, format, dxgi, (x, y) => new(Srgb(At(cutScale, x, y, w, h).Colour), cut?.At(x, y, w, h).X ?? 1));
            Add(stem + "_m", 103, own ? ShareSize : 4, own ? ShareSize : 4, CompressionFormat.Bc4, 80,
                (x, y) => new(new Vector3(own ? At(Vector2.One, x, y, ShareSize, ShareSize).Metal : even.Metal), 1));
            // The folds' normals with an even gloss of a half: the shader doubles it and multiplies the links' in, which hold
            // the piece's. Named "_b", not "_n": ChrModel.ConvertSurfaces turns the gloss of every "_n" into Elden Ring's.
            // DS3's own strength for the folds (float_3) is 1 on every piece.
            if (folds is not null && Slot(Folds) is { } foldSlot && texture(ChrSharedTextures.NameOf(foldSlot.Path)) is { } foldMap && Ds3Surface.FlatGloss(foldMap.Bytes) is { } flat)
                made.Add(new TPF.Texture(stem + "_b", foldMap.Format, foldMap.Flags1, flat, foldMap.Platform));
            else
                Add(stem + "_b", 102, folds?.Width ?? 4, folds?.Height ?? 4, CompressionFormat.Bc7, 98, (x, y) =>
                    folds is null ? new Vector4(Half, Half, Half, 1) : folds.Pixels[y * folds.Width + x] with { Z = Half, W = 1 });

            // The links: their slopes with the piece's gloss, and their colour around a mean of 1 / 4.55.
            Add(stem + "_links_b", 102, bumps.Width, bumps.Height, CompressionFormat.Bc7, 98, (x, y) =>
            {
                var n = bumps.At(x, y, bumps.Width, bumps.Height) * 2 - Vector4.One;
                float height = MathF.Sqrt(MathF.Max(0.01f, 1 - n.X * n.X - n.Y * n.Y));
                return new(n.X / height / LinkSlope * 0.5f + Half, n.Y / height / LinkSlope * 0.5f + Half, even.Gloss, 1);
            });
            string tile = Stem(label) + "_links";
            if (!made.Any(t => t.Name.Equals(tile + "_a", StringComparison.OrdinalIgnoreCase)))
            {
                var whole = Answer(steel, rust, 0);
                Add(tile + "_a", 0, links.Width, links.Height, CompressionFormat.Bc1, 71, (x, y) =>
                {
                    var c = Ds3Surface.Colour(Linear(links.At(x, y, links.Width, links.Height)), Linear(shine.At(x, y, links.Width, links.Height)), whole.Metal);
                    return new(Srgb(c / Vector3.Max(whole.Colour, new Vector3(1e-4f)) / LinkBrightness), 1);
                });
            }
            var linkScale = Scale(linkSlot);
            m.Textures =
            [
                new(Colour0, stem + "_a.tif", cutScale, 0, 0, 0, 0, 0), new(Normal0, stem + "_b.tif", foldScale, 0, 0, 0, 0, 0), new(Edge, stem + "_m.tif", Vector2.One, 0, 0, 0, 0, 0),
                new(Colour1, tile + "_a.tif", linkScale, 0, 0, 0, 0, 0), new(Normal1, stem + "_links_b.tif", linkScale, 0, 0, 0, 0, 0),
            ];
            report.Add(FormattableString.Invariant($"{label} x{linkScale.X:0.#}: {mean:P0} rust{(own ? " in patches" : "")}{(folds is null ? "" : ", its folds")}{(cut is null ? "" : ", its cut")}"));
        }
        return report;
    }

    /// <summary>The look of a mail material <see cref="Bake"/> has made the maps of, or null for another.</summary>
    public static Look? Of(FLVER2.Material material, Func<string, string> rename)
    {
        FLVER2.Texture? Slot(string name, string ending) => material.Textures.FirstOrDefault(t => t.ParamName == name && t.Path.EndsWith(ending, StringComparison.Ordinal));
        return Slot(Colour0, "_a.tif") is { } own && Slot(Colour1, "_links_a.tif") is { } links && Slot(Normal0, "_b.tif") is { } folds && Slot(Normal1, "_links_b.tif") is { } bumps
            ? new Look(rename(ChrSharedTextures.NameOf(links.Path)), rename(ChrSharedTextures.NameOf(bumps.Path)), Scale(links), Scale(own), Scale(folds)) : null;
    }

    /// <summary>The metal map of a mail material by its DS3-like name.</summary>
    public static string Metal(FLVER2.Material material) => ChrSharedTextures.NameOf(material.Textures.First(t => t.ParamName == Edge).Path);

    /// <summary>The FLVER textures of a mail material, in the order Elden Ring's shader lists them.</summary>
    public static List<FLVER2.Texture> Textures() =>
        [.. new[] { "7_AlbedoMap", "0_NormalMap", "1_AlbedoMap", "11_MetallicMap", "3_MetallicMap", "6_NormalMap", "2_AlbedoMap", "5_NormalMap", "10_AlbedoMap", "4_AlbedoMap", "8_AlbedoMap", "12_NormalMap", "13_NormalMap", "9_NormalMap" }
            .Select(name => new FLVER2.Texture($"{Prefix}Texture2D_{name}", "", Vector2.One, 0, 0, 0, 0, 0))];

    /// <summary>Fills a copy of <see cref="Matbin"/> with a mail material's maps, and returns how many samplers name a texture.</summary>
    public static int Apply(MATBIN matbin, ChrMaterial material, Look look)
    {
        int named = 0;
        foreach (var sampler in matbin.Samplers)
        {
            var (texture, scale) = sampler.Type switch
            {
                Albedo => (material.Albedo, look.CutScale), OwnNormal => (material.Normal, look.FoldScale), Metallic => (material.Metallic, Vector2.One),
                Links => (look.Links, look.LinkScale), LinkNormal => (look.LinkNormals, look.LinkScale), _ => (null, Vector2.Zero),
            };
            sampler.Path = texture is null ? "" : $"{material.TextureFolder}{texture}.tif";
            sampler.Unk14 = scale;
            named += texture is null ? 0 : 1;
        }
        foreach (var p in matbin.Params)
            p.Value = p.Name switch
            {
                "g_BlendMode" => 0,
                "g_AlphaRef" => new[] { material.AlphaRef, material.AlphaSpread },
                "g_DiffuseMapColor" => new[] { 1f, 1f, 1f },
                "group_1_CommonUV-UVParam" => new[] { 1f, 1f },
                "group_2_CommonUV-UVParam" => new[] { look.LinkScale.X, look.LinkScale.Y },
                Prefix + "0_color_0" => new[] { 1f, 1f, 1f, 1f, 1f },
                // Added to the links' gloss and to the metal map; how grey the piece's own colour is taken.
                Prefix + "0_float_0" or Prefix + "0_float_2" or Prefix + "0_float_14" => 0f,
                Prefix + "0_float_10" => LinkSlope,
                _ => p.Value,
            };
        return named;
    }

    /// <summary>
    /// The rust's share of every texel of a <see cref="ShareSize"/> map over the piece's UVs, or null where one share is
    /// right for all of it: there is none, it is the same everywhere, or parts with other shares lie on the same UVs.
    /// </summary>
    private static float[]? Shares(List<FLVER2.Mesh> meshes, Map? edge, Vector2 edgeScale, float strength, float sharp, out float mean)
    {
        // The third UV pair of DS3's armour vertices, one byte each: SoulsFormats' fifth.
        static float Wear(FLVER.Vertex v) => v.UVs.Count > 4 ? v.UVs[4].X : 0;
        static float Alpha(FLVER.Vertex v) => v.Colors.Count > 0 ? v.Colors[0].A : 1;
        var flat = edge?.MeanRed ?? 0;
        var vertices = meshes.SelectMany(mesh => mesh.Vertices).ToList();
        mean = vertices.Count == 0 ? 0 : vertices.Average(v => Share(Wear(v), Alpha(v), flat, strength, sharp));
        if (vertices.All(v => Wear(v) == 0))
        {
            mean = 0;
            return null;
        }
        List<ChrLayers.Triangle> Over(Func<FLVER.Vertex, float> of) => [.. meshes.SelectMany(mesh => ChrLayers.Triangles(mesh, ChrLayers.Mix.Straight, of))];
        var worn = Over(Wear);
        // Triangles that cover the map several times over (the Millwood Knights' arms repeat it 13 times) have no texel of their own.
        if (worn.Sum(t => Math.Abs((t.B.X - t.A.X) * (t.C.Y - t.A.Y) - (t.B.Y - t.A.Y) * (t.C.X - t.A.X)) / 2) is > 3 or float.NaN)
            return null;
        var wear = ChrLayers.Shares(worn, ShareSize, ShareSize, out _);
        float off = worn.Average(t => Math.Abs((t.Alpha.X + t.Alpha.Y + t.Alpha.Z) / 3 - wear[Texel((t.A + t.B + t.C) / 3)]));
        if (off > 0.1f)
            return null;
        var alpha = ChrLayers.Shares(Over(Alpha), ShareSize, ShareSize, out _);
        var fine = edge?.Smaller(Math.Max(1, ShareSize / Math.Max(edgeScale.X, edgeScale.Y)));
        var shares = new float[ShareSize * ShareSize];
        for (int y = 0; y < ShareSize; y++)
            for (int x = 0; x < ShareSize; x++)
                shares[y * ShareSize + x] = Share(wear[y * ShareSize + x], alpha[y * ShareSize + x],
                    fine?.Sample(new Vector2((x + 0.5f) / ShareSize, (y + 0.5f) / ShareSize) * edgeScale).X ?? 0, strength, sharp);
        mean = worn.Average(t => shares[Texel((t.A + t.B + t.C) / 3)]);
        return shares;

        static int Texel(Vector2 uv) => Wrap(uv.Y) * ShareSize + Wrap(uv.X);
        static int Wrap(float at) => float.IsFinite(at) ? Math.Clamp((int)((at - MathF.Floor(at)) * ShareSize), 0, ShareSize - 1) : 0;
    }

    private readonly record struct Layer(Vector3 Colour, Vector3 Reflectance, float Gloss);
    private readonly record struct Final(Vector3 Colour, float Metal, float Gloss);

    // The layers mixed as DS3 mixes them, then as Elden Ring's metal, colour and gloss.
    private static Final Answer(Layer steel, Layer rust, float share)
    {
        var reflectance = Vector3.Lerp(steel.Reflectance, rust.Reflectance, share);
        var (metal, colour) = Ds3Surface.Solve(Vector3.Lerp(steel.Colour, rust.Colour, share), reflectance);
        return new(colour, metal, Ds3Surface.Gloss(steel.Gloss + (rust.Gloss - steel.Gloss) * share, MathF.Max(reflectance.X, MathF.Max(reflectance.Y, reflectance.Z))));
    }

    private static Vector2 Scale(FLVER2.Texture slot) => slot.TilingScale is { X: > 0, Y: > 0 } scale ? scale : Vector2.One;
    private static string Stem(string name) => name.Length > 2 && name[^2] == '_' ? name[..^2] : name;
    private static Vector3 Linear(Vector4 c) => new(Ds3Surface.ToLinear(c.X), Ds3Surface.ToLinear(c.Y), Ds3Surface.ToLinear(c.Z));
    private static Vector3 Srgb(Vector3 c) => new(Ds3Surface.ToSrgb(c.X), Ds3Surface.ToSrgb(c.Y), Ds3Surface.ToSrgb(c.Z));

    private static byte[] Draw(int width, int height, Func<int, int, Vector4> texel)
    {
        var pixels = new byte[width * height * 4];
        Parallel.For(0, height, Parallelism.Options, y =>
        {
            for (int x = 0; x < width; x++)
            {
                var c = texel(x, y);
                int i = (y * width + x) * 4;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (Ds3Surface.ToByte(c.X), Ds3Surface.ToByte(c.Y), Ds3Surface.ToByte(c.Z), Ds3Surface.ToByte(c.W));
            }
        });
        return pixels;
    }

    /// <summary>A decoded texture, its values 0 to 1.</summary>
    private sealed record Map(Vector4[] Pixels, int Width, int Height)
    {
        public static Map Of(byte[] dds)
        {
            var (pixels, width, height) = Ds3Surface.Decode(dds);
            return new([.. pixels.Select(p => new Vector4(p.r, p.g, p.b, p.a) / 255)], width, height);
        }

        /// <summary>The mean colour, in linear light.</summary>
        public Vector3 Mean => Pixels.Aggregate(Vector3.Zero, (sum, p) => sum + Linear(p)) / Pixels.Length;
        public float MeanGloss => Pixels.Average(p => p.Z);
        public float MeanRed => Pixels.Average(p => p.X);

        /// <summary>The value at the place texel (x, y) has in a map of another size.</summary>
        public Vector4 At(int x, int y, int width, int height) => width == Width && height == Height ? Pixels[y * Width + x] : Sample(new((x + 0.5f) / width, (y + 0.5f) / height));

        /// <summary>The value at a UV, between its four nearest texels. UVs wrap.</summary>
        public Vector4 Sample(Vector2 uv)
        {
            float x = uv.X * Width - 0.5f, y = uv.Y * Height - 0.5f;
            int left = (int)MathF.Floor(x), top = (int)MathF.Floor(y);
            Vector4 Texel(int tx, int ty) => Pixels[(ty % Height + Height) % Height * Width + (tx % Width + Width) % Width];
            return Vector4.Lerp(Vector4.Lerp(Texel(left, top), Texel(left + 1, top), x - left), Vector4.Lerp(Texel(left, top + 1), Texel(left + 1, top + 1), x - left), y - top);
        }

        /// <summary>Halved until it is no wider than <paramref name="width"/>, as a texture's smaller sizes are.</summary>
        public Map Smaller(float width)
        {
            var map = this;
            while (map.Width > width && map.Width > 1 && map.Height > 1)
            {
                var (from, w, h) = (map, map.Width / 2, map.Height / 2);
                map = new([.. Enumerable.Range(0, w * h).Select(i => (from.Pixels[i / w * 2 * from.Width + i % w * 2] + from.Pixels[i / w * 2 * from.Width + i % w * 2 + 1]
                    + from.Pixels[(i / w * 2 + 1) * from.Width + i % w * 2] + from.Pixels[(i / w * 2 + 1) * from.Width + i % w * 2 + 1]) / 4)], w, h);
            }
            return map;
        }
    }
}
