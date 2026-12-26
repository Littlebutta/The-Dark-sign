using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Estus in a DS3 run. Elden Ring refills and upgrades only flasks of its own, so DS3's Estus is the Flask of Crimson Tears, the
/// Ashen Estus the Flask of Cerulean Tears, and DS3's shards the seeds and tears those are upgraded with
/// (<see cref="GoodsPort.Equivalents"/>). Both games start with four charges, and there it ends:
/// <list type="bullet">
/// <item>every one of DS3's 11 Estus Shards is a charge more, up to 15 (darksouls3.wiki.fextralife.com, Estus Shard); Elden Ring
/// asks 1, 1, 2, 2, 3, 3, 4, 4, 5 and 5 Golden Seeds for its ten (eldenring.wiki.gg, Golden Seed), so 11 of them stopped at 9.
/// A shard now holds the seeds of its charge (<see cref="Seeds"/>), and the run ends with Elden Ring's 14;</item>
/// <item>a gulp gives 250 health in both at first, 335 and 345 after the first Undead Bone Shard, and 600 and 780 after the tenth.
/// In a DS3 run it gives DS3's (<see cref="Swaps"/>, laid over by the menu as the other rows of <see cref="RunRows"/>).</item>
/// </list>
/// </summary>
public static class Flasks
{
    /// <summary>DS3's Estus Shard (EquipParamGoods).</summary>
    public const int EstusShard = 2141;

    /// <summary>What Elden Ring asks for each charge past the fourth.</summary>
    private static readonly int[] Cost = [1, 1, 2, 2, 3, 3, 4, 4, 5, 5];

    /// <summary>The lots with DS3's shards, in the order the places are walked through: High Wall, Undead Settlement, Road of
    /// Sacrifices, Farron Keep, Cathedral, Smouldering Lake, Irithyll Dungeon (the mimic), Anor Londo, Consumed King's Garden, Lothric
    /// Castle, and Firelink Shrine's rafters, which most reach late and some early.</summary>
    private static readonly int[] Shards = [3000000, 3100450, 3300030, 3300530, 3500200, 3800590, 21203051, 3700090, 3000650, 3410100, 4000180];

    /// <summary>How many seeds stand for a shard of this DS3 lot: as many as the next charge costs when they are found in order. 1
    /// for the eleventh, which Elden Ring has no charge for.</summary>
    public static int Seeds(int ds3Lot) => Array.IndexOf(Shards, ds3Lot) is >= 0 and var i && i < Cost.Length ? Cost[i] : 1;

    /// <summary>The highest upgrade of a flask: 12 in Elden Ring, 10 in DS3, whose last goes on for the two more.</summary>
    private const int Upgrades = 12;

    // Each flask is two goods rows an upgrade, an empty one and, from this number on, the full one with the effect of a gulp.
    private static readonly (string What, int Er, int Ds3, string ErField, string Ds3Field)[] Kinds =
    [
        ("health of a flask", 1001, 151, "changeHpEstusFlaskPoint", "subHpPoint"),
        ("focus of a flask", 1051, 191, "changeMpEstusFlaskPoint", "subMpPoint"),
    ];

    /// <summary>Elden Ring's effect of each gulp and what DS3's gives instead.</summary>
    public static IEnumerable<(int Effect, string Field, double Value, string What)> Swaps(Func<string, PARAM?> er, Func<string, PARAM?> ds3)
    {
        if (er("EquipParamGoods") is not { } erGoods || ds3("EquipParamGoods") is not { } ds3Goods || ds3("SpEffectParam") is not { } effects)
            yield break;
        foreach (var kind in Kinds)
        {
            double? last = null;
            for (int upgrade = 0; upgrade <= Upgrades; upgrade++)
            {
                if (ds3Goods[kind.Ds3 + 2 * upgrade] is { } own && ParamDefaults.Int(own, "SuppleItemType") > 0 && effects[ParamDefaults.Int(own, "refId1")] is { } gulp
                    && ParamDefaults.Cell(gulp, kind.Ds3Field)?.Value is { } gives && Convert.ToDouble(gives) < 0)
                    last = Convert.ToDouble(gives);
                if (last is { } value && erGoods[kind.Er + 2 * upgrade] is { } flask && ParamDefaults.Int(flask, "refId_default") is > 0 and var effect)
                    yield return (effect, kind.ErField, value, kind.What);
            }
        }
    }
}
