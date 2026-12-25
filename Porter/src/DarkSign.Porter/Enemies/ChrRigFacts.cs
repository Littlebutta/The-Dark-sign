using System.Globalization;
using System.Numerics;
using HKLib.hk2018;
using SoulsFormats;
using DarkSign.Porter.Havok;
using Ds3 = HKX2;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What <see cref="ChrRig"/> carries over, read from a character's finished files of either game as plain lines with bones by name, so
/// that <see cref="EnemyParity"/> can hold the port's against DS3's. Only what both games keep is listed.
/// </summary>
internal static class ChrRigFacts
{
    /// <summary>DS3's lines. What does nothing there (<see cref="ChrRig.Result.Idle"/>) is not among them.</summary>
    public static SortedSet<string> OfDs3(BND4 behbnd, IReadOnlyList<string> names, IReadOnlyList<int> parents) =>
        OfDs3(ChrRig.Own(behbnd).SelectMany(f => Maps.CollisionPort.ReadDs3(f.Bytes).m_namedVariants ?? []).Select(v => (object?)v.m_variant), names, parents);

    internal static SortedSet<string> OfDs3(IEnumerable<object?> roots, IReadOnlyList<string> names, IReadOnlyList<int> parents)
    {
        var lines = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        string Bone(int at) => Name(names, at);
        foreach (var root in roots)
            if (root is Ds3.hkbCharacterData data)
            {
                Table(lines, data.m_stringData?.m_characterPropertyNames, data.m_characterPropertyValues?.m_wordVariableValues?.Select(v => v.m_value).ToList(), Bone);
                if (data.m_footIkDriverInfo is { } feet)
                {
                    lines.Add($"feet: up {F(feet.m_raycastDistanceUp)} down {F(feet.m_raycastDistanceDown)} align {F(feet.m_forwardAlignFraction)} {F(feet.m_sidewaysAlignFraction)}");
                    foreach (var l in (feet.m_legs ?? []).Where(l => ChrRig.Bones.Below(parents, l.m_hipIndex, l.m_kneeIndex) && ChrRig.Bones.Below(parents, l.m_kneeIndex, l.m_ankleIndex)))
                        lines.Add($"leg {Bone(l.m_hipIndex)} {Bone(l.m_kneeIndex)} {Bone(l.m_ankleIndex)}: knee {V(l.m_kneeAxisLS)}, {F(l.m_footPlantedAnkleHeightMS)} {F(l.m_footRaisedAnkleHeightMS)} {F(l.m_minAnkleHeightMS)} {F(l.m_maxAnkleHeightMS)}");
                }
                int n = 0;
                foreach (var h in data.m_handIkDriverInfo?.m_hands ?? [])
                    lines.Add($"limb {n++}: {Bone(h.m_shoulderIndex)} {Bone(h.m_elbowIndex)} {Bone(h.m_wristIndex)}, elbow {V(h.m_elbowAxisLS)}");
            }
            else if (root is Ds3.hkbBehaviorGraph graph)
            {
                var targets = new Dictionary<int, string>();
                foreach (var modifier in ChrRig.Ds3Modifiers(graph.m_rootGenerator))
                    switch (modifier)
                    {
                        case Ds3.CustomLookAtTwistModifier t:
                            foreach (var p in (t.m_twistParam ?? []).Where(p => ChrRig.Bones.Below(parents, p.m_startBoneIndex, p.m_endBoneIndex)))
                                Turn(lines, t.m_ModifierID, Bone(p.m_startBoneIndex), Bone(p.m_endBoneIndex),
                                    [p.m_targetRotationRate, p.m_newTargetGain, p.m_onGain, p.m_offGain, t.m_UpLimitAngle, t.m_DownLimitAngle, t.m_LeftLimitAngle, t.m_RightLimitAngle, t.m_SensingAngle]);
                            break;
                        case Ds3.hkbFootIkControlsModifier:
                            lines.Add("feet are set down");
                            break;
                        case Ds3.hkbGetHandleOnBoneModifier h:
                            foreach (var b in h.m_variableBindingSet?.m_bindings ?? [])
                                targets[b.m_variableIndex] = Bone(h.m_animationBoneIndex);
                            break;
                        case Ds3.hkbHandIkControlsModifier c:
                            foreach (var b in c.m_variableBindingSet?.m_bindings ?? [])
                                Pin(lines, b.m_memberPath, i => i < c.m_hands.Count && c.m_hands[i].m_enable ? c.m_hands[i].m_handIndex : null, targets.GetValueOrDefault(b.m_variableIndex));
                            break;
                        case Ds3.hkbJigglerModifier j:
                            foreach (var g in j.m_jigglerGroups ?? [])
                                Soft(lines, (g.m_boneIndices?.m_boneIndices ?? []).Select(b => Bone(b)), [g.m_mass, g.m_stiffness, g.m_damping, g.m_maxElongation, g.m_maxCompression]);
                            break;
                    }
            }
        return lines;
    }

    /// <summary>The bones of the port's skeleton, from its animation binders' files.</summary>
    public static List<string> PortBones(IReadOnlyList<BinderFile> files)
    {
        var skeleton = files.First(f => ItemText.Leaf(f.Name).Equals("skeleton.hkx", StringComparison.OrdinalIgnoreCase));
        lock (AnimPort.HavokLock)
            return AnimPort.Container((hkRootLevelContainer)AnimPort.ReadEr(skeleton.Bytes,
                files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes)).m_skeletons.First()!.m_bones.Select(b => b.m_name ?? "").ToList();
    }

    /// <summary>The port's lines.</summary>
    public static SortedSet<string> OfPort(BND4 behbnd, IReadOnlyList<string> names)
    {
        var compendium = behbnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
        List<object?> roots;
        lock (AnimPort.HavokLock)
            roots = ChrRig.Own(behbnd).SelectMany(f => (AnimPort.ReadEr(f.Bytes, compendium) as hkRootLevelContainer)?.m_namedVariants.Select(v => (object?)v.m_variant) ?? []).ToList();
        return OfPort(roots, names);
    }

    internal static SortedSet<string> OfPort(IEnumerable<object?> roots, IReadOnlyList<string> names)
    {
        var lines = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        string Bone(int at) => Name(names, at);
        foreach (var root in roots)
            if (root is hkbCharacterData data)
            {
                Table(lines, data.m_stringData?.m_characterPropertyNames, data.m_characterPropertyValues?.m_wordVariableValues.Select(v => v.m_value).ToList(), Bone);
                foreach (var feet in data.m_propertySheets.OfType<hkbFootIkDriverInfo>())
                {
                    lines.Add($"feet: up {F(feet.m_raycastDistanceUp)} down {F(feet.m_raycastDistanceDown)} align {F(feet.m_forwardAlignFraction)} {F(feet.m_sidewaysAlignFraction)}");
                    foreach (var l in feet.m_legs)
                        lines.Add($"leg {Bone(l.m_hipIndex)} {Bone(l.m_kneeIndex)} {Bone(l.m_ankleIndex)}: knee {V(l.m_kneeAxisLS)}, {F(l.m_footPlantedAnkleHeightMS)} {F(l.m_footRaisedAnkleHeightMS)} {F(l.m_minAnkleHeightMS)} {F(l.m_maxAnkleHeightMS)}");
                }
                int n = 0;
                foreach (var h in data.m_propertySheets.OfType<hkbHandIkDriverInfo>().SelectMany(i => i.m_hands))
                    lines.Add($"limb {n++}: {Bone(h.m_shoulderIndex)} {Bone(h.m_elbowIndex)} {Bone(h.m_wristIndex)}, elbow {V(h.m_elbowAxisLS)}");
            }
            else if (root is hkbBehaviorGraph graph)
            {
                var targets = new Dictionary<int, string>();
                foreach (var modifier in Modifiers(graph.m_rootGenerator))
                    switch (modifier)
                    {
                        case CustomLookAtTwistModifier t:
                            foreach (var p in t.m_twistParam)
                                Turn(lines, t.m_ModifierID, Bone(p.m_startBoneIndex), Bone(p.m_endBoneIndex),
                                    [p.m_targetRotationRate, p.m_newTargetGain, p.m_onGain, p.m_offGain, t.m_UpLimitAngle, t.m_DownLimitAngle, t.m_LeftLimitAngle, t.m_RightLimitAngle, t.m_SensingAngle]);
                            break;
                        case hkbFootIkControlsModifier:
                            lines.Add("feet are set down");
                            break;
                        case hkbGetHandleOnBoneModifier h:
                            foreach (var b in h.m_variableBindingSet?.m_bindings ?? [])
                                targets[b.m_variableIndex] = Bone(h.m_animationBoneIndex);
                            break;
                        case hkbHandIkControlsModifier c:
                            foreach (var b in c.m_variableBindingSet?.m_bindings ?? [])
                                Pin(lines, b.m_memberPath ?? "", i => i < c.m_hands.Count && c.m_hands[i].m_enable ? c.m_hands[i].m_handIndex : null, targets.GetValueOrDefault(b.m_variableIndex));
                            break;
                        case hkbJigglerModifier j:
                            foreach (var g in j.m_jigglerGroups)
                                Soft(lines, (g?.m_boneIndices?.m_boneIndices ?? []).Select(b => Bone(b)), [g!.m_mass, g.m_stiffness, g.m_damping, g.m_maxElongation, g.m_maxCompression]);
                            break;
                    }
            }
        return lines;
    }

    private static IEnumerable<hkbModifier> Modifiers(hkbGenerator? generator) => generator switch
    {
        hkbStateMachine machine => machine.m_states.SelectMany(s => Modifiers(s?.m_generator)),
        hkbModifierGenerator around => Modifiers(around.m_generator).Concat(Flat(around.m_modifier)),
        _ => [],
    };

    private static IEnumerable<hkbModifier> Flat(hkbModifier? modifier) => modifier switch
    {
        null or { m_enable: false } => [],
        hkbModifierList list => list.m_modifiers.SelectMany(Flat),
        _ => [modifier],
    };

    private static void Table(SortedSet<string> lines, IReadOnlyList<string?>? names, IReadOnlyList<int>? values, Func<int, string> bone)
    {
        for (int i = 0; i < (names?.Count ?? 0) && i < (values?.Count ?? 0); i++)
            if (ChrRig.IsTurnValue(names![i]))
                lines.Add($"{names[i]} = {(ChrRig.IsBone(names[i]!) ? bone((short)values![i]) : values![i].ToString(CultureInfo.InvariantCulture))}");
    }

    private static void Turn(SortedSet<string> lines, int id, string start, string end, float[] values) =>
        lines.Add($"turn {id} {start} to {end}: {string.Join(" ", values.Select(F))}");

    /// <summary>"hands:2/controlData/targetHandle" and what stands behind it.</summary>
    private static void Pin(SortedSet<string> lines, string path, Func<int, int?> limb, string? target)
    {
        if (path.StartsWith("hands:", StringComparison.Ordinal) && path.EndsWith("/targetHandle", StringComparison.Ordinal)
            && int.TryParse(path.AsSpan(6, path.IndexOf('/') - 6), out int at) && limb(at) is { } number)
            lines.Add($"limb {number} follows {target ?? "nothing"}");
    }

    private static void Soft(SortedSet<string> lines, IEnumerable<string> bones, float[] values) => lines.Add($"soft {string.Join(" ", bones)}: {string.Join(" ", values.Select(F))}");

    private static string Name(IReadOnlyList<string> names, int at) => at < 0 ? "none" : at < names.Count ? names[at] : $"bone {at}";
    private static string F(float value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    private static string V(Vector4 v) => $"{F(v.X)} {F(v.Y)} {F(v.Z)}";
}
