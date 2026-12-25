using SoulsFormats;
using static DarkSign.Porter.Enemies.BehaviourCode;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The rules of DS3's shared enemy behaviour script (action/script/c9997.hks) that Elden Ring's lacks, written into each ported
/// character's own script (action/script/cXXXX.hks). A rule asks for a SpEffect of the character (a mark on its NpcParam row, put on
/// by a move, or by the map script) and answers a hit, a landing or a death with a reaction of its own; Elden Ring's script
/// has no such rule, or gives the number to another enemy, so up to PR #533 the marks were there and nobody read them:
/// Vordt flinched like any knight, a Storm Ruler blast to the head did nothing to Yhorm, the Greatwood landed from its fall without
/// the move that follows, Corvian Knights never countered, crystal lizards and the villagers of Ariandel died the ordinary death.
/// <para>
/// Both scripts were compared rule by rule (2026-12-24). The rules carry DS3's conditions, in DS3's order, into the Elden Ring
/// function with the same job; the function there before is called when no rule answers. A character's own script is loaded
/// after the shared one (c9997, modifier, cXXXX in its behbnd), so what it defines wins; DS3's own c3014 and c5000 replace shared
/// functions in the same way. The numbers env() and act() take are the same in both games but one (act 125 is Elden Ring's 159).
/// </para>
/// <para>
/// Rules another part of the port carries are not here: those both scripts have (<see cref="ScriptMarks"/>), and the deaths and
/// revivals of the Demons and the Abyss Watchers (<see cref="Maps.Ds3DeathRules"/>, map events). The kick that turns a Rock Lizard over
/// (6010) and the Storm King's parry (12060) wait for a DS3 weapon move that names itself to the script as DS3's do.
/// </para>
/// <para>
/// <see cref="Reactions"/> are the rules every character gets: how it takes an ordinary hit. DS3's flinches are 8000-8023, small,
/// middle and large, by the side the hit came from; Elden Ring still has them and the function that plays them
/// (ExecDamageDefault, the same instruction for instruction), but its ExecDamage asks a new set instead (8030-8057, by the
/// way the weapon swings), which DS3's characters have none of. Up to PR #611 each slot of that set was filled with the nearest DS3 move
/// by number, so a light hit from the front played DS3's LARGE flinch, a swing from the left the flinch of a hit from behind, and
/// Iudex Gundyr, who shrugs light hits off in DS3, reeled from each.
/// </para>
/// <para>
/// <see cref="Always"/> are the others every character gets: how long it keeps a waiting pose, what it does with a guard attack, how far it
/// can fall, and who steps aside for a big deacon.
/// </para>
/// </summary>
public static class ScriptRules
{
    /// <summary>
    /// A mark these rules read is ported as this + its DS3 ID: a behaviour script's numbers are 32-bit floats and could not
    /// name 700,005,741. No Elden Ring SpEffectParam row lies between 16,000,000 and 16,777,216.
    /// </summary>
    public const int OwnBase = 16_000_000;

    /// <summary>
    /// The mark an enemy carries while it has seen its target but isn't fighting yet (<see cref="Always"/>). DS3's map scripts ask for that
    /// state (4[09], state 1); Elden Ring's condition has no number for it and answers no, but its behaviour scripts are told it. Above
    /// every DS3 SpEffect ID, so no ported mark (<see cref="OwnBase"/> + ID) meets it.
    /// </summary>
    public const int SeenMark = 16_777_000;

    /// <summary>How long the mark lasts, in seconds: it is put on again when it has run out.</summary>
    private const float SeenSeconds = 1f;

    /// <summary>Puts the row of <see cref="SeenMark"/>, an effect that does nothing, into Elden Ring's SpEffectParam.</summary>
    public static void AddMarks(PARAM effects)
    {
        effects.Rows.RemoveAll(r => r.ID == SeenMark);
        var row = new PARAM.Row(SeenMark, "[Dark Sign] Has seen its target, not fighting yet", effects.AppliedParamdef);
        ParamDefaults.Fill(row, ParamDefaults.Common(effects, r => r.ID < SpEffectPort.FirstNewId));
        ParamDefaults.Set(row, "effectEndurance", SeenSeconds);
        foreach (var chain in new[] { "replaceSpEffectId", "cycleOccurrenceSpEffectId", "atkOccurrenceSpEffectId" })
            ParamDefaults.Set(row, chain, -1);
        effects.Rows.Add(row);
        effects.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
    }

    /// <summary>
    /// A rule: the shared function it goes in, the marks the character must carry to get it (all of them), and its steps.
    /// </summary>
    public sealed record Rule(string What, string Function, int[] Marks, params Step[] Steps)
    {
        /// <summary>Every DS3 SpEffect the rule asks for or puts on.</summary>
        public IReadOnlySet<int> Named { get; } = Steps.SelectMany(s => s.When.SelectMany(g => g).SelectMany(t => Ids(t.Left)).Concat(s.Do.SelectMany(Ids)))
            .Concat(Marks).ToHashSet();

        private static IEnumerable<int> Ids(Expr e) =>
            e is Call { Function: "env" or "act", Args: [Num { Value: GetSpEffect or AddSpEffect }, Num { Value: > OwnBase and var id }] } ? [(int)id - OwnBase] : [];
    }

    // The questions (env) and orders (act) used, by the numbers both games' scripts give them.
    private const int OnGround = 201, DamageType = 202, FallHeight = 224, HasState = 305, FellTooLong = 315, AttackName = 334, StanceBroken = 329, Direction = 222, DamageLevel = 236, Damaged = 256, DiedInThrow = 276,
        AnimEnded = 339, EventAnimAsked = 346, HasEffectType = 362, Hp = 1000, AlertState = 1008, GetSpEffect = 1116, HitPart = 1120,
        DamageFlag = 141, ReplanNow = 158, TurnToDamage = 159, AddSpEffect = 2002;

    // What env(AlertState) answers while the enemy sees its target from farther than it fights (0 none, 1 it remembers, 3 and 4 it searches,
    // 5 it heard something, 6 it fights): Elden Ring 2.7.2 hands its own number on (0x413463). And the effect type of sleep.
    private const int AlertSeen = 2, Asleep = 436;

    // The moves DS3's reactions ask for (IsExistAnime) before they choose one.
    private const int SmallBlowMove = 8100, LargeBlowMove = 8101, StanceBreakMove = 8700;

    // Damage levels, damage types and directions, the same numbers in both.
    private const int None = 0, Small = 1, Middle = 2, Large = 3, LargeBlow = 4, Push = 5, Fling = 6, SmallBlow = 7, Minimum = 8, Blast = 10, Breath = 11;
    private const int TypeDeath = 2, TypeGuarded = 3, TypeDeathIdle = 8, TypeWeakFrame = 10, TypeGuardBreak = 1001, TypeBounce1 = 1008, TypeBounce2 = 1009,
        TypeParry1 = 1011, TypeParry2 = 1012, TypeNone = 99999;
    private const int Left = 0, Right = 1, Forward = 2, Behind = 3;
    private const int FlagLarge = 3, FlagSmallBlow = 4, FlagLargeBlow = 5, FlagGuardBreak = 14;

    private static readonly Expr True = new Glob("TRUE"), False = new Glob("FALSE");

    private static Call Env(params double[] a) => new("env", [.. a.Select(x => (Expr)new Num(x))]);
    private static Test Is(Expr left, double right) => new(left, new Num(right));
    private static Test AtMost(Expr left, double right) => new(left, new Num(right), AtMost: true);
    private static Test Above(Expr left, double right) => Not(AtMost(left, right));
    private static Test Not(Test t) => t with { Holds = !t.Holds };
    private static Test Yes(Expr e) => new(e, True);
    private static Test No(Expr e) => new(e, False);
    private static Test Has(int ds3Id) => Yes(Env(GetSpEffect, OwnBase + ds3Id));
    private static Test Lacks(int ds3Id) => No(Env(GetSpEffect, OwnBase + ds3Id));
    private static Test Level(int level) => Is(Env(DamageLevel), level);
    private static Test Type(int type) => Is(Env(DamageType), type);
    private static readonly Test Allowed = Yes(new Call("IsSpDamageAllowed"));

    private static Call Fire(string to) => new("Fire", new Str(to));
    private static Call Act(params double[] a) => new("act", [.. a.Select(x => (Expr)new Num(x))]);
    private static readonly Call Replan = new("Replanning");
    private static Call[] React(string to, params Call[] first) => [.. first, Replan, Act(DamageFlag, FlagLarge), Fire(to)];

    // Every group must hold; a plain test is a group of one.
    private static Test[][] All(params object[] tests) =>
        [.. tests.SelectMany(t => t switch { Test one => [[one]], Test[] any => [any], Test[][] many => many, _ => throw new ArgumentException("not a test") })];

    private static Step Go(Test[][] when, params Call[] calls) => new(when, calls);
    private static Step Then(Test[][] when, params Call[] calls) => new(when, calls, End.Return);
    private static Step Answer(Test[][] when, Expr value, params Call[] calls) => new(when, calls, End.ReturnValue, value);

    // DS3 leaves ExecDamage before these rules when nothing hit: not damaged, level none or minimum, type none or weak frame.
    private static readonly Test[][] AHit =
    [
        [No(Env(Damaged)) with { Holds = false }, Not(Level(None)), Not(Type(TypeNone))],
        [No(Env(Damaged)) with { Holds = false }, Not(Level(None)), Not(Type(TypeWeakFrame))],
        [No(Env(Damaged)) with { Holds = false }, Not(Level(Minimum)), Not(Type(TypeNone))],
        [No(Env(Damaged)) with { Holds = false }, Not(Level(Minimum)), Not(Type(TypeWeakFrame))],
    ];

    // ExecDeath: it is dying now, and isn't put into its death pose straight away.
    private static readonly Test[][] Dying = All(Not(Type(TypeDeathIdle)), Yes(new Call("IsDead")));

    private static Rule Death(string what, int mark, string to, params Call[] first) =>
        new(what, "ExecDeath", [mark], Answer(All(Dying, Has(mark)), True, [.. first, Fire(to)]));

    private static Rule Counter(string what, int mark, string to) =>
        new(what, "ExecSpDamage", [mark], Answer(All(Has(mark), Not(Level(None)), Not(Level(Minimum)), Not(Type(TypeBounce1)), Not(Type(TypeBounce2)), Allowed),
            True, React(to)));

    /// <summary>The rules, those of one function in DS3's order.</summary>
    public static readonly IReadOnlyList<Rule> Rules =
    [
        // ExecDamage: whatever hits it.
        new("a mimic falls asleep to an Undead Hunter Charm", "ExecDamage", [11720],
            Answer(All(Has(3150), Has(11720), Lacks(11721)), True, Fire("W_Event20000"))),
        new("a Storm Ruler blast to the head of Yhorm marks him for his fight's script", "ExecDamage", [6070],
            Go(All(AHit, Has(6070), Has(11420), Is(Env(HitPart), 6)), Act(AddSpEffect, OwnBase + 6071))),
        new("Friede recoils from any hit in this window of a move", "ExecDamage", [5740],
            Answer(All(AHit, Has(5740), Allowed), True, React("W_DamageSpecial"))),
        new("the Ringed City's black knights break apart at a hit", "ExecDamage", [5741],
            Answer(All(AHit, Has(5741), Not(Type(TypeParry1)), Not(Type(TypeParry2)), Allowed), True, React("W_Event20000"))),
        new("a Hollow Cleric is knocked down while it rages", "ExecDamage", [16293],
            Answer(All(Has(16293), Not(Level(None)), Not(Level(Small)), Not(Level(Minimum)), Not(Level(Push)), Allowed), True, React("W_Event20010"))),

        // ExecSpDamage: reactions of their own.
        new("Vordt recoils from light hits to the head only", "ExecSpDamage", [5710],
            Answer(All(Has(5710), Is(Env(HitPart), 1), new Test(Env(DamageLevel), new Num(Middle), AtMost: true), Allowed), True,
                Replan, Act(DamageFlag, FlagLarge), new Call("SetVariable", new Str("IndexDamageRandom"),
                    new Call("GetRandomIndex", new Glob("ANIME_ID_SPECIAL_DAMAGE_RANDOM"), new Num(3), new Num(1))), Fire("W_DamageSpecial"))),
        new("a gargoyle on the castle wall is knocked off by any hit", "ExecSpDamage", [5708], Answer(All(Has(5708), Allowed), True, React("W_Event20010"))),
        new("a fly is swatted", "ExecSpDamage", [5719],
            Answer(All(Has(5719), Not(Level(None)), Not(Level(Fling)), Allowed), True, React("W_DamageSpecial", Act(TurnToDamage, 0)))),
        Counter("a Corvian Knight counters a hit with its right hand", 5721, "W_Event20002"),
        Counter("a Corvian Knight counters a hit with its left hand", 5722, "W_Event20003"),

        // No stagger when the stance breaks.
        new("Vordt keeps his stance", "ExecSaBreakDamage", [5710], Answer(All(Has(5710)), False)),
        new("the Greatwolf keeps its stance", "ExecSaBreakDamage", [5730], Answer(All(Has(5730)), False)),

        // Vordt's hits count as level none: no flinch, only the twitch on top of his move.
        new("Vordt only twitches", "ExecNoSyncAddDamage", [5710], Answer(All(Has(5710)), new Call(Former("ExecNoSyncAddDamage"), new Num(None), new Arg(1)))),
        new("Vordt doesn't flinch", "ExecNewDamageDefault", [5710], Answer(All(Has(5710)), False)),
        new("Vordt doesn't flinch at the lightest hits", "ExecMinimumDamage", [5710], Answer(All(Has(5710)), False)),
        new("Gael doesn't twitch from the blue lightning", "ExecNoSyncAddDamage", [5742], Answer(All(Has(5742), Has(5743)), False)),
        new("Gael has no weak-spot stagger in this window", "ExecWeakDamage", [16192], Answer(All(Has(16192)), False)),

        // A broken guard with a move for each side.
        new("a Hollow Cleric's guard breaks towards the side it was hit from", "ExecGuardBlock", [16291],
            [.. new[] { (Forward, "W_Event20000"), (Left, "W_Event20002"), (Right, "W_Event20003"), (-1, "W_Event20001") }.Select(d =>
                Answer(All((object[])[Is(new Arg(0), TypeGuardBreak), Has(16291), .. d.Item1 < 0 ? (Test[])[] : [Is(Env(Direction), d.Item1)]]), True,
                    Replan, Act(DamageFlag, FlagGuardBreak), Fire(d.Item2)))]),

        // Landing.
        new("the Greatwood goes on with its own move when it lands", "ExecLand", [5840],
            Answer(All(Not(No(Env(OnGround))), No(new Call("IsDead")), Not(Yes(Env(EventAnimAsked))), Has(5840)), True, Replan, Fire("W_Event20000"))),

        // Who is dead, and how it dies.
        new("a move that can't be cut short by death", "IsDead", [6021],
            Answer(All(Has(6021), new Test(Env(Hp), new Num(0), AtMost: true), Not(Type(TypeDeath))), False)),
        new("a grown locust preacher dies at 1 health", "IsDead", [16258],
            Answer(All(Has(16258), Lacks(5027), new Test(Env(Hp), new Num(1), AtMost: true)), True)),
        new("a crystal lizard spins as it dies", "ExecDeath", [5902], Go(All(Dying, Has(5902)), Act(TurnToDamage, 0))),
        Death("a sandworm's death", 5901, "W_Event20000"),
        Death("the Greatwood's death", 5900, "W_Event20001"),
        Death("a pilgrim's death", 5904, "W_Event20010"),
        Death("a swatted fly's death", 5719, "W_Event20000", Act(TurnToDamage, 0)),
        Death("a dying Corvian's death", 5724, "W_Event20000"),
        Death("a Corvian villager's death", 5723, "W_Event20002"),
        Death("a Hollow Cleric's death on its back", 16292, "W_Event20005"),
        Death("a grown locust preacher's death", 16258, "W_Event20001"),
        Death("the Ringed City's black knights fall apart", 5741, "W_Event20000"),
        Death("a locust that talks dies the ordinary death", 16337, "W_DeathStartDefault"),
        new("the unarmed hollow has three deaths of its own", "ExecDeath", [5905],
            [.. new[] { (3, "W_Event20012"), (2, "W_Event20013"), (1, "W_Event20014") }.Select(d =>
                Answer(All((object[])[Dying, Has(5905), Is(new Call("GetDeathType"), 0),
                    .. d.Item1 == 1 ? (Test[])[] : [Is(new Call("math.random", new Num(1), new Num(d.Item1)), 1)]]), True, Fire(d.Item2)))]),
        new("a peasant hollow's body goes on after its death move", "ExecTransToDeathIdle", [5903],
            Answer(All(Yes(Env(AnimEnded, 1)), Has(5903)), True, Fire("W_Event20000"))),

        // Moves that go on into another.
        new("Midir goes from attack 3012 into his stance", "Attack3012_onUpdate", [16212], Then(All(Has(16212)), Fire("W_Idle"))),
        new("Midir goes from attack 3027 into his stance", "Attack3027_onUpdate", [16550], Then(All(Has(16550)), Fire("W_Idle"))),
        new("a small locust goes from attack 3015 into its next pose", "Attack3015_onUpdate", [16346], Then(All(Has(16346)), Fire("W_Event30000"))),

        // Friede, killed in a riposte or backstab: her next stage begins from it.
        new("Friede doesn't die of a critical hit while she can rise again", "ThrowDef_onUpdate", [13132],
            Then(All(Yes(Env(DiedInThrow)), Has(13132), Not(new Test(Env(Hp), new Num(0), AtMost: true))))),
        new("Friede falls to a riposte, a parry or a blow after Father Ariandel's death", "ThrowDef_onUpdate", [13133],
            Then(All(Not(Yes(Env(DiedInThrow))), Has(13133), Lacks(13143), Has(13138)), Fire("W_Event20004")),
            Then(All(Not(Yes(Env(DiedInThrow))), Has(13133), Lacks(13143), Has(13141)), Fire("W_Event20005")),
            Then(All(Not(Yes(Env(DiedInThrow))), Has(13133), Lacks(13143), Has(13147)), Fire("W_Event20003"))),
    ];

    private static Expr Playable(int move) => new Call("GetDirOfPlayableDamage", new Num(move), False);
    private static Test Exists(int move) => Yes(new Call("IsExistAnime", new Num(move)));
    private static Test Plays(string function, params Expr[] args) => Yes(new Call(function, args));

    /// <summary>
    /// DS3's hit reactions, for every character (no mark), after the rules of the marks it carries. They want DS3's own
    /// moves in the character's graph (<see cref="ChrGraphTrim"/>) and no stand-in where DS3 has none, since both scripts look which moves
    /// exist (<see cref="ChrStandIns.AsksFirst"/>). In DS3 a hit is, in this order: blocked, a blow that throws the body, a reaction of its own, a weak
    /// spot's, a broken stance, a parry or bounce, a twitch on top of the move (levels none and minimum), a flinch of its level, the middle flinch.
    /// </summary>
    public static readonly IReadOnlyList<Rule> Reactions =
    [
        // Elden Ring asks for the flinch twice as DS3 does, of the hit's level and then the middle one; DS3 not for the lightest hits.
        new("a hit plays DS3's flinch of its strength, from the side it came", "ExecNewDamageDefault", [],
            Answer(All(Level(Minimum)), False),
            Answer([], new Call("ExecDamageDefault", new Arg(0)))),
        new("a jump attack is a hit like any other: DS3 has none", "ExecJumpDamage", [], Answer([], False)),
        new("a blow that throws a body DS3 has only the other fall of", "ExecDamageExLarge", [],
            Answer(All((Test[])[Is(new Arg(0), SmallBlow), Is(new Arg(0), Blast), Is(new Arg(0), Breath)], Not(Exists(SmallBlowMove)), Exists(LargeBlowMove)), True,
                Act(DamageFlag, FlagLargeBlow), Act(TurnToDamage, 0), Replan, Fire("W_DamageLargeBlow")),
            Answer(All(Is(new Arg(0), LargeBlow), Not(Exists(LargeBlowMove)), Exists(SmallBlowMove)), True,
                Act(DamageFlag, FlagSmallBlow), Act(TurnToDamage, 0), Replan, Fire("W_DamageSmallBlow"))),
        // Elden Ring asks for the broken stance first; DS3 after the three it plays instead. Without a move for it DS3 plays the largest flinch there is.
        new("a broken stance: DS3's move for the side, else its largest flinch", "ExecSaBreakDamage", [],
            Answer(All(Yes(Env(StanceBroken)), Plays("ExecDamageExLarge", new Arg(0))), True),
            Answer(All(Yes(Env(StanceBroken)), Plays("ExecSpDamage")), True),
            Answer(All(Yes(Env(StanceBroken)), Plays("ExecWeakDamage")), True),
            Answer(All(Yes(Env(StanceBroken)), Not(Is(Playable(StanceBreakMove), -1))), True,
                new Call("SetVariable", new Str("IndexDamageDirection"), Playable(StanceBreakMove)), Act(DamageFlag, FlagLarge), Replan, Fire("W_SABreak")),
            Answer(All(Yes(Env(StanceBroken)), Plays("ExecDamageDefault", new Num(Large))), True),
            Answer(All(Yes(Env(StanceBroken)), Plays("ExecDamageDefault", new Num(Middle))), True),
            Answer(All(Yes(Env(StanceBroken)), Plays("ExecDamageDefault", new Num(Small))), True),
            Answer(All(Yes(Env(StanceBroken))), False)),
    ];

    /// <summary>
    /// DS3's ways Elden Ring's shared script changed for every character, whatever moves it has.
    /// <list type="bullet">
    /// <item>A waiting pose (700-799: kneeling, praying, lying in wait) ends when the map's script or a hit ends it. Elden Ring's also ends by itself,
    /// as soon as the enemy notices anyone or wants to move, so the praying hollows, sleepers and ambushers of DS3 (some 800 on its maps, 75 of them
    /// woken by nothing but a hit) stood up long before their script told them to. A sleeping one (Elden Ring's sleep) still leaves it.</item>
    /// <item>The mark for "has seen its target" (<see cref="SeenMark"/>), asked in the function every state calls each frame.</item>
    /// <item>A guard attack (3100-3104) comes from any stance. Elden Ring raises the guard first and says the attack was made, so a character
    /// without that move never attacked.</item>
    /// <item>A landing kills by the damage the game itself deals for the fall (DS3's enemies take a quarter of the player's). Elden Ring's script
    /// adds: dead from 20 m up, whatever is left of its health.</item>
    /// <item>In the air DS3's fall on until they land, dead or not, and die once they have fallen 60 m. Elden Ring's die where they are hit, and
    /// from a ledge over nothing only after 12 seconds, so their souls came late. Effects of state 266 forbid it in both games.</item>
    /// <item>Who steps off a ledge of less than 2 m goes on walking or fighting at once. Elden Ring's land with a move of its own after every
    /// drop.</item>
    /// <item>A big deacon that walks through the small ones shoves them aside (<see cref="HitKinds.Shove"/>), those a roll can push
    /// (6000, and not 6020, the same rows in both games).</item>
    /// </list>
    /// </summary>
    public static readonly IReadOnlyList<Rule> Always =
    [
        new("a waiting pose lasts until the map's script or a hit ends it", "ExecTransToBattleFromIdleUnique", [],
            Answer(All(Not(Yes(Env(HasEffectType, Asleep)))), False)),
        new("the map's scripts can ask whether it has seen its target", "ExecPassiveTransition", [],
            Go(All(Is(Env(AlertState), AlertSeen), No(Env(GetSpEffect, SeenMark))), Act(AddSpEffect, SeenMark))),
        new("a guard attack needs no raised guard", "ExecAIAttack", [],
            Answer([[.. Enumerable.Range(3100, 5).Select(id => Is(new Arg(0), id))]], True, new Call("ExecAttack", new Arg(0)))),
        new("a landing kills only by its damage", "IsDead", [],
            Answer(All(Yes(Env(OnGround)), Above(Env(FallHeight), DeadlyHeight), Above(Env(Hp), 1), Not(Type(TypeDeath))), False)),
        new("a fall ends on the ground or after 60 m", "ExecLand", [],
            Answer(All(No(Env(OnGround)), Not(Is(new Arg(0), OffLadder)), Above(Env(FallHeight), Ds3DeadlyHeight), No(Env(HasState, NoFallDeath))), True, Fire("W_DeathStartDefault")),
            Answer(All(No(Env(OnGround)), Not(Is(new Arg(0), OffLadder)), (Test[])[Not(Type(TypeDeath)), Not(No(Env(Damaged)))], No(Env(FellTooLong, 12))), False)),
        new("a drop of less than 2 m needs no landing", "ExecLand", [],
            Answer(All(Yes(Env(OnGround)), Is(new Arg(0), OffLedge), AtMost(Env(FallHeight), SmallDrop), No(new Call("IsDead")), No(Env(EventAnimAsked))), True,
                Act(ReplanNow), Fire("W_Idle"))),
        new("a big deacon shoves the small ones aside", "ExecDamage", [],
            [.. new[] { (Left, "W_Event20002"), (Right, "W_Event20003"), (Behind, "W_Event20001"), (-1, "W_Event20000") }.Select(d =>
                Answer(All((object[])[Yes(Env(AttackName, HitKinds.Shove)), Yes(Env(GetSpEffect, Pushed)), No(Env(GetSpEffect, NotPushed)), Not(Type(TypeGuarded)), Allowed,
                    .. d.Item1 < 0 ? (Test[])[] : [Is(Env(Direction), d.Item1)]]), True, React(d.Item2)))]),
    ];

    // Elden Ring's height from which a landing is deadly and DS3's (HEIGHT_FORCE_DEATH in both scripts, 20 and 60 m; env answers in centimetres),
    // the state that forbids it, the drop that needs no landing in DS3 (HEIGHT_TRANS_TO_LAND, 2 m in both), the kinds of fall (off a ledge, and that
    // of one that died on a ladder, Elden Ring's own), and the marks of what a roll pushes.
    private const int DeadlyHeight = 2000, Ds3DeadlyHeight = 6000, SmallDrop = 200, NoFallDeath = 266, OffLedge = 0, OffLadder = 4, Pushed = 6000, NotPushed = 6020;

    /// <summary>The shared functions rules go in: their parameters, and whether they return something.</summary>
    private static readonly Dictionary<string, (int Parameters, bool Returns)> Functions = new(StringComparer.Ordinal)
    {
        ["ExecDamage"] = (2, true), ["ExecSpDamage"] = (0, true), ["ExecSaBreakDamage"] = (2, true), ["ExecNoSyncAddDamage"] = (2, true),
        ["ExecDamageExLarge"] = (1, true), ["ExecJumpDamage"] = (3, true), ["ExecNewDamageDefault"] = (1, true), ["ExecMinimumDamage"] = (1, true), ["ExecWeakDamage"] = (0, true), ["ExecGuardBlock"] = (2, true),
        ["ExecTransToBattleFromIdleUnique"] = (1, true), ["ExecPassiveTransition"] = (4, true), ["ExecAIAttack"] = (2, true),
        ["ExecLand"] = (1, true), ["IsDead"] = (0, true), ["ExecDeath"] = (0, true), ["ExecTransToDeathIdle"] = (1, true),
        ["Attack3012_onUpdate"] = (0, false), ["Attack3015_onUpdate"] = (0, false), ["Attack3027_onUpdate"] = (0, false), ["ThrowDef_onUpdate"] = (0, false),
    };

    private static readonly HashSet<int> NamedIds = [.. Rules.SelectMany(r => r.Named)];

    /// <summary>Whether a rule asks for the DS3 SpEffect or puts it on, or a scripted state asks for it (<see cref="ScriptStates"/>).</summary>
    public static bool Names(int ds3Id) => NamedIds.Contains(ds3Id) || ScriptStates.Asked.Contains(ds3Id);

    /// <summary>The Elden Ring ID of a DS3 SpEffect a rule names, or null.</summary>
    public static int? OwnId(int ds3Id) => Names(ds3Id) ? OwnBase + ds3Id : null;

    /// <summary>The rules of a character that carries these DS3 SpEffects.</summary>
    public static IReadOnlyList<Rule> For(IReadOnlySet<int> carried) => [.. Rules.Where(r => r.Marks.All(carried.Contains))];

    /// <summary>
    /// Whether every function <see cref="Reactions"/> put themselves in front of or call is in the game's shared script as they expect (null: not
    /// checked). They stand or fall together with the moves left out for them, so a game update that changes one leaves Elden Ring's reactions.
    /// </summary>
    public static bool CanReact(byte[]? shared)
    {
        if (shared is null)
            return true;
        try
        {
            var there = BehaviourScript.Read(shared).Named();
            return Reactions.All(r => Fits(there, r.Function)) && there.ContainsKey("ExecDamageDefault") && there.ContainsKey("GetDirOfPlayableDamage")
                && there.ContainsKey("IsExistAnime");
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static bool Fits(IReadOnlyDictionary<string, BehaviourScript.Function> there, string function) =>
        there.TryGetValue(function, out var f)
        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(f.Head.AsSpan(4)) == Functions[function].Parameters;

    /// <summary>What the shared function was called before the character's script put its rules in front.</summary>
    public static string Former(string function) => "DarkSign_Shared_" + function;

    private static string Current(string function) => "DarkSign_Own_" + function;

    /// <summary>
    /// A character's own behaviour script with its rules in it, or null with the reason. <paramref name="shared"/> is the
    /// game's c9997.hks: a rule whose function isn't there as expected (a game update) is left out and named.
    /// </summary>
    public static (byte[]? Bytes, string Note) Apply(byte[] own, byte[]? shared, IReadOnlyList<Rule> rules)
    {
        if (rules.Count == 0)
            return (null, "");
        try
        {
            var there = shared is null ? null : BehaviourScript.Read(shared).Named();
            var script = BehaviourScript.Read(own);
            var use = rules.Where(r => there is null || Fits(there, r.Function)).ToList();
            BehaviourCode.Replace(script, [.. use.GroupBy(r => r.Function, StringComparer.Ordinal).Select(g => Build(g.Key, g))], Former, Current);
            var marked = use.Where(r => r.Marks.Length > 0).ToList();
            var note = $"{use.Count} DS3 rules in its behaviour script"
                + (marked.Count > 0 ? $" ({string.Join(", ", marked.Select(r => $"{string.Join("+", r.Marks)} {r.Function}"))})" : "")
                + (use.Count(Reactions.Contains) is > 0 and var reactions ? $", {reactions} of them its reactions to a hit" : "")
                + (use.Count(Always.Contains) is > 0 and var always ? $", {always} its waiting pose, alert state, guard attacks, falls and shoves" : "");
            if (rules.Except(use).ToList() is { Count: > 0 } lost)
                note += $"; FAIL {lost.Count} left out, Elden Ring's shared script has no such function ({string.Join(", ", lost.Select(r => r.Function).Distinct())})";
            return (use.Count > 0 ? script.Write() : null, note);
        }
        catch (InvalidDataException ex)
        {
            return (null, $"FAIL {rules.Count} DS3 rules not written into its behaviour script ({ex.Message})");
        }
    }

    private static BehaviourScript.Function Build(string function, IEnumerable<Rule> rules)
    {
        var (parameters, returns) = Functions[function];
        var before = new Call(Former(function), [.. Enumerable.Range(0, parameters).Select(i => (Expr)new Arg(i))]);
        return BehaviourCode.Build(function, parameters, rules.SelectMany(r => r.Steps)
            .Append(returns ? new Step([], [], End.ReturnValue, before) : new Step([], [before], End.Return)));
    }
}
