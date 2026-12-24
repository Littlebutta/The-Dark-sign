using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Offline checks for what makes a ported map piece draw (2026-11-09 playtest: the maps loaded and were walkable but
/// invisible): the part's draw flags, the mesh's vertex layout and culling box, and the material kinds.
/// </summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> VisualChecks()
    {
        yield return ("visuals: a piece copied from a reflection-only host piece draws in the main camera", ReflectionOnlyHost);
        yield return ("visuals: every ported mesh takes its material's vanilla vertex layout and Elden Ring's culling box", MeshLayoutAndBox);
        yield return ("visuals: DS3 materials sort into kinds; effect and shadow meshes are left out, cloths that can take blood (_Decal) are drawn", MaterialKinds);
        yield return ("visuals: DS3 water without its numbers is Elden Ring's own pool water (M_MuddyWater) as it is, and left out when no water template was found", WaterSurface);
        yield return ("visuals: each DS3 water keeps its own colour, murk, ripples and shine on Elden Ring's M[MuddyWater]; a mirror floor is a floor", Waters);
        yield return ("visuals: UVs that a short can't hold are rescaled or moved by whole tiles", UvRange);
        yield return ("visuals: pieces name a PartsDrawParam row, carry no masks", DrawSettings);
        yield return ("visuals: pieces whose models carry DS3's lower detail lists switch to them at vanilla's distances", LowerDetail);
        yield return ("visuals: test maps hold the host's own model, its own material, or the port's materials with vanilla textures", PieceTests);
        yield return ("visuals: plain templates take only the albedo-only shader (the piece tests' vanilla materials)", PlainTemplates);
        yield return ("visuals: DS3's reflection proxies, shadow casters and off-layer pieces are left out and reported", HelperPieces);
        yield return ("visuals: one-layer DS3 meshes are solid whatever their vertex alpha; two-layer materials show the layer DS3's shader shows", Overlays);
        yield return ("visuals: DS3's layered materials stay whole on Elden Ring's layered shaders, mixed by DS3's own curves", LayeredMaterials);
        yield return ("visuals: DS3's stone whose floors and ledges wear another texture (RockBlend) takes Elden Ring's rock shader, by DS3's own numbers", SlopeBlends);
        yield return ("visuals: DS3's bricks with depth and carpets with cut-out edges take DS3's own shaders, with DS3's textures, heights and numbers", Ds3Blends);
        yield return ("visuals: Gael's desert (SandBlend) takes Elden Ring's desert shader: DS3's ripples, waves, drifting gusts, blood and footprints", SandBlends);
        yield return ("visuals: DS3's bronze, iron and wet mud take Elden Ring's metal shaders with DS3's reflectance; stone keeps the plain ones", SurfaceShine);
        yield return ("visuals: DS3's glowing ice, roots and thrones give off DS3's light on Elden Ring's glowing shaders, two layers with their second one", SurfaceGlow);
        yield return ("visuals: Irithyll's lit windows (Interior) take Elden Ring's shader of that name, with DS3's rooms, depth and light", LitWindows);
        yield return ("visuals: DS3's lava (FlowVertexOffset) glows and drifts on Elden Ring's cooling lava, and dies away at its shore", Lava);
        yield return ("visuals: DS3's embers (MultiBlend2_et1_em_Mask) glow through their moving masks on Elden Ring's two-layer lava", Embers);
        yield return ("visuals: DS3's surfaces that let light through (GX05 and green vertex colour) do so on Elden Ring's shader for it, cut where they turn dense", LightThrough);
        yield return ("visuals: DS3's grass and leaves (_grass) take Elden Ring's plants, bent as far as DS3 bends them, their backs lit as DS3 lights them", Plants);
        yield return ("visuals: a FLVER holding only a shadow caster is left out of its binder, the drawable FLVER beside it kept", ShadowOnlyFlver);
        yield return ("visuals: DS3 terrain blends (2m/3m/4m) draw each triangle with the layer DS3 shows there", TerrainBlends);
        yield return ("visuals: a triangle between two DS3 layers is cut along the layer's edge, not given whole to one (map 3's jagged floor patches)", LayerContours);
        yield return ("visuals: DS3's half-float normals (terrain blends) face their surface ", HalfFloatNormals);
        yield return ("visuals: DS3's baked lightmap rides on Elden Ring's two-layer blend (Mb2) per vertex, on models placed once (Firelink's grey tunnel walls)", BakedLightmaps);
    }

    /// <summary>
    /// A DS3 model as m40's m000080 has them: a brick overlay fading out by vertex alpha, an ash-over-brick two-layer
    /// mesh, a solid rock and grass (whose colour sways it).
    /// </summary>
    private static FLVER2 OverlayFlver()
    {
        var flver = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN]_l.mtd",
            ("g_DiffuseTexture", @"N:\x\m40_00_brick_001_a.tif"), ("g_BumpmapTexture", @"N:\x\m40_00_brick_001_n.tif"));
        flver.BufferLayouts[0] =
        [
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Normal),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Tangent),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Tangent, 1),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
            new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV),
            new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV, 1),
        ];
        FLVER2.Material Material(string mtd, params (string Param, string Path, float Scale)[] textures)
        {
            var m = new FLVER2.Material("m", @"N:\FDP\data\Material\mtd\map\" + mtd + ".mtd", 0) { GXIndex = 0 };
            foreach (var (param, path, scale) in textures)
                m.Textures.Add(new FLVER2.Texture(param, path, new Vector2(scale), 0, 0, 0, 0, 0));
            return m;
        }
        flver.Materials.Add(Material("M[ARSN]_l_m", ("g_DiffuseTexture", @"N:\x\m40_00_brick_001_a.tif", 1), ("g_DiffuseTexture2", @"N:\x\m40_00_ash_332_a.tif", 0.5f),
            ("g_BumpmapTexture", @"N:\x\m40_00_brick_001_n.tif", 1), ("g_BumpmapTexture2", @"N:\x\m40_00_ash_332_n.tif", 0.5f)));
        flver.Materials.Add(Material("M[ARSN]_l", ("g_DiffuseTexture", @"N:\x\m40_00_rock_a.tif", 1)));
        flver.Materials.Add(Material("M[ARSN]_e_grass", ("g_DiffuseTexture", @"N:\x\m40_00_grass_a.tif", 1)));

        // A quad of two triangles per mesh: (0,1,2) and (1,3,2), each vertex with its own alpha.
        FLVER2.Mesh Quad(int material, float[] alpha, float y)
        {
            var mesh = new FLVER2.Mesh { MaterialIndex = material, NodeIndex = 0 };
            var corners = new[] { new Vector3(0, y, 0), new Vector3(10, y, 0), new Vector3(0, y, 10), new Vector3(10, y, 10) };
            for (int i = 0; i < 4; i++)
            {
                var v = new FLVER.Vertex();
                v.Positions.Add(corners[i]);
                v.Normals.Add(Vector3.UnitY);
                v.NormalWs.Add(127);
                v.Tangents.Add(new Vector4(1, 0, 0, 1));
                v.Tangents.Add(new Vector4(0, 0, 1, 1));
                v.Colors.Add(new FLVER.VertexColor(alpha[i], 1f, 0f, 1f));
                v.UVs.Add(new Vector3(corners[i].X / 10, corners[i].Z / 10, 0));
                v.UVs.Add(new Vector3(corners[i].X / 5 + 0.25f, corners[i].Z / 5, 0));
                mesh.Vertices.Add(v);
            }
            mesh.VertexBuffers.Add(new FLVER2.VertexBuffer(0));
            mesh.FaceSets.Add(new FLVER2.FaceSet(FLVER2.FaceSet.FSFlags.None, false, true, 0, [0, 1, 2, 1, 3, 2]));
            return mesh;
        }
        flver.Meshes.Clear();
        flver.Meshes.Add(Quad(0, [1f, 0.6f, 0.1f, 0.2f], 0));      // overlay: both triangles have a corner over half
        flver.Meshes.Add(Quad(0, [0.9f, 0.1f, 0.1f, 0.0f], 1));    // overlay: (0,1,2) has a corner at 0.9, (1,3,2) is cut
        flver.Meshes.Add(Quad(1, [0f, 0f, 1f, 1f], 2));            // two-layer: brick (alpha 0) turning into ash (alpha 1)
        flver.Meshes.Add(Quad(2, [1f, 1f, 1f, 1f], 0.9f));         // solid rock, 10 cm under the second overlay (what it fades into)
        flver.Meshes.Add(Quad(3, [0.3f, 0.3f, 0.3f, 0.3f], 4));    // grass: alpha is sway, untouched
        return FLVER2.Read(flver.Write());
    }

    private static void Overlays()
    {
        // DS3's side: what each mesh's alpha means.
        var ds3 = OverlayFlver();
        Expect(ds3.Meshes[0].Vertices[2].Colors.Single().A is > 0.09f and < 0.11f, "the test model keeps its vertex alpha through a write");
        Expect(ds3.Materials.Select(MapOverlays.KindOf).SequenceEqual([MapOverlays.Kind.Overlay, MapOverlays.Kind.TwoLayer, MapOverlays.Kind.Overlay, MapOverlays.Kind.None]),
            $"kinds {string.Join(",", ds3.Materials.Select(MapOverlays.KindOf))}");
        foreach (var (mtd, kind) in new[] { ("M[ARSN]_m", MapOverlays.Kind.TwoLayer), ("M[ARSN]_l_p_m", MapOverlays.Kind.TwoLayer), ("M[ARSN]_2m_l", MapOverlays.Kind.None),
                     ("MultiBlend\\M[ARSN]_4m_l", MapOverlays.Kind.None), ("M[ARSN]_l_e", MapOverlays.Kind.Overlay), ("M[ARSN]", MapOverlays.Kind.Overlay),
                     ("M[ARSN]_l_snow", MapOverlays.Kind.None), ("M[A]_e_grass", MapOverlays.Kind.None), ("M[ARSN]_Water_DL", MapOverlays.Kind.None) })
        {
            var m = new FLVER2.Material("m", @"N:\x\" + mtd + ".mtd", 0);
            m.Textures.Add(new FLVER2.Texture("g_DiffuseTexture2", "x.tif", Vector2.One, 0, 0, 0, 0, 0));
            Expect(MapOverlays.KindOf(m) == kind, $"{mtd} is {MapOverlays.KindOf(m)}, not {kind}");
        }

        // The default: one-layer meshes are solid whatever their alpha (DS3 draws Firelink's tunnel walls at alpha 0);
        // two-layer meshes are still split by layer.
        var (plain, plainBnd) = VisualPort();
        var drawn = ConvertOne(plain, plainBnd, OverlayFlver());
        int Tris(FLVER2.Mesh m) => m.FaceSets.Where(f => f.Flags == FLVER2.FaceSet.FSFlags.None).Sum(f => f.Triangulate(true).Count / 3);
        Expect(drawn.Meshes.Count == 6 && Tris(drawn.Meshes[0]) == 2 && Tris(drawn.Meshes[1]) == 2,
            $"by default no one-layer triangle is cut ({drawn.Meshes.Count} meshes, {Tris(drawn.Meshes[0])} and {Tris(drawn.Meshes[1])} triangles)");
        Expect(drawn.Meshes.Take(2).All(m => m.Vertices.All(v => v.Colors.Single().A == 1)), "by default one-layer meshes are written solid");
        Expect(Tris(drawn.Meshes[2]) >= 1 && Tris(drawn.Meshes[3]) >= 1, "by default the two-layer mesh is still split by layer");
        Expect(plain.Overlays.SolidOverlayMeshes == 2 && plain.Overlays.TwoLayerMeshes == 1,
            $"counted: {plain.Overlays.Summary}");
        // A mesh at alpha 0 everywhere (m004001's wall) stays whole.
        var wall = OverlayFlver();
        foreach (var v in wall.Meshes[0].Vertices)
            v.Colors[0] = new FLVER.VertexColor(0f, 1f, 0f, 1f);
        var (wallPort, wallBnd) = VisualPort();
        Expect(Tris(ConvertOne(wallPort, wallBnd, wall).Meshes[0]) == 2, "a one-layer mesh at alpha 0 everywhere is drawn whole");

        // DS3's shader: alpha 0 is the first layer alone and alpha 1 the second alone, whatever the mask says (up to
        // 1.0.11xx the port had it the other way round); between them the mask pushes the mix.
        {
            foreach (float m in new[] { 0f, 0.3f, 1f })
                Expect(MapBlendEdges.SecondLayer(m, 0, 1) == 0 && MapBlendEdges.SecondLayer(m, 1, 1) == 1, $"mask {m}: alpha 0 shows the first layer, alpha 1 the second");
            Expect(MapBlendEdges.SecondLayer(0.9f, 0.5f, 1) > 0.95f && MapBlendEdges.SecondLayer(0.1f, 0.5f, 1) < 0.05f, "at alpha 0.5 the mask decides");

            // A mask whose left half is dark and right half light, read on the vertex's last UV set.
            var grey = new float[16 * 16];
            for (int i = 0; i < grey.Length; i++)
                grey[i] = i % 16 < 8 ? 0.1f : 0.9f;
            var mask = new MapMasks.Mask(grey, 16, 16);
            Expect(MathF.Abs(mask.Coverage - 0.5f) < 1e-3f && mask.Levels == 2, $"the mask keeps its coverage and levels ({mask.Coverage}, {mask.Levels})");
            Expect(mask.Sample(new Vector2(0.25f, 0.5f), 0) < 0.2f && mask.Sample(new Vector2(0.75f, 0.5f), 1) >= 0.5f && mask.Sample(new Vector2(0.25f, 0.5f), 1) < 0.5f, "the mask is read at a UV, at any level");
            float Area(FLVER2.Mesh m)
            {
                var t = m.FaceSets[0].Triangulate(true);
                float a = 0;
                for (int i = 0; i + 2 < t.Count; i += 3)
                    a += Vector3.Cross(m.Vertices[t[i + 1]].Position - m.Vertices[t[i]].Position, m.Vertices[t[i + 2]].Position - m.Vertices[t[i]].Position).Length() / 2;
                return a;
            }
            bool IsSecond(FLVER2 f, FLVER2.Mesh m) => f.Materials[m.MaterialIndex].Name.EndsWith(MapOverlays.SecondLayerSuffix);
            // Without a layered template: cut where DS3's weight passes one half.
            var floor = MaskedFloor(0.5f);
            var floorStats = new MapOverlays.Stats();
            MapOverlays.Apply(floor, floorStats, _ => mask);
            Expect(floor.Meshes.Count == 2 && floorStats.CutMeshes == 1 && floorStats.NoMaskMeshes == 0, $"a floor at alpha 0.5 is cut by its mask ({floor.Meshes.Count} meshes, {floorStats.Summary})");
            var first = floor.Meshes.Single(m => !IsSecond(floor, m));
            var second = floor.Meshes.Single(m => IsSecond(floor, m));
            Expect(MathF.Abs(Area(first) - 50) < 1 && MathF.Abs(Area(second) - 50) < 1, $"each layer takes the half its mask shows ({Area(first)}, {Area(second)} of 100)");
            Expect(first.Vertices.All(v => v.Position.X <= 5.01f) && second.Vertices.All(v => v.Position.X >= 4.99f), "the first layer lies where the mask is dark");
            // The quad's 10 m sides were halved until the cut could follow the mask, with no gap between neighbours.
            Expect(floorStats.RefinedTriangles > 100 && first.FaceSets[0].Indices.Chunk(3).All(t =>
                    Vector3.Distance(first.Vertices[t[0]].Position, first.Vertices[t[1]].Position) <= 1f),
                $"long sides are halved before the cut ({floorStats.RefinedTriangles} triangles added)");
            {
                var refined = MaskedFloor(0).Meshes[0];
                MapOverlays.Refine(refined, 3f);
                var sides = new Dictionary<(Vector3, Vector3), int>();
                var ix = refined.FaceSets[0].Indices;
                for (int i = 0; i + 2 < ix.Count; i += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        var key = (refined.Vertices[ix[i + e]].Position, refined.Vertices[ix[i + (e + 1) % 3]].Position);
                        sides[key] = sides.GetValueOrDefault(key) + 1;
                    }
                bool Rim((Vector3 A, Vector3 B) k) => k.A.X == k.B.X && k.A.X is 0 or 10 || k.A.Z == k.B.Z && k.A.Z is 0 or 10;
                Expect(ix.Count / 3 > 2 && sides.All(k => k.Value == 1 && (Rim(k.Key) || sides.ContainsKey((k.Key.Item2, k.Key.Item1)))),
                    $"a refined mesh has a triangle on each side of every inner side ({ix.Count / 3} triangles)");
            }
            // One layer in sight: drawn with it, whole, whatever the mask (the Road of Sacrifices' floor is its brick, with
            // no moss; m45's far slopes at alpha 1 are their second layer), with and without a layered template.
            foreach (var plan in new[] { null, new MapLayeredMaterials.Plan(["blend2"]) })
            {
                var brick = MaskedFloor(0);
                var brickStats = new MapOverlays.Stats();
                MapOverlays.Apply(brick, brickStats, _ => mask, plan);
                Expect(brick.Meshes.Count == 1 && !IsSecond(brick, brick.Meshes[0]) && brickStats is { FirstLayerMeshes: 1, MixedMeshes: 0, CutMeshes: 0, RefinedTriangles: 0 },
                    $"at alpha 0 the first layer shows, whole ({brickStats.Summary})");
                var ashes = MaskedFloor(1);
                var ashStats = new MapOverlays.Stats();
                MapOverlays.Apply(ashes, ashStats, _ => mask, plan);
                Expect(ashes.Meshes.Count == 1 && IsSecond(ashes, ashes.Meshes[0]) && ashStats is { SecondLayerMeshes: 1, MixedMeshes: 0, CutMeshes: 0 }
                       && MathF.Abs(ashes.Meshes[0].Vertices[1].UVs[0].X - 2.25f) < 1e-3f,
                    $"at alpha 1 the second layer shows, whole, on its own UV ({ashStats.Summary})");
            }
        }

        // The second layer of the two-layer mesh brings its own textures, tiling and UVs.
        var albedo = drawn.Meshes.Take(4).Select(m => plain.Materials.Single(x => x.Name == drawn.Materials[m.MaterialIndex].Name).Albedo).ToList();
        Expect(albedo.SequenceEqual(["m40_00_brick_001_a", "m40_00_brick_001_a", "m40_00_brick_001_a", "m40_00_ash_332_a"]), $"albedos {string.Join(", ", albedo)}");
        var ash = plain.Materials.Single(x => x.Albedo == "m40_00_ash_332_a");
        Expect(ash.Normal == "m40_00_ash_332_n" && ash.Scale == new Vector2(0.5f), $"the second layer brings its normal map and tiling ({ash.Normal}, {ash.Scale})");
        Expect(drawn.Meshes[3].Vertices.Any(v => MathF.Abs(v.UVs[0].X - 2.25f) < 0.01f), "the second layer is drawn with DS3's second UV");
        Expect(Tris(drawn.Meshes[5]) == 2, "grass keeps every triangle");
        Expect(MapValidate.CheckFlverDraw(drawn, plain.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");

        // Diagnostic --tint-materials: each family in its colour, everything else its real texture.
        Expect(MapPorter.Options.Parse(["--tint-materials"]).TintMaterials, "--tint-materials is read");
        var (tinted, tbnd) = VisualPort();
        tinted.TintMaterials = true;
        var t = ConvertOne(tinted, tbnd, OverlayFlver());
        var tints = t.Meshes.Select(m => tinted.Materials.Single(x => x.Name == t.Materials[m.MaterialIndex].Name).Albedo).ToList();
        Expect(tints.SequenceEqual(["m40_00_brick_001_a", "m40_00_brick_001_a", "DKS_tint_red", "DKS_tint_magenta", "m40_00_rock_a", "DKS_tint_yellow"]),
            $"tints {string.Join(", ", tints)}");
        Expect(MapPorter.Options.Parse(["--tint-plain"]) is { TintMaterials: true, TintPlain: true }, "--tint-plain is read");
        var (plainTinted, pbnd) = VisualPort();
        plainTinted.TintMaterials = plainTinted.TintPlain = true;
        var pt = ConvertOne(plainTinted, pbnd, OverlayFlver());
        var ptints = pt.Meshes.Select(m => plainTinted.Materials.Single(x => x.Name == pt.Materials[m.MaterialIndex].Name).Albedo).ToList();
        Expect(ptints.SequenceEqual(["DKS_tint_teal", "DKS_tint_teal", "DKS_tint_red", "DKS_tint_magenta", "DKS_tint_teal", "DKS_tint_yellow"]),
            $"plain tints {string.Join(", ", ptints)}");
        Expect(ModelPort.CheckerDxt1(0xF800).Length == 128 + 16 * 16 * 8, "checker texture size");
        Expect(MapModelPort.Tints.All(x => x.Name.StartsWith("DKS_tint_")) && ModelPort.SolidDxt1(0xF800).Length == ModelPort.FlatNormalDds().Length, "tint textures");
    }

    /// <summary>One two-layer quad of 10 m at one vertex alpha, its mask on a UV set of its own: x from 0.1 to 0.9 across it.</summary>
    private static FLVER2 MaskedFloor(float alpha)
    {
        var f = OverlayFlver();
        f.Meshes.RemoveAll(m => m.MaterialIndex != 1);
        f.Materials[1].Textures.Add(new FLVER2.Texture(MapOverlays.MaskParam, @"N:\x\m40_00_mask_m.tif", Vector2.One, 0, 0, 0, 0, 0));
        foreach (var v in f.Meshes[0].Vertices)
        {
            v.Colors[0] = new FLVER.VertexColor(alpha, 1f, 0f, 1f);
            v.UVs.Add(new Vector3(0.1f + v.Position.X / 10 * 0.8f, 0.5f, 0));
        }
        return f;
    }

    /// <summary>
    /// The layered materials end to end: Elden Ring's formula with what the port writes gives DS3's mix, each layer's
    /// textures and tilings are in the slots the shaders read them from, and meshes stay whole.
    /// </summary>
    private static void LayeredMaterials()
    {
        // The three and four layer shaders' step against DS3's, over weights and edges, at the numbers DS3's pieces hold.
        foreach (var (k, s) in new[] { (1f, 3.15f), (1f, 1.5f), (0.85f, 10f), (0.68f, 0.94f), (0f, 0f) })
        {
            var fit = MapBlendEdges.TerrainFit(k, s);
            float worst = 0, sum = 0;
            for (int e = 0; e < 256; e += 15)
                for (int w = 0; w <= 32; w++)
                {
                    float d = MathF.Abs(MapBlendEdges.SlopeLayer(fit.Weight(w / 32f), fit.Table[e] / 255f, fit.Slope) - MapBlendEdges.TerrainLayer(w / 32f, e / 255f, k, s));
                    worst = MathF.Max(worst, d);
                    sum += d;
                }
            Expect(sum / (18 * 33) < 0.03f && worst < 0.2f, $"k {k}, s {s}: Elden Ring's step is DS3's (mean difference {sum / (18 * 33):F3}, worst {worst:F2})");
            Expect(fit.Table.All(g => MapBlendEdges.SlopeLayer(fit.Weight(0), g / 255f, fit.Slope) < 0.02f && MapBlendEdges.SlopeLayer(fit.Weight(1), g / 255f, fit.Slope) > 0.98f),
                $"k {k}, s {s}: weight 0 hides a layer, weight 1 shows it, at every edge value");
        }
        // The two-layer shader against DS3's masked mix.
        foreach (float c in new[] { 0.5f, 1f, 2f, 5f })
        {
            var fit = MapBlendEdges.MaskFit(c);
            double sum = 0;
            for (int m = 0; m < 256; m += 5)
                for (int a = 0; a <= 32; a++)
                    sum += Math.Pow(MapBlendEdges.TerrainLayer(a / 32f, fit.Table[m] / 255f, fit.K, fit.Sharpness) - MapBlendEdges.SecondLayer(m / 255f, a / 32f, c), 2);
            // At 5 (the Painted World's far slopes) DS3's step runs from soft to hard over the mask; one sharpness is a compromise.
            Expect(Math.Sqrt(sum / (52 * 33)) < (c > 2 ? 0.14 : 0.11), $"contrast {c}: the two-layer mix is DS3's (rms {Math.Sqrt(sum / (52 * 33)):F3})");
        }

        // Ground, wall and two-layer wall of m40.
        var (port, hostBnd) = VisualPort(layered: true);
        Expect(port.TemplateSummary.Contains("blend2=m10_00_046") && port.TemplateSummary.Contains("blend3=m10_00_859") && port.TemplateSummary.Contains("blend4=m11_00_395"),
            $"the layered templates are found ({port.TemplateSummary})");
        var ds3 = BlendFlver();
        ds3.GXLists.Clear();
        ds3.GXLists.Add([new FLVER2.GXItem("GXMD", 171, Gxmd((27, 0.85f), (28, 2f), (53, 1.5f)))]);
        // The first quad also shows its third layer, the second not; the wall fades by vertex alpha.
        ds3.Meshes[1].Vertices[2].UVs[2] = Vector3.Zero;
        ds3.Meshes[0].Vertices[0].UVs[2] = new Vector3(0, 0.3f, 0);
        ds3.Meshes[3].Vertices[0].Colors[0] = new FLVER.VertexColor(0.25f, 1f, 1f, 1f);
        var flver = ConvertOne(port, hostBnd, FLVER2.Read(ds3.Write()));
        Expect(flver.Meshes.Count == 4 && flver.Meshes.All(m => m.Vertices.Count == 4 && m.FaceSets[0].Triangulate(true).Count == 6), $"every mesh stays whole ({flver.Meshes.Count})");
        var used = flver.Meshes.Select(m => port.Materials.Single(x => x.Name == flver.Materials[m.MaterialIndex].Name)).ToList();
        Expect(used.Select(m => m.Template.Kind).SequenceEqual(["blend4", "blend3", "blend3", "blend2"]),
            $"each mesh takes the shader with as many layers as it shows ({string.Join(", ", used.Select(m => m.Template.Kind))})");
        Expect(used[1].Layers!.Layers.Select(l => l.Albedo).SequenceEqual(["m40_00_ground_001_a", "m40_00_ground_002_a", "m40_00_ground_004_a"]) && flver.Meshes[1].Vertices[0].UVs[1].Y > 0.2f,
            "a layer no vertex shows is left out, and the next one takes its place");
        Expect(port.Blends is { Meshes: 0, Cut: 0 } && port.Blends.Mixed is [_, _, 1, 2, 1], $"counted: {port.Blends.Summary}");
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");

        // Two layers: DS3's own numbers, in the places Elden Ring reads them from.
        var wall = flver.Meshes[3];
        var gx = flver.GXLists[flver.Materials[wall.MaterialIndex].GXIndex];
        Expect(gx.Select(x => x.ID).SequenceEqual(["GXMD", "GX00"]) && gx[0].Data.Length == 96 && MapLayeredMaterials.TerrainNumbers(flver, flver.Materials[wall.MaterialIndex]) == (0.85f, 2f, 1.5f),
            "the two-layer material's GX list holds DS3's edge strength, sharpness and edge scale");
        Expect(wall.Vertices.Select(v => MathF.Round(v.UVs[1].X, 1)).SequenceEqual([0.9f, 0.6f, 0.3f, 0f]) && wall.Vertices.All(v => v.UVs[1].Y == 0 && v.UVs[2].X == 0),
            $"the weights are UV 1's first byte ({string.Join(", ", wall.Vertices.Select(v => v.UVs[1].X))})");
        Expect(MathF.Abs(wall.Vertices[0].Colors[0].A - 0.25f) < 0.01f && wall.Vertices[1].Colors[0].A == 1 && wall.Vertices.All(v => v.Colors[1] is { R: 1, G: 0, B: 0, A: 1 }),
            "DS3's vertex alpha scales the sharpness (colour 0), colour 1 as vanilla");
        var layoutText = LayoutText(flver.BufferLayouts[flver.Meshes[0].VertexBuffers[0].LayoutIndex]);
        Expect(layoutText == "Position0:Float3 Normal0:UByte4 Tangent0:UByte4 VertexColor1:UByte4Norm UV0:Short2 UV1:UByte4Norm", $"four layers in the vanilla [Mb3]/[Mb4] vertex layout ({layoutText})");

        // Four layers: each texture where the shader reads that layer, and the weights in DS3's order.
        var matbins = port.MatbinFiles(0).ToDictionary(f => Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)), f => MATBIN.Read(f.Bytes));
        var four = matbins[used[0].Name];
        string At(MATBIN m, int texture) => m.Samplers.Single(x => x.Type.Contains($"_Texture2D_{texture}_")) is var x ? $"{x.Path} {x.Unk14.X:0.##}" : "";
        Expect(At(four, 8) == "m40_00_ground_001_a 3" && At(four, 4) == "m40_00_ground_002_a 1" && At(four, 0) == "m40_00_ground_003_a 0.5" && At(four, 7) == "m40_00_ground_004_a 1"
               && At(four, 2) == "m40_00_ground_001_n 3" && At(four, 1) == "m40_00_ground_002_n 1" && At(four, 6) == "m40_00_ground_003_n 0.5" && At(four, 5) == "m40_00_ground_004_n 1",
            $"each layer's albedo and normal in its slot, with its tiling ({string.Join(", ", four.Samplers.Select(x => x.Type + "=" + x.Path))})");
        var spec = used[0].Layers!;
        Expect(spec.Edge is { } edgeName && MapBlendEdges.Recipes[edgeName].Source == "m40_00_mask_image_000" && port.Textures.Contains(edgeName) && At(four, 3) == edgeName + " 1.5",
            "the edge is baked from DS3's edge texture, at its scale");
        Expect(four.Params.Where(p => p.Name.Contains("_float_")).All(p => (float)p.Value == spec.K) && four.Params.Where(p => p.Name.EndsWith("UVParam")).All(p => p.Value is float[] and [1, 1]),
            "the slopes are the fitted one, no tiling of the vanilla material is left");
        var ground = flver.Meshes[0];
        var terrain = MapBlendEdges.TerrainFit(0.85f, 2f);
        Expect(MathF.Abs(ground.Vertices[1].UVs[1].X - terrain.Weight(0.2f)) < 0.01f && MathF.Abs(ground.Vertices[0].UVs[1].Y - terrain.Weight(0.3f)) < 0.01f
               && MathF.Abs(ground.Vertices[2].UVs[2].X - terrain.Weight(0.9f)) < 0.01f,
            "layers 2, 3 and 4 have their weights in UV 1's bytes 1, 2 and 3");
        foreach (var m in used)
            Expect(m.Layers!.Layers.All(l => port.Textures.Contains(l.Albedo) && port.Textures.Contains(l.Normal!) && port.Normals.ContainsKey(l.Normal!)), "every layer's textures go with the map");

        // Two-layer material (ColDifSpcBumpMulMask): the alpha is the weight, the mask becomes the edge texture.
        var (two, twoBnd) = VisualPort(layered: true);
        var both = ConvertOne(two, twoBnd, OverlayFlver());
        var mixed = both.Meshes.Select(m => (Mesh: m, Material: two.Materials.Single(x => x.Name == both.Materials[m.MaterialIndex].Name))).Single(x => x.Material.Template.Kind == "blend2");
        Expect(both.Meshes.Count == 5 && two.Overlays is { MixedMeshes: 1, CutMeshes: 0, AlignedSecond: 1, NoMaskMeshes: 1 }, $"the two-layer wall stays whole ({two.Overlays.Summary})");
        Expect(mixed.Mesh.Vertices.Select(v => v.UVs[1].X).SequenceEqual([0f, 0f, 1f, 1f]), "its weight is DS3's vertex alpha");
        var mix = mixed.Material.Layers!;
        Expect(mix.Layers[0].Albedo == "m40_00_brick_001_a" && mix.Layers[1] is { Albedo: "m40_00_ash_332_a", Normal: "m40_00_ash_332_n" } ash2
               && Vector2.Distance(ash2.AlbedoTiling, new Vector2(1f)) < 0.01f,
            $"brick under ash, the ash at its own tiling (0.5) on DS3's second UV (twice the first) ({mix.Layers[1]})");

        // The mask on a UV of its own that covers the wall once: read at the vertices; one that repeats: the edge texture.
        var dark = new MapMasks.Mask(Enumerable.Range(0, 256).Select(i => i % 16 < 8 ? 0f : 1f).ToArray(), 16, 16);
        var plan = new MapLayeredMaterials.Plan(["blend2"]);
        var once = MaskedFloor(0.5f);
        var stats = new MapOverlays.Stats();
        MapOverlays.Apply(once, stats, _ => dark, plan);
        Expect(stats is { MixedMeshes: 1, VertexMask: 1 } && once.Meshes.Count == 1 && plan.Materials.Values.Single() is { Edge: null, K: 0 }
               && plan.Meshes.Values.Single().Layers.Zip(once.Meshes[0].Vertices).All(x => x.Second.Position.X is > 4 and < 6 || (x.Second.Position.X > 5) == x.First.X > 0.5f),
            $"a mask laid once over the wall is read at the vertices ({stats.Summary})");
        var often = MaskedFloor(0.5f);
        foreach (var v in often.Meshes[0].Vertices)
            v.UVs[^1] = new Vector3(v.UVs[0].X * 4, v.UVs[0].Y * 3, 0);
        plan = new MapLayeredMaterials.Plan(["blend2"]);
        MapOverlays.Apply(often, stats = new MapOverlays.Stats(), _ => dark, plan);
        var repeated = plan.Materials.Values.Single();
        Expect(stats is { MixedMeshes: 1, VertexMask: 0, AlignedMask: 1, RefinedTriangles: 0 } && Vector2.Distance(repeated.EdgeTiling, new Vector2(4, 3)) < 0.01f
               && MapBlendEdges.Recipes[repeated.Edge!].Source == "m40_00_mask_m",
            $"a mask in step with the first layer is the edge texture, at its tiling ({stats.Summary}; {repeated.EdgeTiling})");

        // What the layered shaders can't draw is still cut; a missing template too.
        var cut = OverlayFlver();
        cut.Materials[1].MTD = @"N:\FDP\data\Material\mtd\map\M[ARSN]_l_m_e.mtd";
        MapOverlays.Apply(cut, stats = new MapOverlays.Stats(), null, new MapLayeredMaterials.Plan(["blend2"]));
        Expect(stats is { CutMeshes: 1, MixedMeshes: 0 }, $"an alpha-tested two-layer material is cut ({stats.Summary})");

        // The baked edge: the source's red through the table, one channel, or flat without a source.
        var ramp = new byte[64 * 4];
        for (int i = 0; i < 64; i++)
            ramp[i * 4] = ramp[i * 4 + 1] = ramp[i * 4 + 2] = (byte)(i % 8 < 4 ? 0 : 255);
        for (int i = 0; i < 64; i++)
            ramp[i * 4 + 3] = 255;
        var table = Enumerable.Range(0, 256).Select(i => (byte)(200 - i / 2)).ToArray();
        var source = new TPF.Texture("m40_00_mask_m", 0, 0, WeaponTextures.Encode(ramp, 8, 8, BCnEncoder.Shared.CompressionFormat.Bc1, 71), TPF.TPFPlatform.PC);
        var baked = MapBlendEdges.Build("DKSe_x", new MapBlendEdges.Recipe("m40_00_mask_m", table), source, out bool flat);
        var (px, pw, _) = MapSkyFades.Decode(baked.Bytes);
        Expect(!flat && baked.Format == 103 && pw == 8 && Math.Abs(px![0].r - 200) <= 2 && Math.Abs(px[7].r - 73) <= 2, $"the edge is baked through its table ({px?[0].r}, {px?[7].r})");
        var none = MapBlendEdges.Build("DKSe_y", new MapBlendEdges.Recipe(null, table), null, out flat);
        Expect(flat && Math.Abs(MapSkyFades.Decode(none.Bytes).Pixels![0].r - table[128]) <= 1, "no source: one flat value");
    }

    /// <summary>
    /// DS3's shine (<see cref="MapSurfaces"/>): which reflectance maps need a metal map, the shader, textures and GX list each
    /// such material gets, and that stone keeps its plain shader and DS3's own colour texture.
    /// </summary>
    private static void SurfaceShine()
    {
        // Which reflectance maps go above Elden Ring's fixed 0.04: DS3's stone (0.04 to 0.05, up to 63 in sRGB) doesn't.
        static byte[] Dds(Func<int, byte> grey, int size = 16)
        {
            var px = new byte[size * size * 4];
            for (int i = 0; i < size * size; i++)
                (px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]) = (grey(i), grey(i), grey(i), 255);
            return WeaponTextures.Encode(px, size, size, BCnEncoder.Shared.CompressionFormat.Bc1, 71);
        }
        Expect(!MapSurfaces.Shines(Dds(_ => 60)) && MapSurfaces.Shines(Dds(_ => 90)) && MapSurfaces.Shines(Dds(i => (byte)(i % 16 < 4 && i < 64 ? 200 : 55))),
            "stone's reflectance needs no metal map; bronze's does, also when it covers a corner of the texture");
        Expect(MapSurfaces.Shines("Reflectance_055_055_055_r") == false && MapSurfaces.Shines("Reflectance_120_090_060_r") == true && MapSurfaces.Shines("m40_00_wall_r") is null,
            "a flat reflectance map tells by its name");

        // OverlayFlver's rock turned to bronze, its grass to an iron grate (alpha-tested), and wet ash over dull brick.
        static FLVER2 Metals()
        {
            var f = OverlayFlver();
            void Reflect(int material, string param, string name) => f.Materials[material].Textures.Add(new FLVER2.Texture(param, $@"N:\x\{name}.tif", Vector2.One, 0, 0, 0, 0, 0));
            Reflect(0, "g_SpecularTexture", "Reflectance_055_055_055_r");
            Reflect(1, "g_SpecularTexture", "Reflectance_055_055_055_r");
            Reflect(1, "g_SpecularTexture2", "m40_00_wetash_r");
            f.Materials[2].Textures[0].TilingScale = new Vector2(3);
            f.Materials[2].Textures.Add(new FLVER2.Texture("g_BumpmapTexture", @"N:\x\m40_00_rock_n.tif", new Vector2(3), 0, 0, 0, 0, 0));
            Reflect(2, "g_SpecularTexture", "m40_00_bronze_r");
            f.Materials[3].MTD = @"N:\FDP\data\Material\mtd\map\M[ARSN]_l_e.mtd";
            Reflect(3, "g_SpecularTexture", "Reflectance_120_120_120_r");
            return FLVER2.Read(f.Write());
        }
        bool Shiny(string path) => MapSurfaces.Shines(Path.GetFileNameWithoutExtension(ItemText.Leaf(path))) ?? !path.Contains("wall");
        var (port, hostBnd) = VisualPort(layered: true);
        Expect(new[] { "opaque-metal=m14_00_245", "edge-metal=m11_00_130", "blend2-metal=m12_00_773" }.All(port.TemplateSummary.Contains), $"the metal templates are found ({port.TemplateSummary})");
        port.Shines = Shiny;
        var flver = ConvertOne(port, hostBnd, Metals());
        var used = flver.Meshes.Select(m => (Mesh: m, Slot: flver.Materials[m.MaterialIndex], Material: port.Materials.Single(x => x.Name == flver.Materials[m.MaterialIndex].Name))).ToList();
        Expect(used.Select(x => x.Material.Template.Kind).Order().SequenceEqual(["blend2-metal", "edge-metal", "opaque", "opaque", "opaque-metal"]),
            $"each shiny material takes its shader's metal version, dull brick the plain one ({string.Join(", ", used.Select(x => x.Material.Template.Kind))})");
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");
        Expect(port.Shine is { Metal: 3, LeftOut: 0 }, $"counted: {port.Shine.Summary}");

        var matbins = port.MatbinFiles(0).ToDictionary(f => Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)), f => MATBIN.Read(f.Bytes));
        string At(MapModelPort.NewMaterial m, int texture) => matbins[m.Name].Samplers.Single(x => x.Type.Contains($"_Texture2D_{texture}_")) is var x ? $"{x.Path} {x.Unk14.X:0.##}" : "";
        var bronze = used.Single(x => x.Material.Template.Kind == "opaque-metal");
        var pair = MapSurfaces.Register("m40_00_rock_a", "m40_00_bronze_r");
        Expect(At(bronze.Material, 0) == pair.ColourName + " 3" && At(bronze.Material, 2) == pair.MetalName + " 3" && At(bronze.Material, 1) == "m40_00_rock_n 3",
            $"the bronze reads the colour and metal map made from DS3's two, at DS3's tiling ({string.Join(", ", matbins[bronze.Material.Name].Samplers.Select(x => x.Path))})");
        Expect(port.Textures.IsSupersetOf([pair.ColourName, pair.MetalName, "m40_00_rock_n"]) && !port.Textures.Contains("m40_00_rock_a"), "the pair goes with the map in place of DS3's colour texture");
        Expect(port.Normals["m40_00_rock_n"] == "m40_00_bronze_r" && port.Normals["m40_00_brick_001_n"] == "Reflectance_055_055_055_r" && port.Normals["m40_00_ash_332_n"] == "m40_00_wetash_r",
            "each normal map is noted with the reflectance its gloss is converted under");
        var gx = flver.GXLists[bronze.Slot.GXIndex];
        Expect(gx.Select(x => x.ID).SequenceEqual(["GXMD", "GX00"]) && gx[0].Unk04 == 133 && gx[0].Data.Length == 44 && BitConverter.ToInt32(gx[0].Data, 4) == 243
               && BitConverter.ToSingle(gx[0].Data, 12) == 1 && BitConverter.ToInt32(gx[0].Data, 32) == 239 && BitConverter.ToSingle(gx[0].Data, 40) == 0,
            "the metal shader's GX list as vanilla pieces hold it: a tint of ones, a metal offset of 0");
        var grate = used.Single(x => x.Material.Template.Kind == "edge-metal");
        Expect(At(grate.Material, 3).StartsWith("DKSm_") && At(grate.Material, 2).StartsWith("DKSm_") && At(grate.Material, 1) == MapModelPort.FlatNormal + " 1"
               && matbins[grate.Material.Name].Params.Where(p => p.Name.EndsWith("UVParam")).All(p => p.Value is float[] and [1, 1]),
            "the grate as well, on its own sampler numbers, with none of the vanilla material's tiling");

        // Two layers: the wet one has its pair, the dull one DS3's colour and no metal.
        var wet = used.Single(x => x.Material.Template.Kind == "blend2-metal");
        var wetPair = MapSurfaces.Register("m40_00_ash_332_a", "m40_00_wetash_r");
        Expect(At(wet.Material, 1).StartsWith("m40_00_brick_001_a ") && At(wet.Material, 3).StartsWith(MapModelPort.BlackMetallic + " ")
               && At(wet.Material, 2).StartsWith(wetPair.ColourName + " ") && At(wet.Material, 4).StartsWith(wetPair.MetalName + " "),
            $"each layer's metal map in its slot ({string.Join(", ", matbins[wet.Material.Name].Samplers.Select(x => x.Type[^16..] + "=" + x.Path))})");
        var wetGx = flver.GXLists[wet.Slot.GXIndex][0].Data;
        Expect(BitConverter.ToInt32(wetGx, 0) == 7 && wetGx.Length == 120 && BitConverter.ToInt32(wetGx, 96) == 127 && BitConverter.ToInt32(wetGx, 108) == 130
               && MapLayeredMaterials.TerrainNumbers(flver, wet.Slot).K == wet.Material.Layers!.K, "its GX list: the plain two-layer one and a metal offset per layer");

        // Three and four layers have no metal version in Elden Ring; with no reflectance maps to ask, nothing changes.
        var ground = BlendFlver();
        foreach (var m in ground.Materials)
            m.Textures.Add(new FLVER2.Texture("MultiBlend3_et1_snp_Texture2D_5_GSBlendMap_ReflectanceMap_0", @"N:\x\m40_00_mud_r.tif", Vector2.One, 0, 0, 0, 0, 0));
        var (three, threeBnd) = VisualPort(layered: true);
        three.Shines = Shiny;
        ConvertOne(three, threeBnd, FLVER2.Read(ground.Write()));
        Expect(three.Shine is { Metal: 1, LeftOut: 2 } && three.Materials.Select(m => m.Template.Kind).Order().SequenceEqual(["blend2-metal", "blend3", "blend4"]),
            $"blends of three and four layers keep the plain shader, and are counted ({three.Shine.Summary}; {string.Join(", ", three.Materials.Select(m => m.Template.Kind))})");
        var (plain, plainBnd) = VisualPort(layered: true);
        ConvertOne(plain, plainBnd, Metals());
        Expect(plain.Shine.Metal == 0 && plain.Materials.All(m => !m.Template.Kind.EndsWith(MapSurfaces.MetalSuffix)), "no metal without the reflectance maps");

        // The textures themselves: bronze (dark colour, high reflectance) becomes a metal of that colour; stone stays DS3's.
        var colour = new TPF.Texture("m40_00_rock_a", 0, 0, Dds(_ => 20), TPF.TPFPlatform.PC);
        var made = MapSurfaces.Build(pair, colour, new TPF.Texture("m40_00_bronze_r", 0, 0, Dds(_ => 150), TPF.TPFPlatform.PC), out bool isPlain);
        int metal = MapSkyFades.Decode(made!.Value.Metal.Bytes).Pixels![0].r, tone = MapSkyFades.Decode(made.Value.Colour.Bytes).Pixels![0].r;
        Expect(!isPlain && metal > 240 && Math.Abs(tone - 150) < 12 && made.Value.Metal.Format == 103, $"bronze is a metal of DS3's reflected colour (metal {metal}, colour {tone})");
        made = MapSurfaces.Build(pair, colour, null, out isPlain);
        Expect(isPlain && ReferenceEquals(made!.Value.Colour.Bytes, colour.Bytes) && MapSkyFades.Decode(made.Value.Metal.Bytes).Pixels![0].r == 0, "no reflectance map found: DS3's colour, no metal");
        Expect(MapSurfaces.Build(pair, null, null, out _) is null, "no colour texture: nothing is made");
    }

    /// <summary>
    /// DS3's glowing materials: OverlayFlver's rock as Firelink's thrones and the Painted World's ice have them (a glow map
    /// at GX03's strength), and BlendFlver's two-layer wall as the snow over the Painted World's stone (M[ARSN]_l_m_em).
    /// </summary>
    private static void SurfaceGlow()
    {
        static FLVER2 Rock(string mtd, float strength, string? glow = @"N:\x\m45_00_uji_01_a.tif", string? reflectance = null)
        {
            var f = OverlayFlver();
            f.Meshes.RemoveAll(m => m.MaterialIndex != 2);
            var rock = f.Materials[2];
            rock.MTD = $@"N:\FDP\data\Material\mtd\map\{mtd}.mtd";
            rock.Textures[0].TilingScale = new Vector2(2);
            rock.Textures.Add(new FLVER2.Texture("g_BumpmapTexture", @"N:\x\m40_00_rock_n.tif", new Vector2(2), 0, 0, 0, 0, 0));
            if (glow is not null)
                rock.Textures.Add(new FLVER2.Texture("g_EmissiveTexture", glow, new Vector2(3), 0, 0, 0, 0, 0));
            if (reflectance is not null)
                rock.Textures.Add(new FLVER2.Texture("g_SpecularTexture", $@"N:\x\{reflectance}.tif", Vector2.One, 0, 0, 0, 0, 0));
            f.GXLists.Clear();
            f.GXLists.Add([new FLVER2.GXItem("GX03", 100, BitConverter.GetBytes(strength).Concat(new byte[12]).ToArray())]);
            rock.GXIndex = 0;
            return FLVER2.Read(f.Write());
        }
        var (port, hostBnd) = VisualPort(layered: true);
        Expect(new[] { "opaque-glow=m16_00_267", "opaque-bloom=m10_00_335", "blend2-glow=m12_06_657" }.All(port.TemplateSummary.Contains), $"the glowing templates are found ({port.TemplateSummary})");
        port.UnlitScale = 0.5f;
        port.Shines = path => path.Contains("bronze");
        (FLVER2 Flver, MapModelPort.NewMaterial Material, FLVER2.GXList Gx) Made(FLVER2 ds3)
        {
            var f = ConvertOne(port, hostBnd, ds3);
            var slot = f.Materials[f.Meshes.Single().MaterialIndex];
            Expect(MapValidate.CheckFlverDraw(f, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");
            return (f, port.Materials.Single(x => x.Name == slot.Name), f.GXLists[slot.GXIndex]);
        }
        MATBIN Bin(MapModelPort.NewMaterial m) => MATBIN.Read(port.MatbinFiles(0).Single(f => Path.GetFileNameWithoutExtension(ItemText.Leaf(f.Name)) == m.Name).Bytes);
        static string At(MATBIN m, int texture) => m.Samplers.Single(x => x.Type.Contains($"_Texture2D_{texture}_")) is var x ? $"{x.Path} {x.Unk14.X:0.##}" : "";
        static float Number(FLVER2.GXList gx, int id) => MapUnlitLight.ReadGxmd(gx.Single(x => x.ID == "GXMD").Data)!.Single(p => p.Id == id).Values[0];

        // One layer: the glow map at its own tiling, DS3's strength times the port's scale, no tint of the vanilla material.
        var ice = Made(Rock("M[ARSN]_l_em", 0.15f));
        var bin = Bin(ice.Material);
        Expect(ice.Material.Template.Kind == MapGlow.Kind && At(bin, 4) == "m45_00_uji_01_a 3" && At(bin, 3) == "m40_00_rock_a 2" && At(bin, 1) == "m40_00_rock_n 2" && At(bin, 2) == MapModelPort.BlackMetallic + " 2",
            $"ice glows by its own map ({ice.Material.Template.Kind}; {string.Join(", ", bin.Samplers.Select(x => x.Path))})");
        Expect(ice.Gx[0].Unk04 == 141 && MathF.Abs(Number(ice.Gx, 244) - 0.075f) < 1e-5f && Number(ice.Gx, 248) == 1 && Number(ice.Gx, 239) == 0 && port.Textures.Contains("m45_00_uji_01_a"),
            $"at DS3's strength over the port's exposure ({Number(ice.Gx, 244)})");
        Expect(bin.Params.Where(p => p.Name == "g_DiffuseMapColor").All(p => p.Value is float[] and [1, 1, 1]) && bin.Params.Where(p => p.Name.EndsWith("UVParam")).All(p => p.Value is float[] and [1, 1]),
            "with none of the vanilla material's tint and tiling");
        // Two strengths of one picture share a MATBIN; the strength is the model's.
        var brighter = Made(Rock("M[ARSN]_em", 0.3f));
        Expect(brighter.Material == ice.Material && MathF.Abs(Number(brighter.Gx, 244) - 0.15f) < 1e-5f, "another strength is the same material");
        var bronze = Made(Rock("M[ARSN]_em", 0.3f, reflectance: "m40_00_bronze_r"));
        Expect(bronze.Material.Template.Kind == MapGlow.Kind && At(Bin(bronze.Material), 2).StartsWith("DKSm_") && At(Bin(bronze.Material), 3).StartsWith("DKSm_"), "a glowing metal keeps its metal map");
        // The thrones bloom; strength 0 and DS3's dummy glow nothing.
        var throne = Made(Rock("M[ARSN]_l_em_Glow", 1));
        Expect(throne.Material.Template.Kind == MapGlow.BloomKind && throne.Gx[0].Unk04 == 143 && Number(throne.Gx, 244) == 0.5f && Number(throne.Gx, 246) == 0
               && Bin(throne.Material).Params.Single(p => p.Name == "g_GlowScale").Value is float[] and [1, 1, 1, 1], "a throne blooms");
        Expect(Made(Rock("M[ARSN]_em", 0)).Material.Template.Kind == "opaque" && Made(Rock("M[ARSN]_em", 1, @"N:\x\SYSTEX_DummyEmissive.tif")).Material.Template.Kind == "opaque", "no strength or no map: an ordinary surface");
        Expect(port.Glows is { Single: 3, Blooming: 1, Layered: 0 } && port.Glows.Without.IsEmpty, $"counted: {port.Glows.Summary(0.5f)}");
        // A cut-out has no glowing shader: drawn lit, and the log says so.
        Made(Rock("M[ARSN]_em_e", 0.3f));
        Expect(port.Glows.Without.Values.Sum() == 1, $"a cut-out without its glow is counted ({port.Glows.Summary(0.5f)})");

        // Two layers: M[ARSN]_l_m_em showed its first layer alone up to 1.0.112x.
        static FLVER2 Snow(params (int Layer, string Name)[] glows)
        {
            var f = BlendFlver();
            f.Meshes.RemoveAll(m => m.MaterialIndex != 2);
            var wall = f.Materials[2];
            wall.MTD = @"N:\FDP\data\Material\mtd\map\MultiBlend\M[ARSN]_l_m_em.mtd";
            foreach (var t in wall.Textures)
                t.ParamName = t.ParamName.Replace("MultiBlend2_et1", "MultiBlend2_et1_em");
            foreach (var (layer, name) in glows)
                wall.Textures.Add(new FLVER2.Texture($"MultiBlend2_et1_em_snp_Texture2D_{layer + 3}_GSBlendMap_EmissiveMap_{layer}", $@"N:\x\{name}.tif", new Vector2(4), 0, 0, 0, 0, 0));
            f.GXLists.Clear();
            f.GXLists.Add([new FLVER2.GXItem("GXMD", 183, Gxmd((27, 1.2f), (28, 3.2f), (53, 2f), (91, 0.25f)))]);
            wall.GXIndex = 0;
            return FLVER2.Read(f.Write());
        }
        var snow = Made(Snow((0, "m45_00_black_01_a"), (1, "m45_00_ice_W00_a")));
        bin = Bin(snow.Material);
        float P(string name) => (float)bin.Params.Single(p => p.Name.EndsWith("_snp_0_" + name)).Value;
        var fit = MapBlendEdges.TerrainFit(1.2f, 3.25f);
        Expect(snow.Material.Template.Kind == MapGlow.LayeredKind && port.Glows.Layered == 1 && port.Blends.Mixed[2] == 1, $"snow over stone stays whole, with both layers ({snow.Material.Template.Kind})");
        Expect(At(bin, 2) == "m40_00_wall_011_a 1" && At(bin, 3) == "m40_00_wall_013_a 1" && At(bin, 0) == "m40_00_wall_011_n 1" && At(bin, 1) == "m40_00_wall_013_n 1"
               && At(bin, 6) == "m45_00_black_01_a 4" && At(bin, 7) == "m45_00_ice_W00_a 4" && At(bin, 8) == MapModelPort.BlackMetallic + " 1"
               && MapBlendEdges.Recipes[bin.Samplers.Single(x => x.Type.Contains("_Texture2D_4_")).Path].Source == "m40_00_mask_image_000" && At(bin, 4).EndsWith(" 2"),
            $"each layer's textures and glow where the shader reads them ({string.Join(", ", bin.Samplers.Select(x => x.Type[^16..] + "=" + x.Path))})");
        Expect(P("float_1") == fit.Slope && P("float_3") == 0.125f && P("float_7") == 0.125f && P("float_6") == 0 && P("float_11") == 0 && P("float_5") == 0 && P("float_8") == 0,
            $"the step and the strengths are DS3's, the third glow is off ({P("float_1")} {P("float_3")} {P("float_7")})");
        var mesh = snow.Flver.Meshes.Single();
        Expect(mesh.Vertices.Select((v, i) => MathF.Abs(v.UVs[1].X - fit.Weight(new[] { 0.9f, 0.6f, 0.3f, 0f }[i]))).All(d => d < 0.01f) && mesh.Vertices.All(v => v.UVs.Count == 5 && v.UVs[1].Y == 0 && v.UVs[2].X == 0 && v.UVs[4].X == 0),
            "the second layer's weights, and none for the third glow");
        Expect(snow.Gx.Select(x => x.ID).SequenceEqual(["GX00"]) && LayoutText(snow.Flver.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex]).EndsWith("UV0:Short2 UV1:UByte4Norm UV2:UByte4Norm"), "its numbers are in the MATBIN, its layout the shader's");
        Expect(new[] { "m45_00_black_01_a", "m45_00_ice_W00_a", "m40_00_wall_013_a" }.All(port.Textures.Contains), "its textures go with the map");
        // One layer that glows leaves the other dark; without the shader the snow is still there.
        bin = Bin(Made(Snow((1, "m45_00_ice_W00_a"))).Material);
        Expect(P("float_3") == 0 && P("float_7") == 0.125f && At(bin, 6) == MapModelPort.BlackMetallic + " 1", "only the snow glows");
        Expect(Made(Snow()).Material.Template.Kind == "blend2", "no glow map: the plain two-layer shader");
    }

    /// <summary>A GXMD of one-number values, as DS3's terrain blends hold it.</summary>
    private static byte[] Gxmd(params (int Id, float Value)[] values)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(values.Length);
        foreach (var (id, value) in values)
        {
            w.Write(id); w.Write(1); w.Write(value);
        }
        return ms.ToArray();
    }

    /// <summary>
    /// DS3's RockBlend on Elden Ring's M[Rock][m12]: the same step, both albedo maps with the top one in the top slot, the
    /// base picture's normal map on the mesh's UV and the other at its DS3 size in the world.
    /// </summary>
    private static void SlopeBlends()
    {
        var up = new Vector3(0.1f, 2, -0.3f);
        foreach (var (a, b) in new[] { (1f, 1f), (6f, 6f), (6.8f, 20f), (0f, 0f), (2f, 5f) })
            for (int i = 0; i <= 40; i++)
            {
                var n = Vector3.Normalize(new Vector3(MathF.Sin(i * 0.7f), i / 20f - 1, MathF.Cos(i * 0.3f)));
                float want = MapSlopeBlends.Ds3Share(a, b, up, n), got = MapSlopeBlends.StepOf(a, b, up).Share(n);
                Expect(MathF.Abs(want - got) < 1e-4f, $"a {a}, b {b}: Elden Ring's step is DS3's ({got:F4}, DS3 {want:F4})");
            }

        var (port, hostBnd) = VisualPort(layered: true);
        Expect(port.TemplateSummary.Contains("slope=m12_00_402"), $"the rock template is found ({port.TemplateSummary})");
        FLVER2 Stone(params (string Slot, string Texture, float Tiling)[] textures)
        {
            var ds3 = BlendFlver();
            ds3.Meshes.RemoveRange(1, ds3.Meshes.Count - 1);
            ds3.GXLists.Clear();
            ds3.GXLists.Add([new FLVER2.GXItem("GXMD", 195, MapUnlitLight.WriteGxmd([new(83, 11, [0.235f, 0.234f, 0.234f, 1, 1]), new(27, 1, [2f]), new(28, 1, [5f]), new(95, 3, [0, 0.5f, 0])]))]);
            var m = new FLVER2.Material("stone", @"N:\FDP\data\Material\mtd\map\M[RockBlendA]_l.mtd", 0) { GXIndex = 0 };
            m.Textures.Add(new FLVER2.Texture("g_DOLTexture1", @"n:\x\51000000_m000401_gi_0000_00_dol_00.tif", Vector2.One, 0, 0, 0, 0, 0));
            foreach (var (slot, texture, tiling) in textures)
                m.Textures.Add(new FLVER2.Texture($"RockBlend_snp_Texture2D_{slot}", $@"N:\x\{texture}.tif", new Vector2(tiling), 0, 0, 0, 0, 0));
            ds3.Materials.Clear();
            ds3.Materials.Add(m);
            ds3.Meshes[0].MaterialIndex = 0;
            return FLVER2.Read(ds3.Write());
        }
        // A building's wall: its own normal map is DS3's second, the grass over it the first.
        var wall = ConvertOne(port, hostBnd, Stone(("1_GSBlendMap_AlbedoMap_0", "m40_00_Building_02_Red_a", 1), ("2_GSBlendMap_AlbedoMap_1", "m40_00_grass_15_a", 4),
            ("13_GSBlendMap_NormalMap_0", "m40_00_grass_15_n", 1), ("14_GSBlendMap_NormalMap_1", "m40_00_Building_02_n", 2)));
        var used = port.Materials.Single(x => x.Name == wall.Materials[wall.Meshes.Single().MaterialIndex].Name);
        Expect(used.Template.Kind == MapSlopeBlends.Kind, $"on the rock shader ({used.Template.Kind})");
        Expect(MapValidate.CheckFlverDraw(wall, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");
        Expect(wall.GXLists[wall.Materials[0].GXIndex].Select(x => x.ID).SequenceEqual(["GX00"]), "its GX list has no numbers: they are in the MATBIN");
        MATBIN Written(string name) => port.MatbinFiles(1).Where(f => f.Name.Contains(name + ".", StringComparison.Ordinal)).Select(f => MATBIN.Read(f.Bytes)).Single();
        var bin = Written(used.Name);
        MATBIN.Sampler Sampler(MATBIN from, int number) => from.Samplers.Single(x => x.Type.Contains($"_Texture2D_{number}_", StringComparison.Ordinal));
        Expect(Sampler(bin, 2) is { Path: "m40_00_Building_02_Red_a", Unk14: { X: 1, Y: 1 } } && Sampler(bin, 0) is { Path: "m40_00_grass_15_a", Unk14: { X: 4, Y: 4 } },
            "the wall's picture is the base, the grass the top, each at its own tiling");
        Expect(Sampler(bin, 1) is { Path: "m40_00_Building_02_n", Unk14: { X: 2, Y: 2 } } && Sampler(bin, 4).Path == "m40_00_grass_15_n",
            "the wall's own normal map stays on the mesh's UV, though DS3 names it second and repeats it more; the grass's is the detail");
        // The quad is 10 m wide and 2000 / 2048 of a tile: at tiling 1 that is 1.95 tiles in 20 m, 2 in quarter octaves.
        Expect(Sampler(bin, 4).Unk14 == new Vector2(2), $"the detail has DS3's size in the world ({Sampler(bin, 4).Unk14})");
        object? Param(string name) => bin.Params.Single(p => p.Name == name).Value;
        var step = MapSlopeBlends.StepOf(2, 5, new Vector3(0, 0.5f, 0));
        Expect(Param("M_Rock__m12__snp_0_float_0") is float start && start == step.Start && Param("M_Rock__m12__snp_0_float3_0") is float[] d && d.SequenceEqual([0f, step.Direction.Y, 0f])
               && Param("M_Rock__m12__snp_0_float_1") is 1f, "DS3's own numbers");

        // A rock: its shape is the map repeated less, and the grain over it takes that one's gloss.
        var rock = ConvertOne(port, hostBnd, Stone(("1_GSBlendMap_AlbedoMap_0", "m40_00_RockSingle_a", 5), ("2_GSBlendMap_AlbedoMap_1", "m40_00_ash_a", 4),
            ("13_GSBlendMap_NormalMap_0", "m40_00_rock_46_n", 1), ("14_GSBlendMap_NormalMap_1", "m40_00_rocktile_n", 20)));
        bin = Written(rock.Materials[rock.Meshes.Single().MaterialIndex].Name);
        var grain = Sampler(bin, 4).Path;
        Expect(Sampler(bin, 1).Path == "m40_00_rock_46_n" && MapSlopeBlends.Recipes.TryGetValue(grain, out var recipe) && recipe == new MapSlopeBlends.Recipe("m40_00_rocktile_n", "m40_00_rock_46_n"),
            $"the rock's grain is baked with the rock's gloss ({grain})");
        Expect(port.Textures.Contains(grain) && port.Normals.ContainsKey(grain) && port.Slopes is { Meshes: 2, Plain: 0 }, $"it is written and counted ({port.Slopes.Summary})");
        // Gael's far dunes: the picture's own normal map is grain at 100, the dunes' shape is another map at 1.
        var dunes = ConvertOne(port, hostBnd, Stone(("1_GSBlendMap_AlbedoMap_0", "m40_00_sand_02_a", 100), ("2_GSBlendMap_AlbedoMap_1", "m40_00_sand_02_a", 100),
            ("13_GSBlendMap_NormalMap_0", "m40_00_sand_02_n", 100), ("14_GSBlendMap_NormalMap_1", "m40_00_sand_01_n", 1)));
        Expect(Sampler(Written(dunes.Materials[dunes.Meshes.Single().MaterialIndex].Name), 1).Path == "m40_00_sand_01_n", "a shape carved for the whole piece stays on its UV");
        // The bake: the grain's own slopes, one gloss.
        static byte[] Dds(byte r, byte g, byte b) => WeaponTextures.Encode(Enumerable.Range(0, 64).SelectMany(_ => new[] { r, g, b, (byte)255 }).ToArray(), 8, 8, BCnEncoder.Shared.CompressionFormat.Bc7, 98);
        var baked = MapSlopeBlends.Build("x_n", new TPF.Texture("a", 102, 0, Dds(200, 90, 10), TPF.TPFPlatform.PC), new TPF.Texture("b", 102, 0, Dds(128, 128, 160), TPF.TPFPlatform.PC))!;
        var texel = MapSkyFades.Decode(baked.Bytes).Pixels![9];
        Expect(Math.Abs(texel.r - 200) <= 3 && Math.Abs(texel.g - 90) <= 3 && Math.Abs(texel.b - 160) <= 3, $"slopes of one map, gloss of the other ({texel.r}, {texel.g}, {texel.b})");

        // Without a picture for the tops, or without the template, the stone is drawn as before.
        ConvertOne(port, hostBnd, Stone(("1_GSBlendMap_AlbedoMap_0", "m40_00_RockSingle_a", 5), ("13_GSBlendMap_NormalMap_0", "m40_00_rock_46_n", 1)));
        Expect(port.Slopes is { Meshes: 3, Plain: 1 }, $"a stone with one picture is counted as plain ({port.Slopes.Summary})");
    }

    /// <summary>
    /// The materials Elden Ring still has DS3's own shader for (MapDs3Blends): bricks with depth, of one layer, of two by a
    /// mask and of two by vertex weights, and the layered carpets whose edges are cut out.
    /// </summary>
    private static void Ds3Blends()
    {
        var (port, hostBnd) = VisualPort(layered: true);
        Expect(MapDs3Blends.Kinds.All(k => port.TemplateSummary.Contains(k + "=M[ARSN]_")), $"the templates are found ({port.TemplateSummary})");
        MATBIN Written(MapModelPort from, string name) => from.MatbinFiles(1).Where(f => f.Name.Contains(name + ".", StringComparison.Ordinal)).Select(f => MATBIN.Read(f.Bytes)).Single();
        string Map(MATBIN bin, string slot) => bin.Samplers.Single(x => x.Type.EndsWith("_GSBlendMap_" + slot, StringComparison.Ordinal)).Path;
        string Source(MATBIN bin, string slot) => MapDs3Blends.Recipes.TryGetValue(Map(bin, slot), out var recipe) ? recipe.Source : "(" + Map(bin, slot) + ")";
        Dictionary<int, float> Numbers(FLVER2 flver, FLVER2.Mesh mesh) =>
            MapUnlitLight.ParamsOf(flver.GXLists, flver.Materials[mesh.MaterialIndex]).ToDictionary(p => p.Id, p => p.Values[0]);
        static byte[] Gx(params object[] values) => values.SelectMany(v => v is int i ? BitConverter.GetBytes(i) : BitConverter.GetBytes((float)v)).ToArray();

        // Brick walls of the GXFlver Pom shaders: one layer; two by a mask, one mesh mixed and one showing its second layer alone.
        var ds3 = OverlayFlver();
        var two = ds3.Meshes.First(m => m.MaterialIndex == 1);
        ds3.Meshes.Clear();
        ds3.Materials.RemoveRange(1, ds3.Materials.Count - 1);
        FLVER2.Mesh Copy(int material, params float[] alpha)
        {
            var mesh = MapOverlays.Copy(two);
            mesh.MaterialIndex = material;
            for (int i = 0; i < mesh.Vertices.Count; i++)
                mesh.Vertices[i].Colors[0] = new FLVER.VertexColor(alpha[i % alpha.Length], 1f, 1f, 1f);
            ds3.Meshes.Add(mesh);
            return mesh;
        }
        FLVER2.Material Brick(string mtd, params (string Param, string Texture)[] textures)
        {
            var m = new FLVER2.Material("brick", @"N:\FDP\data\Material\mtd\map\" + mtd + ".mtd", 0) { GXIndex = 0 };
            foreach (var (param, texture) in textures)
                m.Textures.Add(new FLVER2.Texture(param, $@"N:\x\{texture}.tif", new Vector2(2), 0, 0, 0, 0, 0));
            return m;
        }
        ds3.Materials[0] = Brick("M[ARSN]_l_p", ("g_DiffuseTexture", "m40_00_brick_a"), ("g_BumpmapTexture", "m40_00_brick_n"), ("g_SpecularTexture", "m40_00_brick_r"));
        ds3.Materials.Add(Brick("M[ARSN]_l_p_m", ("g_DiffuseTexture", "m40_00_brick_a"), ("g_BumpmapTexture", "m40_00_brick_n"), ("g_DiffuseTexture2", "m40_00_moss_a"),
            ("g_BumpmapTexture2", "m40_00_moss_n"), ("g_SpecularTexture2", "Reflectance_010_010_010_r")));
        ds3.GXLists.Clear();
        ds3.GXLists.Add([new FLVER2.GXItem("GX01", 101, Gx(5f)), new FLVER2.GXItem("GX02", 100, Gx(0.015f, 0f, 0.58f, 8, 64, 0, 0, 0)), new FLVER2.GXItem("GX12", 100, Gx(0.02f, 0, 0, 0))]);
        Copy(0, 1f);
        Copy(1, 0.2f, 0.9f);
        Copy(1, 1f);
        var walls = ConvertOne(port, hostBnd, FLVER2.Read(ds3.Write()));
        var used = walls.Meshes.Select(m => port.Materials.Single(x => x.Name == walls.Materials[m.MaterialIndex].Name)).ToList();
        Expect(used.Count == 3 && used.All(m => m.Template.Kind == MapDs3Blends.Depth) && port.Ds3Blends is { Deep: 3, Cut: 0, Shallow: 0 },
            $"all three on the depth shader ({string.Join(", ", used.Select(m => m.Template.Kind))}; {port.Ds3Blends.Summary})");
        Expect(MapValidate.CheckFlverDraw(walls, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");
        Expect(LayoutText(walls.BufferLayouts[walls.Meshes[0].VertexBuffers[0].LayoutIndex]) == "Position0:Float3 Normal0:UByte4 Tangent0:UByte4 VertexColor0:UByte4Norm VertexColor1:UByte4Norm UV0:Short2 UV1:UByte4Norm",
            "the vertex layout the shader's inputs ask for");
        var one = Written(port, used[0].Name);
        Expect(Map(one, "AlbedoMap_0") == "m40_00_brick_a" && Source(one, "NormalMap_0") == "m40_00_brick_n" && Source(one, "ReflectanceMap_0") == "m40_00_brick_r" && one.Samplers.Single(x => x.Type.EndsWith("NormalMap_0")).Unk14 == new Vector2(2),
            $"DS3's colour, normal map and reflectance ({string.Join(", ", one.Samplers.Select(x => x.Type + "=" + x.Path))})");
        Expect(Map(one, "NormalMap_1") == MapModelPort.FlatNormal && walls.Meshes[0].Vertices.All(v => v.UVs[1].X == 0), "one layer: nothing lies over it, and its second walk ends at once");
        var numbers = Numbers(walls, walls.Meshes[0]);
        Expect(walls.GXLists[walls.Materials[walls.Meshes[0].MaterialIndex].GXIndex].Single(x => x.ID == "GXMD").Unk04 == 194
               && numbers[86] == 0.015f && numbers[134] == 0 && numbers[139] == 64 && numbers[140] == 8, $"DS3's height and steps ({string.Join(", ", numbers)})");
        var mixed = Written(port, used[1].Name);
        numbers = Numbers(walls, walls.Meshes[1]);
        Expect(Source(mixed, "NormalMap_1") == "m40_00_moss_n" && Map(mixed, "AlbedoMap_1") == "m40_00_moss_a" && numbers[86] == 0.015f && numbers[134] == 0.02f
               && walls.Meshes[1].Vertices.Select(v => MathF.Round(v.UVs[1].X, 1)).SequenceEqual([0.2f, 0.9f, 0.2f, 0.9f]), "two layers by a mask: each with its own height, DS3's vertex alpha as the weight");
        Expect(MathF.Abs(numbers[28] - MapBlendEdges.MaskFit(5).Sharpness) < 1e-4f, "mixed as the plain two-layer walls are");
        numbers = Numbers(walls, walls.Meshes[2]);
        Expect(Source(Written(port, used[2].Name), "NormalMap_0") == "m40_00_moss_n" && numbers[86] == 0.02f, $"a mesh that shows its second layer alone has that one's height ({numbers[86]})");
        Expect(port.Normals[Map(one, "NormalMap_0")] == "m40_00_brick_r" && port.Textures.IsSupersetOf([Map(one, "NormalMap_0"), Map(one, "ReflectanceMap_0"), Map(mixed, "ReflectanceMap_1")]),
            "the textures are written, and the gloss is converted under DS3's reflectance");

        // DS3's own MultiBlend materials: the same shader under the same numbers, weights and edge texture.
        FLVER2 Terrain(string mtd, string shader, int layers)
        {
            var f = BlendFlver();
            f.Meshes.RemoveRange(1, f.Meshes.Count - 1);
            f.Materials.RemoveRange(1, f.Materials.Count - 1);
            var m = f.Materials[0];
            m.MTD = @"N:\FDP\data\Material\mtd\map\MultiBlend\" + mtd + ".mtd";
            m.Textures.RemoveAll(t => System.Text.RegularExpressions.Regex.Match(t.ParamName, @"Map_(\d)$") is { Success: true } x && int.Parse(x.Groups[1].Value) >= layers);
            foreach (var t in m.Textures)
                t.ParamName = t.ParamName.Replace("MultiBlend4_et1", shader);
            for (int i = 0; i < 4; i++)
                f.Meshes[0].Vertices[i].Colors[0] = new FLVER.VertexColor(i == 0 ? 0.25f : 1f, 1f, 1f, 1f);
            f.Meshes[0].Vertices[0].UVs[2] = new Vector3(0.1f, 0.3f, 0);
            f.GXLists.Clear();
            f.GXLists.Add([new FLVER2.GXItem("GXMD", 194, Gxmd((27, 0.85f), (28, 2f), (53, 1.5f), (86, 0.03f), (134, 0.025f), (139, 32f), (140, 4f)))]);
            return FLVER2.Read(f.Write());
        }
        var ground = ConvertOne(port, hostBnd, Terrain("M[ARSN]_2m_pom_l", "MultiBlend2_et1_p", 2));
        var deep = port.Materials.Single(x => x.Name == ground.Materials[ground.Meshes.Single().MaterialIndex].Name);
        numbers = Numbers(ground, ground.Meshes[0]);
        Expect(deep.Template.Kind == MapDs3Blends.Depth && numbers[27] == 0.85f && numbers[28] == 2 && numbers[53] == 1.5f && numbers[86] == 0.03f && numbers[134] == 0.025f && numbers[139] == 32 && numbers[140] == 4,
            $"DS3's numbers as they are ({deep.Template.Kind}: {string.Join(", ", numbers)})");
        Expect(Map(Written(port, deep.Name), "BlendEdgeTexture") == "m40_00_mask_image_000" && MathF.Abs(ground.Meshes[0].Vertices[0].Colors[0].A - 0.25f) < 0.01f, "DS3's edge texture, and its vertex alpha scales the sharpness");
        var carpet = ConvertOne(port, hostBnd, Terrain("M[ARSN]_3m_edg_l", "MultiBlend3_et1_e", 3));
        var cut = port.Materials.Single(x => x.Name == carpet.Materials[carpet.Meshes.Single().MaterialIndex].Name);
        var bin = Written(port, cut.Name);
        Expect(cut.Template.Kind == MapDs3Blends.Edge3 && carpet.Meshes[0].Vertices.Count == 4 && Numbers(carpet, carpet.Meshes[0]).Keys.Order().SequenceEqual([27, 28, 53])
               && carpet.GXLists[carpet.Materials[0].GXIndex].Single(x => x.ID == "GXMD").Unk04 == 163, $"the carpet stays whole on the cut-out shader ({cut.Template.Kind})");
        Expect(Map(bin, "AlbedoMap_2") == "m40_00_ground_003_a" && Map(bin, "NormalMap_2") == "m40_00_ground_003_n" && bin.Params.Single(p => p.Name == "g_AlphaRef").Value is int[] and [10, 0]
               && MathF.Abs(carpet.Meshes[0].Vertices[0].UVs[1].X - 0.1f) < 0.01f && MathF.Abs(carpet.Meshes[0].Vertices[0].UVs[1].Y - 0.3f) < 0.01f, "its three layers, their weights, and DS3's alpha cut");
        Expect(MapDs3Blends.Recipes[Map(bin, "ReflectanceMap_1")].Source == "", "a layer without a reflectance map reads a made one");

        // The textures: the height stays through the gloss conversion, and no reflectance map is ever the grey stand-in.
        static byte[] Dds(byte r, byte g, byte b, byte a) => WeaponTextures.Encode(Enumerable.Range(0, 64).SelectMany(_ => new[] { r, g, b, a }).ToArray(), 8, 8, BCnEncoder.Shared.CompressionFormat.Bc7, 98);
        var made = MapDs3Blends.Build("x_n", new MapDs3Blends.Recipe("n", true), new TPF.Texture("n", 106, 0, Dds(200, 90, 60, 77), TPF.TPFPlatform.PC))!;
        var texel = MapSkyFades.Decode(Ds3Surface.Normal(made.Bytes, null, "Reflectance_060_060_060_r")!).Pixels![9];
        Expect(Math.Abs(texel.a - 77) <= 3 && Math.Abs(texel.r - 200) <= 3 && Math.Abs(texel.b - 255 * Ds3Surface.Gloss(60 / 255f)) <= 6, $"height and slopes kept, gloss converted ({texel.r}, {texel.g}, {texel.b}, {texel.a})");
        byte Flat(string source) => MapSkyFades.Decode(MapDs3Blends.Build("x_r", new MapDs3Blends.Recipe(source, false), null)!.Bytes).Pixels![5].g;
        Expect(MapDs3Blends.Build("x_n", new MapDs3Blends.Recipe("n", true), null) is null && Math.Abs(Flat("m40_00_gone_r") - 56) <= 4 && Math.Abs(Flat("Reflectance_120_120_120_r") - 120) <= 4,
            $"a missing reflectance map is plain stone's or the colour in its name ({Flat("m40_00_gone_r")}, {Flat("Reflectance_120_120_120_r")})");

        // Without the templates they are drawn as before: one layer flat, the carpet a mesh per layer.
        var (bare, bareBnd) = VisualPort();
        ConvertOne(bare, bareBnd, FLVER2.Read(ds3.Write()));
        Expect(bare.Materials.All(m => m.Template.Kind is "opaque" or "plain") && bare.Ds3Blends is { Deep: 0, Shallow: > 0 }, $"no template: plain walls, counted ({bare.Ds3Blends.Summary})");
    }

    /// <summary>
    /// DS3's SandBlend on Elden Ring's desert shader: DS3's numbers, the vertex weights and the slopes in made textures, the
    /// drifting ones in the layers that drift, and a print (blood, footprints) as the third layer.
    /// </summary>
    private static void SandBlends()
    {
        // Gael's floor's numbers, as its GXMD has them.
        var numbers = MapSandBlends.Numbers.Of([new(141, 1, [2f]), new(140, 1, [0.75f]), new(195, 1, [0.5f]), new(194, 1, [0.8f]), new(207, 2, [0.01f, 0.011f]), new(83, 11, [0.235f, 0.235f, 0.235f, 1, 1])]);
        Expect(numbers == MapSandBlends.Numbers.Of([]), $"an unread number is Gael's floor's ({numbers})");
        Expect(numbers.Waves(1, 0.5f) == 1 && numbers.Waves(0, 0.5f) == 0 && MathF.Abs(numbers.Waves(0.7f, 0.4f) - 1.75f * (0.7f - 0.41f * 2 * 0.3f)) < 1e-5f, "the waves' share");
        Expect(numbers.Gust(0.5f, 0, 0.5f) == 0 && MathF.Abs(numbers.Gust(0.5f, 0.8f, 0.4f) - 1.8f * (0.4f - 0.5f * 0.41f * 0.6f)) < 1e-5f, "a gust's share");
        Expect(MapSandBlends.Over(0.5f, 0.3f) == 0.3f && MapSandBlends.Over(0.7f, 0.5f) == 0.7f, "a flat map laid over or under another leaves it as it is");
        // What drifts times what stays: with every value as often in both textures, the slope Elden Ring shows is DS3's on the average.
        var even = Enumerable.Repeat(1 / 256f, 256).ToArray();
        var gusts = new MapSandBlends.Gusts(numbers, even, even);
        double got = 0, want = 0, off = 0;
        for (int g = 0; g < 256; g++)
            for (int p = 0; p < 256; p += 5)
            {
                float shown = gusts.Share(0.5f, p / 255f) * (gusts.Slope(g / 255f) - 0.5f), real = numbers.Gust(0.5f, g / 255f, p / 255f) * (MapSandBlends.GustSlope - 0.5f);
                (got, want, off) = (got + shown, want + real, off + Math.Abs(shown - real));
            }
        Expect(Math.Abs(got / want - 1) < 0.05 && off / Math.Abs(want) < 0.25, $"the gusts' two halves make DS3's gust (mean {got / want:P0}, off by {off / Math.Abs(want):P0})");
        Expect(gusts.Slope(0) == 0.5f && gusts.Slope(1) < 0.01f && gusts.Share(0, 0.5f) == 0, "no slope between gusts, all of a normal map's room in one, none without the weight");
        Expect(MapSandBlends.Tint(new Vector3(0.28f), 0.04f) is { X: > 0.95f and <= 1 } && MapSandBlends.Tint(new Vector3(0.28f), 0.235f).X is > 1.2f and < 1.4f, "DS3's broad highlight goes into the colour");

        var (port, hostBnd) = VisualPort(layered: true);
        Expect(port.TemplateSummary.Contains("sand=m11_00_404"), $"the desert template is found ({port.TemplateSummary})");
        FLVER2 Desert(string shader, float turn, params (int Slot, string Texture, float X, float Y)[] textures)
        {
            var ds3 = BlendFlver();
            ds3.Meshes.RemoveRange(1, ds3.Meshes.Count - 1);
            bool printed = shader == "SandBlend_2";
            var layout = ds3.BufferLayouts[0];
            layout.RemoveAll(x => x.Semantic == FLVER.LayoutSemantic.UV);
            layout.AddRange(Enumerable.Range(0, printed ? 3 : 2).Select(i => new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV, i)));
            layout.AddRange(Enumerable.Range(printed ? 3 : 2, 3).Select(i => new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, i)));
            // The quad takes a twentieth of the UV: textures over its square repeat 16 times, so they are small.
            foreach (var v in ds3.Meshes[0].Vertices)
            {
                var uv = v.UVs[0] / 20;
                v.UVs.Clear();
                v.UVs.Add(uv);
                v.UVs.Add(uv * 10);
                if (printed)
                    v.UVs.Add(new Vector3(uv.X * MathF.Cos(turn) - uv.Y * MathF.Sin(turn), uv.X * MathF.Sin(turn) + uv.Y * MathF.Cos(turn), 0) * 4);
                foreach (float weight in new[] { 0.7f, 0.5f, v.Positions[0].X / 10 })
                    v.UVs.AddRange([new Vector3(weight, 0, 0), Vector3.Zero]);
            }
            var m = new FLVER2.Material("sand", @"N:\FDP\data\Material\mtd\map\Special\M[SandBlendA]_l.mtd", 0) { GXIndex = 0 };
            foreach (var (slot, texture, x, y) in textures)
                m.Textures.Add(new FLVER2.Texture($"{shader}_snp_Texture2D_{slot}_GSBlendMap_Map_{slot}", $@"N:\x\{texture}.tif", new Vector2(x, y), 0, 0, 0, 0, 0));
            ds3.Materials.Clear();
            ds3.Materials.Add(m);
            ds3.Meshes[0].MaterialIndex = 0;
            return FLVER2.Read(ds3.Write());
        }
        (int, string, float, float)[] floor = [(1, "m51_01_sabaku_02_a", 50, 50), (3, "m51_01_sabaku_11_n", 33, 33), (14, "m51_01_sabaku_04_n", 25, 25), (5, "m51_01_sabaku_05_n", 18, 18),
            (0, "m51_01_sabaku_06_n", 100, 100), (6, "m51_01_sabaku_07_n", 2, 5), (4, "m51_00_sand_mask_01_m", 40, 20), (2, "m51_00_sand_mask_01_m", 5, 6)];
        MATBIN Written(FLVER2 made)
        {
            var used = port.Materials.Single(x => x.Name == made.Materials[made.Meshes.Single().MaterialIndex].Name);
            Expect(used.Template.Kind == MapSandBlends.Kind, $"on the desert shader ({used.Template.Kind})");
            Expect(MapValidate.CheckFlverDraw(made, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");
            return port.MatbinFiles(1).Where(f => f.Name.Contains(used.Name + ".", StringComparison.Ordinal)).Select(f => MATBIN.Read(f.Bytes)).Single();
        }
        static MATBIN.Sampler Sampler(MATBIN from, int number) => from.Samplers.Single(x => x.Type.Contains($"_Texture2D_{number}_", StringComparison.Ordinal));
        static object Param(MATBIN from, string name) => from.Params.Single(p => p.Name.EndsWith("_snp_0_" + name, StringComparison.Ordinal)).Value;
        static MapSandBlends.Recipe Recipe(MATBIN.Sampler s, string part) =>
            MapSandBlends.Recipes.TryGetValue(s.Path, out var r) && r.Part == part ? r : throw new Exception($"{s.Type} holds {s.Path}, not the sand's {part}");

        // Open sand: ground, waves, gusts; the shape and the ripples on top.
        var bin = Written(ConvertOne(port, hostBnd, Desert("SandBlend", 0, [.. floor, (13, "m51_01_sabaku_03_n", 1, 1)])));
        Expect(new[] { 1, 2, 8 }.All(k => Sampler(bin, k) is { Path: "m51_01_sabaku_02_a", Unk14: { X: 50, Y: 50 } }), "one picture in all three layers");
        Expect(Recipe(Sampler(bin, 5), "ground").Look.Grain is { Name: "m51_01_sabaku_11_n", Tiling: { X: 330, Y: 330 } } && Sampler(bin, 5).Unk14 == new Vector2(25), "the grain, on DS3's second UV set, is ten times finer");
        Expect(Sampler(bin, 6) is { Path: "m51_01_sabaku_05_n", Unk14: { X: 18, Y: 18 } } && Sampler(bin, 7) is { Path: "m51_01_sabaku_06_n", Unk14: { X: 100, Y: 100 } }, "waves over the ground, ripples on top");
        Expect(Recipe(Sampler(bin, 15), "gusts").Weights is null && Sampler(bin, 15).Unk14 == new Vector2(5, 6) && Param(bin, "float2_1") is float[] and [0.01f, 0.011f], "the gusts drift at DS3's speed");
        Expect(Param(bin, "float2_3") is float[] and [0f, 0f] && Param(bin, "float2_2") is float[] and [0f, 0f] && Param(bin, "float_7") is 0f && Param(bin, "float_3") is 1f && Param(bin, "float_5") is 1f, "the ground and the waves stay");
        Expect(MathF.Abs(1.4f * 2 * (float)Param(bin, "float_0") - 1) < 1e-6f && MathF.Abs(1.4f * 2 * (float)Param(bin, "float_4") - 1) < 1e-6f, "each step is the mask itself");
        var mask = Recipe(Sampler(bin, 0), "mask");
        var shape = Recipe(Sampler(bin, 4), "shape");
        Expect(Sampler(bin, 0).Unk14 == new Vector2(16) && Sampler(bin, 4).Unk14 == new Vector2(16) && shape.Maps.Any(m => m.Name == "m51_01_sabaku_03_n"), "both over the mesh's own square, the dunes in the shape");
        Expect(port.Textures.Contains(Sampler(bin, 0).Path) && port.Textures.Contains(Sampler(bin, 4).Path) && port.Textures.Contains(Sampler(bin, 7).Path) && port.Normals.ContainsKey("m51_01_sabaku_05_n")
               && !port.Normals.ContainsKey(Sampler(bin, 5).Path) && port.Sands is { Meshes: 1, Printed: 0, Plain: 0 }, $"all written and counted ({port.Sands.Summary})");
        Expect(bin.Params.Single(p => p.Name == "g_DiffuseMapColor").Value is float[] { Length: 3 } tint && MathF.Abs(tint[0] - 0.96f) < 0.001f, "painted as DS3's, which reflects no more than ordinary stone");

        // The textures themselves, from flat DS3 ones: patches and gust texture at 100 of 255, the rest without slope.
        static TPF.Texture Flat(byte v) => new("x", 102, 0, WeaponTextures.Encode(Enumerable.Range(0, 64).SelectMany(_ => new[] { v, v, v, (byte)255 }).ToArray(), 8, 8, BCnEncoder.Shared.CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
        (float X, float Y) Texel(MapSandBlends.Recipe recipe, float across)
        {
            var made = MapSandBlends.Build("x", recipe, name => Flat(name.EndsWith("_m", StringComparison.Ordinal) ? (byte)100 : name == "m51_01_sabaku_05_n" ? (byte)200 : (byte)128))
                ?? throw new Exception(recipe.Part + " wasn't made");
            var (pixels, w, h) = MapSkyFades.Decode(made.Bytes);
            var at = recipe.Weights is { } weights ? (weights.Min + new Vector2(across, 0.5f) / weights.Tiling) * weights.Tiling : new Vector2(across, 0.5f);
            var c = pixels![(int)((at.Y - MathF.Floor(at.Y)) * h) * w + (int)((at.X - MathF.Floor(at.X)) * w)];
            return (c.r / 255f, c.g / 255f);
        }
        float patch = 100 / 255f, blown = numbers.Gust(0.5f, patch, patch);
        var middle = Texel(mask, 0.5f);
        Expect(MathF.Abs(middle.X - numbers.Waves(0.7f, patch)) < 0.03f, $"the mask holds the waves' share ({middle.X:F2})");
        Expect(blown > 0 && MathF.Abs(middle.Y * (0.5f - Texel(Recipe(Sampler(bin, 15), "gusts"), 0.5f).X) - blown * (0.5f - MapSandBlends.GustSlope)) < 0.02f, "mask and drifting map make DS3's gust");

        // Blood on the ground: the third layer is the print, on its own tiling; the ground goes on top, the waves into the shape.
        bin = Written(ConvertOne(port, hostBnd, Desert("SandBlend_2", 0, [.. floor, (8, "m51_01_Blood_01_a", 2, 2)])));
        Expect(Sampler(bin, 8) is { Path: "m51_01_Blood_01_a", Unk14: { X: 8, Y: 8 } } && Sampler(bin, 1).Path == "m51_01_sabaku_02_a", $"the blood on its own UV set's tiling ({Sampler(bin, 8).Unk14})");
        Expect(Sampler(bin, 5).Path == "m51_01_sabaku_06_n" && Recipe(Sampler(bin, 6), "gusts").Weights is null && Recipe(Sampler(bin, 15), "gusts").Weights is not null && Recipe(Sampler(bin, 7), "ground") is not null,
            "ripples, gusts, gusts under the print, the ground on top");
        Expect(Param(bin, "float_3") is float strength && MathF.Abs(strength - (1 - numbers.Waves(0.7f, 0.5f))) < 0.02f, $"the ground is as strong as the waves leave it ({Param(bin, "float_3")})");
        mask = Recipe(Sampler(bin, 0), "mask");
        // The weight goes from 0 to 1 across the quad, which takes 0.78 of its square.
        Expect(Texel(mask, 0.2f).Y < 0.02f && Texel(mask, 0.85f).Y > 0.98f && MathF.Abs(Texel(mask, 0.6f).Y - numbers.Blood(0.5f + 0.1f / 0.78f)) < 0.08f, "the print's share follows its vertex weight");
        // The waves (200 of 255) are in the shape by their share, less what a gust flattens.
        float waves = (200 - 128) / 255f * numbers.Waves(0.7f, patch) * (1 - (1 - 2 * MapSandBlends.GustSlope) * blown);
        Expect(MathF.Abs(Texel(Recipe(Sampler(bin, 4), "shape"), 0.5f).X - 0.5f - waves) < 0.03f, $"the waves are in the shape ({Texel(Recipe(Sampler(bin, 4), "shape"), 0.5f).X - 0.5f:F2}, DS3 {waves:F2})");
        // Footprints along a trail: turned against the ground, so drawn over the mesh's square.
        bin = Written(ConvertOne(port, hostBnd, Desert("SandBlend_2", 0.6f, [.. floor, (8, "m51_01_Footprints_00_a", 2, 2)])));
        Expect(Recipe(Sampler(bin, 8), "print").Weights is { Print: not null } trail && MathF.Abs(trail.Turns() - 4) < 0.1f && Sampler(bin, 8).Unk14 == new Vector2(16), "a turned print is drawn along its trail");
        Expect(port.Sands is { Meshes: 3, Printed: 2, Plain: 0 }, $"counted ({port.Sands.Summary})");

        // Without one of its textures the sand is drawn as before.
        ConvertOne(port, hostBnd, Desert("SandBlend", 0, floor[..6]));
        Expect(port.Sands is { Meshes: 3, Plain: 1 }, $"a sand without its gusts is counted as plain ({port.Sands.Summary})");
    }

    /// <summary>
    /// DS3's plants on Elden Ring's: the lever of each vertex from DS3's bend and the model's height, a back of its own for a
    /// mesh drawn from both sides, and a mesh nobody painted left standing.
    /// </summary>
    private static void Plants()
    {
        // A leaf card 16 m up a tree: its foot (bend 0) and its two tips. DS3's second UV holds phase, bend and speed.
        FLVER2 Leaf(string mtd, bool bothSides, params float[] bends)
        {
            var ds3 = SyntheticFlver(0x20014, $@"N:\FDP\data\Material\mtd\map\{mtd}.mtd", ("g_DiffuseTexture", @"N:\x\m40_00_leaf_a.tif"), ("g_BumpmapTexture", @"N:\x\m40_00_leaf_n.tif"));
            ds3.Header.BoundingBoxMax = new Vector3(10, 16, 10);
            ds3.BufferLayouts[0] =
            [
                new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
                new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV),
                new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1),
            ];
            for (int i = 0; i < 3; i++)
            {
                var v = ds3.Meshes[0].Vertices[i];
                v.Tangents.RemoveAt(1);
                v.Colors.Add(new FLVER.VertexColor(1f, 1f, 0f, 1f));
                v.UVs.Add(new Vector3(bends[i] == 1 ? 1 : 0.3f, bends[i], 0));
                v.UVs.Add(new Vector3(bends[i] == 1 ? 1 : 0.29f, 0, 0));
            }
            ds3.Meshes[0].FaceSets[0].CullBackfaces = !bothSides;
            return FLVER2.Read(ds3.Write());
        }
        var (port, hostBnd) = VisualPort();
        var made = ConvertOne(port, hostBnd, Leaf("M[ARSN]_e_grass", true, 0, 0.4f, 0.2f));
        var mesh = made.Meshes.Single();
        Expect(port.Materials.Single(x => x.Name == made.Materials[mesh.MaterialIndex].Name).Template.Kind == MapWind.Kind && MapValidate.CheckFlverDraw(made, port.TemplateLayouts()).ToList() is { Count: 0 },
            "on Elden Ring's plant shader, and the validator accepts it");
        // sqrt(16) * 0.4 * (10 * 0.4 + 1) = 8 of the 12 that a lever of 1 carries.
        Expect(MathF.Abs(MapWind.Lever(0.4f, 16) - MathF.Sqrt(8f / 12)) < 1e-4f && MapWind.Lever(0.5f, 100) == 1 && MapWind.Lever(0, 16) == 0, "the lever carries DS3's travel, up to the most Elden Ring takes");
        Expect(mesh.Vertices.Take(3).Select(v => v.UVs[1].Y).Zip([0, MapWind.Lever(0.4f, 16), MapWind.Lever(0.2f, 16)]).All(x => MathF.Abs(x.First - x.Second) < 0.005f)
               && mesh.Vertices.All(v => v.UVs[1].X == 0), $"each vertex has its lever ({string.Join(" ", mesh.Vertices.Select(v => v.UVs[1].Y))})");
        // What Elden Ring makes of it: 0.05 * force * (sway + lean) * lever^2 is DS3's sqrt(H) * force * (sway + 10 bend) * bend at full sway.
        Expect(MathF.Abs(0.05f * MapWind.WindStrength * (1 + MapWind.Lean) * MathF.Pow(MapWind.Lever(0.4f, 16), 2) - 4 * (1 + 4) * 0.4f) < 0.01f, "both games' formulas give the same travel");
        Expect(mesh.Vertices.Count == 6 && mesh.FaceSets.Single() is { CullBackfaces: true, TriangleStrip: false } faces && faces.Indices.SequenceEqual([0, 1, 2, 3, 5, 4]), "a back of its own, turned round");
        Expect(mesh.Vertices[3] is { } back && back.Normal.Y < -0.95f && mesh.Vertices[0].Normal.Y > 0.95f && back.Tangents[0].X > 0.95f && back.Tangents[0].W * mesh.Vertices[0].Tangents[0].W < 0
               && back.UVs[1] == mesh.Vertices[0].UVs[1], "the back's normal is the front's turned round, over the same bumps, and it sways along");

        // Drawn from one side: no back. Nobody painted it: it stands still.
        mesh = ConvertOne(port, hostBnd, Leaf("M[ARSN]_l_e_grass", false, 1, 1, 1)).Meshes.Single();
        Expect(mesh.Vertices.Count == 3 && mesh.Vertices.All(v => v.UVs[1].Y == 0), "an unpainted mesh stands still, and one drawn from the front alone keeps its faces");
        Expect(port.Plants is { Meshes: 2, Still: 1, Backs: 1 }, $"counted ({port.Plants.Summary})");
        // What does not sway in DS3 stays on the plain cut-out shader.
        made = ConvertOne(port, hostBnd, Leaf("M[ARSN]_e", true, 0, 0.4f, 0.2f));
        Expect(port.Materials.Single(x => x.Name == made.Materials[made.Meshes.Single().MaterialIndex].Name).Template.Kind == "edge" && made.Meshes[0].Vertices.Count == 3, "a grate is no plant");
    }

    /// <summary>
    /// DS3's M[Interior] on Elden Ring's: the same numbers, the rooms' repeat in the UV, DS3's glass and its light at the
    /// port's exposure. Without Elden Ring's material the picture is drawn flat, as before.
    /// </summary>
    private static void LitWindows()
    {
        FLVER2 Window(params MapUnlitLight.Param[] numbers)
        {
            var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[Interior].mtd", ("Interior_snp_Texture2D_1_EmissiveMap_0", @"N:\x\M37_00_Outside_CedPlaceHolder_a.tif"),
                ("Interior_snp_Texture2D_0_NormalMap_0", @"N:\x\m37_00_win_08_n.tif"), ("Interior_snp_Texture2D_2_ReflectanceMap_0", @"N:\x\M37_00_Outside_CedPlaceHolder_r.tif"));
            ds3.Materials[0].Textures[1].TilingScale = new Vector2(3);
            ds3.GXLists[0].Clear();
            ds3.GXLists[0].Add(new FLVER2.GXItem("GXMD", 166, MapUnlitLight.WriteGxmd([.. numbers])));
            return FLVER2.Read(ds3.Write());
        }
        // The window of m37_00 000211, but over 2 x 3 rooms.
        MapUnlitLight.Param[] own = [new(146, 11, [0.654f, 0.8f, 1, 1, 0.1f]), new(148, 1, [0.7f]), new(127, 2, [0.1f, 0.2f]), new(147, 2, [2f, 3f])];
        var (port, hostBnd) = VisualPort(layered: true);
        port.UnlitScale = 0.5f;
        port.TextureLook = path => path.Contains("PlaceHolder_r", StringComparison.Ordinal) ? new MapWaters.Texel(new Vector3(0.2f), 1, 0) : null;
        Expect(port.TemplateSummary.Contains("window=m10_00_855"), $"the window template is found ({port.TemplateSummary})");
        var made = ConvertOne(port, hostBnd, Window(own));
        var used = port.Materials.Single(x => x.Name == made.Materials[made.Meshes.Single().MaterialIndex].Name);
        Expect(used.Template.Kind == MapWindows.Kind && MapValidate.CheckFlverDraw(made, port.TemplateLayouts()).ToList() is { Count: 0 }, $"on the window shader, and the validator accepts it ({used.Template.Kind})");
        var corners = made.Meshes[0].Vertices.Select(v => v.UVs[0]).ToList();
        Expect(MathF.Abs(corners.Max(c => c.X) - corners.Min(c => c.X) - 2 * 2048) < 2 && MathF.Abs(corners.Max(c => c.Y) - corners.Min(c => c.Y) - 3 * 2048) < 2
               || MathF.Abs(corners.Max(c => c.X) - corners.Min(c => c.X) - 2) < 0.01f && MathF.Abs(corners.Max(c => c.Y) - corners.Min(c => c.Y) - 3) < 0.01f, $"its UV goes over 2 x 3 rooms ({string.Join(" ", corners)})");
        MATBIN Written(string name) => port.MatbinFiles(1).Where(f => f.Name.Contains(name + ".", StringComparison.Ordinal)).Select(f => MATBIN.Read(f.Bytes)).Single();
        var bin = Written(used.Name);
        MATBIN.Sampler Sampler(int number) => bin.Samplers.Single(x => x.Type.Contains($"_Texture2D_{number}_", StringComparison.Ordinal));
        object Param(string name) => bin.Params.Single(p => p.Name.EndsWith("_snp_0_" + name, StringComparison.Ordinal)).Value;
        Expect(Sampler(1) is { Path: "M37_00_Outside_CedPlaceHolder_a", Unk14: { X: 1, Y: 1 } } && Sampler(2).Path == "M37_00_Outside_CedPlaceHolder_r" && Sampler(0) is { Path: "m37_00_win_08_n", Unk14: { X: 1.5f, Y: 1 } },
            "room, glass and the glass's normal map, whose three repeats stay three over the wider UV");
        Expect(Param("float_0") is 0.7f && Param("float2_0") is float[] and [0.1f, 0.2f], "DS3's depth and bend");
        Expect(Param("color_0") is float[] { Length: 5 } c && c[0] == 0.654f && c[1] == 0.8f && MathF.Abs(c[4] - 0.1f * 0.8f * 0.5f) < 1e-5f, "DS3's light, less what the glass reflects, at the port's exposure");
        Expect(port.Textures.IsSupersetOf(["M37_00_Outside_CedPlaceHolder_a", "M37_00_Outside_CedPlaceHolder_r", "m37_00_win_08_n"]) && port.Normals.ContainsKey("m37_00_win_08_n") && port.Windows.Deep == 1, $"written and counted ({port.Windows.Summary})");
        // What the model doesn't say is DS3's default; the UV stays.
        made = ConvertOne(port, hostBnd, Window());
        bin = Written(made.Materials[made.Meshes.Single().MaterialIndex].Name);
        Expect(Param("float_0") is 1f && Param("color_0") is float[] and [1f, 1f, 1f, ..] && Sampler(0).Unk14 == new Vector2(3), "DS3's defaults");

        (port, hostBnd) = VisualPort();
        made = ConvertOne(port, hostBnd, Window(own));
        used = port.Materials.Single(x => x.Name == made.Materials[made.Meshes.Single().MaterialIndex].Name);
        Expect(used.Template.Kind != MapWindows.Kind && used.Albedo == "M37_00_Outside_CedPlaceHolder_a" && made.Meshes[0].Vertices.Max(v => v.UVs[0].X) is 2048 or 1, $"without the shader, the flat picture as before ({used.Template.Kind})");
    }

    /// <summary>DS3's light through surfaces: which parts of a mesh, how much, and on which of Elden Ring's shaders.</summary>
    private static void LightThrough()
    {
        // Eight floor triangles side by side, each with its own green.
        byte[] Floor(string mtd, float? scale, params float[] greens)
        {
            var ds3 = SyntheticFlver(0x20014, $@"N:\FDP\data\Material\mtd\map\{mtd}.mtd", ("g_DiffuseTexture", @"N:\x\m40_00_tile_301_a.tif"), ("g_BumpmapTexture", @"N:\x\m40_00_tile_301_n.tif"));
            ds3.Materials[0].Textures[1].TilingScale = new Vector2(3, 6);
            if (scale is { } times)
                ds3.GXLists[0].Add(new FLVER2.GXItem("GX05", 100, [.. BitConverter.GetBytes(times), .. new byte[12]]));
            ds3.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor));
            var mesh = ds3.Meshes[0];
            var corners = mesh.Vertices.ToList();
            mesh.Vertices.Clear();
            foreach (var (green, at) in greens.Select((g, at) => (g, at)))
                foreach (var corner in corners)
                {
                    var v = new FLVER.Vertex(corner);
                    v.Positions[0] += new Vector3(20 * at, 0, 0);
                    v.Colors.Add(new FLVER.VertexColor(1f, 1f, green, 1f));
                    mesh.Vertices.Add(v);
                }
            mesh.FaceSets[0].Indices = [.. Enumerable.Range(0, mesh.Vertices.Count)];
            mesh.FaceSets[0].TriangleStrip = false;
            return ds3.Write();
        }
        List<(string Kind, float? Through, int Triangles, float From)> Of(MapModelPort port, FLVER2 made) => made.Meshes
            .Select(m => (port.Materials.Single(x => x.Name == made.Materials[m.MaterialIndex].Name), m))
            .Select(x => (x.Item1.Template.Kind, x.Item1.Through, x.m.FaceSets[0].Indices.Count / 3, x.m.Vertices.Min(v => v.Position.X))).OrderBy(x => x.Item4).ToList();
        MATBIN Bin(MapModelPort port, string kind) => port.Materials.Where(x => x.Template.Kind == kind).Select(m => port.MatbinFiles(1).Single(f => f.Name.Contains(m.Name + ".", StringComparison.Ordinal))).Select(f => MATBIN.Read(f.Bytes)).Single();
        object Param(MATBIN bin, string name) => bin.Params.Single(p => p.Name.EndsWith("_snp_0_" + name, StringComparison.Ordinal)).Value;

        Vector2 Tiling(MATBIN bin, string sampler) => bin.Samplers.Single(x => x.Type.EndsWith(sampler, StringComparison.Ordinal)).Unk14;

        // The bonfire's floor: ash on three tiles, thin ash on one, bare stone on the rest.
        var floor = Floor("M[ARSN]_l", 1, 0, 0, 0, 0, 0.32f, 1, 1, 0.98f);
        var (port, hostBnd) = VisualPort(layered: true);
        var made = ConvertOne(port, hostBnd, FLVER2.Read(floor));
        var parts = Of(port, made);
        Expect(parts is [("opaque", null, 4, 0), (MapTranslucency.Kind, 0.3f, 1, 80), (MapTranslucency.Kind, 1, 3, 100)], $"cut into what is dense and what lets light through ({string.Join(", ", parts)})");
        Expect(MapValidate.CheckFlverDraw(made, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts it");
        Expect(port.Translucent is { Dense: 0 } stats && stats.Meshes.Values.Sum() == 2 && stats.Summary.Contains("1 at 0.3, 1 at 1"), $"counted ({port.Translucent.Summary})");

        // Leaves of paper (_tr_e): cut out, their scale in GX05.
        (port, hostBnd) = VisualPort(layered: true);
        parts = Of(port, ConvertOne(port, hostBnd, FLVER2.Read(Floor("M[ARSN]_tr_e", 1.5f, 1, 1))));
        Expect(parts is [(MapTranslucency.EdgeKind, 1.5f, 2, 0)], $"the scale of the material counts ({string.Join(", ", parts)})");
        var paper = Bin(port, MapTranslucency.EdgeKind);
        Expect(Param(paper, "float_3") is float through && MathF.Abs(through - 1.5f * MapTranslucency.PerDs3) < 1e-6f && Param(paper, "float_1") is 0f, $"Elden Ring's number for it, and no weave over it ({Param(paper, "float_3")}, {Param(paper, "float_1")})");
        Expect(paper.Params.Single(p => p.Name == "g_AlphaRef").Value is int[] and [128, 0], "cut where the plain cut-out materials are");
        Expect(paper.Samplers.Single(x => x.Type.EndsWith("_AlbedoMap_0", StringComparison.Ordinal)) is { Path: "m40_00_tile_301_a" } && paper.Samplers.Single(x => x.Type.EndsWith("_NormalMap_0", StringComparison.Ordinal)) is { Path: "m40_00_tile_301_n" }
            && paper.Samplers.Single(x => x.Type.EndsWith("_NormalMap", StringComparison.Ordinal)) is { Path: "" }, "DS3's picture and normal map");
        Expect(Tiling(paper, "_AlbedoMap_0") == Vector2.One && Tiling(paper, "_NormalMap_0") == new Vector2(3, 6), "each repeated as often as DS3 repeats it");

        // What DS3's shader doesn't read (no GX05), what bends with bones, and builds without the shader: as before.
        (port, hostBnd) = VisualPort(layered: true);
        Expect(Of(port, ConvertOne(port, hostBnd, FLVER2.Read(Floor("M[ARSN]", null, 1, 1)))) is [("opaque", null, 2, 0)] && port.Translucent.Meshes.IsEmpty, "a plain material's white vertices say nothing");
        (port, hostBnd) = VisualPort();
        Expect(Of(port, ConvertOne(port, hostBnd, FLVER2.Read(floor))) is [("opaque", null, 8, 0)] && port.Translucent.Dense == 1, $"without the shader, dense and whole ({port.Translucent.Summary})");
        Expect(Tiling(Bin(port, "opaque"), "_AlbedoMap_0") == Vector2.Zero && Tiling(Bin(port, "opaque"), "_NormalMap_0") == new Vector2(3, 6), "a plain material's normal map repeats on its own too");

        // Fur on an object: cut into its strands, in the colour DS3 multiplies them with.
        (port, hostBnd) = VisualPort(layered: true);
        port.TextureLook = path => path.Contains("wolf_a", StringComparison.Ordinal) ? new MapWaters.Texel(new Vector3(0.1f, 0.05f, 0.02f), 1, 0) : null;
        var fur = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\character\C[Fur].mtd", ("Fur_FDP_snp_Texture2D_2_AlbedoMap_1", @"N:\x\wolf_a.tif"),
            ("Fur_FDP_snp_Texture2D_1_AlbedoMap_0", @"N:\x\wolf_hair_a.tif"), ("Fur_FDP_snp_Texture2D_3_NormalMap_0", @"N:\x\wolf_hair_n.tif"));
        fur.GXLists[0].Clear();
        fur.GXLists[0].Add(new FLVER2.GXItem("GXMD", 1, MapUnlitLight.WriteGxmd([new(362, 11, [0.5f, 1, 1, 1, 1])])));
        made = ConvertOne(port, hostBnd, FLVER2.Read(fur.Write()));
        var strands = port.Materials.Single();
        Expect(strands is { Template.Kind: "edge", Albedo: "wolf_hair_a", Normal: "wolf_hair_n", Tint: { } coat } && MathF.Abs(coat.Y - 0.25f) < 1e-5f && MathF.Abs(coat.Z - 0.1f) < 1e-5f && coat.X is > 0.05f and < 0.5f, $"fur in strands ({strands.Template.Kind} {strands.Tint})");

        // A lamp straight above and one at 60 degrees, at the softness the port's lamps have in Elden Ring.
        foreach (float t in MapTranslucency.Steps)
            foreach (float facing in new[] { 1f, 0.5f })
            {
                const float Soft = 0.8f;
                float er = MapTranslucency.PerDs3 * t * Soft * Soft;
                float have = (Soft * facing + 1 - Soft + er) / (1 + 2 * er), want = (facing + t) / (1 + 2 * t), dense = Soft * facing + 1 - Soft;
                Expect(MathF.Abs(have / want - 1) < (facing == 1 ? 0.05f : 0.21f) && MathF.Abs(have - want) <= MathF.Abs(dense - want) + 1e-6f, $"DS3's light at {t} and {facing}: {have} for {want}");
            }
    }

    /// <summary>
    /// DS3's lava (m38_00 001580) on M[AMSN][magma]: its glow map as a mask that drifts at DS3's speed, the hue and strength in
    /// the numbers, the shore in the vertices. Without Elden Ring's material it is a plain surface, as before.
    /// </summary>
    private static void Lava()
    {
        var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\Special\M[FlowVertexOffset]_em.mtd",
            ("FlowmapVertexOffset_em_snp_Texture2D_6_AlbedoMap_0", @"N:\x\m38_00_magma_01_a.tif"), ("FlowmapVertexOffset_em_snp_Texture2D_2_EmissiveMap_0", @"N:\x\m38_00_magma_01_e.tif"),
            ("FlowmapVertexOffset_em_snp_Texture2D_4_FlowMap_0", @"N:\x\m38_00_magma_01_v.tif"), ("FlowmapVertexOffset_em_snp_Texture2D_3_NormalMap_0", @"N:\x\m38_00_magma_01_n.tif"),
            ("FlowmapVertexOffset_em_snp_Texture2D_1_ReflectanceMap_0", @"N:\x\m38_00_Base_60_r.tif"));
        ds3.Materials[0].Textures[1].TilingScale = new Vector2(2);
        ds3.GXLists[0].Clear();
        ds3.GXLists[0].Add(new FLVER2.GXItem("GXMD", 192, MapUnlitLight.WriteGxmd([new(45, 1, [-0.1f]), new(38, 1, [0.75f]), new(125, 1, [0.95f]), new(204, 2, [0.04f, 0.03f]), new(136, 3, [0.4f, 0.1f, 0.5f])])));
        // DS3's layout: the waves in the second UV set, the glow's share in the third.
        ds3.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1));
        ds3.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 2));
        float[] shares = [0, 0.4f, 0.8f];
        for (int i = 0; i < 3; i++)
            ds3.Meshes[0].Vertices[i].UVs = [ds3.Meshes[0].Vertices[i].UVs[0], new Vector3(0.6f, 0.6f, 0), new Vector3(0.6f, 0, 0), new Vector3(shares[i], shares[i], 0), new Vector3(shares[i], 0, 0)];
        var file = ds3.Write();

        var (port, hostBnd) = VisualPort(layered: true);
        port.UnlitScale = 0.5f;
        port.TextureLook = path => path.Contains("magma_01_e", StringComparison.Ordinal) ? new MapWaters.Texel(new Vector3(0.2f, 0.05f, 0), 1, 0) : null;
        var made = ConvertOne(port, hostBnd, FLVER2.Read(file));
        var used = port.Materials.Single(x => x.Name == made.Materials[made.Meshes.Single().MaterialIndex].Name);
        Expect(used.Template.Kind == MapLava.Kind && MapValidate.CheckFlverDraw(made, port.TemplateLayouts()).ToList() is { Count: 0 }, $"on the lava shader, and the validator accepts it ({used.Template.Kind})");
        Expect(made.Meshes[0].Vertices.Select((v, i) => MathF.Abs(v.UVs[2].X - shares[i]) + MathF.Abs(v.UVs[1].X)).Max() < 0.01f, $"DS3's share of the glow at each vertex ({string.Join(" ", made.Meshes[0].Vertices.Select(v => v.UVs[2]))})");
        var bin = port.MatbinFiles(1).Where(f => f.Name.Contains(used.Name + ".", StringComparison.Ordinal)).Select(f => MATBIN.Read(f.Bytes)).Single();
        MATBIN.Sampler Sampler(int number) => bin.Samplers.Single(x => x.Type.Contains($"_Texture2D_{number}_", StringComparison.Ordinal));
        object Param(string name) => bin.Params.Single(p => p.Name.EndsWith("_snp_0_" + name, StringComparison.Ordinal)).Value;
        string mask = Sampler(0).Path;
        Expect(MapLava.Recipes[mask] == "m38_00_magma_01_e" && Sampler(0).Unk14 == new Vector2(2) && Sampler(8).Path == "m38_00_magma_01_a" && Sampler(7).Path == "m38_00_magma_01_n" && Sampler(1).Path == MapModelPort.BlackMetallic, "DS3's picture and normal map, and its glow map as the mask");
        Expect(Param("color_0") is float[] { Length: 5 } c && c[0] > 0.9999f && MathF.Abs(c[1] - 0.5325f) < 0.002f && c[2] == 0 && c[4] == 1 && MathF.Abs((float)Param("float_1") - 0.475f) < 1e-5f, $"the glow's own hue, DS3's strength at the port's exposure ({string.Join(" ", (float[])Param("color_0"))}, {Param("float_1")})");
        Expect(Param("float2_1") is float[] and [0.04f, 0.03f] && Param("float2_3") is float[] and [0f, 0f] && Param("float2_0") is float[] and [0f, 0f] && MathF.Abs(1.5f * (float)Param("float_2") - 1) < 1e-6f, "it drifts as DS3's, and nothing else of the shader's shows");
        Expect(port.Textures.IsSupersetOf(["m38_00_magma_01_a", "m38_00_magma_01_n", mask]) && !port.Textures.Contains("m38_00_magma_01_v") && port.Normals.ContainsKey("m38_00_magma_01_n") && port.Lavas.Glowing == 1, $"written and counted ({port.Lavas.Summary})");

        // The mask: the light of the strongest channel as a plain number, full in the other two.
        var glow = WeaponTextures.Encode(Enumerable.Range(0, 64).SelectMany(_ => new byte[] { 188, 60, 0, 255 }).ToArray(), 8, 8, BCnEncoder.Shared.CompressionFormat.Bc7, 98);
        var texel = MapSkyFades.Decode(MapLava.Build(mask, new TPF.Texture("g", 106, 0, glow, TPF.TPFPlatform.PC))!.Bytes).Pixels![9];
        Expect(Math.Abs(texel.r - 128) <= 3 && texel.g >= 253 && texel.b >= 253 && MapLava.Build(mask, null) is null, $"the mask ({texel.r}, {texel.g}, {texel.b})");

        var (bare, bareBnd) = VisualPort();
        made = ConvertOne(bare, bareBnd, FLVER2.Read(file));
        Expect(bare.Materials.Single().Template.Kind is "opaque" or "plain" && bare.Lavas.Glowing == 0, "without the shader, a plain surface as before");
    }

    /// <summary>
    /// The Demon Ruins' floor and roots (m38_00 004006) on M[AMSN_V][Mb2][Ov_N][magma]: what Elden Ring's shader makes of the
    /// port's numbers and texture is held to DS3's own formula, over the picture and over time.
    /// </summary>
    private static void Embers()
    {
        // Two layers, only one of which glows, under one mask (that drifts) or two (that take turns).
        static FLVER2 Floor(int glowing, params string[] masks)
        {
            var f = BlendFlver();
            f.Meshes.RemoveAll(m => m.MaterialIndex != 2);
            var m = f.Materials[2];
            string type = masks.Length == 2 ? "MultiBlend2_et1_em_Mask2" : "MultiBlend2_et1_em_Mask";
            m.MTD = $@"N:\FDP\data\Material\mtd\map\MultiBlend\M[ARSN]_m_em_Mask{(masks.Length == 2 ? "2" : "")}.mtd";
            foreach (var t in m.Textures)
                t.ParamName = t.ParamName.Replace("MultiBlend2_et1", type);
            for (int k = 0; k < 2; k++)
                m.Textures.Add(new FLVER2.Texture($"{type}_snp_Texture2D_{k + 3}_GSBlendMap_EmissiveMap_{k}", $@"N:\x\m38_00_{(k == glowing ? "fire" : "black")}_em.tif", Vector2.One, 0, 0, 0, 0, 0));
            // The material lists the second mask first, as DS3's does.
            for (int k = masks.Length - 1; k >= 0; k--)
                m.Textures.Add(new FLVER2.Texture(masks.Length == 2 ? $"{type}_snp_Texture2D_{(k == 0 ? 11 : 8)}_GSBlendMap_EmissiveMask_{k}" : $"{type}_snp_Texture2D_7_GSBlendMap_EmissiveMask", $@"N:\x\{masks[k]}.tif", Vector2.One, 0, 0, 0, 0, 0));
            f.GXLists.Clear();
            f.GXLists.Add([new FLVER2.GXItem("GXMD", masks.Length == 2 ? 197 : 188, MapUnlitLight.WriteGxmd([new(27, 1, [1]), new(28, 1, [3.15f]), new(53, 1, [1]), new(91, 1, [masks.Length == 2 ? 9 : 5.75f]),
                .. masks.Length == 2 ? new MapUnlitLight.Param[] { new(153, 1, [0.2f]), new(161, 2, [0.001f, 0.001f]), new(166, 2, [-0.001f, -0.001f]) } : [new(95, 2, [0.01f, 0.02f])]]))]);
            m.GXIndex = 0;
            return FLVER2.Read(f.Write());
        }
        // Small DS3 textures: a fire of one hue, a black one, and two masks of different brightness.
        const int Size = 64;
        static TPF.Texture Texture(Func<int, int, (int R, int G, int B)> at)
        {
            var rgba = new byte[Size * Size * 4];
            for (int i = 0; i < Size * Size; i++)
            {
                var (r, g, b) = at(i % Size, i / Size);
                (rgba[i * 4], rgba[i * 4 + 1], rgba[i * 4 + 2], rgba[i * 4 + 3]) = ((byte)r, (byte)g, (byte)b, 255);
            }
            return new TPF.Texture("t", 102, 0, WeaponTextures.Encode(rgba, Size, Size, BCnEncoder.Shared.CompressionFormat.Bc7, 98), TPF.TPFPlatform.PC);
        }
        static int Wave(double v, int from, int to) => (int)Math.Round(from + (to - from) * (0.5 + 0.5 * Math.Sin(v * 2 * Math.PI / Size)));
        var files = new Dictionary<string, TPF.Texture>
        {
            ["m38_00_fire_em"] = Texture((x, y) => (Wave(x + 2 * y, 40, 188), Wave(x + 2 * y, 40, 188) * 2 / 5, 0)),
            ["m38_00_black_em"] = Texture((_, _) => (0, 0, 0)),
            ["m38_00_Base_m"] = Texture((x, y) => (Wave(2 * x - y, 60, 200), 0, 0)),
            ["m38_00_Base_02_m"] = Texture((x, y) => (Wave(x + y, 10, 80), 0, 0)),
        };
        var pixels = files.ToDictionary(f => f.Key, f => MapSkyFades.Decode(f.Value.Bytes).Pixels!);
        double Mask(string name, double u, double v)
        {
            static int I(double c) => ((int)Math.Floor(c * Size) % Size + Size) % Size;
            return pixels[name][I(v) * Size + I(u)].r / 255.0;
        }
        var (port, hostBnd) = VisualPort(layered: true);
        Expect(port.TemplateSummary.Contains("blend2-embers=m11_00_346"), $"the template is found ({port.TemplateSummary})");
        port.UnlitScale = 0.5f;
        port.TextureLook = path => files.TryGetValue(Path.GetFileNameWithoutExtension(ItemText.Leaf(path)), out var t) ? MapWaters.LookOf(t.Bytes) : null;

        foreach (var (glowing, masks) in new (int, string[])[] { (1, ["m38_00_Base_m"]), (0, ["m38_00_Base_m", "m38_00_Base_02_m"]) })
        {
            var made = ConvertOne(port, hostBnd, Floor(glowing, masks));
            var mesh = made.Meshes.Single();
            var used = port.Materials.Single(x => x.Name == made.Materials[mesh.MaterialIndex].Name);
            Expect(used.Template.Kind == MapEmbers.Kind && MapValidate.CheckFlverDraw(made, port.TemplateLayouts()).ToList() is { Count: 0 }, $"on the two-layer lava, and the validator accepts it ({used.Template.Kind})");
            // The glow follows its own layer: BlendFlver's second layer weighs 0.9, 0.6, 0.3 and 0.
            var shares = mesh.Vertices.Select(v => v.UVs[2].X * v.UVs[2].X).ToArray();
            Expect(glowing == 1 ? shares[0] > 0.95f && shares[3] == 0 && shares[1] > shares[2] : shares[0] < 0.05f && shares[3] == 1 && shares[1] < shares[2], $"each vertex lets its layer's share through ({string.Join(" ", shares)})");
            var bin = MATBIN.Read(port.MatbinFiles(1).Single(f => f.Name.Contains(used.Name + ".", StringComparison.Ordinal)).Bytes);
            MATBIN.Sampler Sampler(int number) => bin.Samplers.Single(x => x.Type.Contains($"_Texture2D_{number}_", StringComparison.Ordinal));
            float[] Pair(string name) => (float[])bin.Params.Single(p => p.Name.EndsWith("_snp_0_" + name, StringComparison.Ordinal)).Value;
            float One(string name) => (float)bin.Params.Single(p => p.Name.EndsWith("_snp_0_" + name, StringComparison.Ordinal)).Value;
            Expect(Sampler(2).Path == "m40_00_wall_011_a" && Sampler(3).Path == "m40_00_wall_013_a" && Sampler(0).Path == "m40_00_wall_011_n" && Sampler(1).Path == "m40_00_wall_013_n" && Sampler(5).Path == MapModelPort.FlatNormal
                   && One("float_4") == 0 && One("float_1") == MapBlendEdges.TerrainFit(1, 3.25f).Slope && MapBlendEdges.Recipes.ContainsKey(Sampler(4).Path), "each layer's textures where the shader reads them, and nothing over them");
            string name = Sampler(7).Path;
            Expect(port.Textures.Contains(name) && port.Embers.Looks.ContainsKey("m38_00_fire_em"), $"written and counted ({port.Embers.Summary})");
            var texture = MapEmbers.Build(name, MapEmbers.Recipes[name], n => files.GetValueOrDefault(n))!;
            var (made3, w, h) = MapSkyFades.Decode(texture.Bytes);
            // Elden Ring's shader, with red filtered as the game does.
            (double R, double G, double B) Read(double u, double v)
            {
                double x = u * w - 0.5, y = v * h - 0.5;
                (double R, double G, double B) P(double px, double py) => made3![((int)py % h + h) % h * w + ((int)px % w + w) % w] is var p ? (p.r / 255.0, p.g / 255.0, p.b / 255.0) : default;
                double fx = x - Math.Floor(x), fy = y - Math.Floor(y);
                var (a, b, c, d) = (P(Math.Floor(x), Math.Floor(y)), P(Math.Floor(x) + 1, Math.Floor(y)), P(Math.Floor(x), Math.Floor(y) + 1), P(Math.Floor(x) + 1, Math.Floor(y) + 1));
                double L(double p, double q, double r, double s) => (p * (1 - fx) + q * fx) * (1 - fy) + (r * (1 - fx) + s * fx) * fy;
                return (L(a.R, b.R, c.R, d.R), L(a.G, b.G, c.G, d.G), L(a.B, b.B, c.B, d.B));
            }
            double Er(double u, double v, double t)
            {
                double red = Read((u + t * Pair("float2_1")[0]) * Pair("float2_2")[0], (v + t * Pair("float2_1")[1]) * Pair("float2_2")[1]).R;
                var still = Read(u, v);
                return red * still.G * Math.Pow(Math.Max(One("float_3") * still.B, 0.001), (still.G + 0.5) * One("float_8")) * Math.Pow(Pair("color_0")[0], 2.2);
            }
            // DS3's, at the port's exposure.
            double Ds3(double u, double v, double t)
            {
                double light = MapWaters.Linear(pixels["m38_00_fire_em"][(int)(v * Size) * Size + (int)(u * Size)].r) * 0.5;
                if (masks.Length == 1)
                    return light * 5.75 * Mask(masks[0], u + t * 0.01, v + t * 0.02);
                double s = Math.Abs(2 * (t * 0.2 - Math.Floor(t * 0.2)) - 1);
                s = s * s * (3 - 2 * s);
                return light * 9 * (Mask(masks[0], u, v) * (1 - s) + Mask(masks[1], u, v) * s);
            }
            double off = 0, all = 0, sumEr = 0, sumDs3 = 0;
            var beats = new List<(double Er, double Ds3)>();
            // Whole texels of drift, so that both read the middle of one.
            foreach (double t in masks.Length == 1 ? new[] { 0, 100.0 / 64, 700.0 / 64, 5000.0 / 64 } : [0, 0.7, 1.3, 2.5, 3.6, 5, 6.3])
            {
                double e = 0, d = 0;
                for (int i = 0; i < Size * Size; i += 7)
                {
                    double u = (i % Size + 0.5) / Size, v = (i / Size + 0.5) / Size;
                    double er = Er(u, v, t), ds3 = Ds3(u, v, t);
                    (off, all, e, d) = (off + (er - ds3) * (er - ds3), all + ds3 * ds3, e + er, d + ds3);
                }
                beats.Add((e, d));
                (sumEr, sumDs3) = (sumEr + e, sumDs3 + d);
            }
            double error = Math.Sqrt(off / all);
            Expect(error < (masks.Length == 1 ? 0.1 : 0.35) && Math.Abs(sumEr / sumDs3 - 1) < 0.05 && beats.All(b => Math.Abs(b.Er / b.Ds3 - 1) < 0.12),
                string.Create(CultureInfo.InvariantCulture, $"DS3's light, everywhere and at every moment (off by {error:0.###} in mean square, in all {sumEr / sumDs3:0.###}, by moments {string.Join(" ", beats.Select(b => (b.Er / b.Ds3).ToString("0.###", CultureInfo.InvariantCulture)))})"));
            Expect(masks.Length == 1 || beats[0].Ds3 / beats[3].Ds3 < 0.5 && beats[0].Er / beats[3].Er < 0.5, "it swells and fades as DS3's");
            // Its smaller copies hold the mean of the light.
            var small = DdsMips.Read(texture.Bytes) is { } levels ? MapSkyFades.Decode(DdsMips.Drop(texture.Bytes, 4, 1)).Pixels! : [];
            double mean = made3!.Average(p => p.b * p.b), meanSmall = small.Average(p => p.b * p.b);
            Expect(small.Length == 16 && Math.Abs(meanSmall / mean - 1) < 0.06, $"the light stays as bright from afar ({small.Length} texels, {meanSmall / mean:0.###})");
            Expect(MathF.Abs(MathF.Pow(Pair("color_0")[1], 2.2f) - 0.15f) < 0.03f && MapEmbers.Build(name, MapEmbers.Recipes[name], n => n.Contains("Base") ? null : files[n]) is null, "the fire's own hue; nothing without its masks");
        }

        // Two fires at once don't fit, and without the shader the glow stays as it was.
        var both = Floor(1, "m38_00_Base_m");
        foreach (var t in both.Materials.SelectMany(m => m.Textures).Where(t => t.Path.Contains("black_em")))
            t.Path = @"N:\x\m38_00_fire_em.tif";
        var plain = ConvertOne(port, hostBnd, both);
        Expect(port.Materials.Single(x => x.Name == plain.Materials[plain.Meshes.Single().MaterialIndex].Name).Template.Kind == MapGlow.LayeredKind, "two glowing layers keep the glowing shader");
    }

    /// <summary>
    /// A DS3 model with terrain blends as m40 has them (m000051, m900285): weights in a third UV member of four
    /// normalized bytes, every layer on UV 1 with its own tiling.
    /// </summary>
    private static FLVER2 BlendFlver()
    {
        var flver = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\MultiBlend\M[ARSN]_4m_l.mtd");
        flver.BufferLayouts[0] =
        [
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Normal),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Tangent),
            new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV),
            new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV, 1),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 2),
        ];
        FLVER2.Material Blend(string mtd, string prefix, params (string Texture, float Scale)[] layers)
        {
            var m = new FLVER2.Material("ground", @"N:\FDP\data\Material\mtd\map\MultiBlend\" + mtd + ".mtd", 0) { GXIndex = 0 };
            m.Textures.Add(new FLVER2.Texture("g_DOLTexture1", @"n:\x\40000000_m000051_gi_0000_00_dol_00.tif", Vector2.One, 0, 0, 0, 0, 0));
            for (int k = 0; k < layers.Length; k++)
            {
                var (tex, scale) = layers[k];
                m.Textures.Add(new FLVER2.Texture($"{prefix}_snp_Texture2D_{k + 1}_GSBlendMap_AlbedoMap_{k}", $@"N:\x\{tex}_a.tif", new Vector2(scale), 0, 0, 0, 0, 0));
                m.Textures.Add(new FLVER2.Texture($"{prefix}_snp_Texture2D_{k + 13}_GSBlendMap_NormalMap_{k}", $@"N:\x\{tex}_n.tif", new Vector2(scale), 0, 0, 0, 0, 0));
            }
            m.Textures.Add(new FLVER2.Texture($"{prefix}_snp_Texture2D_0_GSBlendMap_BlendEdgeTexture", @"N:\x\m40_00_mask_image_000.tif", Vector2.One, 0, 0, 0, 0, 0));
            return m;
        }
        flver.Materials.Clear();
        flver.Materials.Add(Blend("M[ARSN]_4m_l", "MultiBlend4_et1", ("m40_00_ground_001", 3), ("m40_00_ground_002", 1), ("m40_00_ground_003", 0.5f), ("m40_00_ground_004", 1)));
        flver.Materials.Add(Blend("M[ARSN]_3m_l", "MultiBlend3_et1", ("m40_00_wall_01", 1), ("m40_00_wall_02", 1), ("m40_00_wall_03", 1)));
        flver.Materials.Add(Blend("M[ARSN]_2m_et1_l", "MultiBlend2_et1", ("m40_00_wall_011", 1), ("m40_00_wall_013", 1)));

        // Four quads of two triangles: (0,1,2) and (1,3,2); each corner's weights (c0, c1, c2, c3).
        FLVER2.Mesh Quad(int material, float y, params float[][] weights)
        {
            var mesh = new FLVER2.Mesh { MaterialIndex = material, NodeIndex = 0 };
            var corners = new[] { new Vector3(0, y, 0), new Vector3(10, y, 0), new Vector3(0, y, 10), new Vector3(10, y, 10) };
            for (int i = 0; i < 4; i++)
            {
                var v = new FLVER.Vertex();
                v.Positions.Add(corners[i]);
                v.Normals.Add(Vector3.UnitY);
                v.NormalWs.Add(127);
                v.Tangents.Add(new Vector4(1, 0, 0, 1));
                v.Colors.Add(new FLVER.VertexColor(1f, 1f, 1f, 1f));
                v.UVs.Add(new Vector3(corners[i].X * 200, corners[i].Z * 200, 0));   // DS3's raw short units
                v.UVs.Add(new Vector3(corners[i].X * 100, corners[i].Z * 100, 0));   // lightmap
                v.UVs.Add(new Vector3(weights[i][0], weights[i][1], 0));
                v.UVs.Add(new Vector3(weights[i][2], weights[i][3], 0));
                mesh.Vertices.Add(v);
            }
            mesh.VertexBuffers.Add(new FLVER2.VertexBuffer(0));
            mesh.FaceSets.Add(new FLVER2.FaceSet(FLVER2.FaceSet.FSFlags.None, false, true, 0, [0, 1, 2, 1, 3, 2]));
            return mesh;
        }
        float[] W(float c0, float c1, float c2) => [c0, c1, c2, 0];
        flver.Meshes.Clear();
        // 4m ground as m000051 has it: (0,1,2) is layer 4 (c2 over half), (1,3,2) layer 2 (c0 over half, c2 not).
        flver.Meshes.Add(Quad(0, 0, W(0, 0, 0.74f), W(0.2f, 0, 0.51f), W(0.6f, 0, 0.9f), W(0.78f, 0.19f, 0)));
        // 4m ground all on layer 1: weights under half everywhere.
        flver.Meshes.Add(Quad(0, 1, W(0.1f, 0, 0.2f), W(0.3f, 0, 0), W(0, 0.2f, 0.4f), W(0, 0, 0)));
        // 3m wall as m900285: (1,1,0,0) corners show layer 3, (1,0,0,0) layer 2; the third byte is not read.
        flver.Meshes.Add(Quad(1, 2, W(1, 1, 1), W(1, 1, 1), W(1, 0, 1), W(1, 0, 1)));
        // 2m wall as m004001: only c0 counts, though c1 and c2 hold values.
        flver.Meshes.Add(Quad(2, 3, W(0.9f, 0, 0.8f), W(0.6f, 0, 0.1f), W(0.3f, 0.1f, 0.2f), W(0, 0.9f, 0.9f)));
        return FLVER2.Read(flver.Write());
    }

    private static void TerrainBlends()
    {
        var ds3 = BlendFlver();
        Expect(ds3.Meshes[0].Vertices[0].UVs.Count == 4 && MathF.Abs(ds3.Meshes[0].Vertices[0].UVs[3].X - 0.74f) < 0.01f,
            "SoulsFormats reads the four weight bytes as two UV entries (c0, c1 and c2, c3)");
        Expect(MapTerrainBlends.WeightEntry(ds3, ds3.Meshes[0]) == 2, "the weights are UV entry 2");
        foreach (var (mtd, n) in new[] { ("M[ARSN]_4m_l", 4), ("MultiBlend\\M[ARSN]_2m_et1_l", 2), ("M[ARSN]_3m", 3), ("M[ARSN]_l_m", 0), ("M[ARSN]_l", 0), ("M[ARSN]_m", 0),
                                         ("M[ARSN]_2m_pom_l", 2), ("M[A]_2m_NoLight_scroll", 0), ("M[ARSN]_l_m_em", 2), ("M[BloodBlend]", 2), ("M[ARSN]_m_em_Mask2", 2), ("M[ARSN]_l_em", 0), ("M[Rotten]_l", 2) })
            Expect(MapTerrainBlends.LayerCount(mtd) == n, $"{mtd} has {MapTerrainBlends.LayerCount(mtd)} layers, not {n}");

        var (port, hostBnd) = VisualPort();
        var flver = ConvertOne(port, hostBnd, BlendFlver());
        int Triangles(FLVER2.Mesh m) => m.FaceSets.Where(f => f.Flags == FLVER2.FaceSet.FSFlags.None).Sum(f => f.Triangulate(true).Count / 3);
        var shown = flver.Meshes.Select(m => (port.Materials.Single(x => x.Name == flver.Materials[m.MaterialIndex].Name), Triangles(m))).ToList();
        string Text((MapModelPort.NewMaterial M, int T) x) => $"{x.M.Albedo}x{x.T}";
        Expect(shown.Select(x => x.Item1.Albedo).ToHashSet().SetEquals(["m40_00_ground_001_a", "m40_00_ground_002_a", "m40_00_ground_004_a", "m40_00_wall_02_a", "m40_00_wall_03_a", "m40_00_wall_011_a", "m40_00_wall_013_a"]),
            $"each layer DS3 shows is drawn: {string.Join(", ", shown.Select(Text))}");
        var ground2 = shown.First(x => x.Item1.Albedo == "m40_00_ground_002_a").Item1;
        var ground1 = shown.First(x => x.Item1.Albedo == "m40_00_ground_001_a").Item1;
        Expect(ground2.Normal == "m40_00_ground_002_n" && ground2.Scale == Vector2.One && ground1.Scale == new Vector2(3),
            $"a layer brings its own normal map and tiling ({ground2.Normal}, {ground2.Scale}, {ground1.Scale})");
        Expect(flver.Meshes.All(m => m.Vertices.All(v => v.Colors.Single() is { R: 1, G: 0, B: 0, A: 1 })), "every layer is solid");
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");
        var b = port.Blends;
        Expect(b.Meshes == 4 && b.Cut == 5 && b.NoWeights == 0, $"counted: {b.Summary}");

        // A sky dome (m31/m40 m009000: "M[A]_2m_NoLight_scroll") has two cloud layers and blend bytes too, but stays
        // whole on its first layer: split, it drew blue shards across map 3's sky (1.0.366).
        var sky = BlendFlver();
        sky.Materials[2].MTD = @"N:\FDP\data\Material\mtd\map\M[A]_2m_NoLight_scroll.mtd";
        var skyStats = new MapTerrainBlends.Stats();
        MapTerrainBlends.Apply(sky, skyStats);
        Expect(skyStats.Meshes == 3 && sky.Meshes.Count(m => m.MaterialIndex == 2) == 1 && Triangles(sky.Meshes.Single(m => m.MaterialIndex == 2)) == 2,
            $"the sky dome stays one mesh on its first layer ({skyStats.Summary})");
        var firstSky = new MapTerrainBlends.SkyStats();
        MapTerrainBlends.ApplySky(sky, firstSky);
        Expect(firstSky.Meshes == 1 && firstSky.SecondLayer == 0 && sky.Meshes.Count(m => m.MaterialIndex == 2) == 1,
            $"a dome whose second layer covers half of it or less keeps its first, as m31/m40 ({firstSky.Summary})");
        Expect(MapTerrainBlends.IsSkyBlend(@"N:\FDP\data\Material\mtd\map\MultiBlend\M[A]_2m_NoLight_scroll.mtd")
               && !MapTerrainBlends.IsSkyBlend("M[ARSN]_2m_l") && !MapTerrainBlends.IsSkyBlend("M[A]_NoLight"), "only two-layer unlit domes are sky blends");

        // The Painted World's dome (m45 m090000): clouds first (kumo_30), sky second (sky_01), c0 over half on most of it.
        var painted = BlendFlver();
        painted.Materials[2].MTD = @"N:\FDP\data\Material\mtd\map\MultiBlend\M[A]_2m_NoLight_scroll.mtd";
        foreach (var v in painted.Meshes[3].Vertices.Take(3))
            v.UVs[2] = new Vector3(0.64f, 0, 0);
        var secondUv = painted.Meshes[3].Vertices.Select(v => v.UVs[1]).ToList();
        var paintedStats = new MapTerrainBlends.SkyStats();
        MapTerrainBlends.ApplySky(painted, paintedStats);
        var domeMaterial = painted.Materials[painted.Meshes[3].MaterialIndex];
        Expect(paintedStats.SecondLayer == 1 && MapTerrainBlends.LayerOf(domeMaterial) == 1
               && MapModelPort.Ds3Texture(domeMaterial, "albedo")?.Path.Contains("m40_00_wall_013") == true
               && painted.Meshes[3].FaceSets[0].Indices.Count == 6,
            $"a dome mostly covered by its second layer shows that layer, whole ({paintedStats.Summary})");
        // ... on its own texture coordinates (DS3's UV 2: the Painted World's panorama), not the cloud tile's (1.0.52x).
        Expect(paintedStats.OwnUv == 1 && painted.Meshes[3].Vertices.Select(v => v.UVs[0]).SequenceEqual(secondUv),
            $"the second layer is drawn on DS3's UV 2 ({paintedStats.Summary})");

        // Diagnostic --tint-materials: a colour per layer.
        var (tinted, tbnd) = VisualPort();
        tinted.TintMaterials = true;
        var t = ConvertOne(tinted, tbnd, BlendFlver());
        var tints = t.Meshes.Select(m => tinted.Materials.Single(x => x.Name == t.Materials[m.MaterialIndex].Name).Albedo).ToList();
        Expect(tints.ToHashSet().SetEquals(["DKS_tint_orange", "DKS_tint_purple", "DKS_tint_blue", "DKS_tint_white"]),
            $"tints {string.Join(", ", tints)}");
    }

    private static void LayerContours()
    {
        static float Area(FLVER2.Mesh m, IEnumerable<int> tris)
        {
            var t = tris.ToList();
            float area = 0;
            for (int i = 0; i + 2 < t.Count; i += 3)
                area += Vector3.Cross(m.Vertices[t[i + 1]].Position - m.Vertices[t[i]].Position, m.Vertices[t[i + 2]].Position - m.Vertices[t[i]].Position).Length() / 2;
            return area;
        }
        static bool Near(float a, float b) => MathF.Abs(a - b) < 0.01f;

        // A 10 m quad of 2m wall: the second layer at full weight along z = 0, none along z = 10. DS3 changes layer along
        // z = 5; whole triangles (1.0.354 to 1.0.46x) put the edge on the quad's diagonal instead.
        var ds3 = BlendFlver();
        var mesh = ds3.Meshes[3];
        float[] c0 = [1, 1, 0, 0];
        for (int i = 0; i < 4; i++)
            mesh.Vertices[i].UVs[2] = new Vector3(c0[i], 0, 0);
        int entry = MapTerrainBlends.WeightEntry(ds3, mesh);
        var whole = MapLayerContours.Split(mesh, 2, (v, k) => MapTerrainBlends.Weight(v, entry, k - 1), _ => true, 0.5f, false, out int wholeCut);
        Expect(wholeCut == 0 && mesh.Vertices.Count == 4 && whole[1][0].SequenceEqual([0, 1, 2]) && whole[0][0].SequenceEqual([1, 3, 2]),
            "without contours each triangle goes whole to the layer its corners average to");
        var split = MapLayerContours.Split(mesh, 2, (v, k) => MapTerrainBlends.Weight(v, entry, k - 1), _ => true, 0.5f, true, out int cut);
        Expect(cut == 2 && mesh.Vertices.Count == 7, $"both triangles are cut, at three shared points on their edges ({cut} cut, {mesh.Vertices.Count} vertices)");
        Expect(split[1][0].All(i => mesh.Vertices[i].Position.Z <= 5.001f) && split[0][0].All(i => mesh.Vertices[i].Position.Z >= 4.999f),
            "the second layer lies on its side of z = 5, the first on the other");
        Expect(Near(Area(mesh, split[1][0]), 50) && Near(Area(mesh, split[0][0]), 50), $"each layer covers half the quad ({Area(mesh, split[1][0])}, {Area(mesh, split[0][0])})");
        var added = mesh.Vertices.Skip(4).ToList();
        Expect(added.All(v => Near(v.Position.Z, 5) && Near(MapTerrainBlends.Weight(v, entry, 0), 0.5f) && Near(v.Normal.Length(), 1) && Near(v.UVs[0].Y, 1000)),
            "a cut point lies on the boundary and takes every value from between its edge's two ends");

        // No gaps: every edge inside the quad is shared by exactly two triangles, in opposite directions, whatever
        // layers they went to (4m ground, three weights in play).
        var ground = BlendFlver().Meshes[0];
        var parts = MapLayerContours.Split(ground, 4, (v, k) => MapTerrainBlends.Weight(v, entry, k - 1), _ => true, 0.5f, true, out _);
        var all = parts.SelectMany(part => part[0]).ToList();
        Expect(Near(Area(ground, all), 100), $"the layers together cover the quad once ({Area(ground, all)} of 100 m2)");
        Expect(parts.Count(part => part[0].Count > 0) == 3, $"the quad shows three layers ({string.Join(", ", parts.Select(part => part[0].Count / 3))} triangles)");
        var edges = new Dictionary<(int, int), int>();
        for (int i = 0; i + 2 < all.Count; i += 3)
            for (int j = 0; j < 3; j++)
            {
                var e = (all[i + j], all[i + (j + 1) % 3]);
                edges[e] = edges.GetValueOrDefault(e) + 1;
            }
        bool Border((int A, int B) e)
        {
            Vector3 a = ground.Vertices[e.A].Position, b = ground.Vertices[e.B].Position;
            return (a.X == b.X && a.X is 0 or 10) || (a.Z == b.Z && a.Z is 0 or 10);
        }
        Expect(edges.All(e => e.Value == 1 && (Border(e.Key) || edges.ContainsKey((e.Key.Item2, e.Key.Item1)))),
            "every inner edge has a triangle on each side: no gap and no vertex in the middle of a neighbour's side");
        Expect(all.Chunk(3).All(t => Vector3.Cross(ground.Vertices[t[1]].Position - ground.Vertices[t[0]].Position, ground.Vertices[t[2]].Position - ground.Vertices[t[0]].Position).Y
                                     * Vector3.Cross(ground.Vertices[1].Position - ground.Vertices[0].Position, ground.Vertices[2].Position - ground.Vertices[0].Position).Y > 0),
            "every cut triangle faces the way DS3's did");

        // Through the whole conversion: the cut model is one Elden Ring can draw, and each layer has its own material.
        var (port, hostBnd) = VisualPort();
        var flver = ConvertOne(port, hostBnd, BlendFlver());
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the cut model");
        Expect(port.Blends.Cut == 5 && port.Blends.Summary.Contains("5 DS3 triangles cut along a layer's edge"), $"counted: {port.Blends.Summary}");
        Expect(flver.Meshes.All(m => m.Vertices.All(v => v.Colors.Single() is { R: 1, G: 0, B: 0, A: 1 })), "every layer is solid");

        // Two-layer materials are cut the same way, by vertex alpha.
        var (two, twoBnd) = VisualPort();
        ConvertOne(two, twoBnd, OverlayFlver());
        Expect(two.Overlays.TwoLayerTriangles > 2, $"a two-layer triangle between the layers is cut ({two.Overlays.Summary})");

    }

    private static void HelperPieces()
    {
        MSB3 Map()
        {
            var ds3 = SyntheticDs3();
            ds3.Parts.MapPieces[0].MapStudioLayer = 0xFFFFFFFF;
            void Add(string model, Action<MSB3.Part.MapPiece> set)
            {
                ds3.Models.MapPieces.Add(new MSB3.Model.MapPiece { Name = model });
                var piece = new MSB3.Part.MapPiece { Name = model + "_0000", ModelName = model, MapStudioLayer = 0xFFFFFFFF };
                set(piece);
                ds3.Parts.MapPieces.Add(piece);
            }
            // As m40 has them: a reflection proxy of a whole area, plus a shadow card and an off-layer piece.
            Add("m200000", p => { p.DrawOnlyReflectCam = true; p.DrawByReflectCam = true; });
            Add("m000700", p => p.IsShadowOnly = true);
            Add("m004435", p => p.MapStudioLayer = 2);
            Add("m000010", p => p.DrawByReflectCam = true);
            // More scenery, so the off-layer piece is the exception it is in a real map.
            for (int i = 0; i < 6; i++)
                Add($"m00030{i}", _ => { });
            return ds3;
        }

        var result = MsbPort.Convert(Map(), SyntheticHost(), Ds3Id, ErId);
        var names = result.Msb.Parts.MapPieces.Select(p => p.ModelName).ToList();
        Expect(names.Count == 8 && !names.Contains("m200000") && !names.Contains("m000700") && !names.Contains("m004435"),
            $"the reflection proxy, shadow card and off-layer piece are left out ({string.Join(", ", names)})");
        Expect(names.Contains("m000010"), "a piece that reflections draw too (water) stays");
        Expect(result.Msb.Models.MapPieces.All(m => m.Name is not ("m200000" or "m000700" or "m004435")), "no model is converted for a left-out piece");
        Expect(result.Notes.Count(n => n.StartsWith("helper pieces left out: 1 ")) == 3, $"each kind is reported ({string.Join(" | ", result.Notes)})");


        // A map whose pieces are mostly off bit 0 uses layers some other way: none is dropped for its layer.
        var odd = Map();
        foreach (var p in odd.Parts.MapPieces.Take(5))
            p.MapStudioLayer = 2;
        var oddResult = MsbPort.Convert(odd, SyntheticHost(), Ds3Id, ErId);
        Expect(oddResult.Msb.Parts.MapPieces.Count == 9, $"layers are ignored when most pieces are off the base layer ({oddResult.Msb.Parts.MapPieces.Count})");

        // The piece report names every piece, written or not, with its meshes.
        var (port, hostBnd) = VisualPort();
        var flver = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN]_l.mtd", ("g_DiffuseTexture", @"N:\x\m40_00_wall_a.tif"));
        var ds3Bnd = new BND4();
        ds3Bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\x\m40_00_00_00_000100.flver", flver.Write()));
        port.ConvertBinder(ds3Bnd, hostBnd, Ds3Id, ErId, "000100");
        var report = MapPorter.PieceReport(Map(), port, new HashSet<string>()).Split('\n');
        Expect(report.Length >= 12, "one line per piece");
        Expect(report.Any(l => l.StartsWith("m000100_0000\tm000100\twritten\t") && l.Contains("M[ARSN]_l [opaque]") && l.Contains("m40_00_wall_a")), "a written piece lists its meshes");
        Expect(report.Any(l => l.StartsWith("m200000_0000\tm200000\tleft out: " + MsbPort.ReflectionOnly)), "a left-out piece says why");
    }

    private static void ReflectionOnlyHost()
    {
        // The colosseum's only map piece, as read from m45_00_00_00.msb.
        var host = SyntheticHost();
        var proxy = host.Parts.MapPieces[0];
        proxy.DrawOnlyReflectCam = true;
        proxy.IsShadowDest = false;
        proxy.EnableOnAboveShadow = 1;
        proxy.IsCascade3ShadowSrc = 1;
        var result = MsbPort.Convert(SyntheticDs3(), host, Ds3Id, ErId);
        var piece = MSBE.Read(result.Msb.Write()).Parts.MapPieces.Single();
        Expect(!piece.DrawOnlyReflectCam && !piece.DrawByReflectCam && !piece.IsShadowOnly, "drawn by the main camera");
        Expect(piece.IsShadowDest && piece.EnableOnAboveShadow == 0 && piece.IsCascade3ShadowSrc == 0, "ordinary shadow flags");
        Expect(result.Notes.Any(n => n.Contains("reflections")), "the report says the host piece was a reflection proxy");
        Expect(MapValidate.CheckPieceDraw(piece) is null, "the validator accepts it");
        Expect(MapValidate.CheckPieceDraw(proxy) is not null, "the validator rejects a reflection-only piece");

        // An ordinary piece is preferred when the host has one.
        var mixed = SyntheticHost();
        mixed.Parts.MapPieces[0].DrawOnlyReflectCam = true;
        mixed.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = "m001000_0001", ModelName = "m001000", PartsDrawParamID = 77 });
        var second = MsbPort.Convert(SyntheticDs3(), mixed, Ds3Id, ErId);
        Expect(second.Notes.All(n => !n.Contains("reflections")), "ordinary host piece used");
    }

    private static void DrawSettings()
    {
        // A piece copied from the colosseum's proxy names no PartsDrawParam row; every ported piece must.
        var host = SyntheticHost();
        host.Parts.MapPieces[0].isUsePartsDrawParamID = 0;
        var result = MsbPort.Convert(SyntheticDs3(), host, Ds3Id, ErId);
        var msb = MSBE.Read(result.Msb.Write());
        Expect(msb.Parts.MapPieces.All(p => p.isUsePartsDrawParamID == 1 && p.PartsDrawParamID == MapDrawParams.FirstRow), "every piece names the row");
        Expect(msb.Parts.MapPieces.All(p => MapValidate.CheckPieceDraw(p) is null), "the validator accepts them");
        Expect(MapValidate.CheckPieceDraw(host.Parts.MapPieces[0]) is not null, "the validator rejects a piece that names no row");

        // The row: a copy of the template with an unlimited draw distance and no LOD switch.
        var def = new PARAMDEF { ParamType = "PARTS_DRAW_PARAM_ST", DataVersion = 1 };
        foreach (var (type, name) in new[] { (PARAMDEF.DefType.f32, "lv01_BorderDist"), (PARAMDEF.DefType.f32, "drawDist"),
                     (PARAMDEF.DefType.s8, "isShadowOnly"), (PARAMDEF.DefType.s8, "drawOnlyReflectCam"), (PARAMDEF.DefType.u8, "lodType") })
            def.Fields.Add(new PARAMDEF.Field(def, type, name));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        var template = new PARAM.Row(MapDrawParams.TemplateRow, "", def);
        template.Cells.Single(c => c.Def.InternalName == "drawDist").Value = 120f;
        template.Cells.Single(c => c.Def.InternalName == "drawOnlyReflectCam").Value = (sbyte)1;
        param.Rows.Add(template);
        param.Rows.Add(new PARAM.Row(MapDrawParams.FirstRow, "stale", def));
        var id = MapDrawParams.AddRow(param);
        var row = param[id]!;
        Expect(id == MapDrawParams.FirstRow && param.Rows.Count(r => r.ID == id) == 1, "one row, replacing an earlier run's");
        Expect((float)row.Cells.Single(c => c.Def.InternalName == "drawDist").Value > 9000f
               && (float)row.Cells.Single(c => c.Def.InternalName == "lv01_BorderDist").Value > 9000f, "unlimited draw distance, no LOD switch");
        Expect((sbyte)row.Cells.Single(c => c.Def.InternalName == "drawOnlyReflectCam").Value == 0, "never a reflection proxy");
        Expect((float)param[MapDrawParams.TemplateRow]!.Cells.Single(c => c.Def.InternalName == "drawDist").Value == 120f, "the template row is untouched");
        Expect(param[MapDrawParams.LodRow] is not null, "an LOD twin beside it");
    }

    private static void LowerDetail()
    {
        // The LOD row: the first row's settings, switching at vanilla's 30 / 60 m (Stormveil's rows 2006/2304/2404).
        var def = new PARAMDEF { ParamType = "PARTS_DRAW_PARAM_ST", DataVersion = 1 };
        foreach (var name in new[] { "lv01_BorderDist", "lv01_PlayDist", "lv12_BorderDist", "lv12_PlayDist", "lv23_BorderDist", "drawDist" })
            def.Fields.Add(new PARAMDEF.Field(def, PARAMDEF.DefType.f32, name));
        var param = new PARAM { ParamType = def.ParamType, Rows = [] };
        param.ApplyParamdef(def);
        param.Rows.Add(new PARAM.Row(MapDrawParams.TemplateRow, "", def));
        MapDrawParams.AddRow(param);
        float Cell(int id, string name) => (float)param[id]!.Cells.Single(c => c.Def.InternalName == name).Value;
        Expect(Cell(MapDrawParams.FirstRow, "lv01_BorderDist") > 9000f, "the first row still never switches");
        Expect(Cell(MapDrawParams.LodRow, "lv01_BorderDist") == 30f && Cell(MapDrawParams.LodRow, "lv12_BorderDist") == 60f
               && Cell(MapDrawParams.LodRow, "lv01_PlayDist") == 1f && Cell(MapDrawParams.LodRow, "lv12_PlayDist") == 2f
               && Cell(MapDrawParams.LodRow, "lv23_BorderDist") > 9000f, "LOD row switches at 30 and 60 m, never to a third level");
        Expect(Cell(MapDrawParams.LodRow, "drawDist") > 9000f, "LOD row pieces still draw at any distance");
        Expect(MapDrawParams.FirstRow + MapDrawParams.LodOffset >= ObjectPort.FirstDrawRow + ObjectPort.DrawBySize.Length
               && MapDrawParams.FirstRow + MapDrawParams.LodOffset + 9 <= MapDrawParams.LastRow, "LOD twins don't collide with the objects' rows");
        // Every map piece row of ours gets a twin (rows by size, PR #187), replacing an earlier run's.
        param.Rows.Add(new PARAM.Row(MapDrawParams.FirstRow + 3, "by size", def));
        param.Rows.Add(new PARAM.Row(MapDrawParams.FirstRow + MapDrawParams.LodOffset + 9, "stale twin", def));
        MapDrawParams.AddLodTwins(param, MapDrawParams.Lod.Vanilla);
        Expect(Cell(MapDrawParams.FirstRow + 3 + MapDrawParams.LodOffset, "lv01_BorderDist") == 30f && param[MapDrawParams.FirstRow + 9 + MapDrawParams.LodOffset] is null
               && param.Rows.Count(r => r.ID == MapDrawParams.LodRow) == 1, "a twin per piece row, stale twins gone");

        // Completing a model: a mesh that lacks a level gets a copy of its next more detailed list.
        static FLVER2.Mesh Mesh(params (FLVER2.FaceSet.FSFlags Flags, int[] Indices)[] sets)
        {
            var mesh = new FLVER2.Mesh();
            for (int i = 0; i < 6; i++)
                mesh.Vertices.Add(new FLVER.Vertex());
            foreach (var (flags, indices) in sets)
                mesh.FaceSets.Add(new FLVER2.FaceSet(flags, false, true, 0, [.. indices]));
            return mesh;
        }
        const FLVER2.FaceSet.FSFlags None = FLVER2.FaceSet.FSFlags.None, L1 = FLVER2.FaceSet.FSFlags.LodLevel1,
            L2 = FLVER2.FaceSet.FSFlags.LodLevel2, Blur = FLVER2.FaceSet.FSFlags.MotionBlur;
        var flver = new FLVER2();
        flver.Meshes.Add(Mesh((None, [0, 1, 2, 3, 4, 5]), (L1, [0, 1, 2]), (L2, [0, 1, 2]), (Blur, [0, 1, 2, 3, 4, 5]), (Blur | L1, [0, 1, 2]), (Blur | L2, [0, 1, 2])));
        flver.Meshes.Add(Mesh((None, [0, 1, 2, 3, 4, 5]), (L1, [3, 4, 5])));
        flver.Meshes.Add(Mesh((None, [0, 1, 2])));
        var r = MapLod.Complete(flver);
        Expect(r.HasLod && r.Copies == 3, $"three lists copied ({r.Copies})");
        Expect(flver.Meshes[0].FaceSets.Count == 6, "a complete mesh is left as it is");
        Expect(flver.Meshes[1].FaceSets.Single(f => f.Flags == L2).Indices.SequenceEqual([3, 4, 5]), "a missing level 2 copies level 1");
        Expect(flver.Meshes[2].FaceSets.Single(f => f.Flags == L1).Indices.SequenceEqual([0, 1, 2])
               && flver.Meshes[2].FaceSets.Any(f => f.Flags == L2) && !flver.Meshes[2].FaceSets.Any(f => (f.Flags & Blur) != 0),
            "a mesh with only full detail gets both levels, and no motion blur lists it never had");
        Expect(r.FullTriangles == 5 && r.Lod1Triangles == 3 && r.Lod2Triangles == 3, $"triangle counts {r.FullTriangles}/{r.Lod1Triangles}/{r.Lod2Triangles}");
        var plain = new FLVER2();
        plain.Meshes.Add(Mesh((None, [0, 1, 2])));
        Expect(!MapLod.Complete(plain).HasLod && plain.Meshes[0].FaceSets.Count == 1, "a model without lower detail lists is left alone (it never switches)");
    }

    private static void PieceTests()
    {
        // Every slot is the real port unless --piece-test names a test for it.
        var slots = MapSlots.All.Where(s => !s.Probe).ToList();
        var none = new MapPorter.Options();
        Expect(slots.All(s => MapPorter.PieceTestFor(s, none) == MapPorter.PieceTest.None), "every slot is the real port by default");
        var asked = MapPorter.Options.Parse(["--piece-test", $"{slots[0].Er}=vanilla-material"]);
        Expect(MapPorter.PieceTestFor(slots[0], asked) == MapPorter.PieceTest.VanillaMaterial && asked.Only.Count == 0, "--piece-test names a slot's test");

        // vanilla-model: the host's FLVER, byte for byte, under the new model's name and the same file ID.
        var (port, hostBnd) = VisualPort(plain: true);
        var hostFile = hostBnd.Files.Single();
        var shell = BND4.Read(MapModelPort.VanillaBinder(hostBnd, ErId, "000100").Write()).Files.Single();
        Expect(shell.Bytes.AsSpan().SequenceEqual(hostFile.Bytes) && shell.ID == hostFile.ID, "vanilla-model: Elden Ring's own bytes and file ID");
        Expect(shell.Name == @"N:\GR\data\Model\map\m45_00_00_00\m45_00_00_00_000100\sib\m45_00_00_00_000100.flver", $"vanilla-model: named after the new model ({shell.Name})");

        // vanilla-material: DS3's geometry, the template's own material, and nothing for the port to add.
        var vanilla = port.WithVanillaMaterials();
        var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN].mtd");
        var vertices = ds3.Meshes[0].Vertices.Count;
        var result = ConvertOne(vanilla, hostBnd, ds3);
        var hostMaterial = FLVER2.Read(hostFile.Bytes).Materials[0];
        Expect(result.Materials.All(m => m.MTD == hostMaterial.MTD && m.Name == hostMaterial.Name), $"vanilla-material: the host's material ({result.Materials[0].MTD})");
        Expect(result.Meshes.Count == 1 && result.Meshes[0].Vertices.Count == vertices, "vanilla-material: DS3's geometry");
        Expect(!vanilla.Materials.Any() && vanilla.Textures.Count == 0 && !vanilla.MatbinFiles(0).Any(), "vanilla-material: no MATBIN or texture added");
        Expect(vanilla.Fresh().VanillaMaterials, "a fresh port keeps the test mode");

        // ported-material: the port's own MATBIN (renamed copy of the template) with the template's textures.
        Expect(MapPorter.ParsePieceTest("ported-material") == MapPorter.PieceTest.PortedMaterial, "--piece-test ported-material");
        var kept = port.WithTemplateTextures();
        var keptResult = ConvertOne(kept, hostBnd, SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN].mtd"));
        var keptMaterial = kept.Materials.Single();
        var keptMatbin = MATBIN.Read(kept.MatbinFiles(0).Single().Bytes);
        var templateMatbin = MATBIN.Read(keptMaterial.Template.File.Bytes);
        Expect(keptResult.Materials.All(m => m.Name == keptMaterial.Name && m.Name != hostMaterial.Name), "ported-material: the model names the port's own material");
        Expect(keptMatbin.Samplers.Select(s => s.Path).SequenceEqual(templateMatbin.Samplers.Select(s => s.Path)), "ported-material: the MATBIN keeps the template's textures");
        Expect(kept.Textures.Count == 0 && kept.Fresh().TemplateTextures, "ported-material: no texture asked for, and a fresh port keeps the mode");
    }

    private static void WaterSurface()
    {
        var pool = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN]_Water_3normaltet.mtd", ("g_DiffuseTexture", @"N:\x\m40_00_water_a.tif"));
        var wall = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN].mtd", ("g_DiffuseTexture", @"N:\x\m40_00_wall_a.tif"));
        var both = FLVER2.Read(wall.Write());
        both.Materials.Add(pool.Materials[0]);
        var poolMesh = FLVER2.Read(pool.Write()).Meshes[0];
        poolMesh.MaterialIndex = 1;
        both.Meshes.Add(poolMesh);

        var (dry, dryHost) = VisualPort();
        Expect(!dry.HasWater, "no water template among Stormveil-like models");
        var kept = ConvertOne(dry, dryHost, FLVER2.Read(both.Write()));
        Expect(kept.Meshes.Count == 1 && dry.LeftOut.ContainsKey("M[ARSN]_Water_3normaltet"), "without a water template the pool is left out, the wall stays");

        var (port, hostBnd) = VisualPort(water: true);
        Expect(port.HasWater && port.TemplateSummary.Contains("water=m22_00_110"), $"Volcano Manor's pool water is the template ({port.TemplateSummary})");
        var flver = ConvertOne(port, hostBnd, FLVER2.Read(both.Write()));
        Expect(flver.Meshes.Count == 2, $"wall and pool kept ({flver.Meshes.Count} meshes)");
        var water = flver.Materials.Single(m => m.MTD.Contains("m22_00_110"));
        Expect(water.MTD.EndsWith(@"\m22_00_110.matxml", StringComparison.Ordinal) && water.Textures.All(t => t.Path == ""), $"the vanilla material as it is ({water.MTD})");
        var waterMesh = flver.Meshes.Single(m => flver.Materials[m.MaterialIndex] == water);
        var kinds = MapModelPort.Kinds.Where(k => port.TemplateSummary.Contains(k + "=")).ToList();
        // (Identical GX lists are written once, so the GX index read back can be another kind's: the layout tells.)
        Expect(waterMesh.VertexBuffers[0].LayoutIndex == kinds.IndexOf("water"), $"its own vertex layout ({waterMesh.VertexBuffers[0].LayoutIndex}, kinds {string.Join(",", kinds)})");
        Expect(!port.Materials.Any(m => m.Template.Kind == "water"), "no MATBIN of the port's own for water");
        Expect(port.Textures.All(t => !t.Contains("water")), "the DS3 water texture isn't asked for");
    }

    /// <summary>
    /// DS3's water on M[MuddyWater] (<see cref="MapWaters"/>): Elden Ring's formula at the numbers the port writes gives what
    /// DS3's gives at its own, for real surfaces of every kind; and what reaches the MATBIN and the vertices.
    /// </summary>
    private static void Waters()
    {
        // GX07 of real pieces (m33_000070, m33_000012, m38_002001, m40_000010, m45_003021, m51_020000), numbers 0 to 21.
        static byte[] Item(params float[] f) => f.Concat(new float[29 - f.Length]).SelectMany(BitConverter.GetBytes).ToArray();
        var swamp = Item(0.001f, 0, 0.001f, 0, 0.0013f, 0, 0.001f, 0, 0, 0, 0, 0, 0.22f, 0.25f, 0.27f, 0.5f, 15, 1, 0.4f, 0.3f, 0.001f, 0.001f);
        var marsh = Item(0.001f, 0.001f, -0.002f, -0.01f, 0.006f, 0.006f, -0.007f, -0.007f, 0, 1, 0.02f, 0.03f, 0, 0.1f, 0.15f, 0.1f, 0.5f, 0.1f, 0.3f, 2.55f, 0.002f, 0.001f);
        var lake = Item(0.001f, 0.001f, -0.001f, -0.001f, 0.001f, 0.001f, -0.001f, -0.001f, 0.08f, 0.18f, 0.03f, 0.04f, 0.03f, 0.05f, 0.06f, 1, 3.25f, 0.7f, 0.05f, 10, 0.001f, -0.001f);
        var arena = Item(0.001f, 0.001f, -0.001f, 0, 0.0125f, 0.0125f, -0.0125f, -0.0125f, 0.1f, 1, 0.1f, 0.1f, 0, 0.102f, 0.161f, 1, 6, 0.1f, 0.3f, 2.55f, 0.001f, -0.0015f);
        var ice = Item(0, 0, 0, 0, 0, 0, 0, 0, 0.1f, 0.7f, 0.02f, 0.03f, 0.265f, 0.456f, 0.538f, 1, 1, 0, 0.2f, 2.55f);
        var black = Item(0.0002f, 0, 0.006f, 0, 0.0013f, 0, 0, 0, 0, 0.17f, 0.05f, 0.1f, 0, 0, 0, 1, 40, 0, 0.3f, 0.2f, 0.0005f, 0.0005f);
        var picture = new Vector3(0.027f, 0.029f, 0.017f);
        foreach (var (name, item) in new[] { ("swamp", swamp), ("marsh", marsh), ("lake", lake), ("arena", arena), ("ice", ice), ("black", black) })
        {
            var surface = new MapWaters.Surface(MapWaters.Numbers.Read(item)!, picture, 1, 1, 0.95f);
            var fit = MapWaters.Solve(surface);
            Vector3 added = default, wanted = default;
            foreach (float depth in new[] { 0.4f, 1, 3 })
            {
                var (behind, own) = surface.At(depth, 0.35f);
                var er = fit.At(depth, 0.35f, 0.95f);
                // The hold's share of the light is written into the colour: taken out again here.
                (added, wanted) = (added + er.Own * ((1 + fit.Hold) / 2) / 3, wanted + own / 3);
                Expect(MathF.Abs(er.Behind.Y - behind) < 0.12f, $"{name} at {depth} m shows {er.Behind.Y:F2} of what is behind, DS3 {behind:F2}");
            }
            // DS3's murk brightens with the depth, Elden Ring's colour is the same from its edge on: right on the whole.
            Expect((added - wanted).Length() < MathF.Max(0.006f, wanted.Length() * 0.25f), $"{name} adds {added:F3}, DS3 {wanted:F3}");
            float mirrored = new[] { 0.1f, 0.2f, 0.35f, 0.55f }.Average(f => MapWaters.Reflects(fit.Gloss, f)) * fit.Hold, want = new[] { 0.1f, 0.2f, 0.35f, 0.55f }.Average(surface.Numbers.Reflects);
            // Elden Ring's water is a full mirror at best; DS3's in Gundyr's arena is a little more.
            Expect(MathF.Abs(mirrored - want) < 0.03f || (fit is { Gloss: 1, Hold: 1 } && mirrored < want), $"{name} mirrors {mirrored:F3}, DS3 {want:F3}");
        }
        var deep = MapWaters.Numbers.Read(lake)!;
        Expect(deep.Edge(0.05f, 0) == 1 && MathF.Abs(deep.Edge(1, 1) - 0.1f) < 1e-3f, "an edge depth is in metres: opaque from 5 cm along the surface, from 10 m seen from above");
        Expect(MathF.Abs(MapWaters.Numbers.Read(ice)!.Murk.X - 0.265f * 0.265f) < 1e-6f && MapWaters.Numbers.Read(new byte[40]) is null, "the murk's colour is squared; a short item is none");

        FLVER2 Pool(byte[] item, string mtd, params (string Param, string Texture, float Tiling)[] textures)
        {
            var flver = OverlayFlver();
            flver.Meshes.RemoveRange(1, flver.Meshes.Count - 1);
            flver.GXLists.Clear();
            flver.GXLists.Add([new FLVER2.GXItem("GX07", 104, item)]);
            var m = new FLVER2.Material("water", $@"N:\FDP\data\Material\mtd\map\{mtd}.mtd", 0) { GXIndex = 0 };
            foreach (var (param, texture, tiling) in textures)
                m.Textures.Add(new FLVER2.Texture(param, $@"N:\x\{texture}.tif", new Vector2(tiling), 0, 0, 0, 0, 0));
            flver.Materials.Clear();
            flver.Materials.Add(m);
            flver.Meshes[0].MaterialIndex = 0;
            foreach (var v in flver.Meshes[0].Vertices)
            {
                // The second ripples' UV set runs five times as fast, as in Gundyr's arena.
                v.UVs = [v.UVs[0], v.UVs[0] * 5];
                v.Colors = [new FLVER.VertexColor(1f, 1f, 0f, 0f)];
            }
            return FLVER2.Read(flver.Write());
        }
        (string, string, float)[] slots = [("g_DiffuseTexture", "m40_00_water_01_a", 1), ("g_BumpmapTexture", "m40_00_water_01_n", 5), ("g_BumpmapTexture2", "m40_00_water_02_n", 5), ("g_BumpmapTexture3", "SYSTEX_DummyNormal", 1)];
        var (port, hostBnd) = VisualPort(water: true);
        port.TextureLook = path => path.Contains("01_a") ? new MapWaters.Texel(new(0.003f, 0.05f, 0.035f), 1, 0) : new MapWaters.Texel(new(0.2f), 1, path.Contains("01_n") ? 0.2f : 0.1f);
        var flver = ConvertOne(port, hostBnd, Pool(arena, "M[ARSN]_Water_3normaltet", slots));
        var used = port.Materials.Single();
        Expect(used.Template.Kind == MapWaters.Kind && flver.Materials.Single().Name == used.Name && port.Waters is { Surfaces: 1, AsVanilla: 0 }, $"a MATBIN of its own ({port.Waters.Summary})");
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");
        var spec = used.Water!;
        Expect(flver.Meshes.Single().Vertices.All(v => MathF.Abs(v.Colors[^1].R - spec.Fit.Hold) < 0.01f && v.Colors[^1].A > 0.99f), "the hold on reflections is in the vertex red");
        var written = MATBIN.Read(port.MatbinFiles(1).Single().Bytes);
        object? Value(string name) => written.Params.Single(p => p.Name.EndsWith(name, StringComparison.Ordinal)).Value;
        string Ripples(int number) => written.Samplers.Single(x => x.Type.Contains($"_Texture2D_{number}_", StringComparison.Ordinal)).Path;
        Expect(Ripples(2) == "m40_00_water_01_n" && Ripples(0) == "m40_00_water_02_n" && port.Textures.IsSupersetOf(["m40_00_water_01_n", "m40_00_water_02_n"]), "the stronger ripples are the full ones, the others laid over them");
        Expect(Value("group_10_CommonUV-UVParam") is float[] { } g1 && g1.SequenceEqual([5f, 5f]) && Value("group_11_CommonUV-UVParam") is float[] { } g2 && MathF.Abs(g2[0] - 25) < 0.1f, "each at its DS3 size, the second's own UV set counted in");
        Expect(Value("_float_11") is 1f && Value("float2_2") is float[] { } d1 && d1.SequenceEqual([0.001f, 0.001f]) && Value("float2_4") is float[] { } d2 && MathF.Abs(d2[0] + 0.0002f) < 1e-5f, "at DS3's drift in a second");
        Expect(Value("color_0") is float[] { Length: 5 } c && c[2] > c[1] && c[1] > c[0] && c[0] == spec.Fit.Colour.X && c[4] == 1 && Value("float3_2") is float[] { } none && none.All(v => v == 0), "in DS3's colour, the template's own murk gone");
        Expect(port.Textures.All(t => !t.EndsWith("_a", StringComparison.Ordinal)), "its picture is a colour now, not a texture");

        // Irithyll's wet marble: all picture and opaque at any depth is a floor, not water.
        var marble = Item(0, 0, 0, 0, 0, 0, 0, 0, 0, 0.65f, 0.015f, 0, 0, 0, 0.1f, 1, 20, 1, 0, 0, 0, 0);
        var (inside, insideHost) = VisualPort(water: true);
        var floor = ConvertOne(inside, insideHost, Pool(marble, "M[ARSN]_Water_3normaltet", ("g_DiffuseTexture", "m37_00_marble_a", 1), ("g_BumpmapTexture", "m37_00_marble_n", 1)));
        Expect(inside.Materials.Single() is { Template.Kind: "opaque", Albedo: "m37_00_marble_a" } && floor.Meshes.Count == 1 && inside.Waters.Surfaces == 0, $"a mirror floor keeps its picture ({string.Join(", ", inside.Materials.Select(m => m.Template.Kind + " " + m.Albedo))}, {floor.Meshes.Count} meshes)");
        // Sludge that DS3 fades out at its rim: the unseen rim is left out.
        var rim = Pool(swamp, "M[ARSN]_Water_DL", slots);
        int before = rim.Meshes[0].FaceSets[0].Triangulate(true).Count;
        foreach (int i in rim.Meshes[0].FaceSets[0].Triangulate(true).Take(3))
            rim.Meshes[0].Vertices[i].Colors[0] = new FLVER.VertexColor(0f, 1f, 0f, 0f);
        MapWaters.TrimFaded(rim.Meshes[0]);
        Expect(rim.Meshes[0].FaceSets[0].Triangulate(true).Count == before - 3, "a triangle DS3 fades away is left out");
    }

    private static (MapModelPort Port, BND4 HostBnd) VisualPort(bool plain = false, bool water = false, bool legacy = false, bool lightmap = false, bool layered = false, bool dome = false)
    {
        var matbins = new Dictionary<string, BinderFile>();
        var flvers = new List<FLVER2>();
        void Add(string name, string shader, params string[] samplers)
        {
            var matbin = new MATBIN { ShaderPath = $@"N:\GR\data\Material\sat\OutputData\SPX\{shader}.spx", SourcePath = $@"N:\GR\data\Material\mtd\Map_m10_00\matxml\{name}.matxml" };
            foreach (var s in samplers)
                matbin.Samplers.Add(new MATBIN.Sampler { Type = s, Path = @"N:\GR\data\Other\SysTex\SYSTEX_Dummy.tif" });
            // As every vanilla map material has it: off (the material's meshes cast shadows).
            matbin.Params.Add(new MATBIN.Param { Name = MapModelPort.NoShadowParam, Type = MATBIN.ParamType.Bool, Value = false });
            if (shader == "M[A]_NoLight")
                matbin.Params.Add(new MATBIN.Param { Name = "M_A__NoLight_snp_0_color_0", Type = MATBIN.ParamType.Float5, Value = new[] { 1f, 1, 1, 1, 0.3f } });
            matbins[name] = new(Binder.FileFlags.Flag1, matbins.Count, $@"N:\GR\data\INTERROOT_win64\material\matbin\Map_m10_00\matxml\{name}.matbin", MATBIN.Read(matbin.Write()).Write());
            flvers.Add(SyntheticFlver(0x2001A, $@"N:\GR\data\Material\mtd\Map_m10_00\matxml\{name}.matxml"));
        }
        // Real shader and sampler names (allmaterial.matbinbnd): the colosseum's albedo-only one first, as in a build.
        Add("m45_00_001", "M[A]", "M_A__snp_Texture2D_0_AlbedoMap_0");
        Add("m10_00_006", "M[AMSN_V][Ov_N]", "M_AMSN_V_Ov_N__snp_Texture2D_8_AlbedoMap_0", "M_AMSN_V_Ov_N__snp_Texture2D_1_NormalMap_0", "M_AMSN_V_Ov_N__snp_Texture2D_2_NormalMap_0");
        Add("m10_00_004", "M[AMSN_V]", "M_AMSN_V__snp_Texture2D_0_AlbedoMap_0", "M_AMSN_V__snp_Texture2D_1_NormalMap_0");
        Add("m10_00_207", "M[AMSN_V]_Edge", "M_AMSN_V__Edge_snp_Texture2D_0_AlbedoMap_0", "M_AMSN_V__Edge_snp_Texture2D_1_NormalMap_0");
        Add("m10_00_218", "M[AMSN_V]_Alpha", "M_AMSN_V__Alpha_snp_Texture2D_0_AlbedoMap_0", "M_AMSN_V__Alpha_snp_Texture2D_1_NormalMap_0");
        Add("m10_00_003", "M[A]_NoLight", "M_A__NoLight_snp_Texture2D_0_AlbedoMap_0");
        Add("m10_00_185", "M[AMSN_V]_Grass", "M_AMSN_V__Grass_snp_Texture2D_0_AlbedoMap_0", "M_AMSN_V__Grass_snp_Texture2D_1_NormalMap_0");
        if (lightmap)
        {
            // m10_00_201 as allmaterial and m10_00_00_00_000004 have it (reports/grey-tunnels C-er-shaders.md): two layers,
            // a blend edge, and a mesh with two vertex colours and the 8-bit blend UV.
            // The vanilla sampler names (mb2/build.log): the layers are GSBlendMap samplers (1.0.931 missed them as "blend").
            Add("m10_00_201", "M[AMSN_V][Mb2]", "M_AMSN_V_Mb2__snp_Texture2D_1_GSBlendMap_AlbedoMap_0", "M_AMSN_V_Mb2__snp_Texture2D_13_GSBlendMap_NormalMap_0",
                "M_AMSN_V_Mb2__snp_Texture2D_2_GSBlendMap_AlbedoMap_1", "M_AMSN_V_Mb2__snp_Texture2D_14_GSBlendMap_NormalMap_1", "M_AMSN_V_Mb2__snp_Texture2D_0_GSBlendMap__BlendEdge");
            var mb2 = flvers[^1];
            mb2.BufferLayouts[0].Insert(3, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 0));
            mb2.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1));
            foreach (var v in mb2.Meshes[0].Vertices)
            {
                v.Colors.Insert(0, new FLVER.VertexColor(1f, 0.5f, 0.5f, 0.5f));
                v.UVs.Add(Vector3.Zero);
                v.UVs.Add(Vector3.Zero);
            }
            flvers[^1] = FLVER2.Read(mb2.Write());
        }
        if (layered)
        {
            // The vanilla layered materials with their real sampler and parameter names (allmaterial, 2026-12-24); found by
            // name, so no model of theirs is needed.
            void AddLayered(string name, string shader, string prefix, int slopes, params string[] textures)
            {
                var bin = new MATBIN { ShaderPath = $@"N:\GR\data\Material\sat\OutputData\SPX\{shader}.spx", SourcePath = $@"N:\GR\data\Material\mtd\Map_{name[..6]}\matxml\{name}.matxml" };
                foreach (var t in textures)
                    bin.Samplers.Add(new MATBIN.Sampler { Type = $"{prefix}_snp_Texture2D_{t}", Path = @"N:\GR\x.tif", Unk14 = new Vector2(3) });
                bin.Params.Add(new MATBIN.Param { Name = MapModelPort.NoShadowParam, Type = MATBIN.ParamType.Bool, Value = false });
                foreach (int f in new[] { 6, 4, 2 }.Take(slopes))
                    bin.Params.Add(new MATBIN.Param { Name = $"{prefix.Replace("V_Mb", "V__Mb")}_snp_0_float_{f}", Type = MATBIN.ParamType.Float, Value = 2f });
                for (int g = 1; g <= slopes + 1; g++)
                    bin.Params.Add(new MATBIN.Param { Name = $"group_{g}_CommonUV-UVParam", Type = MATBIN.ParamType.Float2, Value = new[] { 2f, 3f } });
                matbins[name] = new(Binder.FileFlags.Flag1, matbins.Count, $@"N:\GR\data\INTERROOT_win64\material\matbin\Map_{name[..6]}\matxml\{name}.matbin", MATBIN.Read(bin.Write()).Write());
            }
            AddLayered("m10_00_046", "M[AMSN_V][Mb2]", "M_AMSN_V_Mb2_", 0, "1_GSBlendMap_AlbedoMap_0", "2_GSBlendMap_AlbedoMap_1", "13_GSBlendMap_NormalMap_0",
                "14_GSBlendMap_NormalMap_1", "0_GSBlendMap__BlendEdge");
            string[] three = ["8_GSBlendMap_AlbedoMap_1", "4_GSBlendMap_AlbedoMap_2", "0_GSBlendMap_AlbedoMap_3", "2_GSBlendMap_NormalMap_1", "1_GSBlendMap_NormalMap_2",
                "6_GSBlendMap_NormalMap_3", "3_GSBlendMap_Mask1Map_4"];
            AddLayered("m10_00_859", "M[AMSN_V][Mb3]", "M_AMSN_V_Mb3_", 2, three);
            AddLayered("m11_00_395", "M[AMSN_V][Mb4]", "M_AMSN_V_Mb4_", 3, [.. three, "7_GSBlendMap_AlbedoMap_3", "5_GSBlendMap_NormalMap_3"]);
            // The shaders with a metal map (MapSurfaces); both metal maps of the two-layer one are named "_0".
            AddLayered("m12_00_773", "M[AMSN][Mb2]", "M_AMSN_Mb2_", 0, "1_GSBlendMap_AlbedoMap_0", "2_GSBlendMap_AlbedoMap_1", "3_GSBlendMap_MetallicMap_0",
                "4_GSBlendMap_MetallicMap_0", "13_GSBlendMap_NormalMap_0", "14_GSBlendMap_NormalMap_1", "0_GSBlendMap__BlendEdge");
            AddLayered("m14_00_245", "M[AMSN]", "M_AMSN_", 0, "0_AlbedoMap_0", "2_MetallicMap_0", "1_NormalMap_0");
            AddLayered("m11_00_130", "M[AMSN]_Edge", "M_AMSN__Edge", 0, "3_AlbedoMap_0", "2_MetallicMap_0", "1_NormalMap_0");
            // The glowing ones (MapGlow): the two-layer shader's glow maps are named "AlbedoMap", its numbers are in the MATBIN.
            AddLayered("m16_00_267", "M[AMSN]_Emissive", "M_AMSN__Emissive", 0, "3_AlbedoMap_0", "2_MetallicMap_0", "1_NormalMap_0", "4_EmissiveMap_0");
            AddLayered("m10_00_335", "M[AMSN_V]_Emissive_Glow", "M_AMSN_V__Emissive_Glow", 0, "2_AlbedoMap_0", "1_NormalMap_0", "4_EmissiveMap_0");
            AddLayered("m12_06_657", "M[AMSN_V][Mb2]_Emissive", "M_AMSN_V_Mb2__Emissive", 0, "6_GSBlendMap_AlbedoMap", "7_GSBlendMap_AlbedoMap", "8_GSBlendMap_AlbedoMap",
                "2_GSBlendMap_AlbedoMap_1", "3_GSBlendMap_AlbedoMap_2", "0_GSBlendMap_NormalMap_1", "1_GSBlendMap_NormalMap_2", "4_GSBlendMap_Mask1Map_4");
            foreach (var name in new[] { "m16_00_267", "m10_00_335", "m12_06_657" })
            {
                var bin = MATBIN.Read(matbins[name].Bytes);
                bin.Params.Add(new MATBIN.Param { Name = "g_DiffuseMapColor", Type = MATBIN.ParamType.Float3, Value = new[] { 1f, 0.59f, 0.28f } });
                if (name == "m10_00_335")
                    bin.Params.Add(new MATBIN.Param { Name = "g_GlowScale", Type = MATBIN.ParamType.Float4, Value = new[] { 1f, 1f, 1f, 0.7f } });
                if (name == "m12_06_657")
                    foreach (int f in new[] { 1, 3, 5, 6, 7, 8, 10, 11 })
                        bin.Params.Add(new MATBIN.Param { Name = $"M_AMSN_V__Mb2__Emissive_snp_0_float_{f}", Type = MATBIN.ParamType.Float, Value = 4f });
                matbins[name].Bytes = bin.Write();
            }
            // DS3's own (MapDs3Blends): empty materials no vanilla piece uses.
            string[] Own(int layers) => [.. Enumerable.Range(0, layers).SelectMany(k => new[] { $"{1 + k}_GSBlendMap_AlbedoMap_{k}", $"{13 + k}_GSBlendMap_NormalMap_{k}",
                $"{5 + k}_GSBlendMap_ReflectanceMap_{k}", $"{9 + k}_GSBlendMap_ShininessMap_{k}" }), "0_GSBlendMap_BlendEdgeTexture"];
            foreach (var (name, shader, count, cut) in new[] { ("M[ARSN]_2m_pom", "MultiBlend2_et1_p", 2, 0), ("M[ARSN]_2m_edg", "MultiBlend2_et1_e", 2, 10), ("M[ARSN]_3m_edg", "MultiBlend3_et1_e", 3, 10) })
            {
                AddLayered(name, shader, shader, 0, Own(count));
                var bin = MATBIN.Read(matbins[name].Bytes);
                bin.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { cut, 0 } });
                matbins[name].Bytes = bin.Write();
            }
            // The stone with other tops (MapSlopeBlends): every sampler named "_0", its step in the MATBIN.
            AddLayered("m12_00_402", "M[Rock][m12]", "M_Rock_m12_", 2, "0_AlbedoMap_0", "2_AlbedoMap_0", "1_NormalMap_0", "4_NormalMap_0");
            var rock = MATBIN.Read(matbins["m12_00_402"].Bytes);
            rock.Params.RemoveAll(p => p.Name.Contains("_float_", StringComparison.Ordinal));
            rock.Params.Add(new MATBIN.Param { Name = "M_Rock__m12__snp_0_float_0", Type = MATBIN.ParamType.Float, Value = -3.3f });
            rock.Params.Add(new MATBIN.Param { Name = "M_Rock__m12__snp_0_float3_0", Type = MATBIN.ParamType.Float3, Value = new[] { 0f, 5.5f, 0f } });
            rock.Params.Add(new MATBIN.Param { Name = "M_Rock__m12__snp_0_float_1", Type = MATBIN.ParamType.Float, Value = 0.4f });
            matbins["m12_00_402"].Bytes = rock.Write();
            // The lit window (MapWindows): room and glass are both named "AlbedoMap".
            AddLayered("m10_00_855", "M[Interior]", "M_Interior_", 0, "0_NormalMap", "1_AlbedoMap", "2_AlbedoMap");
            var window = MATBIN.Read(matbins["m10_00_855"].Bytes);
            window.Params.Add(new MATBIN.Param { Name = "M_Interior__snp_0_color_0", Type = MATBIN.ParamType.Float5, Value = new[] { 0.995164f, 0.995164f, 0.995164f, 0.5f, 1f } });
            window.Params.Add(new MATBIN.Param { Name = "M_Interior__snp_0_float_0", Type = MATBIN.ParamType.Float, Value = 0.5f });
            window.Params.Add(new MATBIN.Param { Name = "M_Interior__snp_0_float2_0", Type = MATBIN.ParamType.Float2, Value = new[] { 0.1f, 0.1f } });
            matbins["m10_00_855"].Bytes = window.Write();
            // The lava (MapLava), its numbers in the MATBIN.
            AddLayered("m11_00_563", "M[AMSN][magma]", "M_AMSN_magma_", 0, "0_Mask3Map_4", "1_MetallicMap", "7_NormalMap_0", "8_AlbedoMap_0");
            var magma = MATBIN.Read(matbins["m11_00_563"].Bytes);
            magma.Params.Add(new MATBIN.Param { Name = "M_AMSN__magma__snp_0_color_0", Type = MATBIN.ParamType.Float5, Value = new[] { 1f, 0.251008f, 0.094128f, 1f, 2f } });
            foreach (var (name, value) in new[] { ("float_1", 2f), ("float_2", 4f) })
                magma.Params.Add(new MATBIN.Param { Name = "M_AMSN__magma__snp_0_" + name, Type = MATBIN.ParamType.Float, Value = value });
            foreach (var (name, u, v) in new[] { ("float2_0", 0.045f, 0.045f), ("float2_1", 0.02f, 0.012f), ("float2_2", 0.5f, 0.5f), ("float2_3", 0.01f, 0.012f), ("float2_4", 0.2f, 0.2f) })
                magma.Params.Add(new MATBIN.Param { Name = "M_AMSN__magma__snp_0_" + name, Type = MATBIN.ParamType.Float2, Value = new[] { u, v } });
            matbins["m11_00_563"].Bytes = magma.Write();
            // What lets light through (MapTranslucency), its numbers in the MATBIN.
            foreach (var (name, shader, cut) in new[] { ("AEG813_010", "M[AMSN_V][Ov_N][Translucency]", 0), ("m10_00_655", "M[AMSN_V][Ov_N][Translucency]_Edge", 20) })
            {
                AddLayered(name, shader, "M_AMSN_V_Ov_N_Translucency_" + (cut > 0 ? "_Edge" : ""), 0, "0_NormalMap", "2_AlbedoMap_0", "1_NormalMap_0");
                var wax = MATBIN.Read(matbins[name].Bytes);
                wax.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { cut, 0 } });
                foreach (var (number, value) in new[] { ("float_1", 1.7f), ("float_3", 1f) })
                    wax.Params.Add(new MATBIN.Param { Name = "M_AMSN_V__Ov_N__Translucency__snp_0_" + number, Type = MATBIN.ParamType.Float, Value = value });
                matbins[name].Bytes = wax.Write();
            }
            // The embers (MapEmbers): the two-layer lava.
            AddLayered("m11_00_346", "M[AMSN_V][Mb2][Ov_N][magma]", "M_AMSN_V_Mb2_Ov_N_magma_", 0, "2_GSBlendMap_AlbedoMap_1", "3_GSBlendMap_AlbedoMap_2", "0_GSBlendMap_NormalMap_1", "1_GSBlendMap_NormalMap_2",
                "5_GSBlendMap_NormalMap_0", "4_GSBlendMap_Mask1Map_4", "7_GSBlendMap_Mask3Map_4");
            var embers = MATBIN.Read(matbins["m11_00_346"].Bytes);
            embers.Params.Add(new MATBIN.Param { Name = "M_AMSN_V__Mb2__Ov_N__magma__snp_0_color_0", Type = MATBIN.ParamType.Float5, Value = new[] { 0.999416f, 0.320526f, 0f, 1f, 1f } });
            foreach (var (name, value) in new[] { ("float_1", 1f), ("float_3", 2f), ("float_4", 0.6f), ("float_8", 6f) })
                embers.Params.Add(new MATBIN.Param { Name = "M_AMSN_V__Mb2__Ov_N__magma__snp_0_" + name, Type = MATBIN.ParamType.Float, Value = value });
            foreach (int f in Enumerable.Range(0, 5))
                embers.Params.Add(new MATBIN.Param { Name = $"M_AMSN_V__Mb2__Ov_N__magma__snp_0_float2_{f}", Type = MATBIN.ParamType.Float2, Value = new[] { 16f, 0.03f } });
            matbins["m11_00_346"].Bytes = embers.Write();
            // The desert (MapSandBlends): three pictures, five normal maps and two masks, its numbers in the MATBIN.
            AddLayered("m11_00_404", "M[AMSN_V][Mb3][3Mask_T][Ov_N2_T][desert]", "M_AMSN_V_Mb3_3Mask_T_Ov_N2_T_desert_", 0, "1_AlbedoMap_1", "2_AlbedoMap_2", "8_AlbedoMap_3",
                "4_NormalMap_0", "7_NormalMap_0", "5_NormalMap_1", "6_NormalMap_2", "15_NormalMap_3", "0_Mask3Map_2", "3_Mask1Map_4");
            var desert = MATBIN.Read(matbins["m11_00_404"].Bytes);
            foreach (int f in new[] { 0, 1, 3, 4, 5, 7, 9, 10 })
                desert.Params.Add(new MATBIN.Param { Name = $"M_AMSN_V__Mb3__3Mask_T__Ov_N2_T__desert__snp_0_float_{f}", Type = MATBIN.ParamType.Float, Value = 0.65f });
            foreach (int f in new[] { 1, 2, 3 })
                desert.Params.Add(new MATBIN.Param { Name = $"M_AMSN_V__Mb3__3Mask_T__Ov_N2_T__desert__snp_0_float2_{f}", Type = MATBIN.ParamType.Float2, Value = new[] { 0.008f, 0.025f } });
            desert.Params.Add(new MATBIN.Param { Name = "g_DiffuseMapColor", Type = MATBIN.ParamType.Float3, Value = new[] { 1f, 1f, 1f } });
            matbins["m11_00_404"].Bytes = desert.Write();
        }
        if (water)
        {
            Add("m22_00_110", "M[MuddyWater]", "M_MuddyWater__snp_Texture2D_0_NormalMap_0", "M_MuddyWater__snp_Texture2D_2_NormalMap_0");
            // Its parameters as m35_00_400 has them (allmaterial).
            var bin = MATBIN.Read(matbins["m22_00_110"].Bytes);
            void P(string name, MATBIN.ParamType type, object value) => bin.Params.Add(new MATBIN.Param { Name = name.StartsWith("group", StringComparison.Ordinal) ? name : "M_MuddyWater__snp_0_" + name, Type = type, Value = value });
            foreach (var (name, value) in new[] { ("float_0", 1f), ("float_1", 0.2f), ("float_11", 0.1f), ("float_15", 0.5f), ("float_17", 120f), ("float_18", 700f), ("float_3", 4f), ("float_33", 1.1f), ("float_5", 0.7f), ("float_9", 0.6f) })
                P(name, MATBIN.ParamType.Float, value);
            foreach (var name in new[] { "float2_2", "float2_4", "float2_5", "group_10_CommonUV-UVParam", "group_11_CommonUV-UVParam" })
                P(name, MATBIN.ParamType.Float2, new[] { 2f, 2f });
            P("float3_0", MATBIN.ParamType.Float3, new[] { 0.4f, 0.1f, 0.08f });
            P("float3_2", MATBIN.ParamType.Float3, new[] { 0.6f, 0.9f, 0.92f });
            P("color_0", MATBIN.ParamType.Float5, new[] { 0.118865f, 0.085983f, 0.04561f, 1, 0.5f });
            matbins["m22_00_110"].Bytes = bin.Write();
        }
        if (legacy)
        {
            // Elden Ring's map\matxml\M[A]_al_NoLight as allmaterial has it (2026-11-25): GXFlver_Col, blended, one sampler,
            // no shadow switch; no vanilla map piece uses it, so it is a matbin only (no model of its own).
            var bin = new MATBIN { ShaderPath = @"N:\GR\data\Material\spx\GXFlver_Col.spx", SourcePath = @"N:\GR\data\Material\mtd\map\matxml\M[A]_al_NoLight.matxml" };
            bin.Params.Add(new MATBIN.Param { Name = "g_GX_bDisableDepthWrite", Type = MATBIN.ParamType.Bool, Value = true });
            bin.Params.Add(new MATBIN.Param { Name = "g_BlendMode", Type = MATBIN.ParamType.Int, Value = 2 });
            bin.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { 0, 0 } });
            bin.Params.Add(new MATBIN.Param { Name = "g_DiffuseColor", Type = MATBIN.ParamType.Float3, Value = new[] { 1f, 1, 1 } });
            bin.Params.Add(new MATBIN.Param { Name = "g_DiffuseColorPower", Type = MATBIN.ParamType.Float, Value = 1f });
            bin.Params.Add(new MATBIN.Param { Name = "g_DiffuseColor_UseCAParam", Type = MATBIN.ParamType.Bool, Value = true });
            bin.Params.Add(new MATBIN.Param { Name = "g_DiffuseColorPower_UseCAParam", Type = MATBIN.ParamType.Bool, Value = true });
            bin.Samplers.Add(new MATBIN.Sampler { Type = MapModelPort.LegacyAlbedoSampler, Path = "", Unk14 = Vector2.One });
            matbins["M[A]_al_NoLight"] = new(Binder.FileFlags.Flag1, matbins.Count, @"N:\GR\data\INTERROOT_win64\material\matbin\map\matxml\M[A]_al_NoLight.matbin", MATBIN.Read(bin.Write()).Write());
        }
        if (dome)
        {
            // Elden Ring's copy of DS3's two-layer dome material (allmaterial, 2026-12-24); no vanilla map piece uses it.
            var bin = new MATBIN { ShaderPath = $@"N:\GR\data\Material\spx\{MapSkyDomes.Shader}.spx", SourcePath = $@"N:\GR\data\Material\mtd\map\matxml\{MapSkyDomes.Matbin}.matxml" };
            bin.Params.Add(new MATBIN.Param { Name = "g_GX_bOverrideCAParam", Type = MATBIN.ParamType.Bool, Value = true });
            bin.Params.Add(new MATBIN.Param { Name = MapModelPort.NoShadowParam, Type = MATBIN.ParamType.Bool, Value = false });
            bin.Params.Add(new MATBIN.Param { Name = "g_DiffuseMapColor", Type = MATBIN.ParamType.Float3, Value = new[] { 1f, 1, 1 } });
            foreach (var sampler in new[] { "0_GSBlendMap_ShininessMap_0", "1_GSBlendMap_AlbedoMap_0", "2_GSBlendMap_AlbedoMap_1", "3_GSBlendMap_BlendEdgeTexture" })
                bin.Samplers.Add(new MATBIN.Sampler { Type = $"{MapSkyDomes.Shader}_snp_Texture2D_{sampler}", Path = "", Unk14 = Vector2.One });
            matbins[MapSkyDomes.Matbin] = new(Binder.FileFlags.Flag1, matbins.Count, $@"N:\GR\data\INTERROOT_win64\material\matbin\map\matxml\{MapSkyDomes.Matbin}.matbin", MATBIN.Read(bin.Write()).Write());
        }
        var hostBnd = new BND4();
        hostBnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\GR\data\Model\map\m45_00_00_00\m45_00_00_00_001000\sib\m45_00_00_00_001000.flver", flvers[0].Write()));
        return (MapModelPort.Create(flvers, matbins, flvers[0], plain), hostBnd);
    }

    /// <summary>
    /// A DS3 binder with a second FLVER that holds only a shadow caster (Undead Settlement's trees, cages and hanging
    /// corpses): the shadow FLVER is left out, the drawable one is kept. Up to 1.0.383 the whole binder was dropped.
    /// </summary>
    private static void ShadowOnlyFlver()
    {
        var (port, hostBnd) = VisualPort();
        var tree = OverlayFlver();
        var shadow = OverlayFlver();
        shadow.Materials[0].MTD = @"N:\FDP\data\Material\mtd\map\M[Shadow].mtd";
        shadow.Meshes.RemoveRange(1, shadow.Meshes.Count - 1);
        var bnd = new BND4();
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\FDP\data\Model\map\m31_00_00_00\sib\m31_00_00_00_002050.flver", tree.Write()));
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 1, @"N:\FDP\data\Model\map\m31_00_00_00\sib\m31_00_00_00_002050_S.flver", shadow.Write()));
        var written = BND4.Read(port.ConvertBinder(bnd, hostBnd, Ds3Id, ErId, "002050").Write());
        Expect(written.Files.Count == 1 && FLVER2.Read(written.Files[0].Bytes).Meshes.Count > 0 && port.EmptyFlvers == 1,
            $"the tree is kept, its shadow FLVER left out ({written.Files.Count} files, {port.EmptyFlvers} left out)");

        var only = new BND4();
        only.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\FDP\data\Model\map\m31_00_00_00\sib\m31_00_00_00_002051.flver", shadow.Write()));
        bool threw = false;
        try { port.ConvertBinder(only, hostBnd, Ds3Id, ErId, "002051"); }
        catch (InvalidDataException) { threw = true; }
        Expect(threw, "a binder with nothing drawable is still left out");
    }

    /// <summary>
    /// DS3 terrain blends store normals as four half floats (layout type Half4), which SoulsFormats reads as unsigned
    /// shorts: ground facing up came out facing down and drew far too dark (High Wall, 2026-11-19).
    /// </summary>
    private static void HalfFloatNormals()
    {
        // A DS3 file: the layout DS3's MultiBlend meshes use (m40 m000051/m000080), each corner's normal as DS3 stores it.
        FLVER2 Ds3(Vector3 normal)
        {
            var flver = BlendFlver();
            var layout = flver.BufferLayouts[0];
            int at = layout.FindIndex(m => m.Semantic == FLVER.LayoutSemantic.Normal);
            layout[at] = new FLVER.LayoutMember(FLVER.LayoutType.Half4, FLVER.LayoutSemantic.Normal);
            var stored = new Vector3(Ds3HalfNormals.AsUShortNorm(normal.X), Ds3HalfNormals.AsUShortNorm(normal.Y), Ds3HalfNormals.AsUShortNorm(normal.Z));
            foreach (var v in flver.Meshes.SelectMany(m => m.Vertices))
                v.Normals[0] = stored;
            return FLVER2.Read(flver.Write());
        }
        var up = Vector3.Normalize(new Vector3(0.3f, 0.9f, -0.2f));
        var read = Ds3(up);
        var asRead = read.Meshes[0].Vertices[0].Normal;
        Expect(Ds3HalfNormals.HasHalfNormals(read, read.Meshes[0]) && asRead.Y < 0,
            $"SoulsFormats reads a half-float normal facing up as one facing down ({asRead})");
        Expect(MathF.Abs(Ds3HalfNormals.AsHalf(Ds3HalfNormals.AsUShortNorm(0.4375f)) - 0.4375f) < 1e-6f, "a half float survives the trip through SoulsFormats' reading");

        var (port, hostBnd) = VisualPort();
        var flver = ConvertOne(port, hostBnd, Ds3(up));
        var normals = flver.Meshes.SelectMany(m => m.Vertices).Select(v => v.Normal).ToList();
        Expect(normals.Count > 0 && normals.All(n => Vector3.Distance(n, up) < 0.03f), $"every converted normal faces the surface ({normals[0]}, wanted {up})");
        var s = port.HalfNormalStats;
        Expect(s.Meshes == 4 && s.Vertices == 16 && s.Unreadable == 0, $"counted: {s.Summary}");

        // A one-byte normal (every other DS3 map mesh) is left as it was.
        var (plainPort, plainBnd) = VisualPort();
        var plain = ConvertOne(plainPort, plainBnd, BlendFlver());
        Expect(plain.Meshes.SelectMany(m => m.Vertices).All(v => Vector3.Distance(v.Normal, Vector3.UnitY) < 0.03f) && plainPort.HalfNormalStats.Meshes == 0,
            "a one-byte normal is untouched");

    }

    /// <summary>
    /// Firelink's side tunnels drew as flat grey sheets: DS3's wall albedo is flat light grey and DS3 darkens it with a
    /// per-piece lightmap on its second UV set, which the port dropped (Elden Ring has no lightmap shader). A plain lit
    /// material with a per-piece lightmap, on a model placed once, now takes the Mb2 template: its albedo as layer 0,
    /// the near-black texture as layer 1, how lit DS3 baked each vertex in vertex colour 0.
    /// </summary>
    private static void BakedLightmaps()
    {
        FLVER2 Wall()
        {
            var flver = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN]_l.mtd",
                ("g_DiffuseTexture", @"N:\x\m40_00_wall_block_001_a.tif"), ("g_BumpmapTexture", @"N:\x\m40_00_wall_block_001_n.tif"),
                ("g_DOLTexture1", @"N:\x\40000000_m000100_gi_0000_00_dol_00.tif"), ("g_DOLTexture2", @"N:\x\40000000_m000100_gi_0000_00_dol_01.tif"));
            flver.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV, 1));
            int i = 0;
            foreach (var v in flver.Meshes[0].Vertices)
                v.UVs.Add(new Vector3(i++ * 0.5f + 0.25f, 0.5f, 0));   // texel 0, 1, 0 of a 2 x 1 lightmap
            return FLVER2.Read(flver.Write());
        }
        // dol_00: a dark texel (0.1) and a lit one (0.3); dol_01 adds 0.05 everywhere. Mix = (sum) x 2, clamped.
        MapLightmaps.Image? Find(string path) =>
            path.Contains("dol_00") ? new MapLightmaps.Image([0.1f, 0.3f], 2, 1)
            : path.Contains("dol_01") ? new MapLightmaps.Image([0.05f, 0.05f], 2, 1) : null;

        var (port, hostBnd) = VisualPort(lightmap: true);
        Expect(port.TemplateSummary.Contains("lightmap=m10_00_201"), $"the Mb2 template is found ({port.TemplateSummary})");
        port.Lightmaps = Find;
        port.SingleUseModels = new HashSet<string> { "000100" };
        var flver = ConvertOne(port, hostBnd, Wall());
        var mesh = flver.Meshes.Single();
        var mtd = flver.Materials[mesh.MaterialIndex].MTD;
        var layout = flver.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex];
        Expect(layout.Count(m => m.Semantic == FLVER.LayoutSemantic.VertexColor) == 2 && layout.Any(m => m.Type == FLVER.LayoutType.UByte4Norm && m.Semantic == FLVER.LayoutSemantic.UV),
            $"the wall is written in the Mb2 layout ({LayoutText(layout)})");
        var grey = mesh.Vertices.Select(v => v.Colors[0].R).ToList();
        Expect(grey.Count == 3 && MathF.Abs(grey[0] - 0.3f) < 0.01f && MathF.Abs(grey[1] - 0.7f) < 0.01f && MathF.Abs(grey[2] - 0.3f) < 0.01f
               && mesh.Vertices.All(v => v.Colors[0].G == v.Colors[0].R && v.Colors[0].B == v.Colors[0].R && v.Colors[1].R > 0.99f && v.Colors[1].G < 0.01f),
            $"vertex colour 0 grey = how lit DS3 baked each corner (0.3, 0.7, 0.3), colour 1 as vanilla ({string.Join(", ", grey)})");
        var material = port.Materials.Single();
        Expect(material.Template.Kind == "lightmap" && material.Albedo == "m40_00_wall_block_001_a" && material.Albedo2 == MapModelPort.LightmapDark
               && material.Normal2 == "m40_00_wall_block_001_n" && mtd.Contains(material.Name),
            $"layer 0 = the wall, layer 1 = the dark texture, same normal map ({material})");
        var matbin = MATBIN.Read(port.MatbinFiles(0).Single().Bytes);
        Expect(matbin.Samplers.Single(x => x.Type.EndsWith("AlbedoMap_0")).Path == "m40_00_wall_block_001_a"
               && matbin.Samplers.Single(x => x.Type.EndsWith("NormalMap_0")).Path == "m40_00_wall_block_001_n"
               && matbin.Samplers.Single(x => x.Type.EndsWith("NormalMap_1")).Path == "m40_00_wall_block_001_n"
               && matbin.Samplers.Single(x => x.Type.EndsWith("AlbedoMap_1")).Path == MapModelPort.LightmapDark
               && matbin.Samplers.Single(x => x.Type.EndsWith("_BlendEdge")).Path == MapModelPort.LightmapEdge,
            $"the MATBIN points layer 1 at the dark texture and the edge at the flat one ({string.Join(", ", matbin.Samplers.Select(x => x.Path))})");
        Expect(port.LightmapMeshes == 1 && port.LightmapVertices == 3, $"counted ({port.LightmapMeshes} meshes, {port.LightmapVertices} vertices)");

        // A model placed twice shares one FLVER, so its lightmap is no one placement's: plain template, as before.
        var (shared, sharedBnd) = VisualPort(lightmap: true);
        shared.Lightmaps = Find;
        shared.SingleUseModels = new HashSet<string>();
        var plainWall = ConvertOne(shared, sharedBnd, Wall());
        Expect(shared.Materials.Single().Template.Kind == "opaque" && shared.LightmapSkippedShared == 1
               && plainWall.BufferLayouts[plainWall.Meshes[0].VertexBuffers[0].LayoutIndex].Count(m => m.Semantic == FLVER.LayoutSemantic.VertexColor) == 1,
            "a model placed more than once keeps the plain material");

        // Without a lightmap texture (an atlas, or missing): plain.
        var (none, noneBnd) = VisualPort(lightmap: true);
        none.Lightmaps = _ => null;
        none.SingleUseModels = new HashSet<string> { "000100" };
        ConvertOne(none, noneBnd, Wall());
        Expect(none.Materials.Single().Template.Kind == "opaque" && none.LightmapMeshes == 0, "no lightmap found: plain material");
        Expect(!MapLightmaps.IsPieceLightmap("40000000_o401502_gi_0000_00_dol_00_atlas000") && MapLightmaps.IsPieceLightmap("40000000_m004511_gi_0000_00_dol_01"),
            "atlas lightmaps are not read as a piece's own");
    }

    private static FLVER2 ConvertOne(MapModelPort port, BND4 hostBnd, FLVER2 ds3)
    {
        var bnd = new BND4();
        bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\FDP\data\Model\map\m40_00_00_00\sib\m40_00_00_00_000100.flver", ds3.Write()));
        var file = BND4.Read(port.ConvertBinder(bnd, hostBnd, Ds3Id, ErId, "000100").Write()).Files.Single();
        Expect(file.ID == 200, $"the model keeps the template's binder file ID (200), got {file.ID}");
        return FLVER2.Read(file.Bytes);
    }

    private static string LayoutText(IEnumerable<FLVER.LayoutMember> layout) =>
        string.Join(" ", layout.Select(m => $"{m.Semantic}{m.Index}:{m.Type}"));

    private static void MeshLayoutAndBox()
    {
        var (port, hostBnd) = VisualPort();
        Expect(string.Join(", ", port.TemplateSummary.Split(", ").Where(x => !x.StartsWith("plain=") && !x.StartsWith("edge-plain=") && !x.StartsWith("grass"))) == ("opaque=m10_00_004, edge=m10_00_207, alpha=m10_00_218, nolight=m10_00_003, nolight-blend=m10_00_003, nolight-edge=m10_00_207, nolight-add=m10_00_003, nolight-opacity=m10_00_003")
               || MapModelPort.Kinds.All(k => port.TemplateSummary.Contains(k + "=")), $"templates {port.TemplateSummary}");
        Expect(port.TemplateSummary.Contains("opaque=m10_00_004"), $"the normal-mapped shader wins over albedo-only and overlay ones: {port.TemplateSummary}");
        Expect(MapModelPort.SearchedKinds.All(k => port.TemplateSummary.Contains(k + "=")), "every searched kind found (the albedo-only leaf template is looked for further when missing)");

        // A multi-layer DS3 ground: textures under blend names, vertex colour 0, the mesh on a node the file lacks.
        var ds3 = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\MultiBlend\M[ARSN]_4m_l.mtd",
            ("MultiBlend4_et1_snp_Texture2D_1_GSBlendMap_AlbedoMap_0", @"N:\FDP\data\Model\map\m40\tex\m40_00_ground_001_a.tif"),
            ("MultiBlend4_et1_snp_Texture2D_2_GSBlendMap_AlbedoMap_1", @"N:\FDP\data\Model\map\m40\tex\m40_00_ground_002_a.tif"),
            ("MultiBlend4_et1_snp_Texture2D_13_GSBlendMap_NormalMap_0", @"N:\FDP\data\Model\map\m40\tex\m40_00_ground_001_n.tif"));
        ds3.Meshes[0].NodeIndex = 1;
        ds3.Meshes[0].BoundingBox = new FLVER2.Mesh.BoundingBoxes { Min = new Vector3(0, 0, 0), Max = new Vector3(10, 0, 10) };
        var flver = ConvertOne(port, hostBnd, ds3);
        var mesh = flver.Meshes.Single();
        var layout = flver.BufferLayouts[mesh.VertexBuffers.Single().LayoutIndex];
        const string Vanilla = "Position0:Float3 Normal0:UByte4 Tangent0:UByte4 VertexColor1:UByte4Norm UV0:Short2";
        Expect(LayoutText(layout) == Vanilla, $"layout {LayoutText(layout)}");
        Expect(mesh.Vertices.All(v => v.UVs.Count == 1 && v.Tangents.Count == 1 && v.Colors.Count == 1
                                      && v.Colors[0] is { R: 1, G: 0, B: 0, A: 1 }), "one UV, one tangent, vanilla's vertex colour (1, 0, 0, 1)");
        Expect(flver.Nodes.Count == 1 && flver.Nodes[0].Name.StartsWith(ErId.ToString()), $"node named after the Elden Ring model: {flver.Nodes[0].Name}");
        Expect(flver.Materials.Select(m => m.Index).SequenceEqual(Enumerable.Range(0, flver.Materials.Count)), "materials numbered in order");
        Expect(mesh.Vertices.Select(v => v.Position).SequenceEqual([new Vector3(0, 0, 0), new Vector3(10, 0, 0), new Vector3(0, 0, 10)]), "positions kept");
        // Elden Ring's box: half size, rotation, centre.
        var box = mesh.BoundingBox;
        Expect(box.Min == new Vector3(5, 0, 5) && box.Max == Vector3.Zero && box.Unk == new Vector3(5, 0, 5), $"culling box {box.Min} {box.Max} {box.Unk}");
        Expect(port.Textures.SetEquals(["m40_00_ground_001_a", "m40_00_ground_001_n"]), $"first-layer textures {string.Join(",", port.Textures)}");
        Expect(port.Notes.Count == 0, "no 'keeps the template's texture' note for a multi-layer material");
        Expect(MapValidate.CheckFlverDraw(flver, port.TemplateLayouts()).ToList() is { Count: 0 }, "the validator accepts the converted model");

        // What the 1.0.242 build wrote (DS3's layout and box under an Elden Ring material) is rejected.
        var old = SyntheticFlver(0x2001A, @"N:\GR\data\Material\mtd\Map_m45_00\matxml\DKS_40_00_00_00_0BADF00D.matxml");
        old.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV, 1));
        foreach (var v in old.Meshes[0].Vertices)
            v.UVs.Add(Vector3.Zero);
        old.Meshes[0].BoundingBox = new FLVER2.Mesh.BoundingBoxes { Min = new Vector3(0, 0, 0), Max = new Vector3(10, 0, 10) };
        var issues = MapValidate.CheckFlverDraw(FLVER2.Read(old.Write()), port.TemplateLayouts()).ToList();
        Expect(issues.Any(i => i.Contains("layout")) && issues.Any(i => i.Contains("box")), $"old output must fail: {string.Join("; ", issues)}");

        // A sky dome's tiling carries over to the sampler.
        var sky = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_NoLight.mtd");
        sky.Materials[0].Textures.Add(new FLVER2.Texture("g_DiffuseTexture", @"N:\FDP\data\Model\map\m40\tex\m40_00_sky_50_a.tif", new Vector2(3, 1), 0, 0, 0, 0, 0));
        var skyOut = ConvertOne(port, hostBnd, sky);
        var skyMatbin = port.MatbinFiles(0).Select(f => MATBIN.Read(f.Bytes)).Single(m => m.Samplers.Any(s => s.Path == "m40_00_sky_50_a"));
        Expect(skyMatbin.ShaderPath.Contains("NoLight") && skyMatbin.Samplers[0].Unk14 == new Vector2(3, 1), "sky on the unlit shader with DS3's tiling");
        Expect(ModelPort.MatbinName(skyOut.Materials[0].MTD).StartsWith("DKS_") && skyOut.Meshes.Single().Vertices.All(v => v.Tangents.Count == 1),
            "the sky mesh names its new material and gets the tangent DS3's unlit layout lacks");
    }

    private static void MaterialKinds()
    {
        static string Kind(string mtd) => MapModelPort.Ds3Kind(new FLVER2.Material("m", $@"N:\FDP\data\Material\mtd\map\{mtd}.mtd", 0));
        foreach (var (mtd, kind) in new[]
                 {
                     ("M[ARSN]", "opaque"), ("M[ARSN]_l", "opaque"), ("M[ARSN]_4m_et1_l", "opaque"), ("M[ARSN]_e", "edge"), ("M[ARSN]_l_e", "edge"),
                     ("M[ARSN]_e_grass", "edge"), ("M[ARSN]_Alp", "edge"), ("M[A]_NoLight", "nolight"), ("M[A]_2m_NoLight_scroll", "nolight"), ("M[A]_NoLight_e", "nolight-edge"),
                     ("M[A]_al_NoLight", "nolight-blend"), ("M[A]_al_m_NoLight_Opacity", "nolight-opacity"), ("M[A]_add", "nolight-add"), ("M[ARSN]_al", "alpha"), ("M[A]_al_Moon", "nolight-blend"), ("M[A]_al", "alpha"), ("M[A]_Add_NoLight", "nolight-add"),
                     ("M[ARSN]_Decal", "opaque"), ("M[ARSN]_e_Cloth_Decal", "edge"), ("C[ARSN]_e_Decal", "edge"), ("M[ARSN]_al_Decal", "alpha"), ("C[ARSN]_Add_Cloth_Decal", "none"), ("M[Shadow]", "none"), ("M[ARSN]_Water_3normaltet", "water"), ("M[ARSN]_Water_DL", "water"), ("M[A]_Waterfall_add", "none"), ("M[Fog]", "none"),
                     ("M[Interior]", "nolight"),
                     ("M[Veil]_Add_cloth", "alpha"),
                 })
            Expect(Kind(mtd) == kind, $"{mtd} is {Kind(mtd)}, expected {kind}");

        // Irithyll's window views (M[Interior]) show their emissive map: it is their albedo, and they name no normal map.
        var window = new FLVER2.Material("w", @"N:\FDP\data\Material\mtd\map\M[Interior].mtd", 0);
        window.Textures.Add(new FLVER2.Texture("Interior_snp_Texture2D_1_EmissiveMap_0", @"N:\x\M37_00_Outside_CedPlaceHolder_a.tif", Vector2.One, 0, 0, 0, 0, 0));
        window.Textures.Add(new FLVER2.Texture("Interior_snp_Texture2D_0_NormalMap_0", @"N:\x\m37_00_win_08_n.tif", Vector2.One, 0, 0, 0, 0, 0));
        Expect(MapModelPort.Ds3Texture(window, "albedo")?.Path.Contains("CedPlaceHolder_a") == true && MapModelPort.Ds3Texture(window, "normal") is null,
            "a window view's picture is its emissive map, and it has no normal map");

        // A model with a wall and a fog card keeps the wall; one with only the fog card is left out as a whole.
        var (port, hostBnd) = VisualPort();
        var both = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[ARSN].mtd", ("g_DiffuseTexture", @"N:\x\m40_00_wall_a.tif"));
        both.Materials.Add(new FLVER2.Material("fog", @"N:\FDP\data\Material\mtd\map\M[Fog].mtd", 0) { GXIndex = 0 });
        var shaft = FLVER2.Read(both.Write()).Meshes[0];
        shaft.MaterialIndex = 1;
        both.Meshes.Add(shaft);
        var kept = ConvertOne(port, hostBnd, both);
        Expect(kept.Meshes.Count == 1 && kept.Meshes[0].MaterialIndex == 0, "the fog mesh is left out, the wall stays");
        Expect(port.LeftOut.TryGetValue("M[Fog]", out var n) && n == 1, "left-out meshes are counted by DS3 material");

        // DS3's see-through unlit layers (M[A]_al_NoLight: High Wall's sky_02 rings, Firelink's horizon cloud band and
        // far mountain ring) are drawn unlit and blended, with DS3's vertex fade baked into a texture of their own
        // (MapSkyFades). Nothing is cut: a layer DS3 shows at 20% is drawn at 20%, not left out or drawn solid.
        var (cloudPort, cloudBnd) = VisualPort();
        var cloud = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_al_NoLight.mtd", ("g_DiffuseTexture", @"N:\x\m30_00_sky_02_a.tif"));
        cloud.Materials[0].Textures[0].TilingScale = new Vector2(2, 1);
        cloud.BufferLayouts[0].Insert(1, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor));
        float[] fades = [0.8f, 0.3f, 0.3f];
        for (int i = 0; i < 3; i++)
            cloud.Meshes[0].Vertices[i].Colors.Add(new FLVER.VertexColor(fades[i], 1f, 0f, 1f));
        var faint = FLVER2.Read(cloud.Write()).Meshes[0];
        foreach (var v in faint.Vertices)
            v.Colors[0] = new FLVER.VertexColor(0.2f, 1f, 0f, 1f);
        cloud.Meshes.Add(faint);
        var gone = FLVER2.Read(cloud.Write()).Meshes[0];
        foreach (var v in gone.Vertices)
            v.Colors[0] = new FLVER.VertexColor(0f, 1f, 0f, 1f);
        cloud.Meshes.Add(gone);
        var drawn = ConvertOne(cloudPort, cloudBnd, FLVER2.Read(cloud.Write()));
        Expect(drawn.Meshes.Count == 2 && drawn.Meshes.All(m => m.Vertices.Count == 3 && m.Vertices.All(v => v.Colors.Single().A == 1f)),
            $"both visible layers drawn whole, their fade in the texture, not the vertex colour: {string.Join("; ", drawn.Meshes.Select(m => m.Vertices.Count + " " + string.Join(",", m.Vertices.Select(v => v.Colors.FirstOrDefault().A))))}");
        Expect(cloudPort.Materials.All(m => m.Template.Kind == "nolight-blend" && m.Albedo.StartsWith("m30_00_sky_02_a" + MapSkyFades.Suffix) && m.Scale == Vector2.One)
               && cloudPort.Materials.Count() == 2,
            $"drawn on the unlit template, blended, each on its own baked texture at 1 x 1: {string.Join(", ", cloudPort.Materials.Select(m => m.Template.Kind + " " + m.Albedo + " " + m.Scale))}");
        Expect(cloudPort.SkyFades is { Meshes: 3, Baked: 2, Empty: 1, TooWide: 0 } && cloudPort.UnlitBlends.TrianglesCut == 0,
            $"counted: {cloudPort.SkyFades.Summary} / {cloudPort.UnlitBlends.Summary}");
        Expect(cloudPort.LeftOut.Count == 0, $"nothing left out: {string.Join(", ", cloudPort.LeftOut.Keys)}");
        var strong = MapSkyFades.Recipes[cloudPort.Materials.Select(m => m.Albedo).First(a => MapSkyFades.Recipes[a].Fade.Max() > 100)];
        var weak = MapSkyFades.Recipes[cloudPort.Materials.Select(m => m.Albedo).First(a => MapSkyFades.Recipes[a].Fade.Max() < 100)];
        Expect(Math.Abs(strong.Fade.Max() - 204) <= 3 && Math.Abs(weak.Fade.Max() - 51) <= 2 && weak.Fade.Count(f => f == 51) > MapSkyFades.FadeSize * MapSkyFades.FadeSize / 2 && strong.AlbedoScale == new Vector2(2, 1),
            $"the fade rasterised from DS3's vertex alpha (0.8 -> 204; 0.2 -> 51 over the triangle and its edge), DS3's tiling kept for the bake: {strong.Fade.Max()} {weak.Fade.Min()}..{weak.Fade.Max()} {strong.AlbedoScale}");
        // The bake itself: RGB from the albedo at DS3's tiling, alpha = albedo alpha x fade.
        {
            const int sz = 8;
            var px = new byte[sz * sz * 4];
            for (int i = 0; i < sz * sz; i++)
            {
                px[i * 4] = (byte)(i % sz < sz / 2 ? 200 : 40); px[i * 4 + 1] = 120; px[i * 4 + 2] = 60; px[i * 4 + 3] = 255;
            }
            var albedo = new TPF.Texture("m30_00_sky_02_a", 0, 0, WeaponTextures.Encode(px, sz, sz, BCnEncoder.Shared.CompressionFormat.Bc1, 72), TPF.TPFPlatform.PC);
            var bakedTex = MapSkyFades.Build("baked", weak, t => t == "m30_00_sky_02_a" ? albedo : null);
            Expect(bakedTex is not null && MapSkyFades.IsSrgb(bakedTex.Bytes) && BitConverter.ToInt32(bakedTex.Bytes, 128) == 99 && bakedTex.Format == 102,
                $"an sRGB albedo bakes into an sRGB BC7 (DXGI 99) under Elden Ring's alpha format byte 102: {(bakedTex is null ? "none" : $"{BitConverter.ToInt32(bakedTex.Bytes, 128)} / {bakedTex.Format}")}");
            var (bp, bw, bh) = MapSkyFades.Decode(bakedTex!.Bytes);
            Expect(bp is not null && bw == 16 && bh == 8, $"the bake covers the UV range at the albedo's density x tiling (16 x 8), got {bw} x {bh}");
            if (bp is not null)
            {
                Expect(bp.All(c => c.a <= 55) && bp.Count(c => Math.Abs(c.a - 51) <= 4) >= bp.Length / 2, $"alpha = 255 x 0.2 over the triangle, 0 beyond it: {string.Join(",", bp.Select(c => c.a).Distinct().Take(6))}");
                Expect(bp[0].r > 170 && bp[5].r < 70 && bp[8].r > 170 && bp[13].r < 70, $"the albedo repeats twice across (DS3's 2 x 1 tiling): {bp[0].r} {bp[5].r} {bp[8].r} {bp[13].r}");
            }
            Expect(MapSkyFades.Build("x", weak, _ => null) is null, "no albedo, no bake (the texture writer puts a see-through stand-in)");
        }

        // DS3's soft cloud cards (M[A]_al_m_NoLight_Opacity, m45 m091020): float UVs in short units (1..2047), the
        // fade in UV channel 3, both opacity masks multiplied in; and DS3's additive sun glow (M[A]_add, m30_00_sky_06_a).
        {
            var (cardsPort, cardsBnd) = VisualPort();
            var cards = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_al_m_NoLight_Opacity.mtd",
                ("Fujir_Nolight_OpacityBlend_snp_Texture2D_1_GSBlendMap_AlbedoMap_0", @"N:\x\m45_00_kumo_30_a.tif"),
                ("Fujir_Nolight_OpacityBlend_snp_Texture2D_4_GSBlendMap_OpacityTexture1", @"N:\x\m45_00_kumo_33_m.tif"),
                ("Fujir_Nolight_OpacityBlend_snp_Texture2D_5_GSBlendMap_OpacityTexture2", @"N:\x\m45_00_kumo_60_m.tif"));
            cards.BufferLayouts[0].Add(new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 3));
            float[] cardFade = [1f, 0.5f, 0f];
            for (int i = 0; i < 3; i++)
            {
                var v = cards.Meshes[0].Vertices[i];
                v.UVs[0] = new Vector3(1 + v.UVs[0].X * 2046, 1 + v.UVs[0].Y * 2046, 0);
                v.UVs.Add(new Vector3(cardFade[i], cardFade[i], 0));
                v.UVs.Add(Vector3.Zero);
            }
            cards.Materials.Add(new FLVER2.Material("glow", @"N:\FDP\data\Material\mtd\map\M[A]_add.mtd", 0) { GXIndex = 0 });
            cards.Materials[1].Textures.Add(new FLVER2.Texture("g_DiffuseTexture", @"N:\x\m30_00_sky_06_a.tif", Vector2.One, 0, 0, 0, 0, 0));
            var glow = FLVER2.Read(SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_add.mtd").Write()).Meshes[0];
            glow.MaterialIndex = 1;
            foreach (var v in glow.Vertices)
            {
                v.UVs.Add(Vector3.Zero); // the shared layout's UV3 (unused by an add mesh; its fade is the vertex alpha, 1 here)
                v.UVs.Add(Vector3.Zero);
            }
            cards.Meshes.Add(glow);
            var cardsOut = ConvertOne(cardsPort, cardsBnd, FLVER2.Read(cards.Write()));
            Expect(cardsOut.Meshes.Count == 2 && cardsPort.SkyFades is { Cards: 1, Baked: 2 },
                $"the cloud card and the sun glow are both drawn: {cardsOut.Meshes.Count} / {cardsPort.SkyFades.Summary}");
            var glowMat = cardsPort.Materials.FirstOrDefault(m => m.Template.Kind == "nolight-add");
            Expect(glowMat is not null && glowMat.Albedo.StartsWith("m30_00_sky_06_a" + MapSkyFades.Suffix),
                $"kinds and baked textures: {string.Join(", ", cardsPort.Materials.Select(m => m.Template.Kind + " " + m.Albedo))}");
            var bins = cardsPort.MatbinFiles(0).Select(f => (f.Name, Bin: MATBIN.Read(f.Bytes))).ToList();
            int Mode(string albedo) => bins.Where(b => b.Bin.Samplers.Any(x => x.Path == albedo)).Select(b => b.Bin.Params.FirstOrDefault(p => p.Name == "g_BlendMode")?.Value is int i ? i : -1).FirstOrDefault(-1);
            if (glowMat is not null && bins.Any(b => b.Bin.Params.Any(p => p.Name == "g_BlendMode")))
                Expect(Mode(glowMat.Albedo) == 4, $"the glow adds (4): {Mode(glowMat.Albedo)}");
        }
        // With Elden Ring's own DS3-style sky material (M[A]_al_NoLight on GXFlver_Col, see MapModelPort.LegacyBlendMatbin):
        // cloud bands and glows keep DS3's texture, tiling (moved into the UVs) and vertex fade, in a white vertex
        // colour; nothing is baked or cut; GX14/GX20 and DS3's layout as vanilla s83200; cloud cards stay baked.
        {
            var (legacyPort, legacyBnd) = VisualPort(legacy: true);
            Expect(legacyPort.TemplateSummary.Contains("nolight-blend=M[A]_al_NoLight") && legacyPort.TemplateSummary.Contains("nolight-add=M[A]_al_NoLight")
                   && legacyPort.TemplateSummary.Contains("nolight-opacity=M[A]_al_NoLight") && legacyPort.TemplateSummary.Contains("nolight=m10_00_003")
                   && legacyPort.TemplateSummary.Contains("nolight-edge=m10_00_207"),
                $"the see-through sky kinds take the legacy sky material, the dome keeps the unlit template, cut-out cards take the cut-out one: {legacyPort.TemplateSummary}");
            Expect(legacyPort.VertexFade("nolight-blend") && legacyPort.VertexFade("nolight-add") && !legacyPort.VertexFade("nolight-opacity") && !cloudPort.VertexFade("nolight-blend"),
                "cloud bands and glows keep the vertex fade; cards (UV fade and masks) and the M[A]_NoLight path are baked");
            var legacyOut = ConvertOne(legacyPort, legacyBnd, FLVER2.Read(cloud.Write()));
            Expect(legacyOut.Meshes.Count == 2 && legacyPort.SkyFades is { Meshes: 3, VertexFaded: 2, Baked: 0, Empty: 1 } && legacyPort.UnlitBlends.TrianglesCut == 0,
                $"both visible layers drawn whole, the empty one left out, nothing baked or cut: {legacyOut.Meshes.Count} / {legacyPort.SkyFades.Summary}");
            var strongMesh = legacyOut.Meshes.FirstOrDefault(m => m.Vertices.Any(v => v.Colors.Count > 0 && v.Colors[0].A > 0.5f));
            Expect(strongMesh is not null && strongMesh.Vertices.Select(v => v.Colors.Single()).Zip(new[] { 0.8f, 0.3f, 0.3f }).All(p => Math.Abs(p.First.A - p.Second) <= 1.5f / 255)
                   && legacyOut.Meshes.SelectMany(m => m.Vertices).All(v => v.Colors.Single() is { R: 1f, G: 1f, B: 1f }),
                $"DS3's fade (0.8, 0.3, 0.3) in a white vertex colour: {string.Join("; ", legacyOut.Meshes.Select(m => string.Join(",", m.Vertices.Select(v => v.Colors.FirstOrDefault()))))}");
            var srcUv = cloud.Meshes[0].Vertices.Select(v => v.UVs[0]).ToList();
            Expect(strongMesh is not null && strongMesh.Vertices.Select(v => v.UVs[0]).Zip(srcUv).All(p => Math.Abs(p.First.X - p.Second.X * 2) < 2e-3f && Math.Abs(p.First.Y - p.Second.Y) < 2e-3f),
                $"DS3's 2 x 1 tiling moved into the UVs: {string.Join(" ", strongMesh?.Vertices.Select(v => v.UVs[0]) ?? [])} from {string.Join(" ", srcUv)}");
            var legacyMats = legacyPort.Materials.ToList();
            Expect(legacyMats.Count == 1 && legacyMats[0] is { Albedo: "m30_00_sky_02_a", Template.Legacy: true, Template.Kind: "nolight-blend" } && legacyMats[0].Scale == Vector2.One,
                $"one material on DS3's own texture at 1 x 1: {string.Join(", ", legacyMats.Select(m => m.Template.Kind + " " + m.Albedo + " " + m.Scale))}");
            var mat = legacyOut.Materials[legacyOut.Meshes[0].MaterialIndex];
            var gx = legacyOut.GXLists[mat.GXIndex];
            Expect(mat.MTD.EndsWith(@"\map\matxml\" + legacyMats[0].Name + ".matxml", StringComparison.Ordinal)
                   && string.Join(" ", gx.Select(g => $"{g.ID}:{g.Unk04}:{Convert.ToHexString(g.Data)}")) == $"GX14:101:0000803F0000803F0000803F{Convert.ToHexString(BitConverter.GetBytes(legacyPort.UnlitScale))}000000000000000000000000 GX20:100:000000000000000000000000",
                $"the legacy material path and s83200's GX list, at the map's unlit strength: {mat.MTD} / {string.Join(" ", gx.Select(g => $"{g.ID}:{g.Unk04}:{Convert.ToHexString(g.Data)}"))}");
            Expect(LayoutText(legacyOut.BufferLayouts[legacyOut.Meshes[0].VertexBuffers[0].LayoutIndex]) == "Position0:Float3 Normal0:UByte4 VertexColor1:UByte4Norm UV0:Short2",
                $"DS3's (and s83200's) vertex layout: {LayoutText(legacyOut.BufferLayouts[legacyOut.Meshes[0].VertexBuffers[0].LayoutIndex])}");
            var legacyBin = MATBIN.Read(legacyPort.MatbinFiles(0).Single().Bytes);
            Expect(legacyBin.ShaderPath.EndsWith("GXFlver_Col.spx") && legacyBin.Samplers.Single().Path == "m30_00_sky_02_a" && legacyBin.Samplers.Single().Unk14 == Vector2.One
                   && (int)legacyBin.Params.First(p => p.Name == "g_BlendMode").Value == 2 && !legacyPort.Notes.Any(n => n.Contains(MapModelPort.NoShadowParam)),
                $"its MATBIN: GXFlver_Col, DS3's texture in g_DiffuseTexture, blended, no shadow note: {legacyBin.ShaderPath} {string.Join(",", legacyBin.Samplers.Select(x => x.Path + " " + x.Unk14))} {string.Join("; ", legacyPort.Notes)}");
        }
        var addBin = new MATBIN();
        addBin.Params.Add(new MATBIN.Param { Name = "g_BlendMode", Type = MATBIN.ParamType.Int, Value = 0 });
        addBin.Params.Add(new MATBIN.Param { Name = "g_GX_bDisableDepthWrite", Type = MATBIN.ParamType.Bool, Value = false });
        addBin.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { 0, 0 } });
        Expect(MapModelPort.SetUnlitAdd(addBin).Count == 0 && MATBIN.Read(addBin.Write()) is var addRead
               && (int)addRead.Params[0].Value == 4 && (bool)addRead.Params[1].Value && ((int[])addRead.Params[2].Value).SequenceEqual([1, 0]),
            "the unlit template's copy adds as vanilla m11_00_900 light shafts (g_BlendMode 4, no depth write, alpha cut 1)");
        var blendBin = new MATBIN();
        blendBin.Params.Add(new MATBIN.Param { Name = "g_BlendMode", Type = MATBIN.ParamType.Int, Value = 0 });
        blendBin.Params.Add(new MATBIN.Param { Name = "g_GX_bDisableDepthWrite", Type = MATBIN.ParamType.Bool, Value = false });
        blendBin.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { 0, 0 } });
        Expect(MapModelPort.SetUnlitBlend(blendBin).Count == 0 && MATBIN.Read(blendBin.Write()) is var reread
               && (int)reread.Params[0].Value == 2 && (bool)reread.Params[1].Value && ((int[])reread.Params[2].Value).SequenceEqual([1, 0]),
            "the unlit template's copy blends as vanilla m15_00_865 (g_BlendMode 2, no depth write, alpha cut 1)");

        // DS3's alpha-tested unlit cards (M[A]_NoLight_e: the Painted World's far forest m002110, enkei_70) are drawn
        // on Elden Ring's cut-out (_Edge) template: its unlit shader does not cut, so with g_AlphaRef alone (#246) they
        // still stood as rectangles with black borders on 1.0.863.
        var (cardPort, cardBnd) = VisualPort();
        var card = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[A]_NoLight_e.mtd", ("g_DiffuseTexture", @"N:\x\m45_00_enkei_70_a.tif"));
        var cardOut = ConvertOne(cardPort, cardBnd, card);
        Expect(cardOut.Meshes.Count == 1 && cardPort.Materials.Single() is { Template.Kind: "nolight-edge", Albedo: "m45_00_enkei_70_a" },
            $"the far card is drawn on the cut-out template: {string.Join(", ", cardPort.Materials.Select(m => m.Template.Kind + " " + m.Albedo))}");
        var cardBin = MATBIN.Read(cardPort.MatbinFiles(0).Single().Bytes);
        Expect(!cardBin.ShaderPath.Contains("NoLight") && cardPort.Materials.Single().Template.Matbin == "m10_00_207"
               && (cardBin.Params.FirstOrDefault(p => p.Name == "g_AlphaRef") is not { } aref ? cardPort.Notes.Any(n => n.Contains("g_AlphaRef"))
                   : ((int[])aref.Value).SequenceEqual([160, 0])),
            $"its MATBIN cuts at 160 or the port notes it can't: {string.Join("; ", cardPort.Notes)}");
        var edgeBin = new MATBIN();
        edgeBin.Params.Add(new MATBIN.Param { Name = "g_BlendMode", Type = MATBIN.ParamType.Int, Value = 2 });
        edgeBin.Params.Add(new MATBIN.Param { Name = "g_GX_bDisableDepthWrite", Type = MATBIN.ParamType.Bool, Value = true });
        edgeBin.Params.Add(new MATBIN.Param { Name = "g_AlphaRef", Type = MATBIN.ParamType.Int2, Value = new[] { 0, 0 } });
        Expect(MapModelPort.SetUnlitEdge(edgeBin).Count == 0 && MATBIN.Read(edgeBin.Write()) is var edgeRead
               && (int)edgeRead.Params[0].Value == 0 && !(bool)edgeRead.Params[1].Value && ((int[])edgeRead.Params[2].Value).SequenceEqual([160, 0]),
            "the unlit template's copy cuts as vanilla AEG007_145 (g_BlendMode 0, depth written, alpha cut 160)");
        var only = SyntheticFlver(0x20014, @"N:\FDP\data\Material\mtd\map\M[Shadow].mtd", ("g_DiffuseTexture", @"N:\x\m40_00_dirt_a.tif"));
        try
        {
            ConvertOne(port, hostBnd, only);
            Expect(false, "a model with nothing drawable must be left out");
        }
        catch (InvalidDataException)
        {
        }
        Expect(MapModelPort.Classify(MATBIN.Read(VisualMatbin("M[AMSN_V][Snow]"))) is null && MapModelPort.Classify(MATBIN.Read(VisualMatbin("M[AMSN_V]_Edge"))) == "edge",
            "only Elden Ring's plain one-layer shaders are templates");
    }

    private static byte[] VisualMatbin(string shader)
    {
        var matbin = new MATBIN { ShaderPath = $@"N:\GR\data\Material\sat\OutputData\SPX\{shader}.spx", SourcePath = @"N:\x\m.matxml" };
        matbin.Samplers.Add(new MATBIN.Sampler { Type = "X_snp_Texture2D_0_AlbedoMap_0", Path = "" });
        matbin.Samplers.Add(new MATBIN.Sampler { Type = "X_snp_Texture2D_1_NormalMap_0", Path = "" });
        return matbin.Write();
    }

    private static void UvRange()
    {
        var layout = new FLVER2.BufferLayout
        {
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.VertexColor, 1),
            new FLVER.LayoutMember(FLVER.LayoutType.Short2, FLVER.LayoutSemantic.UV),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.UV, 1),
        };
        FLVER2.Mesh Mesh(params float[] us)
        {
            var mesh = new FLVER2.Mesh();
            foreach (var u in us)
            {
                var v = new FLVER.Vertex();
                v.Positions.Add(Vector3.Zero);
                v.Normals.Add(Vector3.UnitY);
                v.UVs.Add(new Vector3(u, u / 2, 0));
                v.UVs.Add(new Vector3(9, 9, 0));
                mesh.Vertices.Add(v);
            }
            return mesh;
        }
        // DS3's multi-layer ground: float UVs in short units (measured -32715..32709 on m40_00_00_00_000051).
        var floats = Mesh(-32715, 0, 32709);
        MapModelPort.Conform(floats, layout, 0, [new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV)]);
        Expect(MathF.Abs(floats.Vertices[0].UVs[0].X - -32715f / 2048) < 1e-4f && MathF.Abs(floats.Vertices[2].UVs[0].X - 32709f / 2048) < 1e-4f, "float UVs in short units are divided by 2048");
        Expect(floats.Vertices.All(v => v.UVs.Count == 3 && v.UVs[1] == Vector3.Zero && v.Tangents.Count == 1 && v.NormalWs.SequenceEqual([0])), "three UVs for Short2 + UByte4Norm, the extra ones zero");
        // The same into a float-UV template (M[BloodBlend] floor of Friede's arena, uv0 -10240..4096): divided too.
        var floatLayout = new FLVER2.BufferLayout { new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position), new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV) };
        var blood = Mesh(-10240, 0, 4096);
        MapModelPort.Conform(blood, floatLayout, 0, [new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV)]);
        Expect(blood.Vertices[0].UVs[0].X == -5f && blood.Vertices[2].UVs[0].X == 2f, $"float UVs in short units are divided into a float template too: {blood.Vertices[0].UVs[0].X}");
        // A far-off tiling range is moved back by whole tiles.
        var far = Mesh(100.25f, 101.5f, 102.75f);
        MapModelPort.Conform(far, layout, 0, [new FLVER.LayoutMember(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV)]);
        var xs = far.Vertices.Select(v => v.UVs[0].X).ToList();
        Expect(xs.All(x => MathF.Abs(x) < 16) && MathF.Abs(xs[1] - xs[0] - 1.25f) < 1e-4f && MathF.Abs((100.25f - xs[0]) % 1) < 1e-4f, $"moved by whole tiles: {string.Join(",", xs)}");
        // In range: untouched.
        var near = Mesh(-7.5f, 0, 6.5f);
        MapModelPort.Conform(near, layout, 0, [new FLVER.LayoutMember(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV)]);
        Expect(near.Vertices[0].UVs[0].X == -7.5f && near.Vertices[2].UVs[0].X == 6.5f, "UVs in range stay as they are");
    }

    private static void PlainTemplates()
    {
        var (plain, _) = VisualPort(plain: true);
        Expect(plain.TemplateSummary == "opaque=m45_00_001" && plain.Complete(true), $"plain: {plain.TemplateSummary}");
    }
}
