using System.Numerics;
using SoulsFormats;
using Ds3 = HKX2;

namespace DarkSign.Porter.Maps;

/// <summary>
/// `map-selftest`: offline checks of the map porter that need no game files, so they run in CI and in the cloud.
/// Each check builds a small Dark Souls III-style file in memory, ports it and checks the result.
/// </summary>
public static class MapSelfTest
{
    /// <param name="only">Run only the checks whose name contains this.</param>
    public static int Run(string? only = null)
    {
        var failures = 0;
        void Check(string name, Action test)
        {
            if (only is not null && !name.Contains(only, StringComparison.OrdinalIgnoreCase))
                return;
            try
            {
                test();
                Console.WriteLine($"ok    {name}");
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine($"FAIL  {name}: {ex.Message}{(Environment.GetEnvironmentVariable("DKS_SELFTEST_STACK") == "1" ? "\n" + ex : "")}");
                if (Environment.GetEnvironmentVariable("DKSIGN_SELFTEST_TRACE") == "1")
                    Console.WriteLine(ex);
            }
        }

        Check("collision: DS3 packfile -> Elden Ring XML tagfile keeps every triangle", () => CollisionRoundTrip(xml: true));
        Check("collision: DS3 packfile -> Elden Ring binary tagfile keeps every triangle", () => CollisionRoundTrip(xml: false));
        Check("collision: template settings from an Elden Ring file are applied", CollisionTemplate);
        Check("collision: after WarmUp, converting files on every core adds no HKLib cache entries", CollisionWarmUp);
        Check("regulation: deferred saves stay in memory, load the last save, and are written once", RegulationDeferredWrites);
        Check("regulation: written with zstd at the build's level, the header declaring the game's, read back the same", RegulationFastZstd);
        foreach (var (name, test) in MapPortChecks.All().Concat(MapPortChecks.EventChecks()).Concat(MapPortChecks.EnemyChecks()).Concat(MapPortChecks.BossChecks()).Concat(MapPortChecks.WaveRosterChecks()).Concat(MapPortChecks.CutsceneChecks()))
            Check(name, test);

        Console.WriteLine(failures == 0 ? "map-selftest: all checks passed" : $"map-selftest: {failures} check(s) failed");
        return failures == 0 ? 0 : 1;
    }

    /// <summary>ParamStore.DeferWrites (port-maps): a save of the deferred path leaves the file alone, a load reads the
    /// last save, and FlushWrites writes it once; another path is written at once.</summary>
    private static void RegulationDeferredWrites()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"darksign-regdefer-{Environment.ProcessId}");
        var other = Path.Combine(dir, "other");
        Directory.CreateDirectory(other);
        try
        {
            var path = Path.Combine(dir, "regulation.bin");
            var start = new BND4();
            start.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\GR\data\Param\param\GameParam\TestParam.param", [1, 2, 3]));
            SoulsFormats.Cryptography.RegulationDecryptor.EncryptERRegulation(path, start);
            var onDisk = File.ReadAllBytes(path);
            var data = new ExternalData(dir);
            byte[] Bytes(ParamStore s) => s.Regulation.Files[0].Bytes.ToArray();

            ParamStore.DeferWrites(path);
            try
            {
                var first = ParamStore.Load(PorterGame.EldenRing, dir, data);
                first.Regulation.Files[0].Bytes = [4, 5, 6];
                first.Save(path);
                if (!File.ReadAllBytes(path).SequenceEqual(onDisk))
                    throw new Exception("a deferred save changed the file");
                if (!ParamStore.HasDeferred(path))
                    throw new Exception("no deferred save after Save");
                first.Regulation.Files[0].Bytes = [9, 9, 9];
                var second = ParamStore.Load(PorterGame.EldenRing, dir, data);
                if (!Bytes(second).SequenceEqual(new byte[] { 4, 5, 6 }))
                    throw new Exception($"a load read {string.Join(",", Bytes(second))}, not the last save (a copy, not the saving store)");
                second.Regulation.Files[0].Bytes = [7, 8];
                second.Save(path);
                // Another folder's regulation is written at once.
                ParamStore.Load(PorterGame.EldenRing, dir, data).Save(Path.Combine(other, "regulation.bin"));
                if (!File.Exists(Path.Combine(other, "regulation.bin")))
                    throw new Exception("a save of another path was deferred");
                if (ParamStore.FlushWrites() != 1 || ParamStore.HasDeferred(path))
                    throw new Exception("FlushWrites didn't write the deferred save");
                var written = SoulsFormats.Cryptography.RegulationDecryptor.DecryptERRegulation(path).Files[0].Bytes.ToArray();
                if (!written.SequenceEqual(new byte[] { 7, 8 }))
                    throw new Exception($"the file holds {string.Join(",", written)}, not the last save");
                if (ParamStore.FlushWrites() != 0)
                    throw new Exception("a second flush wrote again");
                // After the flush, saves go to disk again.
                var third = ParamStore.Load(PorterGame.EldenRing, dir, data);
                third.Regulation.Files[0].Bytes = [1];
                third.Save(path);
                if (!SoulsFormats.Cryptography.RegulationDecryptor.DecryptERRegulation(path).Files[0].Bytes.ToArray().SequenceEqual(new byte[] { 1 }))
                    throw new Exception("a save after the flush was not written");
            }
            finally
            {
                ParamStore.FlushWrites();
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
    /// <summary>ParamStore.WriteErRegulation: the regulation's zstd at DcxPack.ZstdLevel (the game's level 21 took 21 s a
    /// save), the DCX header still declaring 21, and SoulsFormats reads back what its own writer would have written.</summary>
    private static void RegulationFastZstd()
    {
        if (!ParamStore.FastRegulationWrites)
            throw new Exception("SoulsFormats' RegulationDecryptor.EncryptByteArray wasn't found: every regulation save is back to zstd level 21");
        var dir = Path.Combine(Path.GetTempPath(), $"darksign-regzstd-{Environment.ProcessId}");
        Directory.CreateDirectory(dir);
        try
        {
            var payload = new byte[300_000];
            var random = new Random(1);
            for (int i = 0; i < payload.Length; i++)
                payload[i] = (byte)(random.Next(16) + i / 1000);
            var bnd = new BND4();
            bnd.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, @"N:\GR\data\Param\param\GameParam\TestParam.param", payload));
            var game = new DCX.DcxZstdCompressionInfo(21);
            var fast = Path.Combine(dir, "regulation.bin");
            ParamStore.WriteErRegulation(fast, bnd.Write(new DCX.NoCompressionInfo()), game);
            var slow = Path.Combine(dir, "slow.bin");
            bnd.Compression = game;
            SoulsFormats.Cryptography.RegulationDecryptor.EncryptERRegulation(slow, bnd);
            var read = SoulsFormats.Cryptography.RegulationDecryptor.DecryptERRegulation(fast);
            var expected = SoulsFormats.Cryptography.RegulationDecryptor.DecryptERRegulation(slow);
            if (read.Files.Count != 1 || !read.Files[0].Bytes.ToArray().SequenceEqual(payload) || read.Files[0].Name != expected.Files[0].Name || read.Files[0].ID != expected.Files[0].ID)
                throw new Exception("the regulation read back differs from the one SoulsFormats writes");
            if (read.Compression is not DCX.DcxZstdCompressionInfo { CompressionLevel: 21 })
                throw new Exception($"the header declares {read.Compression}, not zstd level 21");
            // A level at or under the build's is kept as asked.
            var low = DcxPack.Compress(payload, new DCX.DcxZstdCompressionInfo(3));
            if (!DCX.Decompress(low, out var lowInfo).AsSpan().SequenceEqual(payload) || lowInfo is not DCX.DcxZstdCompressionInfo { CompressionLevel: 3 })
                throw new Exception($"zstd level 3 came back as {lowInfo}");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    private static void CollisionRoundTrip(bool xml)
    {
        var ds3 = SyntheticDs3Collision();
        var result = CollisionPort.Convert(ds3, null, xml);
        if (result.Bodies != 1 || result.Triangles != 3)
            throw new Exception($"expected 1 body with 3 triangles, got {result.Bodies} with {result.Triangles}");
        var er = CollisionPort.Read(result.Bytes);
        var tri = CollisionPort.Decode(er)[0].Triangles;
        // The quad (0,1,2,3) must come back as two triangles in the right places.
        if (Vector3.Distance(tri[0].A, new Vector3(0, 0, 0)) > 0.01f || Vector3.Distance(tri[2].B, new Vector3(10, 0, 10)) > 0.01f)
            throw new Exception($"vertices moved: {tri[0].A} {tri[2].B}");
        var body = ((HKLib.hk2018.hknpPhysicsSceneData)er.m_namedVariants[0].m_variant!).m_systemDatas[0]!.m_bodyCinfos[0];
        var shape = (HKLib.hk2018.fsnpCustomParamCompressedMeshShape)body.m_shape!;
        if (shape.m_pParam?.m_primitiveDataArray.Count != 1 || shape.m_pParam.m_primitiveDataArray[0].m_materialNameData != HitMaterials.Map(7))
            throw new Exception("hit material lost");
        // DS3's floors whose Elden Ring numbers mean other things (HitMaterials): the variant hundreds stay.
        if (HitMaterials.Map(49) != HitMaterials.NoFallDamage || HitMaterials.Map(147) != 100 + HitMaterials.NoFallDamage || HitMaterials.Map(48) != HitMaterials.NoFallDamagePoison
            || HitMaterials.Map(124) != 176 || HitMaterials.Map(246) != HitMaterials.Map(36) + 200 || HitMaterials.Map(143) != 143 || HitMaterials.Map(1) != 1
            || HitMaterials.OwnRows.Any(r => r is <= 62 or >= 100) || HitMaterials.OwnRows.Distinct().Count() != HitMaterials.OwnRows.Length)
            throw new Exception("DS3 hit materials not mapped to Elden Ring's meanings");
        if (body.m_name != "h_test" || Vector3.Distance(new Vector3(body.m_position.X, body.m_position.Y, body.m_position.Z), new Vector3(5, 1, 2)) > 1e-4f)
            throw new Exception("body name or position lost");
    }

    private static void CollisionWarmUp()
    {
        if (!Havok.HavokCaches.Available)
            throw new Exception("HKLib's caches can't be seen (did HKLib rename ReflectorCache or ArrayFormatHandlers?); collision stays one file at a time");
        var template = ErCollisionTemplate.FromFile(CollisionPort.Write(CollisionPort.Read(CollisionPort.Convert(SyntheticDs3Collision(), null, xml: false).Bytes), xml: false));
        foreach (var xml in new[] { true, false })
        {
            if (CollisionPort.WarmUp(template, xml, keepSimdTree: false) is null)
                throw new Exception("WarmUp declined");
            var warmed = Havok.HavokCaches.Count;
            // Plain and full files, both templates, serialized in parallel without the lock, as port-maps does.
            var inputs = new[] { SyntheticDs3Collision(), SyntheticDs3Collision(everything: true) };
            Parallel.ForEach(Enumerable.Range(0, 8), i => CollisionPort.Convert(inputs[i % 2], i < 4 ? template : null, xml));
            if (Havok.HavokCaches.Count != warmed)
                throw new Exception($"HKLib cached {Havok.HavokCaches.Count - warmed} more types after the warm-up ({(xml ? "XML" : "binary")}); WarmUp's synthetic file misses a type");
        }
    }

    private static void CollisionTemplate()
    {
        // An "Elden Ring file" made by the converter itself, with settings changed the way a game file would have them.
        var er = CollisionPort.Read(CollisionPort.Convert(SyntheticDs3Collision(), null, xml: false).Bytes);
        var body = ((HKLib.hk2018.hknpPhysicsSceneData)er.m_namedVariants[0].m_variant!).m_systemDatas[0]!.m_bodyCinfos[0];
        body.m_collisionFilterInfo = 0x1234;
        body.m_motionPropertiesId = 3;
        var template = ErCollisionTemplate.FromFile(CollisionPort.Write(er, xml: false))
                       ?? throw new Exception("template not found");
        var ported = CollisionPort.Read(CollisionPort.Convert(SyntheticDs3Collision(), template).Bytes);
        var portedBody = ((HKLib.hk2018.hknpPhysicsSceneData)ported.m_namedVariants[0].m_variant!).m_systemDatas[0]!.m_bodyCinfos[0];
        if (portedBody.m_collisionFilterInfo != 0x1234)
            throw new Exception("template body settings were not applied");
        // The template's body names motion properties 3 but neither file holds any: the game would read a null
        // array (eldenring.exe+0x18C038A), so the ported body must reference none.
        if (portedBody.m_motionPropertiesId != 0xFFFF)
            throw new Exception($"ported body references motion properties {portedBody.m_motionPropertiesId} of none");

        // A host file with motion properties and a body that uses them: the ported file carries them along, and the
        // body keeps its id, as every DS3 static collision would from a vanilla Elden Ring host.
        var host = CollisionPort.Read(CollisionPort.Convert(SyntheticDs3Collision(everything: true), null, xml: false).Bytes);
        var hostSystem = ((HKLib.hk2018.hknpPhysicsSceneData)host.m_namedVariants[0].m_variant!).m_systemDatas[0]!;
        hostSystem.m_bodyCinfos[0].m_motionPropertiesId = 0;
        hostSystem.m_bodyCinfos[0].m_materialId = 0;
        var fullTemplate = ErCollisionTemplate.FromFile(CollisionPort.Write(host, xml: false))
                           ?? throw new Exception("full template not found");
        var portedFull = CollisionPort.Read(CollisionPort.Convert(SyntheticDs3Collision(), fullTemplate).Bytes);
        var fullSystem = ((HKLib.hk2018.hknpPhysicsSceneData)portedFull.m_namedVariants[0].m_variant!).m_systemDatas[0]!;
        if (fullSystem.m_motionProperties.Count != 1 || fullSystem.m_bodyCinfos[0].m_motionPropertiesId != 0)
            throw new Exception($"host motion properties not carried over ({fullSystem.m_motionProperties.Count} entries, body id {fullSystem.m_bodyCinfos[0].m_motionPropertiesId})");
        if (fullSystem.m_materials.Count != 1 || fullSystem.m_bodyCinfos[0].m_materialId != 0)
            throw new Exception("host materials not carried over");

        // Ids past the arrays are repaired whatever their source.
        var broken = new HKLib.hk2018.hknpPhysicsSystemData();
        broken.m_bodyCinfos.Add(new HKLib.hk2018.hknpPhysicsSystemData.bodyCinfoWithAttachment { m_motionPropertiesId = 7, m_materialId = 2 });
        broken.m_materials.Add(new HKLib.hk2018.hknpMaterial());
        var notes = new List<string>();
        CollisionPort.ReferenceIds(broken, notes);
        if (broken.m_bodyCinfos[0].m_motionPropertiesId != 0xFFFF || broken.m_bodyCinfos[0].m_materialId != 0 || notes.Count != 2)
            throw new Exception("out-of-range body ids were not repaired: " + string.Join("; ", notes));
    }

    /// <summary>
    /// A DS3-style collision file: one body, one section with a triangle and a quad, three packed vertices and two
    /// shared ones, written as a Havok 2014 packfile by HKX2 the way DS3's own files are laid out. With
    /// <paramref name="everything"/>, every optional array holds an entry too (a material, motion properties, hit
    /// material data, a SIMD tree node, bit field words), so one conversion touches every type a real file can.
    /// </summary>
    public static byte[] SyntheticDs3Collision(bool everything = false)
    {
        var one = everything ? 1 : 0;
        var min = new Vector3(0, 0, 0);
        var max = new Vector3(10, 4, 10);
        var verts = new[] { new Vector3(0, 0, 0), new Vector3(10, 0, 0), new Vector3(0, 4, 0), new Vector3(0, 0, 10), new Vector3(10, 0, 10) };

        // Section codec: offset = min, scale = extent / 2047 (x, y) and / 1023 (z).
        var scale = (max - min) / new Vector3(2047, 2047, 1023);
        uint Pack(Vector3 v)
        {
            var q = (v - min) / scale;
            return ((uint)MathF.Round(q.X) & 0x7FF) | (((uint)MathF.Round(q.Y) & 0x7FF) << 11) | (((uint)MathF.Round(q.Z) & 0x3FF) << 22);
        }
        ulong Shared(Vector3 v)
        {
            var q = (v - min) / (max - min) * new Vector3(2097151, 2097151, 4194303);
            return ((ulong)MathF.Round(q.X) & 0x1FFFFF) | (((ulong)MathF.Round(q.Y) & 0x1FFFFF) << 21) | (((ulong)MathF.Round(q.Z) & 0x3FFFFF) << 42);
        }

        var aabb = new Ds3.hkAabb { m_min = new Vector4(min, 1), m_max = new Vector4(max, 1) };
        var section = new Ds3.hkcdStaticMeshTreeBaseSection
        {
            m_codecParms_0 = min.X, m_codecParms_1 = min.Y, m_codecParms_2 = min.Z,
            m_codecParms_3 = scale.X, m_codecParms_4 = scale.Y, m_codecParms_5 = scale.Z,
            m_firstPackedVertex = 0,
            // Indices 0-2 are packed vertices, 3-4 the section's first two shared ones.
            m_sharedVertices = new Ds3.hkcdStaticMeshTreeBaseSectionSharedVertices { m_data = 3u | (0u << 8) },
            m_primitives = new Ds3.hkcdStaticMeshTreeBaseSectionPrimitives { m_data = 2u | (0u << 8) },
            m_dataRuns = new Ds3.hkcdStaticMeshTreeBaseSectionDataRuns { m_data = 1u | (0u << 8) },
            m_numPackedVertices = 3,
            m_numSharedIndices = 2,
            m_domain = aabb,
            m_nodes = [new Ds3.hkcdStaticTreeCodec3Axis4 { m_xyz_0 = 0, m_xyz_1 = 0, m_xyz_2 = 0, m_data = 0 }],
        };
        var tree = new Ds3.hknpCompressedMeshShapeTree
        {
            m_domain = aabb,
            m_nodes = [new Ds3.hkcdStaticTreeCodec3Axis5 { m_xyz_0 = 0, m_xyz_1 = 0, m_xyz_2 = 0, m_hiData = 0, m_loData = 0 }],
            m_numPrimitiveKeys = 2,
            m_bitsPerKey = 9,
            m_maxKeyValue = 0x1FF,
            m_sections = [section],
            m_primitives =
            [
                new Ds3.hkcdStaticMeshTreeBasePrimitive { m_indices_0 = 0, m_indices_1 = 1, m_indices_2 = 2, m_indices_3 = 2 },
                new Ds3.hkcdStaticMeshTreeBasePrimitive { m_indices_0 = 0, m_indices_1 = 1, m_indices_2 = 4, m_indices_3 = 3 },
            ],
            m_sharedVerticesIndex = [0, 1],
            m_packedVertices = [Pack(verts[0]), Pack(verts[1]), Pack(verts[2])],
            m_sharedVertices = [Shared(verts[3]), Shared(verts[4])],
            m_primitiveDataRuns =
            [
                new Ds3.hknpCompressedMeshShapeTreeDataRun
                {
                    m_value = new Ds3.hknpCompressedMeshShapeTreeDataRunData { m_data = 0 }, m_index = 0, m_count = 2,
                },
            ],
        };
        var shape = new Ds3.fsnpCustomParamCompressedMeshShape
        {
            m_flags = 516,
            m_numShapeKeyBits = 9,
            m_dispatchType = Ds3.Enum.COMPOSITE,
            m_convexRadius = 0.01f,
            m_userData = 0,
            m_properties = null,
            m_edgeWeldingMap = new Ds3.hknpSparseCompactMapunsignedshort { m_primaryKeyToIndex = [], m_valueAndSecondaryKeys = [] },
            m_shapeTagCodecInfo = 0xFFFFFFFF,
            m_data = new Ds3.hknpCompressedMeshShapeData
            {
                m_meshTree = tree,
                m_simdTree = new Ds3.hkcdSimdTree
                {
                    m_nodes = Enumerable.Range(0, one).Select(_ => new Ds3.hkcdSimdTreeNode
                    {
                        m_lx = Vector4.Zero, m_hx = Vector4.One, m_ly = Vector4.Zero, m_hy = Vector4.One, m_lz = Vector4.Zero, m_hz = Vector4.One,
                    }).ToList(),
                },
            },
            m_quadIsFlat = EmptyBits(one),
            m_triangleIsInterior = EmptyBits(one),
            m_pParam = new Ds3.fsnpCustomMeshParameter
            {
                m_triangleDataArray = Enumerable.Range(0, one).Select(_ => new Ds3.fsnpCustomMeshParameterTriangleData
                {
                    m_primitiveDataIndex = 0, m_triangleDataIndex = 0, m_vertexIndexA = 0, m_vertexIndexB = 1, m_vertexIndexC = 2,
                }).ToList(),
                m_primitiveDataArray =
                [
                    new Ds3.fsnpCustomMeshParameterPrimitiveData
                    {
                        m_vertexData = Enumerable.Repeat((byte)1, one).ToList(), m_triangleData = Enumerable.Repeat((byte)2, one).ToList(),
                        m_primitiveData = Enumerable.Repeat((byte)3, one).ToList(), m_materialNameData = 7,
                    },
                ],
                m_vertexDataStride = 0,
                m_triangleDataStride = 0,
                m_version = 2,
            },
            m_triangleIndexToShapeKey = Enumerable.Repeat(0u, one).ToList(),
        };
        var body = new Ds3.hknpBodyCinfo
        {
            m_shape = shape,
            m_reservedBodyId = 0x7FFFFFFF,
            m_motionId = 0x7FFFFFFF,
            m_qualityId = 255,
            m_materialId = 0,
            m_collisionFilterInfo = 0,
            m_flags = 1,
            m_name = "h_test",
            m_position = new Vector4(5, 1, 2, 1),
            m_orientation = Quaternion.Identity,
        };
        var system = new Ds3.hknpPhysicsSystemData
        {
            m_materials = Enumerable.Range(0, one).Select(_ => new Ds3.hknpMaterial
            {
                m_name = "test", m_triggerManifoldTolerance = new Ds3.hkUFloat8 { m_value = 255 },
                m_softContactSeperationVelocity = new Ds3.hkUFloat8 { m_value = 0 },
            }).ToList(),
            m_motionProperties = Enumerable.Range(0, one).Select(_ => new Ds3.hknpMotionProperties { m_timeFactor = 1 }).ToList(),
            m_motionCinfos = [],
            m_bodyCinfos = [body],
            m_constraintCinfos = [],
            m_referencedObjects = [],
            m_name = "Default Physics System Data",
        };
        var root = new Ds3.hkRootLevelContainer
        {
            m_namedVariants =
            [
                new Ds3.hkRootLevelContainerNamedVariant
                {
                    m_name = "Physics Scene Data",
                    m_className = "hknpPhysicsSceneData",
                    m_variant = new Ds3.hknpPhysicsSceneData { m_systemDatas = [system], m_worldCinfo = null },
                },
            ],
        };
        using var stream = new MemoryStream();
        var bw = new BinaryWriterEx(false, stream);
        new Ds3.PackFileSerializer().Serialize(root, bw);
        bw.Finish();
        return stream.ToArray();
    }

    private static Ds3.hkBitField EmptyBits(int words = 0) => new()
    {
        m_storage = new Ds3.hkBitFieldStoragehkArrayunsignedinthkContainerHeapAllocator
        {
            m_words = Enumerable.Repeat(0u, words).ToList(), m_numBits = 32 * words,
        },
    };
}
