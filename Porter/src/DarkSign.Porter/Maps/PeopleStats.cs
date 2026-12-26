using DarkSign.Porter.Enemies;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// What DS3 says about a person, on the copy of an Elden Ring person's NpcParam row it stands on
/// (<see cref="QuietStandIns.ForPerson"/>). Up to the first full build the copy took DS3's team, colours and senses and
/// kept the rest: all 81 people of build b1224c had the Elden Ring person's name, souls, drops and area scaling. Sirris in
/// the Undead Settlement was "Maureen, Second Sister" with 6 times her health and 2.96 times her attack (DS3: 1.2 and 1.1),
/// the Butcher of the Road of Sacrifices "Vargram" with 3.37 and 2.12 (DS3: 1.2 and 1). The enemies with a body of their
/// own had the same until PR #521.
/// </summary>
public sealed class PeopleStats
{
    /// <summary>The rows for what a person's levels come to: this + DS3's NpcParam row (<see cref="LevelsEffect"/>). Free in both games' numbering.</summary>
    public const int LevelsBase = 699_000_000;

    /// <summary>The CalcCorrectGraph row for health by vigor, in both games.</summary>
    public const int HealthGraph = 100;

    /// <summary>Elden Ring's "ignores fake targets", an effect with nothing else set: what the rows for the levels start from.</summary>
    private const int PlainEffect = 90100;

    /// <summary>
    /// The NpcParam fields DS3 gives its people one by one. What it leaves the same on all of them (health 0, no size,
    /// no resistances: the game works those out from the levels and the armour, as Elden Ring does) stays Elden Ring's,
    /// which is just as much the same on all of its people.
    /// </summary>
    private static readonly (string Ds3, string Er)[] Fields =
    [
        ("getSoul", "getSoul"), ("disableRespawn", "disableRespawn"),
        // By place, not by Paramdex's DS3 names: "souls come with the boss reward" is DS3's isMultModeBoss, and its
        // isSoulGetByBoss shakes the controller (ChrPort.Ds3NpcRenames). By name most people gave no souls.
        ("isMultModeBoss", "isSoulGetByBoss"), ("isSoulGetByBoss", "isHitRumble"),
        ("isEnableNeckTurn", "isEnableNeckTurn"), ("disableIntiliazeDead", "disableInitializeDead"),
        ("isWeakA", "isWeakF"), // hollows, which some weapons hurt more (ChrPort.Ds3NpcRenames)
        // The flask charges their death gives back (ChrPort.Ds3NpcRenames): invaders and hostile people 15 % for both.
        ("EstusFlaskParamId", "estusFlaskRecoveryParamId"), ("HP&MP_RestoreId0", "estusFlaskLotPoint"),
        ("HP_RestoreId0", "hpEstusFlaskLotPoint"), ("MP_RestoreId0", "mpEstusFlaskLotPoint"),
    ];

    /// <summary>
    /// How a person of the player's kind dodges and walks: as with a light (1), medium (2), heavy (3) or too heavy (4) load,
    /// or with next to none (5). DS3's numbers are one lower (0 light, 1 medium on most, 2 heavy on Horace's and Lapp's twelve
    /// rows; Paramdex: "spNpcType"): the function that turns them into the player's load is DS3 1.15.2 +0x63e780 and Elden Ring
    /// 2.7.2 +0x68d930. The stand-in's stayed up to PR 640, and 30 of 80 people carried another load than in DS3.
    /// </summary>
    internal static int Weight(int ds3) => Math.Clamp(ds3 + 1, 1, 5);

    /// <summary>
    /// The PhantomParam row a co-op guest sees the host's people in (pale ghosts), where the row asks for it: DS3's
    /// subPhantomParamId (76, on 88 rows of people), Elden Ring's WanderGhostPhantomId. Both programs read them in the same
    /// function (DS3 +0x88a9da, Elden Ring +0x3f0ca0). 900 is the one row Elden Ring's own people use.
    /// </summary>
    internal const int GuestsGhost = 900;

    /// <summary>The effects Elden Ring's people talk with: their lips move by these.</summary>
    private static readonly HashSet<int> LipSync = [9630, 9631, 9632];

    private readonly PARAM _ds3Npc, _erNpc;
    private readonly PARAM? _effects, _ds3Graph, _erGraph, _erGraphInRun;
    private readonly HashSet<int> _everyones;
    private readonly IReadOnlyDictionary<int, int>? _knockback;

    public int Rows, Effects, EffectsMissing, Cleared, Healths, Drops;

    public PeopleStats(ParamStore er, ParamStore ds3) : this(er.Get("NpcParam")!, ds3.Get("NpcParam")!, er.Get("SpEffectParam"), er.Get("CalcCorrectGraph"), ds3.Get("CalcCorrectGraph"),
        ChrKnockback.Match(er.Get(ChrKnockback.ParamName), ds3.Get(ChrKnockback.ParamName))) { }

    internal PeopleStats(PARAM erNpc, PARAM ds3Npc, PARAM? effects, PARAM? erGraph, PARAM? ds3Graph, IReadOnlyDictionary<int, int>? knockback = null)
    {
        _knockback = knockback;
        (_erNpc, _ds3Npc, _effects, _erGraph, _ds3Graph) = (erNpc, ds3Npc, effects, erGraph, ds3Graph);
        _erGraphInRun = erGraph is null ? null : RunRows.CurvesInRun(erGraph, ds3Graph);
        _everyones = Everyones(erNpc);
    }

    /// <summary>The effects every one of Elden Ring's own people (c0000: NpcParam 523,000,000 to 524,999,999) carries.</summary>
    internal static HashSet<int> Everyones(PARAM erNpc)
    {
        HashSet<int>? shared = null;
        foreach (var row in erNpc.Rows.Where(r => r.ID is >= 523_000_000 and < 525_000_000))
            if (shared is null)
                shared = [.. TemplateEffects.Effects(row)];
            else
                shared.IntersectWith(TemplateEffects.Effects(row));
        return shared ?? [];
    }

    /// <summary>The DS3 effects these people carry, new game plus included: each needs an Elden Ring row.</summary>
    public static IEnumerable<int> EffectsOf(PARAM? ds3Npc, IEnumerable<int> people) =>
        people.Distinct().Select(id => ds3Npc?[id]).OfType<PARAM.Row>().SelectMany(EffectsOf).Distinct();

    private static IEnumerable<int> EffectsOf(PARAM.Row ds3) => Worn(ds3).Append(ParamDefaults.Int(ds3, "GameClearSpEffectID")).Where(id => id > 0);

    private static IEnumerable<int> Worn(PARAM.Row ds3) =>
        Enumerable.Range(0, TemplateEffects.Slots).Select(k => ParamDefaults.Int(ds3, $"spEffectId{k}")).Where(id => id > 0);

    /// <summary>
    /// Fills one person's copy: DS3's name and souls (<see cref="Fields"/>), DS3's drops, and DS3's effects in place of
    /// the stand-in's. <paramref name="levels"/> are DS3's; <paramref name="talks"/> says it has something to say.
    /// </summary>
    public void Fill(PARAM.Row row, int ds3Row, PeopleLevels? levels, bool talks, DropPort? drops)
    {
        if (_ds3Npc[ds3Row] is not { } ds3)
            return;
        Rows++;
        ParamDefaults.Set(row, "nameId", (int)MapText.Name(Math.Max(0, ParamDefaults.Int(ds3, "NameId"))));
        foreach (var (from, to) in Fields)
            ParamDefaults.Copy(ds3, from, row, to);
        ChrPort.SetCoopScaling(ds3, row); // most of DS3's people get no stronger with co-op partners; the stand-ins did
        ParamDefaults.Set(row, "npcPlayerWeightType", Weight(ParamDefaults.Int(ds3, "spNpcType [ON_OFF]")));
        ParamDefaults.Set(row, "WanderGhostPhantomId", ParamDefaults.Int(ds3, "subPhantomParamId") > 0 ? GuestsGhost : -1);
        // Row 0 on all people in both games, but not the same row: DS3's slides a person back longer after a middle blow.
        ChrKnockback.Point(_knockback, ds3, row);
        // No extra harm from a blow they did not see coming (ChrPort.NeutralFields).
        ParamDefaults.Set(row, "isStealthTarget", 0);
        // A title under the name ("Volcano Manor Proprietress"): DS3 has none.
        ParamDefaults.Set(row, "roleNameId", -1);
        // The stand-in's own belongings are not theirs to drop.
        ParamDefaults.Set(row, "itemLotId_enemy", -1);
        ParamDefaults.Set(row, "itemLotId_map", -1);
        if (drops is not null)
        {
            drops.Apply(ds3, row);
            if (ParamDefaults.Int(row, "itemLotId_enemy") > 0 || ParamDefaults.Int(row, "itemLotId_map") > 0)
                Drops++;
        }
        if (_effects is null)
            return;
        var kept = TemplateEffects.Effects(row).Where(id => Keeps(id, talks)).ToList();
        Cleared += TemplateEffects.Effects(row).Count() - kept.Count;
        foreach (var id in Worn(ds3))
        {
            if (Ported(id) is not > 0)
                EffectsMissing++;
            else if (!kept.Contains(Ported(id)))
            {
                kept.Add(Ported(id));
                Effects++;
            }
        }
        if (LevelsEffect(levels, ds3Row) is > 0 and var own)
        {
            kept.Add(own);
            Healths++;
        }
        for (int k = 0; k < TemplateEffects.Slots; k++)
            ParamDefaults.Set(row, $"spEffectID{k}", k < kept.Count ? kept[k] : 0);
        ParamDefaults.Set(row, "GameClearSpEffectID", Math.Max(0, Ported(ParamDefaults.Int(ds3, "GameClearSpEffectID"))));
    }

    /// <summary>The Elden Ring row a DS3 effect was given, or -1.</summary>
    private int Ported(int ds3) => ds3 > 0 && ChrEffects.SpEffectId(ds3) is > 0 and var id && _effects?[id] is not null ? id : -1;

    /// <summary>
    /// Whether an effect of the stand-in stays on a DS3 person. What every person of Elden Ring's carries does. The rest
    /// is that one person's: its area's scaling, its immunities, the glow in its eyes. Someone who talks also keeps what
    /// changes no numbers, because the stand-in talks and rests by it (its lips, the pose it waits in).
    /// </summary>
    private bool Keeps(int id, bool talks) =>
        _everyones.Contains(id)
        || talks && (LipSync.Contains(id) || _effects?[id] is { } effect && (ParamDefaults.Int(effect, "animIdOffset") > 0 || !Changes(effect)));

    private static bool Changes(PARAM.Row effect) =>
        SpEffectPort.SetsDs3Value(effect)
        || new[] { "disableMadness", "disableSleep", "disableDisease", "disableFreeze" }.Any(f => ParamDefaults.Int(effect, f) > 0);

    /// <summary>
    /// The effect that turns what Elden Ring makes of a person's levels into what DS3 does (<see cref="PeopleLevels"/>: vigor 27 is
    /// 871 health and 1,000), its row added on first use. In a DS3 run many of Elden Ring's curves are DS3's
    /// (<see cref="RunRows"/>), so the row's version for it has only what is left to make up: nothing for health, focus and stamina.
    /// 0 when the levels aren't known or the games agree.
    /// </summary>
    public int LevelsEffect(PeopleLevels? known, int ds3Row)
    {
        if (known is not { } levels || _effects?[PlainEffect] is not { } plain)
            return 0;
        var rates = levels.Rates(_erGraph, _ds3Graph);
        if (rates.All(r => Math.Abs(r - 1) < 0.002))
            return 0;
        int id = LevelsBase + ds3Row % 900_000;
        while (_levels.TryGetValue(id, out var taken) && taken != levels)
            id++;
        if (_levels.TryAdd(id, levels))
        {
            _effects.Rows.RemoveAll(r => r.ID == id || r.ID == RunRows.Base + id); // an earlier build's
            var row = PeopleArmour.CopyRow(_effects, plain, id, $"[DS3 person] health, stamina, defence at vigor {levels.Vigor}, {levels.Sum} attribute points");
            foreach (var field in new[] { "fakeTargetIgnore", "fakeTargetIgnoreUndead", "fakeTargetIgnoreAnimal", "fakeTargetIgnoreAow" })
                ParamDefaults.Set(row, field, 0);
            for (int i = 0; i < rates.Length; i++)
                ParamDefaults.Set(row, PeopleLevels.Fields[i], rates[i]);
            _effects.Rows.Add(row);
            var run = PeopleArmour.CopyRow(_effects, row, RunRows.Base + id, row.Name);
            var left = levels.Rates(_erGraphInRun, _ds3Graph);
            for (int i = 0; i < left.Length; i++)
                ParamDefaults.Set(run, PeopleLevels.Fields[i], left[i]);
            _effects.Rows.Add(run);
            _effects.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        }
        return id;
    }

    private readonly Dictionary<int, PeopleLevels> _levels = [];

    /// <summary>Health at a vigor, in whole points as the game counts it; NaN when the curve can't be read.</summary>
    public static double Health(PARAM? graphs, int vigor) => Math.Floor(PeopleLevels.Curve(graphs, HealthGraph, vigor));

    public string Summary =>
        $"{Rows} with DS3's name, souls and settings, {Drops} with DS3's drops, {Effects} DS3 effects on them ({EffectsMissing} with no Elden Ring row), "
        + $"{Cleared} of their stand-ins' taken off, {Healths} at DS3's health, stamina, focus and defence for their levels";
}
