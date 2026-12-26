using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Offline checks for DS3's sky pieces: their colour and strength (<see cref="MapUnlitLight"/>), the two-layer domes
/// (<see cref="MapSkyDomes"/>), the cloud cards (<see cref="MapSkyFades"/>) and when they are drawn (<see cref="MapSkyDraw"/>).
/// </summary>
public static partial class MapPortChecks
{
    private static bool Near(float a, float b, float within = 1e-4f) => MathF.Abs(a - b) <= within;

    private static byte[] Gx14(float r, float g, float b, float power) =>
        new[] { r, g, b, power, 0f, 0f, 0f }.SelectMany(BitConverter.GetBytes).ToArray();

    private static void SkyDrawn()
    {
        static MapModelPort.MeshInfo Mesh(string kind) => new("m", kind, 4, new Vector3(1), "");
        List<MapModelPort.MeshInfo> dome = [Mesh("nolight"), Mesh("nolight-blend"), Mesh("nolight-add"), Mesh("none")];
        Expect(MapSkyDraw.IsDome(dome, 13239), "Lothric's sky: a picture, cloud layers, the sun's glow and a mesh the port leaves out");
        Expect(!MapSkyDraw.IsDome(dome, 900) && !MapSkyDraw.IsDome([.. dome, Mesh("opaque")], 13239) && !MapSkyDraw.IsDome([Mesh("nolight-blend")], 13239)
               && !MapSkyDraw.IsDome([Mesh("none")], 13239), "not a painted card, lit land with haze on it, a cloud sea or an empty model");

        // Every radius lies in front of its own row's depth, and the Kiln's two domes a kilometre apart don't tie.
        Expect(new[] { 4096f, 7545, 10024, 11036, 14574, 23999 }.All(r => MapSkyDraw.IsOurs(MapSkyDraw.RowFor(r)) && MapSkyDraw.Depth(MapSkyDraw.RowFor(r) - MapSkyDraw.FirstRow) >= r)
               && MapSkyDraw.IsOurs(MapSkyDraw.RowFor(99999)) && MapSkyDraw.RowFor(10024) < MapSkyDraw.RowFor(11036), "a row a kilometre");
        Expect(MapDrawParams.TextureBySize.All(b => b.Behind == 0 ? b.Radius <= 64 : b.Behind >= MathF.Min(b.Radius, 32768))
               && ObjectPort.DrawBySize.All(b => b.Behind == 0 ? b.Size <= 64 : b.Behind >= MathF.Min(b.Size, 32768)), "wide scenery sorts by its far side");
        Expect(!MapDrawParams.IsOurs(MapSkyDraw.FirstRow + MapSkyDraw.Rows - 1) && !MapDrawParams.IsPieceRow(MapSkyDraw.FirstRow)
               && ObjectPort.FirstDrawRow + ObjectPort.DrawBySize.Length <= MapDrawParams.LodRow && MapDrawParams.FirstRow + MapDrawParams.TextureBySize.Length <= ObjectPort.FirstDrawRow,
            "the rows of skies, pieces, objects and LOD twins are apart");

        var def = new PARAMDEF { ParamType = "PARTS_DRAW_PARAM_ST", DataVersion = 1 };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.f32, "drawDist"), (PARAMDEF.DefType.f32, "zSortOffsetForNoFarClipDraw"), (PARAMDEF.DefType.s8, "isShadowDst"),
                     (PARAMDEF.DefType.s8, "isDirLightShadowSrc"), (PARAMDEF.DefType.s8, "isPointLightShadowSrc") })
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.u8, "isSkydomeDrawPhase") { BitSize = 1 });
        var template = new PARAM.Row(MapDrawParams.TemplateRow, "", def);
        foreach (var flag in new[] { "isShadowDst", "isDirLightShadowSrc", "isPointLightShadowSrc" })
            template[flag].Value = (sbyte)1;
        var param = new PARAM { ParamType = def.ParamType, Rows = [template] };
        MapDrawParams.AddRow(param);
        MapDrawParams.AddRow(param);
        int Phase(int id) => Convert.ToInt32(param[id]!["isSkydomeDrawPhase"].Value);
        float Sort(int id) => (float)param[id]!["zSortOffsetForNoFarClipDraw"].Value;
        var layerRows = Enumerable.Range(MapSkyDraw.FirstLayerRow, MapSkyDraw.Rows).ToList();
        Expect(layerRows.All(id => param.Rows.Count(r => r.ID == id) == 1 && Phase(id) == 1 && Sort(id) == Sort(id + MapSkyDraw.Rows) - 500) && MapSkyDraw.LayerRowFor(MapSkyDraw.RowFor(13728)) == MapSkyDraw.RowFor(13728) - MapSkyDraw.Rows
               && MapSkyDraw.LayerRowFor(MapDrawParams.FirstRow) == MapDrawParams.FirstRow && MapSkyDraw.FirstLayerRow >= 9000, "a sky's layers lie half a kilometre before it, behind the next nearer sky");
        var skies = Enumerable.Range(MapSkyDraw.FirstRow, MapSkyDraw.Rows).ToList();
        Expect(skies.All(id => param.Rows.Count(r => r.ID == id) == 1 && Phase(id) == 1 && Sort(id) == MapSkyDraw.Depth(id - MapSkyDraw.FirstRow) && (float)param[id]!["drawDist"].Value > 9000f
                   && new[] { "isShadowDst", "isDirLightShadowSrc", "isPointLightShadowSrc" }.All(f => (sbyte)param[id]![f].Value == 0)),
            "the skies' rows, once each: in the sky phase, sorted by radius, without shadows");
        Expect(Enumerable.Range(0, MapDrawParams.TextureBySize.Length).All(i => new[] { 0, (int)MapDrawParams.LodOffset }.All(twin =>
                   Phase(MapDrawParams.FirstRow + twin + i) == 0 && Sort(MapDrawParams.FirstRow + twin + i) == MapDrawParams.TextureBySize[i].Behind)),
            "the pieces' rows and their LOD twins stay in the ordinary phase, sorted by their far side");

        // On a map: its dome takes the sky's row, its cloud sea and its floor the pieces'.
        var msb = new MSBE();
        foreach (var name in new[] { "m009000", "m900300", "m000010" })
            msb.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = name + "_9000", ModelName = name, PartsDrawParamID = MapDrawParams.FirstRow });
        var line = MapDrawParams.PointBySize(msb, m => m switch { "m009000" => 13728f, "m900300" => 10972f, _ => 10f }, (m, radius) => m == "m009000" && radius == 13728f);
        Expect(msb.Parts.MapPieces.Select(p => p.PartsDrawParamID).SequenceEqual(new[] { MapSkyDraw.RowFor(13728), MapDrawParams.RowFor(10972), MapDrawParams.FirstRow })
               && line.Contains("m009000_9000 (13.7 km") && line.Contains("1 wide piece"), line);
    }

    private static void UnlitStrength()
    {
        // 2.3 (High Wall's exposure) and the film curve's gain of 1.22 over 2 to the port's stops: 0.266 at 3.4, 0.129 at 4.44.
        Expect(Near(MapUnlitLight.Scale(2.3f, 3.4f), 0.2658f, 1e-3f) && Near(MapUnlitLight.Scale(2.3f, 4.44f), 0.1293f, 1e-3f),
            $"the High Wall's: {MapUnlitLight.Scale(2.3f, 3.4f)} at 3.4 stops, {MapUnlitLight.Scale(2.3f, 4.44f)} at 4.44");
        Expect(Near(MapUnlitLight.Scale(1.52f, 1.4f) / MapUnlitLight.Scale(2.3f, 1.4f), 1.52f / 2.3f), "it follows the DS3 map's own exposure");
        Expect(MapUnlitLight.Scale(null) == MapUnlitLight.Scale(MapLightScale.Ds3ReferenceExposure) && MapUnlitLight.Scale(0) == MapUnlitLight.Scale(null),
            "a map without an exposure takes the High Wall's");
        Expect(new[] { "nolight", "nolight-blend", "nolight-add", "nolight-opacity", MapSkyDomes.Kind }.All(MapUnlitLight.Applies)
               && !MapUnlitLight.Applies("nolight-edge") && !MapUnlitLight.Applies("opaque"), "only what is drawn unlit takes it");
    }

    private static void UnlitLooks()
    {
        List<MapUnlitLight.Param> own = [new(80, 11, [0.93f, 0.67f, 0.29f, 1, 1.5f]), new(27, 1, [1.2f]), new(90, 2, [0.001f, 0])];
        var read = MapUnlitLight.ReadGxmd(MapUnlitLight.WriteGxmd(own));
        Expect(read is { Count: 3 } && read.Zip(own).All(p => p.First.Id == p.Second.Id && p.First.Type == p.Second.Type && p.First.Values.SequenceEqual(p.Second.Values)),
            "a GXMD item reads back as written");
        Expect(MapUnlitLight.ReadGxmd(new byte[4]) is { Count: 0 } && MapUnlitLight.ReadGxmd([1, 0, 0, 0, 80, 0, 0, 0, 99, 0, 0, 0]) is null,
            "an empty item has no parameters, one of an unknown type isn't guessed at");

        List<FLVER2.GXList> lists =
        [
            [new FLVER2.GXItem("GX14", 101, Gx14(1, 0.237f, 0.115f, 31))],
            [new FLVER2.GXItem("GXMD", 190, MapUnlitLight.WriteGxmd(own))],
            [new FLVER2.GXItem("GXMD", 162, new byte[4])],
            [new FLVER2.GXItem("GX14", 101, Gx14(float.NaN, 1, 1, 1))],
        ];
        MapUnlitLight.Look? Of(int gx) => MapUnlitLight.Read(lists, new FLVER2.Material("m", "", 0) { GXIndex = gx });
        Expect(Of(0) == new MapUnlitLight.Look(new Vector3(1, 0.237f, 0.115f), 31) && Of(1) is { Power: 1.5f } picked
               && new[] { picked.Colour.X, picked.Colour.Y, picked.Colour.Z }.Zip([237, 170, 73]).All(c => Near(c.First, MathF.Pow(c.Second / 255f, 2.2f))),
            $"the colour and power from GX14 as they are, the colour of GXMD as the light it stands for: {Of(0)} / {Of(1)}");
        Expect(Near(MaterialColours.OfGxmd(0.235f), 0.04f) && Near(MaterialColours.OfGxmd(MaterialColours.Picked(0.2f) + 1e-4f), 0.2f, 0.003f) && MaterialColours.Picked(1) == 1 && MaterialColours.OfGxmd(-1) == 0,
            "a colour picked on a screen and back; DS3's 0.235 is the reflectance of ordinary stone");
        Expect(Of(2) is null && Of(3) is null && Of(-1) is null, "none where the model names none, or it isn't a number");

        // Through the port: Elden Ring's unlit material (a dome of one layer) and its legacy sky material (the moon).
        foreach (var (mtd, kind) in new[] { ("M[A]_NoLight", "nolight"), ("M[A]_al_Moon", "nolight-blend") })
        {
            var (port, hostBnd) = VisualPort(legacy: true);
            port.UnlitScale = 0.5f;
            var ds3 = SyntheticFlver(0x20014, $@"N:\FDP\data\Material\mtd\map\{mtd}.mtd", ("g_DiffuseTexture", @"N:\x\m37_00_moon_a.tif"));
            ds3.GXLists[0].Add(new FLVER2.GXItem("GX14", 101, Gx14(1, 0.5f, 0.25f, 6)));
            // The same picture in another colour is another material.
            ds3.Materials.Add(new FLVER2.Material("dim", ds3.Materials[0].MTD, 0) { GXIndex = 1 });
            ds3.Materials[1].Textures.Add(new FLVER2.Texture("g_DiffuseTexture", @"N:\x\m37_00_moon_a.tif", Vector2.One, 0, 0, 0, 0, 0));
            ds3.GXLists.Add([new FLVER2.GXItem("GXMD", 162, new byte[4]), new FLVER2.GXItem("GX14", 101, Gx14(1, 0.5f, 0.25f, 2))]);
            var dim = FLVER2.Read(ds3.Write()).Meshes[0];
            dim.MaterialIndex = 1;
            ds3.Meshes.Add(dim);
            var flver = ConvertOne(port, hostBnd, FLVER2.Read(ds3.Write()));
            var mats = port.Materials.ToList();
            Expect(flver.Meshes.Count == 2 && mats.Count == 2 && mats.All(m => m.Template.Kind == kind)
                   && mats.Select(m => m.Look?.Power ?? 0).Order().SequenceEqual([2f, 6f]),
                $"{mtd}: one material per look: {string.Join(", ", mats.Select(m => m.Template.Kind + " " + m.Look))}");
            var powers = port.MatbinFiles(0).Select(f => MATBIN.Read(f.Bytes)).Select(bin =>
            {
                if (kind == "nolight")
                    return bin.Params.Single(p => p.Name.EndsWith("_color_0")).Value is float[] c
                        && c.Take(4).Zip([1f, MathF.Pow(0.5f, 1 / 2.2f), MathF.Pow(0.25f, 1 / 2.2f), 1f]).All(x => Near(x.First, x.Second)) ? c[4] : -1; // the game squares it
                object V(string name) => bin.Params.Single(p => p.Name == name).Value;
                return ((float[])V("g_DiffuseColor")).SequenceEqual([1f, 0.5f, 0.25f]) && !(bool)V("g_DiffuseColor_UseCAParam") && !(bool)V("g_DiffuseColorPower_UseCAParam")
                    ? (float)V("g_DiffuseColorPower") : -1;
            }).Order().ToList();
            Expect(powers.SequenceEqual([1f, 3f]), $"{mtd}: DS3's colour, its power at half strength: {string.Join(", ", powers)}");
            if (kind == "nolight-blend")
            {
                var inModel = flver.Meshes.Select(m => flver.GXLists[flver.Materials[m.MaterialIndex].GXIndex].Single(i => i.ID == "GX14").Data).Select(d => BitConverter.ToSingle(d, 12)).Order();
                Expect(inModel.SequenceEqual([1f, 3f]), $"the model's own GX14 agrees: {string.Join(", ", inModel)}");
            }
        }
    }

    private static byte[] Gx20(float u, float v) => new[] { u, v, 0f }.SelectMany(BitConverter.GetBytes).ToArray();

    private static void CloudsDrift()
    {
        List<FLVER2.GXList> lists = [[new FLVER2.GXItem("GX20", 100, Gx20(0.006f, -2.3283064e-10f))], [new FLVER2.GXItem("GX20", 100, Gx20(float.NaN, 1))], [new FLVER2.GXItem("GXMD", 162, new byte[4])]];
        Vector2 Of(int gx) => MapTextureDrift.Of(lists, new FLVER2.Material("m", "", 0) { GXIndex = gx });
        Expect(Of(0) == new Vector2(0.006f, 0) && Of(1) == Vector2.Zero && Of(2) == Vector2.Zero && Of(-1) == Vector2.Zero, $"DS3's speed without its rounding leftover, none from a misread: {Of(0)} {Of(1)}");
        Expect(MapTextureDrift.CardDrifts([new(100, 2, [0, -0.16f])]) && !MapTextureDrift.CardDrifts([new(95, 2, [0, 0]), new(90, 2, [1, 1])]), "a cloud card drifts by any of its three textures");

        // A dome of one picture that drifts, and two bands of one cloud texture over it at speeds of their own.
        var (port, hostBnd) = VisualPort(legacy: true);
        port.FarFog = new Dictionary<string, MapFarFog.Piece> { ["000100"] = FarPiece(DomeFog, IrithyllMapFog, 8000) };
        var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_NoLight.mtd", ("g_DiffuseTexture", @"N:\x\m30_00_sky_04_a.tif"));
        ds3.GXLists[0].Add(new FLVER2.GXItem("GX20", 100, Gx20(0.0008f, 0)));
        ds3.BufferLayouts[0].Insert(1, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor));
        foreach (var v in ds3.Meshes[0].Vertices)
            v.Colors.Add(new FLVER.VertexColor(0.4f, 1f, 1f, 1f));
        foreach (var speed in new[] { new Vector2(0.015f, 0), new Vector2(0, -0.35f) })
        {
            ds3.Materials.Add(new FLVER2.Material("band", @"N:\FDP\data\Material\mtd\map\M[A]_al_NoLight.mtd", 0) { GXIndex = ds3.GXLists.Count });
            ds3.Materials[^1].Textures.Add(new FLVER2.Texture("g_DiffuseTexture", @"N:\x\m30_00_sky_02_a.tif", Vector2.One, 0, 0, 0, 0, 0));
            ds3.GXLists.Add([new FLVER2.GXItem("GX14", 101, Gx14(1, 1, 1, 2)), new FLVER2.GXItem("GX20", 100, Gx20(speed.X, speed.Y))]);
            var band = FLVER2.Read(ds3.Write()).Meshes[0];
            band.MaterialIndex = ds3.Materials.Count - 1;
            ds3.Meshes.Add(band);
        }
        var flver = ConvertOne(port, hostBnd, FLVER2.Read(ds3.Write()));
        var speeds = string.Join(" ", flver.Meshes.Select(m => MapTextureDrift.Of(flver.GXLists, flver.Materials[m.MaterialIndex])).Select(d => FormattableString.Invariant($"{d.X},{d.Y}")));
        Expect(speeds == "0,0 0.015,0 0,-0.35 0,0 0,0 0.015,0 0,-0.35", $"the bands and their take-offs drift, the dome, its fog and its take-off don't: {speeds}");
        Expect(port.Drift.Still.SequenceEqual([new("nolight", 1)]) && port.Drift.Summary.Contains("1 that DS3 moves stand still (nolight 1)"), $"counted: {port.Drift.Summary}");
    }

    // A DS3 dome (m30_00_00_00_009000's kind): two cloud pictures, a mask and an edge, each at a tiling of its own.
    private static FLVER2 DomeFlver()
    {
        var flver = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\MultiBlend\M[A]_2m_NoLight_scroll.mtd");
        foreach (var (slot, name, x, y) in new[] { ("0_GSBlendMap_ShininessMap_0", "m30_00_kumo_00_s", 3f, 1f), ("1_GSBlendMap_AlbedoMap_0", "m30_00_sky_00_a", 1f, 1f),
                                                   ("2_GSBlendMap_AlbedoMap_1", "m30_00_kumo_01_a", 2f, 1f), ("3_GSBlendMap_BlendEdgeTexture", "m30_00_kumo_02_e", 4f, 2f) })
            flver.Materials[0].Textures.Add(new FLVER2.Texture("Fujir_NoLight_SkyScroll_snp_Texture2D_" + slot, $@"N:\x\{name}.tif", new Vector2(x, y), 0, 0, 0, 0, 0));
        flver.GXLists[0] = [new FLVER2.GXItem("GXMD", 190, MapUnlitLight.WriteGxmd([new(80, 11, [0.9f, 0.6f, 0.3f, 1, 2]), new(27, 1, [0.8f]), new(28, 1, [2.5f]), new(90, 2, [0.002f, 0])]))];
        var layout = flver.BufferLayouts[0];
        layout.Insert(1, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor));
        layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV, 1));
        layout.Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 2));
        for (int i = 0; i < 3; i++)
        {
            var v = flver.Meshes[0].Vertices[i];
            v.Colors.Add(new FLVER.VertexColor(i * 0.4f, 1f, 1f, 1f));
            v.UVs.Add(new Vector3(0.25f + i, 0.5f, 0));
            v.UVs.Add(new Vector3(i * 0.2f, 0, 0));
            v.UVs.Add(Vector3.Zero);
        }
        return FLVER2.Read(flver.Write());
    }

    private static void SkyDome()
    {
        var (port, hostBnd) = VisualPort(dome: true);
        port.UnlitScale = 0.5f;
        var ds3 = DomeFlver();
        var flver = ConvertOne(port, hostBnd, DomeFlver());
        var material = port.Materials.Single();
        Expect(material is { Template: { Kind: MapSkyDomes.Kind, Matbin: MapSkyDomes.Matbin }, Albedo: "m30_00_sky_00_a", Dome.Second: "m30_00_kumo_01_a" }
               && port.Skies is { Blended: 1, Meshes: 1, SecondLayer: 0 }, $"drawn whole on DS3's dome shader: {material.Template.Kind} {material.Albedo} / {port.Skies.Summary}");
        var bin = MATBIN.Read(port.MatbinFiles(0).Single().Bytes);
        Expect(string.Join(" ", bin.Samplers.Select(s => $"{s.Path}:{s.Unk14.X}x{s.Unk14.Y}")) == "m30_00_kumo_00_s:3x1 m30_00_sky_00_a:1x1 m30_00_kumo_01_a:2x1 m30_00_kumo_02_e:4x2",
            $"its four textures at DS3's tilings: {string.Join(" ", bin.Samplers.Select(s => s.Path + ":" + s.Unk14))}");
        var colour = (float[])bin.Params.Single(p => p.Name == "g_DiffuseMapColor").Value;
        Expect(colour.Zip([MathF.Pow(229 / 255f, 2.2f), 0.6f * 0.6f * MathF.Pow(0.6f, 0.2f), MathF.Pow(76 / 255f, 2.2f)]).All(p => Near(p.First, p.Second)) && !(bool)bin.Params.Single(p => p.Name == "g_GX_bOverrideCAParam").Value,
            $"the light of DS3's colour x power 2 x strength 0.5, the model's numbers used: {string.Join(", ", colour)}");
        Expect((bool)bin.Params.Single(p => p.Name == MapModelPort.NoShadowParam).Value, "a sky casts no shadow");
        Expect(new[] { "m30_00_kumo_00_s", "m30_00_kumo_01_a", "m30_00_kumo_02_e" }.All(port.Textures.Contains), $"every layer's texture is asked for: {string.Join(", ", port.Textures)}");

        var mesh = flver.Meshes.Single();
        var gx = flver.GXLists[flver.Materials[mesh.MaterialIndex].GXIndex].Single(i => i.ID == "GXMD");
        var numbers = MapUnlitLight.ReadGxmd(gx.Data)!;
        Expect(gx.Unk04 == MapSkyDomes.GxNumber && Near(numbers.Single(p => p.Id == 27).Values[0], 0.8f) && Near(numbers.Single(p => p.Id == 28).Values[0], 2.5f)
               && numbers.Single(p => p.Id == 90).Values.SequenceEqual([0.002f, 0f]) && numbers.Single(p => p.Id == 80).Values.All(v => v == 1),
            $"DS3's shares and scrolling, the colour left to the MATBIN: {string.Join("; ", numbers.Select(p => p.Id + " " + string.Join(",", p.Values)))}");
        Expect(LayoutText(flver.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex])
               == "Position0:Float3 Normal0:UByte4 Tangent0:UByte4 VertexColor0:UByte4Norm VertexColor1:UByte4Norm UV0:Short4 UV1:UByte4Norm",
            $"the shader's vertex layout: {LayoutText(flver.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex])}");
        Expect(mesh.Vertices.Zip(ds3.Meshes[0].Vertices).All(p =>
                Vector3.Distance(p.First.Position, p.Second.Position) < 1e-3f
                && Vector3.Distance(p.First.UVs[0], p.Second.UVs[0]) < 2e-3f && Vector3.Distance(p.First.UVs[1], p.Second.UVs[1]) < 2e-3f
                && Near(p.First.UVs[2].X, p.Second.UVs[2].X, 0.003f) && Near(p.First.Colors[0].A, p.Second.Colors[0].A, 0.003f)),
            $"both texture coordinates, the blend value and the vertex alpha as in DS3: {string.Join("; ", mesh.Vertices.Select(v => string.Join(" ", v.UVs) + " a" + v.Colors[0].A))}");
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the dome");

        // Without that material in Elden Ring's files the dome is one layer on the unlit template, as before.
        var (single, singleBnd) = VisualPort();
        ConvertOne(single, singleBnd, DomeFlver());
        Expect(single.Materials.Single().Template.Kind == "nolight" && single.Skies is { Blended: 0, Meshes: 1 }, $"{single.Skies.Summary}");
    }

    private static void SkyLayersApart()
    {
        const string Blend = "nolight-blend", Off = MapFarFog.TakeOffKind;
        Expect(MapSkyLayers.Needed([Blend, "nolight", MapSkyDomes.Kind]) && MapSkyLayers.Needed([MapSkyDomes.Kind, Blend, Off]) && MapSkyLayers.Needed([Blend, "nolight-opacity", "nolight"]),
            "Firelink's cloud ring, the Undead Settlement's fog copies and the Kiln's cloud sheets would be lost");
        Expect(!MapSkyLayers.Needed(["nolight", Blend, "nolight-add", Blend]) && !MapSkyLayers.Needed(["nolight", MapSkyDomes.Kind]) && !MapSkyLayers.Needed([Blend, Blend]),
            "the High Wall's sky draws its layers last as it is; a sky without layers and a cloud sea have nothing to part");

        // Firelink's sky in small: a cloud ring that comes before the two-layer dome in the file, 12 km across, in a fog row of its own.
        var (port, hostBnd) = VisualPort(legacy: true, dome: true);
        port.FarFog = new Dictionary<string, MapFarFog.Piece> { ["009000"] = FarPiece(DomeFog, IrithyllMapFog, 8000) };
        var ds3 = DomeFlver();
        ds3.Materials.Add(new FLVER2.Material("ring", @"N:\FDP\data\Material\mtd\map\M[A]_al_NoLight.mtd", 0) { GXIndex = 0 });
        ds3.Materials[1].Textures.Add(new FLVER2.Texture("g_DiffuseTexture", @"N:\x\m40_00_sky_50_a.tif", Vector2.One, 0, 0, 0, 0, 0));
        var ring = FLVER2.Read(ds3.Write()).Meshes[0];
        ring.MaterialIndex = 1;
        ds3.Meshes.Insert(0, ring);
        foreach (var v in ds3.Meshes.SelectMany(m => m.Vertices))
            v.Position *= 6000 / 5f;
        BND4 One(FLVER2 flver) => new() { Files = [new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\x\m40_00_00_00_009000.flver", flver.Write())] };
        var sky = FLVER2.Read(BND4.Read(port.ConvertBinder(One(ds3), hostBnd, Ds3Id, ErId, "009000").Write()).Files.Single().Bytes);
        Expect(port.SkyLayers.Keys.SequenceEqual(["009000"]), $"the sky's layers are taken out: {MapModelPort.RadiusOf(port.ModelMeshes["009000"])} m, {string.Join(" ", port.ModelMeshes["009000"].Select(m => m.Kind))}");
        var file = BND4.Read(port.SkyLayerBinder("009000", "997000", hostBnd, ErId).Write()).Files.Single();
        var layers = FLVER2.Read(file.Bytes);
        string Kinds(FLVER2 flver) => string.Join(" ", flver.Meshes.Select(m => port.Materials.Single(x => x.Name == flver.Materials[m.MaterialIndex].Name).Template.Kind));
        Expect(Kinds(sky) == MapSkyDomes.Kind && Kinds(layers) == $"{Blend} {Off} {Blend} {Off}", $"the dome alone, and its ring and fog copies: {Kinds(sky)} / {Kinds(layers)}");
        Expect(sky.Materials.Count == 1 && layers.Materials.Count == layers.Meshes.Select(m => m.MaterialIndex).Distinct().Count(), "each with its own materials only");
        Expect(file.Name.EndsWith($"{ErId}_997000.flver") && layers.Nodes[0].Name == $"{ErId}_997000", $"named after their model: {file.Name} {layers.Nodes[0].Name}");
        Expect(new[] { sky, layers }.All(f => MapValidate.CheckFlverDraw(f, port.TemplateLayouts()).ToList() is { Count: 0 }), "the validator accepts both");

        // In the layout: beside the sky, a row nearer, and switched with it.
        var msb = new MSBE();
        msb.Models.MapPieces.Add(new MSBE.Model.MapPiece { Name = "m009000" });
        msb.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = "m009000_1000", ModelName = "m009000", PartsDrawParamID = MapSkyDraw.RowFor(12000), Position = new Vector3(403, 7, 338), EntityID = (uint)(ErId.EntityBase + 9003) });
        msb.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = "m000010_1000", ModelName = "m000010", PartsDrawParamID = MapDrawParams.FirstRow });
        MapSkyLayers.Number(ErId, port.SkyLayers.Keys);
        try
        {
            var placed = MapSkyLayers.Place(msb, ErId);
            var part = msb.Parts.MapPieces.Single(p => p.ModelName == "m997000");
            Expect(placed.Count == 1 && msb.Parts.MapPieces.Count == 3 && part is { Name: "m997000_1000", Position.X: 403 } && part.PartsDrawParamID == MapSkyDraw.LayerRowFor(MapSkyDraw.RowFor(12000))
                   && msb.Models.MapPieces.Any(m => m.Name == "m997000") && part.EntityID == (uint)(ErId.EntityBase + 9599), $"placed over the sky: {string.Join("; ", placed)}");
            MapStates.Toggle toggle = new(MapStates.Kind.MapPiece, "m009000_1000", (uint)(ErId.EntityBase + 9003), 1), other = toggle with { Entity = (uint)(ErId.EntityBase + 9004) };
            Expect(MapSkyLayers.With(ErId, [toggle, other]).Select(t => t.Entity - (uint)ErId.EntityBase).SequenceEqual(new uint[] { 9003, 9004, 9599 }) && MapSkyLayers.With(ErId, new[] { toggle.Entity }).Count == 2,
                "what switches the sky switches its layers");
        }
        finally { MapSkyLayers.Clear(); }
    }

    private static void ObjectSkyLayersApart()
    {
        // The Profaned Capital's sky in small, as an object: a see-through layer that comes before the two-layer dome.
        var ds3 = DomeFlver();
        ds3.Materials.Add(new FLVER2.Material("ring", @"N:\FDP\data\Material\mtd\map\M[A]_al_NoLight.mtd", 0) { GXIndex = 0 });
        ds3.Materials[1].Textures.Add(new FLVER2.Texture("g_DiffuseTexture", @"N:\x\o008961_Aurora_03_a.tif", Vector2.One, 0, 0, 0, 0, 0));
        var ring = FLVER2.Read(ds3.Write()).Meshes[0];
        ring.MaterialIndex = 1;
        ds3.Meshes.Insert(0, ring);
        ds3.Nodes[0].Name = "o008961";
        var objbnd = new BND4 { Files = [new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\x\o008961.flver", ds3.Write())] };
        var (port, _) = VisualPort(legacy: true, dome: true);
        string Kinds(FLVER2 flver) => string.Join(" ", flver.Meshes.Select(m => port.Materials.Single(x => x.Name == flver.Materials[m.MaterialIndex].Name).Template.Kind));
        foreach (bool moving in new[] { false, true })
        {
            FLVER2 One(string name, bool layers) => FLVER2.Read(ObjectPort.ConvertBinder(objbnd, "o008961", name, port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1,
                moving ? new Dictionary<string, string> { ["o008961"] = name } : null, out _, converted: f => Expect(MapSkyLayers.Part(f, port.KindOf, layers), "it has layers to part")).Binder.Files.Single().Bytes);
            FLVER2 sky = One("AEG921_016", false), top = One("AEG924_016", true);
            Expect(Kinds(sky) == MapSkyDomes.Kind && Kinds(top) == "nolight-blend", $"the dome alone and its layer alone (moving {moving}): {Kinds(sky)} / {Kinds(top)}");
            Expect(sky.Nodes.Count == top.Nodes.Count && sky.Nodes.Any(n => n.Name == "AEG921_016") && top.Nodes.Any(n => n.Name == "AEG924_016"), "each on the object's nodes, named after itself");
            Expect(new[] { sky, top }.All(f => f.Materials.Count == 1 && MapValidate.CheckFlverDraw(f, port.TemplateLayouts()).ToList() is { Count: 0 }), "the validator accepts both");
        }
        var asset = new ObjectPort.Asset { Ds3Model = "o008961", Index = 1016, Name = "AEG921_016", Dome = true, Radius = 12000 };
        var layersAsset = new ObjectPort.Asset { Ds3Model = "o008961", Index = 4016, Name = "AEG924_016", LayersOf = asset };
        Expect(layersAsset.DrawRow == MapSkyDraw.LayerRowFor(MapSkyDraw.RowFor(12000)), $"the layers' row is half a kilometre before the sky's: {layersAsset.DrawRow}");
        asset.OtherState = true;
        Expect(layersAsset.DrawRow == MapSkyDraw.LayerRowFor(MapSkyDraw.OtherStateRow), "and stays with it behind every other sky");

        // In the layout: Gael's sky (switched by its groups), Archdragon Peak's (by its own number), one that nothing switches.
        uint Id(int local) => (uint)(ErId.EntityBase + local);
        var msb = new MSBE();
        MSBE.Part.Asset Add(string name, uint entity, uint group = 0)
        {
            var part = ObjectPort.NewPart();
            part.ModelName = name[..10];
            part.Name = part.UnkT54PartName = part.UnkPartNames[4] = part.UnkPartNames[5] = name;
            part.InstanceID = 9000;
            part.EntityID = entity;
            part.EntityGroupIDs = [group, 0, 0, 0, 0, 0, 0, 0];
            part.Position = new Vector3(1, 2, 3);
            msb.Parts.Assets.Add(part);
            return part;
        }
        var gael = Add("AEG921_016_9000", Id(1820), Id(6820));
        var peak = Add("AEG921_017_9000", Id(3850));
        Add("AEG921_018_9000", 0);
        Add("AEG920_001_9000", Id(1));
        var layers = new Dictionary<string, string> { ["AEG921_016"] = "AEG924_016", ["AEG921_017"] = "AEG924_017", ["AEG921_018"] = "AEG924_018" };
        try
        {
            var placed = MapSkyLayers.Place(msb, ErId, layers);
            MSBE.Part.Asset Of(string model) => msb.Parts.Assets.Single(a => a.ModelName == model);
            Expect(placed.Count == 3 && msb.Parts.Assets.Count == 7 && msb.Models.Assets.Count(m => m.Name.StartsWith("AEG924_", StringComparison.Ordinal)) == 3, $"one beside each sky: {string.Join("; ", placed)}");
            Expect(Of("AEG924_016") is { Name: "AEG924_016_9000", UnkT54PartName: "AEG924_016_9000", Position.Z: 3 } g && g.UnkPartNames[4] == g.Name && g.EntityGroupIDs[0] == Id(6820) && g.EntityID != gael.EntityID && g.EntityID != 0,
                "a copy of its sky under its own name and number, in its sky's groups");
            Expect(Of("AEG924_018").EntityID == 0 && Of("AEG924_018").EntityGroupIDs.All(x => x == 0), "no number for the layers of a sky without one");
            uint both = peak.EntityGroupIDs[0];
            Expect(EntityGroups.IsGroup(both) && Of("AEG924_017").EntityGroupIDs[0] == both && both != gael.EntityGroupIDs[1], $"Archdragon Peak's sky and its layers share a group: {both}");

            var script = new EMEVD(EMEVD.Game.Sekiro);
            var e = new EMEVD.Event(1);
            e.Instructions.AddRange([ScriptPoses.Enable((int)peak.EntityID, false), ScriptPoses.Enable((int)Id(1), true), ScriptPoses.Enable((int)Id(6820), true), ScriptPoses.Enable((int)peak.EntityID, true)]);
            e.Parameters.Add(new EMEVD.Parameter(3, 0, 0, 4));
            script.Events.Add(e);
            Expect(MapSkyLayers.SwitchTogether(script, ErId) == 1
                   && e.Instructions.Select(i => BitConverter.ToUInt32(i.ArgData, 0)).SequenceEqual([both, Id(1), Id(6820), peak.EntityID]) && e.Instructions[0].ArgData[4] == 0,
                "a line that switches the sky switches both; others, and one that takes its number from outside, stay");
            MapStates.Toggle toggle = new(MapStates.Kind.Asset, "o008960_0000", gael.EntityID, 1);
            Expect(MapSkyLayers.With(ErId, [toggle]).Select(t => (t.Kind, t.Entity)).SequenceEqual([(MapStates.Kind.Asset, gael.EntityID), (MapStates.Kind.Asset, Of("AEG924_016").EntityID)]),
                "a map state that shows the sky shows its layers");
        }
        finally { MapSkyLayers.Clear(); }
    }

    private static void CloudCardMasks()
    {
        // Two triangles of one mesh; the mask's coordinates lie 0.3 to the right of the albedo's on every corner.
        var mesh = SyntheticFlver(0x20014, "M[A]_al_m_NoLight_Opacity.mtd").Meshes[0];
        var uvs = mesh.Vertices.Select(v => new Vector2(v.UVs[0].X, v.UVs[0].Y)).ToArray();
        var span = new Vector2(uvs.Max(u => u.X) - uvs.Min(u => u.X), uvs.Max(u => u.Y) - uvs.Min(u => u.Y));
        var min = new Vector2(uvs.Min(u => u.X), uvs.Min(u => u.Y));
        var right = MapSkyFades.Shift(mesh, uvs, uvs.Select(u => u + new Vector2(0.3f, 0)).ToArray(), min, span);
        Expect(right.Raster is null && Near(right.Same.X, 0.3f) && Near(right.Same.Y, 0), $"an even offset is one number: {right.Same}");
        Expect(MapSkyFades.Shift(mesh, uvs, uvs, min, span) is { Raster: null } none && none.Same == Vector2.Zero, "the same coordinates have none");
        var wide = MapSkyFades.Shift(mesh, uvs, uvs.Select(u => u * 2).ToArray(), min, span);
        var corner = Vector2.Zero;
        Expect(wide.Raster is not null && Vector2.Distance(wide.At((uvs[0] - min) / span), uvs[0]) < 0.06f && Vector2.Distance(wide.At(new Vector2(0.25f, 0.25f)), min + span * 0.25f) < 0.06f,
            $"a mask of another shape follows its own coordinates over the mesh: {wide.At(new Vector2(0.25f, 0.25f))} at a quarter, {wide.At(corner)} at the corner");

        // The bake reads the mask there: white on its left half only, so an offset of half a tile swaps the halves.
        const int sz = 8;
        TPF.Texture Tex(string name, Func<int, byte> grey)
        {
            var px = new byte[sz * sz * 4];
            for (int i = 0; i < sz * sz; i++)
                (px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]) = (grey(i % sz), grey(i % sz), grey(i % sz), 255);
            return new TPF.Texture(name, 0, 0, WeaponTextures.Encode(px, sz, sz, BCnEncoder.Shared.CompressionFormat.Bc1, 71), TPF.TPFPlatform.PC);
        }
        var (cloud, mask) = (Tex("cloud", _ => 200), Tex("mask", x => x < sz / 2 ? (byte)255 : (byte)0));
        var recipe = new MapSkyFades.Recipe("nolight-opacity", "cloud", Vector2.One, "mask", Vector2.One, null, Vector2.One, Vector2.Zero, Vector2.One,
            Enumerable.Repeat((byte)255, MapSkyFades.FadeSize * MapSkyFades.FadeSize).ToArray());
        (byte Left, byte Right) Alpha(MapSkyFades.Recipe r)
        {
            var (p, w, _) = MapSkyFades.Decode(MapSkyFades.Build("card", r, t => t == "cloud" ? cloud : t == "mask" ? mask : null)!.Bytes);
            return (p![w / 4].a, p[w * 3 / 4].a);
        }
        var (plain, moved) = (Alpha(recipe), Alpha(recipe with { Mask1Uv = new MapSkyFades.UvShift(new Vector2(0.5f, 0)) }));
        Expect(plain is { Left: > 240, Right: < 15 } && moved is { Left: < 15, Right: > 240 }, $"the mask cuts where its own coordinates put it: {plain}, moved half a tile {moved}");
    }

    private static void CloudCardsDrift()
    {
        // DS3's tilings: the High Wall's, the Dreg Heap's silhouettes, its valley's (1.3 beside 3) and the Ringed City's.
        string Lengths(params float[][] tilings) => string.Join(" ", tilings.Select(t => MapCloudDrift.Repeat(t) is { } l ? l.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "none"));
        var lengths = Lengths([5, 3, 6], [3, 2, 1.5f], [0.25f, 0.25f, 1], [1.3f, 1.3f, 3], [2, 1.4f, 1.5f], [0.01f, 1, 1]);
        Expect(lengths == "1 2 4 2.31 3.5 none", $"the length after which all three textures come round: {lengths}");

        // Waves along u: one texture that moves carries the picture with it; a plain one's speed counts for nothing.
        static MapMasks.Mask Waves(float depth) => new(Enumerable.Range(0, 64 * 64).Select(i => 0.5f + depth * MathF.Sin((i % 64 + 0.5f) / 64 * MathF.Tau)).ToArray(), 64, 64);
        var (rough, plain) = (Waves(0.5f), Waves(0));
        var alone = MapCloudDrift.Follow([(rough, Vector2.One, Vector2.Zero, new Vector2(0.03f, 0)), (plain, Vector2.One, Vector2.Zero, new Vector2(-0.09f, 0))]);
        Expect(Math.Abs(alone.Drift.X - 0.03f) < 0.002f && alone.Kept > 0.99f, $"one moving texture: {alone}");
        var both = MapCloudDrift.Follow([(rough, Vector2.One, Vector2.Zero, new Vector2(0.03f, 0)), (rough, Vector2.One, Vector2.Zero, new Vector2(0.01f, 0))]);
        Expect(both.Drift.X is > 0.015f and < 0.025f && both.Kept is > 0.5f and < 1, $"two alike at two speeds: between them, and not all of the change: {both}");

        // A card through the port: DS3's fade in the third set of coordinates' bytes, three speeds, two masks.
        FLVER2 Card(Vector2 secondMask)
        {
            var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_al_m_NoLight_Opacity.mtd",
                ("Fujir_Nolight_OpacityBlend_snp_Texture2D_1_GSBlendMap_AlbedoMap_0", @"N:\x\m32_00_kumo_50_a.tif"),
                ("Fujir_Nolight_OpacityBlend_snp_Texture2D_4_GSBlendMap_OpacityTexture1", @"N:\x\m32_00_kumo_02_m.tif"),
                ("Fujir_Nolight_OpacityBlend_snp_Texture2D_5_GSBlendMap_OpacityTexture2", @"N:\x\m32_00_kumo_03_m.tif"));
            ds3.GXLists[0].Clear();
            ds3.GXLists[0].Add(new FLVER2.GXItem("GXMD", 162, MapUnlitLight.WriteGxmd([new(MapUnlitLight.ColourId, 11, [1, 1, 1, 1, 0.5f]), new(95, 2, [0.015f, 0]), new(100, 2, [0.02f, 0]), new(105, 2, [0.04f, 0.03f])])));
            ds3.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV, 1));
            ds3.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV, 2));
            ds3.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 3));
            float[] fades = [0, 0.4f, 1];
            for (int i = 0; i < 3; i++)
            {
                var v = ds3.Meshes[0].Vertices[i];
                var uv = new Vector3(i == 1 ? 2000 : 0, i == 2 ? 2000 : 0, 0);
                v.UVs.Clear();
                v.UVs.AddRange([uv, uv, uv * new Vector3(secondMask, 0) + new Vector3(614, 0, 0), new Vector3(fades[i], fades[i], 0), Vector3.Zero]);
            }
            return FLVER2.Read(ds3.Write());
        }
        var (port, hostBnd) = VisualPort(legacy: true);
        port.FarFog = new Dictionary<string, MapFarFog.Piece> { ["000100"] = FarPiece(DomeFog, IrithyllMapFog, 8000) };
        port.Masks = path => path.EndsWith("_a", StringComparison.Ordinal) ? plain : rough;
        var flver = ConvertOne(port, hostBnd, Card(Vector2.One));
        var drifts = flver.Meshes.Select(m => MapTextureDrift.Of(flver.GXLists, flver.Materials[m.MaterialIndex])).ToList();
        Expect(drifts.Count == 2 && drifts[0] == drifts[1] && drifts[0].X is > 0.02f and < 0.04f, $"the card and its fog take-off drift alike, between its masks' speeds: {string.Join(" ", drifts)}");
        var alphas = string.Join(" ", flver.Meshes[0].Vertices.Select(v => MathF.Round(v.Colors[0].A, 1).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Expect(alphas == "0 0.4 1", $"DS3's fade is in the vertices: {alphas}");
        var (name, recipe) = MapSkyFades.Recipes.Single(r => r.Value is { Repeats: true, Albedo: "m32_00_kumo_50_a", Mask2: "m32_00_kumo_03_m" });
        Expect(port.Textures.Contains(name) && recipe.UvSpan == Vector2.One && Near(recipe.Mask2Uv.Same.X, 614 / 2048f), $"on one texture that repeats, the second mask as far off as DS3 has it: {recipe.UvSpan} {recipe.Mask2Uv.Same}");
        Expect(port.Drift.Still.Count == 0 && port.SkyFades.Drifting.Count == 1 && port.SkyFades.Summary.Contains("1 soft cloud cards drift (m32_00_kumo_50_a 0.0"), $"counted: {port.SkyFades.Summary}");

        // Masks that lie on the card differently have no texture that repeats for both: baked as it stands.
        var (still, stillBnd) = VisualPort(legacy: true);
        var baked = ConvertOne(still, stillBnd, Card(new Vector2(0.3f, 0.3f)));
        Expect(MapTextureDrift.Of(baked.GXLists, baked.Materials[baked.Meshes[0].MaterialIndex]) == Vector2.Zero && still.Drift.Still.GetValueOrDefault("nolight-opacity") == 1
               && still.SkyFades.Drifting.Count == 0 && still.SkyFades.Cards == 1, $"stands still, and the log says so: {still.Drift.Summary}");

        // The texture: the masks at whole tiles, each once round, and no fade.
        const int sz = 8;
        TPF.Texture Tex(string n, Func<int, byte> grey)
        {
            var px = Enumerable.Range(0, sz * sz).SelectMany(i => new[] { grey(i % sz), grey(i % sz), grey(i % sz), (byte)255 }).ToArray();
            return new TPF.Texture(n, 0, 0, WeaponTextures.Encode(px, sz, sz, BCnEncoder.Shared.CompressionFormat.Bc1, 71), TPF.TPFPlatform.PC);
        }
        var (cloud, mask) = (Tex("cloud", _ => 200), Tex("mask", x => x < sz / 2 ? (byte)255 : (byte)0));
        var made = MapSkyFades.Build("tile", new MapSkyFades.Recipe("nolight-opacity", "cloud", Vector2.One, "mask", new Vector2(2, 1), null, Vector2.One, Vector2.Zero, Vector2.One, []),
            n => n == "cloud" ? cloud : mask)!;
        var (p, w, h) = MapSkyFades.Decode(made.Bytes);
        var row = string.Concat(Enumerable.Range(0, 4).Select(i => p![h / 2 * w + w * (2 * i + 1) / 8].a > 128 ? "1" : "0"));
        Expect(w == 16 && row == "1010", $"two tiles of the mask across, at the mask's own sharpness: {w} wide, {row}");
    }
}
