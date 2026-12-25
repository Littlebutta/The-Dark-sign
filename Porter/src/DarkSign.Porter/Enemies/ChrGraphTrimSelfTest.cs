using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>enemy-selftest's checks of <see cref="ChrGraphTrim"/> and of the moves the full graph gives a character.</summary>
public static class ChrGraphTrimSelfTest
{
    public static void Run(Action<string, bool> check)
    {
        // The full graph: a guard machine with three blends (the middle one's own transition leads to the last), an attack
        // machine and a parry machine, each under a state of the master.
        var full = Graph(["W_GuardStart", "W_Attack3100", "W_Attack3001", "W_Parried", "GuardAdd_to_GuardNoAdd"], ["Other", "TurnGain"],
            Sm("Master_SM", 7,
                State("Guard", 7, Sm("Guard_SM", 0,
                    [State("GuardAdd", 0, Move("GuardAdd", 30, "a000_000030"), (4, 2)), State("Attack3100", 1, Move("Attack3100", 3100, "a000_003100", "a001_003100")),
                        State("GuardNoAdd", 2, Pick("GuardNoAdd", "a000_001100", "a001_001100", "a002_001100"))],
                    (0, 0), (1, 1))),
                State("Attack", 3, Sm("Attack_SM", 1, [State("Attack3001", 1, Move("Attack3001", 3001, "a000_003001"))], (2, 1))),
                State("Parry", 5, Sm("Parry_SM", 0, [State("Parried", 0, Move("Parried", 8200, "a000_008200"))], (3, 0)))));
        var strings = full.m_data!.m_stringData!;
        // The template's: only the attack.
        hkbBehaviorGraph own(params string[] events) => Graph(events.Length > 0 ? [.. events] : [.. strings.m_eventNames!], ["TurnGain"],
            Sm("Master_SM", 3, State("Attack", 3, Sm("Attack_SM", 1, [State("Attack3001", 1, Move("Attack3001", 3001, "a000_003001"))], (2, 1)))));

        check("graph trim: a template's graph counts as a trimmed copy only with the full graph's events, states and clips",
            ChrGraphTrim.Mismatch(own(), full) is null && ChrGraphTrim.Mismatch(own("W_Attack3001"), full) is not null && ChrGraphTrim.Mismatch(full, own()) is not null);
        check("graph trim: the AI's attacks are the states a W_Attack event leads to, in any machine (3100 out of a guard)",
            ChrGraphTrim.AttackMoves(full).Order().SequenceEqual([3001, 3100]));

        var character = own();
        var all = ChrGraphTrim.Trim(character, full, new HashSet<(int, int)> { (0, 3001), (0, 3100), (1, 1100), (2, 1100) });
        var machines = all.OfType<hkbStateMachine>().ToDictionary(m => m.m_name!);
        var guard = machines.GetValueOrDefault("Guard_SM");
        var names = character.m_data!.m_stringData!;
        check("graph trim: DS3's guard moves get their machine; a machine with nothing left to play (parry) goes with its state",
            machines.Keys.Order().SequenceEqual(["Attack_SM", "Guard_SM", "Master_SM"]) && machines["Master_SM"].m_states.Select(s => s!.m_stateId).SequenceEqual([7, 3])
            && guard!.m_states.Select(s => s!.m_name).SequenceEqual(["Attack3100", "GuardNoAdd"]));
        check("graph trim: a selector says where its places went, one with all its clips doesn't",
            guard is not null && ((hkbManualSelectorGenerator)guard.m_states[1]!.m_generator!).m_generatorPreDeleteIndex.SequenceEqual([(short)-1, (short)0, (short)1])
            && (HavokGraph.All(ChrGraphTrim.Trim(own(), full, new HashSet<(int, int)> { (0, 1100), (1, 1100), (2, 1100) })
                .OfType<hkbStateMachine>().First(m => m.m_name == "Guard_SM")).OfType<hkbManualSelectorGenerator>().First()).m_generatorPreDeleteIndex.Count == 0);
        check("graph trim: a removed state's transition to one that stays becomes a wildcard, wildcards to removed states go, the start state is the lowest that stays",
            guard is { m_startStateId: 1 } && guard.m_wildcardTransitions!.m_transitions.Select(t => (t.m_eventId, t.m_toStateId)).SequenceEqual([(1, 1), (4, 2)])
            && guard.m_wildcardTransitions.m_transitions[1].m_flags.HasFlag(hkbStateMachine.TransitionInfo.TransitionFlags.FLAG_IS_LOCAL_WILDCARD));
        var clips = all.OfType<hkbClipGenerator>().ToList();
        check("graph trim: the animation list is the trimmed graph's, in the character's own folder, and every clip points at its line",
            names.m_animationNames.Count == 4 && clips.All(c => names.m_animationNames[c.m_animationInternalId] == $@"..\Model\chr\c7000\hkx\{c.m_animationName}.hkx"));
        check("graph trim: a character property is bound by its place in the character's own list",
            all.OfType<hkbVariableBindingSet>().SelectMany(b => b.m_bindings).All(b => b.m_variableIndex == 0) && names.m_characterPropertyNames.SequenceEqual(["TurnGain"]));
        check("graph trim: the full graph itself is untouched",
            strings.m_animationNames.Count == 8 && HavokGraph.All(full).OfType<hkbStateMachine>().Count() == 4 && HavokGraph.All(full).OfType<hkbClipGenerator>().Count() == 8);
        // DS3's own names: the fight stance its map scripts ask for as animation 20.
        var stance = Graph(["W_IdleDefault", "W_IdleBattle"], ["TurnGain"],
            Sm("Idles_SM", 0, [State("IdleDefault", 0, Move("Idle", 0, "a000_000000")), State("IdleBattle", 1, Move("IdleBattle", 20, "a000_000020"))], (0, 0), (1, 1)));
        int places = ChrGraphTrim.Answer(HavokGraph.All(stance));
        check("graph names: DS3's scripts can ask for the fight stance (W_Event0020 leads where W_IdleBattle does)",
            places == 1 && stance.m_data!.m_stringData!.m_eventNames.SequenceEqual(["W_IdleDefault", "W_IdleBattle", "W_Event0020"]) && stance.m_data.m_eventInfos.Count == 3
            && ((hkbStateMachine)stance.m_rootGenerator!).m_wildcardTransitions!.m_transitions.Select(t => (t.m_eventId, t.m_toStateId)).SequenceEqual([(0, 0), (1, 1), (2, 1)]));
        check("graph names: ... and for the turns, 5002 half round to the left in a fight, 5011 to the right when calm",
            ChrGraphTrim.Ds3Events.Count == 13 && ChrGraphTrim.Ds3Events["W_Event5002"] == "W_TurnBattle_Left180" && ChrGraphTrim.Ds3Events["W_Event5011"] == "W_TurnDefault_Right90");
        check("graph names: ... once, and nothing for a graph without that stance",
            ChrGraphTrim.Answer(HavokGraph.All(stance)) == 0 && ChrGraphTrim.Answer(HavokGraph.All(own())) == 0 && !strings.m_eventNames.Contains("W_Event0020"));
        check("graph trim: an entry counts with a file, borrowed or by playing another entry whole; one that leads nowhere doesn't",
            ChrGraphTrim.Moves([((0, 1), (0, 1), null), ((0, 2), (0, 1), null), ((0, 4), null, (0, 3)), ((0, 3), null, (0, 2)), ((0, 5), (0, 9), (0, 6))], new HashSet<(int, int)> { (0, 1) })
                .Order().SequenceEqual([(0, 1), (0, 2), (0, 3), (0, 4)]));

        // Moves the full graph can play get a file (copied from a clip of the same kind) and an entry.
        var tae = new TAE { Format = TAE.TAEFormat.SDT, Animations = [], Flags = new byte[8], SkeletonName = "skeleton.hkt", SibName = "c7000.sib", ID = 200007000 };
        tae.Animations.Add(new TAE.Animation(1100, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = 0 }, "a000_000000.hkt"));
        var bnd = new BND4();
        foreach (int id in new[] { 0, 3001, 43000 })
            bnd.Files.Add(new BinderFile(SoulsFormats.Binder.FileFlags.Flag1, 1000000000 + id, $@"N:\GR\data\INTERROOT_win64\chr\c7000\hkx\a000_{id:D6}.hkx", [(byte)(id % 251)]));
        (BND4, BinderFile, int) Carrier(int index, int id) => (bnd, bnd.Files[index], id);
        var added = ChrGraphClips.AddPlayableMoves(tae, [(0, 3001), (0, 3100), (0, 1100), (0, 8030), (0, 8200), (0, 43001), (1, 3100)], new HashSet<(int, int)> { (0, 0), (0, 3001), (0, 43000) },
            [(new HashSet<(int, int)> { (0, 3100), (0, 1100), (0, 8030), (0, 3001) }, [Carrier(0, 0), Carrier(1, 3001)]), (new HashSet<(int, int)> { (0, 43001) }, [Carrier(2, 43000)])]);
        check("graph trim: each DS3 move the full graph can play gets its own file from the nearest clip of its kind and an entry playing it; 8030 (another move in DS3) and moves DS3 lacks don't",
            added.Files.Order().SequenceEqual([(0, 1100), (0, 3100), (0, 43001)])
            && bnd.Files.Select(f => f.ID - 1000000000).SequenceEqual([0, 1100, 3001, 3100, 43000, 43001])
            && bnd.Files.First(f => f.ID == 1000003100).Bytes[0] == 3001 % 251 && bnd.Files.First(f => f.ID == 1000043001).Bytes[0] == 43000 % 251
            && tae.Animations.Select(a => a.ID).SequenceEqual([1100L, 3100L, 43001L])
            && tae.Animations[0] is { AnimFileName: "a000_001100.hkt", MiniHeader: TAE.Animation.AnimMiniHeader.Standard { ImportsHKX: false } });

        // A move only the AI names, whose nearest move has its state in another machine, still gets an attack state.
        var guarded = Graph(["W_Attack3100", "W_Attack3001"], ["TurnGain"],
            Sm("Master_SM", 0, State("Guard", 0, Sm("Guard_SM", 1, [State("Attack3100", 1, Move("Attack3100", 3100, "a000_003100"))], (0, 1))),
                State("Attack", 1, Sm("Attack_SM", 1, [State("Attack3001", 1, Move("Attack3001", 3001, "a000_003001"))], (1, 1)))));
        int states = ChrMoves.AddStates(guarded, [new ChrMoves.Added(3105, 3100)]);
        var attacks = HavokGraph.All(guarded).OfType<hkbStateMachine>().First(m => m.m_name == "Attack_SM");
        check("extra attacks: a donor whose state is in the guard machine leaves the new attack to the nearest state of the attack machine",
            states == 1 && attacks.m_states.Select(s => s!.m_name).SequenceEqual(["Attack3001", "Attack3105"]) && attacks.m_wildcardTransitions!.m_transitions.Count == 2);
    }

    private static hkbBehaviorGraph Graph(List<string> events, List<string> properties, hkbStateMachine root)
    {
        var strings = new hkbBehaviorGraphStringData { m_eventNames = events!, m_characterPropertyNames = properties! };
        var graph = new hkbBehaviorGraph
        {
            m_rootGenerator = root,
            m_data = new hkbBehaviorGraphData
            {
                m_stringData = strings,
                m_eventInfos = events.Select(_ => new hkbEventInfo()).ToList(),
                m_characterPropertyInfos = properties.Select(_ => new hkbVariableInfo()).ToList(),
            },
        };
        foreach (var clip in HavokGraph.All(graph).OfType<hkbClipGenerator>())
        {
            clip.m_animationInternalId = (short)strings.m_animationNames.Count;
            strings.m_animationNames.Add($@"..\Model\chr\c7000\hkx\{clip.m_animationName}.hkx");
        }
        foreach (var binding in HavokGraph.All(graph).OfType<hkbVariableBindingSet>().SelectMany(b => b.m_bindings))
            binding.m_variableIndex = properties.IndexOf("TurnGain");
        return graph;
    }

    private static hkbStateMachine Sm(string name, int start, params hkbStateMachine.StateInfo[] states) => Sm(name, start, states, []);

    private static hkbStateMachine Sm(string name, int start, hkbStateMachine.StateInfo[] states, params (int Event, int To)[] wildcards) => new()
    {
        m_name = name, m_startStateId = start, m_states = [.. states], m_wildcardTransitions = Transitions(wildcards),
        m_variableBindingSet = new hkbVariableBindingSet
        {
            m_bindings = [new hkbVariableBindingSet.Binding { m_memberPath = "turnGain", m_bindingType = hkbVariableBindingSet.Binding.BindingType.BINDING_TYPE_CHARACTER_PROPERTY }],
        },
    };

    private static hkbStateMachine.StateInfo State(string name, int id, hkbGenerator generator, params (int Event, int To)[] transitions) =>
        new() { m_name = name, m_stateId = id, m_generator = generator, m_transitions = Transitions(transitions) };

    private static hkbStateMachine.TransitionInfoArray? Transitions((int Event, int To)[] transitions) => transitions.Length == 0 ? null : new()
    {
        m_transitions = transitions.Select(t => new hkbStateMachine.TransitionInfo { m_eventId = t.Event, m_toStateId = t.To }).ToList(),
    };

    /// <summary>Elden Ring's plain selector, which picks one of its generators by place.</summary>
    private static hkbManualSelectorGenerator Pick(string name, params string[] clips) => new() { m_name = name, m_generators = Clips(clips) };

    private static CustomManualSelectorGenerator Move(string name, int id, params string[] clips) => new()
    {
        m_name = name + "_CMSG", m_animId = id, m_generators = Clips(clips),
    };

    private static List<hkbGenerator?> Clips(string[] clips) => clips.Select(c => (hkbGenerator?)new hkbClipGenerator { m_animationName = c, m_name = c + "_hkx_AutoSet_00" }).ToList();
}
