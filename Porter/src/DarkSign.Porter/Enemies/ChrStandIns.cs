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
/// another state): guard hits, steps, landings the engine and the HKS pick. These play whatever the AI is, so
/// they keep the nearest DS3 move of the same kind, which is how the DS3 body reacts there.</item>
/// <item><b>Looked for first</b> (<see cref="AsksFirst"/>): the behaviour script plays the move only if the character has it, and has an
/// answer for a character that hasn't, the same in both games: no knockdown for a giant, no stagger of the stance for a
/// hollow, no war cry on seeing an enemy. A stand-in says yes where DS3 says no, so up to PR #611 14 of 20 characters
/// compared fell into a borrowed stance break, and Iudex Gundyr reeled from hits he shrugs off. Walking goes the same way: the script
/// takes the first move there is of the calm walk 2300 and the fighting walk 2000, and most of DS3's enemies have only the second. Up to PR
/// #612 the calm walk was filled with the nearest move by number, the RUN 2100, so 11 of 20 patrolled at a run (Gundyr, the Lothric Knight's
/// kind), a calm run became a walk, and one that can't step sideways walked backwards instead. A plain death went the same way until PR #613: the
/// script picks one of the variations at random, and those DS3 hasn't got were filled with a death by fire or a body flung away. Where DS3 has
/// no such move there is none.</item>
/// <item><b>Never asked for again</b> (<see cref="NewFlinch"/>): Elden Ring's own flinches, once the character reacts by DS3's rules
/// (<see cref="ScriptRules.Reactions"/>).</item>
/// </list>
/// Method (RULE 3): the state machine layout (hkbStateMachine states, wildcard and state transitions, the graph's event
/// name list) is Havok's, read with HKLib; the W_Attack&lt;id&gt; / W_Event&lt;id&gt; convention is Elden Ring's, as
/// <see cref="ChrMoves"/> uses it to add attacks.
/// </summary>
public static partial class ChrStandIns
{
    /// <summary>
    /// Per DS3 character with think rows of its own (it thinks with DS3's AI), the whole numbers its AI scripts may ask
    /// for (<see cref="AiPort.AskableFor"/>); null while DS3's AI isn't read. A character missing here keeps the
    /// template's AI, which may ask for any template move, so it keeps every stand-in.
    /// </summary>
    public static IReadOnlyDictionary<int, IReadOnlySet<int>>? Named { get; set; }

    /// <summary>
    /// Elden Ring's flinches by the way the weapon swung (small 8030-8037, middle 8040-8047, large 8050-8057). Its script raises a hit
    /// that sets off blood loss or frostbite to one of them where they exist, so they go even though nothing else asks. DS3's 8030-8033, a
    /// smallest flinch its script never plays, are another thing (<see cref="ChrGraphClips.MeansAnotherMove"/>).
    /// </summary>
    public static bool NewFlinch(int id) => id is >= 8030 and <= 8057 && id % 10 <= 7;

    /// <summary>
    /// The moves Elden Ring's shared script plays only after asking whether the character has them (IsExistAnime,
    /// GetDirOfPlayableDamage, GetRandomIndex over every function of c9997.hks, 2026-12-24), but for those of <see cref="NewFlinch"/> and
    /// falling asleep, which DS3 has none of and Elden Ring's weapons ask for: standing calm (0), in and out of a fight (1020, 1040, 1700), being summoned (1800), walking and
    /// running in a fight, on guard, about to parry and calm (its move tables, the same in both games: 200x 2100, 203x 2130, 204x 2140, 2300 2310), turning
    /// (5000 + 10 for calm, 20 on guard, 30 about to parry, + the direction), falling
    /// and landing (7010, 7020, 7401, 76xx), DS3's flinches (8000-8025), blows that throw the body (8100-8130), a weak spot's (814x), a jump attack's
    /// (815x-817x), the lightest hit's (819x), a guard's second moves (8201, 8221), bounced and parried (83xx, 85xx), the
    /// second and third move of its own (8601...), a broken stance (870x), thrown off a mount (885x), twitches on top of a move (9000-9499; the
    /// still pose 9500 they mix with stays), the ways to die besides the plain one (10010 by fire, 10030 by a weak spot, 10040 blown up, 10050 flung,
    /// 10060 upwards, 10100 and 10110 the plain death's variations, one of which is picked at random; each with its lying pose, + 1), resisting
    /// sleep, dying in it, collapsed in sleep. Without them it takes the plain death 10000 and pose 10001, as DS3's script does.
    /// </summary>
    public static bool AsksFirst(int id) => id is 0 or (>= 2000 and <= 2003) or (>= 2030 and <= 2033) or (>= 2040 and <= 2043) or 2100 or 2130 or 2140 or 2300 or 2310
        or (>= 5000 and <= 5035) or 1020 or 1040 or 1700 or 1800 or 7010 or 7020 or 7401 or 7600 or 7610 or 7620
        or (>= 8000 and <= 8025) or 8100 or 8101 or 8110 or (>= 8120 and <= 8123) or 8130 or (>= 8140 and <= 8145) or (>= 8150 and <= 8179)
        or (>= 8190 and <= 8199) or 8201 or 8221 or 8300 or 8310 or 8500 or 8501 or (>= 8601 and <= 8609) or (>= 8700 and <= 8703)
        or (>= 8851 and <= 8853) or (>= 9000 and <= 9499) or (>= 10010 and <= 10199) or 12010 or 12011 or 12020 or 14110 or 14111;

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
    /// <paramref name="refused"/>: moves the character is to say it hasn't got (<see cref="AsksFirst"/>, <see cref="NewFlinch"/>). Their
    /// entries go whatever else plays their file, but for one that another move borrows whole.
    /// </summary>
    public static (HashSet<(int Section, int Id)> Files, HashSet<(int Section, int Id)> Entries) Drops(
        IEnumerable<(int Section, int Id)> files,
        IReadOnlyList<((int Section, int Id) Key, (int Section, int Id)? File, (int Section, int Id)? Borrows)> entries,
        Func<(int Section, int Id), bool> isStandIn, IReadOnlySet<int> askedOnly, IReadOnlySet<int>? named,
        Func<(int Section, int Id), bool>? refused = null)
    {
        var dropFiles = new HashSet<(int, int)>();
        var dropEntries = new HashSet<(int, int)>();
        bool gone((int Section, int Id) k) => refused?.Invoke(k) == true;
        // Without DS3's AI (named is null) the template's may ask for any of the template's moves.
        bool unasked((int Section, int Id) k) => gone(k) || named is not null && isStandIn(k) && askedOnly.Contains(k.Id) && !named.Contains(k.Id);
        dropEntries.UnionWith(entries.Select(e => e.Key).Where(gone));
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
                if (dropEntries.Contains(e.Key) && !gone(e.Key) && e.File is { } f && !dropFiles.Contains(f) && dropEntries.Remove(e.Key))
                    changed = true;
        }
        return (dropFiles, dropEntries);
    }

    /// <summary>"3xxx x41 (3016,3017,...)": IDs by block of a thousand, largest first.</summary>
    public static string Summary(IEnumerable<int> ids) =>
        string.Join(" ", ids.Distinct().GroupBy(id => id / 1000).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => $"{g.Key}xxx x{g.Count()} ({string.Join(",", g.Order().Take(6))}{(g.Count() > 6 ? ",..." : "")})"));
}
