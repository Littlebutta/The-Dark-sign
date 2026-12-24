using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// A map seen from its sun: for every cell of a plane square to the light, how far towards the sun each kind of surface
/// reaches. A point lies in a kind's shade when that kind reaches further there than the point does, which is what a
/// shadow map holds. Used to compare the shade the port's own geometry casts with the shade DS3 baked into its lightmaps
/// (dol_00.a, the only thing that shades DS3's sun on walls and floors besides the moving shadows of characters and
/// objects), see <see cref="MapSunShadeDiag"/>.
/// </summary>
public sealed class MapSunShade
{
    /// <summary>
    /// What casts: <see cref="Front"/> and <see cref="Back"/> are the two sides of ordinary surfaces as the sun sees them
    /// (a wall modelled only on the side players see shows the sun its back, and a shadow pass that leaves backs out
    /// lets the light through it), Cut alpha-tested surfaces, Big pieces over <see cref="MapDrawParams.NoSunShadowRadius"/>,
    /// which the port keeps out of the sun's shadows, Only DS3's pieces and materials that are nothing but shadow casters,
    /// which the port leaves out, Card the port's own that carry DS3's mask (<see cref="MapSunCards"/>), and Source, on top
    /// of their kind above, the sides that face the sun of the pieces that cast in DS3 and in the port (<see cref="Casts"/>).
    /// </summary>
    public enum Caster { Front, Back, Cut, Big, Only, Card, Source }

    public static readonly int Casters = Enum.GetValues<Caster>().Length;

    /// <summary>The way to the sun for a light set's angle (elevation below 0, yaw; radians), as DS3's reflection cubes show it.</summary>
    public static Vector3 ToSun(Vector2 angle)
    {
        var (sinE, cosE) = MathF.SinCos(-angle.X);
        var (sinY, cosY) = MathF.SinCos(angle.Y);
        return new Vector3(sinY * cosE, sinE, cosY * cosE);
    }

    private readonly Vector3 _sun, _right, _up;
    private readonly float _minX, _minY;
    private readonly float[]?[] _reach = new float[]?[Casters];

    public float Cell { get; }
    public int Width { get; }
    public int Height { get; }
    public Vector3 Sun => _sun;

    /// <summary>The view over <paramref name="over"/>: cells of <paramref name="cell"/> metres, larger where the map would need more than <paramref name="maxCells"/>.</summary>
    public MapSunShade(Vector3 toSun, IEnumerable<Vector3> over, float cell, int maxCells)
    {
        _sun = Vector3.Normalize(toSun);
        _right = Vector3.Normalize(Vector3.Cross(MathF.Abs(_sun.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY, _sun));
        _up = Vector3.Cross(_sun, _right);
        float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
        foreach (var p in over)
        {
            float x = Vector3.Dot(p, _right), y = Vector3.Dot(p, _up);
            (x0, x1, y0, y1) = (MathF.Min(x0, x), MathF.Max(x1, x), MathF.Min(y0, y), MathF.Max(y1, y));
        }
        if (x0 > x1)
            (x0, x1, y0, y1) = (0, 0, 0, 0);
        double size = ((double)x1 - x0 + 2 * cell) * ((double)y1 - y0 + 2 * cell);
        Cell = MathF.Max(cell, (float)Math.Sqrt(size / maxCells));
        (_minX, _minY) = (x0 - Cell, y0 - Cell);
        Width = (int)MathF.Ceiling((x1 - x0) / Cell) + 2;
        Height = (int)MathF.Ceiling((y1 - y0) / Cell) + 2;
    }

    private float[] Reach(Caster kind)
    {
        if (_reach[(int)kind] is { } made)
            return made;
        var fresh = new float[Width * Height];
        Array.Fill(fresh, float.NegativeInfinity);
        return Interlocked.CompareExchange(ref _reach[(int)kind], fresh, null) ?? fresh;
    }

    /// <summary>What to do with each cell a triangle covers.</summary>
    public interface ITake
    {
        /// <param name="to">How far towards the sun the triangle lies at the cell's middle.</param>
        /// <param name="u">The share of the second corner there, <paramref name="v"/> the third's.</param>
        void At(int cell, float to, float u, float v);
    }

    /// <summary>Hands over the cells whose middles a triangle covers.</summary>
    public void Walk<T>(Vector3 a, Vector3 b, Vector3 c, ref T take) where T : struct, ITake
    {
        Vector3 View(Vector3 p) => new((Vector3.Dot(p, _right) - _minX) / Cell - 0.5f, (Vector3.Dot(p, _up) - _minY) / Cell - 0.5f, Vector3.Dot(p, _sun));
        var (p0, p1, p2) = (View(a), View(b), View(c));
        float area = (p1.X - p0.X) * (p2.Y - p0.Y) - (p2.X - p0.X) * (p1.Y - p0.Y);
        if (!(MathF.Abs(area) > 1e-9f))
            return;
        int x0 = (int)MathF.Ceiling(MathF.Max(0, MathF.Min(p0.X, MathF.Min(p1.X, p2.X)))), x1 = (int)MathF.Floor(MathF.Min(Width - 1, MathF.Max(p0.X, MathF.Max(p1.X, p2.X))));
        int y0 = (int)MathF.Ceiling(MathF.Max(0, MathF.Min(p0.Y, MathF.Min(p1.Y, p2.Y)))), y1 = (int)MathF.Floor(MathF.Min(Height - 1, MathF.Max(p0.Y, MathF.Max(p1.Y, p2.Y))));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float u = ((x - p0.X) * (p2.Y - p0.Y) - (p2.X - p0.X) * (y - p0.Y)) / area;
                float v = ((p1.X - p0.X) * (y - p0.Y) - (x - p0.X) * (p1.Y - p0.Y)) / area;
                if (u >= 0 && v >= 0 && u + v <= 1)
                    take.At(y * Width + x, p0.Z + u * (p1.Z - p0.Z) + v * (p2.Z - p0.Z), u, v);
            }
    }

    /// <summary>The place in the map of a point of this view: in cells, whole numbers being their middles, and towards the sun.</summary>
    public Vector3 Place(float x, float y, float to) => _right * (_minX + (x + 0.5f) * Cell) + _up * (_minY + (y + 0.5f) * Cell) + _sun * to;

    private readonly struct Farthest(float[] reach) : ITake
    {
        public void At(int cell, float to, float u, float v) => Raise(ref reach[cell], to);
    }

    /// <summary>Raises a held number to <paramref name="to"/> if that is more. Threads may do it at once.</summary>
    public static void Raise(ref float held, float to)
    {
        for (float seen = held; to > seen;)
        {
            float was = Interlocked.CompareExchange(ref held, to, seen);
            if (was.Equals(seen))
                break;
            seen = was;
        }
    }

    /// <summary>Draws a triangle into a kind's view. Threads may draw at once.</summary>
    public void Draw(Vector3 a, Vector3 b, Vector3 c, Caster kind)
    {
        var take = new Farthest(Reach(kind));
        Walk(a, b, c, ref take);
    }

    /// <summary>How far towards the sun a kind reaches in a cell; minus infinity where it has nothing.</summary>
    public float ReachOf(Caster kind, int cell) => _reach[(int)kind] is { } reach ? reach[cell] : float.NegativeInfinity;

    /// <summary>
    /// The kinds that shade a surface point (bit per <see cref="Caster"/>). A cell holds the depth at its middle, so a
    /// surface slanting away from the sun needs room not to shade itself: a cell's worth of its slope.
    /// </summary>
    public int ShadedBy(Vector3 point, Vector3 normal)
    {
        int x = (int)MathF.Floor((Vector3.Dot(point, _right) - _minX) / Cell), y = (int)MathF.Floor((Vector3.Dot(point, _up) - _minY) / Cell);
        if (x < 0 || y < 0 || x >= Width || y >= Height)
            return 0;
        float facing = Math.Clamp(MathF.Abs(Vector3.Dot(normal, _sun)), 0.05f, 1);
        float from = Vector3.Dot(point, _sun) + 0.15f + Cell * MathF.Sqrt(1 - facing * facing) / facing;
        int by = 0;
        for (int k = 0; k < Casters; k++)
            if (_reach[k] is { } reach && reach[y * Width + x] > from)
                by |= 1 << k;
        return by;
    }

    /// <summary>One caster triangle of a placed piece. Straight: its drawn side is the one (B - A) x (C - A) points to.</summary>
    public readonly record struct Face(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, bool TwoSided, Caster Kind, bool Straight = true);

    /// <summary>
    /// The triangles of a placed piece that could shade: opaque and alpha-tested surfaces by <see cref="MapModelPort.Ds3Kind"/>
    /// (the others are blended, unlit or lie on a surface), and DS3's shadow-only ones. The normal is the side drawn.
    /// </summary>
    public static IEnumerable<Face> Faces(FLVER2 flver, Matrix4x4 world, bool shadowOnly, bool big)
    {
        foreach (var mesh in flver.Meshes)
        {
            if (mesh.MaterialIndex < 0 || mesh.MaterialIndex >= flver.Materials.Count || MapStandInTrim.MainFaces(mesh) is not { } faces)
                continue;
            var material = flver.Materials[mesh.MaterialIndex];
            bool only = shadowOnly || Path.GetFileNameWithoutExtension(ItemText.Leaf(material.MTD ?? "")).Contains("shadow", StringComparison.OrdinalIgnoreCase);
            var kind = MapModelPort.Ds3Kind(material);
            if (!only && kind is not ("opaque" or "edge"))
                continue;
            var caster = only ? Caster.Only : big ? Caster.Big : kind == "edge" ? Caster.Cut : Caster.Front;
            var at = new Vector3[mesh.Vertices.Count];
            var side = new Vector3[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = Vector3.Transform(mesh.Vertices[i].Position, world);
                side[i] = mesh.Vertices[i].Normals.Count > 0 ? Vector3.TransformNormal(mesh.Vertices[i].Normal, world) : Vector3.Zero;
            }
            var idx = MapStandInTrim.Indices(mesh, faces);
            for (int i = 0; i + 2 < idx.Count; i += 3)
            {
                int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                if (a < 0 || b < 0 || c < 0 || a >= at.Length || b >= at.Length || c >= at.Length)
                    continue;
                var normal = Vector3.Cross(at[b] - at[a], at[c] - at[a]);
                bool straight = Vector3.Dot(normal, side[a] + side[b] + side[c]) >= 0;
                yield return new Face(at[a], at[b], at[c], straight ? normal : -normal, !faces.CullBackfaces, caster, straight);
            }
        }
    }

    /// <summary>Draws a face where the sun sees it: an ordinary surface by the side it shows, a two-sided one on both.</summary>
    public void Draw(in Face f)
    {
        if (f.Kind != Caster.Front)
        {
            Draw(f.A, f.B, f.C, f.Kind);
            return;
        }
        bool front = Vector3.Dot(f.Normal, _sun) > 0;
        if (front || f.TwoSided)
            Draw(f.A, f.B, f.C, Caster.Front);
        if (!front || f.TwoSided)
            Draw(f.A, f.B, f.C, Caster.Back);
    }

    /// <summary>
    /// Whether a map piece casts a shadow in play: DS3's own switch, and it is off on nearly all of them (Road of Sacrifices:
    /// all 2,542 pieces; Undead Settlement: all but 201). Their shade is in the lightmaps' masks (<see cref="MapSunCards"/>).
    /// Pieces over <see cref="MapDrawParams.NoSunShadowRadius"/> don't cast in the port whatever this says.
    /// </summary>
    public static bool Casts(MSB3.Part.MapPiece piece) => piece.ShadowSource;

    /// <summary>The pieces of a map's base state that can cast, DS3's shadow-only ones among them.</summary>
    public static List<MSB3.Part.MapPiece> Casting(MSB3 msb)
    {
        bool layerOk = MsbPort.BaseLayerMeans(msb);
        return msb.Parts.MapPieces.Where(p => MsbPort.HelperKind(p, layerOk) is null or MsbPort.ShadowOnly).ToList();
    }

    /// <summary>Hands every casting face of some pieces over, with its piece and that piece's radius, from many threads.</summary>
    public static void Each(GameArchives ds3, MapId map, IEnumerable<MSB3.Part.MapPiece> pieces, Action<string, float, Face> take) =>
        Parallel.ForEach(pieces.GroupBy(x => MapPorter.ModelNumber(x.ModelName), StringComparer.OrdinalIgnoreCase), Parallelism.Options, group =>
        {
            var path = MapPorter.Ds3MapBndPath(map, group.Key);
            if (!ds3.Contains(path))
                return;
            List<FLVER2> models;
            try { models = BND4.Read(ds3.Read(path)).Files.Where(f => FLVER2.Is(f.Bytes)).Select(f => FLVER2.Read(f.Bytes)).ToList(); }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { return; }
            foreach (var piece in group)
                foreach (var flver in models)
                {
                    var scale = piece.Scale == Vector3.Zero ? 1f : MathF.Max(MathF.Abs(piece.Scale.X), MathF.Max(MathF.Abs(piece.Scale.Y), MathF.Abs(piece.Scale.Z)));
                    float radius = Vector3.Distance(flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax) / 2 * scale;
                    foreach (var face in Faces(flver, MapStandInTrim.World(piece), piece.IsShadowOnly, radius > MapDrawParams.NoSunShadowRadius))
                        take(piece.Name, radius, face);
                }
        });
}
