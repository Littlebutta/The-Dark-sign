using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// How hard a character is to interrupt in the middle of a move: a greatsword's swing that goes on through a hit, a
/// Lothric Knight's combo.
/// <para>
/// A move says so with an event (type 795) that names a row of ToughnessParam by a one-byte number, says whose poise
/// counts (byte 1: 0 nobody's, otherwise the weapon's) and how much of a hit's poise damage goes through (the float after it).
/// Both games have the event, the table and the sum (read 25 December 2026 in DS3 1.15.2 at +0x9b13f0 and +0x9ee9a0 and
/// Elden Ring 2.7.2 at +0x42c8c0 and +0x487490). Two things kept DS3's from working:
/// </para>
/// <list type="bullet">
/// <item>The rows under a number differ (160 is "100% of the weapon's poise, refilled to 80%" in DS3 and "10%, at least 10
/// points" in Elden Ring), and some have no row (1, 202 to 204, 207 to 209, 212 to 214, 217, 218). DS3's rows get numbers
/// Elden Ring's table doesn't use (<see cref="Number"/>), and the events name those (<see cref="Convert"/>).</item>
/// <item>A weapon's own poise is a field Paramdex doesn't know in DS3 (EquipParamWeapon +0x174, "Unk12": 0.105 a straight
/// sword, 0.211 a greatsword, 0.308 a great hammer), so ported weapons kept their template's (0.015, 0.059...). It is
/// Elden Ring's toughnessCorrectRate; the bit after it ("Unk13") is isValidTough_ProtSADmg (<see cref="WeaponPort.SharedFields"/>).</item>
/// </list>
/// <para>The sums, in points of poise damage. DS3: 100 (the player) or the NpcParam row's basicToughnessValue, times the
/// row's rate, times the weapon's; filled up to the row's minimum, which is a share of that, or points when the row says so.
/// Elden Ring's player: 100 times (the armour's poise + the row's rate times the weapon's), and the minimum the same way. Its
/// enemies: the row's minimum as a share of the NpcParam row's toughness, and only when the row's flag is set; the rate
/// isn't used. DS3's armour takes a share off each hit instead of adding points: for a set of middling poise and a
/// greatsword that is 28 points in DS3 and 26 here.</para>
/// </summary>
public static class PoisePort
{
    public const string ParamName = "ToughnessParam";

    /// <summary>The animation event that names a row.</summary>
    public const int EventType = 795;

    /// <summary>The rows of DS3's table (1.15.2) an event can name; 10000 and 20000 don't fit its byte.</summary>
    private static readonly int[] Ds3Rows =
    [
        .. Enumerable.Range(1, 18), 20, 25, 30, 35, 50, 100, 101, 110, 111, 120, 121, 130, 131, 150, 160, 170, 180, .. Enumerable.Range(200, 19),
    ];

    /// <summary>The rows of Elden Ring's (2.7.2), whose numbers stay its own.</summary>
    private static readonly HashSet<int> ErRows =
    [
        0, .. Enumerable.Range(2, 17), 20, 25, 30, 35, 50, 51, 52, 100, 101, 110, 111, 120, 121, 130, 131, 135, 136, 140, 141, 145, 146, 150, 151,
        .. Enumerable.Range(160, 11), 175, 180, 181, 183, 185, 186, 190, 191, 195, 196, 200, 201, 205, 206, 210, 211, 215, 216, 220, 221, 225, 226,
        230, 231, 235, 236, 240, 241, 245, 246, 250, 251,
    ];

    private static readonly int[] Free = [.. Enumerable.Range(1, 255).Where(n => !ErRows.Contains(n))];

    /// <summary>
    /// The Elden Ring row of a DS3 row, or null when DS3 has none (its program then does nothing). Two for each, because
    /// Elden Ring's sum has no place for a rate without a weapon: <paramref name="weapon"/> names the row as it is, the
    /// other says the same in points (<see cref="Values"/>).
    /// </summary>
    public static int? Number(int ds3Row, bool weapon) =>
        Array.IndexOf(Ds3Rows, ds3Row) is >= 0 and var i ? Free[2 * i + (weapon ? 0 : 1)] : null;

    /// <summary>
    /// A DS3 event's bytes with the row's Elden Ring number, or null when it names no row and is better left out: Elden
    /// Ring would take whatever its own table has there.
    /// </summary>
    public static byte[]? Convert(byte[] ds3)
    {
        if (ds3.Length < 8 || Number(ds3[0], ds3[1] != 0) is not { } row)
            return null;
        var bytes = (byte[])ds3.Clone();
        bytes[0] = (byte)row;
        return bytes;
    }

    /// <summary>
    /// The numbers of a row. With a weapon: DS3's rate and minimum. Without: the points DS3's sum comes to, as a minimum
    /// that counts in points (for an enemy, as a share of its toughness).
    /// </summary>
    internal static (float Rate, int Minimum, bool Points) Values(float rate, int minimum, bool points, bool weapon) =>
        weapon ? (rate, minimum, points) : (0, Math.Max(points ? minimum : 0, (int)Math.Round(100 * rate)), true);

    /// <summary>
    /// Adds DS3's rows, in both forms. <paramref name="effect"/> ports a SpEffect (how each kind of hit is taken while the
    /// poise holds) where Elden Ring's row of the same number takes hits another way. Rows that are there already stay.
    /// </summary>
    public static string AddRows(ParamStore er, ParamStore ds3, Func<int, int>? effect = null) =>
        AddRows(er.Get(ParamName), ds3.Get(ParamName), er.Get("SpEffectParam"), ds3.Get("SpEffectParam"), effect);

    internal static string AddRows(PARAM? to, PARAM? from, PARAM? erEffects, PARAM? ds3Effects, Func<int, int>? effect)
    {
        if (to?[2] is not { } basis || from is null)
            return $"FAIL poise: no {ParamName}, so DS3's moves are interrupted by any hit";
        int added = 0, there = 0;
        var clashes = new List<int>();
        var unknown = from.Rows.Where(r => r.ID is > 0 and < 256 && !Ds3Rows.Contains(r.ID)).Select(r => r.ID).ToList();
        foreach (var row in from.Rows.Where(r => Ds3Rows.Contains(r.ID)))
        {
            int hits = ParamDefaults.Int(row, "SpEffectId");
            if (hits > 0 && !SameHits(ds3Effects?[hits], erEffects?[hits]) && effect?.Invoke(hits) is > 0 and var ported)
                hits = ported;
            foreach (bool weapon in new[] { true, false })
            {
                var (rate, minimum, points) = Values(System.Convert.ToSingle(ParamDefaults.Cell(row, "Toughness")!.Value),
                    ParamDefaults.Int(row, "DamageLvlThreshold"), ParamDefaults.Int(row, "IsToughnessEffective") != 0, weapon);
                int id = Number(row.ID, weapon)!.Value;
                if (to[id] is { } old)
                {
                    bool ours = System.Convert.ToSingle(ParamDefaults.Cell(old, "correctionRate")!.Value) == rate && ParamDefaults.Int(old, "minToughness") == minimum;
                    there += ours ? 1 : 0;
                    if (!ours)
                        clashes.Add(id);
                    continue;
                }
                // Row 2 takes the whole armour's poise and changes nothing about the hits (its last two numbers are 1).
                var made = Maps.MapSoundPlace.Copy(to, basis, id, $"[DS3] {row.ID}{(weapon ? "" : ", without a weapon")}");
                ParamDefaults.Set(made, "correctionRate", rate);
                ParamDefaults.Set(made, "minToughness", minimum);
                ParamDefaults.Set(made, "isNonEffectiveCorrectionForMin", points ? 1 : 0);
                ParamDefaults.Set(made, "spEffectId", hits);
                ParamDefaults.Set(made, "proCorrectionRate", 1);
                to.Rows.Add(made);
                added++;
            }
        }
        to.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return $"poise during a move: {added} rows for DS3's {ParamName}" + (there > 0 ? $", {there} there already" : "")
               + (clashes.Count > 0 ? $"; FAIL {clashes.Count} numbers are taken by other rows ({string.Join(", ", clashes.Take(8))})" : "")
               + (unknown.Count > 0 ? $"; FAIL rows without a number: {string.Join(", ", unknown.Take(8))}" : "");
    }

    /// <summary>Whether two SpEffects turn every kind of hit into the same one.</summary>
    private static bool SameHits(PARAM.Row? ds3, PARAM.Row? er) => ds3 is not null && er is not null
        && ds3.Cells.Where(c => c.Def.InternalName.StartsWith("dmgLv_", StringComparison.Ordinal))
            .All(c => ParamDefaults.Int(er, c.Def.InternalName) == System.Convert.ToInt32(c.Value));
}
