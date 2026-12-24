using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// When DS3's skies are drawn in Elden Ring: before every effect and every other see-through surface.
/// <para>
/// <b>What was wrong (seen 2026-12-24 on the 1.0.1110 shots, the cause worked out offline):</b> effects vanished wherever
/// the sky was behind them. The Archives' fog wall at Lothric Castle's last bonfire (3011951) hung only in front of the
/// castle's walls, a hole of bare sky in its middle; Archdragon Peak's smoke (3201950) ended at the outline of the tower
/// behind it. Elden Ring sorts see-through surfaces by the depth of their model's middle in the view (Paramdex's
/// definition of PartsDrawParam's zSortOffsetForNoFarClipDraw: "the base point is the origin for the sky phase, the middle of the model's
/// box for the rest"). A sky's box is 20 km across and its middle is near the map's origin: where the player looked away
/// from the origin the sky's cloud layers counted as nearer than the fog wall 12 m ahead, and were drawn over it. The
/// two shots above have the sky's middle 223 m and 120 m behind the camera; the Dreg Heap's (5001953-270), whose dome has
/// its middle 2.9 km ahead, show their haze.
/// </para>
/// <para>
/// <b>What Elden Ring does:</b> its own skies (AEG096_000 and on, PartsDrawParam rows 840 to 869, 10021, 49821) are drawn in
/// a phase of their own (isSkydomeDrawPhase 1), each with a sort depth (8000, 6000, 2048...) that says which lies behind
/// which, and cast and take no shadow. Large see-through scenery outside that phase has a sort depth too (row 899: 4000,
/// 49845: 2048, 49820: 512). The port set none of it.
/// </para>
/// <para>
/// <b>Now:</b> a dome (<see cref="IsDome"/>) takes a row of the sky phase with its radius as sort depth
/// (<see cref="RowFor"/>), and every other large piece and object sorts by its far side instead of its middle
/// (<see cref="MapDrawParams.TextureBySize"/>, <see cref="ObjectPort.DrawBySize"/>: Behind), so cloud seas, mountain rings,
/// far scenery's own haze (<see cref="MapFarFog"/>) and wide water lie behind what happens in front of them. The domes stay
/// where DS3 has them: Elden Ring's follow the camera (isTraceCameraXZ), DS3's stand still.
/// </para>
/// <para>
/// <b>The eclipse's sky (seen 2026-12-24 on the c2-N shots):</b> five maps hold a second sky, o008960, for the time after
/// the Lords are enthroned (<see cref="MapStates"/>). In the sky phase the depth is the row's alone and nearer domes don't
/// cover farther ones, so of two skies in one row the wrong one can lie on top: orange over the Undead Settlement and
/// the High Wall (both skies in the 14 km row), and by its rows also over Lothric Castle (15 km against the eclipse's 14),
/// though the map's script turns it off. On the Road of Sacrifices the map's own sky (12 km) lay on top and was DS3's,
/// cloud for cloud. A sky no map shows from the start therefore takes the last row (<see cref="OtherStateRow"/>), behind
/// every other: it can only be seen once the map's own sky is turned off, which is when DS3 shows it.
/// </para>
/// <para>
/// A sky's see-through layers can stand in a model of their own (<see cref="MapSkyLayers"/>), on the row that lies half a
/// kilometre before the sky's: over their own sky, under every nearer one.
/// </para>
/// </summary>
public static class MapSkyDraw
{
    /// <summary>The domes' PartsDrawParam rows, just below the map pieces' (<see cref="MapDrawParams.FirstRow"/>); vanilla has none from 9000 to 9944.</summary>
    public const short FirstRow = MapDrawParams.FirstRow - Rows, Rows = 20;

    /// <summary>The smallest dome (metres, half the diagonal of its box). DS3's are 7.5 to 14.6 km.</summary>
    public const float MinRadius = 4096f;

    /// <summary>
    /// Whether a DS3 model is a sky: at least <see cref="MinRadius"/> in radius, drawn unlit throughout (what the port
    /// leaves out doesn't count) and closed off by a picture that nothing shows through.
    /// </summary>
    public static bool IsDome(IReadOnlyCollection<MapModelPort.MeshInfo> meshes, float radius) =>
        radius >= MinRadius
        && meshes.Where(m => m.Kind != "none").All(m => MapUnlitLight.Applies(m.Kind))
        && meshes.Any(m => m.Kind is "nolight" or MapSkyDomes.Kind);

    /// <summary>
    /// The sort depth of row <paramref name="i"/>: 5 to 24 km, one row a kilometre, so that the two domes of a map (the
    /// Kiln's of 10.0 and 11.0 km, the Dreg Heap's of 10.5 and 12.0, the Ringed City's of 7.5 and 9.5) don't tie and the
    /// outer one is drawn first.
    /// </summary>
    public static float Depth(int i) => 1000f * (i + 5);

    /// <summary>The row for a dome of this radius: the first whose depth reaches it.</summary>
    public static short RowFor(float radius)
    {
        int i = 0;
        while (i < Rows - 1 && Depth(i) < radius)
            i++;
        return (short)(FirstRow + i);
    }

    /// <summary>The row, behind every other sky's, for a sky that only another state of its map shows. DS3's largest dome (14.6 km) is far from it.</summary>
    public const short OtherStateRow = FirstRow + Rows - 1;

    /// <summary>The rows of the skies' own see-through layers (<see cref="MapSkyLayers"/>), one for each sky row, just below them.</summary>
    public const short FirstLayerRow = FirstRow - Rows;

    /// <summary>The row for the see-through layers of a sky in <paramref name="skyRow"/>; any other row is kept.</summary>
    public static short LayerRowFor(short skyRow) => skyRow is >= FirstRow and < FirstRow + Rows ? (short)(skyRow - Rows) : skyRow;

    public static bool IsOurs(int id) => id >= FirstLayerRow && id < FirstRow + Rows;

    /// <summary>Adds (or replaces) the domes' rows: copies of the largest map pieces' (<paramref name="farPiece"/>) in the sky phase.</summary>
    public static void AddRows(PARAM param, PARAM.Row farPiece)
    {
        param.Rows.RemoveAll(r => IsOurs(r.ID));
        for (int i = 0; i < 2 * Rows; i++)
        {
            bool layers = i >= Rows;
            float depth = layers ? Depth(i - Rows) - 500 : Depth(i);
            var row = new PARAM.Row(farPiece) { ID = layers ? FirstLayerRow + i - Rows : FirstRow + i, Name = layers ? $"DS3 sky layers at {depth:0} m" : $"DS3 sky, radius up to {depth:0} m" };
            MapDrawParams.Set(row, "isSkydomeDrawPhase", (byte)1);
            MapDrawParams.Set(row, "zSortOffsetForNoFarClipDraw", depth);
            MapDrawParams.Set(row, "isDirLightShadowSrc", (sbyte)0);
            MapDrawParams.Set(row, "isPointLightShadowSrc", (sbyte)0);
            MapDrawParams.Set(row, "isShadowDst", (sbyte)0);
            param.Rows.Add(row);
        }
    }
}
