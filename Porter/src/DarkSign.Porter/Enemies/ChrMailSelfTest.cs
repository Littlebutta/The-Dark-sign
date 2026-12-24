using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrMail"/>, part of enemy-selftest: a Hollow Soldier's mail shirt on Elden Ring's chain mail material.</summary>
internal static class ChrMailSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        // The rust's share by DS3's formula: none where nothing wore the mail, all of it where it is worn through.
        check($"DS3's rust share of chain mail ({ChrMail.Share(0, 1, 0.5f)}, {ChrMail.Share(0.4f, 0, 0.5f):0.000}, {ChrMail.Share(0.4f, 1, 0.5f):0.000}, {ChrMail.Share(1, 0, 0.5f)})",
            ChrMail.Share(0, 1, 0.5f) == 0 && Math.Abs(ChrMail.Share(0.4f, 0, 0.5f) - 0.094f) < 1e-4f && Math.Abs(ChrMail.Share(0.4f, 1, 0.5f) - 0.094f * 4.15f) < 1e-4f && ChrMail.Share(1, 0, 0.5f) == 1);

        // The shirt as DS3 has it: a square over the whole map, its left half worn, the third UV pair one byte each.
        const string slot = "SAT_MultiBlend2_BlendOpacity_Equip_Cm_snp_Texture2D_";
        FLVER2.Texture Tex(string name, string file, float scale) => new(slot + name, $@"N:\FDP\data\Other\SysTex\{file}.tif", new Vector2(scale), 0, 0, 0, 0, 0);
        FLVER2 Shirt(float stretch)
        {
            var shirt = new FLVER2();
            shirt.Nodes.Add(new FLVER.Node { Name = "Master", ParentIndex = -1 });
            shirt.GXLists.Add([]);
            shirt.Materials.Add(new FLVER2.Material
            {
                Name = "#29#", MTD = @"N:\FDP\data\Material\mtd\character\P_BD[Tillable][ARSN]BlendOpacity_e.mtd", GXIndex = 0,
                Textures = [Tex("1_GSBlendMap_AlbedoMap_0", "Chainmail_7000_a", 100), Tex("2_GSBlendMap_AlbedoMap_1", "Chainmailrust_a", 100), Tex("0_GSBlendMap_BlendEdgeTexture", "ChainmailDark_7000_m", 18),
                    Tex("13_GSBlendMap_NormalMap_0", "Chainmail_7000_n", 100), Tex("14_GSBlendMap_NormalMap_1", "Chainmailrust_n", 100), Tex("3_GSBlendMap_OpacityTexture", "c7131_cut_m", 1),
                    Tex("5_GSBlendMap_ReflectanceMap_0", "Chainmail_7000_r", 100), Tex("6_GSBlendMap_ReflectanceMap_1", "Chainmailrust_r", 100), Tex("7_GSBlendMap_NormalMap_2", "c7131_armour_n", 1)],
            });
            shirt.BufferLayouts.Add(
            [
                new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
                new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
                new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 0),
                new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 2),
            ]);
            var mesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0], VertexBuffers = [new FLVER2.VertexBuffer(0)] };
            foreach (var (from, wear) in new[] { (0f, 1f), (0.5f, 0f) })
                foreach (var (x, y) in new[] { (0f, 0f), (0.5f, 0f), (0f, 1f), (0.5f, 1f) })
                {
                    var vertex = new FLVER.Vertex();
                    vertex.Positions.Add(new Vector3(from + x, y, 0));
                    vertex.Normals.Add(Vector3.UnitZ);
                    vertex.NormalWs.Add(127);
                    vertex.Tangents.Add(new Vector4(1, 0, 0, -1));
                    vertex.BoneWeights[0] = 1;
                    vertex.Colors.Add(new FLVER.VertexColor(1f, 0.2f, 0.2f, 0.2f));
                    vertex.UVs.AddRange([new Vector3((from + x) * stretch, y * stretch, 0), new Vector3(), new Vector3(wear, 0, 0), new Vector3(), new Vector3(wear, 0, 0), new Vector3()]);
                    mesh.Vertices.Add(vertex);
                }
            mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2, 1, 3, 2, 4, 5, 6, 5, 7, 6] });
            shirt.Meshes.Add(mesh);
            return shirt;
        }

        TPF.Texture Map(string name, Func<int, byte[]> pixel) => new(name, 102, 0,
            WeaponTextures.Encode([.. Enumerable.Range(0, 256).SelectMany(pixel)], 16, 16, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
        // Links and gaps in halves; reflectance 0.13 for steel and 0.03 for rust; a cut through the lower half.
        var textures = new[]
        {
            Map("Chainmail_7000_a", i => i % 16 < 8 ? [60, 60, 55, 255] : [30, 30, 28, 255]), Map("Chainmail_7000_r", i => i % 16 < 8 ? [130, 130, 130, 255] : [60, 60, 60, 255]),
            Map("Chainmail_7000_n", i => i % 16 < 8 ? [204, 128, 47, 255] : [52, 128, 47, 255]), Map("Chainmailrust_a", _ => [52, 45, 40, 255]), Map("Chainmailrust_r", _ => [50, 50, 50, 255]),
            Map("Chainmailrust_n", _ => [128, 128, 28, 255]), Map("ChainmailDark_7000_m", _ => [128, 128, 128, 255]), Map("c7131_cut_m", i => i < 128 ? [255, 255, 255, 255] : [0, 0, 0, 255]),
            Map("c7131_armour_n", _ => [160, 100, 33, 255]),
        }.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

        var soldier = Shirt(1);
        List<TPF.Texture> baked = [];
        var report = ChrMail.Bake(soldier, textures.GetValueOrDefault, baked);
        int[] Channel(string? name, Func<ColorRgba32, byte> of, out int width)
        {
            var (pixels, w, _) = Ds3Surface.Decode(baked.First(t => t.Name == name).Bytes);
            width = w;
            return [.. pixels.Select(p => (int)of(p))];
        }
        var metal = Channel("c7131_armour_mail_m", p => p.r, out int across);
        var cut = Channel("c7131_armour_mail_a", p => p.a, out _);
        int left = metal[across * 100 + across / 4], right = metal[across * 100 + across * 3 / 4];
        check($"chain mail's rust, folds and cut become the piece's own maps ({string.Join("; ", report)}: metal {left} worn, {right} clean, cut {cut[across * 100]} {cut[across * (across - 100)]}; {string.Join(" ", baked.Select(t => t.Name))})",
            report.Count == 1 && report[0].Contains("50 % rust in patches, its folds, its cut", StringComparison.Ordinal) && left == 0 && right > 150 && cut[across * 100] > 250 && cut[across * (across - 100)] < 5 && baked.Count == 5);

        // Mail that repeats its map many times has no texel of its own: one share for all of it.
        List<TPF.Texture> even = [];
        var arms = ChrMail.Bake(Shirt(13), textures.GetValueOrDefault, even);
        var bare = ChrMail.Bake(Shirt(1), name => name.StartsWith("Chainmail_", StringComparison.Ordinal) ? null : textures.GetValueOrDefault(name), []);
        check($"chain mail that repeats over its map gets one mean share, and one without its links stays plain ({arms[0]}; {bare[0]})",
            arms[0].Contains("50 % rust, its folds", StringComparison.Ordinal) && BitConverter.ToInt32(even.Single(t => t.Name.EndsWith("_mail_m", StringComparison.Ordinal)).Bytes, 16) == 4 && bare[0].Contains("left plain", StringComparison.Ordinal));

        var template = new FLVER2 { Nodes = [.. soldier.Nodes] };
        template.Header.Version = 0x2001A;
        template.GXLists.Add([]);
        template.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml" });
        template.Meshes.Add(new FLVER2.Mesh { MaterialIndex = 0, Vertices = [new FLVER.Vertex()], FaceSets = [new FLVER2.FaceSet { Indices = [0, 0, 0] }] });
        var made = ChrModel.Convert(soldier, template, 1101, 7131, plainMaterials: true, erNodes: true, textureArea: _ => 64,
            ds3Mtds: new Dictionary<string, ChrBlend.Ds3Draw> { [ChrBlend.Key("P_BD[Tillable][ARSN]BlendOpacity_e.mtd")] = new(0, 128, CutOut: true) }).Single();
        var tpf = new TPF { Platform = TPF.TPFPlatform.PC };
        tpf.Textures.AddRange(baked);
        var kept = baked.ToDictionary(t => t.Name, t => t.Bytes);
        var mail = ChrModel.ConvertSurfaces(tpf, [made]).Single();
        var back = FLVER2.Read(soldier.Write());
        var layout = back.BufferLayouts[back.Meshes[0].VertexBuffers.Single().LayoutIndex];
        check($"DS3 chain mail goes on Elden Ring's, its maps as they were made and its vertex colour where the shader reads it ({mail.TemplateMatbin}: {mail.Mail}; {string.Join(" ", layout.Where(l => l.Semantic == FLVER.LayoutSemantic.VertexColor).Select(l => $"{l.Semantic}{l.Index}"))})",
            ChrModel.Mailed == 1 && mail is { TemplateMatbin: ChrMail.Matbin, AlphaTest: true, AlphaRef: 128, Metallic: "c7131_armour_mail_m" } && tpf.Textures.All(t => kept[t.Name] == t.Bytes)
            && layout.Single(l => l.Semantic == FLVER.LayoutSemantic.VertexColor).Index == 1 && back.Materials[0].Textures.Count == 14);

        // C[c3100]_LG_Chainmail_02's layout, then what Elden Ring's shader makes of the maps, against DS3's.
        var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[DetailBlend].spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3100]_LG_Chainmail_02.matxml" };
        const string own = "C_DetailBlend__snp_0_", sampler = "C_DetailBlend__snp_Texture2D_";
        void Param(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name, Type = type, Value = value, Key = ChrFlow.Key(name) });
        Param("g_AlphaRef", MATBIN.ParamType.Int2, new[] { 50, 0 });
        Param(own + "color_0", MATBIN.ParamType.Float5, new[] { 1f, 1f, 1f, 1f, 0.8f });
        foreach (var (n, value) in new[] { (0, 0.2f), (2, 1f), (10, 1f), (14, 0.3f) })
            Param($"{own}float_{n}", MATBIN.ParamType.Float, value);
        foreach (int n in new[] { 1, 2 })
            Param($"group_{n}_CommonUV-UVParam", MATBIN.ParamType.Float2, new[] { 80f, 40f });
        foreach (var type in new[] { "7_AlbedoMap", "0_NormalMap", "1_AlbedoMap", "11_MetallicMap", "3_MetallicMap", "6_NormalMap" })
            bin.Samplers.Add(new MATBIN.Sampler { Type = sampler + type, Path = @"N:\GR\data\Model\parts\tex\own.tif", Unk14 = new Vector2(3), Key = ChrFlow.Key(sampler + type) });
        mail.Apply(bin);
        bin = MATBIN.Read(bin.Write());
        T Value<T>(string name) => (T)bin.Params.Single(p => p.Name == name).Value;
        float F(int n) => Value<float>($"{own}float_{n}");
        var samplers = string.Join(" ", bin.Samplers.Select(s => $"{s.Type[sampler.Length..]}={(s.Path.Length == 0 ? "-" : Path.GetFileNameWithoutExtension(ItemText.Leaf(s.Path)))}@{s.Unk14.X:0.##}"));
        ColorRgba32 At(string type, float u, float v) => Ds3Surface.Decode(baked.First(t => t.Name == Path.GetFileNameWithoutExtension(ItemText.Leaf(bin.Samplers.Single(s => s.Type == sampler + type).Path))).Bytes) is var (pixels, w, h) ? pixels[(int)(v * h) * w + (int)(u * w)] : default;
        Vector3 Light(ColorRgba32 c) => new(Ds3Surface.ToLinear(c.r / 255f), Ds3Surface.ToLinear(c.g / 255f), Ds3Surface.ToLinear(c.b / 255f));
        // A clean link, then a clean gap, each as lit from the side (diffuse) and mirrored (reflectance).
        (Vector3 Diffuse, Vector3 Mirror) Drawn(float link)
        {
            var colour = Vector3.Clamp(Light(At("1_AlbedoMap", link, 0.3f)) * 4.55f * Light(At("7_AlbedoMap", 0.8f, 0.3f)), Vector3.Zero, Vector3.One);
            float m = Math.Clamp(At("3_MetallicMap", 0.8f, 0.3f).r / 255f + F(2), 0, 1);
            return (colour * (1 - m), new Vector3(0.04f * (1 - m)) + colour * m);
        }
        var (link, gap) = (Drawn(0.25f), Drawn(0.75f));
        float bright = Ds3Surface.ToLinear(130 / 255f), dark = Ds3Surface.ToLinear(60 / 255f);
        float slope = (At("6_NormalMap", 0.25f, 0.3f).r / 127.5f - 1) * F(10), gloss = At("0_NormalMap", 0.8f, 0.3f).b / 255f * 2 * (F(0) + At("6_NormalMap", 0.25f, 0.3f).b / 255f);
        check($"the chain mail shader draws DS3's links (reflecting {link.Mirror.Y:0.000} and {gap.Mirror.Y:0.000}, DS3 {bright:0.000} and {dark:0.000}; slope {slope:0.00}; gloss {gloss:0.00}; {samplers})",
            Math.Abs(link.Mirror.Y - bright) < 0.02f && Math.Abs(gap.Mirror.Y - dark) < 0.02f && Math.Abs(slope - 0.6f / 0.8f) < 0.03f
            && Math.Abs(gloss - Ds3Surface.Gloss((47 + 28) / 510f)) < 0.02f && F(14) == 0 && Value<int[]>("g_AlphaRef") is [128, 0] && Value<float[]>(own + "color_0") is [1f, 1f, 1f, 1f, 1f]
            && samplers == "7_AlbedoMap=c7131_armour_mail_a@1 0_NormalMap=c7131_armour_mail_b@1 1_AlbedoMap=Chainmail_7000_links_a@100 11_MetallicMap=-@0 3_MetallicMap=c7131_armour_mail_m@1 6_NormalMap=c7131_armour_mail_links_b@100");
    }
}
