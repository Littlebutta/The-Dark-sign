using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrFlow"/>, part of enemy-selftest: the flowing goo's numbers, bulge and material.</summary>
internal static class ChrFlowSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        // Gundyr's goo as DS3 has it: C[FlowVertexOffset] with its GXMD numbers, colour tiled 35 x 15.
        FLVER2 Goo(string mtd)
        {
            var model = new FLVER2();
            foreach (var (name, parent) in new[] { ("Master", -1), ("Pelvis", 0) })
                model.Nodes.Add(new FLVER.Node { Name = name, ParentIndex = (short)parent });
            var numbers = new List<byte>(BitConverter.GetBytes(4));
            foreach (var (id, value) in new[] { (17, -0.15f), (104, 1.5f), (45, 0.25f), (38, 0.75f) })
                numbers.AddRange([.. BitConverter.GetBytes(id), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(value)]);
            model.GXLists.Add([new FLVER2.GXItem("GXMD", 125, [.. numbers])]);
            FLVER2.Texture Tex(string slot, string name, float u, float v) =>
                new($"FlowmapVertexOffset_snp_Texture2D_{slot}", $@"N:\FDP\data\Model\chr\c5110\tex\{name}.tif", new Vector2(u, v), 0, 0, 0, 0, 0);
            model.Materials.Add(new FLVER2.Material
            {
                Name = "#01#goo", MTD = $@"N:\FDP\data\Material\mtd\character\{mtd}.mtd", GXIndex = 0,
                Textures = [Tex("6_AlbedoMap_0", "c5110_goo_a", 35, 15), Tex("5_DisplacementMap_0", "c5110_goo_h", 2, 2),
                    Tex("4_FlowMap_0", "c5110_goo_v", 1, 1), Tex("3_NormalMap_0", "c5110_goo_n", 35, 15)],
            });
            var mesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0, 1] };
            foreach (float mask in new[] { 0f, 0.2f, 1f })
            {
                var vertex = new FLVER.Vertex();
                vertex.Positions.Add(new Vector3(mask, 1, 2));
                vertex.Normals.Add(new Vector3(0, 2, 0));
                vertex.NormalWs.Add(127);
                vertex.BoneWeights[0] = 1;
                vertex.UVs.Add(new Vector3(0.3f, 0.6f, 0));
                vertex.UVs.Add(new Vector3(mask, mask, mask));
                mesh.Vertices.Add(vertex);
            }
            mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2] });
            model.Meshes.Add(mesh);
            return model;
        }

        var white = WeaponTextures.Encode(Enumerable.Repeat((byte)255, 4 * 4 * 4).ToArray(), 4, 4, CompressionFormat.Bc1, 71);
        var goo = Goo("C[FlowVertexOffset]");
        var plainGoo = Goo("C[ARSN]");
        int bulged = ChrFlow.Bulge(goo, name => name == "c5110_goo_h" ? white : null);
        check($"flowing goo is pushed out along its normals by height map x mask x the model's own height; other materials stay ({string.Join(" ", goo.Meshes[0].Vertices.Select(v => v.Position.Y))})",
            bulged == 1 && ChrFlow.Bulge(plainGoo, _ => white) == 0
            && goo.Meshes[0].Vertices.Zip([1f, 1.3f, 2.5f]).All(p => MathF.Abs(p.First.Position.Y - p.Second) < 0.01f)
            && plainGoo.Meshes[0].Vertices.All(v => v.Position.Y == 1f));

        var template = Goo("C[c3060]_Body");
        template.Header.Version = 0x2001A;
        var made = ChrModel.Convert(goo, template, 5110, 7096, plainMaterials: true, erNodes: true).Single();
        int flowing = ChrModel.Flowing;
        var plainMade = ChrModel.Convert(plainGoo, template, 5110, 7096, plainMaterials: true, erNodes: true).Single();
        check($"flowing goo keeps DS3's flow map, strength and speed on Elden Ring's four samplers; a plain material has no flow ({made.Flow})",
            made.Flow is { Vector: "c7096_goo_v", Strength: 0.75f, Speed: 0.25f } && flowing == 1 && ChrModel.Flowing == 0 && plainMade.Flow is null
            && goo.Materials[0].Textures.Select(t => (t.ParamName, t.TilingScale)).SequenceEqual([(ChrFlow.Vector, Vector2.One),
                (ChrFlow.Albedo, new Vector2(35, 15)), (ChrFlow.Metallic, new Vector2(35, 15)), (ChrFlow.Normal, new Vector2(35, 15))]));

        // C[c3250]_Horse_Body's layout: the plain shader's three samplers and three numbers.
        var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[AMSN].spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3250]_Horse_Body.matxml" };
        void Param(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name, Type = type, Value = value, Key = ChrFlow.Key(name) });
        Param("C_AMSN__snp_0_color_0", MATBIN.ParamType.Float5, new[] { 0.5f, 0.5f, 0.5f, 1f, 1f });
        Param("C_AMSN__snp_0_float_0", MATBIN.ParamType.Float, 1f);
        Param("C_AMSN__snp_0_float_1", MATBIN.ParamType.Float, 1f);
        Param("group_1_CommonUV-UVParam", MATBIN.ParamType.Float2, new[] { 1f, 1f });
        foreach (var type in new[] { ChrModel.PlainAlbedo, ChrModel.PlainMetallic, ChrModel.PlainNormal })
            bin.Samplers.Add(new MATBIN.Sampler { Type = type, Path = "", Key = ChrFlow.Key(type) });
        var keys = bin.Params.Select(p => p.Key).Append(bin.Samplers[0].Key).ToArray();
        check("material keys are Elden Ring's own (C[c2100]_BD_Chain's file)", keys.SequenceEqual([0x9FF6077Du, 0x9FB60774u, 0x9FB80775u, 0xE4FA08FAu, 0xC2F70C8Bu]));

        made.Apply(bin);
        var back = MATBIN.Read(bin.Write());
        float Number(string name) => back.Params.Single(p => p.Name == $"C_AMSN__Flow_snp_0_float_{name}").Value is float f ? f : float.NaN;
        check($"the flowing material names Elden Ring's flow shader, its samplers and numbers, with no plain name left ({string.Join(" ", back.Samplers.Select(s => $"{s.Type}={ItemText.Leaf(s.Path)}"))})",
            back.ShaderPath.EndsWith(@"\C[AMSN]_Flow.spx", StringComparison.Ordinal)
            && back.Samplers.Select(s => s.Type).ToHashSet().SetEquals([ChrFlow.Vector, ChrFlow.Albedo, ChrFlow.Metallic, ChrFlow.Normal])
            && back.Samplers.All(s => s.Key == ChrFlow.Key(s.Type)) && back.Params.All(p => p.Key == ChrFlow.Key(p.Name))
            && back.Samplers.Single(s => s.Type == ChrFlow.Vector) is { Path: var flowPath, Unk14: var flowScale } && ItemText.Leaf(flowPath) == "c7096_goo_v.tif"
            && MathF.Abs(flowScale.X * 35 - 1) < 1e-4f && MathF.Abs(flowScale.Y * 15 - 1) < 1e-4f
            && ItemText.Leaf(back.Samplers.Single(s => s.Type == ChrFlow.Albedo).Path) == "c7096_goo_a.tif"
            && Number("0") == 0f && Number("1") == 0.75f && Number("2") == 0.25f
            && back.Params.Single(p => p.Name == "group_1_CommonUV-UVParam").Value is float[] and [35f, 15f]
            && !back.Params.Any(p => p.Name.Contains("AMSN__snp", StringComparison.Ordinal)));
    }
}
