using System.Numerics;
using BCnEncoder.Shared;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ChrVeil"/>, part of enemy-selftest: Yorshka's, the Dancer's, the Murkman Spirits' and an armour's veils by what each Elden Ring shader makes of them.</summary>
internal static class ChrVeilSelfTest
{
    // Each veil's slot prefix, blend mode, edge colour, power and summand (from their models), and its map here.
    private static readonly (string Name, string Slots, int Blend, float[] Edge, float Power, float Bias, byte[] Map, ChrVeil.Kind Kind, string Matbin)[] Veils =
    [
        ("Yorshka", "Veill_snp_", 2, [1, 0.99f, 0.98f, 1, 1], 1, 0.85f, [205, 203, 200, 112], ChrVeil.Kind.Lit, "C[c2030]_BD_Pattern"),
        ("Jailer", "Veill_snp_", 2, [1, 1, 0.995f, 1, 1], 0.65f, 1, [150, 145, 140, 200], ChrVeil.Kind.Lit, "C[c2030]_BD_Pattern"),
        ("Dancer", "Veill_NoLight_snp_", 2, [0.824f, 0.745f, 0.784f, 1, 3], 0.45f, 0.7f, [120, 110, 130, 128], ChrVeil.Kind.Unlit, ChrCrystal.Matbin),
        ("Murkman Spirit", "Veill_NoLight_snp_", 3, [0.5f, 0.75f, 1, 1, 20], 0.3f, 0.3f, [0, 0, 0, 255], ChrVeil.Kind.Shadow, ChrGhost.Matbin),
        ("Armour", "SAT_Equip_Veill_snp_", 2, [0.7f, 0.8f, 0.9f, 1, 1], 0.65f, 0.4f, [140, 130, 150, 128], ChrVeil.Kind.Lit, "C[c2030]_BD_Pattern"),
    ];

    public static void Run(Action<string, bool> check)
    {
        // The veils as DS3 has them: no vertex colour, the cloth's vertices in two buffers, their numbers in the GXMD item.
        static byte[] Floats(params float[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        static byte[] Ints(params int[] values) => [.. values.SelectMany(BitConverter.GetBytes)];
        var model = new FLVER2();
        model.Nodes.Add(new FLVER.Node { Name = "Master", ParentIndex = -1 });
        model.BufferLayouts.Add(
        [
            new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0),
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0),
        ]);
        model.BufferLayouts.Add([new(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0)]);
        var textures = new TPF { Platform = TPF.TPFPlatform.PC };
        var draws = new Dictionary<string, ChrBlend.Ds3Draw>();
        for (int i = 0; i < Veils.Length; i++)
        {
            var v = Veils[i];
            // The armour's shader has its own numbers and slots.
            bool armour = v.Slots.StartsWith("SAT_Equip", StringComparison.Ordinal);
            var (edge, power, bias) = armour ? (333, 336, 334) : (91, 48, 49);
            model.GXLists.Add([new FLVER2.GXItem("GXMD", 131, [.. Ints(3, edge, 11), .. Floats(v.Edge), .. Ints(power, 1), .. Floats(v.Power), .. Ints(bias, 1), .. Floats(v.Bias)])]);
            FLVER2.Texture Tex(string slot, string ending) => new($"{v.Slots}Texture2D_{slot}", $@"N:\FDP\data\Model\chr\c7132\tex\c7132_{i}_{ending}.tif", Vector2.One, 0, 0, 0, 0, 0);
            model.Materials.Add(new FLVER2.Material
            {
                Name = $"#0{i}#", MTD = $@"N:\FDP\data\Material\mtd\character\c7132_{i}[Veil].mtd", GXIndex = i,
                Textures = armour ? [Tex("5_AlbedoMap_0", "a"), Tex("4_NormalMap_0", "n")] : v.Kind == ChrVeil.Kind.Lit ? [Tex("2_AlbedoMap_0", "a"), Tex("1_NormalMap_0", "n")] : [Tex("2_AlbedoMap_0", "a")],
            });
            draws[ChrBlend.Key(model.Materials[i].MTD)] = new(v.Blend, 0);
            var mesh = new FLVER2.Mesh { MaterialIndex = i, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0], VertexBuffers = [new FLVER2.VertexBuffer(0), new FLVER2.VertexBuffer(1)] };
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
            // Half of the map as it is, half a little darker, as even as the real ones.
            textures.Textures.Add(new TPF.Texture($"c7132_{i}_a", 102, 0, WeaponTextures.Encode(
                [.. Enumerable.Range(0, 256).SelectMany(p => p < 128 ? v.Map : [(byte)(v.Map[0] * 9 / 10), (byte)(v.Map[1] * 9 / 10), (byte)(v.Map[2] * 9 / 10), v.Map[3]])], 16, 16, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC));
        }
        var template = new FLVER2 { Nodes = [.. model.Nodes] };
        template.Header.Version = 0x2001A;
        template.GXLists.Add([]);
        template.Materials.Add(new FLVER2.Material { Name = "body", MTD = @"N:\GR\data\Material\mtd\Chr\matxml\C[c3060]_Body.matxml" });
        template.Meshes.Add(new FLVER2.Mesh { MaterialIndex = 0, Vertices = [new FLVER.Vertex()], FaceSets = [new FLVER2.FaceSet { Indices = [0, 0, 0] }] });
        var made = ChrModel.ConvertSurfaces(textures, ChrModel.Convert(model, template, 2170, 7132, plainMaterials: true, erNodes: true, textureArea: _ => 256, ds3Mtds: draws));
        var back = FLVER2.Read(model.Write());
        string Colours(FLVER2.Mesh mesh) => string.Join("+", back.BufferLayouts[mesh.VertexBuffers.Single().LayoutIndex].Where(l => l.Semantic == FLVER.LayoutSemantic.VertexColor).Select(l => l.Index));
        check($"DS3's veils go on the Elden Ring shaders that mix in an edge colour ({string.Join("; ", made.Select(m => $"{m.TemplateMatbin} {m.Veil?.Kind} {m.Veil?.Rim}"))}; vertex colours {string.Join(" ", back.Meshes.Select(Colours))})",
            ChrModel.Veiled == Veils.Length && made.Select(m => (m.TemplateMatbin, m.Veil?.Kind, m.BlendMode)).SequenceEqual(Veils.Select(v => (v.Matbin, (ChrVeil.Kind?)v.Kind, 2)))
            && back.Meshes.Select(Colours).SequenceEqual(["1", "1", "0+1", "1", "1"]) && back.Meshes.All(mesh => mesh.Vertices.All(x => x.UVs[0].Y == 0.5f)));

        // The spirits darken red, green and blue each from an angle of its own, which one alpha can only follow in the middle.
        for (int i = 0; i < Veils.Length; i++)
        {
            var bin = Vanilla(Veils[i].Kind);
            made[i].Apply(bin);
            bin = MATBIN.Read(bin.Write());
            var (off, text) = Compare(bin, made[i], textures, Veils[i]);
            check($"a DS3 veil in Elden Ring's shader, against DS3's formula ({Veils[i].Name}): {off:0.000} off at most ({text})", off < Veils[i].Kind switch { ChrVeil.Kind.Lit => 0.035f, ChrVeil.Kind.Unlit => 0.06f, _ => 0.08f });
        }
    }

    // What the shader draws from the front to the outline, against DS3's colour (the Murkman Spirits: what it lets through).
    private static (float Off, string Text) Compare(MATBIN bin, ChrMaterial material, TPF textures, (string Name, string Slots, int Blend, float[] Edge, float Power, float Bias, byte[] Map, ChrVeil.Kind Kind, string Matbin) veil)
    {
        var prefix = bin.Samplers[0].Type[..bin.Samplers[0].Type.IndexOf("Texture2D_", StringComparison.Ordinal)];
        float F(int n) => (float)bin.Params.Single(p => p.Name == $"{prefix}0_float_{n}").Value;
        Vector3 Colour(int n) => (float[])bin.Params.Single(p => p.Name == $"{prefix}0_color_{n}").Value is var c ? ChrColour.Drawn(c) : default;
        Vector3 Map(string type) => Ds3Surface.Decode(textures.Textures.First(t => t.Name == Path.GetFileNameWithoutExtension(ItemText.Leaf(bin.Samplers.Single(s => s.Type == $"{prefix}Texture2D_{type}").Path))).Bytes).Pixels[0] is var p
            ? new(Ds3Surface.ToLinear(p.r / 255f), Ds3Surface.ToLinear(p.g / 255f), Ds3Surface.ToLinear(p.b / 255f)) : default;
        float Rise(float facing, float from, float power) => MathF.Pow(1 - Math.Clamp(facing - from, 0, 1), power);

        var map = new Vector3(Ds3Surface.ToLinear(veil.Map[0] / 255f), Ds3Surface.ToLinear(veil.Map[1] / 255f), Ds3Surface.ToLinear(veil.Map[2] / 255f));
        var edge = MaterialColours.OfGxmd(new Vector3(veil.Edge[0], veil.Edge[1], veil.Edge[2])) * veil.Edge[4];
        float worst = 0;
        List<string> text = [];
        foreach (float facing in new[] { 0.95f, 0.8f, 0.6f, 0.4f, 0.2f, 0.05f })
        {
            float share = MathF.Pow(facing + veil.Bias, veil.Power);
            var ds3 = Vector3.Clamp(map * share + edge * (1 - share), Vector3.Zero, Vector3.One);
            Vector3 er;
            switch (veil.Kind)
            {
                case ChrVeil.Kind.Lit:
                    var cloth = Map("1_AlbedoMap") * 4.55f * Colour(0) * Map("7_AlbedoMap");
                    er = Vector3.Clamp(cloth + F(25) * (Colour(6) * Map("2_AlbedoMap") - cloth) * Rise(facing, F(23), F(24)), Vector3.Zero, Vector3.One);
                    break;
                case ChrVeil.Kind.Unlit:
                    er = (Map("4_EmissiveMap") * Colour(3) + Colour(2) * Rise(facing, F(5), F(8))) / Maps.MapUnlitLight.Scale(null);
                    break;
                default:
                    er = new Vector3(1 - Math.Clamp(0.5f + 0.5f * (F(4) + (F(3) - F(4)) * Rise(facing, F(2), F(1))), 0, 1));
                    ds3 = new Vector3(Vector3.Dot(ds3, new Vector3(0.2126f, 0.7152f, 0.0722f)));
                    break;
            }
            var off = Vector3.Abs(er - ds3);
            worst = MathF.Max(worst, MathF.Max(off.X, MathF.Max(off.Y, off.Z)));
            text.Add($"{facing:0.00}: {er.Y:0.00} for {ds3.Y:0.00}");
        }
        return (worst, string.Join(", ", text));
    }

    // The parts of the three vanilla materials the veils set.
    private static MATBIN Vanilla(ChrVeil.Kind kind)
    {
        var (shader, prefix, maps, colours, numbers) = kind switch
        {
            ChrVeil.Kind.Lit => ("C[c2030]_Fabric", "C_c2030__Fabric_snp_", "2_AlbedoMap 7_AlbedoMap 0_NormalMap 1_AlbedoMap 13_MetallicMap 3_MetallicMap 6_NormalMap 8_AlbedoMap", new[] { 0, 6 }, new[] { 0, 2, 10, 20, 21, 23, 24, 25 }),
            ChrVeil.Kind.Unlit => ("C[Crystal]_Glow", "C_Crystal__Glow_snp_", "0_Mask1Map 1_AlbedoMap 2__DistortionDepth 3_Mask1Map 4_EmissiveMap 5_AlbedoMap 7_NormalMap 6_MetallicMap", [2, 3, 5], [0, 3, 4, 5, 6, 7, 8, 19, 20]),
            _ => ("C[c2050]_Ghost", "C_c2050__Ghost_snp_", "3_AlbedoMap 4_EmissiveMap 6_AlbedoMap 8_AlbedoMap", [1], [1, 2, 3, 4, 17, 18, 20, 22]),
        };
        var bin = new MATBIN { ShaderPath = $@"N:\GR\data\Material\sat\OutputData\SPX\{shader}.spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c2030]_BD_Pattern.matxml" };
        void Param(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name, Type = type, Value = value, Key = ChrFlow.Key(name) });
        Param("g_BlendMode", MATBIN.ParamType.Int, 0);
        Param("GXFT_SATStaticSwitch", MATBIN.ParamType.Int, 5);
        foreach (int n in colours)
            Param($"{prefix}0_color_{n}", MATBIN.ParamType.Float5, new[] { 0.7f, 0.6f, 0.5f, 1f, 2f });
        foreach (int n in numbers)
            Param($"{prefix}0_float_{n}", MATBIN.ParamType.Float, 0.3f);
        foreach (var map in maps.Split(' '))
            bin.Samplers.Add(new MATBIN.Sampler { Type = $"{prefix}Texture2D_{map}", Path = @"N:\GR\data\Model\parts\tex\own.tif", Unk14 = new Vector2(3), Key = ChrFlow.Key($"{prefix}Texture2D_{map}") });
        return bin;
    }
}
