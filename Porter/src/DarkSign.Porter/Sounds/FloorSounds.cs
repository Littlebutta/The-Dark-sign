using System.Text;
using DarkSign.Porter.Maps;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// DS3's sounds that go by the floor (TAE sound kind 8: steps, landings, bodies falling), chosen by the floor in Elden Ring.
/// <para><b>DS3</b> (DarkSoulsIII.exe 1.15.2, +0x6416f0): the floor under the character goes through SeMaterialConvertParam
/// (1 to 49 stay as they are) and takes the place of the last two digits of the sound's number. A Hollow Soldier's step
/// 110001001 is c110001005 on grass, c110001014 on bones and c110001021 in water. A number the character's event file
/// doesn't have is silent, and DS3 counts on it: Yhorm's c526001521 has no other floor beside it, being the splash his
/// steps add in water.</para>
/// <para><b>Elden Ring</b> (eldenring.exe 2.7.2, +0x455660, once a frame for every character, and for each new sound object):
/// the floor's row of WwiseValueToStrParam_Switch_DeffensiveMaterial names a value ("_005_Grass") of the Wwise switch group
/// "DeffensiveMaterial" on the character's sound objects, and a switch container in the sound bank picks by it. 346
/// containers in cs_main do.</para>
/// <para>So a floor sound is a switch container with DS3's variant for every floor (<see cref="Branches"/>). Up to
/// 2026-12-25 the port played the number as the move writes it, the stone one, on every floor.</para>
/// </summary>
public static class FloorSounds
{
    /// <summary>Elden Ring's table of the floors' names, and the switch group it is for.</summary>
    public const string Table = "WwiseValueToStrParam_Switch_DeffensiveMaterial", Group = "DeffensiveMaterial";

    /// <summary>DS3's floors: the materials SeMaterialConvertParam leaves as they are.</summary>
    public const int FirstFloor = 1, LastFloor = 49;

    /// <summary>The plain floor, which stands for a floor DS3 made no variant for, and "none" (29), which stays silent.</summary>
    public const int Stone = 1, None = 29;

    /// <summary>The names Elden Ring gives DS3's floors: the row of each floor's number, or of the floor ours starts from.</summary>
    public static Dictionary<int, string> Names(PARAM table)
    {
        var names = new Dictionary<int, string>();
        for (int floor = FirstFloor; floor <= LastFloor; floor++)
            // A row: four bytes, then the name in 32 (Paramdex has no def for it).
            if (table[HitMaterials.StartsFrom(floor)] is { } row && row.Cells[0].Value is byte[] { Length: 36 } bytes
                && Encoding.ASCII.GetString(bytes, 4, 32).TrimEnd('\0') is { Length: > 0 } name)
                names[floor] = name;
        return names;
    }

    /// <summary>The sound DS3 plays for a floor sound's number on a floor.</summary>
    public static int On(int id, int floor) => id / 100 * 100 + floor;

    /// <summary>DS3's variants of a floor sound: the floors it has one for (<paramref name="has"/>: whether DS3 has a c-sound).</summary>
    public static List<int> Variants(int id, Func<int, bool> has) => Enumerable.Range(FirstFloor, LastFloor).Where(f => has(On(id, f))).ToList();

    /// <summary>
    /// The number a floor sound is ported under and whether it goes by the floor: its number for stone, going by the floor
    /// when DS3 has a variant for any other one. A number DS3 has no variant of at all stays as it is (the samples may carry it).
    /// </summary>
    public static (bool ByFloor, int Id) Ported(int id, Func<int, bool> has)
    {
        var floors = Variants(id, has);
        return floors.Any(f => f != Stone) ? (true, On(id, Stone)) : (false, floors.Count > 0 ? On(id, Stone) : id);
    }

    /// <summary>
    /// The floor whose DS3 variant each of Elden Ring's names plays, 0 for silence. Elden Ring has one name for some floors
    /// DS3 tells apart (its stone is DS3's 1, 2, 10, 16 and more): the floor of the name's own number comes first ("_001_"),
    /// then the lowest. On a floor without a variant a sound that has one for stone plays that: DS3 made variants for the
    /// floors a character walks on in its own map, and this one may stand on another (F1 menu, waves, randomizer). A sound
    /// without a stone variant is an extra for its floors and stays silent on the others, as in DS3.
    /// </summary>
    public static List<(string Name, int Floor)> Branches(IReadOnlyDictionary<int, string> names, IReadOnlySet<int> variants)
    {
        int other = variants.Contains(Stone) ? Stone : 0;
        return names.GroupBy(n => n.Value).OrderBy(g => g.Min(n => n.Key)).Select(g =>
        {
            int own = g.Key.Length > 4 && int.TryParse(g.Key.AsSpan(1, 3), out int number) ? number : 0;
            var has = g.Select(n => n.Key).Where(variants.Contains).OrderBy(f => f != own).ThenBy(f => f).ToList();
            return (g.Key, has.Count > 0 ? has[0] : g.Any(n => n.Key == None) ? 0 : other);
        }).ToList();
    }
}
