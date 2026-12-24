using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The draw switches DS3 sets on each placed enemy, person and boss: whether it casts a shadow from the sun and from
/// lamps, whether shadows fall on it, and whose fog it stands in.
///
/// Of the 2,542 enemies in DS3's 16 maps 2,481 cast no shadow from lamps (only 61 do, most of them in Irithyll Dungeon:
/// 17 of its 34 c2230 and 8 of its 9 c2070), 133 cast none from the sun and 118 take none
/// (the Cathedral's crowd of deacons, 40 of the Painted World's 48 c6090). The port kept whatever the Elden Ring enemy
/// had that it copied the placement from, usually "the draw row decides", and every character's draw row (PartsDrawParam
/// 9 to 15) says it casts from the sun and from lamps: every enemy near a torch threw a shadow DS3 doesn't have.
///
/// Elden Ring's program (2.7.2, the character's draw set-up +0x4cf7d0) reads each switch as a pair of bytes: the first
/// says whether the placement decides, the second how; with the first at 0 the row decides. The layout library's names
/// for these bytes are guesses that don't fit: lamps are IsShadowSrc and IsStaticShadowSrc (+0xcf07e0), the sun
/// IsCascade3ShadowSrc and UnkE0F (+0xcf0750), taking shadows UnkE10 and IsShadowDest (+0xcf0850), drawn into shadows
/// alone DrawOnlyReflectCam and EnableOnAboveShadow (+0xcf08a0).
///
/// Light set and fog go the same way for a character (+0x3f70d0, run as it walks): the placement's number, or with -1
/// the number of the floor under it. <see cref="MapLightSets.Carry"/> writes the light set.
/// </summary>
public static class EnemyDrawSwitches
{
    public static void Carry(MSB3.Part.EnemyBase src, MSBE.Part.EnemyBase part)
    {
        (part.IsCascade3ShadowSrc, part.UnkE0F) = (1, On(src.ShadowSource));
        (part.IsShadowSrc, part.IsStaticShadowSrc) = (true, On(src.PointLightShadowSource));
        (part.UnkE10, part.IsShadowDest) = (1, src.ShadowDest);
        // No DS3 enemy is drawn into shadows alone.
        (part.DrawOnlyReflectCam, part.EnableOnAboveShadow) = (false, 0);
        // -1 (2,209 of them) is the floor's fog, 0 the map's own; the three on row 1 are in the map's own as well, the
        // port has no numbered fog rows.
        part.Gparam.FogParamID = Math.Min(src.Gparam.FogParamID, 0);
    }

    private static byte On(bool on) => on ? (byte)1 : (byte)0;

    /// <summary>One line for the map's report.</summary>
    public static string Line(IEnumerable<MSBE.Part.EnemyBase> enemies)
    {
        var all = enemies.Where(e => e.IsShadowSrc && e.IsCascade3ShadowSrc == 1).ToList();
        return $"enemy shadows: {all.Count} as DS3 sets them, {all.Count(e => e.UnkE0F != 0)} cast from the sun, " +
            $"{all.Count(e => e.IsStaticShadowSrc != 0)} from lamps, {all.Count(e => !e.IsShadowDest)} take no shadow";
    }
}
