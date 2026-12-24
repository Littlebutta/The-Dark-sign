using System.Numerics;
using HKLib.hk2018;
using Ds3 = HKX2;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The hit bodies of a DS3 character that are not one capsule or one hull: a body made of several hulls (the shells of
/// the crabs, a giant rat's head, the hammer of the Old Demon King, Father Ariandel's chair and bowl) and a sphere
/// (the Poisonhorn Bug). Until this the first such body made the whole character keep the hit shapes of its Elden Ring
/// template.
///
/// DS3 (Havok 2014) stores the hulls of such a body inside a compressed mesh (see <see cref="Maps.CollisionHulls"/>).
/// Elden Ring's characters use the same shape class with the pieces beside the mesh, as "extern shapes": the two-part
/// weapons of c3060 (bodies 20 and 21) are the pattern here. How the game finds a piece was read in its own
/// leaf-shape function (eldenring.exe 2.7.2 +0x185f610, 2026-12-24):
/// <list type="bullet">
/// <item>a primitive (a, b, kind, b), its second and last index equal, is not a triangle; kind 3 is a hull stored in the
/// mesh, kind 4 an extern shape;</item>
/// <item>for kind 4, entry a of the section's index list is a head word whose bits 6-7 say how many entries on
/// the piece's 32-bit number stands; c3060 writes (146, 0, number, 0), so two entries on;</item>
/// <item>the W of the piece's first transform column is a flag word: 2 moved, 4 turned, 8 scaled.</item>
/// </list>
/// The tree over the pieces is DS3's own: it is the same in both games, and its boxes already hold each hull with its
/// convex radius (Ariandel's chair: 5 cm on every side).
/// </summary>
public static class ChrPieceShapes
{
    /// <summary>Elden Ring's kind number of a primitive that is an extern shape.</summary>
    public const byte ExternKind = 4;

    /// <summary>The head word of an extern shape's four index entries (c3060).</summary>
    public const ushort ExternHead = 146;

    /// <summary>The most pieces of one body: a primitive names its index entries in a byte, four to a piece.</summary>
    public const int MaxPieces = 63;

    /// <summary>How far another body may sink into a piece, as a share of its convex radius (c3060's: 0.62 to 0.66).</summary>
    public const float PiecePenetration = 0.66f;

    // The flag words of the transform columns of a piece that is not turned or scaled (c3060 body 21, piece 0).
    private static readonly float TransformFlags = BitConverter.Int32BitsToSingle(0x3F000042);

    /// <summary>DS3's body of several hulls as Elden Ring's body of several shapes. Throws when it holds anything but hulls.</summary>
    public static hknpCompressedMeshShape Composite(Ds3.hknpCompressedMeshShape ds3)
    {
        var tree = ds3.m_data?.m_meshTree ?? throw new InvalidDataException("no mesh tree");
        if (tree.m_sections is not { Count: 1 } sections)
            throw new InvalidDataException($"{tree.m_sections?.Count ?? 0} sections, only one is known");
        var section = sections[0];
        int first = (int)(section.m_primitives.m_data >> 8), count = (int)(section.m_primitives.m_data & 0xFF), firstShared = (int)(section.m_sharedVertices.m_data >> 8);
        if (count == 0 || count > MaxPieces || first != 0 || tree.m_primitives.Count != count)
            throw new InvalidDataException($"{count} pieces from {first} of {tree.m_primitives.Count}");
        var boxes = Maps.CollisionHulls.LeafBoxes(section);

        var data = Maps.CollisionPort.ConvertData(ds3.m_data, keepSimdTree: false);
        var er = new hknpCompressedMeshShape
        {
            m_flags = hknpShape.FlagsEnum.IS_COMPOSITE_SHAPE,
            m_type = hknpShapeType.Enum.COMPRESSED_MESH,
            m_dispatchType = hknpCollisionDispatchType.Enum.COMPOSITE,
            m_numShapeKeyBits = (byte)tree.m_bitsPerKey,
            m_shapeTagCodecInfo = Maps.CollisionPort.NoShapeTagPalette,
            m_data = data,
        };
        // The vertices leave the mesh with their hulls.
        data.m_meshTree.m_sharedVertices.Clear();
        data.m_meshTree.m_packedVertices.Clear();
        data.m_meshTree.m_sharedVerticesIndex.Clear();
        data.m_meshTree.m_sections[0].m_firstSharedVertexIndex = 0;
        data.m_meshTree.m_primitiveStoresIsFlatConvex = 255;
        for (int i = 0; i < count; i++)
        {
            var p = tree.m_primitives[i];
            if (!Maps.CollisionHulls.IsHull(p) || !boxes.TryGetValue(i, out var box))
                throw new InvalidDataException($"piece {i} is no hull");
            int at = firstShared + p.m_indices_0;
            var piece = Polytope(Maps.CollisionHulls.HullVertices(tree, at, box.Min, box.Max), Half(tree.m_sharedVerticesIndex[at + 2]));
            var primitive = data.m_meshTree.m_primitives[i];
            primitive.m_indices[0] = primitive.m_indices[1] = primitive.m_indices[3] = (byte)(4 * i);
            primitive.m_indices[2] = ExternKind;
            data.m_meshTree.m_sharedVerticesIndex.AddRange([ExternHead, 0, (ushort)i, 0]);
            var transform = Matrix4x4.Identity;
            transform.M14 = TransformFlags;
            er.m_externShapes.Add(new hknpShapeInstance
            {
                m_transform = transform,
                m_scale = Vector4.One,
                m_shape = piece,
                m_shapeTag = 0xFFFF,
                m_destructionTag = 0xFFFF,
                m_instanceId = new hknpShapeInstanceId { m_value = 0x7FFF },
            });
        }
        int bits = (int)tree.m_maxKeyValue + 1;
        er.m_triangleIsInterior = new hkBitField
        {
            m_storage = new hkBitFieldStorage<List<uint>> { m_words = [.. new uint[(bits + 31) / 32]], m_numBits = bits },
        };
        return er;
    }

    /// <summary>
    /// A DS3 sphere as an Elden Ring capsule whose ends all but meet (2 % of the radius apart): the capsule is the
    /// shape every Elden Ring character's bodies are made of.
    /// </summary>
    public static hknpCapsuleShape Sphere(Ds3.hknpSphereShape ds3)
    {
        if (ds3.m_vertices is not { Count: > 0 } vertices || ds3.m_convexRadius <= 0)
            throw new InvalidDataException($"a sphere of radius {ds3.m_convexRadius} with {ds3.m_vertices?.Count ?? 0} points");
        var middle = new Vector3(vertices[0].X, vertices[0].Y, vertices[0].Z);
        float half = 0.01f * ds3.m_convexRadius;
        var corners = new List<Vector3>();
        foreach (float x in (float[])[-half, half])
            foreach (float y in (float[])[-half, half])
                foreach (float z in (float[])[-half, half])
                    corners.Add(middle + new Vector3(x, y, z));
        // Points a hair apart round a far middle would fold together, so the box is made round zero and moved.
        var box = Polytope([.. corners.Select(c => (c - middle) / half)], ds3.m_convexRadius - half);
        var capsule = new hknpCapsuleShape
        {
            m_flags = box.m_flags | hknpShape.FlagsEnum.USE_NORMAL_TO_FIND_SUPPORT_PLANE,
            m_type = hknpShapeType.Enum.CAPSULE,
            m_dispatchType = box.m_dispatchType,
            m_convexRadius = box.m_convexRadius,
            m_vertices = [.. box.m_vertices.Select(v => new Vector4(new Vector3(v.X, v.Y, v.Z) * half + middle, v.W))],
            m_planes = [.. box.m_planes.Select(p => p with { W = p.W * half - Vector3.Dot(new Vector3(p.X, p.Y, p.Z), middle) })],
            m_faces = box.m_faces,
            m_indices = box.m_indices,
            m_a = new Vector4(middle - half * Vector3.UnitY, 0),
            m_b = new Vector4(middle + half * Vector3.UnitY, 0),
        };
        foreach (var face in capsule.m_faces)
            face.m_minHalfAngle = 4; // every face of every Elden Ring capsule
        ChrHitShapes.FitCapsule(capsule);
        return capsule;
    }

    /// <summary>
    /// The convex hull of some points as an Elden Ring polytope: one plane (normal, minus its distance) and one polygon
    /// per face, each vertex with its number in W, as in the pieces of c3060.
    /// </summary>
    public static hknpConvexPolytopeShape Polytope(IReadOnlyList<Vector3> points, float radius)
    {
        var polygons = Maps.CollisionHulls.HullPolygons(points);
        if (polygons.Count < 4)
            throw new InvalidDataException($"a hull of {points.Count} points has no volume");
        var vertices = polygons.SelectMany(p => p.Corners).Distinct().ToList();
        if (vertices.Count > 255 || polygons.Any(p => p.Corners.Count > 255))
            throw new InvalidDataException($"a hull of {vertices.Count} corners is more than a face can name");
        var shape = new hknpConvexPolytopeShape
        {
            m_flags = hknpShape.FlagsEnum.IS_CONVEX_SHAPE | hknpShape.FlagsEnum.IS_CONVEX_POLYTOPE_SHAPE
                      | hknpShape.FlagsEnum.SUPPORTS_COLLISIONS_WITH_INTERIOR_TRIANGLES | hknpShape.FlagsEnum.USE_SMALL_FACE_INDICES
                      | hknpShape.FlagsEnum.IS_SDF_EDGE_COLLISION_ENABLED,
            m_type = hknpShapeType.Enum.CONVEX_POLYTOPE,
            m_dispatchType = hknpCollisionDispatchType.Enum.CONVEX,
            m_convexRadius = radius,
            m_maxAllowedPenetration = radius * PiecePenetration,
            m_vertices = [.. vertices.Select((v, i) => new Vector4(v, BitConverter.Int32BitsToSingle(0x3F000000 | i)))],
        };
        foreach (var (normal, d, corners) in polygons)
        {
            shape.m_faces.Add(new hknpConvexPolytopeShape.Face
            {
                m_firstIndex = checked((ushort)shape.m_indices.Count),
                m_numIndices = (byte)corners.Count,
                m_minHalfAngle = HalfAngle(normal, corners, polygons),
            });
            shape.m_planes.Add(new Vector4(normal, -d));
            shape.m_indices.AddRange(corners.Select(c => (byte)vertices.IndexOf(c)));
        }
        return shape;
    }

    // Half the smallest angle between a face and the ones that share an edge with it, 255 for a right angle.
    private static byte HalfAngle(Vector3 normal, List<Vector3> corners, List<(Vector3 Normal, float D, List<Vector3> Corners)> all)
    {
        float least = MathF.PI;
        foreach (var other in all)
            if (other.Corners != corners && other.Corners.Count(corners.Contains) >= 2)
                least = MathF.Min(least, MathF.Acos(Math.Clamp(Vector3.Dot(normal, other.Normal), -1, 1)));
        return (byte)Math.Clamp(least / 2 / (MathF.PI / 2) * 255, 0, 255);
    }

    private static float Half(ushort value) => BitConverter.Int32BitsToSingle(value << 16);
}
