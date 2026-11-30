using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Template moves DS3 has no move of the same ID for. Up to 1.0.8xx every one was filled with the nearest DS3 move
/// (<see cref="ChrPort.ChooseMove"/>): 266 on the Corvian Villager (c6080 on c4373), 540 on the vomiting one. Which of
/// them can ever play is read from the character's behaviour graph (c9997.hkx in its behbnd), the same way for every
/// enemy:
/// <list type="bullet">
/// <item><b>Asked for by number</b>: the clip's state is entered only by events that name the move's ID (W_Attack3016
/// for the AI, W_Event3016 for map scripts). Since the enemy thinks with DS3's AI
/// (<see cref="AiPort"/>) and runs DS3's map scripts, only an ID those scripts name is ever asked for; DS3 asked for
/// none of these on this body (it has no move of that ID). Such a move gets no stand-in: its file and TAE entry are
/// left out, as Elden Ring itself leaves thousands of graph clips without a file (vanilla c4373: 3,843,
/// reports/enemy-glitch-1129 round 3). An ID any DS3 or Elden Ring common AI script names keeps its stand-in, so an
/// asked-for move never plays an empty clip (a rest pose that never ends).</item>
/// <item><b>Played by the behaviour itself</b>: any other entry (W_Damage..., W_Turn..., a start state, a blend from
/// another state): hit reactions, turns, deaths, falls the engine and the HKS pick. These play whatever the AI is, so
/// they keep the nearest DS3 move of the same kind, which is how the DS3 body reacts there.</item>
/// </list>
/// Method (RULE 3): the state machine layout (hkbStateMachine states, wildcard and state transitions, the graph's event
/// name list) is Havok's, read with HKLib; the W_Attack&lt;id&gt; / W_Event&lt;id&gt; convention is Elden Ring's, as
/// <see cref="ChrMoves"/> uses it to add attacks.
/// </summary>
public static partial class ChrStandIns
{
    /// <summary>
    /// The whole numbers DS3's AI scripts and Elden Ring's shared AI scripts name (<see cref="AiPort.AskableNumbers"/>),
    /// set once DS3's AI is read; null while it isn't (the templates' AI may ask for any template move).
    /// </summary>
    public static IReadOnlySet<int>? Named { get; set; }

    /// <summary>DS3 characters with NpcThinkParam rows of their own (they think with DS3's AI; the rest keep the template's).</summary>
    public static IReadOnlySet<int> Ds3Thinks { get; set; } = new HashSet<int>();

    [GeneratedRegex(@"^a(\d{3})_(\d{6})$", RegexOptions.IgnoreCase)]
    private static partial Regex ClipName();

    [GeneratedRegex(@"^W_(?:Attack|Event)(\d+)$")]
    private static partial Regex NumberedEvent();

    /// <summary>
    /// The move IDs of a graph whose every clip sits in a state entered only by the two request events naming that ID:
    /// W_Attack&lt;id&gt; (the AI) and W_Event&lt;id&gt; (map scripts). Any other event, numbered or not (W_IdleUnique700,
    /// W_DamageSmall), may come from the engine or the HKS and counts as played. A clip outside
    /// any state, in a start state with no entry, or in a state any other event enters is played by the behaviour.
    /// </summary>
    public static HashSet<int> AskedOnly(IHavokObject root)
    {
        var all = HavokGraph.All(root);
        var events = all.OfType<hkbBehaviorGraphStringData>().FirstOrDefault()?.m_eventNames ?? [];
        var asked = new HashSet<int>();
        var played = new HashSet<int>();
        var inState = new HashSet<hkbClipGenerator>(ReferenceEqualityComparer.Instance);
        foreach (var sm in all.OfType<hkbStateMachine>())
        {
            var entries = new Dictionary<int, List<int>>();
            void Add(hkbStateMachine.TransitionInfoArray? list)
            {
                foreach (var t in list?.m_transitions ?? [])
                    (entries.TryGetValue(t.m_toStateId, out var l) ? l : entries[t.m_toStateId] = []).Add(t.m_eventId);
            }
            Add(sm.m_wildcardTransitions);
            foreach (var s in sm.m_states)
                Add(s?.m_transitions);
            foreach (var state in sm.m_states)
            {
                if (state?.m_generator is null || state.m_generator is hkbStateMachine)
                    continue;
                var clips = ClipsOutsideMachines(state.m_generator);
                inState.UnionWith(clips);
                var ins = entries.GetValueOrDefault(state.m_stateId) ?? [];
                foreach (var clip in clips)
                {
                    if (Key(clip) is not { } key)
                        continue;
                    bool byNumber = ins.Count > 0 && ins.All(e => e >= 0 && e < events.Count && events[e] is { } name
                        && NumberedEvent().Match(name) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var id) && id == key.Id);
                    (byNumber ? asked : played).Add(key.Id);
                }
            }
        }
        foreach (var clip in all.OfType<hkbClipGenerator>())
            if (!inState.Contains(clip) && Key(clip) is { } key)
                played.Add(key.Id);
        asked.ExceptWith(played);
        return asked;
    }

    /// <summary>The IDs asked for only by number in every graph file of a behbnd (an ID another file plays is not).</summary>
    public static HashSet<int> AskedOnly(BND4 behbnd)
    {
        var asked = new HashSet<int>();
        var played = new HashSet<int>();
        var compendium = behbnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
        foreach (var file in behbnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)))
            lock (AnimPort.HavokLock)
            {
                IHavokObject root;
                try { root = AnimPort.ReadEr(file.Bytes, compendium); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
                var onlyAsked = AskedOnly(root);
                asked.UnionWith(onlyAsked);
                played.UnionWith(ChrGraphClips.Clips(root).Select(k => k.Id).Where(id => !onlyAsked.Contains(id)));
            }
        asked.ExceptWith(played);
        return asked;
    }

    private static (int Section, int Id)? Key(hkbClipGenerator clip) =>
        clip.m_animationName is { } name && ClipName().Match(name) is { Success: true } m
            ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : null;

    /// <summary>The clip generators under a node, not going into nested state machines (their states are judged on their own).</summary>
    private static List<hkbClipGenerator> ClipsOutsideMachines(IHavokObject start)
    {
        var found = new List<hkbClipGenerator>();
        var seen = new HashSet<IHavokObject>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<IHavokObject>();
        stack.Push(start);
        while (stack.Count > 0)
        {
            var obj = stack.Pop();
            if (!seen.Add(obj) || obj is hkbStateMachine)
                continue;
            if (obj is hkbClipGenerator clip)
                found.Add(clip);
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
        return found;
    }

    /// <summary>
    /// The template animation files (section, ID) to leave out instead of filling with a stand-in, and the TAE entries
    /// that go with them. A file goes only when every entry playing it is a stand-in nothing asks for
    /// (<paramref name="askedOnly"/> and not in <paramref name="named"/>), and no entry that stays borrows one of those
    /// entries. <paramref name="entries"/>: every TAE entry as (its key, the file it plays or null when it plays another
    /// entry whole, the entry it borrows from). <paramref name="isStandIn"/>: the file's own move is not DS3's.
    /// </summary>
    public static (HashSet<(int Section, int Id)> Files, HashSet<(int Section, int Id)> Entries) Drops(
        IEnumerable<(int Section, int Id)> files,
        IReadOnlyList<((int Section, int Id) Key, (int Section, int Id)? File, (int Section, int Id)? Borrows)> entries,
        Func<(int Section, int Id), bool> isStandIn, IReadOnlySet<int> askedOnly, IReadOnlySet<int>? named)
    {
        var dropFiles = new HashSet<(int, int)>();
        var dropEntries = new HashSet<(int, int)>();
        if (named is null)
            return (dropFiles, dropEntries); // the templates' AI: it may ask for any of the template's moves
        bool unasked((int Section, int Id) k) => isStandIn(k) && askedOnly.Contains(k.Id) && !named.Contains(k.Id);
        foreach (var file in files)
        {
            if (!unasked(file))
                continue;
            var players = entries.Where(e => e.File == file).ToList();
            if (players.All(p => unasked(p.Key)))
            {
                dropFiles.Add(file);
                dropEntries.UnionWith(players.Select(p => p.Key));
            }
        }
        // An entry that stays and borrows a dropped one keeps it (and its file).
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (var e in entries)
                if (!dropEntries.Contains(e.Key) && e.Borrows is { } b && dropEntries.Remove(b))
                {
                    changed = true;
                    if (entries.FirstOrDefault(x => x.Key == b).File is { } f)
                        dropFiles.Remove(f);
                }
            foreach (var e in entries)
                if (dropEntries.Contains(e.Key) && e.File is { } f && !dropFiles.Contains(f) && dropEntries.Remove(e.Key))
                    changed = true;
        }
        return (dropFiles, dropEntries);
    }

    /// <summary>"3xxx x41 (3016,3017,...)": IDs by block of a thousand, largest first.</summary>
    public static string Summary(IEnumerable<int> ids) =>
        string.Join(" ", ids.Distinct().GroupBy(id => id / 1000).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => $"{g.Key}xxx x{g.Count()} ({string.Join(",", g.Order().Take(6))}{(g.Count() > 6 ? ",..." : "")})"));
}
