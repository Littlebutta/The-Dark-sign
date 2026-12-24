using System.Numerics;
using BCnEncoder.Shared;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>Offline checks for the cards that carry DS3's baked shade (<see cref="MapSunCards"/>).</summary>
public static partial class MapPortChecks
{
    private static IEnumerable<(string Name, Action Test)> SunCardChecks()
    {
        yield return ("baked shade: cards shade what DS3's mask keeps dark, whoever stands on it, and nothing DS3 has in the sun", SunCards);
        yield return ("baked shade: a straight edge between shade and sun takes a few cards, whichever way it runs", SunCardEdges);
        yield return ("baked shade: each sun gets cards around the floors that name it", SunCardSuns);
        yield return ("baked shade: cards are placed as pieces drawn only into the sun's shadow, their drawn side to the sun", SunCardPieces);
    }

    /// <summary>A mask that is dark in the left half, one that is lit and one that is dark.</summary>
    private static MapSurfaceLight.Image MaskImage(Func<int, byte> alpha) =>
        new(Enumerable.Range(0, 64).Select(i => new ColorRgba32(0, 0, 0, alpha(i % 8))).ToArray(), 8, 8, Vector3.One, false);

    /// <param name="backwards">The surfaces come in the other order, as threads may hand them over.</param>
    /// <param name="roof">A piece that casts hangs over a part of the dark half.</param>
    private static (List<MapSunCards.Card> Cards, MapSunCards.Tally Tally, Vector3 Sun) CardFloor(bool backwards = false, bool roof = false)
    {
        // A sun 45 degrees up over +x. A 40 x 40 m floor, dark in DS3 up to x = 0 and lit from there; over it a lit ledge
        // over the dark half, a dark one over the lit half; and a dark speck far off. None of them casts.
        var sun = MapSunShade.ToSun(new Vector2(-MathF.PI / 4, MathF.PI / 2));
        (Vector3, Vector3, Vector3, Vector3) Level(float x0, float x1, float z0, float z1, float y) => (new(x0, y, z0), new(x1, y, z0), new(x1, y, z1), new(x0, y, z1));
        var floor = Level(-20, 20, 0, 40, 0);
        var sheet = new MapSunCards.Sheet(sun, [new(-30, -1, -5), new(40, 6, 45), new(-30, 6, -5), new(40, -1, 45)], 0.25f, 4_000_000, _ => true);
        void Quad((Vector3 A, Vector3 B, Vector3 C, Vector3 D) q, Action<Vector3, Vector3, Vector3, Vector2, Vector2, Vector2> take)
        {
            take(q.A, q.B, q.C, new(0, 0), new(1, 0), new(1, 1));
            take(q.A, q.C, q.D, new(0, 0), new(1, 1), new(0, 1));
        }
        if (roof)
            Quad(Level(-18, -14, 20, 24, 2), (a, b, c, _, _, _) => sheet.Cast(new MapSunShade.Face(a, b, c, Vector3.UnitY, false, MapSunShade.Caster.Front)));
        void Surface((Vector3, Vector3, Vector3, Vector3) q, MapSurfaceLight.Image mask) => Quad(q, (a, b, c, ua, ub, uc) => sheet.Receive(a, b, c, Vector3.UnitY, mask, ua, ub, uc));
        List<Action> surfaces =
        [
            () => Surface(floor, MaskImage(x => x < 4 ? (byte)0 : (byte)255)),
            () => Surface(Level(-12, -8, 10, 14, 3), MaskImage(_ => 255)),
            () => Surface(Level(8, 12, 10, 14, 3), MaskImage(_ => 0)),
            () => Surface(Level(30, 30.5f, 0, 0.5f, 0), MaskImage(_ => 0)),
        ];
        if (backwards)
            surfaces.Reverse();
        foreach (var surface in surfaces)
            surface();
        var tally = new MapSunCards.Tally();
        return (sheet.Cards(tally), tally, sun);
    }

    private static void SunCards()
    {
        var (cards, tally, sun) = CardFloor();
        Expect(cards.All(c => c.Corners.Length is >= 3 and <= 8), "cards are small polygons");
        var view = new MapSunShade(sun, [new(-30, -1, -5), new(40, 6, 45), new(-30, 6, -5), new(40, -1, 45)], 0.05f, 40_000_000);
        foreach (var card in cards)
            for (int k = 2; k < card.Corners.Length; k++)
                view.Draw(card.Corners[0], card.Corners[k - 1], card.Corners[k], MapSunShade.Caster.Card);
        bool Shaded(float x, float y, float z) => view.ShadedBy(new Vector3(x, y, z), Vector3.UnitY) != 0;
        int wrong = 0, spots = 0;
        var last = "";
        for (float x = -19.9f; x < 20; x += 0.23f)
            for (float z = 0.3f; z < 39.7f; z += 0.23f)
            {
                if (MathF.Abs(x) < 0.1f)
                    continue;
                spots++;
                if (Shaded(x, 0, z) != x < 0)
                    (wrong, last) = (wrong + 1, $"{x:0.00} {z:0.00}");
            }
        Expect(wrong == 0, $"the floor is dark up to x = 0 and lit from there: {wrong} of {spots} spots wrong ({last})");
        Expect(Shaded(-10, 1.8f, 30) && Shaded(-17, 1.8f, 30) && !Shaded(4, 1.8f, 30), "who stands in the dark half is shaded, who stands in the lit one isn't");
        Expect(!Shaded(-10, 3, 12) && !Shaded(-11.5f, 3, 13.5f), "the lit ledge over the dark half stays in the sun, its cards hang below it");
        Expect(tally.Specks == 1 && tally.Before is [0, 0, > 8 and < 14, 0] && tally.Shaded > 800 * sun.Y && tally.Shaded < 830 * sun.Y,
            $"{tally.Specks} specks, {string.Join("/", tally.Before)} m2 left before lit ground, {tally.Shaded:0.0} m2 shaded");
        Expect(tally.Whole < 200, $"{tally.Whole} whole cards for 400 m2 cells of 0.25 m");
        Expect(!Shaded(10, 0, 12), "no card before the dark ledge, which would shade the lit ground behind it");
        var (other, otherTally, _) = CardFloor(backwards: true);
        Expect(other.Count == cards.Count && other.Zip(cards).All(p => p.First.Corners.SequenceEqual(p.Second.Corners)) && otherTally.Before.SequenceEqual(tally.Before), "the same cards whatever order the surfaces come in");
        var (_, roofTally, _) = CardFloor(roof: true);
        Expect(tally.Shaded - roofTally.Shaded is > 8 and < 13, $"no cards where a casting piece shades already: {tally.Shaded - roofTally.Shaded:0.0} m2 less");
        Expect(MapSunShade.Casts(new MSB3.Part.MapPiece { ShadowSource = true }) && !MapSunShade.Casts(new MSB3.Part.MapPiece()), "a piece casts where DS3 has it cast");
    }

    private static void SunCardEdges()
    {
        var sun = Vector3.UnitY;
        foreach (var (along, across) in new[] { (1, 1), (3, 1), (1, 3), (0, 1), (-1, 2) })
        {
            // A 40 x 40 m floor with a mask that rises evenly, half way up along a line through its middle (within 0.3 m, as it is kept in bytes).
            var sheet = new MapSunCards.Sheet(sun, [new(-22, -1, -22), new(22, 1, 22)], 0.25f, 4_000_000, _ => true);
            var mask = new MapSurfaceLight.Image(Enumerable.Range(0, 64).Select(i => new ColorRgba32(0, 0, 0, (byte)Math.Round(127.5 + 30f / (Math.Abs(along) + Math.Abs(across)) * (along * (i % 8 - 3.5) + across * (i / 8 - 3.5))))).ToArray(), 8, 8, Vector3.One, false);
            Vector3 a = new(-20, 0, -20), b = new(20, 0, -20), c = new(20, 0, 20), d = new(-20, 0, 20);
            sheet.Receive(a, b, c, Vector3.UnitY, mask, new(1 / 16f, 1 / 16f), new(15 / 16f, 1 / 16f), new(15 / 16f, 15 / 16f));
            sheet.Receive(a, c, d, Vector3.UnitY, mask, new(1 / 16f, 1 / 16f), new(15 / 16f, 15 / 16f), new(1 / 16f, 15 / 16f));
            var tally = new MapSunCards.Tally();
            var cards = sheet.Cards(tally);
            var view = new MapSunShade(sun, [new(-22, -1, -22), new(22, 1, 22)], 0.05f, 40_000_000);
            foreach (var card in cards)
                for (int k = 2; k < card.Corners.Length; k++)
                    view.Draw(card.Corners[0], card.Corners[k - 1], card.Corners[k], MapSunShade.Caster.Card);
            int wrong = 0;
            var last = "";
            for (float x = -19.9f; x < 20; x += 0.31f)
                for (float z = -19.9f; z < 20; z += 0.31f)
                    if ((along * x + across * z) / MathF.Sqrt(along * along + across * across) is var far && MathF.Abs(far) > 0.4f
                        && view.ShadedBy(new Vector3(x, 0, z), Vector3.UnitY) != 0 != far < 0)
                        (wrong, last) = (wrong + 1, $"{x:0.00} {z:0.00}, {far:0.00} m from the edge");
            int triangles = cards.Sum(card => card.Corners.Length - 2);
            Expect(wrong == 0 && triangles < 120, $"edge {along}/{across}: {wrong} spots wrong ({last}), {tally.Edge} cards along it and {tally.Whole} others, {triangles} triangles for 160 squares along it");
        }
    }

    private static void SunCardSuns()
    {
        var angles = P("Directional Light Angle0", GPARAM.ParamType.Float2, new Vector2(-0.8f, 1), new Vector2(-0.5f, 2), new Vector2(-0.8f, 1), new Vector2(-0.6f, 0), new Vector2(0.1f, 0));
        var colours = P("Directional Light DiffColor0", GPARAM.ParamType.Float4, Vector4.One, Vector4.One, Vector4.One, new Vector4(1, 1, 1, 0), Vector4.One);
        angles.ValueIDs = [0, 5, 7, 9, 11];
        colours.ValueIDs = [0, 5, 7, 9, 11];
        var light = G("LightSet", angles, colours);
        IEnumerable<(int, Vector3)> Floor(int set, int count) => Enumerable.Range(0, count).Select(i => (set, new Vector3(i * 4, set, 0)));
        var suns = MapSunCards.Suns(light, [.. Floor(0, 40), .. Floor(5, 60), .. Floor(7, 30), .. Floor(9, 50), .. Floor(11, 50), .. Floor(-1, 5)], 90);
        Expect(suns.Count == 2 && suns[0].Floor.Count == 75 && suns[0].Sets.SequenceEqual([-1, 0, 7]) && suns[1].Sets.SequenceEqual([5]), "floors by sun, a set without one of its own under set 0's; none for a set without sun or with a sunken one");
        Expect(Vector3.Distance(suns[0].To, MapSunShade.ToSun(MapAtmosphere.SunTurn(new Vector2(-0.8f, 1), 90))) < 1e-5f, "turned with the map");
        var floors = new MapSunCards.Floors([new(0, 0, 0), new(40, 10, 0)], 256);
        Expect(floors.Distance(new(20, 5, 0)) < 24 && MathF.Abs(floors.Distance(new(100, 5, 0)) - 60) < 12 && floors.Distance(new(0, 90, 0)) == 80 && floors.Distance(new(0, 0, 1000)) == float.MaxValue,
            $"{floors.Distance(new(20, 5, 0))}, {floors.Distance(new(100, 5, 0))}, {floors.Distance(new(0, 90, 0))}");
    }

    private static void SunCardPieces()
    {
        var (cards, _, sun) = CardFloor();
        var layout = new MSBE();
        layout.Models.MapPieces.Add(new MSBE.Model.MapPiece { Name = "m998000", SibPath = "" });
        layout.Parts.MapPieces.Add(new MSBE.Part.MapPiece { Name = "m998000_0000", ModelName = "m998000", EntityID = 77, Position = new Vector3(9) });
        var written = new Dictionary<string, FLVER2>();
        var lines = MapSunCards.Place(new MapSunCards.Result(cards, []), layout, Ds3Id, ErId, (number, binder) => written.Add(number, FLVER2.Read(binder.Files.Single().Bytes)));
        var placed = layout.Parts.MapPieces.Where(MapSunCards.IsCards).ToList();
        Expect(lines.Count == 1 && placed.Count == written.Count && placed.Count > 0 && !written.ContainsKey("998000") && layout.Models.MapPieces.Count == placed.Count + 1, "one model and piece per tile, none on a number in use");
        Expect(placed.All(p => p is { IsCascade3ShadowSrc: 1, UnkE0F: 1, IsShadowSrc: true, IsStaticShadowSrc: 0, UnkE10: 1, IsShadowDest: false, DrawOnlyReflectCam: true, EnableOnAboveShadow: 1, EntityID: 0, PartsDrawParamID: MapSunCards.DrawRow } && p.Rotation == Vector3.Zero && MapValidate.CheckPieceDraw(p) is null), "drawn only into the shadow");
        float area = 0;
        foreach (var piece in placed)
        {
            var flver = written[MapPorter.ModelNumber(piece.ModelName)];
            foreach (var face in MapSunShade.Faces(flver, Matrix4x4.CreateTranslation(piece.Position), false, false))
            {
                Expect(!face.Straight && !face.TwoSided && face.Kind == MapSunShade.Caster.Front && Vector3.Dot(Vector3.Normalize(face.Normal), sun) > 0.99f, "each face shows the sun its drawn side");
                area += face.Normal.Length() / 2;
            }
        }
        Expect(area > 800 * sun.Y && area < 830 * sun.Y, $"the whole dark half and up to a cell more past the floor's edge: {area:0} m2");

        var (port, hostBnd) = VisualPort();
        var tile = MapSunCards.Tiles(cards)[0];
        var converted = ConvertOne(port, hostBnd, MapSunCards.Model(tile.Cards, tile.Middle));
        Expect(port.Materials.Single().Template.Kind == "opaque" && converted.Meshes.All(m => m.FaceSets.All(f => f.CullBackfaces)) && port.Textures.Count == 0, "an ordinary solid surface of the port's, its textures in every map's files already");
        Expect(MapSunShade.Faces(MapSunCards.Model(tile.Cards, tile.Middle), Matrix4x4.Identity, false, false).Count() == converted.Meshes.Sum(m => m.FaceSets[0].Indices.Count / 3), "no card lost");
    }
}
