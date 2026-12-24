using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Offline checks for the 1.0.307 playtest's map 2: DS3's low-detail stand-ins drawn over the detailed pieces, and
/// the colosseum's red fog and colour grading over DS3's maps.
/// </summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> AtmosphereChecks()
    {
        yield return ("stand-ins: a skyline piece keeps the surface nothing else stands on, and the part over detail is cut from its model", StandInTrim);
        yield return ("stand-ins: a low-detail piece over detailed pieces it is never drawn with is left out; one with nothing under it stays", StandIns);
        yield return ("far views: a low-detail copy of an area with ordinary textures, drawn only from a lookout, is left out; the sky dome, a building shell and a piece drawn with most of what it covers stay", FarViews);
        yield return ("atmosphere: the slot's gparam takes DS3's sun and fog colours, Stormveil's fog amounts, no colour grading", Atmosphere);
        yield return ("atmosphere: the sun's direction turns with DS3's map offset, like the map's lamps and baked light", SunTurned);
        yield return ("light sets: parts name Elden Ring's sets (one set lights the whole frame; DS3's per-part sets flickered), and the draw params write any DS3 set something names", LightSets);
        yield return ("light sets: set 0, every set a map piece names and DS3's places carry DS3's own sun, second and local lights on the map's light scale, each once", Ds3OwnLights);
        yield return ("places: a DS3 place file is its base file with the variant's values over it (Midir's cave kept no light set 2 and drew black)", PlaceMerge);
    }

    /// <summary>
    /// Undead Settlement (map 3): DS3's light set 0 puts the sun at -0.51, 0.66 in the map's own space; the map offset
    /// turns the map -156 degrees into the layout, so the sun's yaw becomes 0.66 - 2.72 rad. Firelink Shrine (map 1)
    /// turns 28 degrees: its sun at yaw 89 degrees, which DS3's probes confirm in the map's space, comes out at 117.
    /// </summary>
    private static void SunTurned()
    {
        var m31 = MapAtmosphere.SunTurn(new Vector2(-0.51f, 0.66f), -156);
        Expect(m31.X == -0.51f && MathF.Abs(m31.Y - (0.66f - 156 * MathF.PI / 180)) < 1e-4f, $"map 3's sun yaw turned by the offset ({m31})");
        var m40 = MapAtmosphere.SunTurn(new Vector2(-0.58f, 1.55f), 28);
        Expect(MathF.Abs(m40.Y * 180 / MathF.PI - (1.55f * 180 / MathF.PI + 28)) < 0.01f, $"map 1's sun yaw 28 degrees on ({m40.Y * 180 / MathF.PI:0.0})");
        var wrap = MapAtmosphere.SunTurn(new Vector2(-0.5f, 3f), 90);
        Expect(wrap.Y >= -MathF.PI && wrap.Y <= MathF.PI && MathF.Abs(wrap.Y - (3f + MathF.PI / 2 - 2 * MathF.PI)) < 1e-4f, $"yaw kept within -pi..pi ({wrap.Y})");
        Expect(MapAtmosphere.SunTurn(new Vector2(-0.77f, -0.96f), 0) == new Vector2(-0.77f, -0.96f), "map 2 (no offset): DS3's angle as written");
        Expect(MathF.Abs(MapAtmosphere.SunHeight(new Vector2(-0.51f, 0)) - 29.2f) < 0.1f, "sun height in degrees");

        // Apply with the offset turns every value of the param.
        var host = new GPARAM();
        host.Groups.Add(G("LightSet", P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.873f, 0.873f), new Vector2(-0.873f, 0.873f))));
        var ds3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        ds3.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.51f, 0.66f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.97f, 0.95f, 0.93f, 1.5f))));
        var changes = MapAtmosphere.Apply(host, ds3, 0, -156);
        var angles = MapAtmosphere.Group(host, "LightSet")!.Params.Single(p => p.Name1 == "Directional Light Angle0").Values;
        Expect(angles.All(v => (Vector2)v == m31), "every sun angle value is the turned one");
        Expect(changes[0].Contains("turned -156 degrees with the map"), changes[0]);
    }

    /// <summary>
    /// Map 3 (m31_00) as DS3 lays it out: the settlement's detailed pieces are drawn from collisions 1 and 2, its far
    /// views (m903xxx: roofs and rock walls with ordinary textures) only from the lookout collision 3, which draws none of
    /// the settlement. The 1.0.366 playtest showed those far views as low-resolution polygons floating over the map.
    /// </summary>
    private static void FarViews()
    {
        var ds3 = new MSB3();
        for (int i = 0; i < 4; i++)
        {
            var c = new MSB3.Part.Collision { Name = $"h00000{i}_0000", ModelName = $"h00000{i}" };
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = 1u << i;
            ds3.Parts.Collisions.Add(c);
        }
        var meshes = new Dictionary<string, List<MapModelPort.MeshInfo>>(StringComparer.OrdinalIgnoreCase);
        void Piece(string name, Vector3 position, float half, float height, string albedo, int vertices, uint groups)
        {
            var model = name[..7];
            var p = new MSB3.Part.MapPiece { Name = name, ModelName = model, Position = position };
            Array.Clear(p.DrawGroups);
            p.DrawGroups[0] = groups;
            ds3.Parts.MapPieces.Add(p);
            meshes[MapPorter.ModelNumber(model)] = [new MapModelPort.MeshInfo("M[ARSN]_l", "opaque", vertices, new Vector3(2 * half, height, 2 * half), albedo)
                { Min = new Vector3(-half, 0, -half), Max = new Vector3(half, height, half) }];
        }
        // The settlement: 12 detailed pieces of 3,000 vertices, drawn from collisions 1 and 2.
        for (int i = 0; i < 12; i++)
            Piece($"m0000{i:D2}_1000", new Vector3(-110 + i * 20, 5, 0), 5, 10, "m31_00_roof_01_a", 3000, 0b0110);
        // Its far view: 2,000 vertices over the whole settlement, drawn only from the lookout (collision 3).
        Piece("m903400_9500", Vector3.Zero, 200, 100, "m30_00_m31_00_roof_01_a", 2000, 0b1000);
        // The sky dome covers everything too, but is drawn from collisions 0 to 2 (with the settlement).
        Piece("m009000_9000", Vector3.Zero, 9000, 3000, "m31_00_sky_a", 1600, 0b0111);
        // A building shell far from the settlement, drawn from the lookout, around 12 small inside pieces drawn
        // from collision 0: the inside has less than ten times its vertices, so it is not a stand-in for it.
        for (int i = 0; i < 12; i++)
            Piece($"m0001{i:D2}_1000", new Vector3(2000 + i * 2, 1, 0), 0.5f, 1, "m31_00_floor_a", 400, 0b0001);
        Piece("m002000_1000", new Vector3(2010, 0, 0), 30, 20, "m31_00_brickwall_11_a", 5000, 0b1000);
        // A cliff over 12 pieces it is never drawn with (60,000 vertices) and 30 it is drawn with (90,000).
        for (int i = 0; i < 12; i++)
            Piece($"m0002{i:D2}_1000", new Vector3(-4000 + i * 10, 5, 0), 2, 4, "m31_00_rock_a", 5000, 0b0010);
        for (int i = 0; i < 30; i++)
            Piece($"m0003{i:D2}_1000", new Vector3(-4000 + i * 4, 5, 20), 2, 4, "m31_00_rock_a", 3000, 0b0001);
        Piece("m009210_9000", new Vector3(-3900, 0, 0), 300, 100, "m31_00_enkei_cliff_00_a", 1000, 0b0001);

        var result = MapStandIns.Find(ds3, meshes, new HashSet<string>());
        var lines = string.Join(" | ", result.Lines);
        Expect(result.LeftOut.SetEquals(["m903400_9500"]) && result.FarViews.SetEquals(["m903400_9500"]), "only the far view is left out: " + lines);
        Expect(result.Verdicts.Single(v => v.Part == "m903400_9500") is { FarView: true, Covered: 12, CoveredVertices: 36000, InsideVertices: 36000 }, lines);
        Expect(result.Verdicts.All(v => v.Part != "m009000_9000"), "the sky dome, drawn with the settlement, is not even near the test: " + lines);
        Expect(result.Verdicts.Single(v => v.Part == "m002000_1000") is { LeftOut: false } shell && shell.Reason.Contains("10 times"), "the shell stays: " + lines);
        Expect(result.Verdicts.Single(v => v.Part == "m009210_9000") is { LeftOut: false, CoveredVertices: 60000, InsideVertices: 150000 } cliff
               && cliff.Reason.Contains("most of the detail"), "the cliff drawn with most of what it covers stays: " + lines);
        Expect(result.Summary.EndsWith("far views: 1 left out (m903400_9500)"), result.Summary);
        Expect(MapStandIns.IsFarView(100, 9, 100000, 100000).FarView == false && MapStandIns.IsFarView(100, 10, 1000, 1000).FarView, "the thresholds");

        var report = MapPorter.PieceReport(ds3, VisualPort().Port, new HashSet<string>(), result.LeftOut, result.FarViews);
        Expect(report.Split('\n').Any(l => l.StartsWith("m903400_9500\tm903400\tleft out: far view")), "the piece report names a far view");
    }

    private static void StandInTrim()
    {
        // A stand-in wall 80 m long (x 0..80), 8 quads of 10 m; a detailed wall 1 m in front of its first 40 m.
        static FLVER2 Wall(float from, float to, float z, float step)
        {
            var mesh = new FLVER2.Mesh();
            var faces = new FLVER2.FaceSet { Flags = FLVER2.FaceSet.FSFlags.None, TriangleStrip = false, Indices = [] };
            var lod = new FLVER2.FaceSet { Flags = FLVER2.FaceSet.FSFlags.LodLevel1, TriangleStrip = false, Indices = [] };
            for (float x = from; x < to; x += step)
            {
                int b = mesh.Vertices.Count;
                foreach (var p in new[] { new Vector3(x, 0, z), new Vector3(x + step, 0, z), new Vector3(x + step, 10, z), new Vector3(x, 10, z) })
                    { var v = new FLVER.Vertex(); v.Positions.Add(p); mesh.Vertices.Add(v); }
                faces.Indices.AddRange([b, b + 1, b + 2, b, b + 2, b + 3]);
                lod.Indices.AddRange([b, b + 1, b + 2]);
            }
            mesh.FaceSets.Add(faces);
            mesh.FaceSets.Add(lod);
            var f = new FLVER2();
            f.Meshes.Add(mesh);
            return f;
        }
        var standIn = Wall(0, 80, 0, 10);
        var detail = Wall(0, 40, 1, 40);
        var grid = new HashSet<long>();
        foreach (var t in MapStandInTrim.Triangles(detail, Matrix4x4.Identity))
            MapStandInTrim.Mark(grid, t, new Vector3(-10), new Vector3(100));
        var m = MapStandInTrim.Judge("m900000_1000", MapStandInTrim.Triangles(standIn, Matrix4x4.Identity), grid, 1);
        Expect(m.Triangles == 16 && m.CoveredTriangles == 8 && Math.Abs(m.Share - 0.5) < 0.01 && m.Cut && !m.LeftOut, m.Line);
        int cut = MapStandInTrim.Trim(standIn, Matrix4x4.Identity, grid);
        Expect(cut == 8 && standIn.Meshes[0].FaceSets[0].Indices.Count == 24 && standIn.Meshes[0].FaceSets[1].Indices.Count == 12,
            $"cut {cut}, close-up {standIn.Meshes[0].FaceSets[0].Indices.Count}, far {standIn.Meshes[0].FaceSets[1].Indices.Count}");
        Expect(standIn.Meshes[0].FaceSets[0].Indices.All(i => standIn.Meshes[0].Vertices[i].Position.X >= 40), "the part kept is the part with nothing in front of it");
        // Wholly covered: a true stand-in, left out; nothing near: kept whole; a face set cut to nothing keeps one flat triangle.
        var all = MapStandInTrim.Judge("a", MapStandInTrim.Triangles(Wall(0, 40, 0, 10), Matrix4x4.Identity), grid, 1);
        var none = MapStandInTrim.Judge("b", MapStandInTrim.Triangles(Wall(200, 240, 0, 10), Matrix4x4.Identity), grid, 1);
        Expect(all.LeftOut && !none.LeftOut && !none.Cut, all.Line + " | " + none.Line);
        var gone = Wall(0, 40, 0, 10);
        MapStandInTrim.Trim(gone, Matrix4x4.Identity, grid);
        Expect(gone.Meshes[0].FaceSets.All(f => f.Indices.SequenceEqual([0, 0, 0])), "an emptied face set keeps one flat triangle");
    }

    private static void StandIns()
    {
        var ds3 = new MSB3();
        for (int i = 0; i < 4; i++)
        {
            var c = new MSB3.Part.Collision { Name = $"h00000{i}_0000", ModelName = $"h00000{i}" };
            Array.Clear(c.DispGroups);
            c.DispGroups[0] = 1u << i;
            ds3.Parts.Collisions.Add(c);
        }
        var meshes = new Dictionary<string, List<MapModelPort.MeshInfo>>(StringComparer.OrdinalIgnoreCase);
        void Piece(string model, Vector3 position, Vector3 min, Vector3 max, string albedo, int vertices, uint groups, float rotY = 0)
        {
            var p = new MSB3.Part.MapPiece { Name = model + "_1000", ModelName = model, Position = position, Rotation = new Vector3(0, rotY, 0) };
            Array.Clear(p.DrawGroups);
            p.DrawGroups[0] = groups;
            ds3.Parts.MapPieces.Add(p);
            meshes[MapPorter.ModelNumber(model)] = [new MapModelPort.MeshInfo("M[ARSN]_l", "opaque", vertices, max - min, albedo) { Min = min, Max = max }];
        }
        // As m30_00 has them: a hall stand-in drawn from collision 0, the detailed hall drawn from collisions 1 and 2.
        Piece("m900060", Vector3.Zero, new Vector3(-50, 0, -50), new Vector3(50, 30, 50), "m30_00_low_hall_01_a", 10000, 0b0001);
        for (int i = 0; i < 4; i++)
            Piece($"m00010{i}", new Vector3(-30 + i * 20, 5, 0), new Vector3(-5, 0, -5), new Vector3(5, 10, 5), "m30_00_wall_a", 3000, 0b0110);
        // A castle stand-in (m980xxx) with only far scenery inside, drawn from the same collision as the stand-in.
        Piece("m980000", new Vector3(500, 0, 0), new Vector3(-50, 0, -50), new Vector3(50, 80, 50), "m30_00_low_Castlewall_01_a", 20000, 0b0001);
        Piece("m000200", new Vector3(500, 10, 0), new Vector3(-5, 0, -5), new Vector3(5, 10, 5), "m30_00_tree_a", 2000, 0b1001);
        // A stand-in drawn from no collision, and one turned 90 degrees whose box is long on z only after turning.
        Piece("m900300", new Vector3(-500, 0, 0), new Vector3(-50, 0, -50), new Vector3(50, 30, 50), "m30_00_low_billding_01_a", 100, 0);
        Piece("m900400", new Vector3(0, 0, 1000), new Vector3(-100, 0, -5), new Vector3(100, 20, 5), "m30_00_low_etower_01_a", 1000, 0b0001, 90);
        for (int i = 0; i < 3; i++)
            Piece($"m00030{i}", new Vector3(0, 5, 950 + i * 40), new Vector3(-2, 0, -2), new Vector3(2, 4, 2), "m30_00_floor_a", 500, 0b1000);
        // A piece that is mostly ordinary texture with a little low detail is not a stand-in.
        ds3.Parts.MapPieces.Add(new MSB3.Part.MapPiece { Name = "m900500_0000", ModelName = "m900500" });
        meshes["900500"] = [new("M[ARSN]_l", "opaque", 900, Vector3.One, "m30_00_ground_06_a") { Max = Vector3.One }, new("M[ARSN]_l", "opaque", 100, Vector3.One, "m30_00_low_x_a") { Max = Vector3.One }];

        Expect(MapStandIns.IsLowTexture("m30_00_low_hall_01_a") && MapStandIns.IsLowTexture("m30_00_o008814_low_tree_01_a")
               && !MapStandIns.IsLowTexture("m30_00_lower_wall_a") && !MapStandIns.IsLowTexture("m30_00_wall_a"), "low texture names");
        var result = MapStandIns.Find(ds3, meshes, new HashSet<string>());
        var left = result.LeftOut;
        Expect(left.Contains("m900060_1000"), "the hall stand-in over the detailed hall is left out: " + string.Join(" | ", result.Lines));
        Expect(!left.Contains("m980000_1000"), "the castle stand-in that shares a collision with what is inside it stays");
        Expect(!left.Contains("m900300_1000"), "a stand-in drawn from no collision stays");
        Expect(left.Contains("m900400_1000"), "a turned stand-in is placed by its rotation: " + string.Join(" | ", result.Lines));
        Expect(!left.Contains("m900500_0000") && result.Verdicts.All(v => v.Part != "m900500_0000"), "a mostly ordinary piece is not judged");
        Expect(result.Verdicts.Count == 4 && result.Summary.StartsWith("low-detail stand-ins: 2 left out, 2 kept"), result.Summary);
        Expect(MapStandIns.Find(ds3, meshes, new HashSet<string> { "m900060_1000" }).Verdicts.All(v => v.Part != "m900060_1000"), "a piece already left out is not judged");

        // The piece report says why.
        var report = MapPorter.PieceReport(ds3, VisualPort().Port, new HashSet<string>(), left);
        Expect(report.Split('\n').Any(l => l.StartsWith("m900060_1000\tm900060\tleft out: low detail stand-in")), "the piece report names a stand-in");
    }

    private static GPARAM.Param P(string name, GPARAM.ParamType type, params object[] values)
    {
        var p = new GPARAM.Param(name, name, type);
        for (int i = 0; i < values.Length; i++)
        {
            p.Values.Add(values[i]);
            p.ValueIDs.Add(i * 100);
        }
        return p;
    }

    private static GPARAM.Group G(string name, params GPARAM.Param[] ps)
    {
        var g = new GPARAM.Group(name + " ParamEditor", name);
        g.Params.AddRange(ps);
        return g;
    }

    /// <summary>
    /// m51_00_0200 (Darkeater Midir's cave) holds light set 100 and a blue fog 0 only. Laid over m51_00_0000 the place
    /// keeps sets 0 and 2 from the base file, takes the variant's set 100 and fog 0, keeps the base file's fog row 2,
    /// and an empty variant group changes nothing.
    /// </summary>
    private static void PlaceMerge()
    {
        static GPARAM.Param D(string name, GPARAM.ParamType type, params (int Id, object Value)[] values)
        {
            var p = new GPARAM.Param(name, name, type);
            foreach (var (id, v) in values)
            {
                p.Values.Add(v);
                p.ValueIDs.Add(id);
            }
            return p;
        }
        var baseFile = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        baseFile.Groups.Add(G("LightSet",
            D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(0.94f, 0.91f, 0.69f, 2)), (2, new Vector4(0.35f, 0.78f, 1, 0)), (100, new Vector4(1, 0.97f, 0.92f, 1.8f)))));
        baseFile.Groups[0].Comments.AddRange(["MAP_メイン:Outside", "闇ドラゴンエリア", "キャラ_メイン"]);
        baseFile.Groups.Add(G("FogParamEditor",
            D("Fog-Color", GPARAM.ParamType.Float4, (0, new Vector4(0.6f, 0.6f, 0.51f, 0.13f)), (2, new Vector4(0.2f, 0.31f, 0.37f, 0.65f)))));
        baseFile.Groups.Add(G("Env Map:Editor", D("Env Map: ColorScale", GPARAM.ParamType.Float, (100, 1f))));
        var variant = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        variant.Groups.Add(G("LightSet",
            D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (100, new Vector4(0.8f, 0.91f, 1, 0.5f)), (150, new Vector4(1, 1, 1, 0.2f)))));
        variant.Groups.Add(G("FogParamEditor",
            D("Fog-Color", GPARAM.ParamType.Float4, (0, new Vector4(0.12f, 0.24f, 0.39f, 0.8f)))));
        variant.Groups.Add(G("Env Map:Editor", D("Env Map: ColorScale", GPARAM.ParamType.Float)));

        var merged = MapAtmosphere.MergePlace(baseFile, variant);
        var light = MapAtmosphere.Group(merged, "LightSet")!.Params[0];
        Expect(light.ValueIDs.SequenceEqual([0, 2, 100, 150]), $"the place keeps the base file's sets 0 and 2 and adds the variant's 150 in order ({string.Join(",", light.ValueIDs)})");
        Expect(((Vector4)light.Values[2]).W == 0.5f && ((Vector4)light.Values[1]).Z == 1, "the variant's set 100 replaces the base file's; set 2 stays DS3's");
        Expect(MapAtmosphere.Group(merged, "LightSet")!.Comments.Count == 4, "the set names follow the added ID");
        var fog = MapAtmosphere.Group(merged, "FogParamEditor")!.Params[0];
        Expect(((Vector4)fog.Values[0]).W == 0.8f && ((Vector4)fog.Values[1]).W == 0.65f, "the variant's fog 0 replaces the base file's; fog row 2 stays");
        Expect(MapAtmosphere.Group(merged, "Env Map:Editor")!.Params[0].Values.Count == 1, "an empty variant group changes nothing");
    }

    /// <summary>
    /// The Cathedral of the Deep's case (BS3-4, 2026-12-23): DS3 set 0 has a pale blue second light of 0.3 and its
    /// second local light switched on but black; a room set (30, no sun) is lit by a local light of 1.7 alone; the
    /// place file turns set 0's second local light pale blue at 0.2 and its sun down from 3.8 to 1.5. The slot (the light
    /// reference's sets 0 and 100) has a second light of 0.25 and 0.5 and a second local light of 0.5 switched off. A
    /// map piece also names set 130 (the High Wall's 130 to 138), which DS3's numbering would call a character set.
    /// </summary>
    private static void Ds3OwnLights()
    {
        GPARAM Slot()
        {
            var h = new GPARAM { Game = GPARAM.GPGame.Sekiro, Unk0D = true, Unk40 = 6.5f, Unk50 = 24 };
            h.Groups.Add(G("LightSet",
                P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.52f, 1.57f), new Vector2(-0.52f, 1.57f)),
                P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.9f, 0.95f, 0.9f, 0.5f), new Vector4(0.9f, 0.95f, 0.9f, 0.5f)),
                P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.79f, 0.91f, 0.94f, 0.25f), new Vector4(0.68f, 0.78f, 1, 0.5f)),
                P("Directional Light SpecColor1", GPARAM.ParamType.Float4, new Vector4(0.79f, 0.91f, 0.94f, 0.25f), new Vector4(0.68f, 0.78f, 1, 0.5f)),
                P("Directional Light LocalLight DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.76f, 0.82f, 1, 0), new Vector4(0.76f, 0.82f, 1, 0)),
                P("Directional Light LocalLight DiffColor2", GPARAM.ParamType.Float4, new Vector4(0.845f, 0.871f, 1, 0.5f), new Vector4(0.885f, 0.845f, 1, 0.5f)),
                P("Directional Light LocalLight Angle2", GPARAM.ParamType.Float2, new Vector2(0, 0), new Vector2(0, 0)),
                P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, false, false),
                P("Directional Enable LocalLight2", GPARAM.ParamType.BoolA, false, false)));
            // A second value of set 0's switch, for another time of day (m45_00 has four).
            var local2 = h.Groups[0].Params.Single(p => p.Name1 == "Directional Enable LocalLight2");
            local2.ValueIDs.Add(0);
            local2.Values.Add(false);
            h.Groups[0].Comments.AddRange(["", ""]);
            h.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0, 100] });
            return h;
        }
        static GPARAM.Param D(string name, GPARAM.ParamType type, params (int Id, object Value)[] values)
        {
            var p = new GPARAM.Param(name, name, type);
            foreach (var (id, v) in values)
            {
                p.Values.Add(v);
                p.ValueIDs.Add(id);
            }
            return p;
        }
        GPARAM Ds3(bool place, float? sun = null)
        {
            var d = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
            d.Groups.Add(G("LightSet",
                D("Directional Light Angle0", GPARAM.ParamType.Float2, (0, new Vector2(-0.61f, -2.65f)), (30, new Vector2(-0.61f, -2.65f)), (130, new Vector2(-0.4f, 1))),
                D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(1, 0.82f, 0.65f, sun ?? (place ? 1.5f : 3.8f))), (30, new Vector4(1, 1, 1, 0)), (130, new Vector4(1, 0.9f, 0.8f, 40))),
                D("Directional Light DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.69f, 0.79f, 1, 0.3f)), (30, new Vector4(0.62f, 0.77f, 1, 0)), (130, new Vector4(0.5f, 0.6f, 1, 0.7f))),
                D("Directional Light SpecColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.69f, 0.79f, 1, 0.3f)), (30, new Vector4(0.62f, 0.77f, 1, 0))),
                D("Directional Light LocalLight DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0, 0, 0, 1)), (30, new Vector4(0.81f, 0.88f, 1, 1.7f))),
                D("Directional Light LocalLight DiffColor2", GPARAM.ParamType.Float4, (0, place ? new Vector4(0.752f, 0.907f, 1, 0.2f) : new Vector4(0, 0, 0, 1)), (30, new Vector4(0, 0, 0, 1))),
                D("Directional Light LocalLight Angle2", GPARAM.ParamType.Float2, (0, new Vector2(-1.2f, 0.4f)), (30, new Vector2(0, 0))),
                D("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, (0, true), (30, true)),
                D("Directional Enable LocalLight2", GPARAM.ParamType.BoolA, (0, true), (30, false))));
            d.Groups[0].Comments.AddRange(["", ""]);
            return d;
        }
        var reference = Slot();
        float scale = MapLightScale.For(reference, null, Ds3(false)).Light;
        Expect(scale is > 0.3f and < 0.5f, $"the map's light scale {scale}");
        object V(GPARAM g, string name, int id) => MapLightSets.ValueOf(MapAtmosphere.Group(g, "LightSet")!, name, id)!;
        bool Near(float a, float b) => MathF.Abs(a - b) < 1e-3f;

        // The base file.
        var baseSlot = Slot();
        var baseChanges = MapAtmosphere.Apply(baseSlot, Ds3(false), 0, 0, [0, 30, 130], characterSets: new HashSet<int>(), lightReference: reference);
        var sun = (Vector4)V(baseSlot, "Directional Light DiffColor0", 0);
        Expect(Near(sun.W, 3.8f * scale) && Near(sun.X, 1) && Near(sun.Y, 0.82f), $"set 0's sun is DS3's on the map's scale: {sun}");
        var shared = (Vector4)V(baseSlot, "Directional Light DiffColor0", 130);
        Expect(Near(shared.W, 40 * scale) && Near(shared.Y, 0.9f) && Near(((Vector4)V(baseSlot, "Directional Light DiffColor1", 130)).W, 0.7f * scale)
               && (Vector2)V(baseSlot, "Directional Light Angle0", 130) == new Vector2(-0.4f, 1),
            $"set 130, which a map piece names, has DS3's lights (no cap), not the character set's: {shared}");
        var noSun = Slot();
        MapAtmosphere.Apply(noSun, Ds3(false, sun: 0), 0, 0, [0, 30], lightReference: reference);
        Expect(((Vector4)V(noSun, "Directional Light DiffColor0", 0)).W == 0, "a map whose sun DS3 leaves at 0 (the Catacombs) has none");
        var fill = (Vector4)V(baseSlot, "Directional Light DiffColor1", 0);
        Expect(Near(fill.W, 0.3f * scale) && fill.Z == 1 && Near(fill.X, 0.69f) && Near(((Vector4)V(baseSlot, "Directional Light SpecColor1", 0)).W, 0.3f * scale),
            $"set 0's second light is DS3's pale blue 0.3 on the map's scale, not the reference's 0.25 nor off: {fill}");
        Expect(MapLightSets.Strength((Vector4)V(baseSlot, "Directional Light LocalLight DiffColor2", 0)) < 1e-4f && (bool)V(baseSlot, "Directional Enable LocalLight2", 0),
            "set 0's second local light takes DS3's switch and DS3's black: it gives no light");
        Expect(((Vector4)V(baseSlot, "Directional Light DiffColor1", 100)).W == 0, "the character set keeps the reference's second light off (#511)");
        var room = (Vector4)V(baseSlot, "Directional Light LocalLight DiffColor1", 30);
        Expect(Near(room.W, 1.7f * scale) && Near(room.X, 0.81f) && (bool)V(baseSlot, "Directional Enable LocalLight1", 30)
               && ((Vector4)V(baseSlot, "Directional Light DiffColor0", 30)).W == 0 && ((Vector4)V(baseSlot, "Directional Light DiffColor1", 30)).W == 0,
            $"the room (no sun, no second light) is lit by DS3's own local light on the map's scale: {room}");
        Expect(baseChanges.Any(c => c.StartsWith("set 0's lights are DS3's") && c.Contains("sun 1 0.82 0.65") && c.Contains("fill 0.69 0.79 1"))
               && baseChanges.Any(c => c.Contains("DS3's own lights x") && c.Contains("30 (local 1 0.81 0.88 1")),
            string.Join(" | ", baseChanges));

        // The place file: set 0's second local light is DS3's place's, not the reference's switched-off 0.5.
        var placeSlot = Slot();
        var placeDs3 = Ds3(true);
        MapAtmosphere.Apply(placeSlot, placeDs3, 0, 0, [0, 30], lightReference: reference, ds3Base: Ds3(false));
        var local2 = (Vector4)V(placeSlot, "Directional Light LocalLight DiffColor2", 0);
        Expect(Near(local2.W, 0.2f * scale) && Near(local2.Y, 0.907f) && (bool)V(placeSlot, "Directional Enable LocalLight2", 0),
            $"the place's pale blue 0.2 on the map's scale, switched on: {local2} (was the reference's 0.5)");
        var switches = MapAtmosphere.Group(placeSlot, "LightSet")!.Params.Single(p => p.Name1 == "Directional Enable LocalLight2");
        Expect(switches.Values.Where((_, i) => switches.ValueIDs[i] == 0).All(v => (bool)v), "DS3's switch goes to every time of day");
        Expect(Near(((Vector4)V(placeSlot, "Directional Light DiffColor1", 0)).W, 0.3f * scale), "the place's second light is DS3's, taken once");
        Expect(Near(((Vector4)V(placeSlot, "Directional Light DiffColor0", 0)).W, 1.5f * scale),
            $"the place's sun is DS3's 1.5, not that less the base's 3.8 again (none): {V(placeSlot, "Directional Light DiffColor0", 0)}");
    }

    private static void LightSets()
    {
        // The Painted World: host m45_00 sets 0 and 100 (sun 0.6); DS3 m45_00 set 0 (sun 0.8), set 1 "for darkness"
        // (no light at all: Friede's hall), set 111 (Friede's own light) and a made-up set 4 with a sun far past set 0's.
        // Elden Ring's draw params read as the Sekiro format.
        var host = new GPARAM { Game = GPARAM.GPGame.Sekiro, Unk0D = true, Unk40 = 6.5f, Unk50 = 24 };
        host.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.52f, 1.57f), new Vector2(-0.52f, 1.57f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.94f, 0.9f, 0.6f), new Vector4(1, 0.94f, 0.9f, 0.6f)),
            P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.67f, 0.78f, 1, 0.1f), new Vector4(1, 1, 1, 0.05f)),
            P("Directional Light Sharpness0", GPARAM.ParamType.Float, 0.3f, 0.3f),
            P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, true, false)));
        host.Groups[0].Comments.AddRange(["", ""]);
        foreach (var p in host.Groups[0].Params)
            p.TimeOfDay = [.. p.Values.Select(_ => 0f)];
        host.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0, 100] });
        var ds3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        GPARAM.Param D(string name, GPARAM.ParamType type, params (int Id, object Value)[] values)
        {
            var p = new GPARAM.Param(name, name, type);
            foreach (var (id, v) in values)
            {
                p.Values.Add(v);
                p.ValueIDs.Add(id);
            }
            return p;
        }
        ds3.Groups.Add(G("LightSet",
            D("Directional Light Angle0", GPARAM.ParamType.Float2, (0, new Vector2(-0.79f, -1.22f)), (1, new Vector2(-0.51f, 0.66f)), (4, new Vector2(-0.3f, 0)), (111, new Vector2(-0.79f, -1.57f))),
            D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(0.81f, 0.9f, 1, 0.8f)), (1, new Vector4(1, 1, 1, 0)), (4, new Vector4(1, 0.86f, 0.66f, 13.4f)), (111, new Vector4(1, 1, 1, 0))),
            D("Directional Light DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.62f, 0.77f, 1, 0.3f)), (1, new Vector4(0.6f, 0.71f, 1, 0)), (4, new Vector4(0, 0, 0, 5)), (111, new Vector4(0.91f, 0.96f, 1, 0.8f))),
            D("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, (0, true), (1, true), (4, false), (111, true))));
        ds3.Groups[0].Comments.AddRange(["MAP_メイン:Outside", "暗闇用", "", "ボス_娘　戦闘"]);

        var changes = MapAtmosphere.Apply(host, ds3, 0, 0, [0, 1, 4, 100, 111, 120, 999], characterSets: new HashSet<int> { 4, 111 });
        var light = MapAtmosphere.Group(host, "LightSet")!;
        Vector4 Colour(string name, int id) { var p = light.Params.Single(x => x.Name1 == name); return (Vector4)p.Values[p.ValueIDs.IndexOf(id)]; }
        Expect(light.Params.All(p => p.ValueIDs.SequenceEqual([0, 1, 4, 100, 111])), $"sets 1, 4 and 111 added in ID order; 100 stays the host's; 120 and 999 (not in DS3) left out ({string.Join(",", light.Params[0].ValueIDs)})");
        Expect(host.Unk3s[0].ValueIDs.SequenceEqual([0, 1, 4, 100, 111]) && light.Comments.Count == 5 && light.Comments[1].Contains("暗闇用"), "the group's ID list and comments follow");
        // Set 0 takes DS3's colours and keeps the host's strengths. A set DS3 gives no sun (1, Friede's hall) has none
        // here either, and its second light is DS3's own at the slot's scale (the slot's sun 0.6 over DS3's 0.8); a
        // character set copies set 100.
        Expect(Colour("Directional Light DiffColor0", 0) == new Vector4(0.81f, 0.9f, 1, 0.6f) && Colour("Directional Light DiffColor1", 0) == new Vector4(0.62f, 0.77f, 1, 0.1f),
            $"set 0's sun and second light have DS3's colours at the host's strengths ({Colour("Directional Light DiffColor0", 0)} / {Colour("Directional Light DiffColor1", 0)})");
        Expect(changes.Any(c => c.StartsWith("light colours of set 0 from DS3's set 0") && c.Contains("DiffColor0 1.00 0.94 0.90 -> 0.81 0.90 1.00")), string.Join(" | ", changes));
        Expect(Colour("Directional Light DiffColor0", 1).W == 0 && Colour("Directional Light DiffColor1", 1) == new Vector4(0.6f, 0.71f, 1, 0),
            $"a room DS3 lights without a sun (1, Friede's dark hall) has no sun and DS3's own second light ({Colour("Directional Light DiffColor0", 1)} / {Colour("Directional Light DiffColor1", 1)})");
        Expect(Colour("Directional Light DiffColor1", 111) == new Vector4(1, 1, 1, 0.05f) && Colour("Directional Light DiffColor1", 4) == new Vector4(1, 1, 1, 0.05f),
            "a character set (111 and 4, named only by characters) is a copy of the host's set 100");
        Expect(Colour("Directional Light DiffColor0", 100) == new Vector4(1, 0.94f, 0.9f, 0.6f), "the host's set 100 is untouched");
        var enable = light.Params.Single(p => p.Name1 == "Directional Enable LocalLight1");
        Expect((bool)enable.Values[enable.ValueIDs.IndexOf(1)] && !(bool)enable.Values[enable.ValueIDs.IndexOf(111)], "the local light switches follow the copied set, not DS3's");
        var sharp = light.Params.Single(p => p.Name1 == "Directional Light Sharpness0");
        Expect(sharp.Values.All(v => (float)v == 0.3f), "sharpness stays the host's");
        var angle = light.Params.Single(p => p.Name1 == "Directional Light Angle0");
        Expect((Vector2)angle.Values[angle.ValueIDs.IndexOf(0)] == new Vector2(-0.79f, -1.22f) && (Vector2)angle.Values[angle.ValueIDs.IndexOf(1)] == new Vector2(-0.51f, 0.66f)
               && (Vector2)angle.Values[angle.ValueIDs.IndexOf(111)] == new Vector2(-0.79f, -1.57f), "each set keeps its own DS3 sun direction");
        Expect(changes.Any(c => c.Contains("DS3 light sets 1 (暗闇用), 4, 111 (ボス_娘　戦闘) added") && c.Contains("rooms without a sun: 1)") && c.Contains("character and floor sets 4, 111 are copies of set 100")), string.Join(" | ", changes));
        Expect(changes.Any(c => c.Contains("strengths and occlusion weights are the light reference's")), string.Join(" | ", changes));
        var back = GPARAM.Read(host.Write());
        Expect(MapAtmosphere.Group(back, "LightSet")!.Params.All(p => p.Values.Count == 5), "the file reads back");

        var mixed = new MSBE();
        var hallPiece = new MSBE.Part.MapPiece();
        hallPiece.Gparam.LightSetID = 111;
        var friede = new MSBE.Part.Enemy();
        friede.Gparam.LightSetID = 111;
        var father = new MSBE.Part.Enemy();
        father.Gparam.LightSetID = 120;
        mixed.Parts.MapPieces.Add(hallPiece);
        mixed.Parts.Enemies.AddRange([friede, father]);
        Expect(MapLightSets.CharacterOnly(mixed).SetEquals([120]), "only sets no map piece names count as character sets");

        // DS3's floor sets (m30_00: 50 outdoors, 51 indoors) are copies of the host's set 100; a floor DS3 lights
        // without a sun has none (Firelink's halls: the player stood sunlit beside dark walls on 1.0.931).
        var floorHost = new GPARAM { Game = GPARAM.GPGame.Sekiro, Unk0D = true, Unk40 = 6.5f, Unk50 = 24 };
        floorHost.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.52f, 1.57f), new Vector2(-0.52f, 1.57f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.94f, 0.9f, 0.6f), new Vector4(1, 0.94f, 0.9f, 0.6f)),
            P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.67f, 0.78f, 1, 0.1f), new Vector4(1, 1, 1, 0.05f))));
        floorHost.Groups[0].Comments.AddRange(["", ""]);
        floorHost.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0, 100] });
        var floorDs3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        floorDs3.Groups.Add(G("LightSet",
            D("Directional Light Angle0", GPARAM.ParamType.Float2, (0, new Vector2(-0.79f, -1.22f)), (50, new Vector2(-0.6f, 1f)), (51, new Vector2(-0.4f, 0.5f))),
            D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(0.81f, 0.9f, 1, 0.8f)), (50, new Vector4(1, 1, 1, 0.9f)), (51, new Vector4(0.9f, 0.9f, 1, 0))),
            D("Directional Light DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.62f, 0.77f, 1, 0.3f)), (50, new Vector4(0.6f, 0.7f, 1, 0.3f)), (51, new Vector4(0.5f, 0.6f, 1, 0.2f)))));
        floorDs3.Groups[0].Comments.AddRange(["", "", ""]);
        var floorChanges = MapAtmosphere.Apply(floorHost, floorDs3, 0, 0, [0, 50, 51, 100], characterSets: new HashSet<int> { 50, 51 }, floorSets: new HashSet<int> { 50, 51 });
        var floorLight = MapAtmosphere.Group(floorHost, "LightSet")!;
        Vector4 FloorColour(string name, int id) { var p = floorLight.Params.Single(x => x.Name1 == name); return (Vector4)p.Values[p.ValueIDs.IndexOf(id)]; }
        Expect(FloorColour("Directional Light DiffColor0", 50) == new Vector4(1, 0.94f, 0.9f, 0.6f) && FloorColour("Directional Light DiffColor1", 50) == new Vector4(1, 1, 1, 0.05f),
            "an outdoor floor set (DS3 50, with a sun) is a copy of the host's set 100");
        Expect(FloorColour("Directional Light DiffColor0", 51).W == 0 && FloorColour("Directional Light DiffColor1", 51).X == 0.5f && MathF.Abs(FloorColour("Directional Light DiffColor1", 51).W - 0.15f) < 1e-4f,
            $"a room's floor set (DS3 51, no sun) has no sun and DS3's second light on the slot's scale ({FloorColour("Directional Light DiffColor0", 51)} / {FloorColour("Directional Light DiffColor1", 51)})");
        Expect(floorChanges.Any(c => c.Contains("whoever stands on them has none: 51)")), string.Join(" | ", floorChanges));
        var floorMsb = new MSBE();
        var hallFloor = new MSBE.Part.Collision();
        hallFloor.Gparam.LightSetID = 51;
        var sharedFloor = new MSBE.Part.Collision();
        sharedFloor.Gparam.LightSetID = 1;
        var sharedPiece = new MSBE.Part.MapPiece();
        sharedPiece.Gparam.LightSetID = 1;
        floorMsb.Parts.Collisions.AddRange([hallFloor, sharedFloor]);
        floorMsb.Parts.MapPieces.Add(sharedPiece);
        Expect(MapLightSets.FloorOnly(floorMsb).SetEquals([51]) && MapLightSets.CharacterOnly(floorMsb).SetEquals([51]), "a set only floors name counts as a floor (character) set; one a piece names too stays a map set");

        // A place file's change to a host set (DS3 m51_00_0200, Midir's cave: set 100 from sun 1.8 / fill 0.6 outdoors
        // to sun 0.5 / fill 1 / local light 1) moves the host's set 100 by DS3's change; the base file keeps it.
        GPARAM CaveHost() {
            var h = new GPARAM { Game = GPARAM.GPGame.Sekiro, Unk0D = true, Unk40 = 6.5f, Unk50 = 24 };
            h.Groups.Add(G("LightSet",
                P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.52f, 1.57f), new Vector2(-0.52f, 1.57f)),
                P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.94f, 0.9f, 0.6f), new Vector4(1, 0.94f, 0.9f, 0.6f)),
                P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.67f, 0.78f, 1, 0.1f), new Vector4(1, 1, 1, 0.05f)),
                P("Directional Light LocalLight Angle1", GPARAM.ParamType.Float2, new Vector2(0, 0), new Vector2(0, 0)),
                P("Directional Light LocalLight DiffColor1", GPARAM.ParamType.Float4, new Vector4(1, 1, 1, 0.015f), new Vector4(1, 1, 1, 0.015f)),
                P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, true, false)));
            h.Groups[0].Comments.AddRange(["", ""]);
            h.Unk3s.Add(new GPARAM.Unk3(0) { ValueIDs = [0, 100] });
            return h;
        }
        GPARAM CaveDs3(bool place) {
            var d = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
            d.Groups.Add(G("LightSet",
                D("Directional Light Angle0", GPARAM.ParamType.Float2, (0, new Vector2(-0.84f, 2.09f)), (100, new Vector2(-0.84f, 2.09f))),
                D("Directional Light DiffColor0", GPARAM.ParamType.Float4, (0, new Vector4(0.94f, 0.91f, 0.69f, 2)), (100, place ? new Vector4(0.8f, 0.91f, 1, 0.5f) : new Vector4(1, 0.97f, 0.92f, 1.8f))),
                D("Directional Light DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.62f, 0.83f, 0.98f, 0.05f)), (100, place ? new Vector4(0.76f, 0.87f, 1, 1) : new Vector4(0.69f, 0.87f, 1, 0.6f))),
                D("Directional Light LocalLight Angle1", GPARAM.ParamType.Float2, (0, new Vector2(-1.57f, 0)), (100, place ? new Vector2(-0.4f, -2.5f) : new Vector2(0.09f, -2.39f))),
                D("Directional Light LocalLight DiffColor1", GPARAM.ParamType.Float4, (0, new Vector4(0.6f, 0.8f, 0.9f, 0.15f)), (100, place ? new Vector4(0.62f, 0.77f, 1, 1) : new Vector4(0.56f, 0.74f, 1, 0))),
                D("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, (0, true), (100, true))));
            d.Groups[0].Comments.AddRange(["", ""]);
            return d;
        }
        var caveHost = CaveHost();
        var caveChanges = MapAtmosphere.Apply(caveHost, CaveDs3(true), 0, 0, [0, 100], ds3Base: CaveDs3(false));
        var caveLight = MapAtmosphere.Group(caveHost, "LightSet")!;
        object CaveValue(string name, int id) { var p = caveLight.Params.Single(x => x.Name1 == name); return p.Values[p.ValueIDs.IndexOf(id)]; }
        var caveSun = (Vector4)CaveValue("Directional Light DiffColor0", 100);
        var caveFill = (Vector4)CaveValue("Directional Light DiffColor1", 100);
        var caveLocal = (Vector4)CaveValue("Directional Light LocalLight DiffColor1", 100);
        // Fallback scale without a light reference: the slot's sun 0.6 over DS3's 2 = 0.3. The host's set 100 has its
        // local light switched off, so it counts as none: DS3's 1 x 0.3, not the host's 0.015 on top.
        Expect(MathF.Abs(caveSun.W - (0.6f + (0.5f - 1.8f) * 0.3f)) < 1e-3f && MathF.Abs(caveFill.W - (0.05f + (1 - 0.6f) * 0.3f)) < 1e-3f
               && MathF.Abs(caveLocal.W - 1 * 0.3f) < 1e-3f && caveLocal.Z == 1,
            $"the cave's place moves the host's set 100 by DS3's change: sun {caveSun}, fill {caveFill}, local {caveLocal}");
        Expect((bool)CaveValue("Directional Enable LocalLight1", 100) && (Vector2)CaveValue("Directional Light LocalLight Angle1", 100) == new Vector2(-0.4f, -2.5f),
            "a local light the place turns up takes DS3's switch and direction");
        Expect((Vector4)CaveValue("Directional Light DiffColor0", 0) == new Vector4(0.94f, 0.91f, 0.69f, 0.6f), $"set 0 takes DS3's set 0 colour at the host's strength (the place leaves set 0 as the base file has it): {CaveValue("Directional Light DiffColor0", 0)}");
        Expect(caveChanges.Any(c => c.Contains("the place changes the host's own light sets") && c.Contains("100 (sun 0.6->")), string.Join(" | ", caveChanges));
        var baseOnly = CaveHost();
        var baseChanges = MapAtmosphere.Apply(baseOnly, CaveDs3(false), 0, 0, [0, 100]);
        var baseLight = MapAtmosphere.Group(baseOnly, "LightSet")!.Params.Single(x => x.Name1 == "Directional Light DiffColor0");
        Expect((Vector4)baseLight.Values[baseLight.ValueIDs.IndexOf(100)] == new Vector4(1, 0.94f, 0.9f, 0.6f) && !baseChanges.Any(c => c.Contains("the place changes")),
            "the base file keeps Elden Ring's character light (#241)");
        Expect(MapLightSets.Shift(new Vector4(1, 1, 1, 0.1f), new Vector4(0, 0, 0, 1), new Vector4(0.75f, 0.85f, 1, 0.3f), 1) is { } off && MathF.Abs(off.W - 0.4f) < 1e-4f,
            "a light DS3 writes black with strength 1 counts as off");

        // Parts: a map piece or object names DS3's set (DS3's default is the outdoor set 0), a floor Elden Ring's 100, a
        // character its template's; one the draw params lack goes to -1.
        var piece = new MSB3.Part.MapPiece { Name = "m010701_5000", ModelName = "m010701" };
        piece.Gparam.LightSetID = 40;
        var ported = new MSBE.Part.MapPiece();
        ported.Gparam.LightSetID = -1;
        MapLightSets.Carry(piece, ported);
        var plain = new MSB3.Part.MapPiece { Name = "m010702_5000", ModelName = "m010702" };
        plain.Gparam.LightSetID = -1;
        var portedPlain = new MSBE.Part.MapPiece();
        portedPlain.Gparam.LightSetID = -1;
        MapLightSets.Carry(plain, portedPlain);
        var chair = new MSB3.Part.Object { Name = "o302590_0000", ModelName = "o302590" };
        chair.Gparam.LightSetID = 1;
        var portedChair = new MSBE.Part.Asset();
        MapLightSets.Carry(chair, portedChair);
        var floor = new MSB3.Part.Collision { Name = "h002000", ModelName = "h002000" };
        floor.Gparam.LightSetID = 51;
        var portedFloor = new MSBE.Part.Collision();
        MapLightSets.Carry(floor, portedFloor);
        var outdoorFloor = new MSB3.Part.Collision { Name = "h002705", ModelName = "h002705" };
        outdoorFloor.Gparam.LightSetID = -1;
        var portedOutdoorFloor = new MSBE.Part.Collision();
        MapLightSets.Carry(outdoorFloor, portedOutdoorFloor);
        var zeroFloor = new MSB3.Part.Collision { Name = "h002706", ModelName = "h002706" };
        zeroFloor.Gparam.LightSetID = 0;
        var portedZeroFloor = new MSBE.Part.Collision();
        MapLightSets.Carry(zeroFloor, portedZeroFloor);
        Expect(portedOutdoorFloor.Gparam.LightSetID == 100 && portedZeroFloor.Gparam.LightSetID == 100, "a floor on DS3's default or set 0 names Elden Ring's 100");
        var enemy = new MSB3.Part.Enemy { Name = "c6020_0000", ModelName = "c6020" };
        enemy.Gparam.LightSetID = 111;
        var portedEnemy = new MSBE.Part.Enemy();
        portedEnemy.Gparam.LightSetID = -1;
        MapLightSets.Carry(enemy, portedEnemy);
        var stray = new MSBE.Part.MapPiece();
        stray.Gparam.LightSetID = 999;
        var msb = new MSBE();
        msb.Parts.MapPieces.AddRange([ported, portedPlain, stray]);
        msb.Parts.Assets.Add(portedChair);
        msb.Parts.Collisions.Add(portedFloor);
        msb.Parts.Enemies.Add(portedEnemy);
        Expect(ported.Gparam.LightSetID == 40 && portedPlain.Gparam.LightSetID == 0 && portedChair.Gparam.LightSetID == 1
               && portedFloor.Gparam.LightSetID == 51 && portedEnemy.Gparam.LightSetID == -1,
            "pieces and objects name DS3's sets (40, the default as 0, 1), floors DS3's floor set 51, characters their template's (not DS3's 111)");
        Expect(MapLightSets.Wanted(msb).SetEquals([0, 1, 40, 51, 999]), "the draw params are asked for the DS3 sets the parts name");
        var line = MapLightSets.Finish(msb, new HashSet<int> { 0, 100, 1000, 1100 });
        Expect(stray.Gparam.LightSetID == -1 && ported.Gparam.LightSetID == -1 && portedChair.Gparam.LightSetID == -1 && portedPlain.Gparam.LightSetID == 0
               && portedFloor.Gparam.LightSetID == -1 && line.Contains("4 on sets the draw params lack"), line);
    }

    private static void Atmosphere()
    {
        // The Caelid colosseum's values (m45_01_0000) and DS3's m30_00 light set 0 and fog 0.
        var host = new GPARAM();
        host.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.873f, 0.873f), new Vector2(-0.873f, 0.873f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.897f, 0.947f, 0.895f, 0.5f), new Vector4(0.897f, 0.947f, 0.895f, 0.5f)),
            P("Directional Light Hemi Color Up", GPARAM.ParamType.Float4, new Vector4(0.945f, 0.945f, 0.945f, 0.1f))));
        host.Groups.Add(G("ColorGrading", P("Yebis-ColorGrading-Enable", GPARAM.ParamType.IntA, 1), P("Yebis-LutSourceId", GPARAM.ParamType.IntA, 101)));
        host.Groups.Add(G("VolumetricFog",
            P("VolumetricFog NearDepth", GPARAM.ParamType.Float, 0.1f),
            P("VolumetricFog FarDepth", GPARAM.ParamType.Float, 2000f),
            P("VolumetricFog Global HeightFogOffset", GPARAM.ParamType.Float, -40f),
            P("VolumetricFog Global HeightFogDensity Scale", GPARAM.ParamType.Float, 0.003f),
            P("VolumetricFog DirLight DirectColor", GPARAM.ParamType.Float4, new Vector4(0.533f, 0.243f, 0.184f, 1.6f)),
            P("VolumetricFog DirLight OppositeColor", GPARAM.ParamType.Float4, new Vector4(0.141f, 0.176f, 0.18f, 0.05f)),
            P("VolumetricFog SkyLight SkyColor", GPARAM.ParamType.Float4, new Vector4(0.141f, 0.176f, 0.18f, 0.5f)),
            P("VolumetricFog SkyLight StartDist", GPARAM.ParamType.Float, 3f)));
        var ds3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        ds3.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.768f, -0.96f), new Vector2(-0.209f, 0.367f)),
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.945f, 0.869f, 1.23f), new Vector4(1, 0.963f, 0.948f, 3.265f))));
        ds3.Groups.Add(G("Fog",
            P("Fog-Color", GPARAM.ParamType.Float4, new Vector4(1, 0.932f, 0.814f, 0.12f)),
            P("Fog-heightColor", GPARAM.ParamType.Float4, new Vector4(0.899f, 0.885f, 1, 0))));

        var changes = MapAtmosphere.Apply(host, ds3, -44);
        var light = MapAtmosphere.Group(host, "LightSet");
        var fog = MapAtmosphere.Group(host, "VolumetricFog");
        var sun = light!.Params.Single(p => p.Name1 == "Directional Light DiffColor0");
        Expect((Vector4)sun.Values[sun.ValueIDs.IndexOf(0)] == new Vector4(1, 0.945f, 0.869f, 0.5f) && (Vector4)sun.Values[sun.ValueIDs.IndexOf(100)] == new Vector4(0.897f, 0.947f, 0.895f, 0.5f),
            $"set 0's sun has DS3's set 0 colour at the host's strength; the host's set 100 keeps its own ({string.Join(" / ", sun.Values)})");
        Expect(light.Params.Single(p => p.Name1 == "Directional Light Angle0").Values.All(v => (Vector2)v == new Vector2(-0.768f, -0.96f)), "the sun comes from DS3's angle");
        Expect((Vector4)light.Params.Single(p => p.Name1 == "Directional Light Hemi Color Up").Values[0] == new Vector4(0.945f, 0.945f, 0.945f, 0.1f), "other light params stay the host's");
        // m30_00: a cream at 0.12 (maps 1 and 3: about 0.26) and no height fog (strength 0).
        static bool Near(Vector4 a, Vector4 b) => Vector4.Distance(a, b) < 0.002f;
        var m30Fog = new Vector4(1 * 0.12f / MapAtmosphere.Ds3FogStrength, 0.932f * 0.12f / MapAtmosphere.Ds3FogStrength, 0.814f * 0.12f / MapAtmosphere.Ds3FogStrength, 0);
        Expect(Near(MapAtmosphere.Value<Vector4>(fog, "VolumetricFog DirLight DirectColor") ?? default, m30Fog with { W = MapAtmosphere.FogDirectStrength }),
            $"fog glow is DS3's colour times its own strength, at Stormveil's strength, not Caelid's red: {MapAtmosphere.Value<Vector4>(fog, "VolumetricFog DirLight DirectColor")}");
        var m30Lit = new Vector4(1, 0.932f, 0.814f, MapAtmosphere.Ds3FogLight);
        Expect(Near(MapAtmosphere.Value<Vector4>(fog, "VolumetricFog SkyLight SkyColor") ?? default, m30Lit)
               && Near(MapAtmosphere.Value<Vector4>(fog, "VolumetricFog DirLight OppositeColor") ?? default, m30Lit),
            $"the fog is lit in DS3's fog colour as it is, at the measured strength, not scaled by how much it hides ({MapAtmosphere.Value<Vector4>(fog, "VolumetricFog SkyLight SkyColor")})");
        Expect(MapAtmosphere.Value<float>(fog, "VolumetricFog NearDepth") == MapAtmosphere.MinFogStart
               && MapAtmosphere.Value<float>(fog, "VolumetricFog SkyLight StartDist") == MapAtmosphere.MinFogStart,
            "no DS3 fog offset on m30: the fog and its light start where Elden Ring's fog does");
        // The fog's light is DS3's own colour (Painted World places, read 2026-12-23): the snowfield's whiteout as
        // measured, the chapel cellar's dark blue (place 2) and the stone hall's grey (place 3) darker than it, a
        // colour over 1 brought to 1 with its strength raised.
        Expect(Near(MapAtmosphere.FogInScatter(new Vector4(0.431f, 0.49f, 0.549f, 1)), new Vector4(0.431f, 0.49f, 0.549f, MapAtmosphere.Ds3FogLight))
               && Near(MapAtmosphere.FogInScatter(new Vector4(0.175f, 0.256f, 0.307f, 0.921f)), new Vector4(0.175f, 0.256f, 0.307f, MapAtmosphere.Ds3FogLight))
               && Near(MapAtmosphere.FogInScatter(new Vector4(0.251f, 0.304f, 0.361f, 0.552f)), new Vector4(0.251f, 0.304f, 0.361f, MapAtmosphere.Ds3FogLight))
               && Near(MapAtmosphere.FogInScatter(new Vector4(2.837f, 3.036f, 3.213f, 1)), new Vector4(2.837f / 3.213f, 3.036f / 3.213f, 1, MapAtmosphere.Ds3FogLight * 3.213f)),
            "fog light: DS3's colour as it is; over 1 brought to 1 at a higher strength");
        var placeFog = G("Fog", P("Fog-Color", GPARAM.ParamType.Float4, new Vector4(0.251f, 0.304f, 0.361f, 0.552f)),
            P("Fog-heightColor", GPARAM.ParamType.Float4, new Vector4(0.514f, 0.62f, 0.749f, 1)),
            P("Fog-Dist", GPARAM.ParamType.Float, 100f), P("Fog-DistOffset", GPARAM.ParamType.Float, 15f));
        var placeDs3 = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        placeDs3.Groups.Add(placeFog);
        var placeHost = new GPARAM();
        placeHost.Groups.Add(G("VolumetricFog", P("VolumetricFog NearDepth", GPARAM.ParamType.Float, 0.1f),
            P("VolumetricFog SkyLight SkyColor", GPARAM.ParamType.Float4, new Vector4(0.141f, 0.176f, 0.18f, 0.5f)),
            P("VolumetricFog SkyLight StartDist", GPARAM.ParamType.Float, 3f)));
        MapAtmosphere.Apply(placeHost, placeDs3, 0);
        var placeVf = MapAtmosphere.Group(placeHost, "VolumetricFog");
        Expect(Near(MapAtmosphere.Value<Vector4>(placeVf, "VolumetricFog SkyLight SkyColor") ?? default, new Vector4(0.251f, 0.304f, 0.361f, MapAtmosphere.Ds3FogLight))
               && MapAtmosphere.Value<float>(placeVf, "VolumetricFog NearDepth") == 15f && MapAtmosphere.Value<float>(placeVf, "VolumetricFog SkyLight StartDist") == 15f,
            $"the stone hall's place: lit in its own grey, not its brighter height colour, and only from 15 m out ({MapAtmosphere.Value<Vector4>(placeVf, "VolumetricFog SkyLight SkyColor")}, {MapAtmosphere.Value<float>(placeVf, "VolumetricFog SkyLight StartDist")})");
        // Where the fog starts: DS3's distance fog offset, at most half the reach, at least Elden Ring's 0.1.
        Expect(MapAtmosphere.FogStart(G("Fog", P("Fog-DistOffset", GPARAM.ParamType.Float, 10f)), 70) == 10f
               && MapAtmosphere.FogStart(G("Fog", P("Fog-DistOffset", GPARAM.ParamType.Float, 1500f)), 40) == 20f
               && MapAtmosphere.FogStart(G("Fog", P("Fog-Dist", GPARAM.ParamType.Float, 60f)), 300) == MapAtmosphere.MinFogStart
               && MapAtmosphere.FogStart(null, 300) == MapAtmosphere.MinFogStart,
            "fog start: the Painted World 10 m, capped at half the reach, Elden Ring's own near depth without an offset");
        // m40_00 and m31_00, whose fog looked right: nearly unchanged; colours never above 1; the old way on request.
        var (m40Direct, m40Rest) = MapAtmosphere.FogColours(new Vector4(0.417f, 0.459f, 0.524f, 0.256f), new Vector4(0.572f, 0.623f, 0.71f, 1));
        Expect(Near(m40Direct, new Vector4(0.417f, 0.459f, 0.524f, 0.256f) * new Vector4(0.256f / MapAtmosphere.Ds3FogStrength, 0.256f / MapAtmosphere.Ds3FogStrength, 0.256f / MapAtmosphere.Ds3FogStrength, 1))
            && Near(m40Rest, new Vector4(0.572f, 0.623f, 0.71f, 1)), $"m40's fog keeps its colours: {m40Direct} / {m40Rest}");
        var (bright, _) = MapAtmosphere.FogColours(new Vector4(1, 0.5f, 0.25f, 1), null);
        Expect(Near(bright, new Vector4(1, 0.5f, 0.25f, 1)), $"a strong fog colour is capped at 1, keeping its hue: {bright}");
        Expect(MapAtmosphere.Value<float>(fog, "VolumetricFog FarDepth") == MapAtmosphere.FogFarDepth && MapAtmosphere.Value<float>(fog, "VolumetricFog Global HeightFogOffset") == -44f,
            "Stormveil's reach when DS3 writes no fog distances, height fog from the DS3 ground");
        // DS3's reach: Fog-DistOffset + Fog-Dist (Painted World 10 + 60 = 70 m at 0.5), clamped.
        var pwFog = G("Fog", P("Fog-Color", GPARAM.ParamType.Float4, new Vector4(0.455f, 0.537f, 0.627f, 0.5f)),
            P("Fog-Dist", GPARAM.ParamType.Float, 60f), P("Fog-DistOffset", GPARAM.ParamType.Float, 10f));
        Expect(MapAtmosphere.Reach(pwFog) == 70f, $"Painted World reach {MapAtmosphere.Reach(pwFog)}");
        Expect(MapAtmosphere.Reach(G("Fog", P("Fog-Dist", GPARAM.ParamType.Float, 5f))) == MapAtmosphere.MinReach
               && MapAtmosphere.Reach(G("Fog", P("Fog-Dist", GPARAM.ParamType.Float, 2000f), P("Fog-DistOffset", GPARAM.ParamType.Float, 1600f))) == MapAtmosphere.MaxReach,
            "the reach is clamped");
        // Far haze: the High Wall's fog 0 (0.12 at 140 m), far sea row 300 (0.3, to 3350 m) and far towers row 310 (0.5, to 1070 m).
        var hwFog = G("Fog", P("Fog-Color", GPARAM.ParamType.Float4, new Vector4(1, 0.93f, 0.81f, 0.12f), new Vector4(0.5f, 0.5f, 0.5f, 0.9f),
                new Vector4(0.5f, 0.5f, 0.5f, 0.9f), new Vector4(0.63f, 0.59f, 0.55f, 0.3f), new Vector4(0.59f, 0.55f, 0.51f, 0.5f)),
            P("Fog-Dist", GPARAM.ParamType.Float, 120f, 50f, 60f, 1850f, 850f), P("Fog-DistOffset", GPARAM.ParamType.Float, 20f, 10f, 10f, 1500f, 220f));
        hwFog.Params[0].ValueIDs[4] = 310;
        hwFog.Params[1].ValueIDs[4] = 310;
        hwFog.Params[2].ValueIDs[4] = 310;
        var (hwDensity, _, _) = MapAtmosphere.DepthFog(0.12f, new MapAtmosphere.FogLayer(0, 100), 140);
        var haze = MapAtmosphere.FarHaze(hwFog, hwDensity, 140, new HashSet<int> { 300, 310 });
        Expect(haze is { Row: 300 } h && MathF.Abs(h.End - 390.6f) < 1 && h.Strength == 0.3f, $"the farthest far-scenery row sets the end depth: {haze}");
        Expect(MapAtmosphere.FarHaze(pwFog, pwDensityOf(), 70, new HashSet<int> { 100, 200 }) is null, "no far-scenery row, no far haze (near rows 100 and 200 don't count)");
        Expect(MapAtmosphere.FarHaze(hwFog, hwDensity / 10, 140, new HashSet<int> { 300 }) is { End: MapAtmosphere.MaxFarHazeEnd }, "the end depth stops where the sky would dim");
        Expect(MapAtmosphere.FarHaze(hwFog, hwDensity, 140, new HashSet<int> { 310 }) is { Row: 310 } && MapAtmosphere.FarHaze(hwFog, hwDensity, 140, new HashSet<int>()) is null
               && MapAtmosphere.FarHaze(hwFog, hwDensity, 140, null) is null, "only rows the map's pieces name count");
        static float pwDensityOf() => MapAtmosphere.DepthFog(0.5f, new MapAtmosphere.FogLayer(0, 100), 70).Density;
        var (pwDensity, _, _) = MapAtmosphere.DepthFog(0.5f, new MapAtmosphere.FogLayer(0, 100), 70);
        Expect(MathF.Abs(1 - MathF.Exp(-pwDensity * 70) - 0.5f) < 1e-4f, $"half the view hidden at 70 m: density {pwDensity}");
        var pwDs3 = new GPARAM();
        pwDs3.Groups.Add(pwFog);
        var pwHost = new GPARAM();
        pwHost.Groups.Add(G("VolumetricFog", P("VolumetricFog FarDepth", GPARAM.ParamType.Float, 300f), P("VolumetricFog FogEndDepth", GPARAM.ParamType.Float, 300f)));
        MapAtmosphere.Apply(pwHost, pwDs3, 0, layer: new MapAtmosphere.FogLayer(0, 100));
        var pwVolume = MapAtmosphere.Group(pwHost, "VolumetricFog");
        Expect(MapAtmosphere.Value<float>(pwVolume, "VolumetricFog FarDepth") == 70f && MapAtmosphere.Value<float>(pwVolume, "VolumetricFog FogEndDepth") == 70f,
            "the fog's depth and end depth take DS3's reach");
        Expect(MapAtmosphere.Value<int>(MapAtmosphere.Group(host, "ColorGrading"), "Yebis-ColorGrading-Enable") == 0, "colour grading off");
        Expect(changes.Count == 4 && changes[0].StartsWith("light colours of set 0 from DS3") && changes[3] == "colour grading off", string.Join(" | ", changes));
        // DS3's colour grading table (MapColourGrading): the slot keeps DS3's LUT number with grading on.
        var graded = new GPARAM();
        graded.Groups.Add(G("ColorGrading", P("Yebis-ColorGrading-Enable", GPARAM.ParamType.IntA, 1), P("Yebis-LutSourceId", GPARAM.ParamType.IntA, 101)));
        var gradedChanges = MapAtmosphere.Apply(graded, new GPARAM(), 0, gradingLut: 3);
        Expect(MapAtmosphere.Value<int>(MapAtmosphere.Group(graded, "ColorGrading"), "Yebis-LutSourceId") == 3 && MapAtmosphere.Value<int>(MapAtmosphere.Group(graded, "ColorGrading"), "Yebis-ColorGrading-Enable") == 1
               && gradedChanges[^1] == "colour grading: DS3's table 3", "DS3's grading table kept: " + string.Join(" | ", gradedChanges));
        var ds3Graded = new GPARAM();
        ds3Graded.Groups.Add(G("ColorGrading", P("Yebis-ColorGrading-Enable", GPARAM.ParamType.IntA, 1), P("Yebis-LutSourceId", GPARAM.ParamType.IntA, 3)));
        Expect(MapColourGrading.Ds3Lut(ds3Graded) == 3 && MapColourGrading.Ds3Lut(new GPARAM()) is null && MapColourGrading.TableName(MapId.Parse("m45_00_00_00"), 3) == "m45_00_CGrading0003", "DS3 LUT number and table name");
        // The light reference (m45_01, the High Wall slot's) replaces a Leyndell host's (m45_00) light and exposure,
        // value ID by value ID; DS3's sun direction is still set after it; a param the reference lacks is kept.
        var leyndell = new GPARAM();
        leyndell.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.524f, 1.571f), new Vector2(-0.524f, 1.571f)),
            P("Directional Light SpecColor1", GPARAM.ParamType.Float4, new Vector4(0.667f, 0.741f, 0.843f, 0.2f), new Vector4(0.667f, 0.741f, 0.843f, 0.2f)),
            P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, true, true),
            P("Directional Light giOcclusionRate", GPARAM.ParamType.Float, 0.3f, 0.3f)));
        leyndell.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-Exposure", GPARAM.ParamType.Float, 3.9f), P("GS Presents - ToneMap-Enable AutoExposure", GPARAM.ParamType.Byte, (byte)1),
            P("GS Presents - ToneMap-ReinhardContrast", GPARAM.ParamType.Float, 1.6f)));
        var caelid = new GPARAM();
        caelid.Groups.Add(G("LightSet",
            P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.873f, 0.873f), new Vector2(-0.873f, 0.873f)),
            P("Directional Light SpecColor1", GPARAM.ParamType.Float4, new Vector4(0.702f, 0.785f, 0.843f, 0), new Vector4(0.702f, 0.741f, 0.843f, 0)),
            P("Directional Enable LocalLight1", GPARAM.ParamType.BoolA, false, false)));
        caelid.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-Exposure", GPARAM.ParamType.Float, 3.15f), P("GS Presents - ToneMap-Enable AutoExposure", GPARAM.ParamType.Byte, (byte)0)));
        Expect(MapAtmosphere.UseReferenceLight(leyndell, caelid) > 0 && MapAtmosphere.UseReferenceLight(leyndell, caelid) == 0,
            "applying the reference twice changes nothing");
        var lit = MapAtmosphere.Apply(leyndell, ds3, -44, lightReference: caelid);
        var leyLight = MapAtmosphere.Group(leyndell, "LightSet")!;
        Expect(leyLight.Params.Single(p => p.Name1 == "Directional Light SpecColor1").Values.All(v => ((Vector4)v).W == 0)
               && leyLight.Params.Single(p => p.Name1 == "Directional Enable LocalLight1").Values.All(v => !(bool)v),
            "the reference's fill light (no specular) and local light switches replace the host's");
        Expect(leyLight.Params.Single(p => p.Name1 == "Directional Light Angle0").Values.All(v => (Vector2)v == new Vector2(-0.768f, -0.96f)), "DS3's sun direction still wins over the reference's");
        Expect(MapAtmosphere.Value<float>(leyLight, "Directional Light giOcclusionRate") == 0.3f, "a param the reference lacks is kept");
        // The second (fill) light goes out on every set, its colour kept (MapAtmosphere.FillLightsOff): sets 0 and 200
        // had it on.
        var fill = G("LightSet",
            P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(0.7f, 0.8f, 1f, 0.25f), new Vector4(0.6f, 0.7f, 1f, 0f), new Vector4(1f, 1f, 1f, 0.5f)),
            P("Directional Light SpecColor1", GPARAM.ParamType.Float4, new Vector4(0.7f, 0.8f, 1f, 0.1f)));
        Expect(MapAtmosphere.FillLightsOff(fill) == 2 && fill.Params.All(p => p.Values.All(v => ((Vector4)v).W == 0))
               && (Vector4)fill.Params[0].Values[0] == new Vector4(0.7f, 0.8f, 1f, 0f) && MapAtmosphere.FillLightsOff(fill) == 0,
            "the fill light goes out on every light set, colours kept");
        var tone = MapAtmosphere.Group(leyndell, "Tone Map");
        Expect(MapAtmosphere.Value<float>(tone, "GS Presents - ToneMap-Exposure") == MapAtmosphere.FixedExposure && tone!.Params.Single(p => p.Name1 == "GS Presents - ToneMap-Enable AutoExposure").Values[0] is (byte)0,
            "exposure fixed with auto exposure off");
        Expect(lit.Any(c => c.StartsWith("exposure: fixed at")), string.Join(" | ", lit));
        var ae = new GPARAM();
        ae.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-Enable AutoExposure", GPARAM.ParamType.Byte, (byte)1),
            P("GS Presents - ToneMap-Exposure", GPARAM.ParamType.Float, 3.15f),
            P("GS Presents - ToneMap-AutoExposure Adaption Min", GPARAM.ParamType.Float, -8f),
            P("GS Presents - ToneMap-AutoExposure Adaption Max", GPARAM.ParamType.Float, 8f),
            P("GS Presents - ToneMap-AutoExposure Middle Gray", GPARAM.ParamType.Float, -6.4f)));
        var aeTone = MapAtmosphere.Group(ae, "Tone Map");
        Expect(MapAtmosphere.FixDs3Exposure(ae) == 2 && MapAtmosphere.Value<float>(aeTone, "GS Presents - ToneMap-Exposure") == MapAtmosphere.FixedExposure
               && aeTone!.Params.Single(p => p.Name1 == "GS Presents - ToneMap-Enable AutoExposure").Values[0] is (byte)0,
            "auto exposure off and exposure fixed (DS3 never moves its exposure)");
        // DS3's tone curve: flat contrast, DS3's saturation and value, no colour fringing; defaults without DS3's.
        GPARAM CurveHost()
        {
            var h = new GPARAM();
            h.Groups.Add(G("Tone Map", P("GS Presents - ToneMap-ReinhardContrast", GPARAM.ParamType.Float, 1.32f),
                P("GS Presents - Chromatic Aberration Enable", GPARAM.ParamType.Byte, (byte)1),
                P("GS Presents - ColorS", GPARAM.ParamType.Float, 1f), P("GS Presents - ColorV", GPARAM.ParamType.Float, 1.2f)));
            return h;
        }
        var curve = CurveHost();
        var ds3Curve = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
        ds3Curve.Groups.Add(G("Tone Map", P("Yebis-ColorS", GPARAM.ParamType.Float, 0.8f), P("Yebis-ColorV", GPARAM.ParamType.Float, 1f)));
        var curveNote = MapAtmosphere.Ds3ToneCurve(curve, ds3Curve);
        var curveTone = MapAtmosphere.Group(curve, "Tone Map");
        Expect(MapAtmosphere.Value<float>(curveTone, "GS Presents - ToneMap-ReinhardContrast") == MapAtmosphere.ToneContrast
               && MapAtmosphere.Value<float>(curveTone, "GS Presents - ColorS") == 0.8f && MapAtmosphere.Value<float>(curveTone, "GS Presents - ColorV") == 1f
               && curveTone!.Params.Single(p => p.Name1 == "GS Presents - Chromatic Aberration Enable").Values[0] is (byte)0
               && curveNote == "tone curve as DS3's: contrast 0.75, ColorS 0.8, ColorV 1, chromatic aberration off",
            $"the slot's tone curve is DS3's: flat, DS3's saturation and value, no fringing ({curveNote})");
        var bare = CurveHost();
        MapAtmosphere.Ds3ToneCurve(bare, new GPARAM { Game = GPARAM.GPGame.DarkSouls3 });
        Expect(MapAtmosphere.Value<float>(MapAtmosphere.Group(bare, "Tone Map"), "GS Presents - ColorS") == 0.85f
               && MapAtmosphere.Value<float>(MapAtmosphere.Group(bare, "Tone Map"), "GS Presents - ColorV") == 1f,
            "without DS3's tone map the saturation and value are DS3's usual 0.85 and 1");
        Expect(lit.Any(c => c.StartsWith("tone curve as DS3's: contrast 0.75")) && MapAtmosphere.Value<float>(tone, "GS Presents - ToneMap-ReinhardContrast") == MapAtmosphere.ToneContrast,
            "a slot with a light reference takes DS3's tone curve: " + string.Join(" | ", lit));


        // One DS3 light scale for every map (MapLightScale), set by the High Wall (DS3's values from its files).
        GPARAM Ds3Light(float sun, float exposure, float sh)
        {
            var g = new GPARAM { Game = GPARAM.GPGame.DarkSouls3 };
            g.Groups.Add(G("LightSet", P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(1, 0.9f, 0.8f, sun))));
            g.Groups.Add(G("Tone Map", P("Yebis-ToneMapExposure", GPARAM.ParamType.Float, exposure)));
            g.Groups.Add(G("Dominant Light", P("Dominant Param  SH Color Scale", GPARAM.ParamType.Float, sh)));
            return g;
        }
        var erRef = new GPARAM();
        erRef.Groups.Add(G("LightSet",
            P("Directional Light DiffColor0", GPARAM.ParamType.Float4, new Vector4(0.9f, 0.95f, 0.9f, 0.5f), new Vector4(0.9f, 0.95f, 0.9f, 0.5f)),
            P("Directional Light SpecColor0", GPARAM.ParamType.Float4, new Vector4(0.9f, 0.95f, 0.9f, 0.5f), new Vector4(0.9f, 0.95f, 0.9f, 0.5f)),
            P("Directional Light DiffColor1", GPARAM.ParamType.Float4, new Vector4(1, 1, 1, 0.25f), new Vector4(1, 1, 1, 0.25f))));
        var highWall = Ds3Light(1.23f, 2.3f, 0.5f);
        var hw = MapLightScale.For(erRef, highWall, highWall);
        Expect(MathF.Abs(hw.Light - 0.5f / 1.23f) < 1e-4f && hw.Sky == hw.Light && MathF.Abs(hw.Sun - 1) < 1e-4f,
            $"the High Wall keeps its own-sun scale and the reference sun ({hw.Text})");
        var cathedral = MapLightScale.For(erRef, highWall, Ds3Light(3.8f, 2.0f, 1));
        Expect(MathF.Abs(cathedral.Light - 0.5f / 1.23f * 2 / 2.3f) < 1e-4f && MathF.Abs(cathedral.Sky - 2 * cathedral.Light) < 1e-4f
               && MathF.Abs(cathedral.Sun - 3.8f / 1.23f * 2 / 2.3f) < 1e-3f,
            $"the Cathedral: lamps on the High Wall's scale times exposure 2.0/2.3, sky light twice that (SH 1 vs 0.5), DS3's strong sun ({cathedral.Text})");
        var none = MapLightScale.For(null, null, null);
        Expect(MathF.Abs(none.Light - MapLightScale.ErReferenceSun / MapLightScale.Ds3ReferenceSun) < 1e-4f && none.Sky == none.Light && none.Sun == 1,
            "without files the High Wall's measured values are used");
        Expect(MapLightScale.For(erRef, highWall, Ds3Light(50, 2.3f, 0.5f)).Sun == MapLightScale.MaxSun, "the sun is kept inside its range");
        var sunLit = new GPARAM();
        sunLit.Groups.Add(G("LightSet", erRef.Groups[0].Params.Select(p => P(p.Name1, p.Type, p.Values.ToArray())).ToArray()));
        Expect(MapLightScale.ScaleSun(sunLit, 2) == 4, "both sun strengths of every light set are scaled");
        var sunSet = MapAtmosphere.Group(sunLit, "LightSet")!;
        Expect(sunSet.Params.Where(p => p.Name1.Contains("Color0")).SelectMany(p => p.Values).All(v => ((Vector4)v).W == 1f)
               && MapAtmosphere.Value<Vector4>(sunSet, "Directional Light DiffColor1")!.Value.W == 0.25f
               && MapAtmosphere.Value<Vector4>(sunSet, "Directional Light DiffColor0")!.Value.X == 0.9f,
            "only the sun's strength changes, not its colour or the fill light");

        // Writing is not checked here: a hand-built GPARAM lacks the sections a real one has. Checked on the real files
        // (2026-11-11): m45_00, m45_01 and m45_02_0000.gparam read and write back byte for byte, and read back changed.

        // DS3 ground: one in twenty entities stand lower.
        var msb = new MSB3();
        for (int i = 0; i < 40; i++)
            msb.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = $"c1000_{i:D4}", ModelName = "c1000", Position = new Vector3(0, i - 10, 0) });
        Expect(MapAtmosphere.GroundHeight(msb) == -8, $"ground height {MapAtmosphere.GroundHeight(msb)}");
        Expect(MapAtmosphere.GroundHeight(new MSB3()) == 0, "a map with no entities starts the fog at 0");

        // DS3's depth haze: as thick at the middle play height as hides DS3's fog 0 strength at the fog's reach.
        var layer = MapAtmosphere.Layer(msb);
        Expect(layer.Height == 10 && layer.Span == 36, $"play height {layer.Height}, span {layer.Span}");
        var (density, distribution, offset) = MapAtmosphere.DepthFog(0.268f, new MapAtmosphere.FogLayer(-180, 130));
        Expect(MathF.Abs(1 - MathF.Exp(-density * MapAtmosphere.FogFarDepth) - 0.268f) < 1e-4f && offset == -180
               && MathF.Abs(MathF.Exp(distribution * 65) - 2) < 1e-3f, $"map 3's haze: density {density}, distribution {distribution}, offset {offset}");
        var (thin, flat, _) = MapAtmosphere.DepthFog(0, new MapAtmosphere.FogLayer(0, 10));
        Expect(thin > 0 && MathF.Abs(MathF.Exp(flat * MapAtmosphere.MinFogSpan / 2) - 2) < 1e-3f, "a map with no DS3 strength or height still gets a little haze, spread over the least span");
        var depthHost = new GPARAM();
        depthHost.Groups.Add(G("VolumetricFog", P("VolumetricFog Global HeightFogOffset", GPARAM.ParamType.Float, 0f), P("VolumetricFog Global HeightFogDensity Scale", GPARAM.ParamType.Float, 0.004f)));
        MapAtmosphere.Apply(depthHost, ds3, -278, layer: new MapAtmosphere.FogLayer(-150, 200));
        Expect(MapAtmosphere.Value<float>(MapAtmosphere.Group(depthHost, "VolumetricFog"), "VolumetricFog Global HeightFogOffset") == -150f, "the fog sits at the play height, not the lowest ground");

        // A place file's fog sits where that place is played (Midir's cave: place 2, 165 m below the Ringed City's play height).
        var cave = new MSB3();
        for (int i = 0; i < 40; i++)
            cave.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = $"c1000_{i:D4}", ModelName = "c1000", Position = new Vector3(0, -107 + i - 20, 0) });
        var caveFloor = new MSB3.Part.Collision { Name = "h012100", ModelName = "h012100" };
        caveFloor.SceneGparam.EventIDs[0] = 2;
        cave.Parts.Collisions.Add(caveFloor);
        cave.Parts.Collisions.Add(new MSB3.Part.Collision { Name = "h010000", ModelName = "h010000" });
        cave.Parts.Enemies.Add(new MSB3.Part.Enemy { Name = "c6211_0000", ModelName = "c6211", Position = new Vector3(0, -272.4f, 0), CollisionName = "h012100" });
        Expect(MathF.Abs(MapAtmosphere.Layer(cave).Height + 107) < 2, $"the Ringed City's play height {MapAtmosphere.Layer(cave).Height}");
        Expect(MapAtmosphere.PlaceLayer(cave, 2).Height == -272.4f, $"place 2's fog sits on Midir's floor ({MapAtmosphere.PlaceLayer(cave, 2).Height})");
        Expect(MapAtmosphere.PlaceLayer(cave, 3) == MapAtmosphere.Layer(cave), "a place nobody stands on keeps the map's height");

        // DS3's per-place draw params: a collision's scene sub IDs carry over when the variant was written.
        var sceneDs3 = new MSB3();
        var foggy = new MSB3.Part.Collision { Name = "h004500", ModelName = "h004500" };
        foggy.SceneGparam.EventIDs[0] = 0;
        foggy.SceneGparam.EventIDs[1] = 3;
        foggy.SceneGparam.EventIDs[2] = -1;
        foggy.SceneGparam.EventIDs[3] = 0;
        foggy.SceneGparam.Unk40 = 2;
        var lacking = new MSB3.Part.Collision { Name = "h004600", ModelName = "h004600" };
        lacking.SceneGparam.EventIDs[1] = 9;
        sceneDs3.Parts.Collisions.AddRange([foggy, lacking, new MSB3.Part.Collision { Name = "h004700", ModelName = "h004700" }]);
        var sceneEr = new MSBE();
        foreach (var name in new[] { "h004500", "h004600", "h004700" })
        {
            var c = new MSBE.Part.Collision { Name = name, ModelName = name };
            c.SceneGparam.GparamSubID_Base = 5; // the host colosseum's own setting
            sceneEr.Parts.Collisions.Add(c);
        }
        Expect(MapAtmosphere.SceneSubs(foggy).SequenceEqual([3]), "sub IDs past none");
        var plainPlace = new MSB3.Part.Collision { Name = "h004800", ModelName = "h004800" };
        plainPlace.SceneGparam.EventIDs[0] = 4;
        for (int i = 1; i < 4; i++) plainPlace.SceneGparam.EventIDs[i] = -1;
        var baseOnly = new MSB3.Part.Collision { Name = "h004900", ModelName = "h004900" };
        for (int i = 1; i < 4; i++) baseOnly.SceneGparam.EventIDs[i] = -1;
        sceneDs3.Parts.Collisions.AddRange([plainPlace, baseOnly]);
        foreach (var name in new[] { "h004800", "h004900" })
            sceneEr.Parts.Collisions.Add(new MSBE.Part.Collision { Name = name, ModelName = name });
        Expect(MapAtmosphere.Name(sceneDs3, sceneEr, new HashSet<int> { 3, 4 }) == 2, "two collisions name a written variant");
        static string Ids(MSBE.Part.SceneGparamConfig s) => $"{s.GparamSubID_Base},{s.GparamSubID_Override1},{s.GparamSubID_Override2},{s.GparamSubID_Override3}";
        var sc = sceneEr.Parts.Collisions[0].SceneGparam;
        Expect(sc.GparamSubID_Base == 3 && sc.GparamSubID_Override1 == -1 && sc.GparamSubID_Override2 == -1 && sc.GparamSubID_Override3 == -1 && sc.TransitionTime == 2,
            $"DS3's [0,3,-1,0] -> base 3 (Elden Ring draws only the base), nothing else ({Ids(sc)})");
        Expect(Ids(sceneEr.Parts.Collisions[3].SceneGparam) == "4,-1,-1,-1", $"DS3's [4,-1,-1,-1] -> base 4 ({Ids(sceneEr.Parts.Collisions[3].SceneGparam)})");
        Expect(new[] { 1, 2, 4 }.All(i => sceneEr.Parts.Collisions[i].SceneGparam.GparamSubID_Base == -1 && sceneEr.Parts.Collisions[i].SceneGparam.GparamSubID_Override1 == -1),
            "a variant DS3 lacks, a collision with none and DS3's base-only [0,-1,-1,-1] name nothing (the map's own file, not the host's)");
        Expect(MapAtmosphere.GparamPath(new MapId(19, 70, 0, 0), 3) == "/param/drawparam/m19_70_0300.gparam.dcx", "variant file name");

        // Nothing to take from DS3: the host's values stay.
        var plain = new GPARAM();
        plain.Groups.Add(G("VolumetricFog", P("VolumetricFog FarDepth", GPARAM.ParamType.Float, 2000f)));
        MapAtmosphere.Apply(plain, new GPARAM(), 0);
        Expect(MapAtmosphere.Value<float>(MapAtmosphere.Group(plain, "VolumetricFog"), "VolumetricFog FarDepth") == 2000f, "no DS3 fog: the host's fog stays");
        Expect(MapAtmosphere.GparamPath(MapId.Parse("m45_01_00_00")) == "/param/drawparam/m45_01_0000.gparam.dcx", "slot gparam path");
    }
}
