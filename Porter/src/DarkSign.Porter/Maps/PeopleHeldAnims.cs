using DarkSign.Porter.Enemies;
using DarkSign.Porter.Havok;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The scripted animations of DS3's characters (not the player) that never end by themselves: the character is held in
/// them until a script plays another animation. A DS3 map script can't wait for such an animation to end in Elden Ring.
/// <para>
/// DS3's common event 20006006 (the Fire Keeper's level-up gesture, and two more people's) runs
/// <c>Rotate Character(person, player, 20000, wait)</c>, then waits for the talk to end and plays the closing 20001.
/// The Fire Keeper's behaviour script (DS3's c1400.hks, kept in her ported c7041.hks) sends 20000 on to
/// <c>W_Event30000</c> when it ends, and 30000 is a looping clip with nothing after it: the gesture is held there until
/// 20001. In Elden Ring that wait never finished, so the event never reached the closing animation and she stayed in
/// the gesture after every level-up (1.0.913, 1.0.931 and 1.0.949; the 1.0.949 test-menu log shows the event's "busy"
/// flag 74000138 on from the level-up until the session ended, and the built event's later lines can only be skipped
/// by that wait). The player's kneel had the same fault and the same cure (<see cref="PlayerEventAnims.Held"/>, PR #387).
/// </para>
/// </summary>
public static class PeopleHeldAnims
{
    /// <summary>
    /// The held animations of DS3 character <paramref name="model"/> (cNNNN): a state whose clip loops with nothing to
    /// hand over to, or one that hands over (its behaviour script's W_EventN on update, or the graph's own "next
    /// state" transitions) only to held states. Empty when DS3 has no behaviour graph for it.
    /// </summary>
    public static HashSet<long> Of(GameArchives ds3, string model)
    {
        var behPath = $"/chr/{model}.behbnd.dcx";
        if (!ds3.Contains(behPath))
            return [];
        var behbnd = BND4.Read(ds3.Read(behPath));
        var hkx = behbnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)).MaxBy(f => f.Bytes.Length);
        if (hkx is null)
            return [];
        var graph = Ds3BehaviorGraph.Read(hkx.Bytes);
        var hksPath = $"/action/script/{model}.hks";
        Dictionary<string, BehaviourScript.Function>? script = null;
        if (ds3.Contains(hksPath))
        {
            try { script = BehaviourScript.Read(ds3.Read(hksPath)).Named(); }
            catch (InvalidDataException) { script = null; }
        }
        return Held(graph.ByAnim, script);
    }

    /// <summary><see cref="Of"/> for a graph's states (by animation) and its behaviour script's functions (null: no script).</summary>
    public static HashSet<long> Held(IReadOnlyDictionary<int, Ds3BehaviorGraph.State> states, IReadOnlyDictionary<string, BehaviourScript.Function>? script)
    {
        var memo = new Dictionary<int, bool>();
        bool Holds(int id, HashSet<int> path)
        {
            if (memo.TryGetValue(id, out var known))
                return known;
            if (!states.TryGetValue(id, out var state) || !path.Add(id))
                return false;
            bool held;
            var handOvers = script is not null && script.TryGetValue(state.Name + "_onUpdate", out var f) ? EventChains.HandOvers(f) : [];
            if (handOvers.Count > 0)
                held = handOvers.All(h => h.StartsWith("W_Event", StringComparison.Ordinal) && int.TryParse(h.AsSpan(7), out var next) && Holds(next, path));
            else if (state.Looping)
                held = true;
            else
                held = state.EndType == Ds3BehaviorGraph.EndNextState && state.Next.Count > 0 && state.Next.All(n => Holds(n.ToAnim, path));
            path.Remove(id);
            return memo[id] = held;
        }
        var result = new HashSet<long>();
        foreach (var id in states.Keys)
            if (Holds(id, []))
                result.Add(id);
        return result;
    }

    /// <summary>
    /// Every DS3 entity of the maps' characters -> its held animations (<see cref="Of"/>, read once per model); null for
    /// an entity no map places. The player (10000) is left to <see cref="EventPort.HeldPlayerAnims"/>.
    /// </summary>
    public static Func<long, IReadOnlySet<long>?> Lookup(GameArchives ds3, IEnumerable<MapId> maps, List<string> notes)
    {
        var models = new Dictionary<long, string>();
        foreach (var id in maps.Distinct())
        {
            var path = MapPorter.MsbPath(id);
            if (!ds3.Contains(path))
                continue;
            try
            {
                foreach (var part in MSB3.Read(ds3.Read(path)).Parts.Enemies)
                    if (part.EntityID > 0 && !string.IsNullOrEmpty(part.ModelName))
                        models.TryAdd(part.EntityID, part.ModelName);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"{id}: characters not read ({ex.Message})");
            }
        }
        var byModel = new Dictionary<string, IReadOnlySet<long>>(StringComparer.OrdinalIgnoreCase);
        return entity =>
        {
            if (!models.TryGetValue(entity, out var model))
                return null;
            lock (byModel)
            {
                if (byModel.TryGetValue(model, out var held))
                    return held;
                try { held = Of(ds3, model); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    notes.Add($"{model}: behaviour not read ({ex.Message})");
                    held = new HashSet<long>();
                }
                return byModel[model] = held;
            }
        };
    }
}
