using System.Numerics;
using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Moves DS3's hair, eyebrows and beards from DS3's head onto Elden Ring's. The two heads have the same size and place
/// but not the same surface: 0.7 mm apart at half of the face, up to 3 mm at the nose, mouth and brow (measured
/// 2026-12-24, both games' head 0). DS3 draws eyebrows, stubble and hairlines as thin sheets 0.6 mm above its skin, so a
/// fifth of an eyebrow and a third of a beard's sheet would lie inside Elden Ring's head. Every vertex keeps its height
/// above the skin: it moves along the skin's normal by the difference, less the further it is from the head.
/// </summary>
public sealed class HeadFit
{
    /// <summary>The masks of a head's skin in both games: the face (00 to 02), the scalp and ears (03), the neck (04, 05).</summary>
    private const int LastSkinMask = 5;

    // A vertex this near the skin moves all the way, one this far not at all; none moves more than the third (metres).
    private const float Near = 0.005f, Far = 0.025f, Most = 0.005f;

    private readonly Surface _from, _to;

    /// <param name="from">The DS3 models that make up the head the parts were made on, <paramref name="to"/> Elden Ring's.</param>
    public HeadFit(IEnumerable<FLVER2> from, IEnumerable<FLVER2> to) => (_from, _to) = (new Surface(from), new Surface(to));

    /// <summary>DS3's head 0 with its scalp and neck, which are part of the body, and Elden Ring's head 0, which has its own.</summary>
    public static HeadFit Read(GameArchives ds3, GameArchives er)
    {
        static FLVER2 Model(GameArchives game, string path) => FLVER2.Read(BND4.Read(game.Read(path)).Files.First(f => FLVER2.Is(f.Bytes)).Bytes);
        return new([Model(ds3, "/parts/fg_a_0100.partsbnd.dcx"), Model(ds3, "/parts/fc_m_0000.partsbnd.dcx")], [Model(er, "/parts/fg_a_0100.partsbnd.dcx")]);
    }

    /// <summary>Where a point of a DS3 part goes.</summary>
    public Vector3 Move(Vector3 point)
    {
        if (_from.Height(point) is not { } before || _to.Height(point) is not { } now)
            return point;
        float share = Math.Clamp((Far - MathF.Abs(before.Height)) / (Far - Near), 0, 1);
        return point + now.Normal * Math.Clamp(before.Height - now.Height, -Most, Most) * share;
    }

    /// <summary>Moves a part's vertices.</summary>
    public void Move(FLVER2 flver) =>
        Parallel.ForEach(flver.Meshes.SelectMany(mesh => mesh.Vertices), Parallelism.Options, vertex => vertex.Position = Move(vertex.Position));

    private const int TriHeader = 64;

    /// <summary>
    /// Moves the vertices of a FaceGen .tri file, the shape the face's sliders start from. It looks the other way than the
    /// model does: its Z is the model's turned round.
    /// </summary>
    public byte[] Move(byte[] tri)
    {
        if (!tri.AsSpan(0, 8).SequenceEqual("FRTRI003"u8))
            throw new InvalidDataException("not a FaceGen .tri file");
        var moved = (byte[])tri.Clone();
        for (int i = 0, count = BitConverter.ToInt32(tri, 8); i < count; i++)
        {
            float At(int axis) => BitConverter.ToSingle(tri, TriHeader + (i * 3 + axis) * 4);
            var p = Move(new Vector3(At(0), At(1), -At(2)));
            foreach (var (axis, value) in new[] { (0, p.X), (1, p.Y), (2, -p.Z) })
                BitConverter.TryWriteBytes(moved.AsSpan(TriHeader + (i * 3 + axis) * 4), value);
        }
        return moved;
    }

    /// <summary>A head's skin, sorted into cubes so that the triangle nearest to a point is found among a few.</summary>
    private sealed class Surface
    {
        private const float Cube = 0.01f;
        private readonly record struct Corner(Vector3 Position, Vector3 Normal);
        private readonly List<(Corner A, Corner B, Corner C)> _triangles = [];
        private readonly Dictionary<(int, int, int), List<int>> _cubes = [];

        public Surface(IEnumerable<FLVER2> models)
        {
            foreach (var flver in models)
                foreach (var mesh in flver.Meshes)
                {
                    var name = flver.Materials[mesh.MaterialIndex].Name;
                    if (ChrModel.MaskPrefix(name) is not { Length: > 0 } prefix || int.Parse(prefix.Trim('#')) > LastSkinMask || name.Length > prefix.Length
                        || mesh.FaceSets.FirstOrDefault(f => f.Flags == FLVER2.FaceSet.FSFlags.None) is not { } faces)
                        continue;
                    var corners = mesh.Vertices.Select(v => new Corner(v.Position, v.Normal)).ToList();
                    var indices = faces.Triangulate(true);
                    for (int i = 0; i + 2 < indices.Count; i += 3)
                        Add(corners[indices[i]], corners[indices[i + 1]], corners[indices[i + 2]]);
                }
            if (_triangles.Count == 0)
                throw new InvalidDataException("the head has no skin");
        }

        private static int At(float v) => (int)MathF.Floor(v / Cube);

        private void Add(Corner a, Corner b, Corner c)
        {
            var (min, max) = (Vector3.Min(a.Position, Vector3.Min(b.Position, c.Position)), Vector3.Max(a.Position, Vector3.Max(b.Position, c.Position)));
            for (int x = At(min.X); x <= At(max.X); x++)
                for (int y = At(min.Y); y <= At(max.Y); y++)
                    for (int z = At(min.Z); z <= At(max.Z); z++)
                        (_cubes.TryGetValue((x, y, z), out var held) ? held : _cubes[(x, y, z)] = []).Add(_triangles.Count);
            _triangles.Add((a, b, c));
        }

        /// <summary>How far above the skin a point is (below: negative), and the skin's normal there; null further than <see cref="Far"/> from it.</summary>
        public (float Height, Vector3 Normal)? Height(Vector3 point)
        {
            float best = Far * Far;
            (float, Vector3)? found = null;
            var (cx, cy, cz) = (At(point.X), At(point.Y), At(point.Z));
            for (int ring = 0; ring * Cube <= Far + Cube; ring++)
            {
                // What the cubes of this ring hold is at least this far away.
                if (ring > 1 && (ring - 1) * Cube * ((ring - 1) * Cube) > best)
                    break;
                for (int x = -ring; x <= ring; x++)
                    for (int y = -ring; y <= ring; y++)
                        for (int z = -ring; z <= ring; z++)
                            if (Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z))) == ring && _cubes.TryGetValue((cx + x, cy + y, cz + z), out var held))
                                foreach (var index in held)
                                {
                                    var (a, b, c) = _triangles[index];
                                    var weights = Nearest(point, a.Position, b.Position, c.Position);
                                    var foot = a.Position * weights.X + b.Position * weights.Y + c.Position * weights.Z;
                                    if (Vector3.DistanceSquared(point, foot) is var distance && distance < best)
                                    {
                                        var normal = Vector3.Normalize(a.Normal * weights.X + b.Normal * weights.Y + c.Normal * weights.Z);
                                        if (float.IsNaN(normal.X))
                                            continue;
                                        best = distance;
                                        found = (Vector3.Dot(point - foot, normal), normal);
                                    }
                                }
            }
            return found;
        }

        // The point of a triangle nearest to p, as shares of its corners (Ericson, Real-Time Collision Detection, 5.1.5).
        private static Vector3 Nearest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0)
                return Vector3.UnitX;
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3)
                return Vector3.UnitY;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0)
                return new(1 - d1 / (d1 - d3), d1 / (d1 - d3), 0);
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6)
                return Vector3.UnitZ;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0)
                return new(1 - d2 / (d2 - d6), 0, d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                return (d4 - d3) / (d4 - d3 + (d5 - d6)) is var w ? new(0, 1 - w, w) : default;
            float sum = va + vb + vc;
            return new(va / sum, vb / sum, vc / sum);
        }
    }
}
