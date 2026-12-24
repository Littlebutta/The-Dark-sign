using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrGhost"/>, part of enemy-selftest: an Irithyll Knight's ghost on Elden Ring's ghost material.</summary>
internal static class ChrGhostSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        var mtd = new MTD { ShaderPath = @"N:\FDP\data\Material\spx\GXFlver_ColDifSpcBumpEmiMulIblGhost.spx", Params = [] };
        void Number(string name, object value) => mtd.Params.Add(new MTD.Param { Name = name, Value = value });
        Number("g_BlendMode", 2);
        Number("g_AlphaRef", new[] { 1, 0 });
        Number("g_GlowScale", new[] { 1f, 1f, 1f, 0.7f });
        Number("g_GhostEdgeColor", new[] { 3f, 3f, 4f, 0f });
        Number("g_GhostEdgeParam", new[] { 0.3f, 3f, 0f, 0f });
        var draw = ChrBlend.Read(mtd, "c1480_Ghost_FDP.mtd");
        check($"a DS3 ghost's outline comes from its material file ({draw.Ghost})",
            draw is { Blended: true, Ghost: { Start: 0.3f, Slope: 3f, Bloom: 0.7f } edge } && edge.Colour == new Vector3(3, 3, 4));

        // The knight as DS3 has it: two UV sets, the vertex colour's alpha 1 (the second layer), the drift in GX32 and GX33.
        var knight = new FLVER2();
        knight.Nodes.Add(new FLVER.Node { Name = "Master", ParentIndex = -1 });
        byte[] Floats(params float[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        knight.GXLists.Add([new FLVER2.GXItem("GX03", 100, Floats(1, 0, 0, 0)), new FLVER2.GXItem("GX32", 100, Floats(0.05f, 0.05f, 0)), new FLVER2.GXItem("GX33", 100, Floats(-0.07f, -0.07f, 0))]);
        FLVER2.Texture Tex(string slot, string name, float scale) => new(slot, $@"N:\FDP\data\Model\parts\tex\{name}.tif", new Vector2(scale), 0, 0, 0, 0, 0);
        knight.Materials.Add(new FLVER2.Material
        {
            Name = "P_Ghost", MTD = @"N:\FDP\data\Material\mtd\character\Special\c1480_Ghost_FDP.mtd", GXIndex = 0,
            Textures = [Tex("g_DiffuseTexture", "BD_Ghost_Scroll_1_a", 4), Tex("g_DiffuseTexture2", "BD_Ghost_Scroll_2_a", 8),
                Tex("g_EmissiveTexture", "BD_Ghost_Scroll_1_a", 4), Tex("g_EmissiveTexture2", "BD_Ghost_Scroll_2_a", 8)],
        });
        knight.BufferLayouts.Add(
        [
            new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 1),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1), new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0),
        ]);
        var mesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0], VertexBuffers = [new FLVER2.VertexBuffer(0)] };
        foreach (float x in new[] { 0f, 0.25f, 0.5f })
        {
            var vertex = new FLVER.Vertex();
            vertex.Positions.Add(new Vector3(x, 1, 2));
            vertex.Normals.Add(Vector3.UnitY);
            vertex.NormalWs.Add(127);
            vertex.Tangents.AddRange([new Vector4(0, 0, 1, -1), new Vector4(1, 0, 0, -1)]);
            vertex.BoneWeights[0] = 1;
            vertex.Colors.Add(new FLVER.VertexColor(1f, 1f, 0f, 1f));
            vertex.UVs.AddRange([new Vector3(0.1f, 0.2f, 0), new Vector3(x, 0.5f, 0)]);
            mesh.Vertices.Add(vertex);
        }
        mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2] });
        knight.Meshes.Add(mesh);
        var template = new FLVER2 { Nodes = [.. knight.Nodes] };
        template.Header.Version = 0x2001A;
        template.GXLists.Add([]);
        template.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml" });
        template.Meshes.Add(new FLVER2.Mesh { MaterialIndex = 0, Vertices = [new FLVER.Vertex()], FaceSets = [new FLVER2.FaceSet { Indices = [0, 0, 0] }] });
        var made = ChrModel.Convert(knight, template, 1480, 7129, plainMaterials: true, erNodes: true, textureArea: _ => 64,
            ds3Mtds: new Dictionary<string, ChrBlend.Ds3Draw> { ["c1480_ghost_fdp"] = draw }).Single();
        check($"a DS3 ghost goes on Elden Ring's ghost material with its second layer's smoke ({made.TemplateMatbin}: {made.Ghost})",
            ChrModel.Ghosts == 1 && made is { TemplateMatbin: ChrGhost.Matbin, BlendMode: 2, AlphaRef: 1, AlphaTest: false, Emissive: null }
            && made.Ghost is { Smoke: "BD_Ghost_Scroll_2_a", UvSet: 1 } look && look.Scale == new Vector2(8) && look.Drift == new Vector2(-0.07f));

        // Through the file: the smoke's UVs come first, one tangent, and the number the shader scales its noises by.
        var back = FLVER2.Read(knight.Write());
        var layout = back.BufferLayouts[back.Meshes[0].VertexBuffers.Single().LayoutIndex];
        check($"ghost meshes carry the vertices the ghost shader reads ({string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}:{m.Type}"))})",
            string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}:{m.Type}")) == "Position0:Float3 Normal0:UByte4 Tangent0:UByte4 BoneIndices0:UByte4 BoneWeights0:UByte4Norm VertexColor1:UByte4Norm UV0:Short4 UV1:UByte4Norm"
            && back.Meshes[0].Vertices.Zip([0f, 0.25f, 0.5f]).All(p => Vector3.Distance(p.First.UVs[0], new Vector3(p.Second, 0.5f, 0)) < 1e-3f
                && p.First.Tangents.Count == 1 && p.First.Colors is [{ R: 1f, G: 0f, B: 0f, A: 1f }])
            && back.Materials[0].Textures.Count == 4);

        // The smoke's alpha becomes the pattern's red; the colour is of no use.
        var pixels = Enumerable.Range(0, 8 * 8).SelectMany(i => new byte[] { 10, 20, 30, (byte)(i % 8 < 4 ? 0 : 200) }).ToArray();
        var tpf = new TPF { Platform = TPF.TPFPlatform.PC };
        tpf.Textures.Add(new TPF.Texture("BD_Ghost_Scroll_2_a", 5, 0, WeaponTextures.Encode(pixels, 8, 8, CompressionFormat.Bc3, 78), TPF.TPFPlatform.PC));
        var ghost = ChrModel.ConvertSurfaces(tpf, [made]).Single();
        var red = tpf.Textures.FirstOrDefault(t => t.Name == ghost.Ghost?.Smoke) is { } copy ? WeaponTextures.Decode(copy.Bytes).Pixels.Select(p => (int)p.r).ToArray() : [];
        check($"the ghost's pattern is its smoke's alpha ({ghost.Ghost?.Smoke}, {ghost.Ghost?.White}: {string.Join(" ", red.Distinct())})",
            red.Length == 64 && red.Select((r, i) => Math.Abs(r - (i % 8 < 4 ? 0 : 200))).Max() <= 3 && tpf.Textures.Any(t => t.Name == ghost.Ghost!.White));

        // C[c2050]_FC_Ghost's layout, then what Elden Ring's shader makes of the numbers, against DS3's.
        var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[c2050]_Ghost.spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c2050]_FC_Ghost.matxml" };
        const string own = "C_c2050__Ghost_snp_0_";
        void Param(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name, Type = type, Value = value, Key = ChrFlow.Key(name) });
        Param("g_BlendMode", MATBIN.ParamType.Int, 2);
        Param("g_AlphaRef", MATBIN.ParamType.Int2, new[] { 0, 0 });
        Param("g_GlowScale", MATBIN.ParamType.Float4, new[] { 1f, 1f, 1f, 0.2f });
        foreach (int n in new[] { 3, 4 })
            Param($"{own}bool_{n}", MATBIN.ParamType.Bool, false);
        Param(own + "color_1", MATBIN.ParamType.Float5, new[] { 0.67f, 0.84f, 1f, 1f, 0.5f });
        foreach (int n in new[] { 1, 17, 18, 19, 20, 22, 23, 24, 3, 4, 2 })
            Param($"{own}float_{n}", MATBIN.ParamType.Float, 0.5f);
        Param(own + "float2_4", MATBIN.ParamType.Float2, new[] { 0f, 0.003f });
        Param("group_3_CommonUV-UVParam", MATBIN.ParamType.Float2, new[] { 2f, 2f });
        foreach (var type in new[] { "3_AlbedoMap", "4_EmissiveMap", "6_AlbedoMap", "8_AlbedoMap" })
            bin.Samplers.Add(new MATBIN.Sampler { Type = $"C_c2050__Ghost_snp_Texture2D_{type}", Path = @"N:\GR\data\Model\parts\tex\own.tif", Unk14 = new Vector2(3), Key = ChrFlow.Key($"C_c2050__Ghost_snp_Texture2D_{type}") });
        ghost.Apply(bin);
        bin = MATBIN.Read(bin.Write());
        T Value<T>(string name) => (T)bin.Params.Single(p => p.Name == name).Value;
        float F(int n) => Value<float>($"{own}float_{n}");
        var colour = Value<float[]>(own + "color_1");
        double wrong = 0, spill = 0;
        for (int i = 0; i < 100; i++)
        {
            float facing = MathF.Sqrt(1 - MathF.Pow((i + 0.5f) / 100, 2)), smoke = i % 10 < 9 ? 0.02f : 0.32f;
            float rim = MathF.Pow(1 - Math.Clamp(facing - F(2), 0, 1), F(1)) * (F(22) - F(4)) + F(4), both = 0.5f + 0.5f * rim;
            float drawn = (smoke * F(24) + both) * colour[2] * colour[4] * (F(20) * smoke + both) / Maps.MapUnlitLight.Scale(null);
            float ds3 = smoke * 4 * Math.Clamp((1 - facing - 0.3f) * 3, 0, 1);
            wrong += Math.Abs(drawn - ds3) / 100;
            spill = Math.Max(spill, Math.Abs(both));
        }
        var samplers = string.Join(" ", bin.Samplers.Where(s => !s.Path.EndsWith("own.tif", StringComparison.Ordinal)).Select(s => $"{s.Type["C_c2050__Ghost_snp_Texture2D_".Length..]}={ItemText.Leaf(s.Path)}@{s.Unk14.X:0.##}"));
        check($"the ghost shader draws DS3's outline ({wrong:0.0000} off on average, {spill:0.0000} left in the alpha; {samplers})",
            wrong < 0.012 && spill < 0.003 && F(17) == 0 && F(18) == 0 && F(22) == F(3) && Value<bool>(own + "bool_3") && Value<bool>(own + "bool_4")
            && samplers == "4_EmissiveMap=c7129_ghost_white_m.tif@1 8_AlbedoMap=BD_Ghost_Scroll_2_ghost_m.tif@8"
            && Value<float[]>(own + "float2_4") is [-0.07f, -0.07f] && Value<float[]>("g_GlowScale") is [1f, 1f, 1f, 0.7f] && Value<int[]>("g_AlphaRef") is [1, 0]
            && Value<float[]>("group_3_CommonUV-UVParam") is [1f, 1f]);
    }
}
