using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The Elden Ring materials DS3 weapons are drawn on: Elden Ring's plain shader (C[AMSN]) for all of them, its glowing one
/// (C[AMSN]_Glow[Int]) for the ones that glow, with every number of their own set so that DS3's textures draw as they are
/// (<see cref="Ds3Glow.Neutral"/>).
/// <para>Up to 1.0.111x a ported weapon was drawn on a copy of its Elden Ring template weapon's own material. Most of those
/// use C[DetailBlend] (read from its compiled shader, 2026-12-24): the colour is <c>map * color_0 * 4.55 * detail map</c>
/// with a shared leather, bone or metal pattern as the detail map, the shine is doubled and takes the pattern's, and its
/// bumps are added to the normals; color_0 carries a brightness of 2 to 4 on most weapons (127 of the 145 looked at), as
/// Elden Ring's weapon colour maps are painted dark. DS3's maps are painted to be shown bare, so every DS3 weapon came out
/// with an Elden Ring weapon's tint, brightness and pattern over it. The glowing ones took P[WP_A_0414]'s: colour
/// brightness 2, glow 0.53, bloom 0.2. And none was cut out by alpha: DS3's flags, rags and tassels were solid sheets.</para>
/// </summary>
public static class WeaponMaterials
{
    /// <summary>A weapon material of Elden Ring's: its MATBIN, and the FLVER material and GX list its weapon uses for it.</summary>
    public sealed record Template(string Matbin, FLVER2.Material Material, FLVER2.GXList GX);

    /// <summary>The templates; <see cref="Glowing"/> is null when Elden Ring has none the port can fill.</summary>
    public sealed record Set(Template Plain, Template? Glowing);

    private static readonly object Lock = new();
    private static Set? _found;

    /// <summary>The templates, found once per run.</summary>
    public static Set Find(GameArchives er)
    {
        lock (Lock)
        {
            if (_found is not null)
                return _found;
            var candidates = new List<(string Name, string Tag, bool Glows, int Score)>();
            foreach (var binder in Explore.MaterialBinders.Where(er.Contains))
                foreach (var f in BND4.Read(er.Read(binder)).Files)
                {
                    var name = Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name));
                    var tag = ModelPort.TagIn(name);
                    if (name.StartsWith("P[WP_A_", StringComparison.OrdinalIgnoreCase) && tag.Length == 9 && Rank(MATBIN.Read(f.Bytes), tag) is var (glows, score))
                        candidates.Add((name, tag, glows, score));
                }
            var plain = First(er, candidates.Where(c => !c.Glows))
                        ?? throw new InvalidDataException("Elden Ring has no plain weapon material (C[AMSN] with the weapon's own textures)");
            var glowing = First(er, candidates.Where(c => c.Glows));
            Console.WriteLine($"models: DS3 weapons are drawn on Elden Ring's {plain.Matbin}, glowing ones on {glowing?.Matbin ?? "the same, without their glow (no glowing weapon material found)"} "
                              + $"({candidates.Count(c => !c.Glows)} and {candidates.Count(c => c.Glows)} candidates), their own numbers set to neutral");
            return _found = new Set(plain, glowing);
        }
    }

    /// <summary>
    /// Whether a weapon's MATBIN can be a template and how it ranks: on the plain shader, or a plain glowing one
    /// (2026-11-08 survey: 41 glowing weapon materials, mostly C[AMSN]_Glow[Int]), with every sampler of a kind the port
    /// fills and pointing at the weapon's own textures (<paramref name="tag"/>).
    /// </summary>
    public static (bool Glows, int Score)? Rank(MATBIN matbin, string tag)
    {
        var shader = Path.GetFileNameWithoutExtension(ItemText.Leaf(matbin.ShaderPath ?? ""));
        bool plain = shader.Equals("C[AMSN]", StringComparison.OrdinalIgnoreCase), glows = shader.StartsWith("C[AMSN]_Glow", StringComparison.OrdinalIgnoreCase);
        var kinds = matbin.Samplers.Where(s => s.Path.Contains(tag, StringComparison.OrdinalIgnoreCase)).Select(s => ModelPort.SlotKind(s.Type)).ToList();
        if (!(plain || glows) || matbin.Samplers.Any(s => ModelPort.SlotKind(s.Type) is null) || !kinds.Contains("albedo") || !kinds.Contains("normal")
            || (glows && !kinds.Contains("emissive")) || (plain && !kinds.Contains("metallic")))
            return null;
        return (glows, (shader.Equals("C[AMSN]_Glow[Int]", StringComparison.OrdinalIgnoreCase) ? 2 : 0) + (kinds.Contains("metallic") ? 1 : 0));
    }

    private static Template? First(GameArchives er, IEnumerable<(string Name, string Tag, bool Glows, int Score)> candidates)
    {
        foreach (var (name, tag, _, _) in candidates.DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase).OrderByDescending(c => c.Score).ThenBy(c => c.Name, StringComparer.Ordinal))
        {
            if (!int.TryParse(tag[5..], out int model) || !er.Contains(ModelPort.PartsPath(model)))
                continue;
            foreach (var f in BND4.Read(er.Read(ModelPort.PartsPath(model))).Files.Where(f => FLVER2.Is(f.Bytes)))
            {
                var flver = FLVER2.Read(f.Bytes);
                if (flver.Materials.FirstOrDefault(m => ModelPort.MatbinName(m.MTD).Equals(name, StringComparison.OrdinalIgnoreCase)) is { } mat
                    && mat.GXIndex >= 0 && mat.GXIndex < flver.GXLists.Count)
                    return new Template(name, mat, flver.GXLists[mat.GXIndex]);
            }
        }
        return null;
    }

    /// <summary>
    /// Puts every material of a DS3 weapon model on an Elden Ring one, and returns the materials it needs written.
    /// <paramref name="stem"/> names the model ("WP_A_9250_1"), <paramref name="rename"/> gives a DS3 texture its new name.
    /// A LOD model (<paramref name="lodOfMain"/>: the main model's material names) draws with its main model's materials,
    /// as Elden Ring's own do. <paramref name="clothMeshes"/>: the meshes a cloth moves, drawn by the cloth twin of the shader.
    /// </summary>
    public static List<ChrMaterial> Convert(FLVER2 flver, string stem, Func<string, string> rename, Set er, ChrGlow.Template? seeThrough,
        IReadOnlyDictionary<string, ChrBlend.Ds3Draw> ds3Mtds, IReadOnlyCollection<string>? lodOfMain = null, IReadOnlySet<int>? clothMeshes = null)
    {
        // A material belongs to meshes a cloth moves or to others, in every DS3 file (its MTD says _Cloth).
        var cloth = (clothMeshes ?? new HashSet<int>()).Select(i => flver.Meshes[i].MaterialIndex).ToHashSet();
        var made = new List<ChrMaterial>();
        var ds3GxLists = flver.GXLists.ToList();
        flver.GXLists = [];
        for (int i = 0; i < flver.Materials.Count; i++)
        {
            var m = flver.Materials[i];
            // "_mat1", not "_1": a second material must not share a name with a model's "_1" part.
            var suffix = flver.Materials.Count > 1 ? $"_mat{i}" : "";

            // The textures this DS3 material really uses (often the main model's, even on a "_1" part).
            // Plain materials name slots g_DiffuseTexture etc.; emissive (_em) ones use SAT_..._AlbedoMap_0 etc.
            FLVER2.Texture? Ds3Slot(string classic, string sat) => m.Textures.FirstOrDefault(t => t.Path.Length > 0
                    && (t.ParamName == classic || t.ParamName.EndsWith(sat, StringComparison.Ordinal)));
            string? Name(FLVER2.Texture? t) => t is null ? null : rename(Path.GetFileNameWithoutExtension(ItemText.Leaf(t.Path)));
            var albedoSlot = Ds3Slot("g_DiffuseTexture", "_AlbedoMap_0");
            var albedo = Name(albedoSlot) ?? stem + "_a";
            var normal = Name(Ds3Slot("g_BumpmapTexture", "_NormalMap_0")) ?? stem + "_n";
            var specular = Name(Ds3Slot("g_SpecularTexture", "_ReflectanceMap_0"));
            var metallic = specular is not null && specular.EndsWith("_r", StringComparison.OrdinalIgnoreCase) ? specular[..^2] + "_m" : stem + "_m";
            var uvScale = albedoSlot?.TilingScale is { X: > 0, Y: > 0 } tiling ? tiling : System.Numerics.Vector2.One;

            // How DS3 draws it: solid, cut out by alpha (flags, rags, tassels) or see-through, and how strongly it glows.
            ChrBlend.Ds3Draw? draw = ds3Mtds.TryGetValue(ChrBlend.Key(m.MTD), out var d) ? d : null;
            var glow = er.Glowing is not null && Ds3Glow.Slot(m) is { } glowSlot && Ds3Glow.Of(m, ds3GxLists, draw) is { Strength: > 0 } look
                ? (Map: Name(glowSlot), Look: look) : default;
            bool blend = draw is { Blended: true } && (glow.Map is not null || seeThrough is not null);
            bool cut = !blend && (draw is { AlphaTested: true } || ChrModel.IsAlphaTested(m.MTD));
            var (alphaRef, alphaSpread) = blend ? (Math.Max(1, draw!.Value.AlphaRef), 0) : cut ? (draw ?? default).Cut : (0, 0);

            var (matbin, mtd, samplers, gx) = glow.Map is not null ? (er.Glowing!.Matbin, er.Glowing.Material.MTD, er.Glowing.Material.Textures.Select(t => t.ParamName), er.Glowing.GX)
                : blend ? (seeThrough!.Matbin, seeThrough.Material.MTD, seeThrough.Samplers, seeThrough.GX)
                : (er.Plain.Matbin, er.Plain.Material.MTD, er.Plain.Material.Textures.Select(t => t.ParamName), er.Plain.GX);
            var name = matbin.Replace(ModelPort.TagIn(matbin), stem + suffix);
            var shared = lodOfMain is null ? null : ModelPort.LodMatbin(name, stem, suffix, lodOfMain);
            if (!flver.GXLists.Contains(gx))
                flver.GXLists.Add(gx);
            m.GXIndex = flver.GXLists.IndexOf(gx);
            m.Name = (shared is null ? stem : ModelPort.TagIn(shared)) + suffix;
            m.MTD = mtd.Replace(ModelPort.MatbinName(mtd), shared ?? name);
            m.Textures = samplers.Select(n => new FLVER2.Texture(n, "", System.Numerics.Vector2.One, 0, 0, 0, 0, 0)).ToList();
            if (shared is null)
                made.Add(new ChrMaterial(matbin, name, albedo, normal, metallic)
                {
                    Plain = true, Cloth = cloth.Contains(i), TextureFolder = $@"N:\GR\data\Model\parts\Weapon\{ModelPort.ModelTag(stem)}\tex\", UvScale = uvScale,
                    Emissive = glow.Map, Glow = glow.Look, BlendMode = blend ? draw!.Value.ErBlendMode : 0, NoDepth = blend && draw!.Value.NoDepth, AlphaTest = cut, AlphaRef = alphaRef, AlphaSpread = alphaSpread,
                });
        }
        return made;
    }

    /// <summary>What <see cref="Convert"/> made of the weapons, in one line for the build's log.</summary>
    public static string Summary(IReadOnlyCollection<ChrMaterial> materials) =>
        $"weapon materials: {materials.Count} on Elden Ring's plain shaders, {materials.Count(m => m.Emissive is not null)} glowing at DS3's strength "
        + $"({string.Join(", ", materials.Where(m => m.Emissive is not null).GroupBy(m => m.Glow.Strength).OrderBy(g => g.Key).Select(g => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{g.Key:0.###} x{g.Count()}")))}), "
        + $"{materials.Count(m => m.AlphaTest)} cut out by alpha, {materials.Count(m => m.BlendMode > 0)} see-through";

    /// <summary>Offline checks (part of texture-selftest) on hand-made materials with vanilla's and DS3's own numbers.</summary>
    public static int SelfTest()
    {
        int fails = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"weapon-materials: {(ok ? "ok  " : "FAIL")} {what}");
            fails += ok ? 0 : 1;
        }
        // P[WP_A_0105]_metal and P[WP_A_0414]_metal as Elden Ring has them, and a DetailBlend one.
        MATBIN Er(string name, string shader, string prefix, string[] slots, params (string Name, MATBIN.ParamType Type, object Value)[] numbers)
        {
            var tag = ModelPort.TagIn(name);
            var mb = new MATBIN { ShaderPath = $@"N:\GR\data\Material\mtd\parts\shader\{shader}.spx", SourcePath = $@"N:\GR\data\Material\mtd\parts\matxml\{name}.matxml" };
            foreach (var slot in slots)
                mb.Samplers.Add(new MATBIN.Sampler { Type = prefix + slot, Path = $@"N:\GR\data\Model\parts\Weapon\{tag}\tex\{tag}_x.tif" });
            foreach (var (n, type, value) in numbers.Append(("g_AlphaRef", MATBIN.ParamType.Int2, new[] { 0, 0 })).Append(("g_BlendMode", MATBIN.ParamType.Int, 0)))
                mb.Params.Add(new MATBIN.Param { Name = n, Type = type, Value = value });
            return mb;
        }
        string[] three = ["Texture2D_2_AlbedoMap_0", "Texture2D_0_MetallicMap_0", "Texture2D_7_NormalMap_4"];
        var plainMb = Er("P[WP_A_0105]_metal", "C[AMSN]", "C_AMSN__snp_", three, ("C_AMSN__snp_0_color_0", MATBIN.ParamType.Float5, new[] { 1f, 0.94f, 0.94f, 1f, 3.5f }),
            ("C_AMSN__snp_0_float_1", MATBIN.ParamType.Float, 0f), ("C_AMSN__snp_0_float_0", MATBIN.ParamType.Float, 0.5f));
        var glowMb = Er("P[WP_A_0414]_metal", "C[AMSN]_Glow[Int]", "C_AMSN__Glow_Int__snp_", [.. three, "Texture2D_1_EmissiveMap"], ("C_AMSN__Glow_Int__snp_0_color_1", MATBIN.ParamType.Float5, new[] { 0.53f, 0.53f, 0.53f, 1f, 1f }),
            ("C_AMSN__Glow_Int__snp_0_float_1", MATBIN.ParamType.Float, 1f), ("g_GlowScale", MATBIN.ParamType.Float4, new[] { 1f, 1f, 1f, 0.2f }));
        var detailMb = Er("P[WP_A_0200]_Metal", "C[DetailBlend]", "C_DetailBlend__snp_", [.. three, "Texture2D_9_DetailBlendMap"]);
        Check(Rank(plainMb, "WP_A_0105") is (false, 1) && Rank(glowMb, "WP_A_0414") is (true, 3) && Rank(detailMb, "WP_A_0200") is null && Rank(plainMb, "WP_A_0106") is null,
            "Elden Ring's plain and glowing weapon materials are templates; one with a detail pattern, or with another weapon's textures, is not");

        Template Of(string name, MATBIN mb) => new(name, new FLVER2.Material { Name = "m", MTD = $@"N:\GR\data\Material\mtd\parts\matxml\{name}.matxml",
            Textures = mb.Samplers.Select(x => new FLVER2.Texture(x.Type, "", System.Numerics.Vector2.One, 0, 0, 0, 0, 0)).ToList() }, []);
        var er = new Set(Of("P[WP_A_0105]_metal", plainMb), Of("P[WP_A_0414]_metal", glowMb));
        // A flag like DS3's WP_A_0925: a solid staff, a cut-out cloth and a flag that glows at 0.4 (GXMD 338).
        FLVER2 Flag()
        {
            var flver = new FLVER2();
            flver.GXLists.Add([]);
            flver.GXLists.Add([new FLVER2.GXItem("GXMD", 258, [.. BitConverter.GetBytes(1), .. BitConverter.GetBytes(338), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(0.4f)])]);
            foreach (var (mtd, texture, glow) in new[] { ("P_WP[ARSN]", "WP_A_0925", false), ("P_WP[ARSN]_e_Cloth", "WP_A_0925_flag", false), ("P_WP[ARSN]_em_e_Glow", "WP_A_0925_flag", true) })
            {
                var m = new FLVER2.Material { Name = "x", MTD = $@"N:\FDP\data\Material\mtd\parts\{mtd}.mtd", GXIndex = glow ? 1 : 0 };
                foreach (var (slot, end) in new[] { ("5_AlbedoMap_0", "a"), ("4_NormalMap_0", "n"), ("3_ReflectanceMap_0", "r") }.Concat(glow ? [("6_EmissiveMap_1", "em")] : []))
                    m.Textures.Add(new FLVER2.Texture("SAT_Equip_em_snp_Texture2D_" + slot, $@"N:\FDP\data\Model\parts\Weapon\WP_A_0925\tex\{texture}_{end}.tif", System.Numerics.Vector2.One, 0, 0, 0, 0, 0));
                flver.Materials.Add(m);
            }
            return flver;
        }
        var mtds = new Dictionary<string, ChrBlend.Ds3Draw> { ["p_wp[arsn]"] = new(0, 0), ["p_wp[arsn]_e_cloth"] = new(0, 128), ["p_wp[arsn]_em_e_glow"] = new(0, 128, Bloom: 1) };
        string Rename(string n) => ModelPort.TextureName(n, "WP_A_0925", "WP_A_9250");
        var flag = Flag();
        var made = Convert(flag, "WP_A_9250", Rename, er, null, mtds);
        Check(made.Select(m => $"{m.TemplateMatbin} {m.NewMatbin} {m.Albedo} {m.Normal} {m.Metallic} {m.Emissive} {m.AlphaRef}").SequenceEqual([
                "P[WP_A_0105]_metal P[WP_A_9250_mat0]_metal WP_A_9250_a WP_A_9250_n WP_A_9250_m  0",
                "P[WP_A_0105]_metal P[WP_A_9250_mat1]_metal WP_A_9250_flag_a WP_A_9250_flag_n WP_A_9250_flag_m  128",
                "P[WP_A_0414]_metal P[WP_A_9250_mat2]_metal WP_A_9250_flag_a WP_A_9250_flag_n WP_A_9250_flag_m WP_A_9250_flag_em 128"])
            && flag.GXLists.Count == 2 && ReferenceEquals(flag.GXLists[0], er.Plain.GX) && flag.Materials.Select(m => m.GXIndex).SequenceEqual([0, 0, 1])
            && flag.Materials[2].MTD.EndsWith(@"\P[WP_A_9250_mat2]_metal.matxml") && flag.Materials[2].Textures.Count == 4,
            $"every material goes on the plain one, a glowing one on the glowing one, cut out where DS3 cuts ({string.Join("; ", made.Select(m => $"{m.NewMatbin} {m.Albedo} {m.Normal} {m.Metallic} {m.Emissive ?? "-"} {m.AlphaRef}"))})");
        made[0].Apply(plainMb);
        made[2].Apply(glowMb);
        object Number(MATBIN mb, string name) => mb.Params.Single(p => p.Name == name).Value;
        Check(((float[])Number(plainMb, "C_AMSN__snp_0_color_0")).SequenceEqual([1f, 1f, 1f, 1f, 1f]) && (float)Number(plainMb, "C_AMSN__snp_0_float_0") == 0f
              && (float[])Number(glowMb, "C_AMSN__Glow_Int__snp_0_color_1") is [1f, 1f, 1f, 1f, var bright]
              && MathF.Abs((float)Number(glowMb, "C_AMSN__Glow_Int__snp_0_float_1") * bright - 0.4f * Maps.MapUnlitLight.Scale(null)) < 1e-4f
              && ((float[])Number(glowMb, "g_GlowScale")).SequenceEqual([1f, 1f, 1f, 1f]) && ((int[])Number(glowMb, "g_AlphaRef")).SequenceEqual([128, 0])
              && plainMb.Samplers[0].Path == @"N:\GR\data\Model\parts\Weapon\WP_A_9250\tex\WP_A_9250_a.tif" && glowMb.Samplers[3].Path.EndsWith(@"\WP_A_9250_flag_em.tif")
              && glowMb.SourcePath.EndsWith(@"\P[WP_A_9250_mat2]_metal.matxml"),
            "their numbers are neutral: no Elden Ring tint, brightness or added metal; the glow at DS3's strength");
        var lod = Flag();
        Check(Convert(lod, "WP_A_9250_L", Rename, er, null, mtds, made.Select(m => m.NewMatbin).ToList()).Count == 0
              && lod.Materials.Select(m => ModelPort.MatbinName(m.MTD)).SequenceEqual(made.Select(m => m.NewMatbin)),
            "a LOD model draws with its main model's materials");
        Console.WriteLine(fails == 0 ? "weapon-materials: all passed" : $"weapon-materials: {fails} failed");
        return fails == 0 ? 0 : 1;
    }
}
