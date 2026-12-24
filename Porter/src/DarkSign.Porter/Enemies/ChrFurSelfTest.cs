using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrFur"/>, part of enemy-selftest: the wolf's fur on Elden Ring's fur material.</summary>
internal static class ChrFurSelfTest
{
    // The model's 1 0.5 0.25 at a brightness of 2, as light.
    private static readonly Vector3 FurTint = new(2, 0.431f, 0.092f);

    public static void Run(Action<string, bool> check)
    {
        // Ariandel's wolf (c6040) as DS3 has it: strands on the first UV set, the body on the second, a third set of no
        // use here, no vertex colour, one tangent, and the fur's tint and normal share in its GXMD item.
        var wolf = new FLVER2();
        foreach (var (name, parent) in new[] { ("Master", -1), ("Pelvis", 0) })
            wolf.Nodes.Add(new FLVER.Node { Name = name, ParentIndex = (short)parent });
        byte[] Ints(params int[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        byte[] Floats(params float[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        wolf.GXLists.Add([new FLVER2.GXItem("GXMD", 303, [.. Ints(2, 362, 11), .. Floats(1, 0.5f, 0.25f, 1, 2), .. Ints(373, 1), .. Floats(0.95f)])]);
        FLVER2.Texture Tex(string slot, string name, float scale = 1) => new($"Fur_FDP_snp_Texture2D_{slot}", $@"N:\FDP\data\Model\chr\c6040\tex\{name}.tif", new Vector2(scale), 0, 0, 0, 0, 0);
        wolf.Materials.Add(new FLVER2.Material
        {
            Name = "c6040_HAIR", MTD = @"N:\FDP\data\Material\mtd\character\C[Fur].mtd", GXIndex = 0,
            Textures = [Tex("2_AlbedoMap_1", "c6040_a"), Tex("4_NormalMap_1", "c6040_n", 0.01f), Tex("1_AlbedoMap_0", "c6040_Hair_01_a"),
                Tex("3_NormalMap_0", "c6040_Hair_01_n"), Tex("0_ReflectanceMap_0", "c6040_r")],
        });
        wolf.BufferLayouts.Add(
        [
            new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0),
            new(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 1), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 2),
        ]);
        var mesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0, 1], VertexBuffers = [new FLVER2.VertexBuffer(0)] };
        foreach (float x in new[] { 0f, 0.25f, 0.5f })
        {
            var vertex = new FLVER.Vertex();
            vertex.Positions.Add(new Vector3(x, 1, 2));
            vertex.Normals.Add(Vector3.UnitY);
            vertex.NormalWs.Add(127);
            vertex.Tangents.Add(new Vector4(0, 0, 1, -1));
            vertex.BoneWeights[0] = 1;
            vertex.UVs.AddRange([new Vector3(x, 0.5f, 0), new Vector3(0.75f, x, 0), new Vector3(0.1f, 0.2f, 0), Vector3.Zero, Vector3.Zero]);
            mesh.Vertices.Add(vertex);
        }
        mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2] });
        wolf.Meshes.Add(mesh);

        var template = new FLVER2 { Nodes = [.. wolf.Nodes] };
        template.Header.Version = 0x2001A;
        template.GXLists.Add([]);
        template.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml" });
        template.Meshes.Add(new FLVER2.Mesh { MaterialIndex = 0, Vertices = [new FLVER.Vertex()], FaceSets = [new FLVER2.FaceSet { Indices = [0, 0, 0] }] });
        var made = ChrModel.Convert(wolf, template, 6040, 7128, plainMaterials: true, erNodes: true).Single();
        check($"DS3 fur goes on Elden Ring's fur material with the body's maps, tint and normal share ({made.TemplateMatbin}: {made.Fur})",
            ChrModel.Furry == 1 && made is { TemplateMatbin: ChrFur.Matbin, AlphaTest: true, Albedo: "c7128_Hair_01_a", Normal: "c7128_Hair_01_n" }
            && made.Fur is { Body: "c7128_a", BodyNormal: "c7128_n", BodyNormalShare: 0.95f } look && Vector3.Distance(look.Tint, FurTint) < 0.005f
            && look.BodyScale == Vector2.One && look.BodyNormalScale == new Vector2(0.01f));

        // Through the file: what the game reads back is the body on UV 0 and the strands on UV 2, two tangents, white and red.
        var back = FLVER2.Read(wolf.Write());
        var layout = back.BufferLayouts[back.Meshes[0].VertexBuffers.Single().LayoutIndex];
        check($"fur meshes carry the vertices of Elden Ring's own ({string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}"))})",
            string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}:{m.Type}")) == "Position0:Float3 Normal0:UByte4 Tangent0:UByte4 Tangent4:UByte4 BoneIndices0:UByte4 BoneWeights0:UByte4Norm VertexColor0:UByte4Norm VertexColor1:UByte4Norm UV0:Short4 UV1:Short2"
            && back.Meshes[0].Vertices.Zip([0f, 0.25f, 0.5f]).All(p => p.First.UVs.Count == 3
                && Vector3.Distance(p.First.UVs[0], new Vector3(0.75f, p.Second, 0)) < 1e-3f && Vector3.Distance(p.First.UVs[2], new Vector3(p.Second, 0.5f, 0)) < 1e-3f
                && p.First.Tangents.Count == 2 && Vector4.Distance(p.First.Tangents[0], p.First.Tangents[1]) < 1e-3f
                && p.First.Colors is [{ R: 1f, G: 1f, B: 1f, A: 1f }, { R: 1f, G: 0f, B: 0f, A: 1f }])
            && back.Materials[0].Textures.Count == 7 && back.Materials[0].Textures.All(t => t.TilingScale == Vector2.One));

        // The body's normal map: a copy with a flat gloss, the body's own left to the body's own material.
        var pixels = Enumerable.Range(0, 8 * 8).SelectMany(i => new byte[] { 90, 200, (byte)(i % 8 < 4 ? 30 : 220), 255 }).ToArray();
        var normal = WeaponTextures.Encode(pixels, 8, 8, CompressionFormat.Bc7, 98);
        var tpf = new TPF { Platform = TPF.TPFPlatform.PC };
        foreach (var name in new[] { "c7128_a", "c7128_n", "c7128_Hair_01_a", "c7128_Hair_01_n" })
            tpf.Textures.Add(new TPF.Texture(name, 107, 0, normal, TPF.TPFPlatform.PC));
        var fur = ChrModel.ConvertSurfaces(tpf, [made]).Single();
        var flat = tpf.Textures.FirstOrDefault(t => t.Name == "c7128_fur_n") is { } copy ? Ds3Surface.Decode(copy.Bytes).Pixels : [];
        check($"the body's normals are a copy with half gloss, its colour the body's own map ({fur.Fur?.Body}, {fur.Fur?.BodyNormal}, gloss {string.Join(" ", flat.Select(p => p.b).Distinct())})",
            fur.Fur is { Body: "c7128_a", BodyNormal: "c7128_fur_n" } && flat.Length == 64 && flat.All(p => Math.Abs(p.b - 128) <= 2 && Math.Abs(p.r - 90) <= 4 && Math.Abs(p.g - 200) <= 4)
            && fur.Metallic is { } metal && tpf.Textures.Any(t => t.Name == metal));

        // C[c2010]_HD_Hair's layout: the fur shader's eight samplers.
        var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[Fur].spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c2010]_HD_Hair.matxml" };
        void Param(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name, Type = type, Value = value, Key = ChrFlow.Key(name) });
        Param("g_AlphaRef", MATBIN.ParamType.Int2, new[] { 1, 1 });
        Param("C_Fur__snp_0_color_0", MATBIN.ParamType.Float5, new[] { 1f, 1f, 1f, 1f, 1f });
        Param("C_Fur__snp_0_float_0", MATBIN.ParamType.Float, 0f);
        Param("C_Fur__snp_0_float_4", MATBIN.ParamType.Float, 1f);
        Param("group_1_CommonUV-UVParam", MATBIN.ParamType.Float2, new[] { 1f, 1f });
        Param("group_2_CommonUV-UVParam", MATBIN.ParamType.Float2, new[] { 1f, 1f });
        foreach (var type in new[] { "5_DisplacementMap", "8_AlbedoMap", "0_NormalMap", "1_AlbedoMap", "2_AlbedoMap", "3_MetallicMap", "4_NormalMap", "6_NormalMap" })
            bin.Samplers.Add(new MATBIN.Sampler { Type = $"C_Fur__snp_Texture2D_{type}", Path = "", Unk14 = Vector2.One, Key = ChrFlow.Key($"C_Fur__snp_Texture2D_{type}") });
        int named = fur.Apply(bin);
        bin = MATBIN.Read(bin.Write());
        object Value(string name) => bin.Params.Single(p => p.Name == name).Value;
        var samplers = string.Join(" ", bin.Samplers.Where(s => s.Path.Length > 0).Select(s => $"{s.Type["C_Fur__snp_Texture2D_".Length..]}={ItemText.Leaf(s.Path)}@{s.Unk14.X:0.##}"));
        check($"the fur's material file names strands and body where Elden Ring's shader reads them, at DS3's brightness ({samplers})",
            named == 5 && samplers == $"8_AlbedoMap=c7128_a.tif@0 0_NormalMap=c7128_fur_n.tif@0.01 1_AlbedoMap=c7128_Hair_01_a.tif@0 3_MetallicMap={fur.Metallic}.tif@0 6_NormalMap=c7128_Hair_01_n.tif@0"
            && Value("C_Fur__snp_0_color_0") is float[] tinted && Vector3.Distance(ChrColour.Drawn(tinted) * 4.55f / 5, FurTint) < 0.005f && tinted[..4].All(v => v is >= 0 and <= 1) && Value("C_Fur__snp_0_float_4") is 0.95f && Value("C_Fur__snp_0_float_0") is 0f
            && bin.SourcePath.EndsWith(@"\" + fur.NewMatbin + ".matxml", StringComparison.Ordinal));
    }
}
