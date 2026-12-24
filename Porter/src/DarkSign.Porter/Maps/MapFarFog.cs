using System.Globalization;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's own fog on far scenery. DS3 gives a map piece a fog row of its own (its part's FogParamID): the far seas and
/// towers of the High Wall and Lothric Castle (300, 310), the domes of Irithyll, the Undead Settlement and the Ringed
/// City, Irithyll's far mountains. Elden Ring has one fog for a whole view, which takes DS3's row 0 (<see cref="Ds3Fog"/>),
/// so those pieces were drawn under the wrong one. The worst is Irithyll: its row 0 hides 0.7 of what is far, and its
/// dome, whose row has no distance fog, would be a bright teal instead of a night sky.
/// <para>
/// <b>How.</b> Elden Ring's fog can't be switched off for one piece: every map shader adds it. It can be taken off again.
/// The piece is drawn as before and comes out as <c>scene * T + F</c> (T what the fog lets through, F the fog's own light).
/// More copies of its meshes follow, all on Elden Ring's legacy unlit material (GXFlver_Col), whose shader adds the
/// same F:
/// <list type="number">
/// <item><b>DS3's fog</b>: a white copy in the colour of the row's distance fog, mixed over the piece by that fog's share at
/// each vertex, and a second one for its height fog, in DS3's own order. One copy can't do for both: GXFlver_Col takes a
/// vertex's alpha but not its colour, so a mesh has one colour. Lothric Castle's cliff over the Undead Settlement (m009210,
/// 480 m tall) got the average of the bright mist at its foot and the dark haze at its top, twice too bright where it is
/// seen (3101954, build b1224c).</item>
/// <item><b>the take-off</b>: a black copy that is subtracted (g_BlendMode 5). A black surface under fog is F alone, so
/// this leaves <c>scene * T</c>, whatever F is. Elden Ring draws its own eclipse sun this way
/// (Eclipsesun_M[A]_al_NoLight).</item>
/// </list>
/// T is undone in the piece's strength when it is unlit, and in the fog copy's share when it is lit.
/// </para>
/// <para>
/// DS3's side is <see cref="Ds3Fog"/>'s formula, read from its shader and frame captures: the distance fog, then the height
/// fog over it. Elden Ring's own fog has at most a layer of it (<see cref="Ds3HeightFog"/>); a copy has all of it.
/// </para>
/// <para>
/// <b>Mist that grows upwards.</b> On a few maps row 0 itself has a height fog that thickens with height: it lays a quarter of its light
/// over Farron Keep's sky, less over the Grand Archives', and darkens Filianore's Rest's. Elden Ring's fog has nothing of the
/// kind, so there the far pieces in row 0 are drawn in it the same way (only models used once: a copy fits one place).
/// </para>
/// <para>
/// A copy's fog is fixed, while the camera moves: it is right for scenery far enough away. Which pieces those are is
/// worked out (<see cref="Of"/>): the fixed fog must come closer to DS3's than Elden Ring's row 0 does, from the middle
/// of the played area and from both its ends. Pieces of rooms with a fog row of their own don't pass, and keep row 0.
/// </para>
/// </summary>
public static class MapFarFog
{
    /// <summary>The template kind of the take-off copy; the fog copy is an ordinary "nolight-blend".</summary>
    public const string TakeOffKind = "nolight-sub";

    /// <summary>The white texture both copies are drawn with, in every area's texture binder.</summary>
    public const string White = "DKS_white_a";

    /// <summary>What the take-off copy sets in its MATBIN: subtracted, as Elden Ring's Eclipsesun_M[A]_al_NoLight.</summary>
    public static readonly (string Name, object Value)[] TakeOffParams = [("g_BlendMode", 5), ("g_GX_bDisableDepthWrite", true)];

    /// <summary>The brightness of far scenery that the row's colour is taken at (its contrast dims it with the scene), in
    /// DS3's light before exposure: skies and sunlit far land are 0.1 to 0.4.</summary>
    public const float SceneLuma = 0.2f;

    /// <summary>How much closer to the eye each copy lies than the one it covers, as a share of the distance.</summary>
    public const float Closer = 0.002f;

    /// <summary>The least change of light (DS3's, before exposure) worth two more copies.</summary>
    public const float Worth = 0.005f;

    /// <summary>The least share of a mist that grows upwards worth giving far scenery in row 0.</summary>
    public const float LeastMist = 0.05f;

    /// <summary>One fog row of DS3's draw params: its distance fog and the height fog over it (<see cref="Ds3Fog"/>).</summary>
    public sealed record Row(Ds3Fog.Row Distance, Ds3Fog.HeightRow? Height, float MapHeight)
    {
        /// <summary>The share both fogs hide together, and the light they give (before exposure) over a scene of a brightness.</summary>
        public (float Share, Vector3 Light) At(float distance, float y, float luma = SceneLuma)
        {
            var (d, h) = SharesAt(distance, y);
            var (haze, mist) = Lights(luma);
            return (1 - (1 - d) * (1 - h), haze * (d * (1 - h)) + mist * h);
        }

        /// <summary>The share each fog hides: the distance fog, and the height fog of what is left.</summary>
        public (float Distance, float Height) SharesAt(float distance, float y) =>
            (Ds3Fog.CurveOf(Distance).Amount(distance), Height is { } row ? Ds3Fog.Height(row, MapHeight).Amount(y) : 0);

        /// <summary>The light each fog gives where it hides everything (before exposure), over a scene of a brightness.</summary>
        public (Vector3 Distance, Vector3 Height) Lights(float luma = SceneLuma) =>
            (Ds3Fog.Target(Distance.Colour, Distance.Contrast, luma), Height is { } row ? Ds3Fog.Target(row.Colour, Distance.Contrast, luma) : Vector3.Zero);

        /// <summary>Reads a row, or null when the file doesn't have it.</summary>
        public static Row? Read(GPARAM ds3, int id, float mapHeight) =>
            MapAtmosphere.Group(ds3, "Fog") is { } fog && Ds3Fog.Read(fog, id) is { } row ? new Row(row, Ds3Fog.ReadHeight(fog, id), mapHeight) : null;
    }

    /// <summary>The fog of one model: the row its parts name, where it stands and where it is seen from.</summary>
    /// <param name="Fog">Elden Ring's own fog there, as the port writes it.</param>
    /// <param name="Place">A part's place in the map.</param>
    /// <param name="Eye">The middle of the played area.</param>
    /// <param name="Reach">How far the player gets from it.</param>
    /// <param name="Mist">The layer of the map's own file, if it has one.</param>
    public sealed record Piece(int RowId, Row Own, Row Map, Ds3Fog.ErFog Fog, Matrix4x4 Place, Vector3 Eye, float Reach, Ds3HeightFog.Layer? Mist = null)
    {
        /// <summary>T: what Elden Ring's fog lets through at a distance and height (the eye's own when none is given). Everything
        /// here takes it from this one place, and it is the port's formula.</summary>
        public float Through(float distance, float? y = null) => (float)(1 - Ds3HeightFog.Hidden(Fog, Mist, Eye.Y, y ?? Eye.Y, distance));
    }

    /// <summary>
    /// How much of the row's two fogs the copies draw. An unlit piece is made stronger by what Elden Ring's fog hides, so it
    /// takes both whole. A lit one can't be, so what Elden Ring's fog hides already counts towards them.
    /// </summary>
    /// <param name="distance">The distance fog's share, and <paramref name="height"/> the height fog's over it.</param>
    private static (float Distance, float Height) Parts(float distance, float height, float through, bool lit)
    {
        if (!lit)
            return (1, 1);
        // What is left of the scene should be (1 - distance)(1 - height), and is through * (1 - copy 1)(1 - copy 2).
        static float Part(float want, float have, float share) => share < 1e-6f || have < 1e-6f ? 1 : Math.Clamp((1 - want / have) / share, 0.1f, 1);
        float first = Part(1 - distance, through, distance);
        return (first, Part((1 - distance) * (1 - height), through * (1 - first * distance), height));
    }

    /// <summary>What one model's copies are drawn with.</summary>
    /// <param name="Lift">The strength an unlit piece gains, so that the fog's T cancels.</param>
    public sealed record Plan(Piece Piece, float Distance, float Through, float Lift)
    {
        /// <summary>The fog copies of a mesh, the first drawn first: each one's colour before the port's unlit strength, and
        /// each vertex's share. Empty when DS3's row gives this mesh nothing.</summary>
        public IReadOnlyList<(Vector3 Colour, float[] Shares)> Covers(IReadOnlyList<Vector3> positions, bool lit)
        {
            var covers = new List<(Vector3, float[])>(2);
            if (positions.Count == 0)
                return covers;
            var at = positions.Select(p => Vector3.Transform(p, Piece.Place)).Select(p => Piece.Own.SharesAt(Vector3.Distance(p, Piece.Eye), p.Y)).ToList();
            var (distance, height) = Parts(at.Average(x => x.Distance), at.Average(x => x.Height), Through, lit);
            var (haze, mist) = Piece.Own.Lights();
            void Add(Vector3 light, float part, Func<(float Distance, float Height), float> share)
            {
                if (at.Average(share) >= 1e-3f)
                    covers.Add((light / (part * Through), at.Select(x => share(x) * part).ToArray()));
            }
            Add(haze, distance, x => x.Distance);
            Add(mist, height, x => x.Height);
            return covers;
        }
    }

    /// <summary>
    /// Where the player gets to in a DS3 map: the middle of its enemies' and players' places, and the distance within which
    /// nine in ten of them stand.
    /// </summary>
    public static (Vector3 Eye, float Reach) PlayedArea(MSB3 ds3Msb)
    {
        var at = ds3Msb.Parts.Enemies.Select(e => e.Position).Concat(ds3Msb.Parts.Players.Select(p => p.Position)).ToList();
        if (at.Count == 0)
            return (Vector3.Zero, 0);
        float Middle(Func<Vector3, float> axis) => at.Select(axis).Order().ElementAt(at.Count / 2);
        var eye = new Vector3(Middle(p => p.X), Middle(p => p.Y), Middle(p => p.Z));
        return (eye, at.Select(p => Vector3.Distance(p, eye)).Order().ElementAt(at.Count * 9 / 10));
    }

    /// <summary>
    /// The models of a map whose parts name a fog row of their own that differs from row 0, by model number, and where row 0 has a
    /// mist that grows upwards the models used once in it. A model whose parts name several rows is left to row 0 (rooms'
    /// pieces; no far piece does).
    /// </summary>
    public static Dictionary<string, Piece> Pieces(MSB3 ds3Msb, GPARAM ds3, Func<string, string> modelNumber) =>
        Pieces(ds3Msb, ds3, ds3Msb.Parts.MapPieces.Select(p => (modelNumber(p.ModelName), p.Gparam.FogParamID, (MSB3.Part)p)));

    /// <summary>The same for any of the map's parts (its objects: <see cref="MapObjectViews"/>), each with its model and fog row.</summary>
    public static Dictionary<string, Piece> Pieces(MSB3 ds3Msb, GPARAM ds3, IEnumerable<(string Model, int Row, MSB3.Part Part)> all)
    {
        var pieces = new Dictionary<string, Piece>(StringComparer.OrdinalIgnoreCase);
        float mapHeight = MapNavmesh.MapOffset(ds3Msb)?.Translation.Y ?? 0;
        if (Row.Read(ds3, 0, mapHeight) is not { } map)
            return pieces;
        bool upwards = map.Height is { } height && Ds3Fog.Height(height, mapHeight) is { Slope: > 0, Strength: > LeastMist };
        var er = Ds3Fog.ToEldenRing(Ds3Fog.CurveOf(map.Distance));
        var (eye, reach) = PlayedArea(ds3Msb);
        var mist = new Lazy<Ds3HeightFog.Layer?>(() => MapMist.Built != MapMist.Form.Layer ? null : Ds3HeightFog.For(Ds3HeightFog.Places.Of(ds3Msb), 0, ds3).Layer);
        foreach (var parts in all.GroupBy(p => p.Model, StringComparer.OrdinalIgnoreCase))
        {
            var rows = parts.Select(p => p.Row).Distinct().ToList();
            if (rows is [<= 0] && upwards && parts.Select(p => p.Part).ToList() is [MSB3.Part.MapPiece])
                rows[0] = 0;
            else if (rows is not [> 0])
                continue;
            if (Row.Read(ds3, rows[0], mapHeight) is not { } own || own == map && rows[0] > 0)
                continue;
            // Several parts of one model share its vertices: the one at the middle distance stands for them.
            var place = parts.Select(p => p.Part).OrderBy(p => Vector3.Distance(p.Position, eye)).ElementAt(parts.Count() / 2);
            pieces[parts.Key] = new Piece(rows[0], own, map, er, MapStandInTrim.World(place), eye, reach, mist.Value);
        }
        return pieces;
    }

    /// <summary>
    /// How a model's own fog is drawn, or null when Elden Ring's row 0 does better: the piece is too near for a fog that
    /// doesn't follow the camera, or both rows look alike there.
    /// </summary>
    public static Plan? Of(Piece piece, IReadOnlyCollection<Vector3> positions, bool lit)
    {
        if (positions.Count == 0)
            return null;
        var at = positions.Select(p => Vector3.Transform(p, piece.Place)).Select(p => (Distance: Vector3.Distance(p, piece.Eye), p.Y)).OrderBy(x => x.Distance).ToList();
        var (distance, y) = at[at.Count / 2];
        float through = piece.Through(distance, y);
        if (through <= 0.02f)
            return null;
        var plan = new Plan(piece, distance, through, lit ? 1 : 1 / through);
        var (_, light) = piece.Own.At(distance, y);
        var (haze, mist) = piece.Own.SharesAt(distance, y);
        var (hazePart, mistPart) = Parts(haze, mist, through, lit);
        float left = (1 - haze * hazePart) * (1 - mist * mistPart);
        double without = 0, with = 0;
        foreach (var d in new[] { MathF.Max(0, distance - piece.Reach), distance, distance + piece.Reach })
        {
            float t = piece.Through(d, y);
            // Over dark, middle and bright scenery: a fog as bright as the scene would hide how much of it is wrong.
            foreach (float luma in new[] { SceneLuma / 4, SceneLuma, SceneLuma * 3 })
            {
                var scene = new Vector3(luma);
                var (wantShare, wantLight) = piece.Own.At(d, y, luma);
                var want = scene * (1 - wantShare) + wantLight;
                without += Vector3.Distance(scene * t + Ds3Fog.Target(piece.Map.Distance.Colour, piece.Map.Distance.Contrast, luma) * (1 - t), want);
                with += Vector3.Distance(scene * (t * plan.Lift * left) + light * (t / through), want);
            }
        }
        return without / 9 > Worth && with < 0.7 * without ? plan : null;
    }

    /// <summary>What was done, for the port log.</summary>
    public sealed class Stats
    {
        public readonly SortedDictionary<string, string> Drawn = new(StringComparer.OrdinalIgnoreCase);
        public readonly SortedSet<string> Kept = new(StringComparer.OrdinalIgnoreCase);
        public int Meshes;

        public void Add(string model, Plan plan, int meshes)
        {
            Meshes += meshes;
            var (share, _) = plan.Piece.Own.At(plan.Distance, Vector3.Transform(Vector3.Zero, plan.Piece.Place).Y);
            Drawn[model] = string.Create(CultureInfo.InvariantCulture, $"row {plan.Piece.RowId} at {plan.Distance:0} m: DS3 hides {share:0.##}, the map's fog {1 - plan.Through:0.##}");
        }

        public string Summary =>
            $"far fog: {Drawn.Count} models in the fog row DS3 gives them ({Meshes} meshes more)" + (Drawn.Count > 0 ? ": " + string.Join("; ", Drawn.Take(16).Select(d => $"{d.Key} {d.Value}")) + (Drawn.Count > 16 ? "; ..." : "") : "")
            + $"; {Kept.Count} with a row of their own stay in the map's (near, or alike there)";
    }
}
