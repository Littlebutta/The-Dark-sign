using System.Numerics;
using HKLib.hk2018;
using Ds3 = HKX2;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The places where an enemy leaves the walkable ground: ledges it drops off and ladders it climbs.
///
/// <b>Drops.</b> A Dark Souls III navmesh file lists them as hkaiUserEdgeSetupArray: two boxes, one over the ground at
/// either end, and which way the link may be used. The game makes edges of them while the mesh is loaded
/// (DS3 1.15.2 +0xd7bd20). Elden Ring's loader still does the same: it looks for a hkaiNavMesh, a query mediator, a
/// cluster graph and a hkaiUserEdgeSetupArray in every navmesh file (2.7.2 +0xbe4fb0) and turns the setups into edges with
/// the same steps (+0xbdac50: both boxes moved by the list entry's placement, up set to the world's, thickness 0.1). So
/// DS3's setups go over as they are, placed in the map.
/// What differs is the number each link carries. DS3's program never looks at it. Elden Ring's says what the link is
/// (+0x2e2d10): 0x2 a leap, 0x4 a drop, 0x8 a ladder, 0 plain ground, and from bit 8 up the height in 0.1 m. An enemy
/// takes a drop if its NpcThinkParam row allows it (useFall_onSearchBattle, <see cref="Enemies.AiPort.ApplySenses"/>).
///
/// <b>Ladders.</b> DS3 marks the faces between a ladder's foot and head (face data 0x4000) and only an enemy with
/// enableNaviFlg_Ladder may walk them. Elden Ring has the same mark, but its enemies climb on a link with the number 8
/// (+0xbeb100, which hands both ends to the enemy's ladder move); without one they would walk into the ladder. The link
/// is written as the game's own files keep links (m45_00): an edge pair behind the mesh's own edges, each the other's
/// opposite, with vertices of their own, named by the face's user edge fields. The marked faces themselves are closed.
/// </summary>
public static class NavmeshLinks
{
    /// <summary>DS3's face marks Elden Ring reads the same way: 0x1 closed, 0x8 and 0x200000 walked only if there is no
    /// other way (both games: 100 times the cost), 0x4000 ladder. The rest have no reader in Elden Ring (0x4, and 0x40, a
    /// ledge, which <see cref="Enemies.AiPort.ApplySenses"/> answers) or belong to doors the port doesn't switch (0x10000).</summary>
    public const int Closed = 0x1, Ladder = 0x4000, Kept = Closed | 0x8 | Ladder | 0x200000;

    public const int Drop = 0x4, Climb = 0x8;

    /// <summary>Below this a link's ends count as level: the enemy steps across.</summary>
    private const float Level = 0.4f;

    private const hkaiNavMesh.EdgeFlagBits LinkFlags = hkaiNavMesh.EdgeFlagBits.EDGE_ORIGINAL | hkaiNavMesh.EdgeFlagBits.EDGE_USER;

    /// <param name="Down">Links an enemy drops down.</param>
    /// <param name="Across">Links between ends at the same height.</param>
    /// <param name="Closed">Links left out: closed in DS3, or only usable upwards.</param>
    /// <param name="Deepest">The greatest drop in metres.</param>
    /// <param name="Marks">DS3's own numbers on the links, which its program doesn't read.</param>
    /// <param name="Askew">Links whose thin side doesn't point along the way over; a sign the boxes are read wrong.</param>
    public sealed record Drops(int Down, int Across, int Closed, float Deepest, IReadOnlyDictionary<uint, int> Marks, int Askew)
    {
        public static readonly Drops None = new(0, 0, 0, 0, new Dictionary<uint, int>(), 0);
        public int Total => Down + Across + Closed;
    }

    /// <param name="Linked">Ladders with a link from foot to head.</param>
    /// <param name="Loose">Ladders whose foot or head lies in another navmesh, or that don't rise: closed only.</param>
    public sealed record Ladders(int Linked, int Loose)
    {
        public static readonly Ladders None = new(0, 0);
    }

    /// <summary>DS3's links as Elden Ring's loader takes them, in map space; null without any.</summary>
    public static (hkaiUserEdgeSetupArray? Setups, Drops Drops) Convert(IEnumerable<Ds3.hkaiUserEdgeUtilsUserEdgeSetup> ds3, Matrix4x4 placement)
    {
        var array = new hkaiUserEdgeSetupArray();
        var marks = new SortedDictionary<uint, int>();
        int down = 0, across = 0, closed = 0, askew = 0;
        float deepest = 0;
        foreach (var link in ds3)
        {
            marks[link.m_userDataA] = marks.GetValueOrDefault(link.m_userDataA) + 1;
            var a = Box(link.m_obbA, placement);
            var b = Box(link.m_obbB, placement);
            var way = b.m_transform.Translation - a.m_transform.Translation;
            var direction = (hkaiUserEdgeUtils.UserEdgeDirection)(int)link.m_direction;
            // DS3's enemies fall off ledges; nothing takes them back up.
            if (way.Y > Level)
                direction &= ~hkaiUserEdgeUtils.UserEdgeDirection.USER_EDGE_A_TO_B;
            if (way.Y < -Level)
                direction &= ~hkaiUserEdgeUtils.UserEdgeDirection.USER_EDGE_B_TO_A;
            if (direction == hkaiUserEdgeUtils.UserEdgeDirection.USER_EDGE_BLOCKED)
            {
                closed++;
                continue;
            }
            float height = MathF.Abs(way.Y);
            bool drop = height > Level;
            if (drop)
                down++;
            else
                across++;
            deepest = MathF.Max(deepest, drop ? height : 0);
            var flat = new Vector3(way.X, 0, way.Z);
            var thin = new Vector3(a.m_transform.M31, a.m_transform.M32, a.m_transform.M33);
            if (flat.Length() > 0.2f && MathF.Abs(Vector3.Dot(Vector3.Normalize(flat), thin)) < 0.5f)
                askew++;
            uint number = drop ? Drop | (uint)Math.Clamp((int)MathF.Round(height * 10), 0, 0x7F) << 8 : 0;
            array.m_edgeSetups.Add(new hkaiUserEdgeUtils.UserEdgeSetup
            {
                m_obbA = a, m_obbB = b,
                m_userDataA = number, m_userDataB = number,
                m_costAtoB = link.m_costAtoB, m_costBtoA = link.m_costBtoA,
                m_worldUpA = Vector4.UnitY, m_worldUpB = Vector4.UnitY,
                m_direction = direction,
                m_space = hkaiUserEdgeUtils.UserEdgeSetupSpace.USER_EDGE_SPACE_WORLD,
                m_forceAlign = link.m_forceAlign,
            });
        }
        return (array.m_edgeSetups.Count > 0 ? array : null, new Drops(down, across, closed, deepest, marks, askew));
    }

    /// <summary>A box moved by a placement: a scale goes into its size, so its axes stay of length 1.</summary>
    private static hkaiUserEdgeUtils.Obb Box(Ds3.hkaiUserEdgeUtilsObb box, Matrix4x4 placement)
    {
        var t = box.m_transform;
        var x = Vector3.TransformNormal(new Vector3(t.M11, t.M12, t.M13), placement);
        var y = Vector3.TransformNormal(new Vector3(t.M21, t.M22, t.M23), placement);
        var z = Vector3.TransformNormal(new Vector3(t.M31, t.M32, t.M33), placement);
        var at = Vector3.Transform(new Vector3(t.M41, t.M42, t.M43), placement);
        var half = box.m_halfExtents * new Vector4(x.Length(), y.Length(), z.Length(), 1);
        (x, y, z) = (Unit(x, Vector3.UnitX), Unit(y, Vector3.UnitY), Unit(z, Vector3.UnitZ));
        return new hkaiUserEdgeUtils.Obb
        {
            m_transform = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1),
            m_halfExtents = half,
        };

        static Vector3 Unit(Vector3 v, Vector3 none) => v.Length() > 1e-6f ? Vector3.Normalize(v) : none;
    }

    /// <summary>
    /// Gives every ladder of a placed mesh its link and closes its faces. A ladder is a patch of joined faces with the
    /// ladder mark; its foot and head are the lowest and the highest edge it shares with ground around it.
    /// </summary>
    public static Ladders AddLadders(hkaiNavMesh mesh)
    {
        int stride = mesh.m_faceDataStriding;
        bool Marked(int face) => (mesh.m_faceData[face * stride] & Ladder) != 0;
        var seen = new HashSet<int>();
        var links = new List<(int Face, Vector4 A, Vector4 B, int Partner)>();
        int loose = 0;
        for (int start = 0; start < mesh.m_faces.Count; start++)
        {
            if (!Marked(start) || !seen.Add(start))
                continue;
            var patch = new List<int> { start };
            (int Face, int Edge, float Height)? foot = null, head = null;
            for (int i = 0; i < patch.Count; i++)
            {
                var face = mesh.m_faces[patch[i]];
                for (int e = face.m_startEdgeIndex; e < face.m_startEdgeIndex + face.m_numEdges; e++)
                {
                    var edge = mesh.m_edges[e];
                    if (edge.m_oppositeFace >= mesh.m_faces.Count || edge.m_oppositeEdge >= mesh.m_edges.Count
                        || edge.m_flags.HasFlag(hkaiNavMesh.EdgeFlagBits.EDGE_EXTERNAL_OPPOSITE))
                        continue;
                    int next = (int)edge.m_oppositeFace;
                    if (Marked(next))
                    {
                        if (seen.Add(next))
                            patch.Add(next);
                        continue;
                    }
                    if ((mesh.m_faceData[next * stride] & Closed) != 0)
                        continue;
                    float height = (mesh.m_vertices[edge.m_a].Y + mesh.m_vertices[edge.m_b].Y) / 2;
                    if (foot is null || height < foot.Value.Height)
                        foot = (next, (int)edge.m_oppositeEdge, height);
                    if (head is null || height > head.Value.Height)
                        head = (next, (int)edge.m_oppositeEdge, height);
                }
            }
            foreach (int f in patch)
                mesh.m_faceData[f * stride] |= Closed;
            if (foot is not { } low || head is not { } high || high.Height - low.Height < 1)
            {
                loose++;
                continue;
            }
            var (lowEdge, highEdge) = (mesh.m_edges[low.Edge], mesh.m_edges[high.Edge]);
            links.Add((low.Face, mesh.m_vertices[lowEdge.m_a], mesh.m_vertices[lowEdge.m_b], links.Count + 1));
            links.Add((high.Face, mesh.m_vertices[highEdge.m_a], mesh.m_vertices[highEdge.m_b], links.Count - 1));
        }
        if (links.Count == 0)
            return new Ladders(0, loose);

        // A face names its links as one run of edges, so they are written face by face.
        var order = Enumerable.Range(0, links.Count).OrderBy(i => links[i].Face).ToList();
        var edgeOf = new int[links.Count];
        for (int i = 0; i < order.Count; i++)
            edgeOf[order[i]] = mesh.m_edges.Count + i;
        if (mesh.m_edgeDataStriding == 0)
            mesh.m_edgeDataStriding = 1;
        while (mesh.m_edgeData.Count < mesh.m_edges.Count * mesh.m_edgeDataStriding)
            mesh.m_edgeData.Add(0);
        foreach (int i in order)
        {
            var link = links[i];
            var face = mesh.m_faces[link.Face];
            if (face.m_numUserEdges++ == 0)
                face.m_startUserEdgeIndex = edgeOf[i];
            mesh.m_edges.Add(new hkaiNavMesh.Edge
            {
                m_a = mesh.m_vertices.Count, m_b = mesh.m_vertices.Count + 1,
                m_oppositeEdge = (uint)edgeOf[link.Partner], m_oppositeFace = (uint)links[link.Partner].Face,
                m_flags = LinkFlags, m_userEdgeCost = 0,
            });
            mesh.m_vertices.Add(link.A);
            mesh.m_vertices.Add(link.B);
            mesh.m_edgeData.Add(Climb);
            for (int k = 1; k < mesh.m_edgeDataStriding; k++)
                mesh.m_edgeData.Add(0);
        }
        return new Ladders(links.Count / 2, loose);
    }
}
