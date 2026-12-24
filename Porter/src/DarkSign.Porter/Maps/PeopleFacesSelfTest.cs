using System.Numerics;
using BCnEncoder.Shared;
using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Checks for <see cref="PeopleFaces"/>, <see cref="ChrHair"/> and <see cref="HeadFit"/>, part of enemy-selftest: a DS3 person's colours, hidden parts, rows and beard on Elden Ring.</summary>
internal static class PeopleFacesSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        Colours(check);
        Rows(check);
        Beard(check);
    }

    // What each game's shader makes of its own byte.
    private static void Colours(Action<string, bool> check)
    {
        static float Er(byte b, float low, float high) => MathF.Pow(low + (high - low) * b / 255, 2.2f);
        var bytes = Enumerable.Range(0, 256).Select(b => (byte)b).ToArray();
        // The faces of DS3's people have 100 to 178.
        float skin = bytes[100..179].Max(b => MathF.Abs(0.85f * Er(PeopleFaces.Skin(b), 0.1f, 0.9f) - MathF.Pow(0.328f + (2f * b / 255 - 1), 2)));
        float hair = bytes.Max(b => MathF.Abs(ChrHair.Brighter * Er(PeopleFaces.Hair(b), 0, 0.8f) - MathF.Pow(0.098f + 0.784f * b / 255, 2)));
        check($"DS3's skin and hair colours come out the same on Elden Ring ({skin:0.0000} and {hair:0.0000} off at most; skin 145, 130, 120 as {PeopleFaces.Skin(145)}, {PeopleFaces.Skin(130)}, {PeopleFaces.Skin(120)})",
            skin < 0.005f && hair < 0.012f && (PeopleFaces.Skin(145), PeopleFaces.Skin(130), PeopleFaces.Skin(120)) == (139, 99, 72));
        check($"a DS3 eye: brighter with its colour, a blind one's cloud pale ({PeopleFaces.Iris(1, 60, 0)}, {PeopleFaces.Iris(1, 200, 0)}, {PeopleFaces.Iris(3, 128, 0)}, {PeopleFaces.Iris(3, 128, 2)}, dark {PeopleFaces.Iris(6, 128, 0)})",
            PeopleFaces.Iris(1, 60, 0) < PeopleFaces.Iris(1, 200, 0) && PeopleFaces.Iris(3, 128, 0) > PeopleFaces.Iris(3, 128, 2) && PeopleFaces.Iris(3, 128, 2) > PeopleFaces.Iris(1, 128, 2)
            && PeopleFaces.Iris(6, 128, 0) < PeopleFaces.Iris(1, 128, 0) && PeopleFaces.Blind(5) && !PeopleFaces.Blind(6));
    }

    private static void Rows(Action<string, bool> check)
    {
        // Two people with one face, one with another: hair 4 and 11, one with a beard, one blind, Gael's head 3.
        static byte[] Face(byte head, byte eye, byte hair, byte beard)
        {
            var row = new byte[PeopleFaces.RowSize];
            (row[0], row[1], row[2], row[3], row[4], row[8], row[12], row[16], row[20], row[24]) = (head, 145, 130, 120, hair, eye, eye, 1, 2, beard);
            for (int i = 40; i < PeopleFaces.RowSize; i++)
                row[i] = (byte)i;
            return row;
        }
        var faces = new PeopleFaces();
        faces.Add(25100, new(110, "Hawkwood", Face(1, 1, 4, 1)));
        faces.Add(25101, new(110, "Hawkwood", Face(1, 1, 4, 1)));
        faces.Add(26000, new(120, "Gael", Face(3, 4, 11, 0)));
        faces.Number(path => path.Contains("hr_a_0200") || path.Contains("hr_a_0202"));
        check($"DS3 hairs, eyebrows and beards get numbers Elden Ring has no file for ({string.Join(", ", faces.Parts.Select(p => $"{p.Key.Kind} {p.Key.Ds3} as {p.Value}"))})",
            faces.Faces.Count == 2 && faces.Notes.Count == 0 && faces.Parts[("hair", 4)] == 201 && faces.Parts[("hair", 11)] == 203 && faces.Parts[("eyebrows", 1)] == 200 && faces.Parts[("beard", 1)] == 200
            && faces.Parts.Count == 4 && PeopleFaces.PartPath(PeopleFaces.Kinds[2], 200, true) == "/parts/fg_a_3200_l.partsbnd.dcx" && faces.FaceOf(25101) == PeopleFaces.FaceBase + 110 && faces.FaceOf(1) is null);

        var gael = PeopleFaces.Fields(faces.Faces[120].Row, new HashSet<int> { 0, 1, 2, 110 }, (kind, number) => faces.Parts[(kind, number)]).ToList();
        int Get(string field) => gael.Single(f => f.Field == field).Value;
        check($"a DS3 face's fields: each once, its sliders as they are ({gael.Count} fields, head {Get("face_partsId")}, hair {Get("hair_partsId")}, beard {Get("beard_partsId")})",
            gael.Select(f => f.Field).Distinct().Count() == gael.Count && gael.All(f => f.Value is >= 0 and <= 255) && Get("face_partsId") == 2 && Get("hair_partsId") == 203 && Get("beard_partsId") == 0
            && Get("eyebrow_partsId") == 200 && Get("eyeL_cataract") == 255 && Get("chrBodyScaleHead") == 40 && Get("chrBodyScaleLLeg") == 46 && Get("age") == 47 && Get("gender") == 48 && Get("caricatureTexture") == 50
            && Get("faceGeoData00") == 51 && Get("faceGeoData60") == 111 && Get("faceTexData00") == 112 && Get("faceTexData35") == 147 && Get("faceGeoAsymData00") == 148 && Get("faceGeoAsymData25") == 173);

        // The rows: a face row beside a vanilla one, a helm with DS3's flags, no helm at all.
        PARAM Table(string type, IEnumerable<string> fields, params int[] ids)
        {
            var def = new PARAMDEF { ParamType = type, Fields = [] };
            foreach (var field in fields)
                def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, field));
            var table = new PARAM { ParamType = type, Rows = [] };
            table.ApplyParamdef(def);
            table.Rows = [.. ids.Select(id => new PARAM.Row(id, $"row {id}", def))];
            return table;
        }
        var faceParam = Table("FACE_PARAM_ST", gael.Select(f => f.Field), 0, 23000, 2_024_510);
        var report = faces.WriteParams(faceParam);
        check($"a FaceParam row for each DS3 face ({report}; {string.Join(" | ", faces.Notes)})",
            faces.Notes.Count == 0 && faceParam.Rows.Count == 5 && faceParam[PeopleFaces.FaceBase + 110] is { } hawkwood && PeopleArmour.Cell(hawkwood, "skin_color_R") == 139
            // Nothing has been converted here, so no part is named that the game wouldn't find.
            && PeopleArmour.Cell(hawkwood, "hair_partsId") == 0 && faceParam.Rows.Select(r => r.ID).SequenceEqual(faceParam.Rows.Select(r => r.ID).Order()));

        const int helm = 26_500_000;
        var protector = Table("EQUIP_PARAM_PROTECTOR_ST", Enumerable.Range(0, 96).Select(i => $"invisibleFlag_SexVer{i:D2}"), PeopleFaces.ErBareHead, PeopleArmour.ProtectorBase + helm);
        PeopleArmour.SetCell(protector[PeopleArmour.ProtectorBase + helm]!, "invisibleFlag_SexVer02", 0);
        PeopleArmour.SetCell(protector[PeopleArmour.ProtectorBase + helm]!, "invisibleFlag_SexVer32", 1);
        byte[] Hiding(params int[] pieces) => [.. Enumerable.Range(0, 96).Select(i => (byte)(pieces.Contains(i) ? 1 : 0))];
        faces.Hides(helm, Hiding(1, 60, 66, 69));
        faces.Hides(PeopleFaces.Ds3BareHead, Hiding(61, 62, 63, 65, 67));
        string Hidden(int? row) => row is null ? "no row" : string.Join(" ", Enumerable.Range(0, 96).Where(i => PeopleArmour.Cell(protector[row.Value]!, $"invisibleFlag_SexVer{i:D2}") == 1));
        var (closed, bare) = (faces.HeadRow(protector, helm), faces.HeadRow(protector, 0));
        check($"a DS3 helm hides DS3's pieces under their Elden Ring numbers, its jaw flag both halves of Elden Ring's (helm: {Hidden(closed)}; bare head: {Hidden(bare)})",
            closed == PeopleArmour.ProtectorBase + helm + PeopleFaces.HeadRowStep && faces.HeadRow(protector, helm) == closed && protector.Rows.Count == 4 && faces.HeadRow(protector, 5) is null
            && Hidden(closed) == "1 2 32 60 74 78 80" && Hidden(bare) == "61 62 63 65 75" && Hidden(PeopleArmour.ProtectorBase + helm) == "32");
    }

    private static void Beard(Action<string, bool> check)
    {
        // A chin in both games, Elden Ring's 2 mm further out, and a beard 1 mm off it with a strand hanging far below.
        static FLVER2.Mesh Mesh(int material, params Vector3[] corners)
        {
            var mesh = new FLVER2.Mesh { MaterialIndex = material, NodeIndex = 0, UseBoneWeights = true, BoneIndices = [0] };
            foreach (var corner in corners)
            {
                var vertex = new FLVER.Vertex();
                vertex.Positions.Add(corner);
                vertex.Normals.Add(Vector3.UnitZ);
                vertex.NormalWs.Add(127);
                vertex.Tangents.Add(new Vector4(1, 0, 0, 1));
                vertex.BoneWeights[0] = 1;
                vertex.UVs.Add(new Vector3(corner.X * 5 + 0.5f, corner.Y * 5 + 0.5f, 0));
                mesh.Vertices.Add(vertex);
            }
            mesh.FaceSets.Add(new FLVER2.FaceSet { Indices = [0, 1, 2, 1, 3, 2] });
            return mesh;
        }
        static Vector3[] Square(float z) => [new(-0.1f, -0.1f, z), new(0.1f, -0.1f, z), new(-0.1f, 0.1f, z), new(0.1f, 0.1f, z)];
        static FLVER2 Head(float z)
        {
            var head = new FLVER2();
            head.Materials.Add(new FLVER2.Material { Name = "#01#", MTD = "skin" });
            head.Meshes.Add(Mesh(0, Square(z)));
            return head;
        }
        var fit = new HeadFit([Head(0.1f)], [Head(0.102f)]);
        var (near, far) = (fit.Move(new Vector3(0.01f, 0.02f, 0.101f)), fit.Move(new Vector3(0.01f, 0.02f, 0.14f)));
        var tri = new byte[64 + 12];
        "FRTRI003"u8.CopyTo(tri);
        BitConverter.TryWriteBytes(tri.AsSpan(8), 1);
        foreach (var (at, value) in new[] { (0, 0.01f), (1, 0.02f), (2, -0.101f) })
            BitConverter.TryWriteBytes(tri.AsSpan(64 + at * 4), value);
        float shape = BitConverter.ToSingle(fit.Move(tri), 64 + 8);
        check($"DS3's hair stays as far off Elden Ring's head as off DS3's ({near.Z:0.0000} from 0.1010, its face shape file {shape:0.0000}; a strand far off stays at {far.Z:0.0000})",
            MathF.Abs(near.Z - 0.103f) < 1e-4f && MathF.Abs(shape + 0.103f) < 1e-4f && MathF.Abs(far.Z - 0.14f) < 1e-6f);

        // The beard as DS3 has it: positions in a buffer of their own, a cut-out mesh and a blended one on one pair of maps.
        var beard = new FLVER2();
        beard.Nodes.Add(new FLVER.Node { Name = "Head", ParentIndex = -1 });
        beard.GXLists.Add([]);
        beard.BufferLayouts.Add([new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0)]);
        beard.BufferLayouts.Add(
        [
            new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 0),
        ]);
        var draws = new Dictionary<string, ChrBlend.Ds3Draw>();
        foreach (var (name, mtd, draw) in new[] { ("#01#near", "P[ChrCustom_Hair].mtd", new ChrBlend.Ds3Draw(0, 128, true)), ("#02#long", "P[ChrCustom_Hair]_al.mtd", new ChrBlend.Ds3Draw(2, 1, true)) })
        {
            FLVER2.Texture Tex(string slot, string file) => new(slot, $@"N:\FDP\data\Model\parts\FaceGen\{file}.tif", Vector2.One, 0, 0, 0, 0, 0);
            beard.Materials.Add(new FLVER2.Material { Name = name, MTD = $@"N:\FDP\data\Material\mtd\parts\{mtd}", GXIndex = 0, Textures = [Tex("SAT_HairIbl2_snp_Texture2D_0_AlbedoMap_0", "FG_A_3001_a"), Tex("SAT_HairIbl2_snp_Texture2D_1_NormalMap_0", "FG_A_3001_n")] });
            draws[ChrBlend.Key(mtd)] = draw;
            var mesh = Mesh(beard.Materials.Count - 1, Square(0.101f));
            mesh.VertexBuffers = [new FLVER2.VertexBuffer(0), new FLVER2.VertexBuffer(1)];
            beard.Meshes.Add(mesh);
        }
        // Strands in columns, half of them see-through, over an even normal map half as wide.
        var textures = new TPF { Platform = TPF.TPFPlatform.PC };
        textures.Textures.Add(new TPF.Texture("FG_A_3001_a", 102, 0, WeaponTextures.Encode([.. Enumerable.Range(0, 256).SelectMany(i => new byte[] { 100, 100, 100, (byte)(i % 16 < 8 ? 255 : 0) })], 16, 16, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC));
        textures.Textures.Add(new TPF.Texture("FG_A_3001_n", 106, 0, WeaponTextures.Encode([.. Enumerable.Range(0, 64).SelectMany(_ => new byte[] { 160, 100, 200, 255 })], 8, 8, CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC));
        var template = new FLVER2();
        template.Header.Version = 0x2001A;
        template.GXLists.Add([]);
        template.Materials.AddRange([
            new FLVER2.Material { Name = "#78#", MTD = @"N:\GR\data\Material\mtd\parts\matxml\P[FG_A_3002]_Cut.matxml", Textures = [new("P_Hair__snp_Texture2D_0_Mask3Map", "", Vector2.One, 0, 0, 0, 0, 0)] },
            new FLVER2.Material { Name = "#79#", MTD = @"N:\GR\data\Material\mtd\parts\matxml\P[FG_A_3002]_Blend.matxml", Textures = [new("P_Hair__snp_Texture2D_0_Mask3Map", "", Vector2.One, 0, 0, 0, 0, 0)] },
        ]);
        // The same beard with a third mesh, a moving plait in the first one's material (in a copy of its own, as DS3 has them).
        var plait = FLVER2.Read(beard.Write());
        plait.Materials.Add(new FLVER2.Material { Name = "#01#plait", MTD = plait.Materials[0].MTD, GXIndex = 0, Textures = [.. plait.Materials[0].Textures] });
        plait.Meshes.Add(FLVER2.Read(beard.Write()).Meshes[0]);
        plait.Meshes[2].MaterialIndex = 2;
        ChrModel.OneVertexBuffer(plait);
        var held = TPF.Read(textures.Write());

        var made = ChrHair.Convert(beard, template, "FG_A_3200", textures, draws, new Dictionary<string, int> { ["P[FG_A_3002]_Cut"] = 0, ["P[FG_A_3002]_Blend"] = 2 }, mask => PeopleFaces.Mask("beard", mask));
        var back = FLVER2.Read(beard.Write());
        check($"a DS3 beard on Elden Ring's hair materials: cut and blended apart, white vertices, positions apart ({string.Join("; ", made.Select(m => $"{m.NewMatbin} from {m.TemplateMatbin} {m.Hair}"))}; {string.Join(" ", back.Materials.Select(m => m.Name))})",
            made.Select(m => (m.TemplateMatbin, m.Hair?.Blended, m.Hair?.AlphaRef)).SequenceEqual([("P[FG_A_3002]_Cut", (bool?)false, (int?)128), ("P[FG_A_3002]_Blend", true, 1)]) && textures.Textures.Count == 2
            && back.Materials.Select(m => m.Name).SequenceEqual(["#78#near", "#79#long"]) && back.Materials.Select(m => ModelPort.MatbinName(m.MTD)).SequenceEqual(made.Select(m => m.NewMatbin))
            && back.Meshes.All(m => m.VertexBuffers.Count == 2 && m.Vertices.All(v => v.Colors.Single() is { R: 1, A: 1 } && v.Position.Z == 0.101f)) && back.Header.Version == 0x2001A);

        var moving = ChrHair.Convert(plait, template, "FG_A_3200", held, draws, new Dictionary<string, int> { ["P[FG_A_3002]_Cut"] = 0, ["P[FG_A_3002]_Blend"] = 2 }, mask => mask, new HashSet<int> { 2 });
        check($"a moving plait has a material of its own on the same maps ({string.Join("; ", moving.Select(m => $"{m.NewMatbin} {m.Cloth}"))})", moving.Select(m => m.Cloth).SequenceEqual([false, false, true])
            && moving[2].Hair == moving[0].Hair && moving.Select(m => m.NewMatbin).Distinct().Count() == 3 && plait.Materials.Select(m => ModelPort.MatbinName(m.MTD)).SequenceEqual(moving.Select(m => m.NewMatbin))
            && plait.Meshes.Select(m => m.VertexBuffers.Count).SequenceEqual([1, 1, 3]) && held.Textures.Count == 2);

        var look = made[0].Hair!;
        ColorRgba32[] Decoded(string name) => Ds3Surface.Decode(textures.Textures.Single(t => t.Name == name).Bytes).Pixels;
        var (strands, shapes) = (Decoded(look.Mask), Decoded(look.Normal));
        float seen = strands[20].b / 255f / ChrHair.Brighter, wanted = Ds3Surface.ToLinear(100 / 255f);
        check($"its maps: DS3's strands four times as bright ({seen:0.000} for {wanted:0.000}), its cut in the normal map's alpha ({shapes[2].a} and {shapes[12].a}; normal {shapes[20].r} {shapes[20].g})",
            shapes.Length == 256 && MathF.Abs(seen - wanted) < 0.004f && shapes[2].a > 250 && shapes[12].a < 5 && Math.Abs(shapes[20].r - 160) < 4 && Math.Abs(shapes[20].g - 100) < 4);

        MATBIN.Sampler Sampler(string type) => new() { Type = type, Path = @"N:\GR\data\Model\parts\FG_A_3002\tex\old.tif" };
        var bin = new MATBIN { ShaderPath = "x", SourcePath = "x", Samplers = [Sampler("P_Hair__snp_Texture2D_0_Mask3Map"), Sampler("P_Hair__snp_Texture2D_1_NormalMap"), Sampler("P_Hair__snp_Texture2D_2_Mask1Map")] };
        bin.Params.AddRange([new() { Name = "g_BlendMode", Value = 2, Type = MATBIN.ParamType.Int }, new() { Name = "g_AlphaRef", Value = new[] { 0, 0 }, Type = MATBIN.ParamType.Int2 }]);
        made[0].Apply(bin);
        bin = MATBIN.Read(bin.Write());
        check($"its material names DS3's maps and cut ({string.Join(", ", bin.Samplers.Select(s => ItemText.Leaf(s.Path)))}; {string.Join(", ", (int[])bin.Params[1].Value)})",
            bin.Samplers.Select(s => ItemText.Leaf(s.Path)).SequenceEqual([$"{look.Mask}.tif", $"{look.Normal}.tif", ""]) && (int)bin.Params[0].Value == 0 && ((int[])bin.Params[1].Value).SequenceEqual([128, 0]));
    }
}
