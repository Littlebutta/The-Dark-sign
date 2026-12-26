using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Which stats raise which kind of damage: a weapon's (attackElementCorrectId) or an attack's own
/// (overwriteAttackElementCorrectId) row of AttackElementCorrectParam, in both games 25 flags, strength, dexterity,
/// intelligence, faith and luck (arcane) for each of physical, magic, fire, lightning and dark damage. Most weapons of
/// both games name row 10000, and it says different things: in DS3 fire and dark go with intelligence and faith and
/// lightning with faith, in Elden Ring fire and holy with faith alone and lightning with dexterity. A ported weapon kept
/// its Elden Ring template's row, so the Dragonslayer Axe's lightning rose with dexterity, the Onyx Blade's dark lacked
/// intelligence, and the 11 weapons whose blade itself goes with faith or luck (Sunlight Straight Sword, Anri's) did
/// not rise with either.
/// <para>
/// A set of flags Elden Ring has is used under its number, whichever that is; another gets a row of its own at
/// <see cref="Base"/> + its 25 flags read as a binary number, everything else as in Elden Ring's row 10000.
/// </para>
/// </summary>
public sealed class ScalingStats(PARAM? ds3, PARAM? er)
{
    public const int Base = 1_000_000_000;
    private const int Usual = 10000, Stats = 5, Kinds = 5, Magic = 1, Fire = 2, Lightning = 3, Dark = 4;

    public int Added { get; private set; }

    /// <summary>Elden Ring's row for DS3's, null when DS3 has none of that number.</summary>
    public int? Port(int ds3Id) => ds3Id > 0 && ds3?[ds3Id] is { } row ? Find(Flags(row)) : null;

    /// <summary>
    /// The row of a ported catalyst. Elden Ring's catalysts have the same stats for every kind of damage (their spells are
    /// of all kinds), DS3's differ: a staff's sorceries go by its stats for magic, its dark ones by those for dark (the
    /// Izalith Staff's faith); a talisman's miracles by those for lightning, its pyromancies by those for fire and dark.
    /// Up to 1.0.119x the template's intelligence or faith was all that counted: the Archdeacon's Great Staff (faith) and
    /// the Man-grub's Staff (luck) gave a sorcery nothing, and the pyromancy flames half of what they do in DS3.
    /// </summary>
    /// <param name="sorcery">It casts sorceries (Elden Ring's staff), else miracles or pyromancies (its seal).</param>
    /// <param name="pyromancyOnly">A pyromancy flame.</param>
    public int? Catalyst(int ds3Id, bool sorcery, bool pyromancyOnly)
    {
        if (ds3Id <= 0 || ds3?[ds3Id] is not { } row)
            return null;
        var flags = Flags(row);
        return Find([.. CatalystKinds(sorcery, pyromancyOnly).SelectMany(kind => flags[(kind * Stats)..((kind + 1) * Stats)])]);
    }

    /// <summary>Which of DS3's kinds of damage each kind goes by on a catalyst.</summary>
    private static IEnumerable<int> CatalystKinds(bool sorcery, bool pyromancyOnly) => Enumerable.Range(0, Kinds)
        .Select(kind => kind == Dark || kind == Fire && !sorcery ? kind : sorcery ? Magic : pyromancyOnly ? Fire : Lightning);

    private int? Find(bool[] flags)
    {
        if (er is null)
            return null;
        var usual = er[Usual];
        if (er.Rows.Where(r => Flags(r).SequenceEqual(flags) && (usual is null || SameRest(r, usual))).MinBy(r => r.ID) is { } known)
            return known.ID;
        if (usual is null)
            return null;
        int id = Base + flags.Aggregate(0, (sum, flag) => sum * 2 + (flag ? 1 : 0));
        var row = new PARAM.Row(id, "[DS3 port]", er.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = i < flags.Length ? Convert.ChangeType(flags[i] ? 1 : 0, usual.Cells[i].Value.GetType())
                : usual.Cells[i].Value is byte[] b ? b.Clone() : usual.Cells[i].Value;
        er.Rows.Add(row);
        er.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        Added++;
        return id;
    }

    // By place: DS3's definition has no names for them.
    private static bool[] Flags(PARAM.Row row) => [.. row.Cells.Take(Stats * Kinds).Select(c => Convert.ToInt32(c.Value) != 0)];

    /// <summary>Elden Ring's rows also hold rates per stat and kind (-1 and 100: none of its own).</summary>
    private static bool SameRest(PARAM.Row a, PARAM.Row b) =>
        a.Cells.Skip(Stats * Kinds).Zip(b.Cells.Skip(Stats * Kinds)).All(p => p.First.Value is byte[] || Equals(p.First.Value, p.Second.Value));

    /// <summary>
    /// Gives a ported weapon's standard row DS3's stats. The affinity rows keep Elden Ring's: their elements are the
    /// affinity's (a Lightning axe goes with dexterity), and so are their scaling rates. Returns whether it changed.
    /// </summary>
    public bool Weapon(PARAM.Row ds3Weapon, PARAM.Row weapon)
    {
        int id = ParamDefaults.Int(ds3Weapon, "attackElementCorrectId"), had = ParamDefaults.Int(weapon, "attackElementCorrectId");
        var set = IsCatalyst(weapon, out var sorcery) ? Catalyst(id, sorcery, OnlyPyromancies(ds3Weapon)) : Port(id);
        if (set is not { } to || to == had)
            return false;
        ParamDefaults.Set(weapon, "attackElementCorrectId", to);
        return true;
    }

    /// <summary>
    /// Which of DS3's kinds of damage each of the five of a ported weapon's standard row goes by: its own, but on a catalyst. To be
    /// asked before <see cref="Weapon"/>, which takes away what a catalyst is told by. Null: each by its own.
    /// </summary>
    public int[]? KindsOf(PARAM.Row ds3Weapon, PARAM.Row weapon) =>
        IsCatalyst(weapon, out var sorcery) ? [.. CatalystKinds(sorcery, OnlyPyromancies(ds3Weapon))] : null;

    private static bool OnlyPyromancies(PARAM.Row ds3Weapon) => WeaponPort.IsPyromancyCatalyst(ds3Weapon) && ParamDefaults.Int(ds3Weapon, "enableMiracle") <= 0;

    // A catalyst by class, not a halberd that also casts (the Immolation Tinder): Elden Ring's all have one set throughout.
    private bool IsCatalyst(PARAM.Row weapon, out bool sorcery)
    {
        sorcery = ParamDefaults.Int(weapon, "enableMagic") > 0;
        return (sorcery || ParamDefaults.Int(weapon, "enableMiracle") > 0) && er?[ParamDefaults.Int(weapon, "attackElementCorrectId")] is { } own && Flags(own) is var f
               && Enumerable.Range(1, Kinds - 1).All(kind => f[(kind * Stats)..((kind + 1) * Stats)].SequenceEqual(f[..Stats]));
    }
}
