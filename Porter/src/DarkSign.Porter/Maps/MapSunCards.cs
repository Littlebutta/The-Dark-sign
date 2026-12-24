using System.Collections.Concurrent;
using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// DS3's baked shade, carried by hidden cards: a wall or floor that DS3 keeps out of the sun gets a card between it and
/// the sun that is drawn into the sun's shadow map and nowhere else.
/// <para>
/// <b>Why.</b> DS3 shades its sun on walls and floors with one thing, the mask baked into their lightmaps (dol_00.a).
/// Elden Ring has no such mask for a map piece: its sun is shaded by what stands in its shadow map. The map's own pieces
/// can't stand in for the mask, either way round. Much of DS3's shade has nothing to cast it: at Halfway Fortress 73% of the
/// shaded rock wall has no piece of the map between it and the sun (map-diag sun-shade, 2026-12-24), so rocks that are dark
/// blue in DS3 stood orange in the port. And where they do cast, DS3 often has sun: columns and boulders in the open at
/// 3301956 lay under the shadows of trees. In DS3 only a few hundred of its 48,000 map pieces cast a shadow in play
/// (<see cref="MapSunShade.Casts"/>), so only they do in the port, and the cards carry all of the mask.
/// </para>
/// <para>
/// <b>How.</b> The map is looked at from its sun (<see cref="MapSunShade"/>). In every cell the surfaces that no casting
/// piece shades are read with DS3's mask. Where the mask is dark a card goes <see cref="Stand"/> metres over the surface, so who
/// stands there is in the shade too, as DS3's light probes have it, but never before a surface DS3 has in the sun: cards lie
/// behind the last of those. The edge between dark and lit follows the mask between the cells' middles. Fine cells lie where
/// the player gets close, coarse ones further out (<see cref="Rings"/>).
/// </para>
/// <para>
/// A map can have several suns: Elden Ring lights a whole frame with the light set of the floor the player stands on
/// (<see cref="MapLightSets"/>), so each sun that floors name (<see cref="Suns"/>) gets cards around those floors.
/// </para>
/// </summary>
public static class MapSunCards
{
    /// <summary>Mask values below this are shade.</summary>
    public const float Dark = 0.5f;
    /// <summary>How high over a floor a card hangs (metres): over the player's and most enemies' heads.</summary>
    public const float Stand = 4;
    /// <summary>The least room between a card and the surfaces before and behind it (metres along the light).</summary>
    public const float Clear = 0.3f;
    /// <summary>Two surfaces this close together (metres along the light) count as one.</summary>
    public const float Same = 0.1f;
    /// <summary>Patches of shade smaller than this (square metres, seen from the sun) are left out.</summary>
    public const float Least = 0.5f;
    /// <summary>Surfaces the sun only grazes get next to none of it.</summary>
    public const float Grazing = 0.05f;
    /// <summary>How far the surfaces under one card may lie apart towards the sun (metres).</summary>
    public const float MostStep = 8;
    /// <summary>A sun counts when at least this share of the map's floor lies under it.</summary>
    public const float LeastFloor = 0.02f;

    /// <summary>Up to how far from the floor (metres) which cells are used, and how many a view may have.</summary>
    public static readonly (float Reach, float Cell, int Most)[] Rings = [(48, 0.25f, 16_000_000), (256, 1, 4_000_000), (1500, 4, 4_000_000)];

    /// <summary>What <see cref="Tally.Before"/> is sorted by: up to 0.5 m is a copy of the same surface, more is something else.</summary>
    public static readonly float[] Gaps = [0.5f, 2, 8, float.MaxValue];

    /// <summary>One sun of a map: the way to it, the floors under it and the light sets that hold it.</summary>
    public sealed record Sun(Vector3 To, IReadOnlyList<Vector3> Floor, IReadOnlyList<int> Sets);

    /// <summary>A flat convex card: its corners in the map, in order. Cell is the size of the cells it was made from.</summary>
    public readonly record struct Card(Vector3[] Corners, Vector3 Sun, float Cell);

    /// <summary>What a map's cards come to, for the log.</summary>
    public sealed class Tally
    {
        public int Edge, Whole, Specks, Crossed;
        /// <summary>Square metres seen from the sun: shaded by cards, and under spots of sun smaller than <see cref="Least"/> between them.</summary>
        public double Shaded, Flecks;
        /// <summary>Square metres where the sun meets a surface that is dark in DS3 but has one behind it that DS3 has in the sun, so
        /// it stays in the sun: by how far behind it that one lies (up to each of <see cref="Gaps"/> metres).</summary>
        public readonly double[] Before = new double[Gaps.Length];
    }

    /// <summary>A map's cards and the log lines.</summary>
    public sealed record Result(IReadOnlyList<Card> Cards, IReadOnlyList<string> Lines);

    /// <summary>
    /// The suns over a map's floors, the one over most of them first: floors by the sun of the light set they name (set 0
    /// where the draw params lack it), turned with the map. Sets without a sun, or with one under the horizon, need no shade.
    /// </summary>
    public static List<Sun> Suns(GPARAM.Group light, IEnumerable<(int Set, Vector3 At)> floor, float offsetDegrees)
    {
        var suns = new List<(Vector2 Angle, List<Vector3> Floor, List<int> Sets)>();
        int all = 0;
        foreach (var set in floor.GroupBy(f => f.Set).OrderBy(g => g.Key))
        {
            var at = set.Select(f => f.At).ToList();
            all += at.Count;
            object? Value(string name) => MapLightSets.ValueOf(light, name, set.Key) ?? MapLightSets.ValueOf(light, name, 0);
            if (Value("Directional Light Angle0") is not Vector2 angle || MapAtmosphere.SunHeight(angle) <= 0
                || Value("Directional Light DiffColor0") is Vector4 colour && MapLightSets.Strength(colour) <= 1e-4f)
                continue;
            int i = suns.FindIndex(s => Vector2.Distance(s.Angle, angle) < 0.02f);
            if (i < 0)
            {
                i = suns.Count;
                suns.Add((angle, [], []));
            }
            suns[i].Floor.AddRange(at);
            suns[i].Sets.Add(set.Key);
        }
        return suns.Where(s => s.Floor.Count >= LeastFloor * all).OrderByDescending(s => s.Floor.Count)
            .Select(s => new Sun(MapSunShade.ToSun(MapAtmosphere.SunTurn(s.Angle, offsetDegrees)), s.Floor, s.Sets)).ToList();
    }

    /// <summary>The cards of a map: read-only on DS3's files.</summary>
    /// <param name="floor">Where the player can walk (<see cref="MapWorldFloor"/>).</param>
    /// <param name="leftOut">DS3 pieces the port doesn't place: they neither cast nor need shade.</param>
    public static Result Make(GameArchives ds3, MapId map, MSB3 msb, IReadOnlyList<MapWorldFloor.Cell> floor, IReadOnlySet<string>? leftOut = null)
    {
        var none = new List<Card>();
        if (MapAtmosphere.Group(MapLightScale.ReadDs3(ds3, map) ?? new GPARAM(), "LightSet") is not { } light)
            return new Result(none, ["baked shade: no light sets, no cards"]);
        var sets = msb.Parts.Collisions.GroupBy(c => c.Name).ToDictionary(g => g.Key, g => MapLightSets.Ds3(g.First())?.LightSetID ?? 0);
        var suns = Suns(light, floor.Select(f => ((int)sets.GetValueOrDefault(f.Collision), f.At)), MapLighting.OffsetDegrees(msb));
        if (suns.Count == 0)
            return new Result(none, [$"baked shade: no sun over any of {floor.Count:N0} floor samples, no cards"]);
        var pieces = MapSurfaceLight.Pieces(msb).Where(p => leftOut?.Contains(p.Name) != true).ToList();
        var sheets = new List<(Sun Sun, float Reach, Sheet Sheet)>();
        foreach (var sun in suns)
        {
            var floors = new Floors(sun.Floor, Rings[^1].Reach);
            float from = -1;
            // The far land is worth cards under one sun: the one most of the floor has.
            foreach (var ring in sun == suns[0] ? Rings : Rings[..^1])
            {
                float inner = from, outer = ring.Reach;
                sheets.Add((sun, outer, new Sheet(sun.To, floors.Around(outer), ring.Cell, ring.Most, p => floors.Distance(p) is var d && d > inner && d <= outer)));
                from = outer;
            }
        }
        MapSunShade.Each(ds3, map, pieces.Where(MapSunShade.Casts), (_, _, face) =>
        {
            foreach (var (_, _, sheet) in sheets)
                sheet.Cast(face);
        });
        var tally = new MapSurfaceLight.Tally();
        MapSurfaceLight.Each(ds3, map, pieces, tally, false, (_, m) => Receive(m, sheets.Select(s => s.Sheet).ToList()));
        var lines = new List<string>();
        var cards = new List<Card>();
        foreach (var (sun, reach, sheet) in sheets)
        {
            var own = new Tally();
            var made = sheet.Cards(own);
            cards.AddRange(made);
            lines.Add(FormattableString.Invariant($"baked shade: sun of light set {string.Join("/", sun.Sets)} ({MathF.Asin(sun.To.Y) * 180 / MathF.PI:0} degrees up, over {sun.Floor.Count:N0} floor samples), up to {reach:0} m from them: {made.Count:N0} cards ({own.Whole:N0} whole, {own.Edge:N0} along edges, cells of {sheet.Cell:0.##} m) shade {own.Shaded:N0} m2 seen from the sun; {own.Specks:N0} specks of shade left out, {own.Flecks:N0} m2 of specks of sun in it; dark but before a surface DS3 has in the sun, so lit: {string.Join(", ", own.Before.Select((b, i) => $"{(i + 1 < Gaps.Length ? $"up to {Gaps[i]:0.#}" : "over " + $"{Gaps[^2]:0.#}")} m {b:N0} m2"))}"));
        }
        return new Result(cards, lines);
    }

    private static void Receive(in MapSurfaceLight.LitMesh m, IReadOnlyList<Sheet> sheets)
    {
        if (MapStandInTrim.MainFaces(m.Mesh) is not { } faces)
            return;
        var at = new Vector3[m.Mesh.Vertices.Count];
        var side = new Vector3[at.Length];
        var uv = new Vector2[at.Length];
        for (int i = 0; i < at.Length; i++)
        {
            var v = m.Mesh.Vertices[i];
            at[i] = Vector3.Transform(v.Position, m.World);
            side[i] = Vector3.TransformNormal(v.Normal, m.World);
            uv[i] = new Vector2(v.UVs[1].X, v.UVs[1].Y) * m.Scale + m.Offset;
        }
        var idx = MapStandInTrim.Indices(m.Mesh, faces);
        for (int i = 0; i + 2 < idx.Count; i += 3)
        {
            int a = idx[i], b = idx[i + 1], c = idx[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= at.Length || b >= at.Length || c >= at.Length)
                continue;
            var normal = Vector3.Cross(at[b] - at[a], at[c] - at[a]);
            var sum = uv[a] + uv[b] + uv[c];
            if (!(normal.LengthSquared() > 0) || !float.IsFinite(sum.X) || !float.IsFinite(sum.Y))
                continue;
            if (Vector3.Dot(normal, side[a] + side[b] + side[c]) < 0)
                normal = -normal;
            foreach (var sheet in sheets)
                sheet.Receive(at[a], at[b], at[c], normal, m.First, uv[a], uv[b], uv[c]);
        }
    }

    /// <summary>The first of the cards' model numbers; DS3's own pieces end at m999999 and use none from here to m998999 (checked when placed).</summary>
    public const int FirstModel = 998000;

    /// <summary>The cards' PartsDrawParam row: drawn into the sun's shadow map only.</summary>
    public const short DrawRow = MapDrawParams.FirstRow + 40;

    /// <summary>A map piece that is a tile of cards.</summary>
    public static bool IsCards(MSBE.Part.MapPiece piece) => piece.PartsDrawParamID == DrawRow && piece.isUsePartsDrawParamID != 0;

    /// <summary>The cards by place, each group small enough to be left out of a picture it isn't in, with the middle of each.</summary>
    public static List<(Vector3 Middle, List<Card> Cards)> Tiles(IReadOnlyList<Card> cards) => cards
        .GroupBy(c => (c.Cell, Tile: c.Corners[0] / (256 * c.Cell)) is var (cell, t) ? (cell, (int)MathF.Floor(t.X), (int)MathF.Floor(t.Y), (int)MathF.Floor(t.Z)) : default)
        .OrderBy(g => g.Key).Select(g => g.ToList())
        .Select(g => ((g.SelectMany(c => c.Corners).Aggregate(Vector3.Min) + g.SelectMany(c => c.Corners).Aggregate(Vector3.Max)) / 2, g)).ToList();

    /// <summary>
    /// A tile's cards as a DS3 model, ready for <see cref="MapModelPort.ConvertBinder"/>: their drawn side faces the sun, the
    /// side the shadow pass draws. For corners a, b, c that is the side (b - a) x (c - a) points away from, in every map: it
    /// is a setting of the game's and not of a model. Read off the vertex normals of DS3's maps (map-diag sun-shade,
    /// 2026-12-24): over nine in ten faces of m30, m30_01, m31, m34_01, m35, m37, m39 and m40, and fewer in the other
    /// eight, where the count took two-sided faces too, which have no such side.
    /// </summary>
    public static FLVER2 Model(IReadOnlyList<Card> cards, Vector3 middle)
    {
        var flver = new FLVER2();
        flver.Header.Version = 0x20014;
        flver.Header.Unicode = true;
        flver.Nodes.Add(new FLVER.Node { Name = "cards", ParentIndex = -1, FirstChildIndex = -1, NextSiblingIndex = -1, PreviousSiblingIndex = -1 });
        var material = new FLVER2.Material("cards", @"N:\FDP\data\Material\mtd\map\M[ARSN].mtd", 0) { GXIndex = 0 };
        material.Textures.Add(new FLVER2.Texture("g_DiffuseTexture", MapFarFog.White + ".tif", Vector2.One, 0, 0, 0, 0, 0));
        material.Textures.Add(new FLVER2.Texture("g_BumpmapTexture", MapModelPort.FlatNormal + ".tif", Vector2.One, 0, 0, 0, 0, 0));
        flver.Materials.Add(material);
        var gx = new FLVER2.GXList();
        gx.Add(new FLVER2.GXItem { ID = "GXMD", Unk04 = 162, Data = new byte[4] });
        flver.GXLists.Add(gx);
        flver.BufferLayouts.Add(
        [
            new FLVER.LayoutMember(FLVER.LayoutType.Float3, FLVER.LayoutSemantic.Position),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Normal),
            new FLVER.LayoutMember(FLVER.LayoutType.UByte4Norm, FLVER.LayoutSemantic.Tangent),
            new FLVER.LayoutMember(FLVER.LayoutType.Float2, FLVER.LayoutSemantic.UV),
        ]);
        FLVER2.Mesh? mesh = null;
        List<int> indices = [];
        void Close()
        {
            mesh?.FaceSets.Add(new FLVER2.FaceSet(FLVER2.FaceSet.FSFlags.None, false, true, 0, indices));
            indices = [];
        }
        foreach (var card in cards)
        {
            if (mesh is null || mesh.Vertices.Count + card.Corners.Length > 65000)
            {
                Close();
                mesh = new FLVER2.Mesh { MaterialIndex = 0, NodeIndex = 0 };
                mesh.VertexBuffers.Add(new FLVER2.VertexBuffer(0));
                flver.Meshes.Add(mesh);
            }
            var tangent = Vector3.Normalize(Vector3.Cross(MathF.Abs(card.Sun.Y) > 0.99f ? Vector3.UnitX : Vector3.UnitY, card.Sun));
            int first = mesh.Vertices.Count;
            foreach (var corner in card.Corners)
            {
                var v = new FLVER.Vertex();
                v.Positions.Add(corner - middle);
                v.Normals.Add(card.Sun);
                v.NormalWs.Add(127);
                v.Tangents.Add(new Vector4(tangent, 1));
                v.UVs.Add(Vector3.Zero);
                mesh.Vertices.Add(v);
            }
            for (int k = 2; k < card.Corners.Length; k++)
            {
                bool towards = Vector3.Dot(Vector3.Cross(card.Corners[k - 1] - card.Corners[0], card.Corners[k] - card.Corners[0]), card.Sun) > 0;
                indices.AddRange(towards ? [first, first + k, first + k - 1] : [first, first + k - 1, first + k]);
            }
        }
        Close();
        var corners = cards.SelectMany(c => c.Corners).Select(c => c - middle).ToList();
        (flver.Header.BoundingBoxMin, flver.Header.BoundingBoxMax) = (corners.Aggregate(Vector3.Min), corners.Aggregate(Vector3.Max));
        return flver;
    }

    /// <summary>
    /// port-maps step: makes a map's cards, writes each tile as a model of its own (<paramref name="write"/>: model number
    /// and DS3 binder) and places it in the layout. Returns the log lines.
    /// </summary>
    public static List<string> Port(GameArchives ds3, MapId ds3Id, MSB3 ds3Msb, MSBE layout, MapId erId, IReadOnlyList<MapWorldFloor.Cell> floor,
        IReadOnlySet<string> leftOut, Action<string, BND4> write)
    {
        var made = Make(ds3, ds3Id, ds3Msb, floor, leftOut);
        return [.. made.Lines, .. Place(made, layout, ds3Id, erId, write)];
    }

    /// <summary>Writes the tiles and places them. Returns the log lines.</summary>
    public static List<string> Place(Result made, MSBE layout, MapId ds3Id, MapId erId, Action<string, BND4> write)
    {
        var tiles = Tiles(made.Cards);
        if (tiles.Count == 0 || layout.Parts.MapPieces.FirstOrDefault() is not { } template)
            return [];
        var taken = layout.Models.MapPieces.Select(m => MapPorter.ModelNumber(m.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var modelTemplate = layout.Models.MapPieces.FirstOrDefault();
        int next = FirstModel;
        foreach (var (middle, cards) in tiles)
        {
            while (taken.Contains(next.ToString("000000", System.Globalization.CultureInfo.InvariantCulture)))
                next++;
            var number = next++.ToString("000000", System.Globalization.CultureInfo.InvariantCulture);
            var binder = new BND4();
            binder.Files.Add(new BinderFile(Binder.FileFlags.Flag1, 0, $"{ds3Id}_{number}.flver", Model(cards, middle).Write()));
            write(number, binder);
            var part = (MSBE.Part.MapPiece)template.DeepCopy();
            (part.Name, part.ModelName, part.InstanceID) = ($"m{number}_0000", $"m{number}", 0);
            (part.Position, part.Rotation, part.Scale) = (middle, Vector3.Zero, Vector3.One);
            part.EntityID = 0;
            Array.Clear(part.EntityGroupIDs);
            MsbPort.ApplyPieceGroups(part.Unk1);
            MsbPort.DrawNormally(part, DrawRow);
            OnlySunShadow(part);
            layout.Parts.MapPieces.Add(part);
            MsbPort.AddModel(layout.Models.MapPieces, part.ModelName, modelTemplate, erId);
        }
        return [$"baked shade: {made.Cards.Count:N0} cards in {tiles.Count} pieces from m{FirstModel} on, drawn only into the sun's shadow (draw row {DrawRow})"];
    }

    /// <summary>
    /// A part that is drawn into the sun's shadow and nowhere else. The game reads these fields in pairs, "the part decides"
    /// and then its answer (without the first, the draw row decides), and SoulsFormats' names for them are wrong: read in the
    /// program and in Elden Ring's own shadow-only pieces (map surfaces thread, 2026-12-24).
    /// </summary>
    public static void OnlySunShadow(MSBE.Part part)
    {
        (part.IsShadowSrc, part.IsStaticShadowSrc) = (true, 0); // lamps' shadows: no
        (part.IsCascade3ShadowSrc, part.UnkE0F) = (1, 1); // the sun's shadow: yes
        (part.UnkE10, part.IsShadowDest) = (1, false); // takes shadows: no
        (part.DrawOnlyReflectCam, part.EnableOnAboveShadow) = (true, 1); // drawn into shadows only: yes
    }

    /// <summary>The cards' draw settings: an ordinary piece's row, for the sun's shadow alone.</summary>
    public static PARAM.Row Row(PARAM.Row piece)
    {
        var row = new PARAM.Row(piece) { ID = DrawRow, Name = "DS3's baked shade: cards drawn only into the sun's shadow" };
        MapDrawParams.Set(row, "isShadowOnly", (sbyte)1);
        MapDrawParams.Set(row, "isDirLightShadowSrc", (sbyte)1);
        MapDrawParams.Set(row, "isPointLightShadowSrc", (sbyte)0);
        MapDrawParams.Set(row, "isShadowDst", (sbyte)0);
        MapDrawParams.Set(row, "drawByReflectCam", (sbyte)0);
        return row;
    }

    /// <summary>How far places are from some floor: level distance (within about a grid step), and above or below all of it.</summary>
    public sealed class Floors
    {
        private const float Step = 8;
        private readonly float _x, _z, _low, _high;
        private readonly int _wide, _deep;
        private readonly float[] _far;
        private readonly List<Vector2> _cells;

        public Floors(IReadOnlyList<Vector3> floor, float reach)
        {
            (_low, _high) = (floor.Min(f => f.Y), floor.Max(f => f.Y));
            (_x, _z) = (floor.Min(f => f.X) - reach, floor.Min(f => f.Z) - reach);
            _wide = (int)((floor.Max(f => f.X) + reach - _x) / Step) + 1;
            _deep = (int)((floor.Max(f => f.Z) + reach - _z) / Step) + 1;
            _far = new float[_wide * _deep];
            Array.Fill(_far, float.MaxValue);
            var held = floor.Select(f => ((int)((f.X - _x) / Step), (int)((f.Z - _z) / Step))).ToHashSet();
            _cells = held.Select(c => new Vector2(_x + (c.Item1 + 0.5f) * Step, _z + (c.Item2 + 0.5f) * Step)).ToList();
            foreach (var (x, z) in held)
                _far[z * _wide + x] = 0;
            // Two sweeps, each cell from the neighbours already done (a step straight on, or 1.41 across).
            void From(int x, int z, int dx, int dz, float cost)
            {
                if (x + dx >= 0 && x + dx < _wide && z + dz >= 0 && z + dz < _deep)
                    _far[z * _wide + x] = MathF.Min(_far[z * _wide + x], _far[(z + dz) * _wide + x + dx] + cost * Step);
            }
            for (int z = 0; z < _deep; z++)
                for (int x = 0; x < _wide; x++)
                {
                    From(x, z, -1, 0, 1); From(x, z, 0, -1, 1); From(x, z, -1, -1, 1.414f); From(x, z, 1, -1, 1.414f);
                }
            for (int z = _deep - 1; z >= 0; z--)
                for (int x = _wide - 1; x >= 0; x--)
                {
                    From(x, z, 1, 0, 1); From(x, z, 0, 1, 1); From(x, z, 1, 1, 1.414f); From(x, z, -1, 1, 1.414f);
                }
        }

        public float Distance(Vector3 p)
        {
            int x = (int)MathF.Floor((p.X - _x) / Step), z = (int)MathF.Floor((p.Z - _z) / Step);
            return x < 0 || z < 0 || x >= _wide || z >= _deep ? float.MaxValue : MathF.Max(_far[z * _wide + x], MathF.Max(p.Y - _high, _low - p.Y));
        }

        /// <summary>The corners of everything within a reach of the floor.</summary>
        public IEnumerable<Vector3> Around(float reach)
        {
            reach += 2 * Step;
            foreach (var c in _cells)
                for (int i = 0; i < 8; i++)
                    yield return new Vector3(c.X + ((i & 1) == 0 ? -reach : reach), (i & 2) == 0 ? _low - reach : _high + reach, c.Y + ((i & 4) == 0 ? -reach : reach));
        }
    }

    /// <summary>One ring of floor seen from one sun: what the port casts there, what DS3 has lit and dark, and the cards that follow.</summary>
    public sealed class Sheet
    {
        private readonly record struct Spot(int Cell, float To, float Mask, bool Own);

        private readonly MapSunShade _view;
        private readonly Func<Vector3, bool> _own;
        /// <summary>The dark surfaces that may lie behind all lit ones of their cell.</summary>
        private readonly ThreadLocal<List<Spot>> _spots = new(() => [], trackAllValues: true);
        /// <summary>Each cell's last surface that DS3 has in the sun, with its mask (<see cref="Key"/>), and how far to the sun its first dark one lies.</summary>
        private readonly long[] _lit;
        private readonly float[] _top;

        /// <param name="own">The places this sheet makes cards for; the others only say where DS3 has sun.</param>
        public Sheet(Vector3 toSun, IEnumerable<Vector3> over, float cell, int maxCells, Func<Vector3, bool> own)
        {
            (_view, _own) = (new MapSunShade(toSun, over, cell, maxCells), own);
            (_lit, _top) = (new long[_view.Width * _view.Height], new float[_view.Width * _view.Height]);
            Array.Fill(_lit, Key(float.PositiveInfinity, 0));
            Array.Fill(_top, float.NegativeInfinity);
        }

        /// <summary>A lit surface as one number, so that threads can swap it at once: the smaller, the further from the sun, and of two as far the one with more sun.</summary>
        private static long Key(float to, float mask) => (long)Ordered(BitConverter.SingleToInt32Bits(to)) << 32 | (uint)(int.MaxValue - BitConverter.SingleToInt32Bits(MathF.Max(0, mask)));
        private static float To(long key) => BitConverter.Int32BitsToSingle(Ordered((int)(key >> 32)));
        private static float Mask(long key) => BitConverter.Int32BitsToSingle(int.MaxValue - (int)(uint)key);
        /// <summary>A float's bits as a whole number in the same order as the floats, and back.</summary>
        private static int Ordered(int bits) => bits ^ (bits >> 31 & int.MaxValue);

        public float Cell => _view.Cell;

        /// <summary>
        /// A face of a piece that casts: sides that face the sun do, as Elden Ring's sun shadow pass leaves backs out. What is
        /// alpha-tested casts too, but with holes, so the surfaces behind it count as open to the sun here.
        /// </summary>
        public void Cast(in MapSunShade.Face f)
        {
            if (f.Kind == MapSunShade.Caster.Front && (f.TwoSided || Vector3.Dot(f.Normal, _view.Sun) > 0))
                _view.Draw(f.A, f.B, f.C, MapSunShade.Caster.Front);
        }

        private readonly struct Reader(Sheet sheet, List<Spot> into, MapSurfaceLight.Image mask, Vector2 a, Vector2 b, Vector2 c) : MapSunShade.ITake
        {
            public void At(int cell, float to, float u, float v)
            {
                if (sheet._view.ReachOf(MapSunShade.Caster.Front, cell) > to + Same)
                    return;
                float sun = mask.Sample(a * (1 - u - v) + b * u + c * v).W;
                ref long lit = ref sheet._lit[cell];
                if (sun >= Dark)
                {
                    long key = Key(to, sun);
                    for (long seen = Volatile.Read(ref lit); key < seen;)
                        if (Interlocked.CompareExchange(ref lit, key, seen) is var was && was == seen)
                            break;
                        else
                            seen = was;
                    return;
                }
                bool own = sheet._own(sheet._view.Place(cell % sheet._view.Width, cell / sheet._view.Width, to));
                if (own)
                    MapSunShade.Raise(ref sheet._top[cell], to);
                // Whatever comes later, the last lit surface only moves further back: a dark one before it needs no keeping.
                if (to <= To(Volatile.Read(ref lit)))
                    into.Add(new Spot(cell, to, sun, own));
            }
        }

        /// <summary>A surface with the lightmap whose alpha is DS3's mask, and its corners' places in it, once every caster is in.</summary>
        public void Receive(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, MapSurfaceLight.Image mask, Vector2 uvA, Vector2 uvB, Vector2 uvC)
        {
            if (!(Vector3.Dot(Vector3.Normalize(normal), _view.Sun) > Grazing))
                return;
            var reader = new Reader(this, _spots.Value!, mask, uvA, uvB, uvC);
            _view.Walk(a, b, c, ref reader);
        }

        /// <summary>The cards over everything received.</summary>
        public List<Card> Cards(Tally tally)
        {
            int wide = _view.Width, high = _view.Height;
            // Behind the last surface of each cell that DS3 has in the sun, the first dark one: its card shades all behind.
            var lit = new float[_lit.Length];
            var dark = new float[lit.Length];
            var mask = new float[lit.Length];
            var own = new bool[lit.Length];
            float area = _view.Cell * _view.Cell;
            for (int i = 0; i < lit.Length; i++)
            {
                (lit[i], mask[i], dark[i]) = (To(_lit[i]), Mask(_lit[i]), float.NegativeInfinity);
                if (_top[i] - lit[i] is var gap && gap > Same)
                    tally.Before[Array.FindIndex(Gaps, g => gap <= g)] += area;
            }
            foreach (var s in _spots.Values.SelectMany(l => l))
                if (s.To < lit[s.Cell] - Same && (s.To > dark[s.Cell] || s.To == dark[s.Cell] && s.Mask < mask[s.Cell]))
                    (dark[s.Cell], mask[s.Cell], own[s.Cell]) = (s.To, s.Mask, s.Own);
            _spots.Dispose();
            int least = Math.Max(1, (int)MathF.Ceiling(Least / area));

            bool IsDark(int i) => own[i];
            bool IsLit(int i) => dark[i] == float.NegativeInfinity && lit[i] < float.PositiveInfinity;
            Patches(own.Length, IsLit, wide, high, least, patch => tally.Flecks += patch.Count * area);
            Patches(own.Length, IsDark, wide, high, least, patch =>
            {
                foreach (int c in patch)
                    own[c] = false;
                tally.Specks++;
            });
            float sine = MathF.Max(0.25f, _view.Sun.Y), step = MathF.Max(MostStep, 8 * _view.Cell);
            var cards = new List<Card>();
            Card Make(IEnumerable<Vector2> corners, float nearest, float before)
            {
                float room = before - nearest;
                float to = room < 2 * Clear ? nearest + room / 2 : MathF.Min(nearest + MathF.Max(Stand / sine, Clear), before - Clear);
                return new Card(corners.Select(c => _view.Place(c.X, c.Y, to)).ToArray(), _view.Sun, _view.Cell);
            }

            // The dark surfaces at a square's corners, nearest and farthest to the sun, and the nearest lit one before them.
            (float Near, float Far, float Front) Depths(int i)
            {
                var (n, f, b) = (float.NegativeInfinity, float.PositiveInfinity, float.PositiveInfinity);
                for (int k = 0; k < 4; k++)
                    if (i + (k & 1) + (k >> 1) * wide is var c && IsDark(c))
                        (n, f, b) = (MathF.Max(n, dark[c]), MathF.Min(f, dark[c]), MathF.Min(b, lit[c]));
                return (n, f, b);
            }
            // Squares between four cells' middles, whole or cut where the mask turns, are joined along their row and then row by row.
            var above = new List<Shape>();
            var row = new List<Shape>();
            void Finish(in Shape s)
            {
                cards.Add(Make(Grown(s.Corners, 0.01f / _view.Cell), s.Near, s.Front));
                (tally.Edge, tally.Whole) = (tally.Edge + (s.Cut ? 1 : 0), tally.Whole + (s.Cut ? 0 : 1));
                tally.Shaded += area * s.Size;
            }
            Span<int> at = stackalloc int[4];
            for (int y = 0; y + 1 < high; y++)
            {
                for (int x = 0; x + 1 < wide; x++)
                {
                    int i = y * wide + x;
                    (at[0], at[1], at[2], at[3]) = (i, i + 1, i + wide + 1, i + wide);
                    int darks = 0, lits = 0;
                    foreach (int c in at)
                        (darks, lits) = (darks + (IsDark(c) ? 1 : 0), lits + (IsLit(c) ? 1 : 0));
                    if (darks == 0)
                        continue;
                    var corners = new List<Vector2>(6);
                    for (int k = 0; k < 4; k++)
                    {
                        int from = at[k], to = at[(k + 1) % 4];
                        var p = new Vector2(x + (k is 1 or 2 ? 1 : 0), y + (k >= 2 ? 1 : 0));
                        var q = new Vector2(x + (k is 0 or 1 ? 1 : 0), y + (k is 1 or 2 ? 1 : 0));
                        if (!IsLit(from))
                            corners.Add(p);
                        if (IsLit(from) == IsLit(to))
                            continue;
                        float m0 = IsLit(from) || IsDark(from) ? mask[from] : 0, m1 = IsLit(to) || IsDark(to) ? mask[to] : 0;
                        corners.Add(Vector2.Lerp(p, q, Math.Clamp((Dark - m0) / (m1 - m0), 0, 1)));
                    }
                    var (n, f, b) = Depths(i);
                    var square = new Shape(x, y, x, y, corners, Area(corners), n, f, b, lits > 0);
                    if (row.Count > 0 && row[^1].Right == x - 1 && Join(row[^1], square, step) is { } longer)
                        row[^1] = longer;
                    else
                        row.Add(square);
                }
                // Both lists run from left to right, so the shapes above that a shape can touch lie close together.
                int first = 0;
                for (int k = 0; k < row.Count; k++)
                {
                    while (first < above.Count && above[first].Right < row[k].Left)
                        first++;
                    for (int a = first; a < above.Count && above[a].Left <= row[k].Right; a++)
                        if (above[a].Size > 0 && Join(above[a], row[k], step) is { } taller)
                        {
                            (row[k], above[a]) = (taller, above[a] with { Size = 0 });
                            break;
                        }
                }
                foreach (var s in above)
                    if (s.Size > 0)
                        Finish(s);
                row.RemoveAll(s => !(s.Size > 0));
                (above, row) = (row, above);
                row.Clear();
            }
            foreach (var s in above)
                Finish(s);
            return cards;
        }

        /// <summary>
        /// The dark part of a square, or of several joined to one convex shape: the squares it spans, its corners in cells
        /// and its size in squares; as for a card the nearest and farthest dark surface and the nearest lit one before them;
        /// whether the edge of the shade cuts it.
        /// </summary>
        private readonly record struct Shape(int Left, int Top, int Right, int Bottom, List<Vector2> Corners, float Size, float Near, float Far, float Front, bool Cut);

        /// <summary>How much more than its squares' dark parts a joined card may cover, in squares: per square of its width and height, and in all.</summary>
        private const float Slack = 0.03f, MostSlack = 0.5f;

        /// <summary>The most squares a card is wide or high.</summary>
        private const int MostSquares = 64;

        /// <summary>Two shapes as one, or null where that isn't convex, gets too large or lies too far apart towards the sun.</summary>
        private static Shape? Join(in Shape a, in Shape b, float step)
        {
            var (left, top, right, bottom) = (Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
            var (near, far, front) = (MathF.Max(a.Near, b.Near), MathF.Min(a.Far, b.Far), MathF.Min(a.Front, b.Front));
            int wide = right - left + 1, high = bottom - top + 1;
            if (wide > MostSquares || high > MostSquares || near - far > step || front - near < 2 * Clear)
                return null;
            float size = a.Size + b.Size;
            var hull = !a.Cut && !b.Cut && size == wide * high
                ? [new(left, top), new(right + 1, top), new(right + 1, bottom + 1), new(left, bottom + 1)]
                : Hull([.. a.Corners, .. b.Corners]);
            return Area(hull) - size > MathF.Min(Slack * (wide + high), MostSlack) ? null : new Shape(left, top, right, bottom, hull, size, near, far, front, a.Cut || b.Cut);
        }

        private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        private static float Area(IReadOnlyList<Vector2> corners)
        {
            float twice = 0;
            for (int i = 1; i + 1 < corners.Count; i++)
                twice += Cross(corners[i] - corners[0], corners[i + 1] - corners[0]);
            return twice / 2;
        }

        /// <summary>The convex shape round some points, the way round squares are cut, without corners that stand out by next to nothing.</summary>
        private static List<Vector2> Hull(List<Vector2> points)
        {
            points.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            var hull = new List<Vector2>(points.Count + 1);
            for (int side = 0; side < 2; side++)
            {
                int start = hull.Count;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[side == 0 ? i : points.Count - 1 - i];
                    while (hull.Count >= start + 2 && Cross(hull[^1] - hull[^2], p - hull[^1]) <= 1e-5f)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            for (int i = 0; i < hull.Count && hull.Count > 4;)
                if (Cross(hull[i] - hull[(i + hull.Count - 1) % hull.Count], hull[(i + 1) % hull.Count] - hull[i]) < Slack)
                    hull.RemoveAt(i);
                else
                    i++;
            return hull;
        }

        /// <summary>A convex shape with its sides moved out by <paramref name="by"/>, so neighbours leave no gap.</summary>
        private static List<Vector2> Grown(List<Vector2> corners, float by)
        {
            var sides = new List<Vector2>(corners.Count);
            corners = corners.Where((c, i) => c != corners[(i + 1) % corners.Count]).ToList();
            for (int i = 0; i < corners.Count; i++)
                sides.Add(Vector2.Normalize(corners[(i + 1) % corners.Count] - corners[i]) is var d ? new Vector2(d.Y, -d.X) : default);
            return corners.Select((c, i) => (c, a: sides[(i + corners.Count - 1) % corners.Count], b: sides[i])).Select(t => t.c + (t.a + t.b) * by / MathF.Max(0.2f, 1 + Vector2.Dot(t.a, t.b))).ToList();
        }

        /// <summary>Hands over the patches of fewer than <paramref name="least"/> cells that are of a kind.</summary>
        private static void Patches(int cells, Func<int, bool> kind, int wide, int high, int least, Action<List<int>> small)
        {
            if (least <= 1)
                return;
            var seen = new bool[cells];
            var patch = new List<int>();
            for (int start = 0; start < cells; start++)
            {
                if (seen[start] || !kind(start))
                    continue;
                patch.Clear();
                patch.Add(start);
                seen[start] = true;
                for (int i = 0; i < patch.Count; i++)
                {
                    int c = patch[i], x = c % wide, y = c / wide;
                    void Next(int n)
                    {
                        if (seen[n] || !kind(n))
                            return;
                        seen[n] = true;
                        patch.Add(n);
                    }
                    if (x > 0) Next(c - 1);
                    if (x + 1 < wide) Next(c + 1);
                    if (y > 0) Next(c - wide);
                    if (y + 1 < high) Next(c + wide);
                }
                if (patch.Count < least)
                    small(patch);
            }
        }
    }
}
