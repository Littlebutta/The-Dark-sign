using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Which of an armour piece's parts show with which other piece. A piece has several versions of its ends (a sleeve for a
/// gauntlet over it and one for a bare arm, a collar for a helm and one for none), each under a number in its materials'
/// names ("#26#..."), and the row of the piece worn next to it hides all but the one that fits.
///
/// The two games number them differently, and where a number is the same it often means the opposite: legs 51 is the narrow
/// one in DS3 and the wide one in Elden Ring. Up to 1.0.1225 the meshes kept DS3's numbers and the rows took Elden Ring's
/// flags for them, so a DS3 piece showed two versions at once, one through the other, or the wrong one. Read off all 1,679
/// armour files (enemy-diag parts) and all rows of both games, 2026-12-24:
/// <list type="bullet">
/// <item>Hidden by the chest: the gauntlet's end up to the elbow (DS3 20) or over it (21), and up to the shoulder (23) or not
/// (22); in Elden Ring 20 and 21 are pieces added to it. The helm's neck: 41, 43, 42 from narrow to wide, Elden Ring's 43, 42,
/// 41, 40; a hood's cloth 74, 75 and the short 76, Elden Ring's 46, 47, 48 and the short 49. The legs, 51 narrow and 52 wide (52
/// the wider in 45 of DS3's 51 files with both, 51 in 68 of Elden Ring's 80); their waist 54, 55 (56, 55); the skirt on them 57
/// narrow, 58 wide (the other way round); their knees 56 (53 wide, 54 narrow).</item>
/// <item>Hidden by the gauntlets: the narrow sleeve 25 short, 26 long (24, 25, 26), the wide one 27 short, 28 long (the same).</item>
/// <item>Hidden by the helm: the collars 30, 32, 34 low, 31, 33, 35 high (33, 23, 36 and 32, 34, 37).</item>
/// <item>Hidden by the legs: the chest's skirt, 36 and for wide trousers 37; Elden Ring's 71, and 72 for bare legs.</item>
/// </list>
/// Both games' rows for a bare head, body, arms and legs agree with this. A DS3 number with a like in Elden Ring gets that
/// one's. The others get one of the 14 numbers none of Elden Ring's armour has (<see cref="FirstOwn"/> to 94), and Elden
/// Ring's rows are given flags for them (<see cref="MarkElden"/>), which changes nothing about its own pieces. So DS3's pieces
/// fit each other exactly as in DS3, and either game's fit the other's.
/// </summary>
public static class HideNumbers
{
    private const int Chest = 2, Hands = 1, Helm = 5, Legs = 6;

    /// <summary>The first of the numbers none of Elden Ring's armour, bodies or hair has.</summary>
    public const int FirstOwn = 81;

    /// <param name="Ds3">The number in DS3's models.</param>
    /// <param name="Er">Its number here.</param>
    /// <param name="Hider">The slot whose rows hide it.</param>
    /// <param name="WithErPiece">For a number of its own: whether an Elden Ring piece with these flags hides it.</param>
    private sealed record Number(int Ds3, int Er, int Hider, Func<byte[], bool>? WithErPiece = null);

    private static readonly Number[] Numbers =
    [
        new(21, 20, Chest), new(23, 21, Chest), new(20, 81, Chest, er => er[20] == 0), new(22, 82, Chest, er => er[21] == 0),
        new(41, 43, Chest), new(42, 40, Chest), new(43, 89, Chest, er => er[41] != 0 && er[42] != 0),
        // The neck cloth of helms without other versions: DS3's bare body hides it.
        new(40, 88, Chest, er => er[40] == 0),
        new(74, 46, Chest), new(76, 49, Chest), new(75, 94, Chest, er => er[47] != 0 && er[48] != 0),
        new(51, 52, Chest), new(52, 51, Chest), new(54, 56, Chest), new(55, 55, Chest), new(57, 58, Chest), new(58, 57, Chest),
        new(53, 91, Chest, er => er[55] != 0 && er[56] != 0), new(56, 92, Chest, er => er[53] != 0 && er[54] != 0),
        // The upper halves of two leg pieces (lg_m_2250, lg_m_9800), each shown under one chest piece only (Desert Pyromancer
        // Garb, Antiquated Dress), so one number does for both; and the second's waist, shown where the waist is.
        new(50, 90, Chest, _ => true), new(72, 90, Chest, _ => true), new(73, 93, Chest, er => er[55] != 0),
        new(25, 83, Hands, er => er[26] == 0), new(26, 26, Hands), new(27, 27, Hands), new(28, 28, Hands),
        new(30, 33, Helm), new(31, 32, Helm), new(32, 23, Helm), new(33, 34, Helm), new(34, 36, Helm), new(35, 37, Helm),
        new(36, 84, Legs, _ => false), new(37, 85, Legs, _ => true),
        // One chest piece's skirt (bd_m_3200) and its version for Lapp's Leggings.
        new(71, 86, Legs, _ => false), new(70, 87, Legs, _ => true),
    ];

    private static readonly Dictionary<int, int> Mine = Numbers.ToDictionary(n => n.Ds3, n => n.Er);

    /// <summary>The number the meshes DS3 has under <paramref name="ds3"/> get. Numbers of the body and hair stay.</summary>
    public static int Of(int ds3) => Mine.GetValueOrDefault(ds3, ds3);

    /// <summary>
    /// The flags of a DS3 piece at every number of Elden Ring's armour and of <see cref="Numbers"/> that its slot decides: 1
    /// hides. Elden Ring's versions are shown one at a time, so where DS3 has fewer of them the unused ones are hidden, and
    /// where a DS3 piece shows none the one that fits best is shown.
    /// </summary>
    public static SortedDictionary<int, byte> Flags(int category, byte[] ds3)
    {
        var flags = new SortedDictionary<int, byte>();
        foreach (var group in Numbers.Where(n => n.Hider == category).GroupBy(n => n.Er))
            flags[group.Key] = group.All(n => ds3[n.Ds3] != 0) ? (byte)1 : (byte)0;
        void Set(int er, bool hidden) => flags[er] = hidden ? (byte)1 : (byte)0;
        bool Shown(int number) => ds3[number] == 0;
        switch (category)
        {
            case Chest:
                Set(77, !Shown(23));
                Set(41, !Shown(43));
                Set(42, Shown(41) || Shown(42) || Shown(43));
                Set(44, Shown(41));
                Set(45, !Shown(41));
                Set(47, true);
                Set(48, !Shown(75) && (Shown(74) || Shown(76)));
                Set(50, !Shown(55));
                Set(59, !Shown(55));
                Set(53, !Shown(56));
                Set(54, true);
                break;
            case Hands:
                Set(24, Shown(25) || Shown(26));
                Set(25, !Shown(25));
                Set(29, !Shown(28));
                Set(30, false);
                Set(31, true);
                break;
            case Helm:
                Set(74, false);
                Set(75, true);
                break;
            case Legs:
                // Elden Ring's long skirt and its belt show over bare thighs (14).
                Set(71, Shown(14));
                Set(72, !Shown(14));
                Set(35, !Shown(14));
                break;
        }
        return flags;
    }

    /// <summary>Gives Elden Ring's own rows their flags for the numbers only DS3's pieces have; returns how many rows.</summary>
    public static int MarkElden(PARAM protector)
    {
        int marked = 0;
        foreach (var row in protector.Rows.Where(r => r.ID < PeopleArmour.ProtectorBase))
        {
            int category = PeopleArmour.Cell(row, "equipModelCategory");
            var own = Numbers.Where(n => n.WithErPiece is not null && n.Hider == category).ToList();
            if (own.Count == 0 || PeopleArmour.ErHides(row) is not { } er)
                continue;
            foreach (var n in own)
                PeopleArmour.SetCell(row, PeopleArmour.HideField(n.Er), n.WithErPiece!(er) ? 1 : 0);
            marked++;
        }
        return marked;
    }
}
