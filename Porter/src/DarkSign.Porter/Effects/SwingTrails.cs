using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The streak a swing draws behind the blade: up to eight, each an effect stretched between two dummy polys. Both games
/// keep them the same way in two params, three numbers each: an enemy's in its attack (AtkParam from 0xA8), the player's in
/// the weapon (EquipParamWeapon, DS3 from 0x10C, Elden Ring from 0x110; read by DS3 0x9b26b0 and Elden Ring 0x42e280, one
/// and the same function). Paramdex names only Elden Ring's (traceSfxId, traceDmyIdHead, traceDmyIdTail).
/// <para>The usual trail has the same number in both games (401000) but is another effect: DS3's is one faint band that lasts
/// 0.13 s, Elden Ring's three that last 0.2 to 0.3 s and bend the picture. So DS3's is converted like any other; Elden Ring's
/// stands in for it only where no effects are ported at all.</para>
/// </summary>
public static class SwingTrails
{
    private const int Count = 8;

    /// <summary>The effect of most trails in both games, each with its own under this number.</summary>
    internal const int Common = 401000;

    /// <summary>One trail: its effect (0 or less: none) and the dummy polys it runs between.</summary>
    public readonly record struct Trail(int Fxr, int Head, int Tail);

    /// <summary>A DS3 attack's trails. 1,606 of its 4,198 enemy attacks have one; its weapons' attacks have none.</summary>
    public static IEnumerable<Trail> OfAttack(PARAM.Row ds3Attack) =>
        // Paramdex's DS3 def names the second one Hit1_VfxId1.
        Enumerable.Range(0, Count).Select(n => new Trail(ParamDefaults.Int(ds3Attack, n == 1 ? "Hit1_VfxId1" : $"Hit{n}_VfxId"),
            ParamDefaults.Int(ds3Attack, $"Hit{n}_DummyPolyId0"), ParamDefaults.Int(ds3Attack, $"Hit{n}_DummyPolyId1")));

    /// <summary>A DS3 weapon's trails: one from the grip up (300) on most, four on the Four-Pronged Plow, the flaming one (412002) on
    /// the Demon's Scar, none on fists and staves.</summary>
    public static IEnumerable<Trail> OfWeapon(PARAM.Row ds3Weapon) =>
        Enumerable.Range(0, Count).Select(n => new Trail(ParamDefaults.Int(ds3Weapon, $"Group{n}_AtkVfxId"),
            ParamDefaults.Int(ds3Weapon, $"Group{n}_DummyPolyId0"), ParamDefaults.Int(ds3Weapon, $"Group{n}_DummyPolyId1")));

    /// <summary>The effects among these trails.</summary>
    public static IEnumerable<int> Effects(IEnumerable<Trail> trails) => trails.Select(t => t.Fxr).Where(fxr => fxr > 0);

    /// <summary>
    /// Writes DS3's trails into an Elden Ring attack or weapon, over whatever its template had: another character's or weapon's
    /// effect between dummy polys DS3's model has somewhere else or not at all, and streaks where DS3 has none.
    /// </summary>
    /// <returns>How many trails the row has now.</returns>
    public static int Write(PARAM.Row row, IEnumerable<Trail> trails, FxrPort.Result? effects, ISet<int> leftOut)
    {
        int n = 0, written = 0;
        foreach (var (ds3Fxr, head, tail) in trails)
        {
            int fxr = -1;
            if (ds3Fxr > 0)
            {
                fxr = effects?.Map(ds3Fxr) ?? (ds3Fxr == Common ? Common : -1);
                if (fxr > 0)
                    written++;
                else
                    leftOut.Add(ds3Fxr);
            }
            ParamDefaults.Set(row, $"traceSfxId{n}", fxr);
            ParamDefaults.Set(row, $"traceDmyIdHead{n}", fxr > 0 ? head : -1);
            ParamDefaults.Set(row, $"traceDmyIdTail{n}", fxr > 0 ? tail : -1);
            n++;
        }
        return written;
    }

    /// <summary>
    /// Gives every ported weapon (each affinity row) DS3's trails. Up to 1.0.1218 they kept the template's: Elden Ring's three
    /// bands, up to a dummy poly (302 to 305) many DS3 models don't have, and one streak on the plow's four prongs.
    /// </summary>
    internal static string PortWeapons(IEnumerable<WeaponPlan> ports, PARAM ds3Weapons, PARAM erWeapons, FxrPort.Result effects)
    {
        int weapons = 0, none = 0;
        var leftOut = new SortedSet<int>();
        foreach (var plan in ports)
        {
            var trails = OfWeapon(ds3Weapons[plan.Ds3Id]!).ToList();
            foreach (var row in erWeapons.Rows.Where(r => r.ID >= plan.NewId!.Value && r.ID < plan.NewId.Value + 10000))
                Write(row, trails, effects, leftOut);
            if (Effects(trails).Any())
                weapons++;
            else
                none++;
        }
        return $"effects: {weapons} weapons draw DS3's swing trails, {none} have none in DS3"
               + (leftOut.Count > 0 ? $" (effects not converted: {string.Join(" ", leftOut)})" : "");
    }

    // A buff colours the trail while it lasts. Its visual row holds a kind, and both programs add 9,000 + 1,000 x the kind to
    // the trail's effect number: DS3's table at 0x5b3300 has 10 (1 magic, 2 fire, 3 lightning, 4 dark, 5 poison, 7 blood, 8
    // crystal, 10 blessed; 411000 to 420000 beside the plain 401000), Elden Ring's at 0x4b3490 the same and 18 more. A ported
    // effect's number is a fixed distance from DS3's, so Elden Ring finds the coloured ones by itself once they are converted.
    private const int Ds3Kinds = 10, ErKinds = 28;

    /// <summary>The field of a DS3 visual row that says how it colours trails; Paramdex calls it SpEffectSp1. Elden Ring's
    /// traceSfxIdOffsetType, at the same place.</summary>
    public const string Ds3KindField = "SpEffectSp1", ErKindField = "traceSfxIdOffsetType";

    /// <summary>What a kind of buff adds to a trail's effect number.</summary>
    public static int Offset(int kind) => kind is > 0 and <= ErKinds ? 9_000 + 1_000 * kind : 0;

    /// <summary>These trails and their coloured versions, as far as DS3 has them.</summary>
    public static IEnumerable<int> InEveryColour(IEnumerable<int> trails, Func<int, bool> ds3Has) =>
        trails.SelectMany(fxr => Enumerable.Range(0, Ds3Kinds + 1).Select(kind => fxr + Offset(kind)).Where(id => id == fxr || ds3Has(id))).Distinct();

    /// <summary>The usual trail in the colours only Elden Ring's own buffs have (its greases and arts on a DS3 weapon): Elden Ring's
    /// effects, needed once more under the numbers next to the ported trail.</summary>
    public static IEnumerable<int> ErOnly => Enumerable.Range(Ds3Kinds + 1, ErKinds - Ds3Kinds).Select(kind => Common + Offset(kind));
}
