using System.Numerics;
using HKLib.hk2018;
using SoulsFormats;
using Ds3 = HKX2;

namespace DarkSign.Porter.Enemies;

/// <summary>Checks for <see cref="ClothPort"/>, part of enemy-selftest: a small DS3 cape, its model and its material as Elden Ring has them.</summary>
internal static class ClothSelfTest
{
    private const int Bones = 40;

    public static void Run(Action<string, bool> check)
    {
        var er = ClothPort.Copy(Cape());
        var cloth = ClothPort.Cloths(er).Single()!;
        check($"a DS3 cloth keeps its name, skeleton and states ({cloth.m_name})", cloth.m_name == "#01#_cape" && er.m_namedVariants[1].m_name == "Cloth Container"
            && er.m_namedVariants[0].m_variant is hkaAnimationContainer { m_skeletons: [{ m_bones.Count: Bones } skeleton] }
            && skeleton.m_referencePose[1] is { m_translation.Y: 2, m_rotation.W: 1, m_scale.X: 1 } && cloth.m_clothStateDatas.Select(s => s!.m_name).SequenceEqual(["#01#Default", "#00#Empty"]));
        check("its operators and constraints are numbered by place", cloth.m_operators.Select(o => o!.m_operatorID).SequenceEqual(new uint[] { 0, 1, 2, 3, 4 })
            && cloth.m_simClothDatas[0]!.m_staticConstraintSets.Select(s => s!.m_constraintId.m_value).SequenceEqual(new uint[] { 0, 1 }) && cloth.m_simClothDatas[0]!.m_simOpIds.SequenceEqual([2u]));
        var sim = cloth.m_simClothDatas[0]!;
        check("the simulation's settings move to the operator and the cloth", cloth.m_operators[2] is hclSimulateOperator { m_simulateOpConfigs: [{ m_subSteps: 2, m_numberOfSolveIterations: 3, m_useAllInstanceCollidables: true } config] }
            && config.m_constraintExecution.SequenceEqual([1, 0, -1]) && sim is { m_landscapeCollisionEnabled: true, m_transferMotionEnabled: false, m_landscapeCollisionData.m_collisionTolerance: 0.5f }
            && sim.m_perInstanceCollidables is [{ m_enabled: true }]);
        var skin = (hclObjectSpaceSkinPNOperator)cloth.m_operators[0]!;
        check("a skinned block's 64 shorts are 16 packed vectors", skin.m_localPNs[0].m_localPosition[15].m_values.SequenceEqual(new short[] { 60, 61, 62, 63 }) && skin.m_objectSpaceDeformer.m_oneBlendEntries[0].m_boneIndices[3] == 1);

        string Uses(int i) => string.Join(" ", cloth.m_operators[i]!.m_usedBuffers.Select(b => $"{b.m_bufferIndex}:{string.Join(",", b.m_bufferUsage.m_perComponentFlags)}{(b.m_bufferUsage.m_trianglesRead ? "t" : "")}"));
        check($"what each operator reads and writes, as Elden Ring's files list it ({string.Join(" | ", Enumerable.Range(0, 5).Select(Uses))})",
            Uses(0) == "0:6,6,0,0" && Uses(1) == "0:1,0,0,0 1:2,0,0,0 2:2,0,0,0" && Uses(2) == "0:1,1,0,0 1:15,6,0,0 2:15,0,0,0" && Uses(3) == "1:1,0,0,0t 3:6,6,0,0" && Uses(4) == "");
        uint[] Marks(int i) => [.. cloth.m_operators[i]!.m_usedTransformSets.Single().m_transformSetUsage.m_perComponentTransformTrackers[0].m_read.m_storage.m_words];
        check("the bones they read", Marks(0).SequenceEqual([1u << 3 | 1u << 5, 1u << 1]) && Marks(2).SequenceEqual([1u << 7, 0u])
            && cloth.m_operators[0]!.m_usedTransformSets[0].m_transformSetUsage.m_perComponentFlags.SequenceEqual(new byte[] { 9, 0 }));
        uint[] Of(hclOperator op) => [.. ClothPort.Uses(op, cloth).Bones.Single().m_transformSetUsage.m_perComponentTransformTrackers[0] is var t && op is hclMeshBoneDeformOperator ? t.m_written.m_storage.m_words : t.m_read.m_storage.m_words];
        check("a skin without a list of bones reads all, and bones moved by several triangles are those with triangles (Elden Ring's wp_a_0800, wp_a_0882)",
            Of(new hclObjectSpaceSkinPNOperator()).SequenceEqual([uint.MaxValue, 0xFFu]) && Of(new hclMeshBoneDeformOperator { m_inputBufferIdx = 1, m_triangleBoneStartForBone = [0, 2, 2, 2, 5, 5] }).SequenceEqual([1u | 1u << 3, 0u]));
        var state = cloth.m_clothStateDatas[0]!;
        check("a state runs its operators in DS3's order", state.m_dependencyGraph is { m_branches: [{ } branch], m_multiThreadable: false } graph && branch.m_stateOperatorIndices.SequenceEqual([0, 1, 2, 3, 4])
            && graph.m_children[0].SequenceEqual([1]) && graph.m_children[4].Count == 0 && graph.m_parents[4].SequenceEqual([3]) && cloth.m_clothStateDatas[1]!.m_dependencyGraph!.m_branches.Count == 0);
        check("and names the buffers DS3 names, written where Elden Ring says so", state.m_usedBuffers.Select(b => b.m_bufferIndex).SequenceEqual(new uint[] { 1, 3 })
            && state.m_usedBuffers[0].m_bufferUsage.m_perComponentFlags.SequenceEqual(new byte[] { 15, 6, 0, 0 }) && state.m_usedBuffers[1].m_shadowBufferIndex == 4
            && state.m_usedTransformSets[0].m_transformSetUsage.m_perComponentTransformTrackers[0].m_read.m_storage.m_words[1] == 1u << 1);
        hkRootLevelContainer back;
        lock (AnimPort.HavokLock)
            back = Maps.CollisionPort.Read(Maps.CollisionPort.Write(er, xml: false));
        check("written and read back it is the same cloth", ClothPort.Differs(back).Count == 0 && ClothPort.DrawnBy(back) is [{ Node: "cape", Place: 1, Vertices: 3 }]
            && ((hclObjectSpaceSkinPNOperator)ClothPort.Cloths(back).Single().m_operators[0]!).m_localPNs[0].m_localPosition[15].m_values[3] == 63);

        Model(check);
        Material(check);
        Part(check);
    }

    private static void Part(Action<string, bool> check)
    {
        check("a mesh's display numbers are read as DS3's files spell them", PartsDiag.Numbers("#36#skirt1_cloth").SequenceEqual([36]) && PartsDiag.Numbers("#68_#HR").SequenceEqual([68]) && PartsDiag.Numbers("iron").SequenceEqual([-1]));
        var flver = new FLVER2();
        flver.Meshes.AddRange([new FLVER2.Mesh(), new FLVER2.Mesh()]);
        byte[] lists = [.. "CLM2"u8, .. new byte[4], 1, 0, 1, 0, .. new byte[8], 2, 0, 0, 0, 0x28, .. new byte[11], 0x28, 0, 0, 0, .. new byte[32]];
        var files = ClothPort.PartFiles(ClothPort.Convert(Cape(), mask => mask + 8), lists, flver, Binder.FileFlags.Flag1, @"N:\parts\BD_M_5000\", "BD_M_5000");
        var inner = BND4.Read(files[0].Bytes);
        hkRootLevelContainer skeleton, cloth;
        lock (AnimPort.HavokLock)
            (skeleton, cloth) = (Maps.CollisionPort.Read(inner.Files.Single().Bytes), Maps.CollisionPort.Read(files[2].Bytes));
        check($"an armour piece's or hair's cloth is three files, the first with its skeleton alone ({string.Join(", ", files.Select(f => $"{f.ID} {ItemText.Leaf(f.Name)}"))})",
            files.Select(f => (f.ID, f.Name)).SequenceEqual([(400, @"N:\parts\BD_M_5000\BD_M_5000.anibnd"), (700, @"N:\parts\BD_M_5000\BD_M_5000_c.clm2"), (900, @"N:\parts\BD_M_5000\BD_M_5000_c.hkx")])
            && inner.Files[0] is { ID: 1000000, Name: @"N:\parts\BD_M_5000\hkx\Skeleton.hkx" } && files[1].Bytes.SequenceEqual(lists)
            && skeleton.m_namedVariants is [{ m_variant: hkaAnimationContainer { m_skeletons: [{ m_bones.Count: Bones }] } }]);
        check($"it runs with the mesh it is part of, under that mesh's new number ({ClothPort.Cloths(cloth).Single().m_name})", ClothPort.Cloths(cloth).Single().m_name == "#09#_cape");
        var bnd = new BND4 { Files = [new(Binder.FileFlags.Flag1, 200, "BD_M_5000.flver", []), .. files] };
        check("and is found in the binder by its files' names", ClothPort.FilesOf(bnd) is var (hkx, clm2) && hkx == files[2].Bytes && clm2 == files[1].Bytes);
    }

    private static void Model(Action<string, bool> check)
    {
        // Two meshes in two buffers on the node "cape" (the second is the cloth's), one in one buffer, one on another node.
        var flver = new FLVER2();
        flver.Nodes.AddRange([new FLVER.Node { Name = "Master" }, new FLVER.Node { Name = "cape" }]);
        flver.BufferLayouts.Add([new(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 0)]);
        flver.BufferLayouts.Add([new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Bitangent, 0), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, 2), new(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices, 0),
            new(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights, 0), new(FLVER.LayoutType.Short4, FLVER.LayoutSemantic.UV, 0)]);
        FLVER2.Mesh Mesh(int node, int vertices, int buffers) => new()
        {
            NodeIndex = node, VertexBuffers = [.. Enumerable.Range(0, buffers).Select(b => new FLVER2.VertexBuffer(b))],
            Vertices = [.. Enumerable.Range(0, vertices).Select(v => new FLVER.Vertex
            {
                Positions = [new Vector3(v, 1, 2)], Normals = [Vector3.UnitY], NormalWs = [0], Tangents = [new Vector4(1, 0, 0, 1), new Vector4(0, 0, 1, 1)], UVs = [Vector3.Zero, Vector3.Zero],
            })],
        };
        flver.Meshes.AddRange([Mesh(1, 5, 2), Mesh(1, 9, 1), Mesh(1, 3, 2), Mesh(0, 3, 2)]);
        var meshes = ClothPort.MeshesOf(flver, [new("cape", 1, 3)], out var lost);
        check("a cloth's mesh is the second one with two buffers on its node", meshes.SetEquals([2]) && lost.Count == 0);
        ClothPort.MeshesOf(flver, [new("cape", 1, 4), new("robe", 0, 3)], out lost);
        check("a mesh with other vertices or no such node is named as missing", lost.Count == 2);
        ChrModel.OneVertexBuffer(flver);
        ClothPort.ThreeBuffers(flver, meshes);
        string Text(FLVER2.VertexBuffer b) => string.Join(" ", flver.BufferLayouts[b.LayoutIndex].Select(m => $"{m.Semantic}{m.Index}@{m.Stream}"));
        var moved = flver.Meshes[2];
        check($"it has Elden Ring's three vertex buffers ({string.Join(" | ", moved.VertexBuffers.Select(Text))})", moved.VertexBuffers.Select(Text).SequenceEqual(
                ["Position0@0 Normal0@0 Tangent0@0", "Tangent2@1 Bitangent0@1 BoneIndices0@1 BoneWeights0@1 UV0@1", "Position1@2 Normal1@2 Tangent1@2"])
            && flver.Meshes.Where((_, i) => i != 2).All(m => m.VertexBuffers.Count == 1));
        check("whose first and last hold the same", moved.Vertices.All(v => v.Positions.Count == 2 && v.Positions[0] == v.Positions[1] && v.Normals.Count == 2 && v.NormalWs.Count == 2
            && v.Tangents.Count == 3 && v.Tangents[0] == v.Tangents[2] && v.Tangents[1].Z == 1));

        // Two mesh lists, the second with two entries: a third mesh moves their place by one head.
        byte[] lists = [.. "CLM2"u8, .. new byte[4], 1, 0, 1, 0, .. new byte[8], 2, 0, 0, 0, 0x28, .. new byte[11], 0x28, 0, 0, 0,
            .. new byte[16], .. new byte[4], 2, 0, 0, 0, 0x48, 0, 0, 0, .. new byte[4], 1, 0, 2, 0, 3, 0, 4, 0];
        var three = CLM2.Read(ClothPort.Lists(lists, 3)).Meshes;
        check("the cloth's mesh lists get an empty one for a mesh the port added", three.Count == 3 && three[0].Count == 0 && three[1] is [{ Unk00: 1, Unk02: 2 }, { Unk00: 3, Unk02: 4 }] && three[2].Count == 0
            && ClothPort.Lists(lists, 2).SequenceEqual(lists));
    }

    private static void Material(Action<string, bool> check)
    {
        var matbin = new MATBIN { ShaderPath = @"N:\GR\data\Material\sat\OutputData\SPX\C[AMSN]_Glow[Int].spx", SourcePath = @"N:\GR\data\Material\mtd\Chr\matxml\C[c0000]_Test.matxml" };
        foreach (var name in new[] { "g_AlphaRef", "g_DiffuseMapColor", "g_BloodAmount" })
            matbin.Params.Add(new MATBIN.Param { Name = name, Type = MATBIN.ParamType.Float, Value = 1f });
        ClothPort.ClothShader(matbin);
        ClothPort.ClothShader(matbin);
        check($"a cloth's material is the cloth twin of its shader ({matbin.ShaderPath})", matbin.ShaderPath == @"N:\GR\data\Material\sat\OutputData\SPX\C[AMSN]_Glow[Int]_cloth.spx"
            && matbin.Params.FindIndex(p => p.Name == ClothPort.Switch) == 2 && matbin.Params[2] is { Key: 0x24740393, Type: MATBIN.ParamType.Bool, Value: true } && matbin.Params.Count == 4);
    }

    /// <summary>A cape as DS3's files hold one: skinned, its fixed points moved, simulated against one capsule, and carried onto the drawn mesh.</summary>
    private static Ds3.hkRootLevelContainer Cape()
    {
        static Matrix4x4 Pose(float y) => new(0, y, 0, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 1);
        static Ds3.hclBufferLayout Layout() => new()
        {
            m_elementsLayout_0 = new(), m_elementsLayout_1 = new(), m_elementsLayout_2 = new(), m_elementsLayout_3 = new(),
            m_slots_0 = new(), m_slots_1 = new(), m_slots_2 = new(), m_slots_3 = new(),
        };
        static T Buffer<T>(string name, int type, int sub) where T : Ds3.hclBufferDefinition, new() => new() { m_name = name, m_type = type, m_subType = sub, m_numVertices = 3, m_bufferLayout = Layout() };
        // Rubbish in the bits past the last bone, as DS3's files have.
        static Ds3.hkBitField Bits(uint low, uint high) => new() { m_storage = new() { m_words = [low, high | 1u << 31], m_numBits = Bones } };
        static Ds3.hclClothStateBufferAccess Used(uint index, uint shadow, byte p, byte n) => new()
        {
            m_bufferIndex = index, m_shadowBufferIndex = shadow, m_bufferUsage = new() { m_perComponentFlags_0 = p, m_perComponentFlags_1 = n },
        };
        var block = new Ds3.hclObjectSpaceDeformerLocalBlockPN();
        for (int i = 0; i < 64; i++)
        {
            typeof(Ds3.hclObjectSpaceDeformerLocalBlockPN).GetField($"m_localPosition_{i}")!.SetValue(block, (short)i);
            typeof(Ds3.hclObjectSpaceDeformerLocalBlockPN).GetField($"m_localNormal_{i}")!.SetValue(block, (short)0);
        }
        var cloth = new Ds3.hclClothData
        {
            m_name = "#01#_cape", m_targetPlatform = Ds3.Platform.HCL_PLATFORM_X64, m_actions = [],
            m_transformSetDefinitions = [new() { m_name = "Master", m_type = 1, m_numTransforms = Bones }],
            m_bufferDefinitions =
            [
                Buffer<Ds3.hclScratchBufferDefinition>("cape_Sim", 6, 0), Buffer<Ds3.hclBufferDefinition>("MeshSim SimBuffer", 1, 0), Buffer<Ds3.hclBufferDefinition>("Previous Positions cape_Sim", 2, 0),
                Buffer<Ds3.hclBufferDefinition>("cape", 4, 1), Buffer<Ds3.hclShadowBufferDefinition>("Unnamed", 7, -1),
            ],
            m_simClothDatas =
            [
                new()
                {
                    m_name = "MeshSim", m_doNormals = true, m_simulationInfo = new() { m_landscapeCollisionEnabled = true, m_collisionTolerance = 0.5f }, m_particleDatas = [new() { m_mass = 1 }],
                    m_staticConstraintSets = [new Ds3.hclLocalRangeConstraintSet { m_referenceMeshBufferIdx = 0, m_applyNormalComponent = true, m_localConstraints = [] }, new Ds3.hclStandardLinkConstraintSet { m_links = [] }],
                    m_perInstanceCollidables = [new() { m_name = "Collidable_Spine", m_shape = new Ds3.hclCapsuleShape { m_radius = 0.1f } }],
                    m_collidableTransformMap = new() { m_transformSetIndex = 0, m_transformIndices = [7], m_offsets = [Matrix4x4.Identity] }, m_landscapeCollisionData = new(), m_transferMotionData = new(),
                },
            ],
            m_operators =
            [
                new Ds3.hclObjectSpaceSkinPNOperator
                {
                    m_name = "Skin", m_outputBufferIndex = 0, m_transformSetIndex = 0, m_transformSubset = [3, 5, 33], m_boneFromSkinMeshTransforms = [Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity],
                    m_localPNs = [block], m_localUnpackedPNs = [],
                    m_objectSpaceDeformer = new() { m_fourBlendEntries = [], m_threeBlendEntries = [], m_twoBlendEntries = [], m_oneBlendEntries = [new() { m_boneIndices_3 = 1 }], m_controlBytes = [3] },
                },
                new Ds3.hclMoveParticlesOperator { m_name = "MoveFixedParticles", m_vertexParticlePairs = [new()], m_simClothIndex = 0, m_refBufferIdx = 0 },
                new Ds3.hclSimulateOperator { m_name = "Simulate", m_simClothIndex = 0, m_subSteps = 2, m_numberOfSolveIterations = 3, m_constraintExecution = [1, 0, -1] },
                new Ds3.hclMeshMeshDeformOperator { m_name = "MeshDeform", m_inputBufferIdx = 1, m_outputBufferIdx = 3, m_deformNormals = true, m_inputTrianglesSubset = [], m_triangleVertexPairs = [], m_triangleVertexStartForVertex = [] },
                new Ds3.hclOutputConvertOperator
                {
                    m_name = "Convert Output Operator", m_userBufferIndex = 3, m_shadowBufferIndex = 4, m_conversionInfo = new()
                    {
                        m_slotConversions_0 = new(), m_slotConversions_1 = new(), m_slotConversions_2 = new(), m_slotConversions_3 = new(),
                        m_elementConversions_0 = new(), m_elementConversions_1 = new(), m_elementConversions_2 = new(), m_elementConversions_3 = new(),
                    },
                },
            ],
            m_clothStateDatas =
            [
                new()
                {
                    m_name = "#01#Default", m_operators = [0, 1, 2, 3, 4], m_usedSimCloths = [0], m_usedBuffers = [Used(1, 1, 9, 0), Used(3, 4, 6, 6)],
                    m_usedTransformSets = [new() { m_transformSetUsage = new() { m_perComponentFlags_0 = 9, m_perComponentTransformTrackers = [new() { m_read = Bits(1u << 7, 1u << 1), m_readBeforeWrite = Bits(0, 0), m_written = Bits(0, 0) }] } }],
                },
                new() { m_name = "#00#Empty", m_operators = [], m_usedSimCloths = [], m_usedBuffers = [], m_usedTransformSets = [] },
            ],
        };
        return new Ds3.hkRootLevelContainer
        {
            m_namedVariants =
            [
                new()
                {
                    m_name = "Merged Animation Container", m_className = "hkaAnimationContainer", m_variant = new Ds3.hkaAnimationContainer
                    {
                        m_skeletons = [new() { m_name = "Master", m_bones = [.. Enumerable.Range(0, Bones).Select(i => new Ds3.hkaBone { m_name = $"bone{i}" })],
                            m_parentIndices = [.. Enumerable.Range(0, Bones).Select(i => (short)(i - 1))], m_referencePose = [.. Enumerable.Range(0, Bones).Select(i => Pose(2 * i))] }],
                    },
                },
                new() { m_name = "hclClothContainer", m_className = "hclClothContainer", m_variant = new Ds3.hclClothContainer { m_collidables = [], m_clothDatas = [cloth] } },
            ],
        };
    }
}
