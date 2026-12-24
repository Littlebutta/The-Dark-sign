using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrCrystal"/>, part of enemy-selftest: the Crystal Lizard's back on Elden Ring's crystal material.</summary>
internal static class ChrCrystalSelfTest
{
    // The model's 1 0.5 1, and its 1 1 0.5 at a brightness of 2, as light.
    private static readonly Vector3 Tint = new(1, 0.216f, 1), GlowLight = new(2, 2, 0.431f);

    public static void Run(Action<string, bool> check)
    {
        // The lizard's crystal as DS3 has it, its numbers in the GXMD item: tint, glow, how clear, how far the scene moves.
        byte[] Ints(params int[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        byte[] Floats(params float[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        var lizard = new FLVER2();
        lizard.Nodes.Add(new FLVER.Node { Name = "Master", ParentIndex = -1 });
        lizard.GXLists.Add([new FLVER2.GXItem("GXMD", 131, [.. Ints(4, 113, 11), .. Floats(1, 0.5f, 1, 1, 1), .. Ints(118, 11), .. Floats(1, 1, 0.5f, 1, 2), .. Ints(111, 1), .. Floats(0.8f), .. Ints(57, 1), .. Floats(-0.01f)])]);
        FLVER2.Texture Tex(string slot, string name) => new($"RecursiveCrystal_snp_Texture2D_{slot}", name.Length == 0 ? "" : $@"N:\FDP\data\Model\chr\c3100\tex\{name}.tif", Vector2.One, 0, 0, 0, 0, 0);
        lizard.Materials.Add(new FLVER2.Material
        {
            Name = "crystal", MTD = @"N:\FDP\data\Material\mtd\character\C[Crystal].mtd", GXIndex = 0,
            Textures = [Tex("2_AlbedoMap_0", "c3100_crystal_a"), Tex("1_ReflectanceMap_0", "c3100_crystal_r"), Tex("3_NormalMap_0", "c3100_crystal_n"),
                Tex("4_ShininessMap_0", ""), Tex("5_ShininessMap_0", "c3100_crystal_em")],
        });
        lizard.BufferLayouts.Add(
        [
            new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
            new(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0),
        ]);
        var mesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0], VertexBuffers = [new FLVER2.VertexBuffer(0)] };
        foreach (float x in new[] { 0f, 0.25f, 0.5f })
        {
            var vertex = new FLVER.Vertex();
            vertex.Positions.Add(new Vector3(x, 1, 2));
            vertex.Normals.Add(Vector3.UnitZ);
            vertex.NormalWs.Add(127);
            vertex.Tangents.Add(new Vector4(1, 0, 0, -1));
            vertex.BoneWeights[0] = 1;
            vertex.Colors.Add(new FLVER.VertexColor(1f, 1f, 0f, 1f));
            vertex.UVs.Add(new Vector3(x, 0.5f, 0));
            mesh.Vertices.Add(vertex);
        }
        mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2] });
        lizard.Meshes.Add(mesh);
        var template = new FLVER2 { Nodes = [.. lizard.Nodes] };
        template.Header.Version = 0x2001A;
        template.GXLists.Add([]);
        template.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml" });
        template.Meshes.Add(new FLVER2.Mesh { MaterialIndex = 0, Vertices = [new FLVER.Vertex()], FaceSets = [new FLVER2.FaceSet { Indices = [0, 0, 0] }] });
        var mtd = new MTD { ShaderPath = @"N:\FDP\data\Material\sat\OutputData\SPX\RecursiveCrystal.spx", Params = [] };
        mtd.Params.Add(new MTD.Param { Name = "g_BlendMode", Value = 0 });
        mtd.Params.Add(new MTD.Param { Name = "g_GlowScale", Value = new[] { 1f, 1f, 1f, 0.5f } });
        var made = ChrModel.Convert(lizard, template, 3100, 7130, plainMaterials: true, erNodes: true, textureArea: _ => 64,
            ds3Mtds: new Dictionary<string, ChrBlend.Ds3Draw> { ["c[crystal]"] = ChrBlend.Read(mtd, "C[Crystal].mtd") }).Single();
        check($"a DS3 crystal goes on Elden Ring's crystal material with its own numbers ({made.TemplateMatbin}: {made.Crystal})",
            ChrModel.Crystals == 1 && made is { TemplateMatbin: ChrCrystal.Matbin, BlendMode: 0, Emissive: null, Character: "c7130" }
            && made.Crystal is { Clear: 0.8f, Bend: -0.01f, Glow: "c7130_crystal_em", Bloom: 0.5f } look && Vector3.Distance(look.Tint, Tint) < 0.005f && Vector3.Distance(look.GlowColour, GlowLight) < 0.005f);

        // Through the file: a normal of +Z is read as (-1, -1): back along the tangent (+X) and along normal x tangent x -1 (-Y).
        var back = FLVER2.Read(lizard.Write());
        var layout = back.BufferLayouts[back.Meshes[0].VertexBuffers.Single().LayoutIndex];
        var turned = back.Meshes[0].Vertices[0];
        var side = new Vector3(turned.Tangents[0].X, turned.Tangents[0].Y, turned.Tangents[0].Z);
        check($"crystal meshes carry the vertices the crystal shader reads, with DS3's glancing normals ({string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}:{m.Type}"))}; {turned.Normal}, {side})",
            string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}:{m.Type}")) == "Position0:Float3 Normal0:UByte4 Tangent0:UByte4 BoneIndices0:UByte4 BoneWeights0:UByte4Norm VertexColor0:UByte4Norm VertexColor1:UByte4Norm UV0:Short4"
            && Vector3.Distance(turned.Normal, new Vector3(-1, 1, 0) / MathF.Sqrt(2)) < 0.02f && Vector3.Distance(side, Vector3.UnitZ) < 0.02f
            && turned.Colors is [{ R: 1f, G: 1f, B: 1f, A: 1f }, { R: 1f, G: 0f, B: 0f, A: 1f }]
            && back.Meshes[0].Vertices.Zip([0f, 0.25f, 0.5f]).All(p => Vector3.Distance(p.First.UVs[0], new Vector3(p.Second, 0.5f, 0)) < 1e-3f));

        // The colour's alpha is how clear it is; the gloss is the same everywhere.
        TPF.Texture Map(string name, Func<int, byte[]> pixel) => new(name, 5, 0,
            WeaponTextures.Encode([.. Enumerable.Range(0, 64).SelectMany(pixel)], 8, 8, CompressionFormat.Bc3, 77), TPF.TPFPlatform.PC);
        var tpf = new TPF { Platform = TPF.TPFPlatform.PC };
        tpf.Textures.Add(Map("c7130_crystal_a", i => [100, 100, 100, (byte)(i % 8 < 4 ? 40 : 200)]));
        tpf.Textures.Add(Map("c7130_crystal_r", _ => [160, 160, 160, 255]));
        tpf.Textures.Add(new TPF.Texture("c7130_crystal_n", 102, 0, WeaponTextures.Encode([.. Enumerable.Range(0, 64).SelectMany(i => new byte[] { 128, 128, (byte)(i % 8 < 4 ? 20 : 230), 255 })], 8, 8, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC));
        tpf.Textures.Add(Map("c7130_crystal_em", _ => [35, 52, 58, 255]));
        var crystal = ChrModel.ConvertSurfaces(tpf, [made]).Single();
        int[] Channel(string? name, Func<ColorRgba32, byte> of) => tpf.Textures.FirstOrDefault(t => t.Name == name) is { } held ? [.. WeaponTextures.Decode(held.Bytes).Pixels.Select(p => (int)of(p))] : [];
        var clear = Channel(crystal.Crystal?.ClearMap, p => p.r);
        var gloss = Channel(crystal.Crystal?.Normal, p => p.b);
        check($"a crystal's clearness is its colour map's alpha, its gloss even ({crystal.Crystal?.ClearMap}: {string.Join(" ", clear.Distinct())}; {crystal.Crystal?.Normal}: {string.Join(" ", gloss.Distinct())})",
            clear.Length == 64 && clear.Select((r, i) => Math.Abs(r - (i % 8 < 4 ? 40 : 200))).Max() <= 3 && gloss.Length == 64 && gloss.All(b => Math.Abs(b - 128) <= 2));

        // C[c2110]_MedalCrystal's layout, then what Elden Ring's shader makes of the numbers, against DS3's.
        var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[Crystal]_Glow.spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c2110]_MedalCrystal.matxml" };
        const string own = "C_Crystal__Glow_snp_0_", slot = "C_Crystal__Glow_snp_Texture2D_";
        void Param(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name, Type = type, Value = value, Key = ChrFlow.Key(name) });
        Param("g_BlendMode", MATBIN.ParamType.Int, 0);
        Param("g_GlowScale", MATBIN.ParamType.Float4, new[] { 1f, 1f, 1f, 0.2f });
        foreach (int n in new[] { 2, 3, 5 })
            Param($"{own}color_{n}", MATBIN.ParamType.Float5, new[] { 0.67f, 0.84f, 1f, 1f, 3f });
        foreach (int n in new[] { 0, 1, 12, 19, 20, 6, 7, 8, 13, 3, 5, 4, 2 })
            Param($"{own}float_{n}", MATBIN.ParamType.Float, 0.7f);
        foreach (var type in new[] { "0_Mask1Map", "1_AlbedoMap", "2__DistortionDepth", "3_Mask1Map", "4_EmissiveMap", "5_AlbedoMap", "7_NormalMap", "6_MetallicMap" })
            bin.Samplers.Add(new MATBIN.Sampler { Type = slot + type, Path = @"N:\GR\data\Model\parts\tex\own.tif", Unk14 = new Vector2(3), Key = ChrFlow.Key(slot + type) });
        crystal.Apply(bin);
        bin = MATBIN.Read(bin.Write());
        T Value<T>(string name) => (T)bin.Params.Single(p => p.Name == name).Value;
        float F(int n) => Value<float>($"{own}float_{n}");
        Vector3 Colour(int n) => ChrColour.Drawn(Value<float[]>($"{own}color_{n}"));
        float ShowsThrough(float mask, float facing) => Math.Clamp(F(6) * mask + F(20) + MathF.Pow(1 - Math.Clamp(facing - F(13), 0, 1), F(12)) * (F(19) - F(20)), 0, 1);
        var glow = Colour(3) / Maps.MapUnlitLight.Scale(null);
        var samplers = string.Join(" ", bin.Samplers.Where(s => !s.Path.EndsWith("own.tif", StringComparison.Ordinal)).Select(s => $"{s.Type[slot.Length..]}={ItemText.Leaf(s.Path)}"));
        check($"the crystal shader shows the scene, the tint and the glow as DS3's does ({ShowsThrough(0.5f, 0.2f):0.00}, {Colour(5) * 4.55f}, {glow}; {samplers})",
            new[] { 0.1f, 0.5f, 1f }.All(facing => Math.Abs(ShowsThrough(0.5f, facing) - 0.4f) < 1e-4f) && F(7) == -0.01f && F(0) == 0 && Colour(2) == Vector3.Zero
            && Vector3.Distance(Colour(5) * 4.55f, Tint) < 0.005f && Vector3.Distance(glow, GlowLight) < 0.005f && Value<float[]>($"{own}color_3")[..4].All(v => v is >= 0 and <= 1)
            && Value<float[]>("g_GlowScale") is [1f, 1f, 1f, 0.5f] && Math.Abs(128 / 255f + F(4) - Ds3Surface.Gloss(0.5f)) < 1e-4f
            && samplers.Contains("1_AlbedoMap=c7130_white_m.tif") && samplers.Contains("3_Mask1Map=c7130_crystal_clear_m.tif") && samplers.Contains("4_EmissiveMap=c7130_crystal_em.tif")
            && samplers.Contains("5_AlbedoMap=c7130_crystal_a.tif") && samplers.Contains("6_MetallicMap=c7130_crystal_m.tif") && samplers.Contains("7_NormalMap=c7130_crystal_crystal_n.tif"));
    }
}
