using System.Numerics;
using HKLib.hk2018;
using SoulsFormats;
using Ds3 = HKX2;

namespace DarkSign.Porter.Maps;

// Offline checks for the objects that move (doors, lifts, levers): models on their nodes, convex collision, moving
// bodies, ObjActParam rows, ObjAct events and their flags.
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> DoorChecks()
    {
        yield return ("doors: a moving object keeps its meshes on their nodes (each part follows its bone) and names a node after the asset", MovingModel);
        yield return ("lifts: a skinned mesh of a moving object (the Undead Settlement tower lift's platform) follows the bone each vertex is weighted to most", SkinnedPlatform);
        yield return ("lifts: DS3's object sound events (128/129/131, type o) become Elden Ring asset sound events (129, type g) on the same dummy polys, held motors end with the event", ObjectSoundEvents);
        yield return ("lifts: each sounding object gets a bank aegGGG_NNN in a sound group no Elden Ring bank uses, and sound IDs GGGNNNkkk", ObjectSoundBanksNamed);
        yield return ("doors: a DS3 convex hull (door leaf, lever) becomes an Elden Ring convex polytope with one plane per face", ConvexHull);
        yield return ("doors: a written convex hull lists its vertices, planes, faces and indices in the patch list (the game resolves only those; 1.0.410 crashed without)", ConvexHullPatches);
        yield return ("doors: every hull's elements follow it closely however many hulls the file holds (a ragdoll's capsules; 1.0.667 crashed in Undead Settlement)", ConvexHullDistances);
        yield return ("lifts: solid blocks inside a DS3 mesh (a lift's platform, a gate's frame) are read and rebuilt as faces, not left out as a placeholder", MeshHulls);
        yield return ("lifts: a hull's faces point outwards, flat points give none, and a large mesh is split into sections whose boxes hold their faces", HullFacesAndSections);
        yield return ("objects: a still object's lone hull (a chair, a bench) becomes a mesh of its faces with Elden Ring's hit-material record and shape keys", StillHullsAsMeshes);
        yield return ("objects: a ball for a collision becomes a hull of its size (a mesh on an object that stands still), and a still capsule keeps its girth", RoundShapes);
        yield return ("doors: bodies named after a moving bone get the door leaf's motion settings; the frame stays put", MovingBodies);
        yield return ("doors: DS3 ObjActParam rows are copied at 70,000,000 + the DS3 ID, keys left for later, prompts Elden Ring lacks replaced", ObjActRows);
        yield return ("doors: a DS3 locked door asks for its ported key; it opens without one only when nobody could get the key", DoorKeyRows);
        yield return ("doors: DS3 ObjAct events are placed for moving objects only, and get their flags when the scripts are converted", ObjActEvents);
        yield return ("objects: what the player does at an object that stays still (the Grand Archives' wax pools) becomes an event in DS3's script, again and again only when a script makes it ready again", StillObjActEvents);
    }

    private static void MovingModel()
    {
        var (port, _) = VisualPort();
        var source = SyntheticObject();
        source.Nodes[0].Name = "o302590";
        var before = source.Meshes[0].Vertices.Select(v => v.Position).ToList();
        var objbnd = new BND4();
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\FDP\data\INTERROOT_win64\obj\o302590\o302590.flver", source.Write()));
        var rename = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["o302590"] = "AEG920_007" };
        var result = ObjectPort.ConvertBinder(objbnd, "o302590", "AEG920_007", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1, rename, out var note);
        Expect(note is null, $"every vertex kept its node ({note})");
        var flver = FLVER2.Read(BND4.Read(result.Binder.Write()).Files.Single().Bytes);
        var mesh = flver.Meshes.Single();
        Expect(mesh.Vertices.Select(v => v.Position).Zip(before).All(p => Vector3.Distance(p.First, p.Second) < 1e-3f), "vertices stay in their node's space (not baked into the model)");
        Expect(mesh.Vertices.All(v => v.NormalWs[0] == 1) && mesh.NodeIndex == 0 && mesh.BoneIndices.Count == 0 && !mesh.UseBoneWeights,
            "each vertex names its node in NormalW on a plain mesh, like Elden Ring's door AEG219_000");
        Expect(flver.Nodes[0].Name == "AEG920_007" && flver.Nodes[1].Name == "arm" && flver.Nodes.Count == 2, "the DS3 root takes the asset name, the other nodes keep theirs");
        Expect(mesh.BoundingBox.Unk.Y > 4f, $"the culling box is where the part rests (centre y {mesh.BoundingBox.Unk.Y:0.0})");

        // A model whose root isn't named after the object gets a node of the asset's name, added last.
        var other = SyntheticObject();
        var objbnd2 = new BND4();
        objbnd2.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\x\o302590.flver", other.Write()));
        var (port2, _) = VisualPort();
        var r2 = ObjectPort.ConvertBinder(objbnd2, "o302590", "AEG920_007", port2, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1, rename, out _);
        var f2 = FLVER2.Read(BND4.Read(r2.Binder.Write()).Files.Single().Bytes);
        Expect(f2.Nodes.Count == 3 && f2.Nodes[0].Name == "root" && f2.Nodes[2].Name == "AEG920_007" && f2.Meshes[0].Vertices.All(v => v.NormalWs[0] == 1),
            "a node named after the asset is added after the others, so no node number changes");

        Expect(ObjectAnims.AnibndName("AEG920_007") == @"N:\GR\data\INTERROOT_win64\asset\aeg\AEG920\AEG920_007\anibnd\AEG920_007.anibnd", "the animation binder's name, as Elden Ring's door has it");
    }

    private static void SkinnedPlatform()
    {
        var (port, _) = VisualPort();
        // A lift: root, a platform bone 4 m up, a counterweight bone 6 m up turned a quarter round Y. The mesh is skinned
        // in model space: the first half of its vertices weighted wholly to the platform, the rest 70/30 to the
        // counterweight and the platform.
        var source = SyntheticObject();
        source.Nodes[0].Name = "o311500";
        source.Nodes[1].Name = "EV1";
        source.Nodes[1].Translation = new Vector3(0, 4, 0);
        source.Nodes.Add(new FLVER.Node { Name = "weight", ParentIndex = 0, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = 1,
            Translation = new Vector3(0, 6, 0), Rotation = new Vector3(0, MathF.PI / 2, 0), Scale = Vector3.One });
        var mesh = source.Meshes[0];
        mesh.UseBoneWeights = true;
        mesh.NodeIndex = 0;
        mesh.BoneIndices = [];
        int half = mesh.Vertices.Count / 2;
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            var v = mesh.Vertices[i];
            v.NormalWs[0] = 0;
            v.BoneIndices = i < half ? new FLVER.VertexBoneIndices { [0] = 1, [1] = 0, [2] = 0, [3] = 0 } : new FLVER.VertexBoneIndices { [0] = 1, [1] = 2, [2] = 0, [3] = 0 };
            v.BoneWeights = i < half ? new FLVER.VertexBoneWeights { [0] = 1 } : new FLVER.VertexBoneWeights { [0] = 0.3f, [1] = 0.7f };
        }
        var modelSpace = mesh.Vertices.Select(v => v.Position).ToList();
        // A skinned DS3 layout carries bone indices and weights after the normal.
        var layout = source.BufferLayouts[mesh.VertexBuffers[0].LayoutIndex];
        layout.Insert(2, new FLVER.LayoutMember(FLVER.LayoutType.UByte4, FLVER.LayoutSemantic.BoneIndices));
        layout.Insert(3, new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.BoneWeights));
        var objbnd = new BND4();
        objbnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 200, @"N:\FDP\data\INTERROOT_win64\obj\o311500\o311500.flver", source.Write()));
        var rename = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["o311500"] = "AEG920_196" };
        var result = ObjectPort.ConvertBinder(objbnd, "o311500", "AEG920_196", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1, rename, out var note);
        Expect(note is not null && note.Contains($"{mesh.Vertices.Count} skinned vertices follow"), $"the report says so ({note})");
        var flver = FLVER2.Read(BND4.Read(result.Binder.Write()).Files.Single().Bytes);
        var m = flver.Meshes.Single();
        Expect(!m.UseBoneWeights && m.NodeIndex == 0 && m.BoneIndices.Count == 0, "a plain mesh, as Elden Ring's door is");
        Expect(m.Vertices.Take(half).All(v => v.NormalWs[0] == 1) && m.Vertices.Skip(half).All(v => v.NormalWs[0] == 2), "each vertex names its heaviest bone");
        // Put back on their nodes in the rest pose, the vertices are where DS3 drew them.
        var world = MapModelPort.WorldTransforms(flver);
        var placed = m.Vertices.Select(v => Vector3.Transform(v.Positions[0], world[v.NormalWs[0]])).ToList();
        Expect(placed.Zip(modelSpace).All(p => Vector3.Distance(p.First, p.Second) < 2e-3f), "in its bone's rest space: drawn in place until the bone moves");
        Expect(m.Vertices.Take(half).All(v => Vector3.Distance(v.Positions[0] + new Vector3(0, 4, 0), modelSpace[m.Vertices.IndexOf(v)]) < 2e-3f), "a platform vertex sits 4 m below its model-space place, in the platform bone's space");

        // A still object keeps drawing a skinned mesh where it rests (no node to follow).
        var still = ObjectPort.ConvertBinder(objbnd, "o311500", "AEG920_196", port, new BND4 { Version = "07D7R6" }, Binder.FileFlags.Flag1);
        var sm = FLVER2.Read(BND4.Read(still.Binder.Write()).Files.Single().Bytes).Meshes.Single();
        Expect(sm.Vertices.All(v => v.NormalWs[0] == 0), "on a still object the skinned mesh stays on the root");
    }

    private static Ds3.hknpConvexPolytopeShape Ds3Box(Vector3 min, Vector3 max)
    {
        var vertices = new List<Vector4>();
        for (int i = 0; i < 8; i++)
            vertices.Add(new Vector4((i & 1) != 0 ? max.X : min.X, (i & 2) != 0 ? max.Y : min.Y, (i & 4) != 0 ? max.Z : min.Z, BitConverter.Int32BitsToSingle(0x3F000000 | i)));
        var planes = new List<Vector4>
        {
            new(1, 0, 0, -max.X), new(-1, 0, 0, min.X), new(0, 1, 0, -max.Y), new(0, -1, 0, min.Y), new(0, 0, 1, -max.Z), new(0, 0, -1, min.Z),
            new(0, 0, 0, 0), new(0, 0, 0, 0), // Havok 2014 pads to a multiple of four
        };
        byte[][] quads = [[1, 3, 7, 5], [0, 4, 6, 2], [2, 6, 7, 3], [0, 1, 5, 4], [4, 5, 7, 6], [0, 2, 3, 1]];
        return new Ds3.hknpConvexPolytopeShape
        {
            m_flags = 451,
            m_numShapeKeyBits = 0,
            m_convexRadius = 0.01f,
            m_vertices = vertices,
            m_planes = planes,
            m_faces = quads.Select((q, i) => new Ds3.hknpConvexPolytopeShapeFace { m_firstIndex = (ushort)(i * 4), m_numIndices = 4, m_minHalfAngle = 128 }).ToList(),
            m_indices = quads.SelectMany(q => q).ToList(),
        };
    }

    // The Undead Settlement lift's DS3 events (o311500.tae, anim 12) and Elden Ring's door sound layout (AEG219_000.tae).
    private static void ObjectSoundEvents()
    {
        static byte[] Ints(params int[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
        var door = new byte[32];
        Ints(14, 900010000, -1, -1).CopyTo(door, 0);
        door[19] = 1;                       // UseChrSoundEmitter
        BitConverter.GetBytes(1).CopyTo(door, 20);
        var anim = new TAE.Animation(12, new TAE.Animation.AnimMiniHeader.Standard(), "a000_000012.hkt");
        void Add(float start, float end, int type, params int[] values) => anim.Events.Add(new TAE.Event(start, end, type, 0, Ints(values), false));
        Add(0.033f, 0.133f, 131, 3, 9009010, 120, 0);          // the start clunk, once
        Add(0.467f, 10.8f, 129, 3, 311500001, 120, 1, 0, 0);   // the motor, held for the ride
        Add(6.867f, 6.967f, 129, 3, 350002002, 120, -1, 0, 0); // a short 129: plays out
        Add(1f, 1.1f, 128, 3, 9009016, 0, 0);                  // centre of the object
        Add(2f, 2.1f, 129, 1, 1234, 120, 0, 0, 0);             // a character sound: not an object's
        Add(0.4f, 0.8f, 96, 800120, 800, -1, 65792);           // an effect: not a sound
        var ds3 = new TAE { BigEndian = false, Animations = [anim] };

        var played = ObjectSounds.Ds3Sounds(ds3);
        Expect(played.SequenceEqual([9009010, 9009016, 311500001, 350002002]), $"the object's sounds, type o only ({string.Join(" ", played)})");
        var ids = played.Take(3).Select((id, n) => (id, n)).ToDictionary(x => x.id, x => ObjectSounds.SoundId(990196, x.n));
        var (events, dropped) = ObjectSounds.Events(anim, false, (door, 7), ids);
        Expect(events.Count == 3 && dropped == 1, $"three events, the one without an ID left out ({events.Count}, {dropped})");
        Expect(events.All(e => e.Type == 129 && e.Unk04 == 7 && e.Group?.GroupType == 129), "Wwise_PlaySound_BySlot, in a 129 group, as the door's");
        int I(TAE.Event e, int at) => BitConverter.ToInt32(e.GetParameterBytes(false), at);
        var clunk = events.Single(e => I(e, 4) == 990196000);
        var motor = events.Single(e => I(e, 4) == 990196002);
        var centre = events.Single(e => I(e, 4) == 990196001);
        Expect(events.All(e => I(e, 0) == ObjectSounds.AssetKind), "sound type 14 (g), as Elden Ring's assets play theirs");
        Expect(I(clunk, 8) == 120 && I(motor, 8) == 120 && I(centre, 8) == -1, "the DS3 dummy poly; the centre event has none");
        Expect(events.All(e => I(e, 12) == -1 && BitConverter.ToInt16(e.GetParameterBytes(false), 16) == 0), "no slot, no state");
        Expect(motor.GetParameterBytes(false)[18] == 1 && clunk.GetParameterBytes(false)[18] == 0 && centre.GetParameterBytes(false)[18] == 0,
            "the held motor ends with its event (PlaybackBehaviorType 1, as the lift AEG219_020's motor); the clunks play out");
        Expect(events.All(e => e.GetParameterBytes(false)[19] == 1 && I(e, 20) == 1 && e.GetParameterBytes(false).Length == 32), "the rest of the door's layout kept");
        Expect(motor.StartTime == 0.467f && motor.EndTime == 10.8f, "DS3's timing kept");
        Expect(ObjectSounds.Layout(new TAE { Animations = [new TAE.Animation(0, new TAE.Animation.AnimMiniHeader.Standard(), "a") { Events = { new TAE.Event(0, 0.1f, 129, 3, door, false) } }] })
            is { Unk04: 3 } layout && layout.Bytes.SequenceEqual(door), "the layout is the template's 129");
    }

    private static void ObjectSoundBanksNamed()
    {
        Expect(ObjectSounds.BankName(990196) == "aeg990_196" && ObjectSounds.BankOf(990, 196) == 990196 && ObjectSounds.BankOf(990, 1007) == 991007,
            "aegGGG_NNN after the asset's number, in the sound groups");
        Expect(ObjectSounds.SoundId(990196, 2) == 990196002 && ObjectSounds.ErName(990196002) == "g990196002" && ObjectSounds.Ds3Name(9009010) == "o009009010",
            "g sounds GGGNNNkkk, DS3's oNNNNNNNNN");
        // Elden Ring's lift bank is aeg920_001 (bank ID 1608839793 in its sound index, read on Devin's PC).
        Expect(FxSoundExplore.Fnv1("aeg920_001") == 1608839793u && FxSoundExplore.Fnv1("aeg900_010") == 2798611113u, "bank IDs are FNV-1 of the bank names");
        var taken = new HashSet<uint> { FxSoundExplore.Fnv1("aeg990_005") };
        Expect(ObjectSounds.SoundGroup(null, 1) == 990 && ObjectSounds.SoundGroup(_ => false, 1) == 990 && ObjectSounds.SoundGroup(_ => false, 2) == 989,
            "group 990 down when nothing is listed (two groups: 989-990)");
        Expect(ObjectSounds.SoundGroup(taken.Contains, 1) == 989 && ObjectSounds.SoundGroup(taken.Contains, 2) == 988, "a group with any Elden Ring bank is skipped");
    }

    private static void ConvexHull()
    {
        var er = CollisionPort.ConvertConvex(Ds3Box(new Vector3(0, 0, -0.05f), new Vector3(1.2f, 2.2f, 0.05f)));
        Expect(er.m_type == hknpShapeType.Enum.CONVEX_POLYTOPE && er.m_dispatchType == hknpCollisionDispatchType.Enum.CONVEX, "a convex polytope, dispatched as convex");
        Expect(er.m_vertices.Count == 8 && er.m_faces.Count == 6 && er.m_planes.Count == 6 && er.m_indices.Count == 24, "vertices, faces and indices kept; the padding planes dropped");
        Expect(er.m_vertices.Select((v, i) => BitConverter.SingleToInt32Bits(v.W) == (0x3F000000 | i)).All(x => x), "each vertex carries its number in W");
        Expect(er.m_flags.HasFlag(hknpShape.FlagsEnum.IS_CONVEX_POLYTOPE_SHAPE) && er.m_flags.HasFlag(hknpShape.FlagsEnum.IS_SDF_EDGE_COLLISION_ENABLED)
               && er.m_flags.HasFlag(hknpShape.FlagsEnum.USE_SMALL_FACE_INDICES), $"DS3's flags plus SDF edge collision ({er.m_flags})");
        Expect(er.m_maxAllowedPenetration is > 0.015f and < 0.025f, $"penetration from the thinnest side: 40% of 5 cm ({er.m_maxAllowedPenetration})");
        var thin = new Ds3.hknpConvexPolytopeShape { m_vertices = [new(0, 0, 0, 0.5f)], m_planes = [], m_faces = [], m_indices = [] };
        bool threw = false;
        try { CollisionPort.ConvertConvex(thin); }
        catch (InvalidDataException) { threw = true; }
        Expect(threw, "a hull with too few vertices or faces is refused (the file then fails, not the game)");
    }

    private static void ConvexHullPatches()
    {
        Expect(Havok.HavokRelArrays.Installed, $"HKLib's array writer is hooked ({Havok.HavokRelArrays.Failure})");
        var hull = CollisionPort.ConvertConvex(Ds3Box(new Vector3(0, 0, -0.05f), new Vector3(1.2f, 2.2f, 0.05f)));
        var system = new hknpPhysicsSystemData();
        // Two bodies share the hull: it is written once, so its four arrays are four patches, not eight.
        system.m_bodyCinfos.Add(new hknpPhysicsSystemData.bodyCinfoWithAttachment { m_name = "AEG920_007", m_shape = hull, m_motionPropertiesId = 0xFFFF });
        system.m_bodyCinfos.Add(new hknpPhysicsSystemData.bodyCinfoWithAttachment { m_name = "AEG920_007_01", m_shape = hull, m_motionPropertiesId = 0xFFFF });
        var scene = new hknpPhysicsSceneData();
        scene.m_systemDatas.Add(system);
        var root = new hkRootLevelContainer();
        root.m_namedVariants.Add(new hkRootLevelContainer.NamedVariant { m_name = "Physics Scene Data", m_className = "hknpPhysicsSceneData", m_variant = scene });
        byte[] bytes;
        lock (AnimPort.HavokLock)
            bytes = CollisionPort.Write(root, xml: false);
        Expect(CollisionPort.RelArrayFields(root) == 4, $"one hull, four arrays ({CollisionPort.RelArrayFields(root)})");
        var problems = Havok.HavokRelArrays.Check(bytes, 4);
        Expect(problems.Count == 0, string.Join("; ", problems));
        var counts = Havok.HavokRelArrays.Fields(bytes).Select(f => f.Count).Order().ToList();
        Expect(counts.SequenceEqual([6, 6, 8, 24]), $"each patch names the item with that array's elements ({string.Join(", ", counts)})");
        // The other direction: a file whose patch list misses the hull's arrays is reported (what 1.0.410 wrote).
        Expect(Havok.HavokRelArrays.Check(bytes, 5).Count > 0, "a missing hkRelArray patch is reported");
    }

    /// <summary>
    /// Many hulls in one file (a ragdoll's capsules, 1.0.667): each hull's elements are written right behind it, not
    /// after every other hull, so none is further than the u16 the game stores (Undead Settlement and the Catacombs
    /// crashed at +0x188434b with ported hit shapes whose elements were 40+ KB away).
    /// </summary>
    private static void ConvexHullDistances()
    {
        var system = new hknpPhysicsSystemData();
        for (int i = 0; i < 600; i++)
            system.m_bodyCinfos.Add(new hknpPhysicsSystemData.bodyCinfoWithAttachment
            {
                m_name = $"Body{i}", m_motionPropertiesId = 0xFFFF,
                m_shape = CollisionPort.ConvertConvex(Ds3Box(new Vector3(0, 0, -0.05f - i * 0.001f), new Vector3(1.2f, 2.2f, 0.05f))),
            });
        var scene = new hknpPhysicsSceneData();
        scene.m_systemDatas.Add(system);
        var root = new hkRootLevelContainer();
        root.m_namedVariants.Add(new hkRootLevelContainer.NamedVariant { m_name = "Physics Scene Data", m_className = "hknpPhysicsSceneData", m_variant = scene });
        byte[] bytes;
        lock (AnimPort.HavokLock)
            bytes = CollisionPort.Write(root, xml: false);
        var fields = Havok.HavokRelArrays.Fields(bytes);
        var problems = Havok.HavokRelArrays.Check(bytes, CollisionPort.RelArrayFields(root));
        long far = fields.Select(f => f.Distance).DefaultIfEmpty().Max();
        Expect(problems.Count == 0 && fields.Count == 2400 && far < 1024, $"{fields.Count} patches, furthest {far} bytes; {string.Join("; ", problems.Take(2))}");
    }

    /// <summary>
    /// The frame of DS3's gate o400340 as its collision file holds it (read 2026-11-19): one section, no packed
    /// vertices, three hull primitives whose records sit in the shared-vertex index list. A lift's platform is stored
    /// the same way.
    /// </summary>
    internal static Ds3.hknpCompressedMeshShape Ds3HullMesh()
    {
        var domain = new Ds3.hkAabb { m_min = new Vector4(-1.04f, 0, -0.1f, 1), m_max = new Vector4(1.04f, 2.94f, 0.1f, 1) };
        Ds3.hkcdStaticTreeCodec3Axis4 Node(byte x, byte y, byte z, byte data) => new() { m_xyz_0 = x, m_xyz_1 = y, m_xyz_2 = z, m_data = data };
        Ds3.hkcdStaticMeshTreeBasePrimitive Hull(byte a, byte b) => new() { m_indices_0 = a, m_indices_1 = b, m_indices_2 = b, m_indices_3 = b };
        var section = new Ds3.hkcdStaticMeshTreeBaseSection
        {
            m_codecParms_0 = float.MaxValue, m_codecParms_1 = float.MaxValue, m_codecParms_2 = float.MaxValue,
            m_codecParms_3 = float.NegativeInfinity, m_codecParms_4 = float.NegativeInfinity, m_codecParms_5 = float.NegativeInfinity,
            m_firstPackedVertex = 0,
            m_sharedVertices = new Ds3.hkcdStaticMeshTreeBaseSectionSharedVertices { m_data = 0 },
            m_primitives = new Ds3.hkcdStaticMeshTreeBaseSectionPrimitives { m_data = 3 },
            m_dataRuns = new Ds3.hkcdStaticMeshTreeBaseSectionDataRuns { m_data = 1 },
            m_numPackedVertices = 0, m_numSharedIndices = 9, m_flags = 1,
            m_domain = domain,
            m_nodes = [Node(0x00, 0x00, 0x00, 3), Node(0x0D, 0x07, 0x00, 4), Node(0x00, 0x00, 0x00, 3), Node(0x00, 0xD0, 0x00, 2), Node(0xD0, 0x07, 0x00, 0)],
        };
        var tree = new Ds3.hknpCompressedMeshShapeTree
        {
            m_domain = domain,
            m_nodes = [new Ds3.hkcdStaticTreeCodec3Axis5()],
            m_numPrimitiveKeys = 3, m_bitsPerKey = 3, m_maxKeyValue = 4,
            m_sections = [section],
            m_primitives = [Hull(6, 4), Hull(3, 3), Hull(0, 1)],
            m_sharedVerticesIndex = [2130, 0, 15396, 2130, 4, 15396, 2130, 8, 15396],
            m_packedVertices = [],
            m_sharedVertices =
            [
                0xF33DE62AF3004E2A, 0x0CFDE62AF33DE027, 0x0CC04E2A0CFDE027, 0xF30048270CC04827,
                0xF33F1FF5F30447F5, 0x0CFF1FF5F33F180A, 0x0CC447F50CFF180A, 0xF304400A0CC4400A,
                0xF33DE7D8F3004FD8, 0x0CFDE7D8F33DE16A, 0x0CC04FD80CFDE16A, 0xF300496A0CC0496A,
            ],
            m_primitiveDataRuns = [new Ds3.hknpCompressedMeshShapeTreeDataRun { m_value = new Ds3.hknpCompressedMeshShapeTreeDataRunData { m_data = 0xFFFF }, m_index = 0, m_count = 3 }],
        };
        return new Ds3.hknpCompressedMeshShape
        {
            m_flags = 516, m_numShapeKeyBits = 3, m_dispatchType = Ds3.Enum.COMPOSITE, m_shapeTagCodecInfo = 0xFFFFFFFF,
            m_data = new Ds3.hknpCompressedMeshShapeData { m_meshTree = tree, m_simdTree = new Ds3.hkcdSimdTree { m_nodes = [new Ds3.hkcdSimdTreeNode(), new Ds3.hkcdSimdTreeNode()] } },
        };
    }

    private static void MeshHulls()
    {
        var mesh = Ds3HullMesh();
        Expect(CollisionHulls.HasHulls(mesh.m_data.m_meshTree), "primitives whose last three indices are equal are hulls");
        bool threw = false;
        try { CollisionPort.DecodeDs3(mesh.m_data.m_meshTree); }
        catch (ArgumentOutOfRangeException) { threw = true; }
        Expect(threw, "read as triangles they point past the section's vertices (why the body was left out through 1.0.47x)");

        var ds3 = new Ds3.hkRootLevelContainer
        {
            m_namedVariants =
            [
                new Ds3.hkRootLevelContainerNamedVariant
                {
                    m_name = "Physics Scene Data", m_className = "hknpPhysicsSceneData",
                    m_variant = new Ds3.hknpPhysicsSceneData
                    {
                        m_systemDatas =
                        [
                            new Ds3.hknpPhysicsSystemData
                            {
                                m_name = "Default Physics System Data", m_materials = [], m_motionProperties = [],
                                m_bodyCinfos = [new Ds3.hknpBodyCinfo { m_shape = mesh, m_name = "ev", m_motionId = 0x7FFFFFFF, m_qualityId = 255, m_flags = 1, m_orientation = Quaternion.Identity }],
                            },
                        ],
                    },
                },
            ],
        };
        var notes = new List<string>();
        Expect(CollisionHulls.Expand(ds3, notes) == 3 && notes.Single().Contains("3 solid blocks") && notes[0].Contains("18 faces"), string.Join("; ", notes));
        var tree = mesh.m_data.m_meshTree;
        Expect(!CollisionHulls.HasHulls(tree) && tree.m_primitives.Count == 18 && tree.m_primitives.All(p => p.m_indices_2 != p.m_indices_3), "three boxes: 18 quads, no hull left");
        Expect(tree.m_numPrimitiveKeys == 36 && tree.m_maxKeyValue == 35 && tree.m_bitsPerKey == 6 && mesh.m_numShapeKeyBits == 6, $"shape keys as DS3's own quad meshes count them ({tree.m_numPrimitiveKeys} keys, max {tree.m_maxKeyValue}, {tree.m_bitsPerKey} bits)");
        Expect(mesh.m_flags == 4 && mesh.m_data.m_simdTree.m_nodes.Count == 0 && mesh.m_quadIsFlat.m_storage.m_numBits == 18 && mesh.m_triangleIsInterior.m_storage.m_numBits == 36,
            "the shape's flags and bit fields are a triangle mesh's; the old tree's SIMD nodes are gone");
        Expect(CollisionHulls.Check(tree) is null, CollisionHulls.Check(tree) ?? "");
        var section = tree.m_sections.Single();
        Expect(section.m_numPackedVertices == 24 && (section.m_sharedVertices.m_data & 0xFF) == 24 && section.m_nodes.Count == 35 && tree.m_nodes.Count == 1 && section.m_leafIndex == 0,
            "one section: 24 packed vertices, a leaf per quad");

        var triangles = CollisionPort.DecodeDs3(tree);
        Expect(triangles.Count == 36, $"36 triangles ({triangles.Count})");
        // The gate's two posts and its lintel: 1.03 m either side of the middle, the door (0.62 m either side) between.
        int Count(Func<Vector3, bool> inside) => triangles.Count(t => inside(t.A) && inside(t.B) && inside(t.C));
        int left = Count(v => v.X is > -1.04f and < -0.62f && v.Y < 2.25f), right = Count(v => v.X is > 0.59f and < 1.04f && v.Y < 2.25f), lintel = Count(v => v.Y is > 2.24f and < 2.94f);
        Expect(left == 12 && right == 12 && lintel == 12, $"two posts and a lintel, 12 triangles each ({left}, {right}, {lintel})");
        Expect(triangles.All(t => MathF.Abs(t.A.Z) is > 0.085f and < 0.1f), "9 cm either side of the gate's plane");

        // As Elden Ring's: the same triangles, on a body that moves with the bone it is named after.
        var er = CollisionPort.Convert(ds3, ErCollisionTemplate.Default, keepSimdTree: false, notes);
        var after = CollisionPort.Decode(er).Single();
        Expect(after.Name == "ev" && after.Triangles.Count == 36 && after.Triangles.Zip(triangles).All(p => Vector3.Distance(p.First.A, p.Second.A) < 1e-4f && Vector3.Distance(p.First.C, p.Second.C) < 1e-4f),
            "the converted body holds the same triangles");
        int moving = ObjectAnims.MovingBodies(er, new HashSet<string>(["ev"], StringComparer.OrdinalIgnoreCase), new Dictionary<string, string>(), null, notes);
        var body = CollisionPort.Bodies(er).Single();
        Expect(moving == 1 && body.m_motionType == 1 && body.m_shape is HKLib.hk2018.hknpCompressedMeshShape, "the platform follows its bone");

        // A hull record that points past the lists leaves the body as it was, with a note (DropBroken then decides).
        var broken = Ds3HullMesh();
        broken.m_data.m_meshTree.m_sharedVerticesIndex[1] = 11;
        ((Ds3.hknpPhysicsSceneData)ds3.m_namedVariants[0].m_variant).m_systemDatas[0].m_bodyCinfos[0].m_shape = broken;
        notes.Clear();
        Expect(CollisionHulls.Expand(ds3, notes) == 0 && notes.Single().Contains("can't be read") && CollisionHulls.HasHulls(broken.m_data.m_meshTree), string.Join("; ", notes));

        // Solids that are no hulls: one with a record of two numbers (o001050, 334 placed) stands in as its leaf's box, and
        // two corners with a radius are a capsule when that fills the box.
        var other = Ds3HullMesh();
        var tree2 = other.m_data.m_meshTree;
        tree2.m_sharedVerticesIndex.RemoveAt(8);
        var (min, max) = CollisionHulls.LeafBoxes(tree2.m_sections[0])[2];
        float r = (max.Z - min.Z) / 2;
        uint End(Vector3 v)
        {
            var at = (v - min) / (max - min) * new Vector3(2047, 2047, 1023);
            return (uint)at.X | (uint)at.Y << 11 | (uint)at.Z << 22;
        }
        tree2.m_sharedVerticesIndex[0] = 2 << 8 | 0x52;
        tree2.m_sharedVerticesIndex[2] = (ushort)(BitConverter.SingleToInt32Bits(r) >> 16);
        tree2.m_sharedVertices[0] = (ulong)End(max - new Vector3(r)) << 32 | End(min + new Vector3(r));
        ((Ds3.hknpPhysicsSceneData)ds3.m_namedVariants[0].m_variant).m_systemDatas[0].m_bodyCinfos[0].m_shape = other;
        notes.Clear();
        Expect(CollisionHulls.Expand(ds3, notes) == 3 && notes.Single() is var said && said.Contains("a capsule of radius 0.1 m") && said.Contains("a solid of an unknown kind (record 0852 0008 at 6 of 8, 12 corners) stands in as its box"), string.Join("; ", notes));
        var solids = CollisionPort.DecodeDs3(other.m_data.m_meshTree).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
        var whole = CollisionHulls.LeafBoxes(Ds3HullMesh().m_data.m_meshTree.m_sections[0])[0];
        Expect(Vector3.Distance(solids.MinBy(v => Vector3.Distance(v, whole.Min)), whole.Min) < 0.01f
               && Vector3.Distance(solids.MinBy(v => Vector3.Distance(v, whole.Max)), whole.Max) < 0.01f, "the box is the leaf's own");
        Expect(solids.All(v => Vector3.Distance(v, min) > 0.05f && Vector3.Distance(v, max) > 0.05f) && solids.Any(v => MathF.Abs(v.Y - max.Y) < 0.02f), "the capsule is round where its box has corners");
    }

    private static void RoundShapes()
    {
        // A ball for a collision (o302552 and nine others): a hull of its size, a mesh when the object stands still.
        Ds3.hkRootLevelContainer With(params Ds3.hknpBodyCinfo[] bodies) => new()
        {
            m_namedVariants =
            [
                new Ds3.hkRootLevelContainerNamedVariant
                {
                    m_name = "Physics Scene Data", m_className = "hknpPhysicsSceneData",
                    m_variant = new Ds3.hknpPhysicsSceneData
                    {
                        m_systemDatas = [new Ds3.hknpPhysicsSystemData { m_name = "Default Physics System Data", m_materials = [], m_motionProperties = [], m_bodyCinfos = [.. bodies] }],
                    },
                },
            ],
        };
        var middle = new Vector3(0.2f, 0.7f, -0.1f);
        Ds3.hknpBodyCinfo Ball() => new() { m_shape = new Ds3.hknpSphereShape { m_vertices = [.. Enumerable.Repeat(new Vector4(middle, 0.5f), 4)], m_convexRadius = 0.7f }, m_name = "ball", m_motionId = 0x7FFFFFFF, m_qualityId = 255, m_flags = 1, m_orientation = Quaternion.Identity };
        var ds3 = With(Ball());
        var notes = new List<string>();
        Expect(CollisionHulls.RoundAsHull(ds3, still: false, notes) == 1, string.Join("; ", notes));
        var er = CollisionPort.Convert(ds3, ErCollisionTemplate.Default, keepSimdTree: false, notes);
        var hull = CollisionPort.Bodies(er).Single().m_shape as HKLib.hk2018.hknpConvexPolytopeShape;
        Expect(hull is { m_vertices.Count: 42, m_faces.Count: 80, m_planes.Count: 80 }, $"a ball that moves is a hull of 80 faces ({hull?.m_faces.Count}): " + string.Join("; ", notes));
        if (hull is null)
            return;
        var reach = hull.m_planes.Select(p => -p.W - Vector3.Dot(new Vector3(p.X, p.Y, p.Z), middle) + hull.m_convexRadius).ToList();
        Expect(reach.Min() > 0.65f && hull.m_vertices.Max(v => Vector3.Distance(new(v.X, v.Y, v.Z), middle)) + hull.m_convexRadius < 0.75f, $"as big as the ball, 0.7 m ({reach.Min()})");

        ds3 = With(Ball(), new Ds3.hknpBodyCinfo
        {
            m_shape = new Ds3.hknpCapsuleShape
            {
                m_a = new(0, 0.3f, 0, 0), m_b = new(0, 1.7f, 0, 0), m_convexRadius = 0.29f,
                m_vertices = [.. new[] { 0.29f, 1.71f }.SelectMany(y => new[] { -0.01f, 0.01f }.SelectMany(x => new[] { -0.01f, 0.01f }.Select(z => new Vector4(x, y, z, 0))))],
                m_planes = [], m_faces = [], m_indices = [],
            },
            m_name = "post", m_motionId = 0x7FFFFFFF, m_qualityId = 255, m_flags = 1, m_orientation = Quaternion.Identity,
        });
        notes.Clear();
        Expect(CollisionHulls.RoundAsHull(ds3, still: true, notes) == 2 && CollisionHulls.ConvexAsMesh(ds3, notes) == 2, string.Join("; ", notes));
        var bodies = ((Ds3.hknpPhysicsSceneData)ds3.m_namedVariants[0].m_variant).m_systemDatas[0].m_bodyCinfos;
        List<Vector3> Corners(int k) => CollisionPort.DecodeDs3(((Ds3.hknpCompressedMeshShape)bodies[k].m_shape).m_data.m_meshTree).SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
        var post = Corners(1);
        Expect(Corners(0).Count == 240 && Corners(0).All(v => Vector3.Distance(v, middle) is > 0.65f and < 0.75f), $"a still ball is a mesh of 80 triangles on it ({Corners(0).Count})");
        Expect(post.Max(v => v.Y) is > 1.95f and < 2.05f && post.Min(v => v.Y) is > -0.05f and < 0.05f && post.Max(v => new Vector2(v.X, v.Z).Length()) is > 0.27f and < 0.33f,
            $"a still capsule keeps its height and girth ({post.Min(v => v.Y)}..{post.Max(v => v.Y)}, {post.Max(v => new Vector2(v.X, v.Z).Length())})");
    }

    private static void StillHullsAsMeshes()
    {
        // A still chair's collision, a lone hull (Cathedral of the Deep, 1.0.913: Devin walked through them), becomes
        // a mesh of its faces, as Elden Ring's still assets are; the hit-material record and shape keys as theirs.
        var body = new Ds3.hknpBodyCinfo { m_shape = Ds3Box(new Vector3(-0.4f, 0, -0.4f), new Vector3(0.4f, 1.1f, 0.4f)), m_name = "o350004", m_motionId = 0x7FFFFFFF, m_qualityId = 255, m_flags = 1, m_orientation = Quaternion.Identity };
        var flat = new Ds3.hknpBodyCinfo { m_shape = new Ds3.hknpConvexPolytopeShape { m_vertices = [new(0, 0, 0, 0), new(1, 0, 0, 0), new(1, 0, 1, 0), new(0, 0, 1, 0)], m_planes = [], m_faces = [], m_indices = [] }, m_name = "flat", m_orientation = Quaternion.Identity };
        var ds3 = new Ds3.hkRootLevelContainer
        {
            m_namedVariants =
            [
                new Ds3.hkRootLevelContainerNamedVariant
                {
                    m_name = "Physics Scene Data", m_className = "hknpPhysicsSceneData",
                    m_variant = new Ds3.hknpPhysicsSceneData
                    {
                        m_systemDatas = [new Ds3.hknpPhysicsSystemData { m_name = "Default Physics System Data", m_materials = [], m_motionProperties = [], m_bodyCinfos = [body, flat] }],
                    },
                },
            ],
        };
        var notes = new List<string>();
        Expect(CollisionHulls.ConvexAsMesh(ds3, notes) == 1 && flat.m_shape is Ds3.hknpConvexPolytopeShape && notes.Any(n => n.Contains("no volume")), string.Join("; ", notes));
        var mesh = body.m_shape as Ds3.fsnpCustomParamCompressedMeshShape;
        Expect(mesh is not null, "the chair's hull is a mesh now");
        if (mesh is null)
            return;
        var tree = mesh.m_data.m_meshTree;
        Expect(CollisionHulls.Check(tree) is null && tree.m_primitives.Count == 6 && mesh.m_flags == 4, "a box: six quads in a checked tree, flagged a triangle mesh");
        Expect(mesh.m_pParam.m_version == 0x100000 && mesh.m_pParam.m_primitiveDataArray.Single().m_materialNameData == CollisionHulls.HullMeshMaterial
            && mesh.m_pParam.m_triangleDataArray.Count == 12 && mesh.m_pParam.m_triangleDataArray.Select((t, i) => t.m_triangleDataIndex == i && t.m_primitiveDataIndex == 0).All(x => x),
            "one hit material, one triangle record per triangle naming it");
        int rest = 32 - tree.m_bitsPerKey;
        uint low = (1u << rest) - 1;
        var keys = mesh.m_triangleIndexToShapeKey;
        Expect(keys.Count == 12 && keys[0] == low && keys[1] == ((1u << rest) | low) && keys[2] == ((2u << rest) | low),
            $"each triangle's key in the top {tree.m_bitsPerKey} bits, the rest set, as Elden Ring's (0x{keys[0]:X8}, 0x{keys[1]:X8}, 0x{keys[2]:X8})");
        Expect(tree.m_primitiveDataRuns.All(r => r.m_value.m_data == 0), "every primitive names the one record");
        Expect(mesh.m_shapeTagCodecInfo == CollisionPort.NoShapeTagPalette,
            $"the mesh names no shape-tag palette (0x{mesh.m_shapeTagCodecInfo:X8}; 0 crashed 1.0.1023 at eldenring.exe+0xC783A3)");
        var triangles = CollisionPort.DecodeDs3(tree);
        Expect(triangles.Count == 12 && triangles.All(t => new[] { t.A, t.B, t.C }.All(v => MathF.Abs(MathF.Abs(v.X) - 0.4f) < 0.01f && MathF.Abs(MathF.Abs(v.Z) - 0.4f) < 0.01f)),
            $"12 triangles on the box's corners ({triangles.Count})");

        // As Elden Ring's: a still compressed mesh with the hit material.
        ((Ds3.hknpPhysicsSceneData)ds3.m_namedVariants[0].m_variant).m_systemDatas[0].m_bodyCinfos.Remove(flat);
        var er = CollisionPort.Convert(ds3, ErCollisionTemplate.Default, keepSimdTree: false, notes);
        var erBody = CollisionPort.Bodies(er).First(b => b.m_name == "o350004");
        Expect(erBody.m_shape is HKLib.hk2018.fsnpCustomParamCompressedMeshShape { m_pParam.m_triangleDataArray.Count: 12, m_triangleIndexToShapeKey.Count: 12, m_shapeTagCodecInfo: CollisionPort.NoShapeTagPalette } && erBody.m_motionType == 0,
            "a still mesh body with its 12 triangle records and keys, naming no shape-tag palette");
        Expect(CollisionPort.Decode(er).Single(b => b.Name == "o350004").Triangles.Count == 12, "the converted body holds the 12 triangles");
    }

    private static void HullFacesAndSections()
    {
        static bool Outwards(CollisionHulls.Primitive p, Vector3 middle) =>
            Vector3.Dot(Vector3.Cross(p.Corners[1] - p.Corners[0], p.Corners[2] - p.Corners[0]), p.Corners[0] - middle) > 0;
        var tetra = CollisionHulls.HullFaces([new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)]);
        Expect(tetra.Count == 4 && tetra.All(p => p.Corners.Length == 3 && Outwards(p, new Vector3(0.25f))), "a tetrahedron: four triangles facing out");
        // A box with a point inside, one on an edge and one repeated: still six quads.
        var corners = Enumerable.Range(0, 8).Select(i => new Vector3((i & 1) * 2, ((i >> 1) & 1) * 3, (i >> 2) & 1)).ToList();
        var box = CollisionHulls.HullFaces([.. corners, new(1, 1, 0.5f), new(1, 0, 0), corners[3]]);
        Expect(box.Count == 6 && box.All(p => p.Corners.Length == 4 && Outwards(p, new Vector3(1, 1.5f, 0.5f))), $"a box: six quads facing out ({box.Count})");
        Expect(CollisionHulls.HullFaces([new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0), new(0.5f, 0.5f, 0)]).Count == 0, "points in one plane have no volume: no faces");
        // A prism over a pentagon: two pentagons (a quad and a triangle each) and five quads.
        var pentagon = Enumerable.Range(0, 5).Select(i => new Vector3(MathF.Cos(i * 1.2566f), 0, MathF.Sin(i * 1.2566f))).ToList();
        var prism = CollisionHulls.HullFaces([.. pentagon, .. pentagon.Select(v => v + Vector3.UnitY)]);
        Expect(prism.Count == 9 && prism.Count(p => p.Corners.Length == 3) == 2 && prism.All(p => Outwards(p, new Vector3(0, 0.5f, 0))), $"a pentagon prism: 7 quads and 2 triangles ({prism.Count})");

        // A floor of 400 quads and 100 triangles, 40 m across: several sections, every box holding its faces.
        var faces = new List<CollisionHulls.Primitive>();
        for (int x = 0; x < 20; x++)
            for (int z = 0; z < 20; z++)
                faces.Add(new CollisionHulls.Primitive([new(x * 2, 0, z * 2), new(x * 2, 0.1f * x, z * 2 + 2), new(x * 2 + 2, 0.1f * x, z * 2 + 2), new(x * 2 + 2, 0, z * 2)]));
        for (int i = 0; i < 100; i++)
            faces.Add(new CollisionHulls.Primitive([new(i * 0.4f, 5, 0), new(i * 0.4f, 6, 1), new(i * 0.4f + 0.3f, 5, 2)]));
        var tree = CollisionHulls.Build(faces);
        Expect(tree.m_sections.Count > 8 && tree.m_sections.All(s => (s.m_primitives.m_data & 0xFF) <= CollisionHulls.SectionPrimitives && s.m_numPackedVertices > 0),
            $"sections of at most {CollisionHulls.SectionPrimitives} primitives ({tree.m_sections.Count})");
        Expect(CollisionHulls.Check(tree) is null, CollisionHulls.Check(tree) ?? "");
        Expect(tree.m_nodes.Count == tree.m_sections.Count * 2 - 1 && tree.m_primitives.Count == 500 && tree.m_numPrimitiveKeys == 900 && tree.m_primitiveDataRuns.Count == tree.m_sections.Count,
            "a leaf per section, a data run per section, two keys per quad and one per triangle");
        Expect(tree.m_bitsPerKey == 8 + (32 - BitOperations.LeadingZeroCount((uint)tree.m_sections.Count - 1)), $"keys name the section above 8 bits of primitive ({tree.m_bitsPerKey} bits)");
        var decoded = CollisionPort.DecodeDs3(tree);
        Expect(decoded.Count == 900, $"900 triangles decode ({decoded.Count})");
        // Packing moves a vertex by at most half a step of its section (a section here is under 30 m: 7 mm).
        var corners2 = faces.SelectMany(f => f.Corners).ToList();
        Expect(decoded.All(t => new[] { t.A, t.B, t.C }.All(v => corners2.Any(c => Vector3.Distance(c, v) < 0.02f))), "every decoded corner is one of the faces' corners");
    }

    private static void MovingBodies()
    {
        hknpPhysicsSystemData.bodyCinfoWithAttachment Body(string name) => new() { m_name = name, m_motionPropertiesId = 0xFFFF, m_motionId = 0x7FFFFFFF, m_flags = 1 };
        var system = new hknpPhysicsSystemData();
        system.m_bodyCinfos.Add(Body("o300310"));
        system.m_bodyCinfos.Add(Body("o300310_01"));
        var scene = new hknpPhysicsSceneData();
        scene.m_systemDatas.Add(system);
        var root = new hkRootLevelContainer();
        root.m_namedVariants.Add(new hkRootLevelContainer.NamedVariant { m_name = "Physics Scene Data", m_className = "hknpPhysicsSceneData", m_variant = scene });
        var motion = new hknpMotionProperties { m_gravityFactor = 1, m_maxLinearSpeed = 200 };
        var template = new ObjectAnims.Template
        {
            Binder = new BND4(), Flags = Binder.FileFlags.Flag1, Skeleton = [], Tae = [], Animation = [],
            MovingBody = new hknpPhysicsSystemData.bodyCinfoWithAttachment { m_motionType = 1, m_qualityId = 255, m_flags = 0 },
            MovingMotion = motion,
        };
        var rename = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["o300310"] = "AEG920_310" };
        var notes = new List<string>();
        int moving = ObjectAnims.MovingBodies(root, new HashSet<string>(["o300310_01", "o300310_02"], StringComparer.OrdinalIgnoreCase), rename, template, notes);
        var frame = system.m_bodyCinfos[0];
        var leaf = system.m_bodyCinfos[1];
        Expect(moving == 1 && frame.m_name == "AEG920_310" && frame.m_motionType == 0 && frame.m_motionPropertiesId == 0xFFFF && frame.m_flags == 1,
            "the frame (named after the root, now the asset) stays a still body");
        Expect(leaf.m_motionType == 1 && leaf.m_motionPropertiesId == 0 && system.m_motionProperties.Single() == motion && leaf.m_motionId == 0x7FFFFFFF && leaf.m_flags == 0,
            "the leaf takes the door leaf's settings and its motion properties");
        Expect(notes.Count == 0, string.Join("; ", notes));
        // A lift's platform named like one bone only follows it, under the bone's name; the frame is said to stay.
        system.m_bodyCinfos.Add(Body("model_EV1"));
        system.m_bodyCinfos.Add(Body("Frame"));
        Expect(ObjectAnims.MovingBodies(root, new HashSet<string>(["EV1", "chain", "o300310_01"], StringComparer.OrdinalIgnoreCase), rename, template, notes) == 2
               && system.m_bodyCinfos[2].m_name == "EV1" && system.m_bodyCinfos[2].m_motionType == 1 && system.m_bodyCinfos[3].m_motionType == 0,
            "a body named like one bone takes that bone's name and moves");
        Expect(notes.Any(n => n.Contains("model_EV1 follows the bone EV1")) && notes.Any(n => n == "bodies that stay put: Frame"), string.Join("; ", notes));
        notes.Clear();
        system.m_bodyCinfos.RemoveRange(2, 2);
        Expect(ObjectAnims.MovingBodies(root, new HashSet<string>(["nothing"]), rename, null, notes) == 0 && notes.Any(n => n.Contains("no collision body")),
            "the report says when no body follows a bone");
    }

    private static void StillObjActEvents()
    {
        var map = new MapId(34, 1, 0, 0);
        const int pool = 3411391, ready = 3411392, other = 3411393, row = 342100, move = 60410, prompt = 3411000, flag = 63410340;
        // DS3's own way (m34_01 event 13415420): the object and row are handed to the event that makes the action ready again.
        var script = new EMEVD(EMEVD.Game.DarkSouls3);
        script.Events.Add(new EMEVD.Event(0));
        script.Events[0].Instructions.Add(RunEvents.Make(2000, 0, 1, 13415420u, pool, row, 3414470));
        var rearm = new EMEVD.Event(13415420, EMEVD.Event.RestBehaviorType.Restart);
        rearm.Instructions.Add(RunEvents.Make(2005, 6, 0, -1, (byte)1));
        rearm.Parameters.Add(new EMEVD.Parameter(0, 0, 0, 4));
        rearm.Parameters.Add(new EMEVD.Parameter(0, 4, 4, 4));
        rearm.Instructions.Add(RunEvents.Make(2005, 6, ready, -1, (byte)0)); // state 0: not that
        script.Events.Add(rearm);
        script.Events.Add(new EMEVD.Event(map.Ds3FlagBase + StillObjActs.FirstEvent)); // a number DS3 uses itself
        Expect(StillObjActs.MadeReady(script, pool, row) && !StillObjActs.MadeReady(script, pool, row + 1) && !StillObjActs.MadeReady(script, ready, row),
            "the object and row an event is handed are followed; a line that ends the action doesn't count");

        var rows = PeopleParam("OBJ_ACT_PARAM_ST", [("actionButtonParamId", PARAMDEF.DefType.s32, -1), ("playerAnimId", PARAMDEF.DefType.s32, -1),
                ("spQualifiedType", PARAMDEF.DefType.u8, (byte)0), ("spQualifiedType2", PARAMDEF.DefType.u8, (byte)0)],
            (row, [("actionButtonParamId", prompt), ("playerAnimId", move)]),
            (300310, [("actionButtonParamId", 8010), ("playerAnimId", 60210), ("spQualifiedType", (byte)1)]));
        StillObjActs.Act Made(string part, int entity, int id, bool oneState = true) => StillObjActs.WithRow(new(part, entity, id, flag, oneState), rows);
        var line = StillObjActs.AddTo(script, map, [Made("pool", pool, row), Made("once", other, row), Made("door", 1, row, false), Made("nameless", 0, row),
            Made("locked", 5, 300310), Made("unknown", 5, 7)]);
        Expect(line.StartsWith("2 object actions", StringComparison.Ordinal) && new[] { "door (a door", "nameless (the object", "locked (it asks", "unknown (ObjActParam 7" }.All(line.Contains), line);
        var first = script.Events.Single(e => e.ID == 13415061);
        var second = script.Events.Single(e => e.ID == 13415062);
        static string Text(EMEVD.Event e) => string.Join(" ", e.Instructions.Select(i => $"{i.Bank}[{i.ID}]{Convert.ToHexString(i.ArgData)}"));
        string Hex(int v) => Convert.ToHexString(BitConverter.GetBytes(v));
        string doIt(int at) => $"3[24]00000000{Hex(prompt)}{Hex(at)} 2004[14]{Hex(10000)}{Hex(at)}{Hex(move)}01000000 2003[2]{Hex(flag)}01000000";
        Expect(Text(first) == doIt(pool) + " 1000[4]01000000" && first.RestBehavior == EMEVD.Event.RestBehaviorType.Restart, Text(first));
        Expect(Text(second) == $"1003[2]00010000{Hex(flag)} " + doIt(other), Text(second));
        Expect(script.Events[0].Instructions.Count == 3 && script.Events[0].Instructions.Skip(1).Select(i => BitConverter.ToUInt32(i.ArgData, 4)).SequenceEqual([13415061u, 13415062u]),
            "event 0 starts them");
        Expect(StillObjActs.AddTo(new EMEVD(EMEVD.Game.DarkSouls3), map, [Made("pool", pool, row)]).StartsWith("FAIL", StringComparison.Ordinal), "a script without an event 0 is said to be a failure");

        // From a map: the acts of still objects, with the object's entity number.
        var ds3 = SyntheticDs3();
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o342100" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o342100_0000", ModelName = "o342100", EntityID = 4001391 });
        ds3.Events.ObjActs.Add(new MSB3.Event.ObjAct { Name = "wax", ObjActPartName = "o342100_0000", ObjActParamID = row, EventFlagID = flag });
        var placed = ObjectPort.PlaceParts(ds3, MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId).Msb, Ds3Id, ErId,
            m => m == "o342100" ? new() { Ds3Model = "o342100", Index = 3, Name = "AEG920_003", Converted = true } : null);
        Expect(placed.StillActs.SequenceEqual([new StillObjActs.Act("o342100_0000", 4001391, row, flag, true)]), string.Join("; ", placed.StillActs));
    }

    private static void DoorKeyRows()
    {
        const PARAMDEF.DefType S32 = PARAMDEF.DefType.s32, U16 = PARAMDEF.DefType.u16, U8 = PARAMDEF.DefType.u8, S16 = PARAMDEF.DefType.s16;
        (string, PARAMDEF.DefType, object)[] asks(PARAMDEF.DefType id, object none) =>
            [("spQualifiedPassEventFlag", S32, 0), ("spQualifiedId", id, none), ("spQualifiedId2", id, none), ("spQualifiedType", U8, (byte)0), ("spQualifiedType2", U8, (byte)0)];
        PARAM Door(params (int, (string, object)[])[] rows)
        {
            var table = PeopleParam("OBJ_ACT_PARAM_ST", asks(U16, (ushort)0), rows);
            // Paramdex's name for the 40 bytes at +0x38, which start with the two IDs in 32 bits.
            table.AppliedParamdef.Fields.Add(new PARAMDEF.Field(table.AppliedParamdef, PARAMDEF.DefType.dummy8, "pad2") { ArrayLength = 40 });
            var full = new PARAM { ParamType = table.ParamType, Rows = [] };
            full.ApplyParamdef(table.AppliedParamdef);
            foreach (var old in table.Rows)
            {
                var row = new PARAM.Row(old.ID, old.Name, table.AppliedParamdef);
                foreach (var c in old.Cells)
                    row[c.Def.InternalName].Value = c.Value;
                row["pad2"].Value = new byte[40];
                ObjectPort.SetRequirement(row, 0, PeopleArmour.Cell(row, "spQualifiedType"), PeopleArmour.Cell(row, "spQualifiedId"));
                full.Rows.Add(row);
            }
            return full;
        }
        var ds3 = PeopleParam("OBJ_ACT_PARAM_ST", asks(S16, (short)0),
            (300310, [("spQualifiedType", 2), ("spQualifiedId", 4150)]),                                                   // one side only
            (310300, [("spQualifiedType", 1), ("spQualifiedId", 2009), ("spQualifiedType2", 2), ("spQualifiedId2", 4150)]), // the key, or the other side
            (340330, [("spQualifiedType", 1), ("spQualifiedId", 2014)]),
            (340340, [("spQualifiedType", 1), ("spQualifiedId", 2099)]),                                                  // a key nothing holds
            (340350, [("spQualifiedType", 1), ("spQualifiedId", 5), ("spQualifiedType2", 2), ("spQualifiedId2", 4150)]),   // a key that isn't ported
            (3400340, [("spQualifiedType", 1), ("spQualifiedId", 2099), ("spQualifiedType2", 1), ("spQualifiedId2", 2015)])); // either key; one can be found
        var er = new Dictionary<string, PARAM>
        {
            ["ObjActParam"] = Door([(ObjectPort.ObjActTemplateRow, [("spQualifiedType", 2), ("spQualifiedId", 4150)]),
                .. ds3.Rows.Select(d => ((int)ObjectPort.ObjActRow(d.ID), d.ID == 300310 ? new (string, object)[] { ("spQualifiedType", 2), ("spQualifiedId", 4150) } : []))]),
            ["ItemLotParam_map"] = PeopleParam("ITEMLOT_PARAM_ST", [.. Enumerable.Range(1, 8).SelectMany(i => new (string, PARAMDEF.DefType, object)[] { ($"lotItemId{i:D2}", S32, 0), ($"lotItemCategory{i:D2}", S32, 0) })],
                (1, [("lotItemId03", 4_002_014), ("lotItemCategory03", 1)]), (2, [("lotItemId01", 4_002_099), ("lotItemCategory01", 2)])),
            ["ShopLineupParam"] = PeopleParam("SHOP_LINEUP_PARAM", [("equipId", S32, 0), ("equipType", U8, (byte)0)],
                (5, [("equipId", 4_002_009), ("equipType", 3)]), (6, [("equipId", 4_002_015), ("equipType", 3)])),
        };
        var log = DoorKeys.Apply(er.GetValueOrDefault, name => name == "ObjActParam" ? ds3 : null, id => id == 5 ? null : 4_000_000 + id);
        (int, int, int, int) Asks(int ds3Id)
        {
            var row = er["ObjActParam"][(int)ObjectPort.ObjActRow(ds3Id)]!;
            var wide = (byte[])row["pad2"].Value;
            return (PeopleArmour.Cell(row, "spQualifiedType"), BitConverter.ToInt32(wide, 0), PeopleArmour.Cell(row, "spQualifiedType2"), BitConverter.ToInt32(wide, 4));
        }
        Expect(Asks(340330) == (1, 4_002_014, 0, 0) && PeopleArmour.Cell(er["ObjActParam"][70340330]!, "spQualifiedId") == 0, "a door asks for its ported key, written where Elden Ring reads a number this big");
        Expect(Asks(310300) == (1, 4_002_009, 2, 4150) && PeopleArmour.Cell(er["ObjActParam"][70310300]!, "spQualifiedId2") == 4150, "a door that opens with the key or from its other side keeps both");
        Expect(Asks(300310) == (2, 4150, 0, 0), "a one-way door is left alone");
        Expect(Asks(340340) == (0, 0, 0, 0) && Asks(340350) == (0, 0, 0, 0) && log.Count == 2 && log[1].Contains("2099") && log[1].Contains("not ported"), "a door whose key nobody could get opens without one, and is named");
        Expect(Asks(3400340) == (1, 4_002_015, 0, 0), "of two keys that open a door, the one that can be found");
        er["ObjActParam"] = Door((70340330, []));
        DoorKeys.Apply(er.GetValueOrDefault, name => name == "ObjActParam" ? ds3 : null, id => 4_000_000 + id, [1]);
        Expect(Asks(340330) == (0, 0, 0, 0), "a key whose treasure has no part to lie on doesn't lock its door");
    }

    private static void ObjActRows()
    {
        PARAMDEF Def(string type, params (PARAMDEF.DefType Type, string Name)[] fields)
        {
            var def = new PARAMDEF { ParamType = type, DataVersion = 1 };
            foreach (var (t, n) in fields)
                def.Fields.Add(new PARAMDEF.Field(def, t, n));
            return def;
        }
        var ds3Def = Def("OBJ_ACT_PARAM_ST", (PARAMDEF.DefType.s32, "actionEnableMsgId"), (PARAMDEF.DefType.s32, "spQualifiedPassEventFlag"), (PARAMDEF.DefType.u32, "playerAnimId"),
            (PARAMDEF.DefType.s16, "spQualifiedId"), (PARAMDEF.DefType.u16, "ObjDummyId"), (PARAMDEF.DefType.s32, "ObjAnimId"), (PARAMDEF.DefType.u8, "spQualifiedType"),
            (PARAMDEF.DefType.s32, "actionButtonParamId"));
        var erDef = Def("OBJ_ACT_PARAM_ST", (PARAMDEF.DefType.s32, "actionEnableMsgId"), (PARAMDEF.DefType.u32, "spQualifiedPassEventFlag"), (PARAMDEF.DefType.u32, "playerAnimId"),
            (PARAMDEF.DefType.u16, "spQualifiedId"), (PARAMDEF.DefType.u16, "objDummyId"), (PARAMDEF.DefType.u8, "isEventKickSync"), (PARAMDEF.DefType.s32, "objAnimId"),
            (PARAMDEF.DefType.u8, "spQualifiedType"), (PARAMDEF.DefType.s32, "actionButtonParamId"));
        var ds3 = new PARAM { ParamType = ds3Def.ParamType, Rows = [] };
        PARAM.Row Ds3Row(int id, int dummy, int anim, byte type, int qualified, int button)
        {
            var row = new PARAM.Row(id, $"row {id}", ds3Def);
            row["actionEnableMsgId"].Value = 10010400;
            row["spQualifiedPassEventFlag"].Value = -1;
            row["playerAnimId"].Value = 60000u;
            row["spQualifiedId"].Value = (short)qualified;
            row["ObjDummyId"].Value = (ushort)dummy;
            row["ObjAnimId"].Value = anim;
            row["spQualifiedType"].Value = type;
            row["actionButtonParamId"].Value = button;
            ds3.Rows.Add(row);
            return row;
        }
        Ds3Row(0, 191, 1, 0, 0, -1);            // DS3's row 0: "none", not ported
        Ds3Row(300310, 121, 0, 2, 4150, 7200);  // one-way door: the side check stays
        Ds3Row(300320, 101, 1, 1, 2009, 3411000); // a key door with a prompt Elden Ring lacks
        Ds3Row(300510, 191, 1, 0, 0, 8320);     // a lever with a prompt Elden Ring lacks

        var er = new PARAM { ParamType = erDef.ParamType, Rows = [] };
        var template = new PARAM.Row(ObjectPort.ObjActTemplateRow, "door", erDef);
        template["isEventKickSync"].Value = (byte)0;
        er.Rows.Add(template);
        er.Rows.Add(new PARAM.Row(70300310, "stale", erDef));
        var buttonDef = Def("ACTION_BUTTON_PARAM_ST", (PARAMDEF.DefType.s32, "regionType"));
        var buttons = new PARAM { ParamType = buttonDef.ParamType, Rows = [new PARAM.Row(7200, "", buttonDef), new PARAM.Row(8301, "", buttonDef)] };

        var notes = new List<string>();
        Expect(ObjectPort.AddObjActRows(er, ds3, buttons, notes) == 3, "every DS3 row but 0");
        Expect(er.Rows.Select(r => r.ID).SequenceEqual([ObjectPort.ObjActTemplateRow, 70300310, 70300320, 70300510]), "at 70,000,000 + the DS3 ID, in order, the stale row replaced");
        var door = er[70300310];
        Expect((ushort)door["objDummyId"].Value == 121 && (int)door["objAnimId"].Value == 0 && (uint)door["playerAnimId"].Value == 60000u, "fields copied by name, whatever their case");
        Expect((byte)door["spQualifiedType"].Value == 2 && (ushort)door["spQualifiedId"].Value == 4150 && (int)door["actionButtonParamId"].Value == 7200, "the side check and a prompt Elden Ring has stay");
        Expect((uint)door["spQualifiedPassEventFlag"].Value == 0, "DS3's 'no flag' (-1) is Elden Ring's 0");
        var key = er[70300320];
        Expect((byte)key["spQualifiedType"].Value == 0 && (ushort)key["spQualifiedId"].Value == 0, "a key requirement waits for the door keys step");
        Expect((int)key["actionButtonParamId"].Value == 7200 && (int)er[70300510]["actionButtonParamId"].Value == 8301, "missing prompts become the door or lever prompt");
        Expect(notes.Single().Contains("1 key requirements left to the door keys step") && notes[0].Contains("2 prompts"), notes[0]);
        ObjectPort.AddObjActRows(er, ds3, buttons);
        Expect(er.Rows.Count == 4, "a second pass replaces its rows");
        // The one-way door's SpEffect check can't follow the scripts to 700,000,000 + the ID (the field is 16 bits
        // wide, as in the games' own layouts above), so the scripts keep the ID the door asks for.
        Expect(ObjectPort.ObjActSpEffects(er).SequenceEqual([4150]), "the SpEffects the ported doors ask for (Elden Ring's own rows and dropped key checks aside)");
        var spDef = Def("SP_EFFECT_PARAM_ST", (PARAMDEF.DefType.f32, "effectEndurance"));
        PARAM.Row SpRow(int id, float seconds)
        {
            var row = new PARAM.Row(id, $"effect {id}", spDef);
            row["effectEndurance"].Value = seconds;
            return row;
        }
        // Elden Ring has no row at the ID: DS3's (as the enemy port copied it) is put there.
        var sp = new PARAM { ParamType = spDef.ParamType, Rows = [SpRow(0, 0), SpRow(Enemies.ChrEffects.SpEffectId(4150), 3), SpRow(Enemies.ChrEffects.SpEffectId(4800), 1)] };
        Expect(ObjectPort.HomeObjActSpEffects(er, sp, Enemies.ChrEffects.SpEffectId).SequenceEqual([4150]) && sp[4150] is { } homed && (float)homed["effectEndurance"].Value == 3
            && sp.Rows.Select(r => r.ID).SequenceEqual([0, 4150, Enemies.ChrEffects.SpEffectId(4150), Enemies.ChrEffects.SpEffectId(4800)]),
            "a door's SpEffect Elden Ring lacks gets DS3's row at the ID the door asks for, rows in order");
        Expect(ObjectPort.HomeObjActSpEffects(er, sp, Enemies.ChrEffects.SpEffectId).Count == 0, "a second pass adds nothing");
        // Elden Ring's own row at the ID stays as it is (its 4150 is the same door marker).
        var spOwn = new PARAM { ParamType = spDef.ParamType, Rows = [SpRow(4150, 5), SpRow(Enemies.ChrEffects.SpEffectId(4150), 3)] };
        Expect(ObjectPort.HomeObjActSpEffects(er, spOwn, Enemies.ChrEffects.SpEffectId).Count == 0 && (float)spOwn[4150]!["effectEndurance"].Value == 5, "Elden Ring's own row is never replaced");
        var map = MapEvents.SpEffectMap(sp, ObjectPort.ObjActSpEffects(er), new Dictionary<long, long> { [4150] = Enemies.ChrEffects.SpEffectId(4800) });
        Expect(map(4150) == 4150, "the scripts give the player the SpEffect the door checks, before any other home of that ID");
        Expect(map(4800) == Enemies.ChrEffects.SpEffectId(4800) && map(4801) is null, "every other DS3 SpEffect still goes to the enemy port's row, or stays when it has none");
        Expect((ushort)er[70300310]["spQualifiedId"].Value == 4150 && (byte)er[70300310]["spQualifiedType"].Value == 2 && (ushort)template["spQualifiedId"].Value == 0,
            "the door's row is left as DS3 wrote it");
        Expect(ObjectPort.ObjActRow(300310) == 70300310 && ObjectPort.ObjActRow(-1) == -1 && ObjectPort.ObjActRow(0) == 0, "row IDs move, 'none' stays");
        Expect(EventPort.KindOf("ObjAct Param ID") == EventPort.Kind.ObjAct && EventPort.KindOf("Object Parameter ID") == EventPort.Kind.ObjAct,
            "the scripts' ObjActParam arguments (Set ObjAct State) are moved the same way");

        // "IF ObjAct Event Flag" names the ObjAct by its entity: moved like the MSB's ObjActEntityID, even into a slot
        // that keeps no map flag block (the Painted World's m19_70, where every Ariandel lever waited on a flag before).
        Expect(EventPort.KindOf("ObjAct Event Flag") == EventPort.Kind.Entity, $"ObjAct Event Flag is {EventPort.KindOf("ObjAct Event Flag")}, not Entity");
        var defs = Emedf.Parse("{\"main_classes\": []}");
        var ds3Map = MapId.Parse("m45_00_00_00");
        var slot = MapId.Parse("m19_70_00_00");
        var events = new EventPort(defs, defs, [(ds3Map, slot)], new FlagMap());
        long lever = 4503631;
        Expect(events.Move(lever, EventPort.KindOf("ObjAct Event Flag")) == ds3Map.MoveEntity((int)lever, slot),
            $"a lever's ObjAct entity moves with its ObjAct event ({events.Move(lever, EventPort.KindOf("ObjAct Event Flag"))} vs {ds3Map.MoveEntity((int)lever, slot)})");
    }

    private static void ObjActEvents()
    {
        var ds3 = SyntheticDs3();
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o300310" });
        ds3.Models.Objects.Add(new MSB3.Model.Object { Name = "o302590" });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o300310_0000", ModelName = "o300310", EntityID = 4001510 });
        ds3.Parts.Objects.Add(new MSB3.Part.Object { Name = "o302590_0000", ModelName = "o302590", EntityID = 4001500 });
        ds3.Events.ObjActs.Add(new MSB3.Event.ObjAct
        {
            Name = "door", ObjActEntityID = 4001511, ObjActPartName = "o300310_0000", ObjActParamID = 300310,
            ObjActStateType = MSB3.Event.ObjAct.ObjActState.DoorState, EventFlagID = 63000155,
        });
        ds3.Events.ObjActs.Add(new MSB3.Event.ObjAct { Name = "still", ObjActPartName = "o302590_0000", ObjActParamID = 200, EventFlagID = 4000500 });
        ds3.Events.ObjActs.Add(new MSB3.Event.ObjAct { Name = "gone", ObjActPartName = "o999999_0000", ObjActParamID = 200 });
        var layout = MsbPort.Convert(ds3, SyntheticHost(), Ds3Id, ErId);
        var assets = new Dictionary<string, ObjectPort.Asset>(StringComparer.OrdinalIgnoreCase)
        {
            ["o300310"] = new() { Ds3Model = "o300310", Index = 3, Name = "AEG920_003", Converted = true, Moving = true, Collision = true },
            ["o302590"] = new() { Ds3Model = "o302590", Index = 7, Name = "AEG920_007", Converted = true },
        };
        var placed = ObjectPort.PlaceParts(ds3, layout.Msb, Ds3Id, ErId, m => assets.GetValueOrDefault(m));
        Expect(placed.Notes.Any(n => n == "ObjActs: 1 placed, 1 left out (their object doesn't move), 1 left out (their object wasn't placed)"), string.Join("; ", placed.Notes));
        var msb = MSBE.Read(layout.Msb.Write());
        var act = msb.Events.ObjActs.Single(e => e.Name.EndsWith("door"));
        var door = msb.Parts.Assets.Single(a => a.ModelName == "AEG920_003");
        Expect(act.ObjActPartName == door.Name && act.ObjActID == 70300310 && act.StateType == 1, "names the door's asset part, the ported row and DS3's state type");
        Expect(act.ObjActEntityID == 45001511 && act.MapID == -1 && act.UnkE0C == 255 && act.UnkS0C == -1 && act.PartName is null, "entity moved with the map; laid out like Elden Ring's own");
        Expect(act.Name == ObjectPort.PendingFlag + "door" && act.EventFlagID == 63000155, "DS3's flag, marked for the event step");

        Expect(ObjectPort.RemapObjActFlags(msb, v => v == 63000155 ? 1048570155 : v) == 1, "the event step moves the flag");
        Expect(act.EventFlagID == 1048570155 && act.Name == "[DS3] door", "the flag the converted scripts wait on, and the mark is gone");
        Expect(ObjectPort.RemapObjActFlags(msb, v => v + 1) == 0 && act.EventFlagID == 1048570155, "a second pass leaves it alone");

        Expect(ObjectPort.Strip(msb) == 2 && msb.Events.ObjActs.Count == 0, "Strip takes the ObjActs out with the assets");
        MSBE.Read(msb.Write());
    }
}
