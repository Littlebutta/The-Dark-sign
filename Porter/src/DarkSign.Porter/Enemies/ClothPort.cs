using DarkSign.Porter.Havok;
using HKLib.hk2018;
using SoulsFormats;
using Ds3 = HKX2;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's moving cloth (capes, robes, skirts, veils, long hair) in Elden Ring.
///
/// Both games move cloth with Havok Cloth, from a file beside the model: cXXXX_c.hkx (the cloths: their simulated
/// mesh, what holds and stops it, and the operators that carry it onto the drawn meshes) and cXXXX_c.clm2 (one list
/// per mesh, the same format in both). The port left both out up to this one, on the belief that Havok 2014's cloth
/// doesn't convert, so every ported cape and robe hung as stiff as the body. Read side by side (50 of DS3's cloth
/// files, 17 of Elden Ring's, 2026-12-24): the 2018 classes hold the same fields with the same values in the same
/// places, Elden Ring's program has every operator DS3's files use, and the state names (#01#Default, _Skin,
/// _preAtoS_…) are the same. The new fields all follow from the rest of the file, as they do in Elden Ring's:
/// <list type="bullet">
/// <item>an operator's number is its place in the list, a constraint's its place in its cloth's list;</item>
/// <item>what an operator reads and writes (<see cref="Uses"/>), which Havok 2014 worked out as it ran: the rules
/// here give Elden Ring's own numbers for every operator of its files (checked in <see cref="Differs"/>);</item>
/// <item>the order of a state's operators as a graph; DS3 runs them one after the other, which is a graph of one branch;</item>
/// <item>the simulation settings moved from the cloth's settings into the simulate operator and the cloth.</item>
/// </list>
///
/// A drawn mesh is found by its node: the cloth's buffer of kind 4 named N with number k is the k-th cloth mesh
/// (a mesh with more than one vertex buffer) hung on the model's node N, and has as many vertices (every one of both
/// games' files). Elden Ring keeps such a mesh in three vertex buffers (<see cref="ThreeBuffers"/>) and draws it with
/// the cloth twin of its shader (<see cref="ClothShader"/>).
///
/// Havok classes: DS3's read by Smithbox's HKX2 (MIT), Elden Ring's written by 12AvengerA's HKLib (MIT).
/// </summary>
public static class ClothPort
{
    /// <summary>A mesh a cloth draws: the model node it hangs on, its place among that node's cloth meshes, its vertices.</summary>
    public sealed record Drawn(string Node, int Place, int Vertices);

    /// <summary>What a cloth file holds, for the build's notes.</summary>
    public sealed record Result(byte[] Bytes, int Cloths, int Particles, List<Drawn> Meshes)
    {
        /// <summary>The skeleton the cloth hangs on in a file of its own, which Elden Ring's armour and hair with cloth carry beside it.</summary>
        public byte[] Skeleton { get; init; } = [];
    }

    // Kinds of cloth buffer (hclBufferDefinition.m_type): the simulated mesh, its last positions, a drawn mesh.
    private const int SimBuffer = 1, PreviousBuffer = 2, DrawnBuffer = 4;

    /// <summary>DS3's cloth file as Elden Ring's.</summary>
    /// <param name="mask">The number a mesh is shown and hidden by, from DS3's: a cloth whose name starts with one (#66#_…) runs while it is shown.</param>
    public static Result Convert(HKX2.hkRootLevelContainer ds3, Func<int, int>? mask = null)
    {
        var root = Copy(ds3);
        var cloths = Cloths(root).ToList();
        if (mask is not null)
            foreach (var cloth in cloths)
                cloth.m_name = ChrHair.MaskName(cloth.m_name ?? "", mask);
        var skeleton = new hkRootLevelContainer { m_namedVariants = [.. root.m_namedVariants.Where(v => v.m_variant is hkaAnimationContainer)] };
        lock (AnimPort.HavokLock)
            return new Result(Maps.CollisionPort.Write(root, xml: false), cloths.Count, cloths.Sum(c => c.m_simClothDatas.Sum(s => s!.m_particleDatas.Count)), DrawnBy(root))
            {
                Skeleton = Maps.CollisionPort.Write(skeleton, xml: false),
            };
    }

    /// <summary>
    /// A character's or armour piece's cloth, ready for its converted model: Elden Ring's cloth file and the model's
    /// meshes it draws. Nothing but a note when there is no cloth to move or it can't be carried over whole. Read
    /// from the DS3 model before it is converted: that makes one vertex buffer of the two that tell a cloth mesh.
    /// </summary>
    public static (Result? Cloth, HashSet<int>? Meshes, string? Note) Prepare(byte[]? ds3Hkx, byte[]? ds3Clm2, FLVER2 ds3Model, Func<int, int>? mask = null)
    {
        if (ds3Hkx is null || ds3Clm2 is null)
            return default;
        try
        {
            var cloth = Convert(Maps.CollisionPort.ReadDs3(ds3Hkx), mask);
            var meshes = MeshesOf(ds3Model, cloth.Meshes, out var lost);
            if (lost.Count > 0)
                return (null, null, $"FAIL moving cloth left out: the model lacks {lost.Count} of the {cloth.Meshes.Count} meshes it draws ({string.Join(", ", lost.Take(4).Select(d => $"{d.Node} {d.Place}, {d.Vertices} vertices"))})");
            Lists(ds3Clm2, ds3Model.Meshes.Count);
            return (cloth, meshes, $"moving cloth: {cloth.Cloths} of DS3's cloths, {cloth.Particles} particles, {meshes.Count} meshes");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return (null, null, $"FAIL moving cloth left out: {ex.GetType().Name} {ex.Message}");
        }
    }

    // The two files' places in a character's binder, the same in both games.
    private const int ClothId = 700, ListsId = 1200;

    /// <summary>Adds the cloth's two files to a character's binder, named like its model (cXXXX.flver, cXXXX_c.hkx).</summary>
    public static void AddFiles(BND4 bnd, BinderFile model, Result cloth, byte[] ds3Clm2, FLVER2 flver)
    {
        var stem = model.Name[..^Path.GetExtension(model.Name).Length];
        bnd.Files.Add(new BinderFile(model.Flags, ClothId, stem + "_c.hkx", cloth.Bytes));
        bnd.Files.Add(new BinderFile(model.Flags, ListsId, stem + "_c.clm2", Lists(ds3Clm2, flver.Meshes.Count)));
        bnd.Files.Sort((a, b) => a.ID.CompareTo(b.ID));
    }

    /// <summary>A binder's two cloth files, or nothing for the one it lacks.</summary>
    public static (byte[]? Hkx, byte[]? Clm2) FilesOf(BND4 bnd)
    {
        byte[]? Find(string ending) => bnd.Files.FirstOrDefault(f => ChrPort.IsClothFile(f.Name) && f.Name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))?.Bytes;
        return (Find(".hkx"), Find(".clm2"));
    }

    // Their places in the binder of an armour piece or hair, where Elden Ring has a third: the skeleton, in a binder of
    // its own. Every one of its pieces with cloth has it, no piece without; DS3's have none.
    private const int PartSkeletonId = 400, PartListsId = 700, PartClothId = 900, SkeletonId = 1000000;

    /// <summary>
    /// The cloth's files for an armour piece's or hair's binder. The low-detail copy's have the piece's own name too, without the _L.
    /// </summary>
    /// <param name="folder">The model's folder in the binder's names, with its last backslash.</param>
    /// <param name="tag">The piece, "BD_M_5000".</param>
    public static List<BinderFile> PartFiles(Result cloth, byte[] ds3Clm2, FLVER2 flver, Binder.FileFlags flags, string folder, string tag)
    {
        var skeleton = new BND4 { Version = "07D7R6", Format = Binder.Format.IDs | Binder.Format.Names1 | Binder.Format.Names2 | Binder.Format.Compression, Unicode = true, Extended = 4 };
        skeleton.Files.Add(new BinderFile(flags, SkeletonId, $@"{folder}hkx\Skeleton.hkx", cloth.Skeleton));
        return
        [
            new(flags, PartSkeletonId, $"{folder}{tag}.anibnd", skeleton.Write()),
            new(flags, PartListsId, $"{folder}{tag}_c.clm2", Lists(ds3Clm2, flver.Meshes.Count)),
            new(flags, PartClothId, $"{folder}{tag}_c.hkx", cloth.Bytes),
        ];
    }

    public static IEnumerable<hclClothData> Cloths(hkRootLevelContainer root) =>
        root.m_namedVariants.Select(v => v.m_variant).OfType<hclClothContainer>().SelectMany(c => c.m_clothDatas).OfType<hclClothData>();

    /// <summary>The meshes a cloth file draws, each once (several cloths may share a mesh).</summary>
    public static List<Drawn> DrawnBy(hkRootLevelContainer root) =>
        Cloths(root).SelectMany(c => c.m_bufferDefinitions).OfType<hclBufferDefinition>().Where(b => b.m_type == DrawnBuffer)
            .Select(b => new Drawn(b.m_name ?? "", b.m_subType, (int)b.m_numVertices)).Distinct().ToList();

    public static List<Drawn> DrawnBy(byte[] ds3Hkx) =>
        (Maps.CollisionPort.ReadDs3(ds3Hkx).m_namedVariants ?? []).Select(v => v.m_variant).OfType<Ds3.hclClothContainer>().SelectMany(c => c.m_clothDatas ?? [])
            .SelectMany(c => c.m_bufferDefinitions ?? []).Where(b => b.m_type == DrawnBuffer)
            .Select(b => new Drawn(b.m_name ?? "", b.m_subType, (int)b.m_numVertices)).Distinct().ToList();

    /// <summary>Elden Ring's copy of DS3's cloth file, with what Havok 2018 added filled in.</summary>
    public static hkRootLevelContainer Copy(Ds3.hkRootLevelContainer ds3)
    {
        var root = new HavokUp { After = Fill }.Up<hkRootLevelContainer>(ds3);
        foreach (var variant in root.m_namedVariants.Where(v => v.m_variant is hclClothContainer))
            variant.m_name = "Cloth Container"; // DS3 says hclClothContainer
        foreach (var cloth in Cloths(root))
        {
            for (int i = 0; i < cloth.m_operators.Count; i++)
                cloth.m_operators[i]!.m_operatorID = (uint)i;
            for (int s = 0; s < cloth.m_simClothDatas.Count; s++)
            {
                var sim = cloth.m_simClothDatas[s]!;
                for (int i = 0; i < sim.m_staticConstraintSets.Count; i++)
                    sim.m_staticConstraintSets[i]!.m_constraintId = new hkHandle<uint> { m_value = (uint)i };
                sim.m_simOpIds = cloth.m_operators.OfType<hclSimulateOperator>().Where(o => o.m_simClothIndex == s).Select(o => o.m_operatorID).ToList();
            }
            foreach (var o in cloth.m_operators)
                (o!.m_usedBuffers, o.m_usedTransformSets) = Uses(o, cloth);
            foreach (var state in cloth.m_clothStateDatas)
            {
                // DS3 lists the buffers each state uses as Elden Ring does (the simulation's last positions only in the
                // states that fade it in), but says less of the simulated mesh: read, where Elden Ring says written too.
                foreach (var use in state!.m_operators.SelectMany(i => cloth.m_operators[(int)i]!.m_usedBuffers))
                    if (state.m_usedBuffers.Exists(b => b.m_bufferIndex == use.m_bufferIndex))
                        Add(state.m_usedBuffers, use);
                state.m_dependencyGraph = InOrder(state.m_operators.Count);
            }
        }
        return root;
    }

    /// <summary>The new fields that follow from one object alone.</summary>
    private static void Fill(object ds3, object er)
    {
        switch (ds3, er)
        {
            case (Ds3.hclSimClothData from, hclSimClothData to):
                to.m_pinchDetectionEnabled = from.m_simulationInfo.m_pinchDetectionEnabled;
                to.m_landscapeCollisionEnabled = from.m_simulationInfo.m_landscapeCollisionEnabled;
                to.m_transferMotionEnabled = from.m_simulationInfo.m_transferMotionEnabled;
                to.m_landscapeCollisionData.m_collisionTolerance = from.m_simulationInfo.m_collisionTolerance;
                break;
            case (Ds3.hclCollidable, hclCollidable to):
                to.m_enabled = true;
                break;
            case (Ds3.hclSimulateOperator from, hclSimulateOperator to):
                to.m_simulateOpConfigs =
                [
                    new hclSimulateOperator.Config
                    {
                        m_name = "Default Config",
                        m_constraintExecution = [.. from.m_constraintExecution],
                        m_subSteps = (byte)from.m_subSteps,
                        m_numberOfSolveIterations = (byte)from.m_numberOfSolveIterations,
                        m_useAllInstanceCollidables = true,
                        m_adaptConstraintStiffness = from.m_adaptConstraintStiffness,
                    },
                ];
                break;
        }
    }

    // How an operator uses a part (positions, normals, tangents, bitangents) of a buffer.
    private const byte Read = 1, Write = 2, WriteAll = 2 | 4, ReadFirst = 1 | 8, Simulated = 1 | 2 | 4 | 8;

    /// <summary>What an operator reads and writes, as Elden Ring's files list it.</summary>
    public static (List<hclClothState.BufferAccess> Buffers, List<hclClothState.TransformSetAccess> Bones) Uses(hclOperator op, hclClothData cloth)
    {
        var buffers = new List<hclClothState.BufferAccess>();
        var bones = new List<hclClothState.TransformSetAccess>();
        void Buffer(uint index, byte p, byte n = 0, byte t = 0, byte b = 0, bool triangles = false)
        {
            var use = new hclClothState.BufferAccess { m_bufferIndex = index, m_shadowBufferIndex = index };
            (use.m_bufferUsage.m_perComponentFlags[0], use.m_bufferUsage.m_perComponentFlags[1]) = (p, n);
            (use.m_bufferUsage.m_perComponentFlags[2], use.m_bufferUsage.m_perComponentFlags[3]) = (t, b);
            use.m_bufferUsage.m_trianglesRead = triangles;
            Add(buffers, use);
        }
        void Bones(uint set, IEnumerable<int> used, bool written)
        {
            int count = (int)cloth.m_transformSetDefinitions[(int)set]!.m_numTransforms;
            var marks = Marks(count, used);
            var use = new hclClothState.TransformSetAccess { m_transformSetIndex = set };
            use.m_transformSetUsage.m_perComponentFlags[0] = written ? Write : ReadFirst;
            use.m_transformSetUsage.m_perComponentTransformTrackers =
            [
                new() { m_read = written ? Marks(count, []) : marks, m_readBeforeWrite = written ? Marks(count, []) : Marks(count, used), m_written = written ? marks : Marks(count, []) },
                new() { m_read = Marks(count, []), m_readBeforeWrite = Marks(count, []), m_written = Marks(count, []) },
            ];
            bones.Add(use);
        }
        // No list of bones is all of them (the ropes on Elden Ring's weapons).
        IEnumerable<int> Skinned(uint set, List<ushort> bones) => bones.Count > 0 ? bones.Select(i => (int)i) : Enumerable.Range(0, (int)cloth.m_transformSetDefinitions[(int)set]!.m_numTransforms);
        int Kind(int kind, uint sim) => cloth.m_bufferDefinitions.FindIndex(b => b!.m_type == kind && b.m_subType == sim);
        // The operator's class name says which parts it carries: …PNT is positions, normals and tangents.
        int Parts(string name) => name switch { _ when name.EndsWith("PNTBOperator") => 4, _ when name.EndsWith("PNTOperator") => 3, _ when name.EndsWith("PNOperator") => 2, _ => 1 };
        void Out(uint index, int parts, bool some)
        {
            byte flag = some ? Write : WriteAll;
            Buffer(index, flag, parts > 1 ? flag : (byte)0, parts > 2 ? flag : (byte)0, parts > 3 ? flag : (byte)0);
        }
        switch (op)
        {
            case hclObjectSpaceSkinOperator o:
                Out(o.m_outputBufferIndex, Parts(o.GetType().Name), o.m_objectSpaceDeformer.m_partialWrite);
                Bones(o.m_transformSetIndex, Skinned(o.m_transformSetIndex, o.m_transformSubset), false);
                break;
            case hclBoneSpaceSkinOperator o:
                Out(o.m_outputBufferIndex, Parts(o.GetType().Name), o.m_boneSpaceDeformer.m_partialWrite);
                Bones(o.m_transformSetIndex, Skinned(o.m_transformSetIndex, o.m_transformSubset), false);
                break;
            case hclObjectSpaceMeshMeshDeformOperator o:
                Buffer(o.m_inputBufferIdx, Read, triangles: true);
                Out(o.m_outputBufferIdx, Parts(o.GetType().Name), o.m_objectSpaceDeformer.m_partialWrite);
                break;
            case hclMeshMeshDeformOperator o:
                Buffer(o.m_inputBufferIdx, Read, triangles: true);
                Out(o.m_outputBufferIdx, o.m_deformNormals ? 2 : 1, o.m_partialDeform);
                break;
            case hclCopyVerticesOperator o:
                Buffer(o.m_inputBufferIdx, Read, o.m_copyNormals ? Read : (byte)0);
                Out(o.m_outputBufferIdx, o.m_copyNormals ? 2 : 1, false);
                break;
            case hclGatherAllVerticesOperator o:
                Buffer(o.m_inputBufferIdx, Read, o.m_gatherNormals ? Read : (byte)0);
                Out(o.m_outputBufferIdx, o.m_gatherNormals ? 2 : 1, o.m_partialGather);
                break;
            case hclGatherSomeVerticesOperator o:
                Buffer(o.m_inputBufferIdx, Read, o.m_gatherNormals ? Read : (byte)0);
                Out(o.m_outputBufferIdx, o.m_gatherNormals ? 2 : 1, true);
                break;
            case hclMoveParticlesOperator o:
                Buffer(o.m_refBufferIdx, Read);
                foreach (var kind in new[] { SimBuffer, PreviousBuffer })
                    if (Kind(kind, o.m_simClothIndex) is >= 0 and var moved)
                        Buffer((uint)moved, o.m_vertexParticlePairs.Select(p => p.m_particleIndex).Distinct().Count() >= cloth.m_bufferDefinitions[moved]!.m_numVertices ? WriteAll : Write);
                break;
            case hclSimulateOperator o:
                var sim = cloth.m_simClothDatas[(int)o.m_simClothIndex]!;
                foreach (var set in o.m_simulateOpConfigs.SelectMany(c => c.m_constraintExecution).Where(i => i >= 0).Distinct().Select(i => sim.m_staticConstraintSets[i]))
                    if (set is hclLocalRangeConstraintSet range)
                        Buffer(range.m_referenceMeshBufferIdx, Read, range.m_applyNormalComponent ? Read : (byte)0);
                    else if (set is hclTransitionConstraintSet transition)
                        Buffer(transition.m_referenceMeshBufferIdx, Read);
                Buffer((uint)Kind(SimBuffer, o.m_simClothIndex), Simulated, sim.m_doNormals ? WriteAll : (byte)0);
                if (Kind(PreviousBuffer, o.m_simClothIndex) is >= 0 and var previous)
                    Buffer((uint)previous, Simulated);
                // -1: what the cloth collides with stands still (Pontiff's hair, c6120's ground), or there is nothing.
                if (sim.m_collidableTransformMap.m_transformSetIndex >= 0)
                    Bones((uint)sim.m_collidableTransformMap.m_transformSetIndex, sim.m_collidableTransformMap.m_transformIndices.Select(i => (int)i), false);
                break;
            case hclUpdateAllVertexFramesOperator o:
                Buffer(o.m_bufferIdx, Read, o.m_updateNormals ? (byte)(Read | WriteAll) : Read, o.m_updateTangents ? WriteAll : (byte)0, o.m_updateBiTangents ? WriteAll : (byte)0, o.m_updateNormals);
                break;
            case hclUpdateSomeVertexFramesOperator o:
                Buffer(o.m_bufferIdx, Read, o.m_updateNormals ? (byte)(Read | Write) : Read, o.m_updateTangents ? Write : (byte)0, o.m_updateBiTangents ? Write : (byte)0);
                break;
            case hclSimpleMeshBoneDeformOperator o:
                Buffer(o.m_inputBufferIdx, Read, triangles: true);
                Bones(o.m_outputTransformSetIdx, o.m_triangleBonePairs.Select(p => p.m_boneOffset / 64), true);
                break;
            case hclMeshBoneDeformOperator o:
                Buffer(o.m_inputBufferIdx, Read, triangles: true);
                // The list says where each bone's triangles start, and where the last one's end.
                Bones(o.m_outputTransformSetIdx, Enumerable.Range(0, Math.Max(0, o.m_triangleBoneStartForBone.Count - 1)).Where(i => o.m_triangleBoneStartForBone[i] != o.m_triangleBoneStartForBone[i + 1]), true);
                break;
            case hclInputConvertOperator or hclOutputConvertOperator:
                break;
            default:
                throw new InvalidDataException($"cloth operator {op.GetType().Name} is not known");
        }
        return (buffers, bones);
    }

    private static void Add(List<hclClothState.BufferAccess> all, hclClothState.BufferAccess use)
    {
        if (all.Find(b => b.m_bufferIndex == use.m_bufferIndex) is not { } same)
            all.Add(same = new hclClothState.BufferAccess { m_bufferIndex = use.m_bufferIndex, m_shadowBufferIndex = use.m_shadowBufferIndex });
        for (int i = 0; i < same.m_bufferUsage.m_perComponentFlags.Length; i++)
            same.m_bufferUsage.m_perComponentFlags[i] |= use.m_bufferUsage.m_perComponentFlags[i];
        same.m_bufferUsage.m_trianglesRead |= use.m_bufferUsage.m_trianglesRead;
    }

    private static hkBitField Marks(int count, IEnumerable<int> set)
    {
        var words = new uint[(count + 31) / 32];
        foreach (int i in set)
            words[i / 32] |= 1u << (i % 32);
        return new hkBitField { m_storage = new() { m_words = [.. words], m_numBits = count } };
    }

    /// <summary>A state's operators one after the other: a graph of one branch. None for a state without operators.</summary>
    private static hclStateDependencyGraph InOrder(int operators) => operators == 0 ? new hclStateDependencyGraph() : new hclStateDependencyGraph
    {
        m_branches = [new hclStateDependencyGraph.Branch { m_branchId = 0, m_stateOperatorIndices = Enumerable.Range(0, operators).ToList() }],
        m_rootBranchIds = [0],
        m_children = Enumerable.Range(0, operators).Select(i => i + 1 < operators ? new List<int> { i + 1 } : []).ToList(),
        m_parents = Enumerable.Range(0, operators).Select(i => i > 0 ? new List<int> { i - 1 } : []).ToList(),
    };

    /// <summary>
    /// The meshes of a model that cloths draw, by the rule both games' files keep: a cloth's drawn buffer names a node
    /// of the model, and its number is the mesh's place among the meshes on that node with several vertex buffers.
    /// What a cloth draws that the model doesn't have goes to <paramref name="lost"/>.
    /// </summary>
    public static HashSet<int> MeshesOf(FLVER2 flver, IEnumerable<Drawn> drawn, out List<Drawn> lost)
    {
        var meshes = new HashSet<int>();
        var places = new Dictionary<int, List<int>>();
        for (int i = 0; i < flver.Meshes.Count; i++)
            if (flver.Meshes[i] is { VertexBuffers.Count: > 1 } mesh && mesh.NodeIndex >= 0 && mesh.NodeIndex < flver.Nodes.Count)
            {
                if (!places.TryGetValue(mesh.NodeIndex, out var on))
                    places[mesh.NodeIndex] = on = [];
                on.Add(i);
            }
        lost = [];
        foreach (var one in drawn)
        {
            int mesh = places.Where(p => flver.Nodes[p.Key].Name == one.Node && one.Place >= 0 && one.Place < p.Value.Count).Select(p => p.Value[one.Place])
                .Where(i => flver.Meshes[i].Vertices.Count == one.Vertices).DefaultIfEmpty(-1).First();
            if (mesh < 0)
                lost.Add(one);
            else
                meshes.Add(mesh);
        }
        return meshes;
    }

    /// <summary>
    /// Splits a cloth mesh's one vertex buffer into Elden Ring's three: its position, normal and tangent; the rest,
    /// further tangents first; and the position, normal and tangent once more under the next index, which the cloth
    /// writes over (its drawn buffer is 20 bytes a vertex in both games). DS3 has the first two. Elden Ring's cloth
    /// shaders ask for the bitangent the others do without, zeros in both games' models.
    /// </summary>
    public static int ThreeBuffers(FLVER2 flver, IReadOnlySet<int> meshes)
    {
        var split = new Dictionary<int, int[]>();
        foreach (int index in meshes.Order())
        {
            var mesh = flver.Meshes[index];
            if (mesh.VertexBuffers is not [var one])
                throw new InvalidDataException($"cloth mesh {index} has {mesh.VertexBuffers.Count} vertex buffers, not one");
            var all = flver.BufferLayouts[one.LayoutIndex];
            var extra = all.Where(m => m.Semantic == FLVER.LayoutSemantic.Tangent && m.Index > 0).ToList();
            if (!split.TryGetValue(one.LayoutIndex, out var layouts))
            {
                FLVER.LayoutMember In(int stream, FLVER.LayoutType type, FLVER.LayoutSemantic semantic, int at) => new(type, semantic, at) { Stream = stream };
                FLVER2.BufferLayout Moved(int stream, int at) =>
                [
                    In(stream, FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position, at),
                    In(stream, FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Normal, at),
                    In(stream, FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Tangent, at),
                ];
                var rest = new FLVER2.BufferLayout();
                rest.AddRange(extra.Select(m => In(1, m.Type, m.Semantic, m.Index)));
                rest.Add(In(1, FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.Bitangent, 0));
                rest.AddRange(all.Where(m => m.Semantic is not (FLVER.LayoutSemantic.Position or FLVER.LayoutSemantic.Normal or FLVER.LayoutSemantic.Tangent or FLVER.LayoutSemantic.Bitangent))
                    .Select(m => In(1, m.Type, m.Semantic, m.Index)));
                int first = flver.BufferLayouts.Count;
                flver.BufferLayouts.AddRange([Moved(0, 0), rest, Moved(2, 1)]);
                split[one.LayoutIndex] = layouts = [first, first + 1, first + 2];
            }
            mesh.VertexBuffers = [.. layouts.Select(layout => new FLVER2.VertexBuffer(layout))];
            foreach (var vertex in mesh.Vertices)
            {
                vertex.Positions = [vertex.Positions[0], vertex.Positions[0]];
                vertex.Normals = [vertex.Normals[0], vertex.Normals[0]];
                vertex.NormalWs = [vertex.NormalWs.FirstOrDefault(), vertex.NormalWs.FirstOrDefault()];
                vertex.Tangents = [vertex.Tangents[0], .. vertex.Tangents.Skip(1).Take(extra.Count), vertex.Tangents[0]];
            }
        }
        return meshes.Count;
    }

    /// <summary>The switch a cloth material sets, after g_DiffuseMapColor in all but a few of Elden Ring's.</summary>
    public const string Switch = "GXFT_Cloth";

    /// <summary>
    /// Turns a material into its cloth twin: 943 of Elden Ring's materials have one, the same but for the shader's
    /// name (C[AMSN].spx, C[AMSN]_cloth.spx) and this switch. Every shader the port gives a character has its twin in
    /// the game's shader binder, but for people's brows and beards, which no cloth moves.
    /// </summary>
    public static void ClothShader(MATBIN matbin)
    {
        if (matbin.Params.Exists(p => p.Name == Switch))
            return;
        matbin.ShaderPath = matbin.ShaderPath[..^Path.GetExtension(matbin.ShaderPath).Length] + "_cloth.spx";
        int after = matbin.Params.FindIndex(p => p.Name == "g_DiffuseMapColor");
        matbin.Params.Insert(after < 0 ? matbin.Params.Count : after + 1,
            new MATBIN.Param { Name = Switch, Key = ChrFlow.Key(Switch), Type = MATBIN.ParamType.Bool, Value = true });
    }

    /// <summary>
    /// The cloth's mesh lists (cXXXX_c.clm2: a 40-byte head with the count at 0x14, then 16 bytes a mesh with the place
    /// of its list), one for each mesh of the model: an empty one for each mesh the port added at the end.
    /// </summary>
    public static byte[] Lists(byte[] clm2, int meshes)
    {
        const int Head = 0x28, Entry = 0x10;
        int count = CLM2.Is(clm2) ? BitConverter.ToInt32(clm2, 0x14) : throw new InvalidDataException("the cloth's mesh lists are not a CLM2 file");
        if (count > meshes)
            throw new InvalidDataException($"the cloth lists {count} meshes, the model has {meshes}");
        int end = Head + count * Entry, more = (meshes - count) * Entry;
        byte[] result = [.. clm2.AsSpan(0, end), .. new byte[more], .. clm2.AsSpan(end)];
        BitConverter.GetBytes(meshes).CopyTo(result, 0x14);
        for (int at = Head + 8; at < end; at += Entry)
            if (BitConverter.ToInt32(result, at) is > 0 and var place)
                BitConverter.GetBytes(place + more).CopyTo(result, at);
        return result;
    }

    /// <summary>
    /// Where <see cref="Uses"/> gives another answer than an Elden Ring cloth file itself, as text; empty for every
    /// file read (the rules' proof, run on the game's own files by enemy-diag cloth).
    /// </summary>
    public static List<string> Differs(hkRootLevelContainer er)
    {
        static string Text((List<hclClothState.BufferAccess> Buffers, List<hclClothState.TransformSetAccess> Bones) uses) =>
            string.Join(" ", uses.Buffers.OrderBy(b => b.m_bufferIndex).Select(b => $"{b.m_bufferIndex}/{b.m_shadowBufferIndex}:{string.Join(",", b.m_bufferUsage.m_perComponentFlags)}:{b.m_bufferUsage.m_trianglesRead}"))
            + " bones " + string.Join(" ", uses.Bones.Select(b => $"{b.m_transformSetIndex}:{string.Join(",", b.m_transformSetUsage.m_perComponentFlags)}:"
                + string.Join(";", b.m_transformSetUsage.m_perComponentTransformTrackers.Select(t => string.Join("|", new[] { t.m_read, t.m_readBeforeWrite, t.m_written }.Select(m => $"{m.m_storage.m_numBits}x{string.Join(".", m.m_storage.m_words.Select(w => w.ToString("x")))}"))))));
        return Cloths(er).SelectMany(cloth => cloth.m_operators.OfType<hclOperator>()
            .Select(o => (o, Theirs: Text((o.m_usedBuffers, o.m_usedTransformSets)), Ours: Text(Uses(o, cloth)))))
            .Where(x => x.Theirs != x.Ours).Select(x => $"{x.o.GetType().Name} {x.o.m_name}: Elden Ring {x.Theirs}, by the rules {x.Ours}").ToList();
    }
}
