using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// How far away DS3 swaps each map piece for its lower detail triangle lists. Every DS3 part names a row of DS3's LodParam
/// (its LodParamID, -1 for row 0): level 1 beyond lv01_BorderDist, level 2 beyond lv12_BorderDist. Row 0 says 15 and 30 m,
/// but most pieces of the later maps name others (Data0.bdt, 2026-12-24; fields named by Paramdex): 60 and 120 m (row 50, most of
/// Irithyll and a third of the Ringed City), 20 and 100 m (26, nearly all of the Archives), 40 and 1000 m (1, most of Lothric
/// Castle), never (19 and 61, a quarter of the Cathedral, a third of the Painted World, Filianore's Rest).
/// <para>
/// Until this was read every piece took vanilla Elden Ring's distances, 30 and 60 m (<see cref="MapDrawParams.Lod.Vanilla"/>), so
/// the far towers and walls of those maps were rougher than DS3's (level 2 has a quarter of the triangles). Now each piece takes
/// its own row's, and never less than Elden Ring's: nothing gets rougher than it was.
/// </para>
/// <para>
/// Cost, in vertices drawn in every direction from the floors DS3 lets the player stand on (offline, 2026-12-24): up to 1.52
/// times as many in the Cathedral, 1.26 in Irithyll, 1.21 in the Undead Settlement, at most 1.2 elsewhere. With DS3's own
/// display lists, which hide what a wall hides, every map measured draws less than it did before both. Filianore's Rest wasn't
/// (at most twice as many, from the lowest count of all maps).
/// </para>
/// <para>
/// Each different pair of distances is a block of PartsDrawParam rows (<see cref="MapDrawParams.AddLodTwins"/>), numbered from
/// the whole LodParam, so every map and the regulation agree on them. A piece DS3 never swaps keeps the row without detail
/// levels. LodParam's lv23_BorderDist (45 to 500 m on small things) may be where DS3 stops drawing a part; no DS3 picture has
/// shown that yet, so it isn't used.
/// </para>
/// </summary>
public sealed class MapLodDistances
{
    public const string ParamName = "LodParam";

    /// <summary>A row that swaps no nearer than this (metres) never swaps in a DS3 map: only skies and far land are further.</summary>
    public const float Never = 1000f;

    private readonly Dictionary<int, int> _blocks = [];
    private readonly List<MapDrawParams.Lod> _steps = [MapDrawParams.Lod.Vanilla];

    /// <summary>The different pairs of distances, by block. The first is Elden Ring's.</summary>
    public IReadOnlyList<MapDrawParams.Lod> Steps => _steps;

    /// <summary>Why the maps use only Elden Ring's distances, or null.</summary>
    public string? Problem { get; private init; }

    public MapLodDistances(IEnumerable<(int Id, MapDrawParams.Lod Ds3)> rows)
    {
        foreach (var (id, ds3) in rows.OrderBy(r => r.Id))
        {
            if (ds3.Near >= Never)
            {
                _blocks[id] = -1;
                continue;
            }
            var er = MapDrawParams.Lod.Vanilla;
            var step = new MapDrawParams.Lod(MathF.Max(ds3.Near, er.Near), MathF.Max(ds3.Far, er.Far));
            int block = _steps.IndexOf(step);
            if (block < 0)
            {
                block = _steps.Count;
                _steps.Add(step);
            }
            _blocks[id] = block;
        }
        if (_steps.Count > MapDrawParams.LodBlocks)
            throw new InvalidDataException($"DS3's {ParamName} has {_steps.Count} different distances, more than the {MapDrawParams.LodBlocks} blocks of rows kept for them");
    }

    /// <summary>Reads DS3's LodParam. When it can't be read, every piece takes Elden Ring's distances and the log says so.</summary>
    public static MapLodDistances Load(PorterContext ctx)
    {
        try
        {
            var param = ctx.LoadParams(PorterGame.DarkSouls3).Get(ParamName) ?? throw new InvalidDataException($"DS3 has no {ParamName}");
            return new MapLodDistances(param.Rows.Select(r => (r.ID, new MapDrawParams.Lod(
                Convert.ToSingle(r["lv01_BorderDist"].Value), Convert.ToSingle(r["lv12_BorderDist"].Value)))));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new MapLodDistances([]) { Problem = ex.Message };
        }
    }

    /// <summary>What a piece with this LodParamID adds to its PartsDrawParam row: its block, or 0 when DS3 never swaps it.</summary>
    public short OffsetOf(int lodParamId) =>
        _blocks.GetValueOrDefault(lodParamId < 0 ? 0 : lodParamId, 0) is >= 0 and var block ? (short)(MapDrawParams.LodOffset + block * MapDrawParams.LodBlockSize) : (short)0;

    /// <summary>
    /// Points the pieces of a layout whose models have lower detail lists at the rows for their distances.
    /// <paramref name="lodParamOf"/> gives a piece's DS3 LodParamID by part name (null: not a DS3 piece, row 0). Returns a line for the log.
    /// </summary>
    public string Point(MSBE msb, Func<string, bool> hasLod, Func<string, int?> lodParamOf)
    {
        var counts = new SortedDictionary<int, int>();
        foreach (var piece in msb.Parts.MapPieces.Where(p => MapDrawParams.IsPieceRow(p.PartsDrawParamID) && hasLod(p.ModelName)))
        {
            var offset = OffsetOf(lodParamOf(piece.Name) ?? 0);
            piece.PartsDrawParamID += offset;
            counts[offset] = counts.GetValueOrDefault(offset) + 1;
        }
        int switching = counts.Where(c => c.Key > 0).Sum(c => c.Value);
        return $"lower detail by distance: {switching} of {msb.Parts.MapPieces.Count} map pieces, as DS3's {ParamName} says but no nearer than Elden Ring's: "
               + string.Join(", ", counts.Select(c => c.Key == 0 ? $"{c.Value} never" : $"{c.Value} at {_steps[(c.Key - MapDrawParams.LodOffset) / MapDrawParams.LodBlockSize].Short} (row + {c.Key})"))
               + (Problem is null ? "" : $"; {ParamName} not read ({Problem}), so Elden Ring's for all");
    }
}
