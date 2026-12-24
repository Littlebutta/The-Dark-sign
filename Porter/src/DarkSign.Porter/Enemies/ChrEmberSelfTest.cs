using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrEmber"/>, part of enemy-selftest: a small Lord of Cinder with an ember material, a hidden part's and a plain one.</summary>
internal static class ChrEmberSelfTest
{
    private const int Width = 64;

    public static void Run(Action<string, bool> check)
    {
        static byte[] Floats(params float[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        static byte[] Ints(params int[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        static TPF.Texture Map(string name, int width, int height, Func<int, int, (byte R, byte G, byte B, byte A)> at)
        {
            var pixels = new byte[width * height * 4];
            for (int i = 0; i < width * height; i++)
                (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = at(i % width, i / width);
            return new TPF.Texture(name, 102, 0, WeaponTextures.Encode(pixels, width, height, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
        }
        // The ramp: black but for one orange band. The noise: a slope across the picture, whose contour lines stand upright.
        TPF.Texture[] shared =
        [
            Map("SYSTEX_DummyBurn_em", Width, 16, (x, _) => x is >= 32 and < 40 ? ((byte)200, (byte)100, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)255)),
            Map("SYSTEX_DummyBurn_m", Width, Width, (x, _) => ((byte)(x * 4), (byte)(x * 4), (byte)(x * 4), (byte)255)),
        ];
        // The body: half cut out, a dark and a shiny half.
        var own = new TPF { Platform = TPF.TPFPlatform.PC };
        own.Textures.Add(Map("c7132_body_a", 16, 16, (x, _) => (60, 50, 40, (byte)(x < 8 ? 0 : 255))));
        own.Textures.Add(Map("c7132_body_r", 16, 16, (_, y) => y < 8 ? ((byte)0, (byte)0, (byte)0, (byte)255) : ((byte)128, (byte)128, (byte)128, (byte)255)));

        var model = new FLVER2();
        model.Nodes.Add(new FLVER.Node { Name = "Master", ParentIndex = -1 });
        model.BufferLayouts.Add(
        [
            new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0),
        ]);
        static FLVER2.Texture Tex(string slot, string path) => new($"C_ARSN_cinder_snp_Texture2D_{slot}", path, Vector2.One, 0, 0, 0, 0, 0);
        const string Own = @"N:\FDP\data\Model\chr\c7132\tex\", Systex = @"N:\FDP\data\Other\SysTex\";
        for (int i = 0; i < 3; i++)
        {
            // A material that always burns, a body part's that a SpEffect lights, and a plain one.
            model.GXLists.Add([new FLVER2.GXItem("GXMD", 131, i < 2 ? [.. Ints(1, 287, 1), .. Floats(1 - i)] : Ints(0))]);
            model.Materials.Add(new FLVER2.Material
            {
                Name = $"#0{i}#", MTD = $@"N:\FDP\data\Material\mtd\character\c7132_{i}[ARSN]_cinder_e.mtd", GXIndex = i,
                Textures = [Tex("1_AlbedoMap_0", Own + "c7132_body_a.tif"), Tex("2_ReflectanceMap_0", Own + "c7132_body_r.tif"),
                    .. i < 2 ? new[] { Tex("5_EmissiveMap_0", Systex + "SYSTEX_DummyBurn_em.tif"), Tex("6_BlendMask", Systex + "SYSTEX_DummyBurn_m.tif") } : []],
            });
            var mesh = new FLVER2.Mesh { MaterialIndex = i, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0], VertexBuffers = [new FLVER2.VertexBuffer(0)] };
            foreach (float x in new[] { 0f, 0.25f, 0.5f })
            {
                var vertex = new FLVER.Vertex();
                vertex.Positions.Add(new Vector3(x, i, x * x));
                vertex.Normals.Add(Vector3.UnitZ);
                vertex.NormalWs.Add(127);
                vertex.Tangents.Add(new Vector4(1, 0, 0, -1));
                vertex.BoneWeights[0] = 1;
                vertex.UVs.Add(new Vector3(x, 0.5f, 0));
                mesh.Vertices.Add(vertex);
            }
            mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2] });
            model.Meshes.Add(mesh);
        }
        var draws = model.Materials.ToDictionary(m => ChrBlend.Key(m.MTD), _ => new ChrBlend.Ds3Draw(1, 128, true));

        check("embers: a DS3 ember material is one with a ramp, a noise map and an amount (1 burns always, 0 waits for a SpEffect); another has none",
            model.Materials.Select(m => ChrEmber.Amount(m, model.GXLists)).SequenceEqual([1f, 0f, null]));
        var made = new List<TPF.Texture>();
        int baked = ChrEmber.Bake(model, draws, paths => shared.Where(t => paths.Any(p => ChrSharedTextures.NameOf(p) == t.Name)),
            name => own.Textures.FirstOrDefault(t => t.Name == name), made);
        var cracks = WeaponTextures.Decode(made[0].Bytes);
        var cover = WeaponTextures.Decode(made[^1].Bytes);
        int lit = Enumerable.Range(0, Width).Count(x => cracks.Pixels[Width * 8 + x].r > 100);
        check($"embers: the lines are where the noise meets the ramp's band ({lit} of {Width} columns), orange, one picture for the character and one map of where they show for each colour map ({string.Join(" ", made.Select(t => t.Name))})",
            baked == 2 && made.Select(t => t.Name).SequenceEqual(["ember_cracks_em", "c7132_body_ember_em"]) && lit is >= 6 and <= 10 && cracks.Pixels.Max(p => p.r) > 190 && cracks.Pixels.Max(p => p.b) < 12);
        int Cover(int x, int y) => cover.Pixels[y * cover.Width + x].r;
        check($"embers: none where the colour map is cut out ({Cover(3, 3)}), all on a dark spot ({Cover(12, 3)}), half on a shiny one ({Cover(12, 12)})",
            Cover(3, 3) < 8 && Cover(12, 3) > 247 && Cover(12, 12) is > 118 and < 136);

        own.Textures.AddRange(made);
        var held = own.Textures.Select(t => t.Name).ToHashSet();
        var template = new FLVER2 { Nodes = [.. model.Nodes] };
        template.Header.Version = 0x2001A;
        template.GXLists.Add([]);
        template.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml" });
        template.Meshes.Add(new FLVER2.Mesh { MaterialIndex = 0, Vertices = [new FLVER.Vertex()], FaceSets = [new FLVER2.FaceSet { Indices = [0, 0, 0] }] });
        // DS3's armour names the same maps, but the port draws none for it.
        var armour = FLVER2.Read(model.Write());
        ChrModel.Convert(armour, template, 5280, 7132, plainMaterials: true, erNodes: true, textureArea: name => name.Contains("ember") ? 0 : 256, ds3Mtds: draws);
        int bare = ChrModel.Embers;
        ChrModel.Convert(FLVER2.Read(model.Write()), template, 5280, 7132, plainMaterials: true, erNodes: true, ds3Mtds: draws);
        check("embers: a model whose ember maps weren't drawn (all of DS3's armour) gets no copies", bare == 0 && ChrModel.Embers == 0 && armour.Meshes.Count == 3);
        var materials = ChrModel.ConvertSurfaces(own, ChrModel.Convert(model, template, 5280, 7132, plainMaterials: true, erNodes: true, textureArea: name => held.Contains(name) ? 256 : 0, ds3Mtds: draws));
        var back = FLVER2.Read(model.Write());
        var shells = back.Meshes.Skip(3).ToList();
        check($"embers: each ember mesh gets a copy, a millimetre out, under its own material's name, so a hidden body part hides its embers ({string.Join(" ", back.Materials.Select(m => m.Name))})",
            ChrModel.Embers == 2 && shells.Count == 2 && shells.Select(s => back.Materials[s.MaterialIndex].Name).SequenceEqual(["#00#c7132_0_ember", "#01#c7132_1_ember"])
            && shells.Select((s, i) => s.Vertices.Zip(back.Meshes[i].Vertices).All(v => Vector3.Distance(v.First.Positions[0], v.Second.Positions[0] + Vector3.UnitZ * 0.001f) < 1e-5f
                && v.First.BoneIndices[0] == v.Second.BoneIndices[0] && Vector3.Distance(v.First.UVs[0], v.Second.UVs[0]) < 0.001f && v.First.UVs[1] == v.First.UVs[0] && v.First.UVs[2].X > 0.99f && v.First.UVs[4].X > 0.99f)).All(ok => ok)
            && shells.All(s => s.FaceSets[0].Indices.SequenceEqual(back.Meshes[0].FaceSets[0].Indices)));

        var burning = materials.Where(m => m.Ember is not null).ToList();
        var bin = Vanilla();
        burning[0].Apply(bin);
        bin = MATBIN.Read(bin.Write());
        float F(string name) => (float)bin.Params.Single(p => p.Name == "C_c2200__Body_snp_0_" + name).Value;
        string Path(string slot) => System.IO.Path.GetFileNameWithoutExtension(ItemText.Leaf(bin.Samplers.Single(s => s.Type == "C_c2200__Body_snp_Texture2D_" + slot).Path));
        check($"embers: a material of their own per amount, on the wings' shader, each map in its slot and no slot without one ({string.Join(" ", bin.Samplers.Select(s => ItemText.Leaf(s.Path)))})",
            burning.Select(m => (m.TemplateMatbin, m.Ember!.Amount)).SequenceEqual([(ChrEmber.Matbin, 1f), (ChrEmber.Matbin, 0f)]) && F("float_11") == 1
            && Path("9__Emissive__Noise") == "ember_cracks_em" && Path("4_EmissiveMap") == "c7132_body_ember_em"
            && bin.Samplers.All(s => own.Textures.Any(t => t.Name == System.IO.Path.GetFileNameWithoutExtension(ItemText.Leaf(s.Path)))));

        // What the shader adds, against DS3's edge averaged over the dents of the Soul of Cinder, Yhorm and Friede (offline, 2026-12-24).
        var colour = (float[])bin.Params.Single(p => p.Name == "C_c2200__Body_snp_0_color_1").Value;
        float worst = 0, alpha = 0;
        foreach (var (facing, ds3) in new[] { (0.025f, 0.506f), (0.125f, 0.423f), (0.225f, 0.322f), (0.325f, 0.215f), (0.425f, 0.127f), (0.525f, 0.078f), (0.725f, 0.031f), (0.925f, 0.014f) })
        {
            float first = F("float_1") + (F("float_2") - F("float_1")) * MathF.Pow(1 - Math.Clamp(facing - F("float_3"), 0, 1), F("float_4"));
            float second = F("float_20") + (F("float_21") - F("float_20")) * MathF.Pow(1 - Math.Clamp(facing - F("float_23"), 0, 1), F("float_22"));
            float er = colour[0] * colour[4] * 4.55f * F("float_11") * first * second / Maps.MapUnlitLight.Scale(null) / 2;
            worst = Math.Max(worst, Math.Max(Math.Abs(er - ds3), Math.Abs(er - ChrEmber.Edge(facing))));
            alpha = Math.Max(alpha, first * second);
        }
        check($"embers: as bright as DS3's from the front to the outline ({worst:0.000} off at most), and what is behind stays ({alpha:0.000} covered at most)", worst < 0.03f && alpha is > 0 and < 0.032f);
    }

    // The parts of Elden Ring's C[c2200]_AlphaWing the embers set.
    private static MATBIN Vanilla()
    {
        const string Prefix = "C_c2200__Body_snp_";
        var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[c2200]_Body.spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c2200]_AlphaWing.matxml" };
        void Param(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name, Type = type, Value = value, Key = ChrFlow.Key(name) });
        Param("g_BlendMode", MATBIN.ParamType.Int, 2);
        Param(Prefix + "0_bool_0", MATBIN.ParamType.Bool, true);
        foreach (int n in new[] { 0, 1 })
            Param($"{Prefix}0_color_{n}", MATBIN.ParamType.Float5, new[] { 0.7f, 0.6f, 0.5f, 1f, 2f });
        foreach (int n in new[] { 1, 2, 3, 4, 11, 14, 20, 21, 22, 23 })
            Param($"{Prefix}0_float_{n}", MATBIN.ParamType.Float, 0.3f);
        Param(Prefix + "0_float2_5", MATBIN.ParamType.Float2, new[] { 0.1f, 0.1f });
        foreach (var map in new[] { "1_AlphaNoise", "3__DistortionDepth", "4_EmissiveMap", "5_AlphaWing", "9__Emissive__Noise", "2_AlbedoMap_0", "0_MetallicMap_0", "7_NormalMap_4" })
            bin.Samplers.Add(new MATBIN.Sampler { Type = $"{Prefix}Texture2D_{map}", Path = @"N:\GR\data\Model\chr\c2200\tex\own.tif", Unk14 = new Vector2(3), Key = ChrFlow.Key($"{Prefix}Texture2D_{map}") });
        return bin;
    }
}
