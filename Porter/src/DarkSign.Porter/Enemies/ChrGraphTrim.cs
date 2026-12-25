using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using HKLib.hk2018;
using HKLib.Serialization.hk2018.Binary;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Gives a ported character the parts of Elden Ring's enemy behaviour graph its own moves need. Every Elden Ring enemy
/// runs one common graph (c9997.hkx: 119 state machines, 1010 states, 714 moves), but FromSoftware ships each character
/// a copy trimmed to the moves that character has: a clip without a TAE entry is removed, a selector or state left with
/// no clip goes with it, and a state machine left with no state too. A ported DS3 character took its template's copy,
/// so every DS3 move the template happens to lack was unplayable, whole groups at a time: the Hollow Soldiers and
/// Lothric Knights had no guard (30, 1100, 1101, 2030-2033, 8200), no side steps (6001-6003), no parried or guard-broken
/// reaction and no ladder, on 119 of 157 characters ("DS3 moves with no place in the template").
/// <para>
/// So the graph is trimmed again from the full one (<see cref="FullGraphChr"/>), to the ported character's own TAE
/// entries: DS3's moves get their states, selectors, transitions and W_ events exactly as Elden Ring wires them, and
/// nothing stays that has no animation (a state with no clip holds the skeleton in its rest pose and never ends).
/// Method (RULE 3): the trimming rules below were read off Elden Ring's own files, by trimming the full graph to the
/// TAE entries of c2100, c3000, c3060, c3080, c3800, c4340 and c4650 and comparing with the graph each one ships
/// (2026-12-24); Havok classes read and written with HKLib.
/// </para>
/// </summary>
public static partial class ChrGraphTrim
{
    /// <summary>
    /// An Elden Ring character whose behbnd holds the common graph untrimmed. It is a stand-in model with no animations
    /// of its own (it plays c3060's), which is why FromSoftware's tool had nothing to trim it to.
    /// </summary>
    public const int FullGraphChr = 3061;

    private const string GraphFile = "c9997.hkx";

    /// <summary>The common graph untrimmed, set by the enemy port; never changed after that. Null: templates' graphs stay.</summary>
    public static IHavokObject? Full { get; set; }

    [GeneratedRegex(@"^a(\d{3})_(\d{6})$", RegexOptions.IgnoreCase)]
    private static partial Regex ClipName();

    /// <summary>Reads the untrimmed graph from Elden Ring's files; null (with a note) when it isn't there.</summary>
    public static IHavokObject? ReadFull(GameArchives er, List<string> notes)
    {
        try
        {
            var behbnd = BND4.Read(er.Read($"/chr/c{FullGraphChr:D4}.behbnd.dcx"));
            return ReadGraph(behbnd)?.Root ?? throw new InvalidDataException($"c{FullGraphChr:D4}.behbnd has no {GraphFile}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            notes.Add($"behaviour graph: the full common graph could not be read from c{FullGraphChr:D4} ({ex.GetType().Name}: {ex.Message}); every enemy keeps its template's trimmed graph, so DS3 moves the template lacks can't play");
            return null;
        }
    }

    private static (BinderFile File, IHavokObject Root)? ReadGraph(BND4 behbnd)
    {
        var file = behbnd.Files.FirstOrDefault(f => ItemText.Leaf(f.Name).Equals(GraphFile, StringComparison.OrdinalIgnoreCase));
        if (file is null)
            return null;
        var compendium = behbnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
        lock (AnimPort.HavokLock)
            return (file, AnimPort.ReadEr(file.Bytes, compendium));
    }

    /// <summary>
    /// What the full graph can play that the character may use: its clips, when the character's own graph is a trimmed copy
    /// of it. Null when it isn't (<paramref name="why"/>), and the character keeps its template's graph.
    /// </summary>
    public static HashSet<(int Section, int Id)>? Playable(BND4 behbnd, out string why)
    {
        why = "";
        if (Full is not { } full)
            why = "no full graph";
        else if (ReadGraph(behbnd) is not { } own)
            why = $"no {GraphFile}";
        else if (Mismatch(own.Root, full) is { } mismatch)
            why = mismatch;
        else
            return ChrGraphClips.Clips(full);
        return null;
    }

    /// <summary>
    /// Why a character's graph is not a trimmed copy of the full one (null when it is): its events and variables must be
    /// the same lists, and every state machine, state and clip it has must be in the full graph under the same number.
    /// </summary>
    public static string? Mismatch(IHavokObject own, IHavokObject full)
    {
        var (a, b) = (HavokGraph.All(own), HavokGraph.All(full));
        if (a.OfType<hkbBehaviorGraphStringData>().FirstOrDefault() is not { } names || b.OfType<hkbBehaviorGraphStringData>().FirstOrDefault() is not { } fullNames)
            return "no graph string data";
        if (!names.m_eventNames.SequenceEqual(fullNames.m_eventNames))
            return "its events are not the common graph's";
        if (!names.m_variableNames.SequenceEqual(fullNames.m_variableNames))
            return "its variables are not the common graph's";
        static HashSet<(string?, string?, int)> states(List<IHavokObject> all) =>
            all.OfType<hkbStateMachine>().SelectMany(m => m.m_states.OfType<hkbStateMachine.StateInfo>().Select(s => (m.m_name, s.m_name, s.m_stateId))).ToHashSet();
        var fullStates = states(b);
        if (states(a).FirstOrDefault(s => !fullStates.Contains(s)) is { Item2: { } } state)
            return $"its state {state.Item1}/{state.Item2} is not in the common graph";
        var fullClips = ChrGraphClips.Clips(full);
        if (ChrGraphClips.Clips(own).Where(c => !fullClips.Contains(c)).Select(c => ((int, int)?)c).FirstOrDefault() is { } clip)
            return $"its clip a{clip.Item1:D3}_{clip.Item2:D6} is not in the common graph";
        return null;
    }

    /// <summary>
    /// The base moves the AI can ask the full graph for as attacks: those in a state the event W_Attack&lt;id&gt; leads to
    /// (Attack_SM's, and the attacks out of a guard 3100-3104, which both games keep in Guard_SM).
    /// </summary>
    public static HashSet<int> AttackMoves(IHavokObject full)
    {
        var all = HavokGraph.All(full);
        var events = all.OfType<hkbBehaviorGraphStringData>().First().m_eventNames;
        var moves = new HashSet<int>();
        foreach (var machine in all.OfType<hkbStateMachine>())
            foreach (var state in machine.m_states.OfType<hkbStateMachine.StateInfo>())
                if (state.m_generator is CustomManualSelectorGenerator { m_animId: var id }
                    && machine.m_wildcardTransitions?.m_transitions.Any(t => t.m_toStateId == state.m_stateId && t.m_eventId >= 0 && t.m_eventId < events.Count && events[t.m_eventId] == $"W_Attack{id}") == true)
                    moves.Add(id);
        return moves;
    }

    /// <summary>
    /// The moves a character can play: every TAE entry (all its TAE files) whose animation file it has, directly, borrowed
    /// or by playing another entry whole, and every file.
    /// </summary>
    public static HashSet<(int Section, int Id)> Moves(IReadOnlyCollection<((int Section, int Id) Key, (int Section, int Id)? File, (int Section, int Id)? Borrows)> entries,
        IReadOnlySet<(int Section, int Id)> files)
    {
        var has = files.ToHashSet();
        has.UnionWith(entries.Where(e => e.File is { } f && files.Contains(f)).Select(e => e.Key));
        for (int added = 1; added > 0;)
            added = entries.Where(e => e.Borrows is { } b && has.Contains(b) && !has.Contains(e.Key)).Select(e => e.Key).ToList().Count(has.Add);
        return has;
    }

    /// <summary>
    /// The scripted moves DS3's graph answers and Elden Ring's doesn't, each with the event that leads to the same state in both. DS3's map scripts
    /// end a pose or a cutscene with animation 20, "stand in the fight stance" (Yhorm after his entrance, the Abyss Watchers' second half, Emma,
    /// Ludleth, and c6120 in the Painted World between its poses), and make the wyvern of Archdragon Peak turn round with 5002. The program asks for
    /// them as "W_Event" and four digits in both games, names Elden Ring's graph and its list of names (<see cref="Havok.BehaviourNameIds"/>) lack,
    /// so nothing happened. These 13 are all of the 528 names DS3's graph answers that Elden Ring's doesn't.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Ds3Events = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["W_Event0020"] = "W_IdleBattle",
        ["W_Event5000"] = "W_TurnBattle_Left90", ["W_Event5001"] = "W_TurnBattle_Right90", ["W_Event5002"] = "W_TurnBattle_Left180",
        ["W_Event5003"] = "W_TurnBattle_Right180", ["W_Event5004"] = "W_TurnBattle_Left45", ["W_Event5005"] = "W_TurnBattle_Right45",
        ["W_Event5010"] = "W_TurnDefault_Left90", ["W_Event5011"] = "W_TurnDefault_Right90", ["W_Event5012"] = "W_TurnDefault_Left180",
        ["W_Event5013"] = "W_TurnDefault_Right180", ["W_Event5014"] = "W_TurnDefault_Left45", ["W_Event5015"] = "W_TurnDefault_Right45",
    };

    /// <summary>Makes a graph answer <see cref="Ds3Events"/>; how many places now do. Nothing for a name it has already.</summary>
    public static int Answer(IEnumerable<IHavokObject> graph)
    {
        var all = graph.ToList();
        if (all.OfType<hkbBehaviorGraphData>().FirstOrDefault() is not { m_stringData.m_eventNames: { } names } data)
            return 0;
        int places = 0;
        foreach (var (name, like) in Ds3Events)
        {
            int from = names.IndexOf(like);
            if (from < 0 || names.Contains(name))
                continue;
            int to = names.Count;
            foreach (var wildcards in all.OfType<hkbStateMachine>().Select(m => m.m_wildcardTransitions?.m_transitions).OfType<List<hkbStateMachine.TransitionInfo>>())
                foreach (var t in wildcards.Where(t => t.m_eventId == from).ToList())
                {
                    var copy = HavokGraph.ShallowCopy(t);
                    copy.m_eventId = to;
                    wildcards.Add(copy);
                    places++;
                }
            if (!all.OfType<hkbStateMachine>().Any(m => m.m_wildcardTransitions?.m_transitions.Any(t => t.m_eventId == to) == true))
                continue;
            names.Add(name);
            if (from < data.m_eventInfos.Count)
                data.m_eventInfos.Add(HavokGraph.ShallowCopy(data.m_eventInfos[from]));
        }
        return places;
    }

    public sealed record Result(int States, int StatesBefore, int Clips, int ClipsBefore, List<string> Gained);

    /// <summary>
    /// Replaces the character's graph with the full one trimmed to <paramref name="has"/> (the character's TAE entries).
    /// The character keeps its own graph data (events, variables and their first values, character properties).
    /// </summary>
    public static Result? Apply(BND4 behbnd, IReadOnlySet<(int Section, int Id)> has)
    {
        if (Full is not { } full || ReadGraph(behbnd) is not { } own)
            return null;
        var before = HavokGraph.All(own.Root);
        var after = Trim(own.Root, full, has);
        Answer(after);
        using var output = new MemoryStream();
        lock (AnimPort.HavokLock)
            new HavokBinarySerializer().Write(own.Root, output);
        own.File.Bytes = output.ToArray();
        static List<string> machines(List<IHavokObject> all) => all.OfType<hkbStateMachine>().Select(m => m.m_name ?? "").Distinct().ToList();
        static int states(List<IHavokObject> all) => all.OfType<hkbStateMachine.StateInfo>().Count();
        static int clips(List<IHavokObject> all) => all.OfType<hkbClipGenerator>().Select(c => c.m_animationName).Distinct().Count();
        return new Result(states(after), states(before), clips(after), clips(before), machines(after).Except(machines(before)).ToList());
    }

    /// <summary>
    /// The trimming itself, on a graph already read: <paramref name="own"/>'s root generator becomes a copy of
    /// <paramref name="full"/>'s without the clips <paramref name="has"/> lacks. Returns every object of the new graph.
    /// </summary>
    public static List<IHavokObject> Trim(IHavokObject own, IHavokObject full, IReadOnlySet<(int Section, int Id)> has)
    {
        static hkbBehaviorGraph graph(IHavokObject root) => HavokGraph.All(root).OfType<hkbBehaviorGraph>().First();
        var (target, source) = (graph(own), graph(full));
        var data = target.m_data ?? throw new InvalidDataException("the character's graph has no data");
        var names = data.m_stringData ?? throw new InvalidDataException("the character's graph has no string data");
        // "..\..\..\..\Model\chr\c3060\hkx\a000_009500.hkx": the character's own folder, one list entry per clip, whose
        // index is the clip's internal ID.
        var folder = names.m_animationNames.FirstOrDefault(n => n is not null) is { } first ? first[..(first.LastIndexOf('\\') + 1)] : "";
        var trimmed = new Trimmer(has).Copy(source.m_rootGenerator!) as hkbGenerator
                      ?? throw new InvalidDataException("no move of the character is in the common graph");
        target.m_rootGenerator = trimmed;

        var all = HavokGraph.All(own);
        names.m_animationNames.Clear();
        var index = new Dictionary<string, short>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in all.OfType<hkbClipGenerator>())
        {
            if (clip.m_animationName is not { } name)
                continue;
            if (!index.TryGetValue(name, out var id))
            {
                index[name] = id = checked((short)names.m_animationNames.Count);
                names.m_animationNames.Add(folder + name + ".hkx");
            }
            clip.m_animationInternalId = id;
        }
        // Character properties are bound by their place in the list, and the characters' lists differ by an entry.
        var (sourceNames, sourceInfos) = (source.m_data!.m_stringData!.m_characterPropertyNames, source.m_data.m_characterPropertyInfos);
        foreach (var binding in all.OfType<hkbVariableBindingSet>().SelectMany(s => s.m_bindings)
                     .Where(b => b.m_bindingType == hkbVariableBindingSet.Binding.BindingType.BINDING_TYPE_CHARACTER_PROPERTY))
        {
            if (binding.m_variableIndex < 0 || binding.m_variableIndex >= sourceNames.Count)
                continue;
            var name = sourceNames[binding.m_variableIndex];
            int at = names.m_characterPropertyNames.IndexOf(name);
            if (at < 0)
            {
                at = names.m_characterPropertyNames.Count;
                names.m_characterPropertyNames.Add(name);
                data.m_characterPropertyInfos.Add(HavokGraph.ShallowCopy(sourceInfos[binding.m_variableIndex]));
            }
            binding.m_variableIndex = at;
        }
        return all;
    }

    /// <summary>Copies a graph without the clips a character has no move for, and without whatever that leaves empty.</summary>
    private sealed class Trimmer(IReadOnlySet<(int Section, int Id)> has)
    {
        private readonly Dictionary<object, object?> copies = new(ReferenceEqualityComparer.Instance);

        public IHavokObject? Copy(IHavokObject source)
        {
            if (copies.TryGetValue(source, out var done))
                return (IHavokObject?)done;
            if (source is hkbClipGenerator { m_animationName: { } name } && ClipName().Match(name) is { Success: true } m
                && !has.Contains((int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value))))
            {
                copies[source] = null;
                return null;
            }
            var copy = HavokGraph.ShallowCopy(source);
            copies[source] = copy;
            if (source is hkbStateMachine machine)
                return Keep(source, copy, Machine(machine, (hkbStateMachine)copy));
            bool whole = true;
            List<short>? selectorPlaces = null;
            foreach (var field in source.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var value = field.GetValue(source);
                if (value is IHavokObject child)
                {
                    var kept = Copy(child);
                    field.SetValue(copy, kept);
                    // A state, layer, blend child, script or modifier with nothing left to play goes too.
                    whole &= kept is not null || child is not hkbGenerator;
                }
                else if (value is IList list)
                {
                    var items = (IList)Activator.CreateInstance(list.GetType())!;
                    int playable = 0, left = 0;
                    var places = new List<short>();
                    foreach (var item in list)
                    {
                        bool plays = item is hkbGenerator or hkbBlenderGeneratorChild or hkbLayer;
                        playable += plays ? 1 : 0;
                        var kept = item is IHavokObject o ? Copy(o) : item;
                        places.Add(kept is null && plays ? (short)-1 : (short)items.Count);
                        if (kept is null && plays)
                            continue;
                        left += plays ? 1 : 0;
                        items.Add(kept);
                    }
                    field.SetValue(copy, items);
                    whole &= playable == 0 || left > 0;
                    if (source is hkbManualSelectorGenerator && field.Name == nameof(hkbManualSelectorGenerator.m_generators))
                        selectorPlaces = places;
                }
            }
            // A selector picks by number: this list says where each of its first places went (-1 = removed).
            if (copy is hkbManualSelectorGenerator selector && selectorPlaces?.Contains(-1) == true)
                selector.m_generatorPreDeleteIndex = selectorPlaces;
            return Keep(source, copy, whole);
        }

        private IHavokObject? Keep(IHavokObject source, IHavokObject copy, bool keep)
        {
            if (!keep)
                copies[source] = null;
            return keep ? copy : null;
        }

        /// <summary>
        /// A state machine keeps the states that still play something and the transitions between them. A removed state's
        /// own transitions to states that stay become wildcards of the machine, as Elden Ring's trimmed graphs have them
        /// (GuardBlend_Add_to_GuardBlend_NoAdd once GuardBlend_Add is gone). A removed start state is replaced by the
        /// one with the lowest number that stays.
        /// </summary>
        private bool Machine(hkbStateMachine source, hkbStateMachine copy)
        {
            copy.m_eventToSendWhenStateOrTransitionChanges = (hkbEvent)Copy(source.m_eventToSendWhenStateOrTransitionChanges)!;
            copy.m_startStateIdSelector = source.m_startStateIdSelector is { } selector ? (hkbCustomIdSelector?)Copy(selector) : null;
            copy.m_variableBindingSet = source.m_variableBindingSet is { } bindings ? (hkbVariableBindingSet?)Copy(bindings) : null;
            copy.m_states = [];
            var ids = new HashSet<int>();
            var gone = new List<hkbStateMachine.StateInfo>();
            foreach (var state in source.m_states)
                if (state is not null && Copy(state) is hkbStateMachine.StateInfo kept)
                {
                    copy.m_states.Add(kept);
                    ids.Add(kept.m_stateId);
                }
                else if (state is not null)
                    gone.Add(state);
            if (copy.m_states.Count == 0)
                return false;
            foreach (var state in copy.m_states)
                state!.m_transitions = Between(state.m_transitions, ids);
            var wildcards = Between(source.m_wildcardTransitions is { } w ? (hkbStateMachine.TransitionInfoArray?)Copy(w) : null, ids);
            foreach (var transition in gone.SelectMany(s => s.m_transitions?.m_transitions ?? []).Where(t => ids.Contains(t.m_toStateId)))
            {
                wildcards ??= new hkbStateMachine.TransitionInfoArray();
                if (wildcards.m_transitions.Any(t => t.m_eventId == transition.m_eventId && t.m_toStateId == transition.m_toStateId))
                    continue;
                var wildcard = (hkbStateMachine.TransitionInfo)Copy(transition)!;
                wildcard.m_flags |= hkbStateMachine.TransitionInfo.TransitionFlags.FLAG_IS_LOCAL_WILDCARD;
                wildcards.m_transitions.Add(wildcard);
            }
            copy.m_wildcardTransitions = wildcards;
            if (!ids.Contains(source.m_startStateId))
                copy.m_startStateId = ids.Min();
            return true;
        }

        private static hkbStateMachine.TransitionInfoArray? Between(hkbStateMachine.TransitionInfoArray? transitions, HashSet<int> ids)
        {
            if (transitions is null)
                return null;
            transitions.m_transitions.RemoveAll(t => !ids.Contains(t.m_toStateId));
            return transitions.m_transitions.Count > 0 ? transitions : null;
        }
    }
}
