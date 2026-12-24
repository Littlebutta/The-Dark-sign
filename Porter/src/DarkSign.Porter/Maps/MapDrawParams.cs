using System.Numerics;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The PartsDrawParam row ported map pieces point at. Every vanilla map piece names one (342 of Stormveil's 343,
/// "isUsePartsDrawParamID"); it carries the draw distance and the LOD switch distances. The colosseums' only map
/// piece, a reflection proxy, names none, and pieces copied from it stayed invisible in the 2026-11-10 playtest
/// although their models, materials and draw flags were in order.
///
/// The rows are made the way JortPob makes its rows (Paramanager.GeneratePartDrawParams): copies of vanilla row 1001
/// with an unlimited draw distance. Row <see cref="FirstRow"/> never switches detail; its twin <see cref="LodOffset"/> up (<see cref="LodRow"/>) switches
/// to DS3's own lower detail triangle lists (FLVER face sets LodLevel1 and LodLevel2, which DS3 ships inside most map
/// models: 5,078 of them in Undead Settlement's) at <see cref="Lod.Vanilla"/>'s distances, and the blocks of twins above it at
/// the longer ones DS3 gives its large pieces (<see cref="MapLodDistances"/>), the way vanilla Elden Ring's map
/// pieces with such lists do (Stormveil's rows 2006, 2304 and 2404: lv01 30 m, lv12 60 m, cross-fade on; measured on
/// Devin's regulation.bin 2026-11-12). Up to 1.0.417 every ported piece named the first row, so each map drew every
/// triangle of every piece at full detail however far away it was: about 30 million vertices per map, which held map 3
/// at 3 fps whenever the player faced the town (frame-time recorder, 1.0.417). Only pieces whose model has lower
/// detail lists in every mesh name the LOD row (<see cref="MapLod"/>); the rest keep the first.
///
/// The row also says how near a map piece must be for its textures to load in full: beyond
/// <see cref="TextureDistance"/> the game draws it with the low detail copies (<see cref="MapTextures"/>).
/// </summary>
public static class MapDrawParams
{
    public const string ParamName = "PartsDrawParam";
    /// <summary>Our row; JortPob's start at 9000.</summary>
    public const short FirstRow = 9400, LastRow = 9599;
    /// <summary>JortPob's template row, "generic long distance lod".</summary>
    public const int TemplateRow = 1001;
    /// <summary>Stormveil's most common map piece row (239 of 343): used when the regulation can't be written.</summary>
    public const short VanillaRow = 2046;
    private const float None = 99999f;

    /// <summary>
    /// How near (metres) a map piece is drawn with its full textures, and the band around that distance in which
    /// the game doesn't switch back (so a step to and fro swaps nothing). Half of JortPob's 256 / 32, which it
    /// chose for an open world of small textures: a DS3 map is a few hundred metres across, so at 256 m nearly every
    /// texture of the map was in graphics memory in full all the time. At 128 m a half size texture still has more
    /// detail than a 4K screen shows (a 4096 pixel texture across 4 m of wall covers about 60 pixels there).
    /// </summary>
    public const float TextureDistance = 128f, TextureBand = 16f;

    /// <summary>
    /// Pieces whose models carry DS3's lower detail lists name a twin of their row this far up (see <see cref="Lod"/>):
    /// map piece rows are FirstRow to FirstRow + 9 (texture distance by size), objects' FirstRow + 10 to + 19.
    /// </summary>
    public const int LodOffset = 20;
    /// <summary>One block of twins per pair of distances (<see cref="MapLodDistances.Steps"/>), this many rows apart.</summary>
    public const int LodBlockSize = 10, LodBlocks = (LastRow + 1 - FirstRow - LodOffset) / LodBlockSize;
    /// <summary>The twin of <see cref="FirstRow"/> that switches to lower detail lists.</summary>
    public const short LodRow = FirstRow + LodOffset;

    /// <summary>A map piece row of ours that has an LOD twin.</summary>
    public static bool IsPieceRow(int id) => id >= FirstRow && id < FirstRow + 10;

    /// <summary>
    /// When the game switches a piece to DS3's lower detail lists: LodLevel1 beyond <see cref="Near"/> metres and
    /// LodLevel2 beyond <see cref="Far"/>, with bands of <see cref="NearBand"/> and <see cref="FarBand"/> in which it
    /// doesn't switch back (vanilla's 1 and 2 m).
    /// </summary>
    public sealed record Lod(float Near, float Far, float NearBand = 1f, float FarBand = 2f)
    {
        /// <summary>Vanilla Elden Ring's distances for map pieces with lower detail lists: the nearest the port uses.</summary>
        public static readonly Lod Vanilla = new(30f, 60f);
        public string Short => $"{Near:F0}/{Far:F0} m";
        public override string ToString() => $"lower detail beyond {Near:F0} m, lowest beyond {Far:F0} m";
    }

    public static bool IsOurs(int id) => id is >= FirstRow and <= LastRow;

    /// <summary>
    /// Large map pieces load their full textures from further out: radius (half the model box's diagonal, metres)
    /// up to which a row applies, and the metres added to <see cref="TextureDistance"/>. Row
    /// <see cref="FirstRow"/> + i is size i. A DS3 map piece can be a whole floor, cliff or building 100 to 500 m
    /// across (17 to 20% of the ported vertices are in pieces over 64 m across, measured on the 1.0.4xx map-pieces
    /// reports), where an Elden Ring piece is a few metres. Up to 1.0.422 every piece switched to its half size copy
    /// at the same 128 m, so on a large floor or building whose middle is 128 m away the textures under the
    /// player's feet were the low detail ones (Devin, 2026-11-12: floor and building textures not always at full
    /// detail). Which point of a piece the game measures from is unconfirmed; with the radius added, the near edge of
    /// a large piece is never further than the small pieces' distance. Rows FirstRow + 1 to + 8 sit below the
    /// objects' rows (<see cref="ObjectPort.FirstDrawRow"/> = FirstRow + 10).
    /// <para>
    /// Behind: how much further away than its middle a piece counts when see-through surfaces are sorted (metres), for
    /// pieces wide enough to stand around the player. It is never less than the radius, so a cloud sea, a mountain ring
    /// or a lake is drawn before the effects in front of it, wherever its middle lies (<see cref="MapSkyDraw"/>).
    /// </para>
    /// </summary>
    public static readonly (float Radius, float Extra, float Behind)[] TextureBySize =
    [
        (16f, 0f, 0f), (32f, 32f, 0f), (64f, 64f, 0f), (128f, 128f, 128f), (256f, 256f, 256f),
        (1024f, 512f, 1024f), (4096f, 512f, 4096f), (16384f, 512f, 16384f), (float.MaxValue, 512f, 32768f),
    ];

    /// <summary>
    /// Map pieces over this radius (metres) cast no sun or lamp shadow (2026-11-27, 1.0.706 overnight test: High Wall
    /// with ray tracing off, nothing casts a sun shadow, the player included, and Firelink and the Cathedral look flat
    /// blue-grey: the whole map sits in shade). The pieces past it are DS3's far scenery, written on the largest row:
    /// on High Wall (map-pieces report of the 1.0.706 build) all 22 are DS3's distant view (LOD 61): the 18 km sky
    /// dome m009000 with its 3 km cloud and mountain bands, mountain rings up to 9.6 km across and 1.2 km tall, 4.5 km
    /// fog sheets and the low-detail far shells of Lothric Castle (m9036xx, 570 m). They came from the copies of row 1001
    /// with isDirLightShadowSrc 1 and shadowDrawDist 9999, so every one of them drew into the sun's shadow map and a ring
    /// or dome round the map shades all of it. DS3 drew none of them into shadows (its far view had no shadow pass;
    /// its maps' shade came from lightmaps), and Elden Ring keeps its own far LOD pieces out of shadows (vanilla LOD
    /// rows draw shadows only within 25-64 m). Every map: Painted World 20 such pieces (sky dome, 2.9 km cliffs
    /// m800000), Undead Settlement 7 (8 km terrain shells); a few very large near pieces (Irithyll m004520, 1.1 km) lose
    /// their sun shadow too.
    /// </summary>
    public const float NoSunShadowRadius = 256f;

    /// <summary>The row for a map piece of this radius (metres), a sky apart (<see cref="MapSkyDraw.RowFor"/>).</summary>
    public static short RowFor(float radius)
    {
        for (int i = 0; i < TextureBySize.Length; i++)
            if (radius <= TextureBySize[i].Radius)
                return (short)(FirstRow + i);
        return (short)(FirstRow + TextureBySize.Length - 1);
    }

    /// <summary>
    /// Points each map piece of a layout that names <see cref="FirstRow"/> at the row for its size: the radius of its
    /// model's box (<paramref name="radiusOf"/>, null when unknown, which keeps the row) times the piece's largest scale.
    /// A sky (<paramref name="isDome"/>, asked with the model and that radius) takes its row of the sky phase
    /// (<see cref="MapSkyDraw"/>). Returns a line for the log.
    /// </summary>
    public static string PointBySize(MSBE msb, Func<string, float?> radiusOf, Func<string, float, bool>? isDome = null)
    {
        var counts = new int[TextureBySize.Length];
        var domes = new List<string>();
        foreach (var piece in msb.Parts.MapPieces)
        {
            if (piece.PartsDrawParamID != FirstRow || radiusOf(piece.ModelName) is not { } radius)
                continue;
            var scale = piece.Scale == Vector3.Zero ? 1f : MathF.Max(MathF.Abs(piece.Scale.X), MathF.Max(MathF.Abs(piece.Scale.Y), MathF.Abs(piece.Scale.Z)));
            if (isDome?.Invoke(piece.ModelName, radius * scale) == true)
            {
                piece.PartsDrawParamID = MapSkyDraw.RowFor(radius * scale);
                domes.Add($"{piece.Name} ({radius * scale / 1000:0.0} km, row {piece.PartsDrawParamID})");
                continue;
            }
            var row = RowFor(radius * scale);
            piece.PartsDrawParamID = row;
            counts[row - FirstRow]++;
        }
        var parts = Enumerable.Range(0, counts.Length).Where(i => counts[i] > 0)
            .Select(i => $"{counts[i]} {(i == 0 ? $"up to {TextureBySize[0].Radius:0} m" : i == counts.Length - 1 ? $"over {TextureBySize[i - 1].Radius:0} m" : $"up to {TextureBySize[i].Radius:0} m")} (+{TextureBySize[i].Extra:0} m)");
        return $"texture distance by size: pieces by radius, and how much further out they load full textures: {string.Join(", ", parts)}"
               + (counts.Where((_, i) => TextureBySize[i].Behind > 0).Sum() is > 0 and var wide ? $"; {wide} wide pieces sort by their far side, behind the effects before them" : "")
               + (domes.Count > 0 ? $"; skies drawn first, in Elden Ring's sky phase: {string.Join(", ", domes)}" : "");
    }

    /// <summary>Adds (or replaces) the rows (one per size of <see cref="TextureBySize"/>) and returns the first one's ID. Each gets an LOD twin for every pair of distances in <paramref name="lods"/> (<see cref="AddLodTwins"/>).</summary>
    public static short AddRow(PARAM param, IReadOnlyList<Lod> lods)
    {
        param.Rows.RemoveAll(r => r.ID >= FirstRow && r.ID < FirstRow + TextureBySize.Length);
        var template = param[TemplateRow] ?? param[VanillaRow] ?? param.Rows.FirstOrDefault()
                       ?? throw new InvalidDataException("PartsDrawParam has no rows to copy");
        const float distance = TextureDistance;
        for (int i = 0; i < TextureBySize.Length; i++)
        {
            var row = new PARAM.Row(template) { ID = FirstRow + i, Name = i == 0 ? "DS3 map piece" : $"DS3 map piece, radius up to {TextureBySize[i].Radius:0} m" };
            Set(row, "lv01_BorderDist", None);
            Set(row, "lv01_PlayDist", 0f);
            Set(row, "drawDist", None);
            Set(row, "drawFadeRange", 0f);
            Set(row, "tex_lv01_BorderDist", distance + TextureBySize[i].Extra);
            Set(row, "tex_lv01_PlayDist", TextureBand);
            Set(row, "IncludeLodMapLv", (sbyte)0);
            Set(row, "lodType", (byte)1);
            Set(row, "DistantViewModel_BorderDist", None);
            Set(row, "DistantViewModel_PlayDist", 0f);
            // Whatever the template says, the row must not turn a piece into a shadow or reflection proxy.
            Set(row, "isShadowOnly", (sbyte)0);
            Set(row, "drawOnlyReflectCam", (sbyte)0);
            Set(row, "zSortOffsetForNoFarClipDraw", TextureBySize[i].Behind);
            if (TextureBySize[i].Radius > NoSunShadowRadius)
            {
                row.Name += ": far scenery, casts no sun shadow";
                Set(row, "isDirLightShadowSrc", (sbyte)0);
                Set(row, "isPointLightShadowSrc", (sbyte)0);
            }
            param.Rows.Add(row);
        }
        AddLodTwins(param, lods);
        MapSkyDraw.AddRows(param, param[FirstRow + TextureBySize.Length - 1]!);
        param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return FirstRow;
    }

    /// <summary>
    /// For every map piece row of ours (<see cref="IsPieceRow"/>), one twin per pair of distances in <paramref name="lods"/>,
    /// <see cref="LodOffset"/> up and a block apart, with the same settings, that switches to DS3's lower detail lists there.
    /// </summary>
    public static void AddLodTwins(PARAM param, IReadOnlyList<Lod> lods)
    {
        param.Rows.RemoveAll(r => r.ID >= LodRow && r.ID <= LastRow);
        foreach (var row in param.Rows.Where(r => IsPieceRow(r.ID)).ToList())
            for (int block = 0; block < lods.Count; block++)
            {
                var lod = lods[block];
                var twin = new PARAM.Row(row) { ID = row.ID + LodOffset + block * LodBlockSize, Name = $"{row.Name}, lower detail at {lod.Short}" };
                Set(twin, "lv01_BorderDist", lod.Near);
                Set(twin, "lv01_PlayDist", lod.NearBand);
                Set(twin, "lv12_BorderDist", lod.Far);
                Set(twin, "lv12_PlayDist", lod.FarBand);
                Set(twin, "lv23_BorderDist", None);
                Set(twin, "lv23_PlayDist", 0f);
                // Vanilla's LOD rows fade one level into the next instead of popping.
                Set(twin, "enableCrossFade", 1u);
                param.Rows.Add(twin);
            }
    }

    internal static void Set(PARAM.Row row, string field, object value)
    {
        var cell = row.Cells.FirstOrDefault(c => c.Def.InternalName == field);
        if (cell is not null)
            cell.Value = Convert.ChangeType(value, cell.Value.GetType());
    }

    /// <summary>
    /// Writes the row into the mod's regulation and returns the ID map pieces should name. If that fails the pieces
    /// name a vanilla row instead, so they are never left pointing at a row that doesn't exist.
    /// </summary>
    public static (short Row, string Note) Write(PorterContext ctx, IReadOnlyList<Lod> lods)
    {
        try
        {
            var regulation = ActionButtons.LoadRegulation(ctx);
            var param = regulation.Get(ParamName) ?? throw new InvalidDataException("Elden Ring has no PartsDrawParam");
            var template = param[TemplateRow] is not null ? TemplateRow : param[VanillaRow] is not null ? VanillaRow : param.Rows[0].ID;
            var id = AddRow(param, lods);
            regulation.Save(ctx.ModPath("regulation.bin"));
            return (id, $"map piece draw settings: PartsDrawParam row {id} (a copy of row {template}, unlimited draw distance, no LOD switching, "
                        + $"full textures within {TextureDistance:F0} m, "
                        + $"further for larger pieces: rows {id + 1} to {id + TextureBySize.Length - 1})"
                        + $"; for models with DS3's lower detail lists, the same rows switching at "
                        + string.Join(", ", lods.Select((lod, block) => $"{lod.Short} (row + {LodOffset + block * LodBlockSize})")))
                        + $"; skies: rows {MapSkyDraw.FirstRow} to {MapSkyDraw.FirstRow + MapSkyDraw.Rows - 1}, drawn first");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return (VanillaRow, $"map piece draw settings: could not add a PartsDrawParam row ({ex.Message}); pieces use vanilla row {VanillaRow}");
        }
    }
}
