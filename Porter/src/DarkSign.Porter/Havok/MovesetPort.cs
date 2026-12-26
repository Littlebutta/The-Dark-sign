using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using DarkSign.Porter.Enemies;
using HKLib.hk2018;
using HKLib.Serialization.hk2018.Binary;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// Gives a ported DS3 weapon its own DS3 moveset. Elden Ring picks a weapon's animations by its motion category N:
/// the behaviour's weapon selectors (e.g. AttackRightLight1) hold one clip per category, aNNN_030000, whose events are
/// in TAE aNN.tae. For each weapon this:
/// <list type="number">
/// <item>picks a motion category no Elden Ring weapon uses and starts it as a copy of the template weapon's (so every
/// move Elden Ring has keeps working);</item>
/// <item>replaces each move DS3 also has with the DS3 animation, converted (AnimPort), paired by selector name
/// (anim-id-map), taking the weapon's own art section first (e.g. Friede's a232) and then its class (a038);</item>
/// <item>builds that move's events from DS3's (hits, cancel windows, stamina, ...) where the two games use the same
/// event layout, keeping Elden Ring's sound and effect events (DS3's sound and effect IDs don't exist in Elden Ring),
/// each moved to the timing of the DS3 hit it pairs with;</item>
/// <item>ports the DS3 attack rows (BehaviorParam_PC and AtkParam_Pc) the hits point at, under a new behaviour
/// variation, and points the weapon at the new category and variation.</item>
/// </list>
/// Output: Mods\ER\chr\c0000.anibnd.dcx (TAE), c0000_a9x.anibnd.dcx (animations), c0000.behbnd.dcx (behaviour).
/// </summary>
public static partial class MovesetPort
{
    /// <summary>Limits the port to these DS3 weapons (base row IDs) when set; empty ports every weapon.</summary>
    public static int[] Only = [];

    private const string AnimBinder = "/chr/c0000_a9x.anibnd.dcx";

    /// <summary>The last Apply's ported art names by SwordArtsParam row (its textId), for <see cref="WriteArtNames"/>.</summary>
    public static IReadOnlyDictionary<int, string> ArtNames { get; private set; } = new Dictionary<int, string>();

    /// <summary>Weapons whose motion category doesn't fit the row's byte, for the mod DLL (Mods\ER\motion-categories.txt).</summary>
    public const string WideTable = "motion-categories.txt";

    // Event types of the Elden Ring template that stay, stretched onto the DS3 move's timeline between matching hits: of the
    // JumpTables (0) only what DS3's move can't say (see StateFlags and InputFlags), and the script's marks (67).
    // Up to PR #670 every flag that opens an input was the template's too. The reason given in PR #28 was that DS3's numbers mean
    // other things, since a move with DS3's own never chained. They don't: until PR #30, the same day, the events a move got from
    // DS3 had no event group, and Elden Ring skips those. No flag of theirs was ever read.
    // Up to PR #668 the template's 608 and 800 were among them. 608 (AnimSpeedGradient, Elden Ring only) plays the clip faster:
    // 1.07 to 1.5 times in 378 of its 3,502 swings, 1.24, 1.13 and 1.6 times in the three parts of Lion's Claw, which many DS3
    // arts are built on. On DS3's clip it made DS3's move that much faster. 800 scales how far the clip moves the body; both games
    // have it, so DS3's comes along (<see cref="MovementScale"/>). The enemies' were taken out in PRs #521 and #538.
    private static readonly HashSet<int> BehaviourTypes = [0, 67];

    /// <summary>How far a move carries the body, as multiples of what its animation does (three floats), the same in both games:
    /// DS3's lunges have 1.2 to 3.5, its walking stances 0.3 to 0.85.</summary>
    internal const int MovementScale = 800;

    /// <summary>The marks Elden Ring's player script looks for in a move (<see cref="EngineEffects"/>, and the block they are in: a
    /// charge 100280 and 100285, a stance 100150). Everything else a weapon art casts on its user belongs to that art.</summary>
    private static bool IsScriptMark(int spEffect) => EngineEffects.Contains(spEffect) || spEffect is >= 100_000 and < 101_000;

    /// <summary>
    /// JumpTable (0) flags that say what is true of the player during a move, and not when the next input is taken: 5 and 63
    /// can be parried, 7 can't turn, 8 and 94 can't be hit, 24 can't be interrupted, 27 no gravity, 28 the feet aren't set to the ground, 39 and 50 no hit shapes and
    /// no body to bump into, 89 to 91 how fast one may walk meanwhile, 119 parries, 56, 57 and 72 go with the hit... Both programs read each of
    /// them alike (every case of their handlers compared, see <see cref="ChrTae.CameraLimitsJumpTable"/>), so they are the DS3
    /// move's own, at its own times. Up to PR #666 they came from the Elden Ring move with the cancel windows. For a swing on a
    /// template of its class that is nearly right. A weapon art is built on any Elden Ring art that has the clips it needs:
    /// Quickstep, on a leap that ends in a slam (a600), could be hit all the way (DS3: not in its first 0.37 s), couldn't be
    /// interrupted at all and had no gravity for a while; Perseverance couldn't be interrupted to its very end.
    /// </summary>
    internal static readonly HashSet<int> StateFlags = [5, 7, 8, 18, 19, 24, 27, 28, 39, 42, 50, 55, 56, 57, 59, 63, 65, 67, 72, 89, 90, 91, 94, 119];

    private static bool IsStateFlag(TAE.Event e) => StateFlags.Contains(ChrTae.JumpTableId(e));

    /// <summary>
    /// JumpTable (0) flags that open an input during a move: from when the next attack, block, roll, item, spell or step is taken
    /// (4 both attacks of the right hand, 115 its light one, 116 its heavy one and the follow-up of a weapon art; 16, 103, 104, 117,
    /// 118 and 121 the left hand; 22 guard, 26 roll and jump, 11 walking, 29 changing weapons, 31 and 107 items, 32 everything else)
    /// and from when a press is remembered (1, 9, 10, 21, 25, 30, 87, 105, 106, 108, 111). Both programs do the same for each of them
    /// (handlers read in Elden Ring 2.7.2, table +0x428C30, and DS3 1.15.2, +0x9AE3CC: the same action numbers opened or remembered,
    /// under the same conditions; Elden Ring's jump and its other new actions go with DS3's roll and items), and 146 swings both
    /// games have carry the same ones in the same order.
    /// <para>They used to be the Elden Ring move's, stretched onto DS3's clip. That lands on DS3's moment only where the two moves
    /// open their inputs in the same order: of 188 finished swings, half took the next attack, block or roll 0.1 to 0.6 s late, and
    /// the light attack early, at Elden Ring's own 115. DS3's art follow-ups opened with the hit instead of after it.</para>
    /// What only Elden Ring's player has (51, 66, 110, 113, 134) stays the template's.
    /// </summary>
    internal static readonly HashSet<int> InputFlags = [1, 4, 9, 10, 11, 16, 21, 22, 23, 25, 26, 29, 30, 31, 32, 87, 103, 104, 105, 106, 107, 108, 111, 112, 115, 116, 117, 118, 121];

    private static bool IsInputFlag(TAE.Event e) => e.Type == 0 && InputFlags.Contains(ChrTae.JumpTableId(e));

    /// <summary>The effect port for SpEffect events in DS3 moves (set by Apply; null = DS3 IDs are left as they were).</summary>
    private static SpEffectPort? TaeEffects;

    /// <summary>TAE events that cast SpEffects: Elden Ring's parameter length and where the effect IDs are
    /// (DSAnimStudio's DS3 and ER templates: 66 AddSpEffect_Multiplayer, 67 AddSpEffect, 302 AddSpEffect_DragonForm,
    /// 331 AddSpEffect_WeaponArts with its low-FP effect, 401 AddSpEffect_Multiplayer_401).</summary>
    private static readonly Dictionary<int, (int Length, int[] Ids)> SpEffectEvents = new()
    {
        [66] = (8, [0]), [67] = (8, [0]), [302] = (16, [0]), [331] = (16, [0, 4]), [401] = (8, [0]),
    };

    /// <summary>
    /// Gives each ported weapon (every affinity row) its DS3 resident effects under their converted IDs. A slot whose
    /// effect wasn't converted keeps what the template row had (nothing, for almost every template). No weapon is left
    /// out: builds 1.0.256-1.0.47x dropped Friede's Great Scythe's frost mist (303151 on the main scythe's dummy polys
    /// 300-303) after a playtest read it as misplaced; DS3 does show it outside the art (Devin, 2026-11-19).
    /// </summary>
    internal static int ResidentEffects(IEnumerable<WeaponPlan> ports, PARAM ds3Weapons, PARAM erWeapons, FxrPort.Result effects)
    {
        int weapons = 0;
        foreach (var plan in ports)
        {
            var slots = Ds3EffectRefs.Resident(ds3Weapons[plan.Ds3Id]!).Select(r => (r.Slot, Fxr: effects.Map(r.Fxr), r.Dummy)).Where(r => r.Fxr is not null).ToList();
            if (slots.Count == 0)
                continue;
            weapons++;
            foreach (var row in erWeapons.Rows.Where(r => r.ID >= plan.NewId!.Value && r.ID < plan.NewId.Value + 10000))
                foreach (var (slot, fxr, dummy) in slots)
                {
                    ParamDefaults.Set(row, $"residentSfxId_{slot}", fxr!.Value);
                    ParamDefaults.Set(row, $"residentSfx_DmyId_{slot}", dummy);
                }
        }
        return weapons;
    }

    /// <summary>The SpEffect IDs DS3 events cast (66 / 67 / 302 / 331 / 401).</summary>
    internal static IEnumerable<int> TaeSpEffects(IEnumerable<TAE.Event> events)
    {
        foreach (var e in events)
        {
            if (!SpEffectEvents.TryGetValue(e.Type, out var layout))
                continue;
            var bytes = e.GetParameterBytes(false);
            foreach (var offset in layout.Ids)
                if (offset + 4 <= bytes.Length && BitConverter.ToInt32(bytes, offset) is > 0 and var id)
                    yield return id;
        }
    }

    /// <summary>Effect IDs the game's own scripts look for (Elden Ring's hks GetSpEffectID checks), kept as they are.</summary>
    private static HashSet<int> EngineEffects = [];

    internal static HashSet<int> HksEffectIds(string? hks)
    {
        var ids = new HashSet<int>(Enumerable.Range(100050, 6)) { 100280 };
        if (hks is not null)
            foreach (Match m in Regex.Matches(hks, @"GetSpEffectID\s*,\s*(\d+)"))
                ids.Add(int.Parse(m.Groups[1].Value));
        return ids;
    }

    internal enum TaeEffect { Keep, Drop, Port }

    /// <summary>
    /// What becomes of a SpEffect ID a DS3 move casts (TAE 66/67/331...). Both games' scripts (hks) look for marker
    /// effects named "[HKS] ...", and number them differently: DS3's 100500 "[HKS] Non-generator Transition" (on
    /// Friede's stance attacks after their chain window) is Elden Ring's 100500 "[HKS] Sword Arts - Raptor Dodge", so a copied
    /// ID made the game dodge when a stance attack was hit (1.0.225 kept every ID Elden Ring's hks checks). A marker is
    /// kept only when both games name it the same (100280 "[HKS] Is Charging Heavy Attack"), otherwise dropped: a DS3
    /// marker means nothing to Elden Ring's scripts and a ported copy of it would do nothing either. Any other effect
    /// is kept when Elden Ring's hks checks the ID, else ported under a new ID.
    /// </summary>
    internal static TaeEffect TaeEffectFate(int id, string? ds3Name, string? erName, bool hksChecksId)
    {
        static string Norm(string? n) => Regex.Replace(n ?? "", @"\s+", " ").Trim().ToLowerInvariant();
        bool marker = Norm(ds3Name).StartsWith("[hks]", StringComparison.Ordinal);
        // A DS3 marker Elden Ring's hks doesn't know is ported under a new ID (by default): its ID meant something else
        // there (100500, see above), but its fields still work. DS3's 100420 "[HKS] Dragonhead Greatshield" adds 100
        // to the behaviour judge (addBehaviorJudgeId_add), which picks Dragon Roar's breath; dropped (up to 1.0.385),
        // the art played the template's effect.
        if (marker)
            return erName is not null && Norm(ds3Name) == Norm(erName) ? TaeEffect.Keep : TaeEffect.Port;
        return hksChecksId ? TaeEffect.Keep : TaeEffect.Port;
    }

    /// <summary>
    /// Both games open a parry as a TAE attack event (type 1, 0x40 flag, the behaviour judge at offset 8) whose
    /// behaviour is a parry: DS3's judges are 450 (two-handed, the Farron Greatsword's a161 38400) and 600, every DS3
    /// class default variation names them "... - Parry"; Elden Ring's is 591 ("Default - Greatsword - Parry" and
    /// the like, which the game falls back to when the weapon's own variation has no 591, as for its own weapons).
    /// A DS3 parry judge copied as is found no behaviour, so the Farron Greatsword's parry parried nothing.
    /// </summary>
    internal static HashSet<int> Ds3ParryJudges = [];
    internal const int ErParryJudge = 591;

    internal static HashSet<int> ParryJudges(PARAM? ds3Behavior) =>
        ds3Behavior is null ? [] : ds3Behavior.Rows.Where(r => (r.Name ?? "").Trim() is var n && (n.Equals("Parry", StringComparison.OrdinalIgnoreCase) || n.EndsWith("- Parry", StringComparison.OrdinalIgnoreCase)))
            .Select(r => Convert.ToInt32(r["behaviorJudgeId"].Value)).ToHashSet();

    /// <summary>Rewrites a DS3 parry judge in a copied attack event (judge at offset 8) to Elden Ring's.</summary>
    internal static bool RemapParryJudge(byte[] attackEvent)
    {
        if (attackEvent.Length < 12 || !Ds3ParryJudges.Contains(BitConverter.ToInt32(attackEvent, 8)))
            return false;
        BitConverter.GetBytes(ErParryJudge).CopyTo(attackEvent, 8);
        return true;
    }

    private static int _taeEffectEvents, _bulletEvents, _trailsOff, _poiseEvents, _stateFlags, _inputFlags, _alikeAdded, _movementScales, _plainTurns, _countedOnce, _bodySounds, _floorEvents, _footfalls, _soundsDropped, _guardWindows, _guardMoves, _guardUnmapped, _templateReferences;

    /// <summary>TAE JumpTable (type 0) ID both games open while a move guards; its argument (offset 8) is the guard's
    /// behaviour judge.</summary>
    internal const int GuardJumpTable = 3;

    /// <summary>
    /// DS3 guard judge -> Elden Ring's, read from the guard animations both games share (c0000 a00 19000: DS3 430,
    /// Elden Ring 460; shield sections a10-a16 19000: DS3 440, Elden Ring 470).
    /// </summary>
    internal static readonly Dictionary<int, int> GuardJudges = new() { [430] = 460, [440] = 470 };

    /// <summary>
    /// The guard of a parry that comes too early or too late: DS3's row takes 80 % off what the weapon blocks (GuardRate -80, every
    /// class's 600). Elden Ring has the same under 480, but only for the weapons it gives a parry and at -50 %, so a ported weapon
    /// asks for DS3's own row, by whatever number that has (<see cref="AttackNumbers.Moved"/>).
    /// </summary>
    internal const int Ds3PartialParry = 600;

    /// <summary>
    /// The guard windows a ported move opens: DS3's own (JumpTable 3, judge mapped to Elden Ring's), else none. JumpTables
    /// come from the Elden Ring template (BehaviourTypes), so a DS3 move that guards kept its template's guard window or,
    /// when the template doesn't guard, none: the Giant Door Shield's Lockout (DS3 a250, guarding 0-4.8 s of its stance)
    /// was built on Elden Ring's stance art a614, which never guards, so the stance blocked nothing ("the block doesn't
    /// seem to work all that well", 2026-11-29). Null when the DS3 move has no guard window that Elden Ring has a judge for.
    /// </summary>
    internal static List<TAE.Event>? Ds3GuardWindows(IEnumerable<TAE.Event> ds3Events, TAE.Event? layout, TAE.EventGroup? group)
    {
        List<TAE.Event>? result = null;
        foreach (var e in ds3Events.Where(e => e.Type == 0))
        {
            var bytes = e.GetParameterBytes(false);
            if (bytes.Length < 12 || BitConverter.ToInt32(bytes, 0) != GuardJumpTable)
                continue;
            int ds3Judge = BitConverter.ToInt32(bytes, 8);
            if (!GuardJudges.TryGetValue(ds3Judge, out var judge))
            {
                if (ds3Judge != Ds3PartialParry)
                {
                    _guardUnmapped++;
                    continue;
                }
                judge = AttackNumbers.Moved.GetValueOrDefault(ds3Judge, ds3Judge);
            }
            var copy = layout?.GetParameterBytes(false) is { Length: >= 12 } l ? (byte[])l.Clone() : (byte[])bytes.Clone();
            BitConverter.GetBytes(GuardJumpTable).CopyTo(copy, 0);
            BitConverter.GetBytes(judge).CopyTo(copy, 8);
            (result ??= []).Add(new TAE.Event(e.StartTime, e.EndTime, 0, e.Unk04, copy, false) { Group = group });
        }
        return result;
    }
    private const int BulletEvent = 2;
    /// <summary>The parameter lengths of Elden Ring's own bullet events (empty: bullets off, DS3's are not copied).</summary>
    private static HashSet<int> ErBulletLengths = [];

    /// <summary>An event group of each type from anywhere in Elden Ring's player TAE (see MergeEvents.TryPlayerGroup).</summary>
    private static Dictionary<int, TAE.EventGroup> PlayerEffectGroups = [];
    private static int _effectGroupsAdded;
    // Event types Elden Ring keeps from its own template animation: sounds, effects and other references to IDs that
    // DS3 numbers differently. Every other type comes from DS3 when both games lay it out the same.
    private static readonly HashSet<int> EldenRingOnlyTypes = [96, 112, 128, 129, 133, 139, 224, 792, 907, .. BehaviourTypes];

    [GeneratedRegex(@"^a(\d{3})_(\d{6})")]
    private static partial Regex AnimName();

    public static void Apply(PorterContext ctx, GameArchives erArchives, GameArchives ds3Archives, ParamStore er, ParamStore ds3,
        IReadOnlyList<WeaponPlan> plans, SpEffectPort? spEffects = null, ItemPortRun? items = null)
    {
        var ports = plans.Where(p => p.Status == "port" && (Only.Length == 0 || Only.Contains(p.Ds3Id))).ToList();
        if (ports.Count == 0)
            return;

        var ds3Selectors = AnimIdMap.Ds3Selectors(ds3Archives);
        var erSelectors = AnimIdMap.ErSelectors(erArchives);
        // Elden Ring animation ID -> DS3 ID, from selectors that hold exactly one ID in each game.
        var erToDs3 = new Dictionary<int, int>();
        foreach (var (name, ds3Ids) in ds3Selectors)
            if (ds3Ids.Count == 1 && erSelectors.TryGetValue(name, out var erIds) && erIds.Count == 1)
                erToDs3.TryAdd(erIds.First(), ds3Ids.First());
        var erSelectorIds = erSelectors.Values.SelectMany(v => v).ToHashSet();
        AddTwoHanded(erToDs3, erSelectorIds);
        SwingOrder.Pair(erToDs3, erSelectorIds);
        WeaponAnimPort.Start(erToDs3);

        // Each binder is read once (decompressing the large animation binder took a while).
        var (erMainBytes, erMainCompression) = erArchives.ReadWithCompression("/chr/c0000.anibnd.dcx");
        var erMain = BND4.Read(erMainBytes);
        var (erAnimsBytes, erAnimsCompression) = erArchives.ReadWithCompression(AnimBinder);
        var erAnims = BND4.Read(erAnimsBytes);
        // c0000_a9x first, then the base game's other player binders when it is full (PlayerAnimBinders).
        var animFiles = _animFiles = new PlayerAnimBinders(erArchives, erAnims, erAnimsCompression);
        var hkxFiles = erAnims.Files.Where(f => AnimName().IsMatch(ItemText.Leaf(f.Name))).ToList();
        int byRule = hkxFiles.Count(f => AnimName().Match(ItemText.Leaf(f.Name)) is var m
            && f.ID == 1_000_000_000L + int.Parse(m.Groups[1].Value) * 1_000_000L + int.Parse(m.Groups[2].Value));
        Console.WriteLine($"moveset: {byRule} of {hkxFiles.Count} Elden Ring animations have ID 1e9 + section*1e6 + animation");
        var (behbndBytes, behbndCompression) = erArchives.ReadWithCompression("/chr/c0000.behbnd.dcx");
        var behbnd = BND4.Read(behbndBytes);
        var behaviorFile = behbnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)).MaxBy(f => f.Bytes.Length)!;
        var behavior = (hkRootLevelContainer)new HavokBinarySerializer().Read(new MemoryStream(behaviorFile.Bytes));
        var graph = HavokGraph.All(behavior);
        var clips = graph.OfType<hkbClipGenerator>().ToList();
        var selectors = graph.OfType<CustomManualSelectorGenerator>().ToList();

        var ds3Main = BND4.Read(ds3Archives.Read("/chr/c0000.anibnd.dcx"));
        var ds3Skeleton = AnimPort.ReadDs3Skeleton(BinderLeaf(ds3Main, "skeleton.hkx")!.Bytes);
        var erSkeleton = AnimPort.ReadErSkeleton(BinderLeaf(erMain, "skeleton.hkx")!.Bytes, Compendium(erMain));
        AnimPort.PlanRetarget(ds3Skeleton, erSkeleton);
        var ds3Hkx = new Ds3AnimFiles(ds3Archives);

        var usedSections = clips.Select(c => AnimName().Match(c.m_animationName ?? "")).Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();
        usedSections.UnionWith(erMain.Files.Select(f => ItemText.Leaf(f.Name)).Where(n => n.EndsWith(".tae", StringComparison.OrdinalIgnoreCase))
            .Select(n => int.TryParse(n[1..^4], out var s) ? s : -1));
        int nextInternalId = clips.Max(c => c.m_animationInternalId) + 1;

        var erWeapons = er.Get("EquipParamWeapon")!;
        var ds3Weapons = ds3.Get("EquipParamWeapon")!;
        var attackPort = new AttackParamPort(er, ds3) { Effects = spEffects };
        BulletPort? bullets = null;
        try { bullets = attackPort.Bullets = new BulletPort(er, ds3, spEffects, attackPort.PortBulletAttack); }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
        {
            Console.WriteLine($"bullets: off, bullet behaviours keep the template's ({e.Message})");
        }
        Ds3ParryJudges = ParryJudges(ds3.Get("BehaviorParam_PC"));
        Console.WriteLine($"moveset: DS3 parry judges {string.Join(" ", Ds3ParryJudges.Order())} -> Elden Ring {ErParryJudge}");
        TaeEffects = spEffects;
        EngineEffects = HksEffectIds(spEffects is null ? null : LoadHks(ctx));
        _taeEffectEvents = _bulletEvents = _trailsOff = _poiseEvents = _stateFlags = _inputFlags = _alikeAdded = _movementScales = _plainTurns = _countedOnce = _bodySounds = _floorEvents = _footfalls = _soundsDropped = _guardWindows = _guardMoves = _guardUnmapped = _templateReferences = 0;
        _leftOut.Clear();
        ErBulletLengths = [];
        // Param changes wait until every file is written, so a failure leaves the weapons on their template moveset.
        var pointWeapons = new List<Action>();
        // Each finished category's moves that are DS3's, for the order the player's script asks for them (SwingOrder).
        var ds3Moves = new SortedDictionary<int, IReadOnlySet<int>>();

        // Weapons that share a DS3 moveset and an Elden Ring template share one new category; each keeps its own DS3
        // attack data through its behaviour variation. A weapon's art section only splits the moveset when it replaces
        // moves of its class (Friede's a232 has its own two-handed attacks); most hold just the art's own moves.
        // Many art TAEs list class moves too, but only as imports of the class's own animations; those don't count.
        var mappedDs3 = erToDs3.Values.Distinct().ToList();
        TAE.ValidateEventBank = false;
        var ds3TaeCache = new Dictionary<int, TAE?>();
        TAE? Ds3Tae(int section) => ds3TaeCache.TryGetValue(section, out var t) ? t
            : ds3TaeCache[section] = BinderLeaf(ds3Main, $"a{section:D2}.tae") is { } f ? TAE.Read(f.Bytes) : null;
        var overridesClass = new Dictionary<(int, int), bool>();
        bool Overrides(int cls, int art)
        {
            if (art <= 0 || Ds3Tae(art) is not { } artTae)
                return false;
            if (overridesClass.TryGetValue((cls, art), out var known))
                return known;
            var classOnly = new List<(int, TAE?)> { (cls, Ds3Tae(cls)) }.Where(t => t.Item2 is not null).ToList();
            var withArt = new List<(int, TAE?)> { (art, artTae) }.Concat(classOnly).ToList();
            return overridesClass[(cls, art)] = mappedDs3.Where(id => artTae.Animations.Any(a => a.ID == id))
                .Any(id => FindDs3(withArt, ds3Main, id)?.Played != FindDs3(classOnly, ds3Main, id)?.Played);
        }
        bool IsPairedPort(WeaponPlan p) => erWeapons[p.NewId!.Value]?["isDualBlade"] is { } dual && Convert.ToInt32(dual.Value) == 1;
        (int Ds3Section, int Ds3ArtSection, int TemplateSection) Key(WeaponPlan p, bool withArt)
        {
            int cls = Convert.ToInt32(ds3Weapons[p.Ds3Id]!["wepmotionCategory"].Value);
            int art = Convert.ToInt32(ds3Weapons[p.Ds3Id]!["spAtkCategory"].Value);
            return (cls, withArt && Overrides(cls, art) ? art : 0, Convert.ToInt32(erWeapons[p.NewId!.Value]!["wepmotionCategory"].Value));
        }
        // Sections 90-255 are handed out first (from 90 up the animations live in c0000_a9x, where these go), highest
        // first, then 256-399. The moveset goes in spAtkcategory, a u16 (Paramdex: "50 to 999 allowed"), and the
        // community's range for weapon moveset sections is 70-399 (Themyys, Introduction to Moveset Modding; 400-599
        // are spells, 600-999 arts), so 256-399 are ordinary numbers there. Builds up to 1.0.284 stopped at 255, which
        // left 62 numbers for 111 DS3 movesets. That limit dates from the wepmotionCategory builds: that field is one
        // byte, a section above 255 needed the mod DLL to hand it to the game (motion-categories.txt), the DLL's hook
        // never found its code, and the one build that tried closed at startup. That close, like the one of
        // 1.0.297, came from the number of animation files in c0000_a9x (ClipBudget.AnimFileLimit), not the numbers.
        var wide = Enumerable.Range(256, 144);
        var freeSections = new Queue<int>(Enumerable.Range(90, 166).Reverse().Concat(wide)
            .Where(s => !usedSections.Contains(s)));
        var wideCategories = new SortedDictionary<int, int>();
        // Too few categories for every DS3 moveset, so they are handed out in this order: Friede's (Devin's first pick),
        // then each DS3 class's own moveset, then the weapons with their own moves, most shared first. A weapon whose
        // own moveset doesn't fit gets its class's: DS3's moves for its class, without the ones its art replaces.
        var own = ports.GroupBy(p => Key(p, true)).ToList();
        var classes = ports.GroupBy(p => Key(p, false)).ToList();
        var wanted = own.Where(g => g.Any(p => p.Ds3Id == 10180000)).Select(g => g.Key)
            .Concat(classes.OrderByDescending(g => g.Count()).Select(g => g.Key))
            // Paired weapons next (AbsorpPort marked them isDualBlade): their art section holds their own two-handed
            // set, which their class doesn't have (the Ringed Knight Paired Greatswords two-hand with DS3 a253's moves;
            // as part of the Ultra Greatsword class moveset they two-handed like a Fume Ultra Greatsword).
            .Concat(own.Where(g => g.Key.Ds3ArtSection != 0 && g.Any(IsPairedPort)).OrderByDescending(g => g.Count()).Select(g => g.Key))
            .Concat(own.Where(g => g.Key.Ds3ArtSection != 0).OrderByDescending(g => g.Count()).Select(g => g.Key))
            .Distinct().ToList();
        // The other limit is the behaviour's animation IDs (ClipBudget): what each moveset costs as a full copy of its
        // template's category and as a lean build of its DS3 moves alone.
        var erClipMoves = new Dictionary<int, HashSet<int>>();
        foreach (var clip in selectors.Where(IsWeaponSelector).SelectMany(s => s.m_generators.OfType<hkbClipGenerator>()))
            if (AnimName().Match(clip.m_animationName ?? "") is { Success: true } m)
            {
                int clipSection = int.Parse(m.Groups[1].Value);
                if (!erClipMoves.TryGetValue(clipSection, out var clipIds))
                    erClipMoves[clipSection] = clipIds = [];
                clipIds.Add(int.Parse(m.Groups[2].Value));
            }
        var erTaeMoves = new Dictionary<int, HashSet<int>>();
        HashSet<int> ErTaeMoves(int section) => erTaeMoves.TryGetValue(section, out var known) ? known
            : erTaeMoves[section] = BinderLeaf(erMain, $"a{section:D2}.tae") is { } f ? TAE.Read(f.Bytes).Animations.Select(a => (int)a.ID).ToHashSet() : [];
        var ds3TaeMoves = new Dictionary<int, HashSet<int>>();
        bool Ds3Has(int section, int id) => section > 0 && (ds3TaeMoves.TryGetValue(section, out var known) ? known
            : ds3TaeMoves[section] = Ds3Tae(section)?.Animations.Select(a => (int)a.ID).ToHashSet() ?? []).Contains(id);
        var pairedKeys = own.Concat(classes).Where(g => g.Any(IsPairedPort)).Select(g => g.Key).ToHashSet();
        ClipBudget.Want Cost((int Ds3Section, int Ds3ArtSection, int TemplateSection) key)
        {
            var clipMoves = erClipMoves.GetValueOrDefault(key.TemplateSection) ?? [];
            bool paired = pairedKeys.Contains(key);
            bool Has(int id) => Ds3Has(key.Ds3ArtSection, id) || Ds3Has(key.Ds3Section, id);
            int lean = clipMoves.Count(erId => ErTaeMoves(key.TemplateSection).Contains(erId) && erToDs3.TryGetValue(erId, out var ds3Id)
                && (Has(ds3Id) || paired && erId is >= 32000 and < 33000 && ds3Id is >= 34000 and < 35000 && Has(ds3Id - 1000)));
            return new(clipMoves.Count, lean);
        }
        int clipIdsFree = Math.Max(0, ClipBudget.Limit - nextInternalId + 1 - ClipBudget.ArtReserve - (SpellPort.Planned.Count > 0 ? ClipBudget.SpellReserve : 0) - Enemies.ThrowVictims.Reserve);
        // A class's moveset is only built for weapons that don't get their own; an own moveset left out sends its
        // weapons to their class's, which may then need building, so this repeats until nothing more is left out.
        var modes = new Dictionary<(int Ds3Section, int Ds3ArtSection, int TemplateSection), ClipBudget.Mode>();
        var leftOut = new HashSet<(int Ds3Section, int Ds3ArtSection, int TemplateSection)>();
        while (true)
        {
            var needed = wanted.Where(k => !leftOut.Contains(k) && (k.Ds3ArtSection != 0
                    || ports.Any(p => Key(p, false) == k && (Key(p, true).Ds3ArtSection == 0 || leftOut.Contains(Key(p, true))))))
                .ToList();
            var fit = needed.Take(freeSections.Count).ToList();
            var plan = ClipBudget.Plan(fit.Select(Cost).ToList(), clipIdsFree);
            modes = fit.Select((k, n) => (k, plan[n])).ToDictionary(x => x.k, x => x.Item2);
            var drops = needed.Where(k => k.Ds3ArtSection != 0 && modes.GetValueOrDefault(k) == ClipBudget.Mode.None).ToList();
            if (drops.Count == 0)
                break;
            leftOut.UnionWith(drops);
        }
        var order = modes.Where(m => m.Value != ClipBudget.Mode.None).Select(m => m.Key).ToHashSet();
        Console.WriteLine($"moveset: behaviour animation IDs: Elden Ring's reach {nextInternalId - 1} of {ClipBudget.Limit}, {ClipBudget.ArtReserve} kept for arts, {clipIdsFree} for movesets; " +
                          $"{modes.Count(m => m.Value == ClipBudget.Mode.Full)} movesets as full copies ({modes.Where(m => m.Value == ClipBudget.Mode.Full).Sum(m => Cost(m.Key).Full)} IDs), " +
                          $"{modes.Count(m => m.Value == ClipBudget.Mode.Lean)} lean ({modes.Where(m => m.Value == ClipBudget.Mode.Lean).Sum(m => Cost(m.Key).Lean)} IDs)" +
                          $"; {freeSections.Count} free motion categories, {freeSections.Count(n => n > byte.MaxValue)} of them above 255");
        foreach (var g in own.Where(g => g.Key.Ds3ArtSection != 0 && g.Any(IsPairedPort)))
            Console.WriteLine($"moveset: paired {string.Join(", ", g.Select(p => p.Name))}: own DS3 moveset {g.Key.Ds3Section}/{g.Key.Ds3ArtSection} " +
                              (order.Contains(g.Key) ? "built" : "did not fit, class moveset used"));
        var groups = ports.GroupBy(p => order.Contains(Key(p, true)) ? Key(p, true) : Key(p, false))
            .OrderByDescending(g => g.Any(p => p.Ds3Id == 10180000)).ThenByDescending(g => g.Count()).ToList();
        // DS3's effects: every effect the DS3 sections of these movesets spawn is converted under a new ID first.
        var effectsTime = Timing.Stage("effects");
        var ds3EffectFiles = FxrPort.Ds3Index(ds3Archives);
        var effectEvents = EffectEvents.Find(ds3Main, erMain, ds3EffectFiles);
        var artVariants = ArtVariants(ds3Main, Ds3Tae, ds3Weapons);
        var artSections = ArtSections(ports, ds3Weapons, artVariants).ToList();
        var ds3SectionEvents = groups.Where(g => order.Contains(g.Key)).SelectMany(g => new[] { g.Key.Ds3Section, g.Key.Ds3ArtSection })
            .Concat(artSections).Distinct().Where(s => s > 0).Select(Ds3Tae).Where(t => t is not null).SelectMany(t => t!.Animations.SelectMany(a => a.Events)).ToList();
        // DS3's spells (SpellPort): their cast animations' events and their params' effects are converted with the rest.
        var spells = SpellPort.Planned;
        ds3SectionEvents.AddRange(SpellCastEvents(ds3Main, Ds3Tae, spells));
        // The player's side of DS3's grabs (ThrowVictims): what is held, dies, struggles and gets free, with their effects.
        var throwMoves = VictimMoves(ds3Archives, ds3);
        ds3SectionEvents.AddRange(VictimEvents(Ds3Tae, throwMoves));
        var weaponSounds = WeaponSounds.Find(ports.Select(p => ds3Weapons[p.Ds3Id]!), Ds3Tae);
        Console.WriteLine(weaponSounds);
        var wantedEffects = effectEvents.Ids(ds3SectionEvents).ToHashSet();
        // The effects that aren't in a move's own effect events: what the weapons' SpEffects look like (worn, on hit,
        // cast by a move or a behaviour) and what their bullets show. These rows are ported as the moves convert, after
        // the effects, so DS3's params are followed here first to know which effects to convert.
        var effectRefs = new Ds3EffectRefs(ds3);
        var weaponRefs = effectRefs.Fresh();
        foreach (var p in ports)
            weaponRefs.AddWeapon(ds3Weapons[p.Ds3Id]!);
        foreach (var id in TaeSpEffects(ds3SectionEvents))
            weaponRefs.AddSpEffect(id);
        // What a charged stance wears while held (DS3's hks puts these on, not a move: HksCharges).
        if (artVariants.Count > 0)
            foreach (var id in HksCharges.Values.SelectMany(c => c.SpEffects))
                weaponRefs.AddSpEffect(id);
        SpellPort.AddRefs(weaponRefs, ds3, spells);
        wantedEffects.UnionWith(SpellPort.CastEffects(ds3, spells));
        if (spEffects?.Visuals is not null)
            wantedEffects.UnionWith(weaponRefs.VisualFxr);
        if (bullets is not null)
            wantedEffects.UnionWith(weaponRefs.BulletFxr);
        wantedEffects.UnionWith(weaponRefs.ResidentFxr);
        // The streak behind the blade, plain and in every buff's colour: any buff can be put on any weapon.
        wantedEffects.UnionWith(SwingTrails.InEveryColour(weaponRefs.TrailFxr, ds3EffectFiles.Has));
        // What the other ported items (goods, rings, armour, spells: ItemPorts) show.
        if (items is not null)
            wantedEffects.UnionWith(items.WantedEffects);
        Console.WriteLine($"effects: {wantedEffects.Count} DS3 effects wanted: move events, {weaponRefs.VisualFxr.Count} shown by {weaponRefs.SpEffects.Count} SpEffects" +
                          $"{(spEffects?.Visuals is null ? " (visuals off)" : "")}, {weaponRefs.BulletFxr.Count} by {weaponRefs.Bullets.Count} bullets{(bullets is null ? " (bullets off)" : "")}, " +
                          $"{weaponRefs.ResidentFxr.Count} on weapon models, {weaponRefs.TrailFxr.Count} swing trails");
        // DS3's map effects (Firelink's candles, fog, light shafts): port-maps places them as SFX regions once they
        // are converted here, into the same common binder (MapSfx).
        Maps.MapSfx.ClearTable(ctx);
        var mapEffects = new SortedSet<int>();
        try
        {
            var notes = new List<string>();
            mapEffects = Maps.MapSfx.Wanted(ds3Archives, Maps.MapSlots.All, notes);
            // The effects the maps' scripts spawn by ID ("Spawn Oneshot SFX", "Create Object-following SFX"):
            // the events step points them at their converted IDs (EventPort.Kind.Sfx, Ds3Ids).
            try
            {
                var (scriptEffects, shown) = Maps.MapEvents.ScriptPictures(ctx, ds3Archives, ds3, Maps.MapSlots.All.Where(s => !s.Probe).ToList());
                mapEffects.UnionWith(scriptEffects);
                notes.Add($"map effects: the scripts spawn {scriptEffects.Count} effects by ID");
                // And what shows of the SpEffects they give and of the shots they fire (traps).
                mapEffects.UnionWith(shown);
                notes.Add($"map effects: {shown.Count} more shown by what the scripts put on characters and by the shots of traps");
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                notes.Add($"map effects: the scripts' effects not read ({e.GetType().Name}: {e.Message}); they keep DS3's IDs");
            }
            // The effects DS3 objects carry on their own dummy polys (Firelink's candle flames: ObjectSfx).
            try
            {
                if (ds3.Get(Maps.ObjectSfx.Ds3ParamName) is { } modelSfx)
                    mapEffects.UnionWith(Maps.ObjectSfx.Wanted(ds3Archives, modelSfx, Maps.MapSlots.All, notes));
                else
                    notes.Add($"object effects: DS3 has no {Maps.ObjectSfx.Ds3ParamName}; objects get no DS3 effects");
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                notes.Add($"object effects: not read ({e.GetType().Name}: {e.Message}); objects get no DS3 effects");
            }
            // The dust of a breaking object and the flames of a burning one (ObjectActs).
            try
            {
                var breaking = Maps.ObjectActs.WantedEffects(ds3.Get(Maps.ObjectActs.Ds3ParamName) ?? throw new InvalidDataException($"DS3 has no {Maps.ObjectActs.Ds3ParamName}"));
                mapEffects.UnionWith(breaking);
                notes.Add($"object behaviour: DS3's objects break and burn with {breaking.Count} effects");
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                notes.Add($"object behaviour: DS3's effects not read ({e.GetType().Name}: {e.Message}); objects break with Elden Ring's dust and burn without flames");
            }
            // The effects DS3 objects play from their animations (a bonfire's fire, a door's dust: ObjectAnims).
            try { mapEffects.UnionWith(Maps.ObjectAnims.WantedEffects(ds3Archives, Maps.MapSlots.All, notes)); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                notes.Add($"object animation effects: not read ({e.GetType().Name}: {e.Message}); moving objects play no effects");
            }
            mapEffects.UnionWith(Maps.Bonfires.OwnEffects);
            // The effects the maps' cutscenes play (boss intros): pointed at their converted copies by the cutscene port.
            try { mapEffects.UnionWith(Maps.CutscenePort.WantedEffects(ds3Archives, Maps.MapSlots.All, notes)); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                notes.Add($"cutscene effects: not read ({e.GetType().Name}: {e.Message}); cutscenes get no DS3 effects");
            }
            notes.ForEach(Console.WriteLine);
            wantedEffects.UnionWith(mapEffects);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"map effects: DS3 map files not read ({e.GetType().Name}: {e.Message}); the maps get no DS3 effects");
        }
        // What flies off DS3's enemies when they are hit.
        var (ds3Npc, ds3HitMaterials, ds3HitEffects) = (ds3.Get("NpcParam"), ds3.Get("HitEffectSfxConceptParam"), ds3.Get("HitEffectSfxParam"));
        wantedEffects.UnionWith(HitEffectPort.Wanted(ds3Npc, ds3HitMaterials, ds3HitEffects));
        // What the program plays by itself: a dead enemy's souls flying to the player.
        wantedEffects.UnionWith(ProgramEffects.Wanted);
        FxrPort.Result effects;
        try { effects = FxrPort.Apply(ctx, erArchives, ds3EffectFiles, wantedEffects, VfxPort.Sized(ds3.Get("SpEffectVfxParam"))); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Moves keep Elden Ring's effect events.
            Console.WriteLine($"effects: failed, moves keep Elden Ring effects ({e.GetType().Name}: {e.Message})");
            effects = new FxrPort.Result();
        }
        Console.WriteLine(HitEffectPort.AddRows(er.Get("HitEffectSfxConceptParam"), er.Get("HitEffectSfxParam"), ds3Npc, ds3HitMaterials, ds3HitEffects, effects.Effects));
        var (wetLook, wetLog) = WetLook.AddRows(er.Get("WetAspectParam"), ds3.Get("WetAspectParam"));
        Console.WriteLine(wetLog);
        var (falls, fallLog) = FallCurves.AddRows(er.Get(FallCurves.Table), ds3.Get(FallCurves.Table));
        Console.WriteLine(fallLog);
        Console.WriteLine(ProgramEffects.Write(ctx.ModPath(ProgramEffects.FileName), effects.Effects, wetLook, falls));
        if (mapEffects.Count > 0)
            try { Console.WriteLine(Maps.MapSfx.WriteTable(ctx, mapEffects, effects)); }
            catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"map effects: table not written ({e.Message}); the maps get no DS3 effects"); }
        // The visual rows ported so far (the weapons' worn and on-hit effects) and every one ported from here on get
        // their converted effects.
        spEffects?.BindVisuals(effects);
        bullets?.Bind(effects);
        foreach (var converted in items?.EffectsConverted ?? [])
            try { converted(effects); }
            catch (Exception e) when (e is not OutOfMemoryException) { Console.WriteLine($"items: effects not bound ({e.GetType().Name}: {e.Message})"); }
        // The effects a DS3 weapon plays on its own model while held (the Dancer's Enchanted Swords' fire and dark, the
        // Demon's Scar's flame blade), on the same dummy polys of the ported model.
        pointWeapons.Add(() => Console.WriteLine($"effects: {ResidentEffects(ports, ds3Weapons, erWeapons, effects)} weapons play DS3 effects on their model"));
        pointWeapons.Add(() => Console.WriteLine(SwingTrails.PortWeapons(ports, ds3Weapons, erWeapons, effects)));
        effectsTime.Dispose();

        // DS3's sounds, the same way: every character and effect sound the sections play, under new IDs.
        var soundsTime = Timing.Stage("sounds");
        var erMainEvents = erMain.Files.Where(f => f.Name.EndsWith(".tae", StringComparison.OrdinalIgnoreCase))
            .SelectMany(f => { try { return TAE.Read(f.Bytes).Animations.SelectMany(a => a.Events).ToList(); } catch (Exception) { return []; } }).ToList();
        var soundSample = erMainEvents.Where(e => e.Type == 128).Select(e => e.GetParameterBytes(false))
            .GroupBy(Convert.ToHexString).MaxBy(g => g.Count())?.First();
        var templateSounds = erMainEvents.Select(SoundPort.Sound).Where(s => s is { Kind: 1 }).GroupBy(s => s!.Value.Id)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).Take(50).ToList();
        PlayerEffectGroups = erMainEvents.Where(e => e.Group is not null).GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!);
        _effectGroupsAdded = 0;
        if (bullets is not null)
            ErBulletLengths = erMainEvents.Where(e => e.Type == BulletEvent).Select(e => e.GetParameterBytes(false).Length).ToHashSet();
        Console.WriteLine($"bullets: Elden Ring bullet event lengths {string.Join(" ", ErBulletLengths.Order())}, DS3's in these movesets " +
                          string.Join(" ", ds3SectionEvents.Where(e => e.Type == BulletEvent).GroupBy(e => e.GetParameterBytes(false).Length).OrderBy(g => g.Key).Select(g => $"{g.Key}x{g.Count()}")));
        SoundPort.Result sounds;
        try
        {
            sounds = soundSample is null ? new SoundPort.Result()
                : SoundPort.Apply(ctx, erArchives, ds3Archives, ds3SectionEvents.Select(SoundPort.Sound).OfType<(int, int)>()
                    .Concat(weaponSounds.Wanted)
                    .Concat(effects.Sounds.Select(id => (5, id))), templateSounds, effects.UnheldSounds, // 5: s-sounds, the ones effects play
                        spEffects?.Visuals?.SoundIds,
                        weaponSounds.Handling(erMainEvents, id => Convert.ToInt32(erWeapons[ports.First(p => p.Ds3Id == id).NewId!.Value]!["wepSeIdOffset"].Value)));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Moves keep Elden Ring's sounds.
            Console.WriteLine($"sounds: failed, moves keep Elden Ring sounds ({e.GetType().Name}: {e.Message})");
            sounds = new SoundPort.Result();
        }
        soundsTime.Dispose();
        // The most common Elden Ring character swing sound (129, kind 1): the layout for ported sounds in moves whose
        // template has no 129 of its own (128 isn't used for them: see SoundEvents).
        var swingSample = erMainEvents.Where(e => e.Type == 129 && SoundPort.Sound(e) is { Kind: 1 }).Select(e => e.GetParameterBytes(false))
            .Where(b => b.Length >= 32).GroupBy(Convert.ToHexString).MaxBy(g => g.Count())?.First();
        var soundPort = new SoundEvents(sounds, soundSample, swingSample) { Ground = MoveGround.Read(erMainEvents, ds3Archives, ds3Skeleton), OfWeapons = weaponSounds };

        int portedGroups = 0, skippedGroups = 0, clipFixes = 0;
        var timing = new List<string> { "section\tweapons\tmove\tDS3 animation\tDS3 length\tElden Ring length\tDS3 last hit\tDS3 first exit\tported first exit\twindows held back\tanchors" };
        int? timeActVariable = null;
        Console.WriteLine($"moveset: {ports.Count} weapons in {own.Count} DS3 movesets ({classes.Count} by class alone), " +
                          $"{freeSections.Count} free motion categories; {groups.Count(g => order.Contains(g.Key))} to build");

        // Weapons whose own moveset found no free category are built as their class. That is said here, for every
        // weapon (it used to be printed for paired weapons only, so a missing own move had no trace in the log).
        var unfit = ports.Where(p => Key(p, true).Ds3ArtSection != 0 && !order.Contains(Key(p, true))).ToList();
        if (unfit.Count > 0)
            Console.WriteLine($"moveset: {unfit.Count} weapons' own DS3 moves did not fit a free motion category and use their class's moveset: " +
                              string.Join(", ", unfit.Select(p => $"{p.Name} (a{Key(p, true).Ds3ArtSection})")));
        // Their projectiles are kept all the same, see WithOwnBullets below.
        var freeJudges = new Queue<int>(attackPort.FreeJudges());
        // DS3's attack numbers that mean another attack in Elden Ring's own moves (AttackNumbers).
        AttackNumbers.Moved = attackPort.Moved = AttackNumbers.Plan(WeaponMoves(erMain), WeaponMoves(ds3Main), erToDs3, attackPort.Ds3Numbers(), freeJudges, out var clashing);
        Console.WriteLine($"moveset: {AttackNumbers.Moved.Count} DS3 attack numbers mean something else in Elden Ring's own moves and got new ones " +
                          $"({string.Join(" ", AttackNumbers.Moved.Select(m => $"{m.Key}->{m.Value}"))}), {freeJudges.Count} still free" +
                          (clashing.Count > 0 ? $"; FAIL: no number left for {string.Join(" ", clashing)}, so Elden Ring's moves with these numbers hit with DS3's rows" : ""));
        var spareJudges = bullets is not null ? freeJudges : [];
        var borrowed = new Dictionary<(int Art, int Judge), int>();
        int borrowedEvents = 0, borrowedRows = 0;

        // Each animation binder holds a limited number of files (ClipBudget.AnimFileLimit); the files spread over
        // c0000_a9x and the base game's other player binders (PlayerAnimBinders). Movesets keep their own converted
        // files while there is room in any of them; after that a move whose DS3 animation an earlier moveset already
        // converted on the same Elden Ring template plays that file (the TAE entry keeps its own events and names the
        // other animation as its file, as Elden Ring's own sections do: Standard header, ImportsHKX).
        var convertedFiles = new Dictionary<(string Ds3File, string Template), (string Name, int AnimId, float ErDuration)>();
        // The same DS3 animation converted on another Elden Ring template: the motion is DS3's either way (the
        // template gives the file its layout and the pose of bones DS3 doesn't animate), used when the exact one isn't there.
        var convertedAnyTemplate = new Dictionary<string, (string Name, int AnimId, float ErDuration)>(StringComparer.OrdinalIgnoreCase);
        int sharedMovesets = 0, sharedMoves = 0;

        // A weapon whose moveset is skipped (no free motion category, or no room left in the animation binder) keeps its
        // template's motion category, but its DS3 weapon art is still ported from its own DS3 section, and that art's
        // moves ask for DS3's behaviour judges. Up to 1.0.44x such a weapon also kept its template's behaviour
        // variation, so the art's hits found Elden Ring's rows for those judges and its projectiles found none: the
        // Ringed Knight Paired Greatswords' Ember slam lost its explosion (judges 702/703 fire bullets in DS3) once the
        // binder filled up and 20 movesets were skipped (Crow Quills, Dancer's Enchanted Swords, Valorheart ...). The
        // weapon now gets its DS3 variation all the same (DS3's rows over the template's, as every built moveset's
        // Elden Ring moves already have).
        var attacksOnly = new List<string>();
        void KeepDs3Attacks(IEnumerable<WeaponPlan> skipped)
        {
            foreach (var plan in skipped)
            {
                if (plan.NewId is not { } newId || ds3Weapons[plan.Ds3Id] is not { } ds3Row || erWeapons[newId] is not { } erRow)
                    continue;
                int ds3Variation = Convert.ToInt32(ds3Row["behaviorVariationId"].Value);
                int templateVariation = Convert.ToInt32(erRow["behaviorVariationId"].Value);
                if (ds3Variation <= 0)
                    continue;
                pointWeapons.Add(() =>
                {
                    int variation = attackPort.PortVariation(ds3Variation, templateVariation);
                    if (variation <= 0)
                        return;
                    foreach (var row in erWeapons.Rows.Where(r => r.ID >= newId && r.ID < newId + 10000))
                        row["behaviorVariationId"].Value = Convert.ChangeType(variation, row["behaviorVariationId"].Value!.GetType());
                    attacksOnly.Add(plan.Name);
                });
            }
        }

        foreach (var group in groups)
        {
            var (ds3Section, ds3ArtSection, templateSection) = group.Key;
            // A class moveset shared with weapons whose own section did not fit: those sections.
            var unfitArts = ds3ArtSection == 0 ? group.Select(p => Key(p, true).Ds3ArtSection).Where(a => a != 0).Distinct().ToList() : [];
            // The projectile a weapon's own section fires from a move that plays the class's animation (the Moonlight
            // Greatsword's a158 replays the greatsword heavies a025_030320 ... with the wave's bullet event added) is
            // added to the class move. It gets a behaviour judge no weapon in either game uses, and only the weapons
            // of that section get a row for it (AliasJudge), so the other weapons sharing the moveset fire nothing.
            Ds3Move WithOwnBullets(Ds3Move source, int ds3Id)
            {
                List<TAE.Event>? added = null;
                string file = source.HkxName;
                foreach (var art in unfitArts)
                {
                    if (FindDs3([(art, Ds3Tae(art))], ds3Main, ds3Id) is not { } own
                        || !string.Equals(own.HkxName, file, StringComparison.OrdinalIgnoreCase))
                        continue;
                    foreach (var e in own.Events.Where(e => e.Type == BulletEvent))
                    {
                        var bytes = e.GetParameterBytes(false);
                        if (bytes.Length < 12)
                            continue;
                        int judge = BitConverter.ToInt32(bytes, 8);
                        if (source.Events.Any(c => c.Type == BulletEvent && c.GetParameterBytes(false) is { Length: >= 12 } cb && BitConverter.ToInt32(cb, 8) == judge))
                            continue;
                        if (!borrowed.TryGetValue((art, judge), out var alias))
                        {
                            if (spareJudges.Count == 0)
                                continue;
                            alias = borrowed[(art, judge)] = spareJudges.Dequeue();
                        }
                        var copy = (byte[])bytes.Clone();
                        BitConverter.GetBytes(alias).CopyTo(copy, 8);
                        (added ??= []).Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, copy, false));
                        borrowedEvents++;
                    }
                }
                return added is null ? source : source with { Events = [.. source.Events, .. added] };
            }
            var groupName = string.Join(", ", group.Select(p => p.Name).Take(3)) + (group.Count() > 3 ? $" +{group.Count() - 3}" : "");
            if (!order.Contains(group.Key) || freeSections.Count == 0)
            {
                Console.WriteLine($"moveset: skipped {groupName}: no free motion category left");
                skippedGroups++;
                KeepDs3Attacks(group);
                continue;
            }
            // Taken even if the port fails below: its files may then hold part of the category.
            int section = freeSections.Dequeue();
            // A lean build holds DS3's moves only (ClipBudget): the rest play from the row's own motion category.
            bool lean = modes.GetValueOrDefault(group.Key) == ClipBudget.Mode.Lean;
            int firstClipId = nextInternalId;
            var started = DateTime.UtcNow;
            try
            {
                // 1. Start the new category as a copy of the template's TAE.
                var templateTaeFile = BinderLeaf(erMain, $"a{templateSection:D2}.tae")
                    ?? throw new FileNotFoundException($"Elden Ring has no a{templateSection:D2}.tae");
                TAE.ValidateEventBank = false;
                var templateTae = TAE.Read(templateTaeFile.Bytes);
                var tae = TAE.Read(templateTaeFile.Bytes);
                tae.ID = 2000 + section;
                var erEventLengths = EventLengths(templateTae.Animations.SelectMany(a => a.Events));
                // An event group of each type anywhere in the template's TAE, for DS3 events whose type this move's
                // Elden Ring template doesn't use (they were dropped: e.g. a DS3 move with an extra effect or model event).
                var templateGroups = templateTae.Animations.SelectMany(a => a.Events).Where(e => e.Group is not null)
                    .GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!);
                var ds3Taes = new[] { ds3ArtSection, ds3Section }.Where(s => s > 0)
                    .Select(s => (Section: s, Tae: BinderLeaf(ds3Main, $"a{s:D2}.tae") is { } f ? TAE.Read(f.Bytes) : null))
                    .Where(t => t.Tae is not null).ToList();

                int converted = 0, copied = 0, dualMoves = 0, namedFileMoves = 0;
                var missingFiles = new List<string>();
                // A paired weapon's two-handed attacks are DS3's dual-wield set (033xxx), not its 034xxx two-handed
                // set: in DS3 a paired weapon two-hands into its L1 dual attacks; Elden Ring plays them through the
                // ordinary two-handed selectors (032xxx).
                bool pairedGroup = group.Any(IsPairedPort);
                // Each converted move's stretch onto the DS3 timeline, for its behaviour clips below.
                var stretches = new Dictionary<int, MoveTiming.Stretch>();
                // Elden Ring's own imports show the ID scheme (section * 1,000,000 + ID) and the unknown field.
                var imports = tae.Animations.Select(a => (Anim: a, Import: a.MiniHeader as TAE.Animation.AnimMiniHeader.ImportOtherAnim))
                    .Where(x => x.Import is not null).ToList();
                int importUnknown = imports.FirstOrDefault().Import?.Unknown ?? -1;
                foreach (var (a, imp) in imports.Take(1))
                    Console.WriteLine($"moveset: template import example: a{templateSection:D3}_{a.ID:D6} imports {imp!.ImportFromAnimID} (file {a.AnimFileName}, unknown {imp.Unknown})");
                // First pass, in order: find each move's DS3 source and Elden Ring template (lookups fill shared caches).
                var anims = tae.Animations.ToList();
                var jobs = new (Ds3Move? Source, byte[]? Ds3Bytes, ErAnim? Template)[anims.Count];
                var templateNames = new string?[anims.Count];
                var sharedFiles = new (string Name, int AnimId, float ErDuration)?[anims.Count];
                for (int i = 0; i < anims.Count; i++)
                {
                    var erId = (int)anims[i].ID;
                    var source = erToDs3.TryGetValue(erId, out var ds3Id) ? FindDs3(ds3Taes!, ds3Main, ds3Id) : null;
                    if (pairedGroup && erId is >= 32000 and < 33000 && ds3Id is >= 34000 and < 35000
                        && FindDs3(ds3Taes!, ds3Main, ds3Id - 1000) is { } dual)
                    {
                        source = dual;
                        ds3Id -= 1000;
                        dualMoves++;
                    }
                    if (source is not null && unfitArts.Count > 0 && spareJudges.Count + borrowed.Count > 0)
                        source = WithOwnBullets(source, ds3Id);
                    var ds3File = source is { } found ? ds3Hkx.Read(found.HkxName) : null;
                    // A DS3 entry that plays another entry's file (its header names it: the Moonlight Greatsword's
                    // a158_030320 plays a025_030320 with the wave added, Smough's a070_030020 plays 030010's motion)
                    // has no file under its own name. Up to 1.0.385 such a move kept Elden Ring's animation and lost
                    // its DS3 events (the wave, Smough's third and fourth R1); the weapon arts already looked for the
                    // named file.
                    if (ds3File is null && source is { FileName: { } named } && !string.Equals(named, source.HkxName, StringComparison.OrdinalIgnoreCase)
                        && ds3Hkx.Read(named) is { } namedBytes)
                    {
                        ds3File = namedBytes;
                        source = source with { HkxName = named };
                        namedFileMoves++;
                    }
                    else if (source is not null && ds3File is null)
                        missingFiles.Add(source.HkxName);
                    if (group.Any(p => p.Ds3Id == 10180000) && erToDs3.ContainsKey(erId))
                        Console.WriteLine($"moveset: Friede's {erId} <- DS3 {ds3Id}: " +
                                          (source is null ? "not in its DS3 sections" : ds3File is null ? $"{source.HkxName} NOT FOUND" : $"{source.HkxName}, {source.Events.Count} events"));
                    ErAnim? template = null;
                    if (source is not null && ds3File is not null)
                    {
                        var ownTemplate = ErAnimFile(erArchives, $"a{templateSection:D3}_{erId:D6}");
                        template = ownTemplate ?? ErAnimFile(erArchives, "a000_000000")!;
                        templateNames[i] = ownTemplate is null ? "a000_000000" : $"a{templateSection:D3}_{erId:D6}";
                    }
                    jobs[i] = (source, ds3File, template);
                }
                // Room for a file of its own per DS3 move? Otherwise the moves another moveset already converted
                // play that moveset's file.
                int ownFiles = jobs.Count(j => j is { Source: not null, Ds3Bytes: not null });
                int movesShared = 0;
                if (!animFiles.Room(ownFiles, ClipBudget.ArtFileReserve))
                    for (int i = 0; i < anims.Count; i++)
                        if (jobs[i] is { Source: { } src, Ds3Bytes: not null }
                            && (convertedFiles.TryGetValue((src.HkxName, templateNames[i]!), out var done) || convertedAnyTemplate.TryGetValue(src.HkxName, out done)))
                        {
                            sharedFiles[i] = done;
                            jobs[i].Template = null; // no conversion
                            movesShared++;
                        }
                if (!animFiles.Room(ownFiles - movesShared, ClipBudget.ArtFileReserve))
                    throw new InvalidOperationException($"the player's animation binders have no room for its {ownFiles - movesShared} animations " +
                                                        $"({animFiles.Added} added of {animFiles.Capacity} in c0000_a9x and {animFiles.OverflowNames}, {ClipBudget.ArtFileReserve} kept for the weapon arts)");
                // Second pass: the animation conversions, on every core. A failure is kept and thrown in order below,
                // so a bad animation skips this moveset exactly as it did when the conversions ran one by one.
                var convertedHkx = new (byte[]? Hkx, float ErDuration, Exception? Error)[anims.Count];
                Parallel.For(0, anims.Count, Parallelism.Options, i =>
                {
                    if (jobs[i] is { Source: { } move, Ds3Bytes: { } file })
                        soundPort.Ground?.Falls(move.HkxName, file);
                    if (jobs[i] is not { Ds3Bytes: { } bytes, Template: { } template })
                        return;
                    try
                    {
                        var (converted, _, erDuration) = AnimPort.ConvertTimed(bytes, ds3Skeleton, erSkeleton, template.Bytes, template.Compendium, true);
                        convertedHkx[i] = (converted, erDuration, null);
                    }
                    catch (Exception e)
                    {
                        convertedHkx[i] = (null, 0, e);
                    }
                });

                for (int i = 0; i < anims.Count; i++)
                {
                    var anim = anims[i];
                    var erId = (int)anim.ID;
                    var templateName = $"a{templateSection:D3}_{erId:D6}";
                    var newName = $"a{section:D3}_{erId:D6}";
                    if (anim.AnimFileName is { } fileName)
                        anim.AnimFileName = fileName.Replace(templateName, newName, StringComparison.OrdinalIgnoreCase);

                    if (jobs[i] is { Source: { } s, Ds3Bytes: { } ds3Bytes })
                    {
                        _templateReferences += TaeReferences.TakeEvents(anim, templateSection, erMain) ? 1 : 0;
                        float erDuration;
                        if (sharedFiles[i] is { } shared)
                        {
                            anim.MiniHeader = new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = shared.AnimId };
                            anim.AnimFileName = shared.Name + ".hkt";
                            erDuration = shared.ErDuration;
                        }
                        else
                        {
                            if (convertedHkx[i].Error is { } error)
                                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
                            var hkx = convertedHkx[i].Hkx
                                      ?? throw new InvalidDataException($"no Elden Ring animation to use as the template for {newName}");
                            AddFile(erAnims, newName + ".hkx", hkx);
                            anim.MiniHeader = new TAE.Animation.AnimMiniHeader.Standard();
                            anim.AnimFileName = newName + ".hkt";
                            erDuration = convertedHkx[i].ErDuration;
                            convertedFiles.TryAdd((s.HkxName, templateNames[i]!), (newName, section * 1_000_000 + erId, erDuration));
                            convertedAnyTemplate.TryAdd(s.HkxName, (newName, section * 1_000_000 + erId, erDuration));
                        }
                        float ds3Duration = AnimPort.Duration(ds3Bytes);
                        anim.Events = MergeEvents(s.Events, anim, templateGroups, erEventLengths, effectEvents, effects, soundPort, ds3Duration, out var stretch,
                            soundPort.Ground?.Falls(s.HkxName, ds3Bytes));
                        stretches[erId] = stretch;
                        WeaponAnimPort.Play(section, erId, s.Number, s.HkxName);
                        timing.Add(TimingLine(section, groupName, erId, s, ds3Duration, erDuration, stretch));
                        converted++;
                    }
                    else if (lean)
                        continue;
                    else if (anim.MiniHeader is TAE.Animation.AnimMiniHeader.Standard)
                    {
                        // Elden Ring's own move: import the template's animation (motion and events), as Elden
                        // Ring's own categories do, instead of a copy. 4,087 copies made the binder 4 times vanilla.
                        // Also when the template entry has no file of its own (it plays another section's file, or
                        // none): kept as it was, the copy pointed at a file in the ported section that nothing adds
                        // (validate: 3,247 "plays its own animation" / "plays the file of" errors in 1.0.792).
                        anim.MiniHeader = new TAE.Animation.AnimMiniHeader.ImportOtherAnim
                        {
                            ImportFromAnimID = templateSection * 1_000_000 + erId,
                            Unknown = importUnknown,
                        };
                        anim.AnimFileName = templateName + ".hkt";
                        copied++;
                    }
                }
                if (movesShared > 0)
                {
                    sharedMovesets++;
                    sharedMoves += movesShared;
                }
                if (lean)
                {
                    if (converted == 0)
                        throw new InvalidDataException("none of its DS3 moves pairs with a move of the Elden Ring template");
                    tae.Animations.RemoveAll(a => !stretches.ContainsKey((int)a.ID));
                }
                AddFile(erMain, $"a{section}.tae", tae.Write(), templateTaeFile);

                // 2. Register the category in every weapon selector: a clip per move, copied from the template's
                // (a lean build: per DS3 move).
                timeActVariable ??= graph.OfType<hkbBehaviorGraphStringData>().Select(d => d.m_variableNames.IndexOf("TimeActEditor_10"))
                    .FirstOrDefault(i => i >= 0, -1);
                int registered = 0;
                var internalIds = new Dictionary<string, short>();
                foreach (var selector in selectors.Where(IsWeaponSelector))
                {
                    foreach (var clip in selector.m_generators.OfType<hkbClipGenerator>().ToList())
                    {
                        var m = AnimName().Match(clip.m_animationName ?? "");
                        if (!m.Success || int.Parse(m.Groups[1].Value) != templateSection)
                            continue;
                        if (lean && !stretches.ContainsKey(int.Parse(m.Groups[2].Value)))
                            continue;
                        var name = $"a{section:D3}_{m.Groups[2].Value}";
                        if (!internalIds.TryGetValue(name, out var internalId))
                            internalIds[name] = internalId = checked((short)nextInternalId++);
                        var copy = HavokGraph.ShallowCopy(clip);
                        copy.m_animationName = name;
                        copy.m_name = clip.m_name?.Replace(clip.m_animationName!, name, StringComparison.Ordinal);
                        copy.m_animationInternalId = internalId;
                        if (stretches.TryGetValue(int.Parse(m.Groups[2].Value), out var moveStretch))
                            clipFixes += FitClip(copy, moveStretch);
                        selector.m_generators.Add(copy);
                        registered++;
                    }
                }

                ds3Moves[section] = internalIds.Keys.Select(n => int.Parse(n[^6..])).Where(stretches.ContainsKey).ToHashSet();
                Console.WriteLine($"moveset: {groupName} -> motion category {section} (from Elden Ring {templateSection}, DS3 {ds3Section}/{ds3ArtSection}): " +
                                  $"{converted} DS3 animations, " +
                                  (lean ? $"lean (every other move plays from Elden Ring's {templateSection}), " : $"{copied} kept from Elden Ring (imported), ") +
                                  (movesShared > 0 ? $"{movesShared} of them play another moveset's file, " : "") +
                                  $"{registered} behaviour clips, {nextInternalId - firstClipId} animation IDs, {animFiles.Added} files added to the binders, {(DateTime.UtcNow - started).TotalSeconds:0}s" +
                                  (pairedGroup ? $"; paired: {dualMoves} two-handed moves from DS3's dual-wield set (033xxx)" : "") +
                                  (namedFileMoves > 0 ? $"; {namedFileMoves} moves play the DS3 file their entry names" : "") +
                                  (missingFiles.Count > 0 ? $"; {missingFiles.Count} DS3 moves have no file (kept Elden Ring's): {string.Join(" ", missingFiles.Distinct().Take(6))}" : ""));
            }
            // Any failure (HKLib, a converter's NullReference or IndexOutOfRange, ...) skips this moveset only: it used
            // to escape for anything but these types, which dropped every weapon's moveset and the effects and sounds.
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // No weapon points at the partly built category.
                Console.WriteLine($"moveset: skipped {groupName}: {e.GetType().Name}: {e.Message}");
                skippedGroups++;
                KeepDs3Attacks(group);
                continue;
            }
            portedGroups++;

            // 3. Point every row of each weapon at the new category and its own DS3 attacks.
            foreach (var plan in group)
            {
                int ds3Variation = Convert.ToInt32(ds3Weapons[plan.Ds3Id]!["behaviorVariationId"].Value), newId = plan.NewId!.Value;
                int templateVariation = Convert.ToInt32(erWeapons[newId]!["behaviorVariationId"].Value);
                int ownArt = ds3ArtSection == 0 ? Key(plan, true).Ds3ArtSection : 0;
                pointWeapons.Add(() =>
                {
                    int variation = attackPort.PortVariation(ds3Variation, templateVariation);
                    foreach (var ((_, judge), alias) in borrowed.Where(b => b.Key.Art == ownArt && ownArt != 0))
                        if (attackPort.AliasJudge(variation, judge, alias))
                            borrowedRows++;
                    foreach (var row in erWeapons.Rows.Where(r => r.ID >= newId && r.ID < newId + 10000))
                    {
                        PointRow(row, section, variation);
                        if (sounds.Count > 0)
                            weaponSounds.PointRow(row, plan.Ds3Id);
                    }
                });
            }
        }

        if (attacksOnly.Count > 0)
            pointWeapons.Add(() => Console.WriteLine($"moveset: {attacksOnly.Count} weapons whose moveset was skipped keep Elden Ring's moves but their DS3 attacks " +
                                                     $"(their DS3 art's hits and projectiles): {string.Join(", ", attacksOnly)}"));
        // Params first: a failure there must not leave behaviour and animation files for weapons that don't use them.
        foreach (var point in pointWeapons)
            point();
        // DS3 weapon arts, as Ashes of War of their own (MovesetPort.Arts.cs).
        ArtResult artResult;
        using (Timing.Stage("weapon arts"))
        {
            try
            {
                artResult = PortArts(ctx, erArchives, ds3Archives, er, ds3, ports, erMain, erAnims, ds3Main, Ds3Tae, ds3Hkx, ds3Skeleton, erSkeleton,
                    selectors, ref nextInternalId, effectEvents, effects, soundPort, timing, ds3Moves);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"arts: failed, ported weapons keep Elden Ring Ashes of War ({e.GetType().Name}: {e.Message})");
                // Where it failed (a PARAM row indexed by a field name its def lacks throws this same "no matching
                // element"), so the next log names the line.
                foreach (var line in (e.StackTrace ?? "").Split('\n').Take(8))
                    Console.WriteLine("  " + line.Trim());
                artResult = new ArtResult(0, 0, [], []);
            }
        }
        Console.WriteLine($"moveset: guard windows: {_guardMoves} ported moves (movesets and arts) guard where DS3's do ({_guardWindows} windows, " +
                          $"judges {string.Join(" ", GuardJudges.Select(g => $"{g.Key}->{g.Value}"))} {Ds3PartialParry}->{AttackNumbers.Moved.GetValueOrDefault(Ds3PartialParry, Ds3PartialParry)}); {_guardUnmapped} DS3 guard windows with another judge left out");
        ArtNames = artResult.Names;
        // DS3's spells: their cast animations as Elden Ring cast types of their own, then their Magic and goods rows.
        int spellCasts = 0;
        SpellPort.Applied = false;
        if (spells.Count > 0)
            using (Timing.Stage("spells"))
            {
                var castTypes = new Dictionary<int, int>();
                try
                {
                    castTypes = PortSpellCasts(erArchives, er, spells, erMain, ds3Main, Ds3Tae, ds3Hkx, ds3Skeleton, erSkeleton, selectors, ref nextInternalId,
                        effectEvents, effects, soundPort, timing, path =>
                        {
                            // Shared with the moveset overflow (PlayerAnimBinders writes it once, with both). No
                            // binder besides c0000_a9x holding Elden Ring's casts: an overflow binder takes them.
                            path ??= animFiles.SpellBinder();
                            if (path is null)
                                return null;
                            var bnd = animFiles.OpenOther(path);
                            _spellBinderLeaf = ItemText.Leaf(path);
                            return (bnd, () => { }, path);
                        });
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    Console.WriteLine($"spells: cast animations failed, spells play Elden Ring casts ({e.GetType().Name}: {e.Message})");
                    foreach (var line in (e.StackTrace ?? "").Split('\n').Take(8))
                        Console.WriteLine("  " + line.Trim());
                    _writeSpellBinder = null;
                }
                spellCasts = castTypes.Count;
                WriteCastScript(ctx, castTypes);
                var report = SpellPort.Apply(er, ds3, spells, t => castTypes.TryGetValue(t, out var m) ? m : null, attackPort.PortBehaviorTarget,
                    id => bullets?.Port(id) ?? -1, id => spEffects?.Port(id) ?? -1, effects.Effects);
                report.Write(ctx);
                Console.WriteLine(SystemRows.Apply(er, spEffects, bullets));
                SpellPort.Applied = true;
            }
        int victimMoves = 0;
        if (throwMoves.Count > 0)
            using (Timing.Stage("grabbed player"))
                try
                {
                    victimMoves = PortVictims(erArchives, erMain, animFiles, Ds3Tae, ds3Hkx, ds3Skeleton, erSkeleton, behavior, throwMoves, ref nextInternalId, effectEvents, effects, soundPort);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    Console.WriteLine($"grabs: DS3's moves of the grabbed player failed ({e.GetType().Name}: {e.Message})");
                    foreach (var line in (e.StackTrace ?? "").Split('\n').Take(8))
                        Console.WriteLine("  " + line.Trim());
                }
        var timingReport = ctx.WorkPath("reports", "moveset-timing.tsv");
        Directory.CreateDirectory(Path.GetDirectoryName(timingReport)!);
        File.WriteAllLines(timingReport, timing);
        int moves = timing.Count - 1, held = timing.Skip(1).Count(l => l.Split('\t')[9] != "0"), early = timing.Skip(1).Count(l => l.EndsWith("\tEARLY"));
        Console.WriteLine($"moveset: timing guard on: {moves} DS3 moves, {held} had windows held back to DS3's own recovery, " +
                          $"{clipFixes} behaviour clip limits fitted, {early} still exit before DS3 does; per move: {timingReport}");
        Console.WriteLine($"moveset: animation files: {animFiles.Added} added over c0000_a9x and {animFiles.OverflowNames} (each binder takes {ClipBudget.AnimFileLimit}); " +
                          $"{sharedMovesets} movesets play {sharedMoves} moves from another moveset's file (no room for a file of their own)");
        Console.WriteLine($"moveset: {_templateReferences} moves built on an Elden Ring move that plays another one, with that one's events");
        if (_leftOut.Count > 0)
            Console.WriteLine($"moveset: DS3 events left out, by type: {string.Join(" ", _leftOut.Select(t => $"{t.Key}:{t.Value}"))}");
        Console.WriteLine($"moveset: {portedGroups} movesets ported, {skippedGroups} skipped; attacks: {attackPort.Summary}; {_taeEffectEvents} DS3 SpEffect events with ported effects, {_trailsOff} that switch the weapon's streak off, {_poiseEvents} that carry a swing through a hit, {_stateFlags} for what the player can and can't do meanwhile, {_inputFlags} for when the next input is taken, {_movementScales} that scale how far a move carries the player, {_plainTurns} stretches at DS3's plain turn speed, {_countedOnce} blows and volleys that hurt once, {_alikeAdded} moves with an event type their template never uses; " +
                          $"{wideCategories.Count} weapons on categories above 255 (mod DLL)");
        Console.WriteLine($"moveset: steps: {_footfalls} footfalls, {_floorEvents} other marks a move leaves on the floor and {_bodySounds} sounds of steps and clothes are DS3's, at its moments; {soundPort.Ground?.Summary}");
        Console.WriteLine($"sounds: {_soundsDropped} DS3 sound events left out of the moves (no ported sound for their ID)");
        Console.WriteLine($"effects: {_effectGroupsAdded} moves got an effect event group their template section has none of (DS3 effects there were dropped before)");
        if (bullets is not null)
            Console.WriteLine($"bullets: {bullets.Summary}; {_bulletEvents} DS3 bullet events copied into the moves");
        Console.WriteLine($"bullets: {borrowedEvents} projectile events of weapons built as their class were added to the class moves under {borrowed.Count} spare judges " +
                          $"({string.Join(" ", borrowed.OrderBy(b => b.Value).Select(b => $"a{b.Key.Art}:{b.Key.Judge}={b.Value}"))}), {borrowedRows} behaviour rows added for them");
        Console.WriteLine($"bullets: {attackPort.BulletBaseAttacks} bullet attacks take the weapon's attack power (percentages only in DS3)");
        if (spEffects?.Visuals is { } visualRows)
            Console.WriteLine($"effect visuals: {visualRows.Summary}");
        try
        {
            EffectCoverage.Write(ctx, ports, ds3Weapons, Ds3Tae, effectEvents, effectRefs, effects, spEffects?.Visuals is not null, bullets is not null);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Console.WriteLine($"effect coverage: report failed ({e.GetType().Name}: {e.Message})");
        }
        var table = ctx.ModPath(WideTable);
        if (wideCategories.Count > 0)
            File.WriteAllLines(table, new[] { "# weapon base row\tmotion category, read by dksign_testmenu.dll" }
                .Concat(wideCategories.Select(e => $"{e.Key}\t{e.Value}")));
        else
            File.Delete(table);
        if (portedGroups == 0 && artResult.Arts == 0 && spellCasts == 0 && victimMoves == 0)
            return;
        using var output = new MemoryStream();
        new HavokBinarySerializer().Write(behavior, output);
        behaviorFile.Bytes = output.ToArray();
        foreach (var line in animFiles.Distribute())
            Console.WriteLine("moveset: animation binder " + line);
        using (Timing.Stage("moveset files"))
        {
            // Compressed side by side: each binder is independent.
            var writes = new List<Action>
            {
                () => File.WriteAllBytes(ctx.ModPath("chr", "c0000.behbnd.dcx"), DcxPack.Compress(behbnd.Write(), behbndCompression)),
                () => File.WriteAllBytes(ctx.ModPath("chr", "c0000.anibnd.dcx"), DcxPack.Compress(erMain.Write(), erMainCompression)),
            };
            animFiles.Write(ctx, writes.Add);
            Parallel.Invoke(writes.ToArray());
        }
    }

    /// <summary>
    /// Two-handed moves the selector names didn't pair: each one-handed pair (Elden Ring 030xxx = DS3 030xxx) gives
    /// its two-handed twin, Elden Ring 032xxx = DS3 034xxx (found on Friede's scythe: DS3's two-handed R1 chain is
    /// 034000/034010/034020, Elden Ring's 032000/032010/032020). Without it two-handed swings kept the Elden Ring
    /// template's animations (the Ringed Knight Paired Greatswords two-handed like an Elden Ring greatsword). As with
    /// every pair, a weapon whose DS3 sections lack the animation keeps Elden Ring's move.
    /// </summary>
    internal static int AddTwoHanded(Dictionary<int, int> erToDs3, IReadOnlySet<int> erIds)
    {
        int added = 0;
        foreach (var (er, ds3) in erToDs3.Where(p => p.Key is >= 30000 and < 31000 && p.Value is >= 30000 and < 31000).ToList())
            if (erIds.Contains(er + 2000) && erToDs3.TryAdd(er + 2000, ds3 + 4000))
                added++;
        Console.WriteLine($"moveset: {added} two-handed moves paired through their one-handed twins (Elden Ring 032xxx = DS3 034xxx)");
        return added;
    }

    /// <summary>Points one EquipParamWeapon row at its ported section and DS3 attack variation.</summary>
    public static void PointRow(PARAM.Row row, int section, int variation)
    {
        row["spAtkcategory"].Value = Convert.ChangeType(section, row["spAtkcategory"].Value!.GetType());
        if (variation > 0)
            row["behaviorVariationId"].Value = Convert.ChangeType(variation, row["behaviorVariationId"].Value!.GetType());
        // The template's wepSeIdOffset stays: what the weapon is made of, for its sound in the hand in Elden Ring's own
        // moves (drawing it, taking it in both hands). The ported moves' sounds don't add it (WeaponSounds.Mark). It was
        // set to 0 from the time they did, so a mace, a staff and a shield all sounded like a light blade.
    }

    private static int _jumpBindings;

    private static void BindStartTime(hkbClipGenerator clip, int? variable)
    {
        if (variable is not >= 0)
            return;
        var set = new hkbVariableBindingSet { m_indexOfBindingToEnable = clip.m_variableBindingSet?.m_indexOfBindingToEnable ?? -1 };
        foreach (var b in clip.m_variableBindingSet?.m_bindings ?? [])
            if (b.m_memberPath != "startTime")
                set.m_bindings.Add(new hkbVariableBindingSet.Binding
                    { m_memberPath = b.m_memberPath, m_variableIndex = b.m_variableIndex, m_bitIndex = b.m_bitIndex, m_bindingType = b.m_bindingType });
        set.m_bindings.Add(new hkbVariableBindingSet.Binding
        {
            m_memberPath = "startTime", m_variableIndex = variable.Value, m_bitIndex = -1,
            m_bindingType = hkbVariableBindingSet.Binding.BindingType.BINDING_TYPE_VARIABLE,
        });
        clip.m_variableBindingSet = set;
        if (_jumpBindings++ == 0)
            Console.WriteLine($"moveset: jump attack clips get Start Time bound to TimeActEditor_10 (variable {variable})");
    }

    /// <summary>The player files Apply writes; removed when a port fails so the game loads Elden Ring's own.</summary>
    public static IEnumerable<string> OutputFiles(PorterContext ctx) =>
        new[] { "c0000.behbnd.dcx", "c0000.anibnd.dcx", ItemText.Leaf(AnimBinder), _spellBinderLeaf }.OfType<string>()
            .Concat(PlayerAnimBinders.Overflow.Select(ItemText.Leaf)).Distinct().Select(f => ctx.ModPath("chr", f))
            .Append(ctx.ModPath(WideTable))
            // The ported effects and sounds name IDs only the ported moves play; a failed moveset drops them too, so a
            // binder or bank from an earlier build (or game patch) doesn't keep replacing Elden Ring's own.
            .Concat(FxrPort.StaleBinders(ctx)).Append(ctx.ModPath("sd", "enus", "cs_main.bnk"));

    /// <summary>The animation binder the spell casts went into this build (OutputFiles removes it with the rest).</summary>
    private static string? _spellBinderLeaf;

    /// <summary>The player animation binders of the current build (arts check their room through it).</summary>
    private static PlayerAnimBinders? _animFiles;

    private static bool IsWeaponSelector(CustomManualSelectorGenerator s) => s.m_offsetType is
        CustomManualSelectorGenerator.OffsetType.WeaponCategoryRight or CustomManualSelectorGenerator.OffsetType.WeaponCategoryLeft
        or CustomManualSelectorGenerator.OffsetType.WeaponCategoryHandStyle;

    // TAE 712 OverrideWeaponModelLocations, same layout in both games (DSAnimStudio templates): 4 right-hand models then
    // 4 left-hand models, each (u8 AbsorpPosParamCondition, s8 ChangeType), then IsEnabledWhile1Handing / 2Handing R / L.
    private const int OverrideWeaponModelLocations = 712;

    /// <summary>DSAnimStudio's DisableDefaultWeaponTrail (<see cref="SwingTrails"/>), in both games.</summary>
    private const int WeaponTrailOff = 790;
    // ChangeType 5 is "Friede's Scythe Override", hardcoded in DS3's engine by weapon ID: it is how Friede's art takes the
    // second scythe off the back into the left hand. Elden Ring doesn't know the ported weapon's ID, so the event did
    // nothing; see FixModelOverride.
    /// <summary>
    /// Turns DS3's Friede-only ChangeType 5 (TAE 712 OverrideWeaponModelLocations, per slot: AbsorpPosParamCondition
    /// byte, ChangeType byte) into a move Elden Ring knows. Elden Ring's own player animations move a right-hand
    /// model 1 with two ChangeTypes only (every c0000 TAE section counted): 2, "the model's two-handed location"
    /// (Rellana's a918 and the Starscourge Greatsword's a913 bring the second blade out one-handed: slot RH1
    /// condition 2, ChangeType 2), and 3, "the model's hang location" (a612's art sends model 1 there: slot RH1
    /// condition 2, ChangeType 3; the paired arts put the blade back with it). Condition 2 matches a model shown only
    /// in use (wepInvisibleType 2), which Friede's model 1 is in DS3's row and ours.
    /// It becomes ChangeType 3, and AbsorpPort makes model 1's hang slot the left hand, so the second scythe stays on
    /// the back until the art (a612's bytes exactly). The condition byte stays DS3's (2).
    /// </summary>
    internal static int FixModelOverride(byte[] bytes)
    {
        if (bytes.Length < 16)
            return 0;
        int fixedCount = 0;
        for (int slot = 0; slot < 8; slot++)
            if ((sbyte)bytes[2 * slot + 1] == 5)
            {
                bytes[2 * slot + 1] = 3;
                fixedCount++;
            }
        return fixedCount;
    }

    /// <summary>DS3's events that didn't come along, by type: neither read alike nor used by the template at that length.</summary>
    private static readonly SortedDictionary<int, int> _leftOut = [];

    private static void LeftOut(int type) => _leftOut[type] = _leftOut.GetValueOrDefault(type) + 1;

    /// <summary>DS3's events for a move, with Elden Ring's sound and effect events moved to DS3's first hit.</summary>
    private static List<TAE.Event> MergeEvents(List<TAE.Event> ds3Events, TAE.Animation anim, Dictionary<int, TAE.EventGroup> templateGroups,
        Dictionary<int, HashSet<int>> erLengths, EffectEvents effectEvents, FxrPort.Result effects, SoundEvents sounds, float ds3Duration, out MoveTiming.Stretch stretch,
        IReadOnlyList<(float Time, int Dummy)>? falls = null, bool otherMove = false, bool cast = false)
    {
        var erEvents = anim.Events;
        var merged = new List<TAE.Event>();
        // Elden Ring files events in event groups (one per type), and its TAE skips events outside them: ported
        // sounds and effects never played. A converted or copied DS3 event joins the group Elden Ring's event of its
        // type is in, in this move (sounds: 128, else 129). A type this move has no group for gets a copy of the
        // group another move of the template uses for it; a type the template never uses isn't added.
        var groupOf = erEvents.Where(e => e.Group is not null).GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group);
        anim.EventGroups ??= [];
        bool TryGroup(int type, out TAE.EventGroup? group)
        {
            if (groupOf.TryGetValue(type, out group))
                return true;
            if (!templateGroups.TryGetValue(type, out var proto))
                return false;
            group = proto.GetClone();
            anim.EventGroups.Add(group);
            groupOf[type] = group;
            return true;
        }
        // An effect event in a move whose whole template section has no event of that type (Elden Ring's stance art
        // a614 plays no effect at all, so every effect of a DS3 stance built on it was dropped: Friede's ice blade,
        // 440501, showed only in the two chain moves built on a612). It takes a copy of the group any move of the
        // player's TAE files that type under.
        bool TryPlayerGroup(int type, out TAE.EventGroup? group)
        {
            group = null;
            if (!PlayerEffectGroups.TryGetValue(type, out var proto))
                return false;
            group = proto.GetClone();
            anim.EventGroups.Add(group);
            groupOf[type] = group;
            _effectGroupsAdded++;
            return true;
        }
        // The same for a type both engines read alike (ChrTae.ReadAlike): the group holds nothing but its type.
        TAE.EventGroup GroupFor(int type)
        {
            if (TryGroup(type, out var group))
                return group!;
            group = new TAE.EventGroup(type);
            anim.EventGroups.Add(group);
            groupOf[type] = group;
            return group;
        }
        // Effect types this move now spawns DS3's own effects with; Elden Ring's of those types are dropped.
        var ds3Effects = new HashSet<int>();
        // Effect types DS3's move has, converted or not. A type it has none of shows nothing in DS3, so the template's goes too.
        var wantedEffects = new HashSet<int>();
        // Without a single ported effect or sound there is nothing to put in the place of Elden Ring's.
        bool haveEffects = effects.Effects.Count > 0, haveSounds = sounds.Count > 0, wantsSounds = false;
        bool ds3Sounds = false;
        // The steps, the clothes and what the feet and blows throw up from the floor (MoveGround): all DS3's, or all the template's.
        bool ds3Steps = sounds.Ground is { HasSounds: true }, ds3Floor = falls is not null;
        // Elden Ring plays a weapon's swing sounds with PlaySound at a dummy poly (129: kind, ID, dummy poly 100, ...),
        // not with 128: the ported sounds use the move's own 129 character sound as their layout when it has one.
        var erSwing = erEvents.FirstOrDefault(e => e.Type == 129 && e.Group is not null && SoundPort.Sound(e) is { Kind: 1 });
        foreach (var e in ds3Events)
        {
            wantsSounds |= IsOwnSound(e);
            if (sounds.Convert(e, erSwing) is { } sound
                && (erSwing?.Group ?? (sound.Type == 129 ? groupOf.GetValueOrDefault(129) ?? groupOf.GetValueOrDefault(128)
                    : groupOf.GetValueOrDefault(128) ?? groupOf.GetValueOrDefault(129))) is { } soundGroup)
            {
                sound.Group = soundGroup;
                merged.Add(sound);
                ds3Sounds = true;
                continue;
            }
            // The effects the Magic row names (ConvertCastEvents): these events say which of the three, not an effect's number, so
            // the rule below took them for effects that can't be converted and no cast kept its own.
            if (cast && CastSfxEvents.Contains(e.Type))
            {
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, (byte[])e.GetParameterBytes(false).Clone(), false) { Group = GroupFor(e.Type) });
                wantedEffects.Add(e.Type);
                ds3Effects.Add(e.Type);
                continue;
            }
            if (effectEvents.IsEffect(e.Type))
            {
                wantedEffects.Add(e.Type);
                if (effectEvents.Convert(e, effects) is { } converted && (TryGroup(e.Type, out var effectGroup) || TryPlayerGroup(e.Type, out effectGroup)))
                {
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, converted, false) { Group = effectGroup });
                    ds3Effects.Add(e.Type);
                }
                continue;
            }
            var bytes = e.GetParameterBytes(false);
            // SpEffects a move casts: 66 / 67 (DS3 16 bytes, Elden Ring 8), 302, 401, and 331, the weapon art's buff
            // with its not-enough-FP twin (Perseverance 120750 / 120760). DS3's IDs name nothing in Elden Ring, or an
            // unrelated effect (DS3's Stomp 6340 is something else there), so each is ported (SpEffectPort) under a new
            // ID. Only the engine's IDs, the ones Elden Ring's hks checks (charge 100280, art combo windows 100050-100055,
            // ...), stay as they are. An event whose effect can't be ported is left out.
            if (TaeEffects is { } fx && SpEffectEvents.TryGetValue(e.Type, out var fxLayout))
            {
                var fxBytes = new byte[fxLayout.Length];
                bool any = false;
                foreach (var offset in fxLayout.Ids)
                {
                    int ds3Effect = offset + 4 <= bytes.Length ? BitConverter.ToInt32(bytes, offset) : -1;
                    int mapped = ds3Effect <= 0 ? ds3Effect : TaeEffectFate(ds3Effect, fx.Ds3Name(ds3Effect), fx.ErName(ds3Effect), EngineEffects.Contains(ds3Effect)) switch
                    {
                        TaeEffect.Keep => ds3Effect,
                        TaeEffect.Drop => -1,
                        _ => fx.Port(ds3Effect) is > 0 and var portedId ? portedId : -1,
                    };
                    BitConverter.GetBytes(mapped).CopyTo(fxBytes, offset);
                    any |= offset == fxLayout.Ids[0] && mapped > 0;
                }
                if (any)
                {
                    merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, fxBytes, false) { Group = GroupFor(e.Type) });
                    _taeEffectEvents++;
                }
                continue;
            }
            // A move that fires a bullet (type 2: dummy poly, behaviour judge): the weapon's ported behaviour row for
            // that judge names the ported DS3 bullet. The generic rule below only copies a type the template's own
            // section uses, and a plain weapon class never fires anything, so every DS3 projectile event was dropped
            // there (the Moonlight Greatsword's waves on a greatsword template). Both games lay the event out the
            // same; it is copied when Elden Ring has bullet events of the same length anywhere in the player's TAE.
            if (e.Type == BulletEvent && ErBulletLengths.Contains(bytes.Length))
            {
                var shot = BulletPort.ConvertEvent(bytes);
                AttackNumbers.Rewrite(e.Type, shot);
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, shot, false) { Group = GroupFor(e.Type) });
                _bulletEvents++;
                continue;
            }
            // The weapon's own streak switched off, in moves that draw one of their own or none (790; it has no parameters). The
            // rule below takes a type along only where the template's moves have it at the same length.
            if (e.Type == WeaponTrailOff)
            {
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, new byte[16], false) { Group = GroupFor(e.Type) });
                _trailsOff++;
                continue;
            }
            // How far the move goes on through a hit (PoisePort), also where the template's moves never do (daggers). The
            // template's own events of the type aren't kept.
            if (e.Type == PoisePort.EventType)
            {
                if (PoisePort.Convert(bytes) is not { } poise)
                    continue;
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, poise, false) { Group = GroupFor(e.Type) });
                _poiseEvents++;
                continue;
            }
            if (ds3Steps && sounds.Ground!.Sound(e) is { } body)
            {
                body.Group = GroupFor(body.Type);
                merged.Add(body);
                _bodySounds++;
                continue;
            }
            if (ds3Floor && FootEffects.Convert(e.Type, bytes) is { } floor)
            {
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, FootEffects.EventType, e.Unk04, floor, false) { Group = GroupFor(FootEffects.EventType) });
                _floorEvents++;
                continue;
            }
            // A DS3 sound event the sound port has no sound for (DS3's placeholder IDs such as c999999992, or a sound
            // with no DS3 sample) is left out. Types 130/131 aren't Elden Ring-only, so the generic copy below used to
            // carry them over with DS3's raw ID: 1.0.729's validate-mod.txt listed 256 moves posting Play_c999999992,
            // and an ID under 900,000,000 would post whatever Elden Ring sound has that number.
            if (SoundPort.Sound(e) is not null)
            {
                _soundsDropped++;
                continue;
            }
            // What the player can and can't do during the move (StateFlags).
            if (e.Type == 0 && IsStateFlag(e) && ChrTae.JumpTable(bytes, 16) is { } state)
            {
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, 0, e.Unk04, state, false) { Group = GroupFor(0) });
                _stateFlags++;
                continue;
            }
            // When the next input is taken (InputFlags). What stays open to the end of DS3's clip does so here too.
            if (IsInputFlag(e) && ChrTae.JumpTable(bytes, 16) is { } input)
            {
                merged.Add(new TAE.Event(e.StartTime, e.EndTime > ds3Duration - 0.25f ? Math.Max(e.EndTime, ds3Duration) : e.EndTime, 0, e.Unk04, input, false) { Group = GroupFor(0) });
                _inputFlags++;
                continue;
            }
            // How far the move carries the player.
            if (e.Type == MovementScale && bytes.Length >= 16)
            {
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, bytes[..16], false) { Group = GroupFor(e.Type) });
                _movementScales++;
                continue;
            }
            // How fast the player turns, where DS3's move says so (PlainTurning is the rest).
            if (e.Type == ChrTae.TurnSpeedType && bytes.Length >= 8)
            {
                merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, ChrTae.TurnSpeed(bytes, 16), false) { Group = GroupFor(e.Type) });
                continue;
            }
            // A type both engines read alike comes along whether the template's class ever uses it or not (as an enemy's does,
            // ChrTae.ReadAlike): most camera shakes (144), the lunges that stretch to the target (760) and the shortened steps
            // (236) were left out, and a hit at the end of a block in the file, which reads 8 bytes long.
            var alike = ErOwned(e.Type) ? null : ChrTae.Alike(e.Type, bytes, 0);
            if (alike is null && (ErOwned(e.Type) || !erLengths.TryGetValue(e.Type, out var lengths) || !lengths.Contains(bytes.Length)))
            {
                LeftOut(e.Type);
                continue;
            }
            TAE.EventGroup? group;
            if (alike is not null)
            {
                _alikeAdded += TryGroup(e.Type, out _) ? 0 : 1;
                group = GroupFor(e.Type);
            }
            else if (!TryGroup(e.Type, out group))
            {
                LeftOut(e.Type);
                continue;
            }
            var copy = alike ?? (byte[])bytes.Clone();
            ChrTae.AddErArguments(e.Type, copy);
            if (e.Type == OverrideWeaponModelLocations)
                FixModelOverride(copy);
            if (e.Type != 1 || !RemapParryJudge(copy))
                AttackNumbers.Rewrite(e.Type, copy);
            merged.Add(new TAE.Event(e.StartTime, e.EndTime, e.Type, e.Unk04, copy, false) { Group = group });
        }

        // Where DS3's move doesn't say how fast the player turns, it is the game's plain speed. First in the list: DS3's own
        // events that count only while locked on come after it and have the last word.
        foreach (var (from, to) in PlainTurning(ds3Events, ds3Duration).Reverse())
        {
            var speed = new byte[16];
            BitConverter.GetBytes(PlainTurnSpeed).CopyTo(speed, 0);
            merged.Insert(0, new TAE.Event(from, to, ChrTae.TurnSpeedType, 0, ChrTae.TurnSpeed(speed, 16), false) { Group = GroupFor(ChrTae.TurnSpeedType) });
            _plainTurns++;
        }
        foreach (var e in (falls ?? []).SelectMany(f => sounds.Ground!.Step(f.Time, f.Dummy)))
        {
            e.Group = GroupFor(e.Type);
            merged.Add(e);
            _footfalls += e.Type == Footfalls.EventType ? 1 : 0;
        }

        // Each kept Elden Ring event follows the hit it belongs to (the nearest one): hits are paired in order, spread
        // evenly when the two games swing a different number of times, so later swings keep their own whooshes.
        var ds3Hits = HitStarts(ds3Events);
        var erHits = HitStarts(erEvents);
        // A few DS3 moves open no input at all (a loop another move ends): there the template's stay.
        bool ds3Inputs = ds3Events.Any(IsInputFlag);
        // A move that plays DS3's own character and effect sounds drops Elden Ring's; its steps and what they raise are DS3's
        // whether it has any or not.
        // What the player can and can't do during a move is DS3's alone, and so is how fast it turns.
        // A weapon art is built on an unrelated one (Lion's Claw for many): none of its glow, voice, sounds and buffs are left.
        bool Theirs(TAE.Event e)
        {
            if (IsStateFlag(e) || ds3Inputs && IsInputFlag(e) || e.Type == ChrTae.TurnSpeedType || ds3Floor && FootEffects.IsFloorEvent(e.Type) || ds3Steps && MoveGround.IsBodySound(e))
                return false;
            if (ds3Effects.Contains(e.Type) || haveEffects && effectEvents.IsEffect(e.Type) && (otherMove || !wantedEffects.Contains(e.Type)))
                return false;
            if (IsOwnSound(e) && (ds3Sounds || haveSounds && !wantsSounds) || haveSounds && otherMove && SoundPort.Sound(e) is not null)
                return false;
            return !(otherMove && e.Type == 67 && e.GetParameterBytes(false) is { Length: >= 4 } b && !IsScriptMark(BitConverter.ToInt32(b, 0)));
        }
        var kept = erEvents.Where(e => ErOwned(e.Type) && Theirs(e)).ToList();
        int Pair(int erHit) => erHits.Count == 1 ? 0 : (int)Math.Round(erHit * (ds3Hits.Count - 1) / (double)(erHits.Count - 1));
        var pairedDs3 = new HashSet<int>();
        // Behaviour windows are stretched, not shifted: anchors at the start, each paired hit, the shared recovery
        // cancels and the end; see MoveTiming for the rules that keep them from cutting the DS3 swing short.
        stretch = MoveTiming.Build(ds3Events, erEvents, ds3Hits, erHits, Pair, ds3Duration);
        var moveStretch = stretch;
        // The charge window (67) names the same charge in both games (100280 for a heavy attack): where DS3's move has
        // one with the same ID it keeps DS3's own timing, so holding R2 charges where the DS3 swing winds up.
        static int? FirstInt(TAE.Event e) => e.GetParameterBytes(false) is { Length: >= 4 } b ? BitConverter.ToInt32(b, 0) : null;
        var ds3Charge = ds3Events.Where(e => e.Type == 67 && FirstInt(e) is not null).GroupBy(e => FirstInt(e)!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(e => e.StartTime).ToList());
        var chargeUsed = new HashSet<int>();
        var jumpLayout = erEvents.FirstOrDefault(e => e.Type == 0 && e.Group is not null && e.GetParameterBytes(false).Length >= 12);
        TAE.EventGroup? jumpGroup = jumpLayout?.Group;
        if (jumpGroup is null && !TryGroup(0, out jumpGroup))
        {
            jumpGroup = new TAE.EventGroup(0);
            anim.EventGroups.Add(jumpGroup);
            groupOf[0] = jumpGroup;
        }
        // A move that never guards in DS3 doesn't here either; one whose guard has no Elden Ring twin (a parry's 600) keeps the template's.
        bool ds3Guards = ds3Events.Any(e => e.Type == 0 && IsGuardWindow(e));
        var guards = Ds3GuardWindows(ds3Events, jumpLayout, jumpGroup);
        if (guards is not null)
        {
            merged.AddRange(guards);
            _guardWindows += guards.Count;
            _guardMoves++;
        }
        foreach (var e in kept.Where(e => BehaviourTypes.Contains(e.Type)))
        {
            if (e.Type == 0 && IsGuardWindow(e) && (guards is not null || !ds3Guards))
                continue;
            if (e.Type == 67 && FirstInt(e) is { } charge && ds3Charge.TryGetValue(charge, out var own))
            {
                if (chargeUsed.Add(charge))
                    foreach (var d in own)
                        merged.Add(new TAE.Event(d.StartTime, d.EndTime, 67, e.Unk04, (byte[])e.GetParameterBytes(false).Clone(), false) { Group = e.Group });
                continue;
            }
            var (start, end) = moveStretch.Place(e);
            merged.Add(new TAE.Event(start, end, e.Type, e.Unk04, (byte[])e.GetParameterBytes(false).Clone(), false) { Group = e.Group });
        }
        foreach (var e in kept.Where(e => !BehaviourTypes.Contains(e.Type)))
        {
            float shift = 0;
            if (ds3Hits.Count > 0 && erHits.Count > 0)
            {
                int hit = NearestHit(erHits, e.StartTime), target = Pair(hit);
                pairedDs3.Add(target);
                shift = ds3Hits[target] - erHits[hit];
            }
            merged.Add(Shifted(e, shift));
        }

        // DS3 swings with no Elden Ring hit of their own (e.g. a 3-hit combo on a 2-hit template) repeat the
        // swing sounds of the nearest paired hit. Only when the move plays Elden Ring's swing sounds: with DS3's own
        // (every DS3 sound event is ported, one per DS3 swing), what is left of Elden Ring's (kinds other than c and
        // s) was copied once per extra DS3 hitbox, so a swing with several hitboxes played them several times
        // (1.0.347: the Dragonslayer Greataxe; 261 moves, +4,187 events).
        if (erHits.Count > 0 && (!ds3Sounds))
            for (int d = 0; d < ds3Hits.Count; d++)
            {
                if (pairedDs3.Contains(d))
                    continue;
                int source = Enumerable.Range(0, erHits.Count).MinBy(h => Math.Abs(Pair(h) - d));
                foreach (var e in kept.Where(e => SwingTypes.Contains(e.Type) && NearestHit(erHits, e.StartTime) == source))
                    merged.Add(Shifted(e, ds3Hits[d] - erHits[source]));
            }
        // The parts of one blow hurt once, as an enemy's do.
        _countedOnce += ChrTae.CountOnce(merged, ds3Events, GroupFor);
        if (ds3Inputs && ds3Hits.Count > 0)
            stretch.FirstExit = merged.Where(e => IsInputFlag(e) && e.StartTime >= ds3Hits[^1] - 0.001f).Select(e => (float?)e.StartTime).Min();
        return merged.OrderBy(e => e.StartTime).ToList();
    }

    private sealed class SoundEvents(SoundPort.Result sounds, byte[]? sample, byte[]? swingSample)
    {
        /// <summary>How many DS3 sounds were ported.</summary>
        public int Count => sounds.Count;

        /// <summary>The sounds whose number the weapon in use adds to; null (some tests) leaves them out.</summary>
        public WeaponSounds? OfWeapons { get; init; }

        /// <summary>The steps, clothes and dust of the moves; null (some tests) keeps the template's.</summary>
        public MoveGround? Ground { get; init; }

        public TAE.Event? Convert(TAE.Event e, TAE.Event? erSwing)
        {
            int type = erSwing?.Type ?? (swingSample is not null ? 129 : 128);
            var layout = erSwing?.GetParameterBytes(false) ?? (type == 129 ? swingSample : sample);
            // Only a 129 can add the weapon's number.
            bool ofWeapon = WeaponSounds.Of(e) is not null;
            if (ofWeapon && (type != 129 || layout is not { Length: >= 32 }))
                return null;
            if (layout is null || (WeaponSounds.Of(e) ?? SoundPort.Sound(e)) is not { } s || SoundPort.Letter(s.Kind) is null
                || (ofWeapon ? OfWeapons?.Number(s, sounds) : sounds.Map(s.Kind, s.Id)) is not { } id)
                return null;
            var bytes = (byte[])layout.Clone();
            BitConverter.GetBytes(s.Kind).CopyTo(bytes, 0);
            BitConverter.GetBytes(id).CopyTo(bytes, 4);
            // Wwise_PlaySound_BySlot (129; Smithbox's ER TAE defs): the template swing's StateInfo, its override sound
            // (+20 type, +24 ID) and its SoundIDOffsetType (+28; 2 adds the weapon's wepSeIdOffset) all belong to the
            // Elden Ring whoosh. The community's copied sound events clear StateInfo, and -1 means no weapon offset.
            // The override is cleared (type 0, ID 0), as in about 99.9% of vanilla Elden Ring's ~24,900 129 events
            // (fx20). Up to 1.0.410 it named the ported sound itself, so each DS3 swing sound could play twice at
            // once, a hair apart: the Dragonslayer Greataxe's "jet engine" (two copies of one sound comb-filter into a
            // flanger whoosh).
            if (type == 129 && bytes.Length >= 32)
            {
                BitConverter.GetBytes((short)0).CopyTo(bytes, 16);
                BitConverter.GetBytes(0).CopyTo(bytes, 20);
                BitConverter.GetBytes(0).CopyTo(bytes, 24);
                WeaponSounds.Mark(bytes, ofWeapon);
                BitConverter.GetBytes(-1).CopyTo(bytes, 12); // SlotID: none
                // PlaybackBehaviorType: until the sound ends. A sound that loops never ends by itself, so it
                // gets the type Elden Ring's own long sound events have (1: the sound ends with the event;
                // inferred from those events and the field's name, not observed in game).
                bytes[18] = sounds.Loops(s.Kind, s.Id) ? (byte)1 : (byte)0;
            }
            return new TAE.Event(e.StartTime, e.EndTime, type, e.Unk04, bytes, false);
        }
    }

    // Switches for finding which part of the event port Elden Ring rejects; all on unless set to 0.
    // Sound events repeated for extra DS3 swings.
    private static readonly HashSet<int> SwingTypes = [128, 129];

    // Start of each swing: hit windows starting within 0.1 s of the previous one are the same swing (several hitboxes).
    private static List<float> HitStarts(List<TAE.Event> events)
    {
        var starts = new List<float>();
        foreach (var t in events.Where(e => e.Type == 1).Select(e => e.StartTime).Order())
            if (starts.Count == 0 || t - starts[^1] > 0.1f)
                starts.Add(t);
        return starts;
    }

    /// <summary>One row of Work\reports\moveset-timing.tsv; ends in EARLY when the ported move can still be left
    /// before DS3's own first exit after its last hit.</summary>
    private static string TimingLine(int section, string weapons, int erId, Ds3Move source, float ds3Duration, float erDuration, MoveTiming.Stretch st)
    {
        var hits = HitStarts(source.Events);
        static string F(float? v) => v is { } x ? x.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "";
        var exit = st.Recovery ?? MoveTiming.Recovery(source.Events, hits);
        bool early = exit is { } r && st.FirstExit is { } f && f < r - 0.001f;
        return string.Join('\t', section, weapons, erId, source.HkxName, F(ds3Duration), F(erDuration), F(hits.Count > 0 ? hits[^1] : null),
            F(exit), F(st.FirstExit), st.Held,
            string.Join(' ', st.Anchors.Select(a => $"{F(a.Er)}>{F(a.Ds3)}"))) + (early ? "\tEARLY" : "");
    }

    /// <summary>
    /// A converted move's behaviour clip is a copy of the template's, whose limits were set for the Elden Ring
    /// animation: an enforced duration plays the DS3 animation in the Elden Ring move's time, and a crop cuts its
    /// end off. Both are cleared, and trigger times fixed on the Elden Ring timeline are moved onto DS3's (triggers
    /// measured from the clip's end stay). Returns 1 when anything changed.
    /// </summary>
    private static int FitClip(hkbClipGenerator clip, MoveTiming.Stretch stretch)
    {
        bool changed = clip.m_enforcedDuration > 0 || clip.m_cropStartAmountLocalTime != 0 || clip.m_cropEndAmountLocalTime != 0;
        clip.m_enforcedDuration = 0;
        clip.m_cropStartAmountLocalTime = 0;
        clip.m_cropEndAmountLocalTime = 0;
        if (clip.m_triggers is { m_triggers.Count: > 0 } triggers && triggers.m_triggers.Any(t => !t.m_relativeToEndOfClip && t.m_localTime > 0))
        {
            // The array is shared with the template's clip: the copy gets its own.
            clip.m_triggers = new hkbClipTriggerArray
            {
                m_triggers = triggers.m_triggers.Select(t => new hkbClipTrigger
                {
                    m_localTime = t.m_relativeToEndOfClip ? t.m_localTime : stretch.Warp(t.m_localTime),
                    m_event = t.m_event, m_relativeToEndOfClip = t.m_relativeToEndOfClip, m_acyclic = t.m_acyclic, m_isAnnotation = t.m_isAnnotation,
                }).ToList(),
            };
            changed = true;
        }
        return changed ? 1 : 0;
    }

    private static int NearestHit(List<float> hits, float time) =>
        Enumerable.Range(0, hits.Count).MinBy(h => Math.Abs(hits[h] - time));

    /// <summary>
    /// Every parameter length the template section's events of each type have. A DS3 event is copied as it is only
    /// when Elden Ring writes its type at that length, and Elden Ring writes some types at two: the FP charge of a
    /// weapon art (330, all zeros) is 16 bytes like DS3's in most moves and 24 in a few (Unsheathe's stance light
    /// a614 40060, Rellana's a918). Builds up to 1.0.276 kept only the first length met, so on the stance template
    /// a614 that was 24 and every DS3 FP charge (16) was dropped: no attack of a ported stance art cost any FP.
    /// </summary>
    internal static Dictionary<int, HashSet<int>> EventLengths(IEnumerable<TAE.Event> events) =>
        events.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.Select(e => e.GetParameterBytes(false).Length).ToHashSet());

    /// <summary>A sound of the move itself (a character or effect sound), which the sound port brings.</summary>
    private static bool IsOwnSound(TAE.Event e) => (WeaponSounds.Of(e) ?? SoundPort.Sound(e)) is { } s && SoundPort.Letter(s.Kind) is not null;

    private static bool ErOwned(int type) => EldenRingOnlyTypes.Contains(type);

    /// <summary>
    /// How fast DS3's player turns in a move that doesn't say (degrees a second): 2,810 of its 3,654 weapon moves have no turn
    /// speed event at all, only the flag that stops turning. Read in DarkSoulsIII.exe 1.15.2 (PlayerCtrl's update +0x5e5f40): 720
    /// with the stick pushed or left alone, 180 while it is tilted to a walk; the event has the last word (+0x5c24e0).
    /// Whether Elden Ring has such a speed for its player wasn't found, but 97% of its swings have the event, so it is written out.
    /// Up to PR #669 a ported swing without one kept the template's (720, 450, 180, 60...), and a weapon art had none.
    /// </summary>
    internal const float PlainTurnSpeed = 720;

    /// <summary>The parts of a DS3 move no turn speed event of its own covers; one that counts only while locked on (byte 4) covers nothing.</summary>
    internal static IReadOnlyList<(float From, float To)> PlainTurning(IEnumerable<TAE.Event> ds3Events, float duration)
    {
        var plain = new List<(float, float)>();
        float at = 0;
        foreach (var e in ds3Events.Where(e => e.Type == ChrTae.TurnSpeedType && e.GetParameterBytes(false) is { Length: >= 8 } b && b[4] != 1).OrderBy(e => e.StartTime))
        {
            if (e.StartTime > at + 0.001f)
                plain.Add((at, Math.Min(e.StartTime, duration)));
            at = Math.Max(at, e.EndTime);
            if (at >= duration)
                break;
        }
        if (at < duration - 0.001f)
            plain.Add((at, duration));
        return plain;
    }

    private static bool IsGuardWindow(TAE.Event e) =>
        e.Type == 0 && e.GetParameterBytes(false) is { Length: >= 4 } b && BitConverter.ToInt32(b, 0) == GuardJumpTable;

    private static TAE.Event Shifted(TAE.Event e, float shift) =>
        new(Math.Max(0, e.StartTime + shift), Math.Max(0, e.EndTime + shift), e.Type, e.Unk04,
            (byte[])e.GetParameterBytes(false).Clone(), false) { Group = e.Group };

    /// <summary>A DS3 move: its animation file, events, and the file its TAE entry names (when that differs).</summary>
    /// <param name="Number">The entry's own number (section * 1,000,000 + ID), which DS3's weapons play their own animation by.</param>
    /// <param name="HkxName">The file with its motion.</param>
    /// <param name="FileName">The file its entry names, for when that one is missing.</param>
    /// <param name="Number">The entry asked for, and <paramref name="Played"/> the one it plays (section * 1,000,000 + ID).</param>
    private sealed record Ds3Move(string HkxName, List<TAE.Event> Events, string? FileName = null, int Number = 0, int Played = 0);

    /// <summary>The attack moves (03xxxx) and weapon arts (04xxxx) of every weapon section, each with its own events.</summary>
    private static IEnumerable<(int Move, IEnumerable<TAE.Event> Events)> WeaponMoves(BND4 binder) =>
        from file in binder.Files
        where SectionTae().Match(ItemText.Leaf(file.Name)) is { Success: true } m && int.Parse(m.Groups[1].Value) is >= 20 and < 300
        where file.Bytes.Length > 0 // both games ship a few empty ones
        from anim in TAE.Read(file.Bytes).Animations
        where anim.ID is >= 30000 and < 50000
        select ((int)anim.ID, (IEnumerable<TAE.Event>)anim.Events);

    [GeneratedRegex(@"^a(\d+)\.tae$", RegexOptions.IgnoreCase)]
    private static partial Regex SectionTae();

    /// <summary>The DS3 animation for an ID, from the first section that has it, following references to other entries.</summary>
    private static Ds3Move? FindDs3(List<(int Section, TAE? Tae)> taes, BND4 ds3Main, int id)
    {
        foreach (var (section, tae) in taes)
        {
            var anim = tae!.Animations.FirstOrDefault(a => a.ID == id);
            if (anim is null)
                continue;
            // An entry that plays another one takes its motion and its events, and nothing of its own (TaeReferences). Up to PR #677
            // an entry with a file name beside the reference kept its own leftovers: the second and third bash of a greatshield
            // (a047_030010, four events and no hit) and 120 swings more hit nothing.
            int number = section * 1_000_000 + id;
            TAE? File(int s) => taes.FirstOrDefault(t => t.Section == s).Tae ?? TaeReferences.File(ds3Main, s);
            var (playedSection, played) = TaeReferences.Follow(section, anim, File);
            // One asks for number 0, the standing pose (the Winged Knight Twinaxes' a138_034330): a number nobody filled in.
            if (id != 0 && playedSection == 0 && played.ID == 0)
                (playedSection, played) = (section, anim);
            var named = (played.AnimFileName ?? "").Replace(".hkt", ".hkx", StringComparison.OrdinalIgnoreCase);
            if (played.MiniHeader is TAE.Animation.AnimMiniHeader.ImportOtherAnim)
            {
                // Without a file name a reference that leads nowhere is an entry DS3 switched off (the fifth swings, a026_030040...).
                if (named.Length == 0)
                    return null;
                // That one and two more have a slip in the number and nothing of their own (the Onyx Blade's a245_030341 asks for
                // 25030350, Harald's a264_030341 for 5103041): the file named beside it says which swing was meant.
                if (played.Events.Count == 0 && AnimName().Match(named) is { Success: true } m && int.Parse(m.Groups[1].Value) is var meant
                    && File(meant)?.Animations.FirstOrDefault(a => a.ID == int.Parse(m.Groups[2].Value)) is { } swing)
                {
                    (playedSection, played) = TaeReferences.Follow(meant, swing, File);
                    named = (played.AnimFileName ?? "").Replace(".hkt", ".hkx", StringComparison.OrdinalIgnoreCase);
                }
            }
            var own = $"a{playedSection:D3}_{played.ID:D6}.hkx";
            // An entry can also borrow the motion alone, and the name beside that number is as old (a162_034325).
            if (played.MiniHeader is TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: true, ImportHKXSourceAnimID: > 0 and var motion })
            {
                named = AnimName().IsMatch(named) ? named : own;
                own = $"a{motion / 1_000_000:D3}_{motion % 1_000_000:D6}.hkx";
            }
            return new Ds3Move(own, played.Events, AnimName().IsMatch(named) ? named : null, number, playedSection * 1_000_000 + (int)played.ID);
        }
        return null;
    }

    internal sealed record ErAnim(byte[] Bytes, byte[]? Compendium);

    private static readonly Dictionary<string, ErAnim?> ErAnimCache = new();

    /// <summary>An Elden Ring player animation file by name, searched across the c0000 anim binders.</summary>
    internal static ErAnim? ErAnimFile(GameArchives archives, string name)
    {
        if (ErAnimCache.TryGetValue(name, out var cached))
            return cached;
        foreach (var entry in archives.Entries.Where(e => e.Path is not null && e.Path.StartsWith("/chr/c0000_", StringComparison.OrdinalIgnoreCase)
                     && e.Path.EndsWith(".anibnd.dcx", StringComparison.OrdinalIgnoreCase)))
        {
            var bnd = ErBinders.TryGetValue(entry.Path!, out var b) ? b : ErBinders[entry.Path!] = BND4.Read(archives.Read(entry.Path!));
            if (BinderLeaf(bnd, name + ".hkx") is { } file)
                return ErAnimCache[name] = new ErAnim(file.Bytes, Compendium(bnd));
        }
        return ErAnimCache[name] = null;
    }

    private static readonly Dictionary<string, BND4> ErBinders = new(StringComparer.OrdinalIgnoreCase);

    internal static BinderFile? BinderLeaf(BND4 bnd, string leaf) =>
        bnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals(leaf, StringComparison.OrdinalIgnoreCase));

    internal static byte[]? Compendium(BND4 bnd) =>
        bnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;

    /// <summary>Adds or replaces a file, named and flagged like the binder's other files of that kind.</summary>
    internal static void AddFile(BND4 bnd, string leaf, byte[] bytes, BinderFile? like = null)
    {
        var existing = BinderLeaf(bnd, leaf);
        if (existing is not null)
        {
            existing.Bytes = bytes;
            return;
        }
        var ext = Path.GetExtension(leaf);
        like ??= bnd.Files.Last(f => f.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
        var folder = like.Name[..^ItemText.Leaf(like.Name).Length];
        var ids = bnd.Files.Where(f => f.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)).Select(f => f.ID).ToHashSet();
        int id = ext.Equals(".tae", StringComparison.OrdinalIgnoreCase) && int.TryParse(leaf[1..^4], out var s) && !ids.Contains(like.ID - like.ID % 1000 + s)
            ? like.ID - like.ID % 1000 + s
            // Animations: Elden Ring's IDs are 1,000,000,000 + section * 1,000,000 + animation (a090_030500 is
            // 1090030500), and the game finds them by that ID: under a made-up ID they never played.
            : ext.Equals(".hkx", StringComparison.OrdinalIgnoreCase) && AnimName().Match(leaf) is { Success: true } a
              && 1_000_000_000L + int.Parse(a.Groups[1].Value) * 1_000_000L + int.Parse(a.Groups[2].Value) is var animId and <= int.MaxValue
              && !ids.Contains((int)animId)
                ? (int)animId
                : bnd.Files.Max(f => f.ID) + 1;
        // The game expects a binder's files in ID order: an a208.tae appended after #9999999 hung loading.
        var file = new BinderFile(like.Flags, id, folder + leaf, bytes);
        int at = bnd.Files.FindIndex(f => f.ID > id);
        bnd.Files.Insert(at < 0 ? bnd.Files.Count : at, file);
    }

    /// <summary>Reads DS3 player animation files by name from whichever c0000 anim binder holds them.</summary>
    internal sealed class Ds3AnimFiles(GameArchives archives)
    {
        private Dictionary<string, BinderFile>? _files;

        public byte[]? Read(string leaf)
        {
            _files ??= archives.Entries.Where(e => e.Path is not null && e.Path.StartsWith("/chr/c0000", StringComparison.OrdinalIgnoreCase)
                    && e.Path.EndsWith(".anibnd.dcx", StringComparison.OrdinalIgnoreCase))
                .SelectMany(e => BND4.Read(archives.Read(e.Path!)).Files)
                .Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase))
                .GroupBy(f => ItemText.Leaf(f.Name), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            return _files.TryGetValue(leaf, out var file) ? file.Bytes : null;
        }
    }
}

/// <summary>
/// Ports the DS3 attack data a weapon's hits use: its BehaviorParam_PC rows (one per hit, by behaviour variation and
/// judge ID) and the AtkParam_Pc rows they point at, copying every field both games have by name.
/// </summary>
public sealed class AttackParamPort(ParamStore er, ParamStore ds3, string behaviorParam = AttackParamPort.PlayerBehaviors, string attackParam = AttackParamPort.PlayerAttacks)
{
    // Weapons use the player's params; the enemy port (Enemies/ChrPort.cs) passes BehaviorParam and AtkParam_Npc.
    private readonly PARAM _erBehavior = er.Get(behaviorParam)!, _ds3Behavior = ds3.Get(behaviorParam)!;
    private readonly PARAM _erAttack = er.Get(attackParam)!, _ds3Attack = ds3.Get(attackParam)!;
    private int _behaviors, _attacks, _effectBehaviors;

    /// <summary>When set, DS3 SpEffect references (behaviours that cast an effect, attacks that apply one) are ported
    /// with it instead of standing in the template's or being dropped.</summary>
    public SpEffectPort? Effects
    {
        get => _effects;
        init
        {
            _effects = value;
            // An effect that sets off a behaviour row (Vordt's frost breath, Wolnir's miasma, the health Lifehunt Scythe steals,
            // the pulse of the Lothric War Banner) names the ported one.
            if (value is not null)
                value.BehaviorRows ??= PortEffectRow;
        }
    }

    private readonly SpEffectPort? _effects;

    /// <summary>
    /// The behaviour row an effect sets off by its ID (SpEffectParam behaviorId). It is looked up in the table of whoever
    /// carries the effect: BehaviorParam_PC for the player and for people, BehaviorParam for every other character, and DS3
    /// has the row in the table that is asked: Vordt's breath 1040 in the enemies', the Holy Soulmass of Halflight (a person)
    /// 40000 in the player's, the Soul of Cinder's 1100 in both, with a shot for each. Elden Ring's own effects do the same (its
    /// poison: 2105 in both). Up to PR 694 only the table of the step that ported the effect was looked at, so nothing an
    /// effect sets off came along for a person the enemy step ported.
    /// </summary>
    private int PortEffectRow(int ds3Row)
    {
        int own = PortScriptRow(ds3Row), other = OtherTable()?.PortScriptRow(ds3Row) ?? -1;
        return own > 0 ? own : other;
    }

    /// <summary>The same port over the other pair of tables: the enemies' for a weapon's, the player's for an enemy's.</summary>
    private AttackParamPort? OtherTable()
    {
        if (_otherTable is not null || Bullets is not { } bullets)
            return _otherTable;
        bool enemy = attackParam == EnemyAttacks;
        string behavior = enemy ? PlayerBehaviors : EnemyBehaviors, attack = enemy ? PlayerAttacks : EnemyAttacks;
        if (new[] { er, ds3 }.Any(p => p.Get(behavior) is null || p.Get(attack) is null))
            return null;
        _otherTable = new AttackParamPort(er, ds3, behavior, attack) { Effects = Effects, Trails = Trails };
        _otherTable.Bullets = bullets.Sibling(_otherTable.PortBulletAttack);
        return _otherTable;
    }

    private AttackParamPort? _otherTable;

    /// <summary>When set, DS3 bullet references (behaviours that fire a projectile) are ported with it instead of
    /// standing in the template's or being dropped.</summary>
    public BulletPort? Bullets { get; set; }

    /// <summary>The converted effects an attack's swing trails name (<see cref="SwingTrails"/>). Set before the first
    /// attack is ported.</summary>
    public FxrPort.Result? Trails { get; init; }

    private int _trails;
    private readonly SortedSet<int> _trailsLeftOut = [];

    private readonly PARAM? _erNoise = er.Get(AttackNoise.Param), _ds3Noise = ds3.Get(AttackNoise.Param);
    /// <summary>The noises ported attacks make (<see cref="AttackNoise"/>).</summary>
    private readonly SortedSet<int> _noises = [];

    public string Summary => $"{_behaviors} behaviour rows ({_sharedBehaviors} of them the ones DS3 shares within a weapon class; {_templateBehaviors} more from the templates, {_effectBehaviors} casting ported DS3 effects, " +
                             $"{_bulletBehaviors} firing ported DS3 bullets), {_attacks} attack rows, {_trails} swing trails, " +
                             $"{_noises.Count(n => n >= AttackNoise.FirstNewId)} noises enemies hear as far as in DS3" +
                             (_erNoise is null || _ds3Noise is null ? $" (FAIL: {(_erNoise is null ? "Elden Ring" : "DS3")}'s {AttackNoise.Param} can't be read, so DS3's swings are heard at Elden Ring's distances)" : "") +
                             (_trailsLeftOut.Count > 0 ? $" (effects not converted: {string.Join(", ", _trailsLeftOut)})" : "") +
                             (_otherTable is { _behaviors: > 0 } other ? $"; {other._behaviors} rows effects set off, in {(attackParam == EnemyAttacks ? "people's" : "the enemies'")} table too" : "") +
                             (_openingsLeftOut > 0 ? $"; {_openingsLeftOut} attacks had no place left for an Elden Ring talisman's effect" : "");

    private int _bulletBehaviors;

    /// <summary>
    /// Ports the attack a DS3 bullet deals. Elden Ring-only attack fields start from the attack of an Elden Ring
    /// bullet a player behaviour fires (the first one, by ID), then DS3's fields are laid over it.
    /// </summary>
    public int PortBulletAttack(int ds3Id)
    {
        _bulletAttackBase ??= er.Get("Bullet") is { } bullets
            ? _erBehavior.Rows.Where(r => Convert.ToInt32(r["refType"].Value) == 1).Select(r => bullets[Convert.ToInt32(r["refId"].Value)])
                .Where(b => b is not null).Select(b => _erAttack[Convert.ToInt32(b!["atkId_Bullet"].Value)]).FirstOrDefault(a => a is not null)
            : null;
        int id = PortAttack(ds3Id, _bulletAttackBase);
        // A DS3 weapon's projectile takes its power from the weapon: its attack row has only percentages (Friede's
        // shatter 200% magic, the Moonlight wave 110%) and no attack power of its own. In Elden Ring a bullet's
        // attack only counts the weapon when isAddBaseAtk is set: all 98 Ash of War bullet attacks that have
        // percentages and no power of their own set it (Storm Assault), and the bullet attack the port starts from
        // doesn't, so every such DS3 projectile hit for nothing and built up none of the weapon's frost or bleed.
        if (_attackIds.ContainsKey(ds3Id) && _bulletAttacks.Add(id) && _erAttack[id] is { } row
            && Power(row, "Correction") && !Power(row, "") && ParamDefaults.Cell(row, "isAddBaseAtk") is { } add)
        {
            add.Value = Convert.ChangeType(1, add.Value!.GetType());
            _bulletBaseAttacks++;
        }
        return id;
    }

    private static bool Power(PARAM.Row row, string suffix) =>
        new[] { "atkPhys", "atkMag", "atkFire", "atkThun", "atkDark" }
            .Any(f => ParamDefaults.Cell(row, f + suffix) is { Value: not null } c && Convert.ToDouble(c.Value) > 0);

    private readonly HashSet<int> _bulletAttacks = [];
    private int _bulletBaseAttacks;
    public int BulletBaseAttacks => _bulletBaseAttacks;

    private PARAM.Row? _bulletAttackBase;

    /// <summary>
    /// Copies a DS3 behaviour variation under a new Elden Ring variation ID and returns it (0 if DS3 has none). The
    /// new variation also gets the Elden Ring template's rows for every judge ID DS3 lacks: the moves kept from the
    /// template (Elden Ring-only attacks) look their hits up in the weapon's variation too, and found nothing there.
    /// </summary>
    /// <summary>Where the behaviour rows DS3's map scripts name by ID get their copies: this + the DS3 row ID.</summary>
    public const int ScriptRowBase = 1_600_000_000;

    /// <summary>
    /// A behaviour row DS3's map scripts name by its row ID ("Shoot Bullet", "Create Damaging Object": Carthus's bolt
    /// traps 5810-5846, Grand Archives' curse hands 5210, Crystal Sage's clones 213200010), copied to
    /// <see cref="ScriptRowBase"/> + the DS3 ID with its bullet, attack or SpEffect ported the way an enemy's are.
    /// Returns the new row ID, or -1 when the row or what it names couldn't be ported. Up to 1.0.57x the scripts kept
    /// DS3's IDs, and 55 of the 56 rows they name don't exist in Elden Ring's BehaviorParam (census 2026-11-22).
    /// </summary>
    public int PortScriptRow(int ds3Row)
    {
        if (_scriptRows.TryGetValue(ds3Row, out var done))
            return done;
        int id = ds3Row is > 0 and < int.MaxValue - ScriptRowBase ? ScriptRowBase + ds3Row : -1;
        if (id < 0 || _ds3Behavior[ds3Row] is not { } source)
            return _scriptRows[ds3Row] = -1;
        if (_erBehavior[id] is not null)
            return _scriptRows[ds3Row] = id;
        int refType = Convert.ToInt32(source["refType"].Value), refId = Convert.ToInt32(source["refId"].Value);
        int target = refType switch
        {
            0 => PortAttack(refId),
            1 => Bullets?.Port(refId) ?? -1,
            2 => Effects?.Port(refId) ?? -1,
            _ => -1,
        };
        if (target <= 0)
            return _scriptRows[ds3Row] = -1;
        var row = CopyByName(source, new PARAM.Row(id, $"[DS3 script] {source.Name}", _erBehavior.AppliedParamdef));
        row["refId"].Value = Convert.ChangeType(target, row["refId"].Value!.GetType());
        _erBehavior.Rows.Add(row);
        _erBehavior.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        _behaviors++;
        return _scriptRows[ds3Row] = id;
    }

    private readonly Dictionary<int, int> _scriptRows = new();
    private PARAM.Row? _spellAttackBase;

    /// <summary>
    /// What a DS3 behaviour row names, ported: (Elden Ring reference category, ID) with 0 = attack, 1 = bullet,
    /// 2 = SpEffect, the categories Elden Ring's Magic rows take directly (DS3's spells name a behaviour row where
    /// Elden Ring's name the attack: Soul Greatsword 201374000 -> its AtkParam_Pc row). ID -1 when it can't be ported.
    /// </summary>
    public (int Category, int Id) PortBehaviorTarget(int ds3Row)
    {
        if (_ds3Behavior[ds3Row] is not { } source)
            return (0, -1);
        int refType = Convert.ToInt32(source["refType"].Value), refId = Convert.ToInt32(source["refId"].Value);
        // Elden Ring-only attack fields start from the attack of Elden Ring's first spell that names one directly
        // (Carian Greatsword's kind), as bullet attacks start from a bullet's.
        _spellAttackBase ??= er.Get("Magic")?.Rows.Where(r => ParamDefaults.Int(r, "refCategory1") == 0 && ParamDefaults.Int(r, "refId1") > 0)
            .Select(r => _erAttack[ParamDefaults.Int(r, "refId1")]).FirstOrDefault(a => a is not null);
        return (refType, refId <= 0 ? -1 : refType switch
        {
            0 => _ds3Attack[refId] is null ? -1 : PortAttack(refId, _spellAttackBase),
            1 => Bullets?.Port(refId) ?? -1,
            2 => Effects?.Port(refId) ?? -1,
            _ => -1,
        });
    }

    public int PortVariation(int ds3Variation, int templateVariation = 0, int? newVariation = null)
    {
        if (_variations.TryGetValue((ds3Variation, templateVariation), out var done))
            return done;
        return _variations[(ds3Variation, templateVariation)] = PortNewVariation(ds3Variation, templateVariation, newVariation);
    }

    private readonly Dictionary<(int, int), int> _variations = new();

    /// <summary>A variation without any row, for a character DS3 gives none (both games ship such characters): its hits do nothing.</summary>
    public int NoAttacks(int wanted)
    {
        if (!_noAttacks.TryGetValue(wanted, out int variation))
            _noAttacks[wanted] = variation = ChooseVariation(UsedVariations(), wanted);
        return variation;
    }

    private readonly Dictionary<int, int> _noAttacks = new();

    private HashSet<int> UsedVariations() =>
        [.. _erBehavior.Rows.Select(r => Convert.ToInt32(r["variationId"].Value)), .. _noAttacks.Values];

    /// <summary>The variation a ported attack set gets: the first free one of the ten from <paramref name="wanted"/>
    /// (never above <see cref="MaxVariation"/>), else the first free one from 9001. Never a round hundred: the game takes what a
    /// weapon's variation lacks from there, so one ported weapon's attacks would answer for a hundred others.</summary>
    public static int ChooseVariation(IReadOnlySet<int> used, int? wanted) =>
        Enumerable.Range(0, 10).Select(k => wanted + k).OfType<int>()
            .FirstOrDefault(v => v > 0 && v <= MaxVariation && !used.Contains(v), 0) is > 0 and var own
            ? own
            : Enumerable.Range(9000, 1000).First(v => v % 100 != 0 && !used.Contains(v));

    private static int Judge(PARAM.Row row) => Convert.ToInt32(row["behaviorJudgeId"].Value);

    /// <summary>
    /// Both games look a hit's behaviour row up by its row ID, not by its variationId / behaviorJudgeId fields:
    /// prefix * 100,000,000 + variation * 1000 + judge. The prefix is 1 for a player weapon's ordinary hits (TAE judge
    /// 0-999), 2 for every enemy row, and in Elden Ring 3, 4, 6 and 7 for Ash of War and special rows, which a move
    /// asks for with a four-digit TAE judge (vanilla a613 plays judge 3830 and the row is 300000830, variation 0,
    /// judge field 830). Builds 1.0.183-1.0.271 numbered every ported row variation * 1000 + judge, prefix 0, where
    /// the game never looks: no ported weapon's hit or projectile and no ported enemy's attack found its row, so DS3
    /// weapons dealt no damage and DS3 enemies could not hurt the player.
    /// </summary>
    public const int PrefixUnit = 100_000_000;

    /// <summary>
    /// The highest behaviour variation either game uses is five digits (Elden Ring 91000, DS3 99900): variation * 1000
    /// + judge must stay below one prefix unit. Builds up to 1.0.368 gave every ported enemy its new character ID * 100
    /// (Pontiff c7105 = 710500), so its rows (910500010...) sat where the prefix digit belongs: no ported DS3 enemy's
    /// hit found its attack row and none could hurt the player.
    /// </summary>
    public const int MaxVariation = PrefixUnit / 1000 - 1;

    /// <summary>The prefix of a row numbered the games' way, else -1 (the few shared rows numbered on their own).</summary>
    public static int Prefix(PARAM.Row row)
    {
        long rest = row.ID - (Convert.ToInt64(row["variationId"].Value) * 1000 + Judge(row));
        return rest >= 0 && rest % PrefixUnit == 0 ? (int)(rest / PrefixUnit) : -1;
    }

    /// <summary>The row ID the game computes for a hit, or -1 when it does not fit a row ID.</summary>
    public static int RowId(int prefix, int variation, int judge)
    {
        if (variation > MaxVariation)
            return -1;
        long id = (long)prefix * PrefixUnit + (long)variation * 1000 + judge;
        return id is > 0 and <= int.MaxValue ? (int)id : -1;
    }

    /// <summary>DS3 attack numbers this port gives another number (<see cref="AttackNumbers"/>); empty for enemies.</summary>
    public IReadOnlyDictionary<int, int> Moved { get; set; } = new Dictionary<int, int>();

    /// <summary>The attack numbers DS3's weapons have rows for.</summary>
    public HashSet<int> Ds3Numbers() => _ds3Behavior.Rows.Where(r => Prefix(r) == MainPrefix).Select(Judge).ToHashSet();

    /// <summary>
    /// The DS3 rows a variation answers with. A weapon's lacks what its class shares (<see cref="AttackNumbers.WithShared"/>); an
    /// enemy's has all it uses (DS3 +0x8a8923 and Elden Ring +0x4cff5e look an enemy's row up once and nowhere else).
    /// </summary>
    private List<PARAM.Row> Ds3Rows(int variation) => attackParam == EnemyAttacks
        ? [.. _ds3ByVariation[variation]]
        : AttackNumbers.WithShared(v => _ds3ByVariation[v], Judge, variation);

    /// <summary>
    /// DS3's rows by variation, only those numbered so that the game finds them for a move (<see cref="Prefix"/>). About thirty name a
    /// variation under a number of their own, because an effect or a script asks for them by it (SpEffectParam behaviorId: the Jailers'
    /// drain 1090, Vordt's breath 1040; <see cref="PortScriptRow"/>). Taken as a move's, the Jailer's 3003 started a second drain,
    /// and High Lord Wolnir's attack 700 was his miasma's projectile, which comes first in the file.
    /// </summary>
    private ILookup<int, PARAM.Row> _ds3ByVariation => _ds3Variations ??= _ds3Behavior.Rows.Where(r => Prefix(r) == MainPrefix)
        .ToLookup(r => Convert.ToInt32(r["variationId"].Value));
    private ILookup<int, PARAM.Row>? _ds3Variations;

    /// <summary>Judges (1-999) that no row of either game's behaviour param uses, lowest first.</summary>
    public List<int> FreeJudges()
    {
        var used = _erBehavior.Rows.Concat(_ds3Behavior.Rows).Select(Judge).ToHashSet();
        return [.. Enumerable.Range(1, 999).Where(j => !used.Contains(j))];
    }

    /// <summary>Gives a ported variation a second row for one of its judges, under a judge of its own (a copy of the
    /// first, e.g. the row that names a bullet). False when the variation has no such row or the new one exists.</summary>
    public bool AliasJudge(int variation, int judge, int alias)
    {
        int from = RowId(MainPrefix, variation, Moved.GetValueOrDefault(judge, judge)), to = RowId(MainPrefix, variation, alias);
        if (variation <= 0 || from < 0 || to < 0 || _erBehavior[from] is not { } source || _erBehavior[to] is not null)
            return false;
        var row = CopyRow(source, to);
        row["behaviorJudgeId"].Value = Convert.ChangeType(alias, row["behaviorJudgeId"].Value!.GetType());
        _erBehavior.Rows.Add(row);
        _erBehavior.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return true;
    }

    // The prefix this param's rows of real variations carry: 1 in BehaviorParam_PC, 2 in BehaviorParam.
    private int MainPrefix => _mainPrefix ??= _erBehavior.Rows.Where(r => Convert.ToInt32(r["variationId"].Value) > 0).Select(Prefix)
        .Where(p => p > 0).GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(1);

    private int? _mainPrefix;

    private int PortNewVariation(int ds3Variation, int templateVariation, int? newVariation)
    {
        var rows = ds3Variation <= 0 ? [] : Ds3Rows(ds3Variation);
        if (rows.Count == 0)
            return 0;
        _sharedBehaviors += rows.Count(r => Convert.ToInt32(r["variationId"].Value) != ds3Variation);
        // The template's own rows, then its base variation's (XX00, which the game falls back to) for judges it lacks.
        // Keyed by prefix and judge: a variation holds the same judge under several prefixes (ordinary hit 1, Ash of
        // War 3, ...), and each copy must keep its own.
        var templateRows = new Dictionary<(int Prefix, int Judge), PARAM.Row>();
        if (templateVariation > 0)
            foreach (var v in new[] { templateVariation, templateVariation / 100 * 100 }.Distinct())
                foreach (var r in _erBehavior.Rows.Where(r => Convert.ToInt32(r["variationId"].Value) == v && Prefix(r) > 0))
                    templateRows.TryAdd((Prefix(r), Judge(r)), r);
        var used = UsedVariations();
        // Weapons take the first free variation from 9000; an enemy asks for its own (its new character ID * 10, the
        // way Elden Ring numbers enemy variations: c3570 Godskin Noble = 35700) and takes the next free one of its ten
        // (a second DS3 NpcParam row of the same character, or an Elden Ring variation such as 70000 or 71000).
        int variation = ChooseVariation(used, newVariation);
        var ds3Judges = new HashSet<(int Prefix, int Judge)>();
        foreach (var source in rows)
        {
            // The same prefix in both games: 1 for weapons, 2 for enemies.
            int ds3Judge = Judge(source), judge = Moved.GetValueOrDefault(ds3Judge, ds3Judge);
            int prefix = MainPrefix, id = RowId(prefix, variation, judge);
            ds3Judges.Add((prefix, judge));
            if (id < 0 || _erBehavior[id] is not null)
                continue;
            // None under a number that means another attack in Elden Ring (AttackNumbers).
            var templateRow = judge == ds3Judge ? templateRows.GetValueOrDefault((prefix, judge)) : null;
            int refType = Convert.ToInt32(source["refType"].Value);
            PARAM.Row row;
            if (refType == 0)
            {
                row = CopyByName(source, new PARAM.Row(id, source.Name ?? "", _erBehavior.AppliedParamdef));
                // Elden Ring-only attack fields start from the template's attack for this judge (or any of its attacks).
                var baseAttack = TemplateAttack(templateRow)
                                 ?? templateRows.OrderBy(t => t.Key).Select(t => TemplateAttack(t.Value)).FirstOrDefault(a => a is not null);
                row["refId"].Value = Convert.ChangeType(PortAttack(Convert.ToInt32(source["refId"].Value), baseAttack), row["refId"].Value!.GetType());
            }
            // SpEffects (2): the DS3 effect ported under its new ID (weapon art buffs).
            else if (refType == 2 && Effects?.Port(Convert.ToInt32(source["refId"].Value)) is > 0 and var effect)
            {
                row = CopyByName(source, new PARAM.Row(id, source.Name ?? "", _erBehavior.AppliedParamdef));
                row["refId"].Value = Convert.ChangeType(effect, row["refId"].Value!.GetType());
                _effectBehaviors++;
            }
            // Bullets (1): the DS3 bullet ported under its new ID (the Moonlight Greatsword's wave).
            else if (refType == 1 && Bullets?.Port(Convert.ToInt32(source["refId"].Value)) is > 0 and var bullet)
            {
                row = CopyByName(source, new PARAM.Row(id, source.Name ?? "", _erBehavior.AppliedParamdef));
                row["refId"].Value = Convert.ChangeType(bullet, row["refId"].Value!.GetType());
                _bulletBehaviors++;
            }
            // Unported bullets and SpEffects are DS3 IDs, which name unrelated Elden Ring bullets and effects (or
            // none): the template's row for the same judge stands in, else the row is left out.
            else if (templateRow is not null)
                row = CopyRow(templateRow, id);
            else
                continue;
            row["variationId"].Value = Convert.ChangeType(variation, row["variationId"].Value!.GetType());
            row["behaviorJudgeId"].Value = Convert.ChangeType(judge, row["behaviorJudgeId"].Value!.GetType());
            _erBehavior.Rows.Add(row);
            _behaviors++;
        }
        foreach (var ((prefix, judge), er) in templateRows.OrderBy(t => t.Key))
        {
            int id = RowId(prefix, variation, judge);
            if (ds3Judges.Contains((prefix, judge)) || judge < 0 || judge >= 1000 || id < 0 || _erBehavior[id] is not null)
                continue;
            var row = CopyRow(er, id);
            row["variationId"].Value = Convert.ChangeType(variation, row["variationId"].Value!.GetType());
            _erBehavior.Rows.Add(row);
            _templateBehaviors++;
        }
        _erBehavior.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return variation;
    }

    private int _templateBehaviors, _sharedBehaviors;

    private PARAM.Row CopyRow(PARAM.Row from, int id)
    {
        var row = new PARAM.Row(id, from.Name ?? "", _erBehavior.AppliedParamdef);
        for (int i = 0; i < row.Cells.Count; i++)
            row.Cells[i].Value = from.Cells[i].Value is byte[] b ? b.Clone() : from.Cells[i].Value;
        return row;
    }

    private readonly Dictionary<int, int> _attackIds = new();

    private PARAM.Row? TemplateAttack(PARAM.Row? behavior) =>
        behavior is not null && Convert.ToInt32(behavior["refType"].Value) == 0 ? _erAttack[Convert.ToInt32(behavior["refId"].Value)] : null;

    /// <summary>The enemies' attacks (weapons use AtkParam_Pc).</summary>
    private const string EnemyAttacks = "AtkParam_Npc", EnemyBehaviors = "BehaviorParam", PlayerAttacks = "AtkParam_Pc", PlayerBehaviors = "BehaviorParam_PC";

    private object?[]? _usualAttack;

    private int PortAttack(int ds3Id, PARAM.Row? erBase = null)
    {
        if (ds3Id <= 0 || _ds3Attack[ds3Id] is not { } source)
            return ds3Id;
        if (_attackIds.TryGetValue(ds3Id, out var mapped))
            return mapped;
        int id = _erAttack[ds3Id] is null ? ds3Id : 700_000_000 + ds3Id % 100_000_000;
        while (_erAttack[id] is not null)
            id++;
        // The fields DS3 lacks. A weapon's start from an attack of the template weapon (isAddBaseAtk, regain, decals,
        // dmgLevel_vsPlayer...). An enemy's start from the usual values: the template's attack is another creature's, and
        // up to 1.0.119x its status build-up (five times the usual on 805 attacks of eight characters), its shockwaves that
        // miss whoever is in the air and its parry reach came along. Then every DS3 field is laid over it.
        var row = new PARAM.Row(id, source.Name ?? "", _erAttack.AppliedParamdef);
        if (attackParam == EnemyAttacks)
            ParamDefaults.Fill(row, _usualAttack ??= ParamDefaults.Common(_erAttack));
        else if (erBase is not null && StructurallyEqual(erBase, row))
            for (int i = 0; i < row.Cells.Count; i++)
                row.Cells[i].Value = erBase.Cells[i].Value is byte[] b ? b.Clone() : erBase.Cells[i].Value;
        var template = row.Cells.Select(c => c.Value is byte[] b ? b.Clone() : c.Value).ToArray();
        row = CopyByName(source, row);
        KeepEldenRingMeaning(row, template);
        HitKinds.Attack(source, row);
        foreach (var (from, to) in new[] { ("spawnAiSoundId", "AppearAiSoundId"), ("HitAiSoundId", "HitAiSoundId") })
        {
            int noise = AttackNoise.Port(_erNoise, _ds3Noise, ParamDefaults.Int(source, from));
            ParamDefaults.Set(row, to, noise);
            if (noise > 0)
                _noises.Add(noise);
        }
        if (attackParam == EnemyAttacks)
            SetBloodDecals(source, row);
        if (GroundMarks.IdFor(ParamDefaults.Int(source, "decalId1")) is { } mark)
            ParamDefaults.Set(row, "decalId1", mark);
        // The second half of the status rates (0x196): DS3 has it on the player's attacks; its enemies' rows say 0, which no
        // Elden Ring attack of an enemy does.
        ParamDefaults.Set(row, "statusAilmentAtkPowerCorrectRate_byPoint", ParamDefaults.Int(source, "darkSpCorrection") is > 0 and var points ? points : 100);
        ParamDefaults.Set(row, "isDisableBothHandsAtkBonus", NoBothHandsBonus(source) ? 1 : 0);
        // The stats an art's attack scales with instead of its weapon's.
        if (_scaling.Port(ParamDefaults.Int(source, "atkElementCorrectId")) is { } stats)
            ParamDefaults.Set(row, "overwriteAttackElementCorrectId", stats);
        _trails += SwingTrails.Write(row, SwingTrails.OfAttack(source), Trails, _trailsLeftOut);
        // DS3 names these spEffect0-4, Elden Ring spEffectId0-4: what a hit gives, to whom it hits (frost, poison) or to who
        // strikes: a point for the hits in a row that Pontiff's rings count (2,700 attacks), Aldrich's Ruby and Sapphire on
        // critical hits, the health the Butcher Knife, Eleonora and Lifehunt Scythe steal. Up to PR #682 a weapon's
        // attack kept only the ones that build up a status, so all of these did nothing.
        // The template's own hit effects (its status build-up) don't belong to the DS3 weapon.
        for (int i = 0; i < 5; i++)
            if (row[$"spEffectId{i}"] is { } cleared)
                cleared.Value = Convert.ChangeType(-1, cleared.Value!.GetType());
        if (Effects is not null)
            for (int i = 0; i < 5; i++)
                if (source[$"spEffect{i}"] is { } from && row[$"spEffectId{i}"] is { } to && Convert.ToInt32(from.Value) > 0
                    && Effects.Port(Convert.ToInt32(from.Value)) is > 0 and var effect)
                    to.Value = Convert.ChangeType(effect, to.Value!.GetType());
        if (attackParam != EnemyAttacks && erBase is not null)
            KeepOpenings(erBase, row);
        _erAttack.Rows.Add(row);
        _erAttack.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        _attacks++;
        return _attackIds[ds3Id] = id;
    }

    /// <summary>
    /// Whether two hands on the weapon add nothing to this attack: 0x18A, third bit. DS3's def calls six bits "0x18A" and this is
    /// the first of them. Both programs read it where they work out the strength that counts (DS3 +0x630a57, Elden Ring
    /// +0x691808). DS3 sets it on weapon arts, falling attacks and critical hits. Up to PR 692 ported attacks had the
    /// template's: 416 of 1,618 gained from two hands where DS3's don't, 37 the other way round.
    /// </summary>
    internal static bool NoBothHandsBonus(PARAM.Row ds3Attack) => ParamDefaults.Int(ds3Attack, "0x18A") != 0;

    /// <summary>
    /// The effects Elden Ring puts on the hits of every weapon for something its owner may wear or have cast: each waits for a
    /// state and does nothing without it (350501 and 350601 for the Assassin's daggers and 20382301 for the Blade of Mercy on
    /// critical hits, 1665 and 1667 for the end of Determination). A DS3 weapon's hits get them too, or those talismans would
    /// work with Elden Ring's weapons only. Where DS3 has one for the same state, DS3's stays: its Ruby and Sapphire are the
    /// daggers' states 288 and 289.
    /// </summary>
    private void KeepOpenings(PARAM.Row template, PARAM.Row row)
    {
        var effects = er.Get("SpEffectParam");
        int Waits(int id) => effects?[id] is { } effect ? ParamDefaults.Int(effect, "invocationConditionsStateChange1") : 0;
        _openings ??= Openings(_erAttack.Rows.Where(r => !_attackIds.ContainsValue(r.ID)), Waits);
        if (!AddOpenings(template, row, _openings, Waits))
            _openingsLeftOut++;
    }

    /// <summary>Those effects and how many attacks have each.</summary>
    internal static Dictionary<int, int> Openings(IEnumerable<PARAM.Row> attacks, Func<int, int> waits) =>
        attacks.SelectMany(r => HitEffects(r).Distinct()).GroupBy(id => id).Where(g => g.Count() >= OpeningUsers && waits(g.Key) > 0).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>Gives a hit the template's openings it lacks. False when not all found a place: five are all there are.</summary>
    internal static bool AddOpenings(PARAM.Row template, PARAM.Row row, IReadOnlyDictionary<int, int> openings, Func<int, int> waits)
    {
        var states = HitEffects(row).Select(waits).ToHashSet();
        // The talismans' first; no art of a DS3 weapon needs Determination's, which nearly every attack has.
        foreach (var opening in HitEffects(template).Where(id => openings.ContainsKey(id) && !states.Contains(waits(id))).OrderBy(id => openings[id]))
        {
            int free = Enumerable.Range(0, 5).FirstOrDefault(i => ParamDefaults.Int(row, $"spEffectId{i}") <= 0, -1);
            if (free < 0)
                return false;
            ParamDefaults.Set(row, $"spEffectId{free}", opening);
        }
        return true;
    }

    /// <summary>How many of the player's attacks have such an effect: 265 critical hits the rarest; a weapon's own are on 56 at most.</summary>
    internal const int OpeningUsers = 100;

    private Dictionary<int, int>? _openings;
    private int _openingsLeftOut;

    private static IEnumerable<int> HitEffects(PARAM.Row attack) =>
        Enumerable.Range(0, 5).Select(i => ParamDefaults.Int(attack, $"spEffectId{i}")).Where(id => id > 0);

    private static bool StructurallyEqual(PARAM.Row a, PARAM.Row b) => a.Cells.Count == b.Cells.Count;

    /// <summary>
    /// Attack fields both games name alike but where DS3's values mean something else (or nothing) in Elden Ring.
    /// Copied by name, every ported row (all ported enemies and weapons) carried decalId1 0 / decalId2 100 (DS3 decal
    /// rows; vanilla Elden Ring uses -1 or 4366xx), regainableSlotId 0/1 (vanilla always -1), atkAttribute 4 (vanilla
    /// 0-3, 254) and spAttribute 1-9 (DS3's element enum; Elden Ring's is 0, 10-26, 254). The decals and the slot keep the
    /// template or default value instead; what kind of hit it is comes from DS3's numbers (<see cref="HitKinds"/>).
    /// </summary>
    internal static void KeepEldenRingMeaning(PARAM.Row row, object?[] template)
    {
        void Keep(string name, Func<int, bool> invalid)
        {
            int i = row.Cells.ToList().FindIndex(c => c.Def.InternalName == name);
            if (i < 0 || row.Cells[i].Value is null || !invalid(Convert.ToInt32(row.Cells[i].Value)))
                return;
            row.Cells[i].Value = template[i];
        }
        Keep("decalId1", v => v >= 0);
        Keep("decalId2", v => v >= 0);
        Keep("regainableSlotId", v => v >= 0);
    }

    private readonly ScalingStats _scaling = new(ds3.Get("AttackElementCorrectParam"), er.Get("AttackElementCorrectParam"));

    /// <summary>
    /// The blood an enemy's hit leaves on what it hits. DS3's decalId1 and decalId2 are Elden Ring's decalBaseId1 and
    /// decalBaseId2: both games' usual pair is 0 and 100 (2,749 of DS3's 4,198 enemy attacks, 8,962 of Elden Ring's
    /// 12,855), and -1 and -1 where a hit leaves none (projectiles, breath). DS3's 200 to 209, its larger splash, is 0 in
    /// Elden Ring; the few elemental scorches (8,010,520...) are <see cref="GroundMarks"/>.
    /// </summary>
    internal static void SetBloodDecals(PARAM.Row ds3Attack, PARAM.Row row)
    {
        ParamDefaults.Set(row, "decalBaseId1", ParamDefaults.Int(ds3Attack, "decalId1") is >= 0 and < 1000 ? 0 : -1);
        ParamDefaults.Set(row, "decalBaseId2", ParamDefaults.Int(ds3Attack, "decalId2") is > 0 and < 1000 ? 100 : -1);
    }

    /// <summary>
    /// DS3 field names (Paramdex DS3 ATK_PARAM_ST) that Elden Ring's Paramdex def spells differently. Everything else
    /// matches ignoring case (DS3 "Hit0_Radius", "AtkPhys", "HitSourceType" = Elden Ring "hit0_Radius", "atkPhys",
    /// "hitSourceType"). Before this, names were matched case-sensitively and only 21 of DS3's 189 attack fields were
    /// copied: every ported hit had radius 0, no attack power and default dummy polys, so DS3 weapons hit nothing (not
    /// enemies, not walls).
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> Aliases = BuildAliases();

    private static Dictionary<string, string> BuildAliases()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Blowing"] = "blowingCorrection",
            ["damageLevel"] = "dmgLevel",
            ["DefMaterial"] = "defSeMaterial1",
            // What flies off a guard: DS3 keeps it in the field Paramdex calls defMaterialVal0 (0x180, Elden Ring's
            // defSfxMaterial1), with the same numbers on all 29 guards that have a block sound. DefSfxMaterial (0x7B) is 0
            // on every row; ported from there, no enemy's shield or blade threw sparks when it blocked.
            ["defMaterialVal0"] = "defSfxMaterial1",
            ["defMaterialVal1"] = "defSeMaterial2",
            ["defMaterialVal2"] = "defSfxMaterial2",
            // How much of the status build-up, and of what a hit's effects do, an attack carries (0x18C to 0x192, read by the
            // same code in both programs: DS3 +0x9fc67e, Elden Ring +0x4f5677). DS3 halves them on 344 of the player's
            // attacks (weapons in both hands, off-hand swings) and gives 490 none; ported attacks had the template's.
            ["physSpCorrection"] = "statusAilmentAtkPowerCorrectRate",
            ["magSpCorrection"] = "spEffectAtkPowerCorrectRate_byPoint",
            ["fireSpCorrection"] = "spEffectAtkPowerCorrectRate_byRate",
            ["thunSpCorrection"] = "spEffectAtkPowerCorrectRate_byDmg",
            ["atkPowForSfxSe"] = "atkPow_forSfx",
            ["atkDirForSfxSe"] = "atkDir_forSfx",
            // Paramdex's DS3 name is a guess. Both programs read this bit of the row (0x18A, second bit; 1 when an attack
            // has no row) in one place: a character in the parry window of its move (JumpTable 119, on DS3's parry moves
            // only) turns the attack that reaches it aside when the bit is 0 (DS3 +0x88225b, Elden Ring +0x44b201,
            // 2026-12-24). DS3 has it 0 on 348 enemy attacks (Gundyr, Pontiff, the Farron Follower, the Millwood knights)
            // and on 2,141 of the player's 4,687, not on whips or great weapons in two hands. Ported attacks had the
            // template's.
            ["IsChargeAtk3"] = "isDisableParry",
            // How a hit staggers a player, where that differs from what it does to anyone else: on 1,806 of the player's attacks,
            // which invaders and other people hit you with too, and on no enemy's. A dagger's light blow staggers an enemy a
            // little (1) and a player hard (3), a sword's charged one 2 and 5. The def has no name for the byte; Elden Ring's row
            // has this one there, and its program takes it instead of the level when it isn't 0 and the target is a player
            // (+0x691520). Up to PR 692 every ported attack said 0.
            ["0x18B"] = "dmgLevel_vsPlayer",
            // The kind of a critical hit's damage: the same byte, on the same moves (500 to 508) in both games.
            ["0x195"] = "throwDamageAttribute",
        };
        for (int i = 0; i < 16; i++)
            map[$"hit{i}_Priority"] = $"hti{i}_Priority";
        // The swing trails (Hit<N>_VfxId, DummyPolyId) and spEffect0-4 name effects and are ported by ID in PortAttack.
        return map;
    }

    private static PARAM.Row CopyByName(PARAM.Row from, PARAM.Row to)
    {
        // Only names a paramdef uses once: unnamed padding fields share names like "0x81". Names match ignoring case
        // (Paramdex's DS3 defs capitalise many fields Elden Ring's don't), plus the renames in Aliases.
        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in Unique(from))
            // Paramdex's DS3 def types the guard materials signed: the Lothric Knight's spear guard reads -127 where the
            // same row's defMaterialVal0 says 129 (metal), and lost its block sound as out of range.
            fields.TryAdd(Aliases.TryGetValue(c.Def.InternalName, out var renamed) ? renamed : c.Def.InternalName,
                c.Value is sbyte material and < -1 && c.Def.InternalName is "DefMaterial" ? unchecked((byte)material) : c.Value);
        foreach (var cell in Unique(to))
        {
            if (!fields.TryGetValue(cell.Def.InternalName, out var value) || value is null || cell.Value is null)
                continue;
            try
            {
                cell.Value = value switch
                {
                    byte[] bytes => bytes.Clone(),
                    // The same byte: Paramdex's DS3 def types GuardCutCancelRate unsigned (246, 236, 216), Elden Ring's
                    // signed (-10, -20, -40). 159 enemy attacks that go through a guard lost it as out of range.
                    byte b when cell.Value is sbyte => unchecked((sbyte)b),
                    _ => Convert.ChangeType(value, cell.Value.GetType()),
                };
            }
            catch (Exception e) when (e is InvalidCastException or OverflowException or FormatException)
            {
                // Same name, different meaning or range in Elden Ring: leave the default.
            }
        }
        return to;
    }

    private static IEnumerable<PARAM.Cell> Unique(PARAM.Row row) =>
        row.Cells.GroupBy(c => c.Def.InternalName, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.Single());
}

/// <summary>Walks an HKLib object graph (public fields, lists) and copies objects.</summary>
public static class HavokGraph
{
    public static List<IHavokObject> All(IHavokObject root)
    {
        var seen = new HashSet<IHavokObject>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<IHavokObject>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var obj = stack.Pop();
            if (!seen.Add(obj))
                continue;
            foreach (var field in obj.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var value = field.GetValue(obj);
                if (value is IHavokObject child)
                    stack.Push(child);
                else if (value is IList list)
                    foreach (var item in list)
                        if (item is IHavokObject listed)
                            stack.Push(listed);
            }
        }
        return seen.ToList();
    }

    public static T ShallowCopy<T>(T source) where T : class
    {
        var copy = (T)Activator.CreateInstance(source.GetType())!;
        foreach (var field in source.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            field.SetValue(copy, field.GetValue(source));
        return copy;
    }
}
