using HKLib.hk2018;
using HKLib.Serialization.hk2018.Binary;
using SoulsFormats;
using DarkSign.Porter.Havok;
using Ds3 = HKX2;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What a character's own behaviour files say about its body: how it turns head and trunk towards its target, how its feet are
/// set down on the ground, and which soft parts wobble. All three were the Elden Ring template's up to PR #629.
/// <para>
/// Both games keep them in two small files beside the shared move graph: Characters\cXXXX.hkx (a table of named values the
/// shared graph reads, and the bones of legs and pinned limbs) and Behaviors\cXXXX.hkx (the character's own modifiers around the
/// shared graph). A move asks for a turn by number (TAE event 700, CustomLookAtTwistModifier.m_ModifierID). Numbers 0, 10 and 11
/// are the shared graph's: their bones, limits and speeds come from the table (RefTwistNeckStart, RefTwistUpLimitAngle, ...), and
/// DS3 lets a hollow (c1100) look 100 degrees to a side where Elden Ring's soldier c3060 stops at 45. Other numbers are the character's own: Iudex
/// Gundyr (c5110) switches the shared ones off and brings six, three of them for the neck of the serpent, and the Gravetender
/// Greatwolf (c6030) turns its head by number 1 alone. A ported character had none of those and turned bones its template names. Legs
/// likewise: the Greatwolf stands on four toes (L_Toe0_Target, L_ArmToe_Target, ...) that Placidusax's (c4520) list of legs doesn't have.
/// </para>
/// <para>
/// The two games' classes are the same but for a few fields Elden Ring added, which keep the template's values, so DS3's objects are copied field by
/// field with the bones looked up by name. Elden Ring's own dragons (c4070, c4520) carry their neck turns in the same place, which
/// is the evidence that the game reads them there. Read with HKLib (Elden Ring) and HKX2 (DS3), 2026-12-25, on 5 DS3 and 15 Elden Ring characters.
/// </para>
/// </summary>
public static class ChrRig
{
    /// <summary>What was carried over, and what could not be (each worth a FAIL line).</summary>
    public sealed class Result
    {
        /// <summary>Values of the table the shared graph reads that DS3 sets otherwise than the template.</summary>
        public int Values { get; internal set; }
        /// <summary>The numbers of the character's own turns.</summary>
        public List<int> Turns { get; } = [];
        public int Legs { get; internal set; }
        public int Limbs { get; internal set; }
        /// <summary>Bones that wobble.</summary>
        public int Soft { get; internal set; }
        /// <summary>The template's own turns and soft parts that made room.</summary>
        public int Dropped { get; internal set; }
        public List<string> Problems { get; } = [];
        /// <summary>What DS3's own file holds that does nothing there either.</summary>
        public SortedSet<string> Idle { get; } = new(StringComparer.Ordinal);

        public string Summary =>
            $"body as in DS3: {Values} values for turning head and trunk changed, turns of its own: {(Turns.Count > 0 ? string.Join(", ", Turns.Distinct().Order()) : "none")}, "
            + $"legs: {Legs}, pinned limbs: {Limbs}, soft bones: {Soft}" + (Dropped > 0 ? $"; the template's own turns and soft parts left out: {Dropped}" : "")
            + (Idle.Count > 0 ? $"; without effect in DS3 and left out: {string.Join(", ", Idle)}" : "");
    }

    /// <summary>The bones of both skeletons: DS3's number of a bone to its number in the ported character.</summary>
    public sealed class Bones
    {
        private readonly IReadOnlyList<string> _ds3;
        private readonly IReadOnlyList<int> _ds3Parents;
        private readonly IReadOnlyList<int> _parents;
        private readonly Dictionary<string, int> _numbers = new(StringComparer.OrdinalIgnoreCase);

        public Bones(IReadOnlyList<string> ds3, IReadOnlyList<int> ds3Parents, IReadOnlyList<string> built, IReadOnlyList<int> parents)
        {
            (_ds3, _ds3Parents, _parents) = (ds3, ds3Parents, parents);
            for (int i = 0; i < built.Count; i++)
                _numbers.TryAdd(built[i], i);
        }

        /// <summary>-1 stays -1 (none); a bone the ported skeleton hasn't is -1 too, and <paramref name="missing"/> names it.</summary>
        public short Number(int ds3, List<string> missing)
        {
            if (ds3 < 0)
                return -1;
            if (ds3 < _ds3.Count && _numbers.TryGetValue(_ds3[ds3], out int at))
                return (short)at;
            missing.Add(ds3 < _ds3.Count ? _ds3[ds3] : $"bone {ds3}");
            return -1;
        }

        public string Name(int ds3) => ds3 >= 0 && ds3 < _ds3.Count ? _ds3[ds3] : ds3.ToString();

        /// <summary>Whether DS3's skeleton has a way down from one bone to the other: without one DS3 turns nothing either.</summary>
        public bool ChainInDs3(int start, int end) => Below(_ds3Parents, start, end);

        public bool Chain(int start, int end) => Below(_parents, start, end);

        internal static bool Below(IReadOnlyList<int> parents, int start, int end)
        {
            for (int bone = end, steps = 0; bone >= 0 && bone < parents.Count && steps <= parents.Count; bone = parents[bone], steps++)
                if (bone == start)
                    return true;
            return false;
        }
    }

    /// <summary>
    /// Both files of the ported character's behbnd get DS3's settings. Nothing is changed when either side lacks its files or a pinned limb
    /// one of its bones (the reason is thrown): the caller then keeps the template's (<see cref="ChrIk"/>).
    /// </summary>
    public static Result Port(BND4 behbnd, BND4 ds3Behbnd, Bones bones)
    {
        lock (AnimPort.HavokLock)
        {
            var compendium = behbnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
            var ds3 = Own(ds3Behbnd).SelectMany(f => Maps.CollisionPort.ReadDs3(f.Bytes).m_namedVariants ?? []).Select(v => v.m_variant).ToList();
            var ds3Data = ds3.OfType<Ds3.hkbCharacterData>().FirstOrDefault() ?? throw new InvalidDataException("DS3's file of the character's bones and values isn't there");
            var ds3Graph = ds3.OfType<Ds3.hkbBehaviorGraph>().FirstOrDefault() ?? throw new InvalidDataException("DS3's own behaviour of the character isn't there");

            var files = Own(behbnd).Select(f => (File: f, Root: AnimPort.ReadEr(f.Bytes, compendium))).ToList();
            (BinderFile File, IHavokObject Root, T Object) Find<T>(string what) where T : class =>
                files.Select(f => (f.File, f.Root, (f.Root as hkRootLevelContainer)?.m_namedVariants.Select(v => v.m_variant).OfType<T>().FirstOrDefault()))
                    .Where(f => f.Item3 is not null).Select(f => (f.File, f.Root, f.Item3!)).FirstOrDefault() is { File: not null } found
                    ? found : throw new InvalidDataException($"the template has no {what}");
            var data = Find<hkbCharacterData>("file of its bones and values");
            var graph = Find<hkbBehaviorGraph>("behaviour of its own");

            var result = new Result();
            Values(data.Object, ds3Data, bones, result);
            Drivers(data.Object, ds3Data, bones, result);
            Modifiers(graph.Object, ds3Graph, bones, result);
            foreach (var (file, root) in new[] { (data.File, data.Root), (graph.File, graph.Root) })
            {
                using var output = new MemoryStream();
                new HavokBinarySerializer().Write(root, output);
                file.Bytes = output.ToArray();
            }
            return result;
        }
    }

    /// <summary>The character's own files: every .hkx but the shared graphs (c9997 and DS3's older c9996).</summary>
    internal static IEnumerable<BinderFile> Own(BND4 behbnd) =>
        behbnd.Files.Where(f => ItemText.Leaf(f.Name) is var leaf && leaf.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)
            && !leaf.StartsWith("c999", StringComparison.OrdinalIgnoreCase));

    internal static bool IsTurnValue(string? name) => name is not null
        && (name.StartsWith("RefTwist", StringComparison.Ordinal) || name.StartsWith("RefQuadrupedTwist", StringComparison.Ordinal));

    /// <summary>Whether a value of the table is the number of a bone (16 bits, -1 = none).</summary>
    internal static bool IsBone(string name) =>
        name.EndsWith("Start", StringComparison.Ordinal) || name.EndsWith("End", StringComparison.Ordinal) || name.EndsWith("Root", StringComparison.Ordinal);

    /// <summary>
    /// The table of named values: every one about turning that both have takes DS3's value, a bone by its name. Elden Ring's few new ones
    /// (for characters that talk) keep the template's.
    /// </summary>
    internal static void Values(hkbCharacterData data, Ds3.hkbCharacterData ds3, Bones bones, Result result)
    {
        var (names, values) = (data.m_stringData?.m_characterPropertyNames ?? [], data.m_characterPropertyValues?.m_wordVariableValues ?? []);
        var (ds3Names, ds3Values) = (ds3.m_stringData?.m_characterPropertyNames ?? [], ds3.m_characterPropertyValues?.m_wordVariableValues ?? []);
        var chains = new Dictionary<string, (int Ds3, int Built)>(StringComparer.Ordinal);
        for (int i = 0; i < ds3Names.Count && i < ds3Values.Count; i++)
        {
            string name = ds3Names[i];
            if (!IsTurnValue(name))
                continue;
            int at = names.IndexOf(name);
            if (at < 0 || at >= values.Count)
            {
                result.Problems.Add($"the template's table has no {name}");
                continue;
            }
            int value = ds3Values[i].m_value;
            if (IsBone(name))
            {
                var missing = new List<string>();
                // A 16-bit value: read back as such, whatever the upper half holds.
                int ds3Bone = (short)value;
                value = bones.Number(ds3Bone, missing);
                chains[name] = (ds3Bone, value);
                result.Problems.AddRange(missing.Select(m => $"{name} names {m}, which the ported skeleton hasn't"));
            }
            if (values[at].m_value == value)
                continue;
            values[at].m_value = value;
            result.Values++;
        }
        foreach (var part in new[] { "RefTwistNeck", "RefTwistSpine" })
            if (chains.TryGetValue(part + "Start", out var start) && chains.TryGetValue(part + "End", out var end)
                && bones.ChainInDs3(start.Ds3, end.Ds3) && start.Built >= 0 && end.Built >= 0 && !bones.Chain(start.Built, end.Built))
                result.Problems.Add($"{part}: {bones.Name(end.Ds3)} no longer hangs below {bones.Name(start.Ds3)}");
    }

    /// <summary>The legs that are set down on the ground and the limbs that follow a target bone.</summary>
    internal static void Drivers(hkbCharacterData data, Ds3.hkbCharacterData ds3, Bones bones, Result result)
    {
        if (ds3.m_footIkDriverInfo is { } ds3Feet)
        {
            var feet = data.m_propertySheets.OfType<hkbFootIkDriverInfo>().FirstOrDefault();
            if (feet is null)
                data.m_propertySheets.Add(feet = new hkbFootIkDriverInfo { m_collisionFilterInfo = ds3Feet.m_collisionFilterInfo });
            var template = feet.m_legs.ToList();
            feet.m_legs = [];
            foreach (var leg in ds3Feet.m_legs ?? [])
            {
                if (!bones.ChainInDs3(leg.m_hipIndex, leg.m_kneeIndex) || !bones.ChainInDs3(leg.m_kneeIndex, leg.m_ankleIndex))
                {
                    result.Idle.Add($"leg {bones.Name(leg.m_ankleIndex)}");
                    continue;
                }
                var missing = new List<string>();
                short ankle = bones.Number(leg.m_ankleIndex, missing);
                // Elden Ring's own fields: from the template's leg on the same bone, else as nearly every Elden Ring character has them.
                var made = HavokGraph.ShallowCopy(template.FirstOrDefault(l => l.m_ankleIndex == ankle) ?? DefaultLeg());
                made.m_kneeAxisLS = leg.m_kneeAxisLS;
                // DS3's is 0 on every character read. The four Elden Ring legs with one of any length have this switch off.
                if (leg.m_footEndLS != default)
                    (made.m_footEndLS, made.m_useFootEndToOnlyHeelRay) = (leg.m_footEndLS, false);
                (made.m_footPlantedAnkleHeightMS, made.m_footRaisedAnkleHeightMS) = (leg.m_footPlantedAnkleHeightMS, leg.m_footRaisedAnkleHeightMS);
                (made.m_minAnkleHeightMS, made.m_maxAnkleHeightMS) = (leg.m_minAnkleHeightMS, leg.m_maxAnkleHeightMS);
                (made.m_minKneeAngleDegrees, made.m_maxKneeAngleDegrees) = (leg.m_minKneeAngleDegrees, leg.m_maxKneeAngleDegrees);
                (made.m_hipIndex, made.m_kneeIndex, made.m_ankleIndex) = (bones.Number(leg.m_hipIndex, missing), bones.Number(leg.m_kneeIndex, missing), ankle);
                (made.m_hipSiblingIndex, made.m_kneeSiblingIndex) = (bones.Number(leg.m_hipSiblingIndex, missing), bones.Number(leg.m_kneeSiblingIndex, missing));
                if (missing.Count > 0 || !bones.Chain(made.m_hipIndex, made.m_kneeIndex) || !bones.Chain(made.m_kneeIndex, made.m_ankleIndex))
                {
                    result.Problems.Add($"leg {bones.Name(leg.m_ankleIndex)} left out: " + (missing.Count > 0 ? $"no {string.Join(", ", missing)}" : "its bones no longer hang together"));
                    continue;
                }
                feet.m_legs.Add(made);
            }
            (feet.m_raycastDistanceUp, feet.m_raycastDistanceDown) = (ds3Feet.m_raycastDistanceUp, ds3Feet.m_raycastDistanceDown);
            (feet.m_originalGroundHeightMS, feet.m_verticalOffset) = (ds3Feet.m_originalGroundHeightMS, ds3Feet.m_verticalOffset);
            (feet.m_forwardAlignFraction, feet.m_sidewaysAlignFraction, feet.m_sidewaysSampleWidth) =
                (ds3Feet.m_forwardAlignFraction, ds3Feet.m_sidewaysAlignFraction, ds3Feet.m_sidewaysSampleWidth);
            (feet.m_lockFeetWhenPlanted, feet.m_useCharacterUpVector) = (ds3Feet.m_lockFeetWhenPlanted, ds3Feet.m_useCharacterUpVector);
            (feet.m_isQuadrupedNarrow, feet.m_keepSourceFootEndAboveGround) = (ds3Feet.m_isQuadrupedNarrow, ds3Feet.m_keepSourceFootEndAboveGround);
            result.Legs = feet.m_legs.Count;
        }
        if (ds3.m_handIkDriverInfo is { } ds3Limbs)
        {
            var limbs = data.m_propertySheets.OfType<hkbHandIkDriverInfo>().FirstOrDefault();
            if (limbs is null)
                data.m_propertySheets.Add(limbs = new hkbHandIkDriverInfo());
            limbs.m_fadeInOutCurve = (hkbBlendCurveUtils.BlendCurve)(int)ds3Limbs.m_fadeInOutCurve;
            var missing = new List<string>();
            // The controls name a limb by its place in this list, so none is left out here.
            limbs.m_hands = (ds3Limbs.m_hands ?? []).Select(h => new hkbHandIkDriverInfo.Hand
            {
                m_elbowAxisLS = h.m_elbowAxisLS, m_backHandNormalLS = h.m_backHandNormalLS, m_handOffsetLS = h.m_handOffsetLS,
                m_handOrienationOffsetLS = h.m_handOrienationOffsetLS, m_maxElbowAngleDegrees = h.m_maxElbowAngleDegrees, m_minElbowAngleDegrees = h.m_minElbowAngleDegrees,
                m_shoulderIndex = bones.Number(h.m_shoulderIndex, missing), m_shoulderSiblingIndex = bones.Number(h.m_shoulderSiblingIndex, missing),
                m_elbowIndex = bones.Number(h.m_elbowIndex, missing), m_elbowSiblingIndex = bones.Number(h.m_elbowSiblingIndex, missing),
                m_wristIndex = bones.Number(h.m_wristIndex, missing), m_enforceEndPosition = h.m_enforceEndPosition, m_enforceEndRotation = h.m_enforceEndRotation,
                m_localFrameName = string.IsNullOrEmpty(h.m_localFrameName) ? null : h.m_localFrameName,
            }).ToList();
            // The game takes the bones of every limb by number without asking whether there are any.
            if (missing.Count > 0)
                throw new InvalidDataException($"the pinned limbs name {string.Join(", ", missing.Distinct())}, which the ported skeleton hasn't");
        }
    }

    /// <summary>The fields Elden Ring added to a leg, as 28 of the 39 legs of the 14 enemies read have them.</summary>
    private static hkbFootIkDriverInfo.Leg DefaultLeg() => new()
    {
        m_footEndLS = new(0, 0, 0.01f, 0), m_useFootEndToOnlyHeelRay = true, m_useAlwaysContinuousFlag = true,
        m_maxFootPitchDegrees = 45, m_minFootPitchDegrees = -45, m_maxFootRollDegrees = 20, m_minFootRollDegrees = -20,
        m_favorToeInterpenetrationOverSteepSlope = true, m_favorHeelInterpenetrationOverSteepSlope = true,
    };

    /// <summary>
    /// The character's own modifiers: the template's turns, limb pins and wobble go, DS3's come in, in DS3's order. The template's switch for
    /// the feet stays (Elden Ring's gains) and is on when DS3's is.
    /// </summary>
    internal static void Modifiers(hkbBehaviorGraph graph, Ds3.hkbBehaviorGraph ds3Graph, Bones bones, Result result)
    {
        var all = HavokGraph.All(graph);
        var feet = all.OfType<hkbFootIkControlsModifier>().FirstOrDefault();
        bool Replaced(hkbModifier? m) => m is CustomLookAtTwistModifier or hkbGetHandleOnBoneModifier or hkbHandIkControlsModifier or hkbJigglerModifier;
        var lists = all.OfType<hkbModifierList>().ToList();
        foreach (var list in lists)
        {
            result.Dropped += list.m_modifiers.Count(m => m is CustomLookAtTwistModifier or hkbJigglerModifier);
            list.m_modifiers.RemoveAll(m => Replaced(m) || m == feet);
        }
        // Lists that held nothing else go too, innermost first.
        for (bool again = true; again;)
        {
            var empty = lists.Where(l => l.m_modifiers.Count == 0).ToHashSet();
            again = lists.Sum(l => l.m_modifiers.RemoveAll(m => m is hkbModifierList inner && empty.Contains(inner))) > 0;
        }

        var made = new List<hkbModifier?>();
        var pointers = new Dictionary<int, int>();
        bool feetOn = false;
        var left = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var modifier in Ds3Modifiers(ds3Graph.m_rootGenerator))
            switch (modifier)
            {
                case Ds3.CustomLookAtTwistModifier turn when Turn(turn, bones, result) is { } own:
                    made.Add(own);
                    result.Turns.Add(own.m_ModifierID);
                    break;
                case Ds3.CustomLookAtTwistModifier:
                    break;
                case Ds3.hkbFootIkControlsModifier:
                    feetOn = true;
                    if (feet is null)
                        result.Problems.Add("the template never sets its feet down, DS3's character does");
                    else if (!made.Contains(feet))
                        made.Add(feet);
                    break;
                case Ds3.hkbGetHandleOnBoneModifier handle:
                    var missing = new List<string>();
                    var target = new hkbGetHandleOnBoneModifier
                    {
                        m_name = handle.m_name, m_enable = true, m_ragdollBoneIndex = -1, m_animationBoneIndex = bones.Number(handle.m_animationBoneIndex, missing),
                        m_localFrameName = string.IsNullOrEmpty(handle.m_localFrameName) ? null : handle.m_localFrameName,
                        m_variableBindingSet = Bindings(handle.m_variableBindingSet, ds3Graph, graph, pointers, result),
                    };
                    if (missing.Count > 0)
                        throw new InvalidDataException($"{handle.m_name} names {string.Join(", ", missing)}, which the ported skeleton hasn't");
                    made.Add(target);
                    break;
                case Ds3.hkbHandIkControlsModifier limbs:
                    made.Add(new hkbHandIkControlsModifier
                    {
                        m_name = limbs.m_name, m_enable = true, m_hands = (limbs.m_hands ?? []).Select(Limb).ToList(),
                        m_variableBindingSet = Bindings(limbs.m_variableBindingSet, ds3Graph, graph, pointers, result),
                    });
                    result.Limbs += (limbs.m_hands ?? []).Count(h => h.m_enable);
                    break;
                case Ds3.hkbJigglerModifier soft:
                    made.Add(Wobble(soft, bones, result));
                    break;
                default:
                    left.Add(modifier.GetType().Name);
                    break;
            }
        if (feet is not null)
        {
            feet.m_enable = feetOn;
            if (!feetOn)
                made.Add(feet);
        }
        // hkbTwistModifier turns Gundyr's root by a variable no script or move sets (TwistLowerRootAngle), between a bone and itself.
        if (left.Remove(nameof(Ds3.hkbTwistModifier)))
            result.Idle.Add("hkbTwistModifier");
        if (left.Count > 0)
            result.Problems.Add($"DS3 modifiers left out: {string.Join(", ", left)}");
        Outermost(graph).m_modifiers.Insert(0, new hkbModifierList { m_name = "DS3", m_enable = true, m_modifiers = made });
    }

    /// <summary>The list of the outermost modifiers of the graph: made when the template has none.</summary>
    private static hkbModifierList Outermost(hkbBehaviorGraph graph)
    {
        var state = (graph.m_rootGenerator as hkbStateMachine)?.m_states.FirstOrDefault(s => s is not null)
            ?? throw new InvalidDataException("the template's own behaviour doesn't start with a state");
        if (state.m_generator is not hkbModifierGenerator around)
            state.m_generator = around = new hkbModifierGenerator { m_name = "ModifierGenerator", m_generator = state.m_generator };
        if (around.m_modifier is not hkbModifierList list)
            around.m_modifier = list = new hkbModifierList { m_name = "ModifierList", m_enable = true, m_modifiers = around.m_modifier is { } one ? [one] : [] };
        return list;
    }

    /// <summary>Every modifier that is on, in the order DS3 applies them: what is around a generator comes after the generator.</summary>
    internal static IEnumerable<Ds3.hkbModifier> Ds3Modifiers(Ds3.hkbGenerator? generator) => generator switch
    {
        Ds3.hkbStateMachine machine => (machine.m_states ?? []).Where(s => s is not null).SelectMany(s => Ds3Modifiers(s.m_generator)),
        Ds3.hkbModifierGenerator around => Ds3Modifiers(around.m_generator).Concat(Flat(around.m_modifier)),
        _ => [],
    };

    private static IEnumerable<Ds3.hkbModifier> Flat(Ds3.hkbModifier? modifier) => modifier switch
    {
        null or { m_enable: false } => [],
        Ds3.hkbModifierList list => (list.m_modifiers ?? []).SelectMany(Flat),
        _ => [modifier],
    };

    private static CustomLookAtTwistModifier? Turn(Ds3.CustomLookAtTwistModifier turn, Bones bones, Result result)
    {
        var parts = new List<CustomLookAtTwistModifier.TwistParam>();
        foreach (var part in turn.m_twistParam ?? [])
        {
            // A turn bends every bone from its start down to its end; the hollows' unused one names Head to Neck, the wrong way round.
            if (!bones.ChainInDs3(part.m_startBoneIndex, part.m_endBoneIndex))
            {
                result.Idle.Add($"turn {turn.m_ModifierID} from {bones.Name(part.m_startBoneIndex)} up to {bones.Name(part.m_endBoneIndex)}");
                continue;
            }
            var missing = new List<string>();
            var (start, end) = (bones.Number(part.m_startBoneIndex, missing), bones.Number(part.m_endBoneIndex, missing));
            if (missing.Count > 0 || !bones.Chain(start, end))
            {
                result.Problems.Add($"turn {turn.m_ModifierID} loses {bones.Name(part.m_startBoneIndex)} to {bones.Name(part.m_endBoneIndex)}: "
                                    + (missing.Count > 0 ? $"no {string.Join(", ", missing.Distinct())}" : "they no longer hang together"));
                continue;
            }
            parts.Add(new CustomLookAtTwistModifier.TwistParam
            {
                m_startBoneIndex = start, m_endBoneIndex = end, m_targetRotationRate = part.m_targetRotationRate,
                m_newTargetGain = part.m_newTargetGain, m_onGain = part.m_onGain, m_offGain = part.m_offGain,
            });
        }
        if (turn.m_variableBindingSet?.m_bindings is { Count: > 0 })
            result.Problems.Add($"turn {turn.m_ModifierID} reads values of the graph; it keeps the ones it starts with");
        return parts.Count == 0 ? null : new CustomLookAtTwistModifier
        {
            m_name = turn.m_name, m_enable = true, m_ModifierID = turn.m_ModifierID, m_SensingDummyPoly = turn.m_SensingDummyPoly, m_twistParam = parts,
            m_rotationAxisType = (CustomLookAtTwistModifier.MultiRotationAxisType)(int)turn.m_rotationAxisType,
            m_UpLimitAngle = turn.m_UpLimitAngle, m_DownLimitAngle = turn.m_DownLimitAngle, m_RightLimitAngle = turn.m_RightLimitAngle, m_LeftLimitAngle = turn.m_LeftLimitAngle,
            m_UpMinimumAngle = turn.m_UpMinimumAngle, m_DownMinimumAngle = turn.m_DownMinimumAngle, m_RightMinimumAngle = turn.m_RightMinimumAngle, m_LeftMinimumAngle = turn.m_LeftMinimumAngle,
            m_SensingAngle = turn.m_SensingAngle, m_setAngleMethod = (CustomLookAtTwistModifier.SetAngleMethod)(int)turn.m_setAngleMethod, m_isAdditive = turn.m_isAdditive,
        };
    }

    private static hkbHandIkControlsModifier.Hand Limb(Ds3.hkbHandIkControlsModifierHand limb)
    {
        var from = limb.m_controlData;
        return new hkbHandIkControlsModifier.Hand
        {
            m_handIndex = limb.m_handIndex, m_enable = limb.m_enable,
            m_controlData = new hkbHandIkControlData
            {
                m_targetPosition = from.m_targetPosition, m_targetRotation = from.m_targetRotation, m_targetNormal = from.m_targetNormal,
                m_transformOnFraction = from.m_transformOnFraction, m_normalOnFraction = from.m_normalOnFraction,
                m_fadeInDuration = from.m_fadeInDuration, m_fadeOutDuration = from.m_fadeOutDuration, m_extrapolationTimeStep = from.m_extrapolationTimeStep,
                m_handleChangeSpeed = from.m_handleChangeSpeed, m_handleChangeMode = (hkbHandIkControlData.HandleChangeMode)(int)from.m_handleChangeMode, m_fixUp = from.m_fixUp,
            },
        };
    }

    /// <summary>
    /// Soft parts on springs. Elden Ring added a switch and two gains to this one; its own constructor (eldenring.exe 2.7.2 +0x148d960) sets
    /// them to on, 1 and 1, and the function that moves the bones (+0x148ef60) doesn't read them.
    /// </summary>
    private static hkbJigglerModifier Wobble(Ds3.hkbJigglerModifier soft, Bones bones, Result result)
    {
        var missing = new List<string>();
        var made = new hkbJigglerModifier
        {
            m_name = soft.m_name, m_enable = true, m_isOn = true, m_onGain = 1, m_offGain = 1,
            m_jiggleCoordinates = (hkbJigglerModifier.JiggleCoordinates)(int)soft.m_jiggleCoordinates,
            m_jigglerGroups = (soft.m_jigglerGroups ?? []).Where(g => g?.m_boneIndices is not null).Select(g => (hkbJigglerGroup?)new hkbJigglerGroup
            {
                m_boneIndices = new hkbBoneIndexArray { m_boneIndices = g.m_boneIndices.m_boneIndices.Select(b => bones.Number(b, missing)).Where(b => b >= 0).ToList() },
                m_mass = g.m_mass, m_stiffness = g.m_stiffness, m_damping = g.m_damping, m_maxElongation = g.m_maxElongation, m_maxCompression = g.m_maxCompression,
                m_propagateToChildren = g.m_propagateToChildren, m_affectSiblings = g.m_affectSiblings, m_rotateBonesForSkinning = g.m_rotateBonesForSkinning,
            }).Where(g => g!.m_boneIndices!.m_boneIndices.Count > 0).ToList(),
        };
        result.Problems.AddRange(missing.Distinct().Select(m => $"{m} doesn't wobble: the ported skeleton hasn't it"));
        result.Soft += made.m_jigglerGroups.Sum(g => g!.m_boneIndices!.m_boneIndices.Count);
        return made;
    }

    /// <summary>
    /// The links between a target bone and the limb pinned to it run through a variable of the graph: the same name in the ported graph, added when
    /// the template hasn't it.
    /// </summary>
    private static hkbVariableBindingSet? Bindings(Ds3.hkbVariableBindingSet? ds3, Ds3.hkbBehaviorGraph ds3Graph, hkbBehaviorGraph graph,
        Dictionary<int, int> pointers, Result result)
    {
        if (ds3?.m_bindings is not { Count: > 0 } bindings)
            return null;
        var made = new hkbVariableBindingSet { m_indexOfBindingToEnable = -1 };
        foreach (var binding in bindings)
        {
            if (binding.m_bindingType != Ds3.BindingType.BINDING_TYPE_VARIABLE || !(binding.m_memberPath == "handleOut" || binding.m_memberPath.EndsWith("/targetHandle", StringComparison.Ordinal)))
            {
                result.Problems.Add($"{binding.m_memberPath} reads a value of the graph; it keeps the one it starts with");
                continue;
            }
            if (!pointers.TryGetValue(binding.m_variableIndex, out int at))
                pointers[binding.m_variableIndex] = at = Pointer(graph.m_data!, ds3Graph.m_data.m_stringData.m_variableNames.ElementAtOrDefault(binding.m_variableIndex) ?? $"Target{binding.m_variableIndex}");
            made.m_bindings.Add(new hkbVariableBindingSet.Binding
            {
                m_memberPath = binding.m_memberPath, m_variableIndex = at, m_bitIndex = -1, m_bindingType = hkbVariableBindingSet.Binding.BindingType.BINDING_TYPE_VARIABLE,
            });
        }
        return made.m_bindings.Count > 0 ? made : null;
    }

    /// <summary>The number of the graph's variable of this name for an object, added as Elden Ring's own files have them.</summary>
    internal static int Pointer(hkbBehaviorGraphData data, string name)
    {
        var strings = data.m_stringData ??= new hkbBehaviorGraphStringData();
        int at = strings.m_variableNames.IndexOf(name);
        if (at >= 0)
            return at;
        var values = data.m_variableInitialValues ??= new hkbVariableValueSet();
        strings.m_variableNames.Add(name);
        data.m_variableInfos.Add(new hkbVariableInfo { m_type = hkbVariableInfo.VariableType.VARIABLE_TYPE_POINTER });
        data.m_variableBounds.Add(new hkbVariableBounds());
        values.m_wordVariableValues.Add(new hkbVariableValue { m_value = values.m_variantVariableValues.Count });
        values.m_variantVariableValues.Add(null);
        return strings.m_variableNames.Count - 1;
    }
}
