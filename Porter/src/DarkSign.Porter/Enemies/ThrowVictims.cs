using DarkSign.Porter.Havok;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// The player's side of a DS3 grab: held, dying in the enemy's hands, struggling and getting free. ThrowParam names one
/// number for all of it (defAnimId, 70540 for the Dancer's grab), and both games' player graphs work the same way with it:
/// the machine Throw_SM has a state for each part, each a parametric blend whose children carry that number as their weight,
/// and the script sets the blend's variable ThrowID to it (c0000.hks Throw_Activate, ThrowID = env(273)):
/// <list type="bullet">
/// <item>ThrowDefBase_Blend: N, held;</item>
/// <item>ThrowDeath_Blend: N + 1, then ThrowDeathIdle_Blend: N + 2;</item>
/// <item>ThrowEscape_Blend: N + 3 and ThrowDefHold_Blend: N + 4, only for the grabs the player can struggle out of
/// (SetThrowDefBlendWeight asks whether N + 4 exists).</item>
/// </list>
/// Elden Ring's player has 94 such numbers of its own creatures, and the same number is another creature's: DS3's 70540
/// is the Dancer lifting the player, Elden Ring's an omen's. Up to 1.0.119x a ported grab held the player in a pose of the
/// template enemy's, or Elden Ring's most common one, wherever DS3's enemy had its hands.
/// <para>
/// DS3's moves now come along under N + <see cref="Shift"/> (72010 to 73164, unused in Elden Ring's a00.tae and graph): the
/// clips in a section of their own, which entries in a00.tae play (as <see cref="Maps.PlayerEventAnims"/> does, seen
/// working in 1.0.857), and a child in each blend cloned from one of Elden Ring's. No state or event name is new, so the
/// game's name lists stay as they are. Community method for new player clips (RULE 3): The12thAvenger's
/// ERClipGeneratorTool; Themyys, Introduction to Moveset Modding.
/// </para>
/// </summary>
public static class ThrowVictims
{
    public const int Shift = 2000;

    /// <summary>Behaviour animation IDs and animation files kept free for the moves (56 grabs make 199).</summary>
    public const int Reserve = 230;

    public const int Held = 0, Death = 1, DeathIdle = 2, Escape = 3, Struggle = 4;

    /// <summary>The blend of each part and what its selectors are called before the number ("ThrowDeath70540_CMSG").</summary>
    public static readonly IReadOnlyList<(string Blend, string Prefix)> Parts =
        [("ThrowDefBase_Blend", "Throw"), ("ThrowDeath_Blend", "ThrowDeath"), ("ThrowDeathIdle_Blend", "ThrowDeathIdle"), ("ThrowEscape_Blend", "ThrowEscape"), ("ThrowDefHold_Blend", "ThrowDefHold")];

    public static int NewId(int ds3) => ds3 + Shift;

    /// <summary>The victim numbers of DS3's grabs: a character (AtkChrId) on the player (DefChrId 0).</summary>
    public static SortedSet<int> Wanted(PARAM? ds3Throws) => ds3Throws is null ? [] :
        new(ds3Throws.Rows.Where(r => ParamDefaults.Int(r, "AtkChrId") > 0 && ParamDefaults.Int(r, "DefChrId") == 0)
            .Select(r => ParamDefaults.Int(r, "defAnimId")).Where(id => id > 0));

    /// <param name="Throw">DS3's number for the grab.</param>
    /// <param name="Ds3Anim">The DS3 animation that part plays.</param>
    public sealed record Move(int Throw, int Part, int Ds3Anim, bool Looping)
    {
        public int NewThrow => NewId(Throw);
        public int NewAnim => NewId(Throw) + Part;
    }

    /// <summary>
    /// The moves to bring over, as DS3's graph names them. A grab without a death or death pose of its own (70530 has no
    /// 70532) takes the nearest number's: the blend would otherwise mix its two neighbours' into one body.
    /// </summary>
    public static List<Move> Plan(IEnumerable<int> wanted, IReadOnlyDictionary<string, (int AnimId, bool Looping)> selectors)
    {
        var numbers = wanted.Order().ToList();
        var moves = new List<Move>();
        for (int part = 0; part < Parts.Count; part++)
        {
            var own = numbers.Select(n => (Number: n, Found: selectors.TryGetValue($"{Parts[part].Prefix}{n}_CMSG", out var s), Selector: s)).ToList();
            var with = own.Where(o => o.Found).ToList();
            foreach (var o in own)
                if (o.Found)
                    moves.Add(new Move(o.Number, part, o.Selector.AnimId, o.Selector.Looping));
                else if (part is Death or DeathIdle && with.Count > 0)
                {
                    var near = with.MinBy(w => Math.Abs(w.Number - o.Number));
                    moves.Add(new Move(o.Number, part, near.Selector.AnimId, near.Selector.Looping));
                }
        }
        return moves;
    }

    /// <summary>
    /// Adds a child for each move to its blend. Returns the moves that got one; a line per problem goes to
    /// <paramref name="lines"/>.
    /// </summary>
    public static List<Move> AddChildren(IHavokObject root, IEnumerable<Move> moves, ref int nextInternalId, List<string> lines)
    {
        var all = HavokGraph.All(root);
        var blends = all.OfType<hkbBlenderGenerator>().Where(b => b.m_name is not null).GroupBy(b => b.m_name!).ToDictionary(g => g.Key, g => g.First());
        var strings = all.OfType<hkbBehaviorGraphStringData>().FirstOrDefault();
        var added = new List<Move>();
        foreach (var group in moves.GroupBy(m => m.Part))
        {
            var (blendName, prefix) = Parts[group.Key];
            var donor = blends.GetValueOrDefault(blendName)?.m_children.FirstOrDefault(c => c?.m_generator is CustomManualSelectorGenerator { m_generators: [hkbClipGenerator, ..] });
            if (donor?.m_generator is not CustomManualSelectorGenerator donorSelector || donorSelector.m_generators[0] is not hkbClipGenerator donorClip)
            {
                lines.Add($"  FAIL Elden Ring's player graph has no {blendName} with a clip to clone; {group.Count()} moves left out");
                continue;
            }
            var children = blends[blendName].m_children;
            foreach (var move in group)
            {
                if (children.Any(c => c is not null && c.m_weight == move.NewThrow))
                {
                    lines.Add($"  FAIL {move.Throw}: {blendName} already has a child {move.NewThrow}");
                    continue;
                }
                if (nextInternalId > ClipBudget.Limit)
                {
                    lines.Add($"  FAIL {move.Throw}: the behaviour's animation IDs are used up ({ClipBudget.Limit})");
                    continue;
                }
                var name = $"a000_{move.NewAnim:D6}";
                var clip = HavokGraph.ShallowCopy(donorClip);
                clip.m_name = donorClip.m_name is { } clipName && donorClip.m_animationName is { } oldName ? clipName.Replace(oldName, name, StringComparison.Ordinal) : name;
                clip.m_animationName = name;
                if (strings is not null && strings.m_animationNames.Count == nextInternalId)
                    strings.m_animationNames.Add(strings.m_animationNames.FirstOrDefault(n => n is not null && n.EndsWith(donorClip.m_animationName + ".hkx", StringComparison.OrdinalIgnoreCase)) is { } path
                        ? path[..^(donorClip.m_animationName!.Length + 4)] + name + ".hkx" : name + ".hkx");
                clip.m_animationInternalId = checked((short)nextInternalId++);
                clip.m_mode = move.Looping ? hkbClipGenerator.PlaybackMode.MODE_LOOPING : hkbClipGenerator.PlaybackMode.MODE_SINGLE_PLAY;
                var selector = HavokGraph.ShallowCopy(donorSelector);
                selector.m_name = $"{prefix}{move.NewThrow}_CMSG";
                selector.m_animId = move.NewAnim;
                selector.m_generators = [clip];
                var child = HavokGraph.ShallowCopy(donor);
                child.m_weight = move.NewThrow;
                child.m_generator = selector;
                // A parametric blend's children stand in the order of their weights.
                int at = children.FindIndex(c => c is not null && c.m_weight > move.NewThrow);
                children.Insert(at < 0 ? children.Count : at, child);
                added.Add(move);
            }
        }
        return added;
    }

    /// <summary>How Elden Ring's own victim entries are written: what DS3's events are fitted to.</summary>
    public sealed class ErStyle
    {
        public const int First = 70000, Last = 70999;

        public required IReadOnlyDictionary<int, int> Lengths { get; init; }
        public required IReadOnlyDictionary<int, TAE.EventGroup> Groups { get; init; }
        public required IReadOnlySet<int> Flags { get; init; }
        public required IReadOnlySet<int> SpEffects { get; init; }
        public required IReadOnlySet<(int Kind, int Id)> Sounds { get; init; }
        /// <summary>A sound event of each kind, and one of the player's voice (its second field is 255).</summary>
        public required IReadOnlyDictionary<int, byte[]> SoundSamples { get; init; }
        public byte[]? VoiceSample { get; init; }
        /// <summary>What dissolves the player's body: the SpawnFFX_ChrType events of a death entry.</summary>
        public required IReadOnlyList<TAE.Event> Dissolve { get; init; }

        public static ErStyle Read(TAE a00)
        {
            var entries = a00.Animations.Where(a => a.ID is >= First and <= Last).ToList();
            var events = entries.SelectMany(a => a.Events).ToList();
            var every = a00.Animations.SelectMany(a => a.Events).ToList();
            var sounds = events.Where(e => e.Type == SoundType).Select(e => (Sound: SoundPort.Sound(e), Bytes: e.GetParameterBytes(false))).Where(s => s.Sound is not null).ToList();
            var dissolves = entries.Where(a => a.ID % 10 == Death).Select(a => a.Events.Where(e => e.Type == DissolveType).ToList()).Where(l => l.Count > 0).ToList();
            var usual = dissolves.GroupBy(l => l.Count).OrderByDescending(g => g.Count()).FirstOrDefault();
            return new ErStyle
            {
                // 113 (dust of a landing) is only in the weapons' sections.
                Lengths = ChrTae.Layout(every).Append(new(LandingDust, 16)).DistinctBy(l => l.Key).ToDictionary(),
                Groups = every.Where(e => e.Group is not null).GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.First().Group!),
                Flags = every.Select(ChrTae.JumpTableId).Where(id => id > 0).ToHashSet(),
                SpEffects = events.Where(e => e.Type is 66 or 67).Select(e => First4(e.GetParameterBytes(false))).ToHashSet(),
                Sounds = sounds.Select(s => s.Sound!.Value).ToHashSet(),
                SoundSamples = sounds.Where(s => !IsVoice(s.Bytes)).GroupBy(s => s.Sound!.Value.Kind).ToDictionary(g => g.Key, g => g.First().Bytes),
                VoiceSample = sounds.Where(s => IsVoice(s.Bytes)).Select(s => s.Bytes).FirstOrDefault(),
                Dissolve = usual?.First() ?? [],
            };
        }

        private static bool IsVoice(byte[] b) => b.Length >= 12 && BitConverter.ToInt32(b, 0) == 1 && BitConverter.ToInt32(b, 4) is >= Voices and < Voices + 1000;
        private static int First4(byte[] b) => b.Length >= 4 ? BitConverter.ToInt32(b, 0) : -1;
    }

    /// <summary>The event that names the LockCamParam row the camera uses while the player is held (<see cref="LockCams"/>).</summary>
    private const int CameraRow = 150;

    private const int SoundType = 129, DissolveType = 120, Voices = 100_008_000, FloorEffect = 112, FloorEffectAt = 792, LandingDust = 113;

    /// <summary>The event that shows an effect (FXR) once at one of the body's points: the effect, the point.</summary>
    internal const int OneShotEffect = 96;

    /// <summary>
    /// The sound a DS3 player event asks for in Elden Ring's numbering, null for one that stays a DS3 sound. Read off the
    /// moves both games' players share (60070, 60060, 70010, 70011: same clip, same times):
    /// <list type="bullet">
    /// <item>kind 8, by the floor (steps, a fall): the same numbers, 1001 to 6001;</item>
    /// <item>kind 9, the clothes: Elden Ring's kind 15, 0 = 0, 100 = 100, 400 = 200, 6256 = 6200, 6001 = 6000;</item>
    /// <item>the player's voice, DS3 44441 up (44447 is the death cry): Elden Ring's 100008000 to 100008003, 100008100.</item>
    /// </list>
    /// </summary>
    public static (int Kind, int Id)? PlayerSound(int kind, int id) => (kind, id) switch
    {
        (8, > 0) => (8, id / 1000 * 1000 + 1),
        (9, >= 6200 and < 6300) => (15, 6200),
        (9, >= 6000) => (15, 6000),
        (9, >= 400) => (15, 200),
        (9, >= 100) => (15, 100),
        (9, _) => (15, 0),
        (1, 44441) => (1, Voices + 1),
        (1, 44443) => (1, Voices + 2),
        (1, 44445) => (1, Voices + 3),
        (1, 44447) => (1, Voices + 100),
        (1, >= 44440 and < 44460) => (1, Voices),
        _ => null,
    };

    /// <summary>DS3's floor effect numbers of the player as Elden Ring's (both 1, 11, 111, 141): dust of a step, a knee, a fall.</summary>
    private static int FloorNumber(int ds3) => ds3 switch { 11 or 111 or 141 => ds3, >= 100 => 111, _ => 1 };

    /// <summary>The dummy polys of DS3's player that blood comes out of in a bite (241 spine, 242 and 243 head), which Elden
    /// Ring's player has not: its own at the same places. Every other one these events name is the same in both.</summary>
    internal static int BodyDummy(int ds3) => ds3 switch { 241 => 905, 242 or 243 => 7, _ => ds3 };

    /// <summary>
    /// The dust of a step, a knee or a fall in a DS3 move of the human body as Elden Ring's player raises it: a footstep's
    /// stays the footstep event, every other one is a 792. Null for any other event, or one that names no point of the body.
    /// </summary>
    internal static (int Type, byte[] Bytes)? FloorDust(int type, byte[] ds3)
    {
        if (type is not (FloorEffect or FloorEffectAt) || ds3.Length < 8 || BitConverter.ToInt32(ds3, 0) is var number && number <= 0
            || BitConverter.ToInt32(ds3, 4) is var dummy && dummy <= 0)
            return null;
        bool step = dummy is 5 or 6 && number < 11;
        var bytes = new byte[16];
        BitConverter.GetBytes(step ? 1 : FloorNumber(number)).CopyTo(bytes, 0);
        BitConverter.GetBytes(dummy).CopyTo(bytes, 4);
        if (!step)
            new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 1, 0, 1, 0 }.CopyTo(bytes, 8);
        return (step ? FloorEffect : FloorEffectAt, bytes);
    }

    /// <summary>
    /// A DS3 victim entry's events for Elden Ring. The flags, the wait for a throw's end (307), the input check (320), the
    /// weapon's and camera's (605, 710, 712, 151) and fades (193) are alike in both games' entries, and so are the camera's
    /// shakes (<see cref="CameraShakes"/>) and the row it uses for a big grab (<see cref="CameraRow"/>), both left out up to
    /// 26 Dec 2026: 110 shakes in 56 of DS3's 409 entries, a row in 5. <paramref name="dropped"/> counts what is left out, by type.
    /// </summary>
    /// <param name="effect">A one-shot effect's parameters with its converted effect, null when there is none.</param>
    /// <param name="sound">A DS3 sound as the ported one, null when it has none.</param>
    /// <param name="mark">The row of a SpEffect only a script looks for, null for any other.</param>
    public static List<TAE.Event> ConvertEvents(TAE.Animation ds3, int part, ErStyle er, Func<TAE.Event, byte[]?> effect, Func<TAE.Event, TAE.Event?> sound,
        List<TAE.EventGroup> entryGroups, Dictionary<string, int> dropped, Func<int, int?>? mark = null)
    {
        var events = new List<TAE.Event>();
        var mine = new Dictionary<int, TAE.EventGroup>();
        void Add(float start, float end, int type, int unk, byte[] bytes)
        {
            if (!mine.TryGetValue(type, out var group))
                entryGroups.Add(group = mine[type] = er.Groups.TryGetValue(type, out var proto) ? proto.GetClone() : new TAE.EventGroup(type));
            events.Add(new TAE.Event(start, end, type, unk, bytes, false) { Group = group });
        }
        foreach (var e in ds3.Events)
        {
            var bytes = (byte[])e.GetParameterBytes(false).Clone();
            int length = er.Lengths.GetValueOrDefault(e.Type, bytes.Length);
            int first = bytes.Length >= 4 ? BitConverter.ToInt32(bytes, 0) : -1;
            (int Type, byte[]? Bytes) to = (e.Type, null);
            switch (e.Type)
            {
                case 0 when er.Flags.Contains(first):
                    to.Bytes = ChrTae.JumpTable(bytes, length);
                    break;
                case 66 or 67 when er.SpEffects.Contains(first): // 90, "down": the same row in both games
                    to.Bytes = bytes;
                    break;
                // A mark the enemies' AI looks for on its victim (the Jailer's 11909): the row their scripts ask about.
                case 66 or 67 when mark?.Invoke(first) is { } row && bytes.Length >= 4:
                    BitConverter.GetBytes(row).CopyTo(bytes, 0);
                    to.Bytes = bytes;
                    break;
                case 151 or 605 or 710 or 712 when er.Lengths.ContainsKey(e.Type):
                case 16 or 113 or 193 or 226 or 307 or 320 or 401 or 600:
                    to.Bytes = bytes;
                    break;
                // The camera the biggest grabs are seen with (DS3 1.15.2 +0x9ad2c0, Elden Ring 2.7.2 +0x427790): DS3's row.
                case CameraRow when bytes.Length >= 4:
                    BitConverter.GetBytes(LockCams.Id(first)).CopyTo(bytes, 0);
                    to.Bytes = bytes;
                    break;
                // The jolts and the sway of the camera while the player is held (its number: AddErArguments, below).
                case var shake when CameraShakes.IsShake(shake):
                    to.Bytes = bytes;
                    break;
                case FloorEffect or FloorEffectAt:
                    if (FloorDust(e.Type, bytes) is { } dust)
                        to = dust;
                    break;
                case OneShotEffect when bytes.Length >= 8:
                    if (effect(e) is { Length: >= 8 } converted)
                    {
                        BitConverter.GetBytes(BodyDummy(BitConverter.ToInt32(converted, 4))).CopyTo(converted, 4);
                        to.Bytes = converted;
                    }
                    break;
                case 128 or 129 or 130 or 131 when SoundPort.Sound(e) is { } s:
                    var (kind, id) = PlayerSound(s.Kind, s.Id) ?? s;
                    if (er.Sounds.Contains((kind, id)))
                    {
                        bool voice = kind == 1 && id is >= Voices and < Voices + 1000;
                        if ((voice ? er.VoiceSample : null) is { } sample || er.SoundSamples.TryGetValue(kind, out sample))
                        {
                            to = (SoundType, (byte[])sample.Clone());
                            BitConverter.GetBytes(kind).CopyTo(to.Bytes!, 0);
                            BitConverter.GetBytes(id).CopyTo(to.Bytes!, 4);
                        }
                    }
                    else if (sound(e) is { } ported)
                        to = (ported.Type, ported.GetParameterBytes(false));
                    break;
                // The few others both programs read alike (a slower or faster stretch, 300; shortened steps, 236).
                default:
                    to.Bytes = ChrTae.Alike(e.Type, bytes, 0);
                    break;
            }
            if (to.Bytes is null)
            {
                if (e.Type != DissolveType)
                {
                    var why = e.Type is 0 ? $"flag {first}" : e.Type is 66 or 67 ? $"effect {first}" : $"type {e.Type}";
                    dropped[why] = dropped.GetValueOrDefault(why) + 1;
                }
                continue;
            }
            int want = er.Lengths.GetValueOrDefault(to.Type, to.Bytes.Length);
            if (to.Bytes.Length != want)
                Array.Resize(ref to.Bytes, want);
            ChrTae.AddErArguments(to.Type, to.Bytes);
            Add(e.StartTime, e.EndTime, to.Type, e.Unk04, to.Bytes);
        }
        // DS3 names its own effects for the body dissolving, Elden Ring's death entries its own (120 is laid out anew
        // there), from the first frame to the last.
        if (part == Death && ds3.Events.Count > 0)
            foreach (var e in er.Dissolve)
                Add(0, ds3.Events.Max(d => d.EndTime), e.Type, e.Unk04, (byte[])e.GetParameterBytes(false).Clone());
        return events;
    }

    /// <summary>Offline checks on a small graph and small entries (part of enemy-selftest).</summary>
    public static void SelfTest(Action<string, bool> check)
    {
        static hkbBlenderGeneratorChild Child(string prefix, int number, int part, short id) => new()
        {
            m_weight = number,
            m_generator = new CustomManualSelectorGenerator
            {
                m_name = $"{prefix}{number}_CMSG",
                m_animId = number + part,
                m_generators = [new hkbClipGenerator { m_name = $"a000_{number + part:D6}_hkx_AutoSet_00", m_animationName = $"a000_{number + part:D6}", m_animationInternalId = id }],
            },
        };
        var strings = new hkbBehaviorGraphStringData { m_animationNames = [.. Parts.Select((_, part) => $@"..\Model\chr\c0000\hkx\a000\a000_{70080 + part:D6}.hkx")] };
        var blends = Parts.Select((p, part) => new hkbBlenderGenerator { m_name = p.Blend, m_children = [Child(p.Prefix, 70080, part, (short)part)] }).ToList();
        // A number above ours, to see the order of the weights kept.
        blends[Held].m_children.Add(Child("Throw", 75000, Held, 0));
        var root = new hkRootLevelContainer
        {
            m_namedVariants = [new hkRootLevelContainer.NamedVariant { m_name = "graph", m_variant = new hkbBehaviorGraph
            {
                m_data = new hkbBehaviorGraphData { m_stringData = strings },
                m_rootGenerator = new hkbManualSelectorGenerator { m_generators = [.. blends] },
            } }],
        };
        // DS3's 70530 has no death of its own (its graph has no ThrowDeath70530_CMSG); only 70540 can be struggled out of.
        var selectors = new Dictionary<string, (int AnimId, bool Looping)>
        {
            ["Throw70530_CMSG"] = (70530, false), ["Throw70540_CMSG"] = (70540, false), ["ThrowDeath70540_CMSG"] = (70541, false),
            ["ThrowDeathIdle70540_CMSG"] = (70542, true), ["ThrowEscape70540_CMSG"] = (70543, false), ["ThrowDefHold70540_CMSG"] = (70544, false),
        };
        var plan = Plan([70540, 70530], selectors);
        check("grabbed player: every grab has a hold, a death and a death pose (its neighbour's when DS3 names none), struggles only where DS3 has them",
            plan.Count == 8 && plan.Contains(new Move(70530, Death, 70541, false)) && plan.Contains(new Move(70530, DeathIdle, 70542, true)) && !plan.Any(m => m.Throw == 70530 && m.Part >= Escape));
        int next = Parts.Count;
        var lines = new List<string>();
        var added = AddChildren(root, plan, ref next, lines);
        var held = blends[Held].m_children.Select(c => c!.m_weight).ToList();
        var mine = (blends[Death].m_children[^1]!.m_generator as CustomManualSelectorGenerator)!;
        check("grabbed player: the graph's throw blends get a child for each, in the order of their numbers",
            added.Count == 8 && lines.Count == 0 && held.SequenceEqual([70080f, 72530f, 72540f, 75000f]) && next == Parts.Count + 8 && strings.m_animationNames.Count == next
            && mine is { m_name: "ThrowDeath72540_CMSG", m_animId: 72541 } && mine.m_generators[0] is hkbClipGenerator { m_animationName: "a000_072541", m_name: "a000_072541_hkx_AutoSet_00" } clip
            && strings.m_animationNames[clip.m_animationInternalId] == @"..\Model\chr\c0000\hkx\a000\a000_072541.hkx"
            && (blends[Death].m_children[0]!.m_generator as CustomManualSelectorGenerator)!.m_name == "ThrowDeath70080_CMSG");
        check("grabbed player: a second run finds its children there and says so", AddChildren(root, plan, ref next, lines).Count == 0 && lines.Count == 8);

        static TAE.Event Event(int type, params int[] fields) => new(0.5f, 1f, type, 0, fields.SelectMany(BitConverter.GetBytes).ToArray(), false);
        var erDeath = new TAE.Animation(70081, new TAE.Animation.AnimMiniHeader.Standard(), "")
        {
            Events = [Event(0, 7, 0, -1, 6), Event(66, 90, 0, 0, 0), Event(SoundType, 15, 100, -1, -1, 1, 1, 0, 255), Event(SoundType, 1, Voices + 100, 255, -1, 1, 1, 0, 255),
                Event(SoundType, 1, Voices + 2, 255, -1, 1, 1, 0, 255), Event(DissolveType, 201, 0, 30500, 30510), Event(FloorEffect, 0, 5, -1, 1), Event(FloorEffectAt, 111, 905, -1, 65537)],
        };
        var a00 = new TAE { Animations = [erDeath] };
        var style = ErStyle.Read(a00);
        var ds3Death = new TAE.Animation(70541, new TAE.Animation.AnimMiniHeader.Standard(), "")
        {
            Events = [Event(0, 7, 0, -1, 0x7F06), Event(0, 105, 0, -1, 6), Event(66, 90, 0, 0, 0), Event(67, 4800, 0, 0, 0), Event(67, 11909, 0, 0, 0), Event(130, 1, 44447, -1, -1), Event(128, 9, 100, -1, -1), Event(128, 5, 660540, -1, -1),
                Event(FloorEffect, 110, 905, 0, 0), Event(DissolveType, 90, 30500, 30500, 30510), Event(145, 50, 0, 0, 0), Event(150, 5022, 0, 0, 0), Event(236, 0x3F800000, 0x3F800000, 1, 0), Event(110, 1, 0, 0, 0), new TAE.Event(1, 4, 0, 0, Event(0, 39, 0, -1, 6).GetParameterBytes(false), false)],
        };
        var dropped = new Dictionary<string, int>();
        var groups = new List<TAE.EventGroup>();
        var events = ConvertEvents(ds3Death, Death, style, _ => null, e => SoundPort.Sound(e) is (5, 660540) ? Event(SoundType, 5, SoundPort.IdBase + 660540, -1, -1, 0, 0, 0, 255) : null, groups, dropped,
            id => id == 11909 ? 700_011_909 : null);
        int[] Fields(TAE.Event e) => Enumerable.Range(0, e.GetParameterBytes(false).Length / 4).Select(i => BitConverter.ToInt32(e.GetParameterBytes(false), 4 * i)).ToArray();
        bool Has(int type, params int[] first) => events.Any(e => e.Type == type && Fields(e).AsSpan(0, first.Length).SequenceEqual(first));
        check("grabbed player: DS3's flags, its down effect and the marks the enemies' AI asks about (the Jailer's) stay, its other marks and flags Elden Ring lacks do not",
            Has(0, 7, 0, -1, 6) && Has(66, 90) && Has(67, 700_011_909) && events.Count(e => e.Type is 0 or 66 or 67) == 3 && dropped.GetValueOrDefault("effect 4800") == 1 && dropped.Where(d => d.Key.StartsWith("type ", StringComparison.Ordinal)).Select(d => d.Key).SequenceEqual(["type 110"]));
        check("grabbed player: the camera's shakes come along, by the port's number", Has(145, CameraShakes.Number(50), 0xFFFF));
        check("grabbed player: a big grab is seen with DS3's camera row, and an event both programs read alike comes along",
            Has(150, LockCams.Base + 5022) && Has(236, 0x3F800000, 0x3F800000, 1));
        check("grabbed player: the death cry, clothes and the enemy's sounds are Elden Ring's or the ported ones",
            Has(SoundType, 1, Voices + 100, 255) && Has(SoundType, 15, 100, -1) && Has(SoundType, 5, SoundPort.IdBase + 660540));
        check("grabbed player: a fall raises Elden Ring's dust and the body dissolves as in its deaths, to the clip's end",
            Has(FloorEffectAt, 111, 905, -1) && events.Single(e => e.Type == DissolveType) is { StartTime: 0, EndTime: 4 } d && Fields(d)[0] == 201 && events.All(e => e.Group is not null && groups.Contains(e.Group)));
    }
}
