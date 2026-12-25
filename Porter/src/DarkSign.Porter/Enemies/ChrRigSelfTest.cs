using System.Numerics;
using HKLib.hk2018;
using Ds3 = HKX2;

namespace DarkSign.Porter.Enemies;

/// <summary>enemy-selftest's checks of <see cref="ChrRig"/> (turns, feet, pinned limbs, soft parts) and <see cref="ChrRigFacts"/>.</summary>
public static class ChrRigSelfTest
{
    private static readonly string[] Ds3Bones = ["Master", "L_Foot_Target2", "L_Foot_Target1", "L_Foot_Target", "Neck", "Head", "Soul_Neck", "Soul_Head", "Belly", "L_Calf", "Lost"];
    private static readonly int[] Ds3Parents = [-1, 0, 1, 2, 0, 4, 0, 6, 0, 0, 0];
    // The template's skeleton with DS3's own bones behind it; "Lost" didn't make it.
    private static readonly string[] Built = ["master", "Neck", "Head", "L_Hand_Target", "L_Calf", "L_Foot_Target2", "L_Foot_Target1", "L_Foot_Target", "Soul_Neck", "Soul_Head", "Belly"];
    private static readonly int[] BuiltParents = [-1, 0, 1, 0, 0, 0, 5, 6, 0, 8, 0];

    public static void Run(Action<string, bool> check)
    {
        var bones = new ChrRig.Bones(Ds3Bones, Ds3Parents, Built, BuiltParents);
        var (ds3Data, ds3Graph) = Ds3Character();
        var (data, graph) = Template();
        SortedSet<string> want = ChrRigFacts.OfDs3([ds3Data, ds3Graph], Ds3Bones, Ds3Parents), before = ChrRigFacts.OfPort([data, graph], Built);
        var feet = ((hkbModifierList)((hkbModifierList)Around(graph).m_modifier!).m_modifiers[1]!).m_modifiers.OfType<hkbFootIkControlsModifier>().Single();
        var result = Port(data, ds3Data, graph, ds3Graph, bones);
        var left = EnemyParity.Body(want, ChrRigFacts.OfPort([data, graph], Built));
        check($"body: the port turns, stands and wobbles as DS3's character ({want.Count} settings; the template differed in {EnemyParity.Body(want, before).Sum(f => f.Count)}; left: "
              + $"{string.Join(" | ", left.Select(f => f.Where))}{string.Join(" | ", result.Problems)})",
            left.Count == 0 && EnemyParity.Body(want, before).Count == 2 && result.Problems.Count == 0);
        check(result.Summary, result is { Values: 2, Legs: 1, Limbs: 1, Soft: 1, Dropped: 1 } && result.Turns.SequenceEqual([1]));

        var own = (hkbModifierList)((hkbModifierList)Around(graph).m_modifier!).m_modifiers.Single()!;
        check("body: what a list DS3 has switched off holds is left out, a turn named the wrong way round and a leg without a hip too",
            own.m_modifiers.OfType<CustomLookAtTwistModifier>().Single().m_twistParam.Count == 1 && result.Idle.SequenceEqual(["leg L_Calf", "turn 1 from Head up to Neck"]));
        var leg = data.m_propertySheets.OfType<hkbFootIkDriverInfo>().Single().m_legs.Single();
        check("body: the template's switch for the feet stays, with its speeds, and Elden Ring's own leg values are the usual ones",
            own.m_modifiers.Contains(feet) && feet is { m_enable: true, m_controlData.m_gains.m_onOffGain: 0.2f }
            && leg is { m_useFootEndToOnlyHeelRay: true, m_useAlwaysContinuousFlag: true, m_maxFootPitchDegrees: 45, m_ankleIndex: 7 } && leg.m_footEndLS == new Vector4(0, 0, 0.01f, 0));
        var variables = graph.m_data!;
        check("body: a target bone the template hasn't gets a variable of its own, one it has keeps its number",
            variables.m_stringData!.m_variableNames.SequenceEqual(["L_Hand_Target", "L_Foot_Target"]) && variables.m_variableInfos.Count == 2 && variables.m_variableBounds.Count == 2
            && variables.m_variableInitialValues!.m_wordVariableValues.Select(v => v.m_value).SequenceEqual([0, 1]) && variables.m_variableInitialValues.m_variantVariableValues.Count == 2
            && ChrRig.Pointer(variables, "L_Hand_Target") == 0);

        // A bone the port has lost: named, and nothing turns bone -1.
        var (brokenData, brokenGraph) = Ds3Character(soul: 10);
        (data, graph) = Template();
        var broken = Port(data, brokenData, graph, brokenGraph, bones);
        check($"body: a turn on a bone the port lost is named and left out ({string.Join(" | ", broken.Problems)})",
            broken.Problems.Count == 1 && broken.Problems[0].Contains("Lost") && broken.Turns.Count == 0);
        var (pinnedData, pinnedGraph) = Ds3Character(wrist: 10);
        (data, graph) = Template();
        string refused = "";
        try { Port(data, pinnedData, graph, pinnedGraph, bones); }
        catch (InvalidDataException ex) { refused = ex.Message; }
        check($"body: a limb pinned by a bone the port lost is refused, the template's settings stay ({refused})", refused.Contains("Lost"));
    }

    private static ChrRig.Result Port(hkbCharacterData data, Ds3.hkbCharacterData ds3Data, hkbBehaviorGraph graph, Ds3.hkbBehaviorGraph ds3Graph, ChrRig.Bones bones)
    {
        var result = new ChrRig.Result();
        ChrRig.Values(data, ds3Data, bones, result);
        ChrRig.Drivers(data, ds3Data, bones, result);
        ChrRig.Modifiers(graph, ds3Graph, bones, result);
        return result;
    }

    private static hkbModifierGenerator Around(hkbBehaviorGraph graph) => (hkbModifierGenerator)((hkbStateMachine)graph.m_rootGenerator!).m_states[0]!.m_generator!;

    /// <summary>A character as Iudex Gundyr's files are built: a second head with a turn of its own, a foot, a belly that wobbles.</summary>
    private static (Ds3.hkbCharacterData, Ds3.hkbBehaviorGraph) Ds3Character(short soul = 6, short wrist = 9)
    {
        var data = new Ds3.hkbCharacterData
        {
            m_stringData = new Ds3.hkbCharacterStringData { m_characterPropertyNames = ["RefTwistEnable", "RefTwistNeckStart", "RefTwistNeckEnd", "RefTwistLeftLimitAngle", "Other"] },
            m_characterPropertyValues = new Ds3.hkbVariableValueSet { m_wordVariableValues = Words(1, 4, 5, BitConverter.SingleToInt32Bits(100), 7) },
            m_footIkDriverInfo = new Ds3.hkbFootIkDriverInfo
            {
                m_raycastDistanceUp = 2, m_raycastDistanceDown = 2, m_forwardAlignFraction = 1,
                m_legs = [new Ds3.hkbFootIkDriverInfoLeg { m_hipIndex = 1, m_kneeIndex = 2, m_ankleIndex = 3, m_hipSiblingIndex = -1, m_kneeSiblingIndex = -1, m_kneeAxisLS = new(0, -1, 0, 0), m_maxAnkleHeightMS = 0.7f },
                    new Ds3.hkbFootIkDriverInfoLeg { m_hipIndex = -1, m_kneeIndex = 9, m_ankleIndex = 9 }],
            },
            m_handIkDriverInfo = new Ds3.hkbHandIkDriverInfo { m_hands = [new Ds3.hkbHandIkDriverInfoHand { m_shoulderIndex = 0, m_elbowIndex = 9, m_wristIndex = wrist, m_shoulderSiblingIndex = -1, m_elbowSiblingIndex = -1 }] },
        };
        static Ds3.CustomLookAtTwistModifierTwistParam Part(short from, short to) => new() { m_startBoneIndex = from, m_endBoneIndex = to, m_targetRotationRate = 1 };
        static Ds3.hkbVariableBindingSet Bind(string path) => new()
            { m_bindings = [new Ds3.hkbVariableBindingSetBinding { m_memberPath = path, m_variableIndex = 1, m_bindingType = Ds3.BindingType.BINDING_TYPE_VARIABLE }] };
        var modifiers = new Ds3.hkbModifierList
        {
            m_enable = true,
            m_modifiers =
            [
                new Ds3.hkbModifierList { m_enable = false, m_modifiers = [new Ds3.CustomLookAtTwistModifier { m_enable = true, m_ModifierID = 5, m_twistParam = [Part(4, 5)] }] },
                new Ds3.CustomLookAtTwistModifier { m_enable = true, m_ModifierID = 1, m_LeftLimitAngle = 30, m_twistParam = [Part(soul, soul == 6 ? (short)7 : soul), Part(5, 4)] },
                new Ds3.hkbJigglerModifier { m_enable = true, m_jigglerGroups = [new Ds3.hkbJigglerGroup { m_boneIndices = new Ds3.hkbBoneIndexArray { m_boneIndices = [8] }, m_stiffness = 20 }] },
                new Ds3.hkbFootIkControlsModifier { m_enable = true },
                new Ds3.hkbGetHandleOnBoneModifier { m_enable = true, m_name = "L_Foot_Target", m_animationBoneIndex = 3, m_variableBindingSet = Bind("handleOut") },
                new Ds3.hkbHandIkControlsModifier
                {
                    m_enable = true, m_variableBindingSet = Bind("hands:0/controlData/targetHandle"),
                    m_hands = [new Ds3.hkbHandIkControlsModifierHand { m_enable = true, m_handIndex = 0, m_controlData = new Ds3.hkbHandIkControlData { m_transformOnFraction = 1 } }],
                },
            ],
        };
        return (data, new Ds3.hkbBehaviorGraph
        {
            m_data = new Ds3.hkbBehaviorGraphData { m_stringData = new Ds3.hkbBehaviorGraphStringData { m_variableNames = ["TurnGain", "L_Foot_Target"] } },
            m_rootGenerator = new Ds3.hkbStateMachine
                { m_states = [new Ds3.hkbStateMachineStateInfo { m_generator = new Ds3.hkbModifierGenerator { m_modifier = modifiers, m_generator = new Ds3.hkbBehaviorReferenceGenerator() } }] },
        });
    }

    private static List<Ds3.hkbVariableValue> Words(params int[] values) => values.Select(v => new Ds3.hkbVariableValue { m_value = v }).ToList();

    /// <summary>A template with a turn 2 of its own and a hand pinned to a bone DS3's character hasn't.</summary>
    private static (hkbCharacterData, hkbBehaviorGraph) Template()
    {
        var data = new hkbCharacterData
        {
            m_stringData = new hkbCharacterStringData { m_characterPropertyNames = ["RefTwistNeckStart", "RefTwistNeckEnd", "RefTwistEnable", "RefTwistLeftLimitAngle"] },
            m_characterPropertyValues = new hkbVariableValueSet
                { m_wordVariableValues = new[] { 1, 1, 0, BitConverter.SingleToInt32Bits(100) }.Select(v => new hkbVariableValue { m_value = v }).ToList() },
            m_propertySheets =
            [
                new hkbFootIkDriverInfo { m_legs = [new hkbFootIkDriverInfo.Leg { m_ankleIndex = 3, m_maxFootPitchDegrees = 10 }] },
                new hkbHandIkDriverInfo { m_hands = [new hkbHandIkDriverInfo.Hand { m_wristIndex = 3 }] },
            ],
        };
        static hkbVariableBindingSet Bind(string path) => new()
            { m_bindings = [new hkbVariableBindingSet.Binding { m_memberPath = path, m_variableIndex = 0, m_bindingType = hkbVariableBindingSet.Binding.BindingType.BINDING_TYPE_VARIABLE }] };
        var modifiers = new hkbModifierList
        {
            m_enable = true,
            m_modifiers =
            [
                new hkbModifierList { m_enable = true, m_modifiers = [new CustomLookAtTwistModifier { m_enable = true, m_ModifierID = 2, m_twistParam = [new CustomLookAtTwistModifier.TwistParam { m_startBoneIndex = 1, m_endBoneIndex = 2 }] }] },
                new hkbModifierList
                {
                    m_enable = true,
                    m_modifiers =
                    [
                        new hkbFootIkControlsModifier { m_enable = false, m_controlData = new hkbFootIkControlData { m_gains = new hkbFootIkGains { m_onOffGain = 0.2f } } },
                        new hkbGetHandleOnBoneModifier { m_enable = true, m_name = "L_Hand_Target", m_animationBoneIndex = 3, m_variableBindingSet = Bind("handleOut") },
                        new hkbHandIkControlsModifier
                        {
                            m_enable = true, m_variableBindingSet = Bind("hands:0/controlData/targetHandle"),
                            m_hands = [new hkbHandIkControlsModifier.Hand { m_enable = true, m_controlData = new hkbHandIkControlData { m_transformOnFraction = 1 } }],
                        },
                    ],
                },
            ],
        };
        return (data, new hkbBehaviorGraph
        {
            m_data = new hkbBehaviorGraphData
            {
                m_stringData = new hkbBehaviorGraphStringData { m_variableNames = ["L_Hand_Target"] },
                m_variableInfos = [new hkbVariableInfo { m_type = hkbVariableInfo.VariableType.VARIABLE_TYPE_POINTER }], m_variableBounds = [new hkbVariableBounds()],
                m_variableInitialValues = new hkbVariableValueSet { m_wordVariableValues = [new hkbVariableValue()], m_variantVariableValues = [null] },
            },
            m_rootGenerator = new hkbStateMachine
                { m_states = [new hkbStateMachine.StateInfo { m_generator = new hkbModifierGenerator { m_modifier = modifiers, m_generator = new hkbBehaviorReferenceGenerator() } }] },
        });
    }
}
