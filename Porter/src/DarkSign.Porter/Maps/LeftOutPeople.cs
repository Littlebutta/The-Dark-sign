using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// What a DS3 map's scripts still expect of the characters the port leaves out because they stand on a map state no
/// DS3 script puts the map in (<see cref="MapStates.LeftOut"/>, the enemy port's "left out that belong to another
/// state of the map").
/// <para>
/// DS3 uses such characters as helpers. Irithyll's Anri of Astora at Aldrich's fog wall (3700707 / 3700712, talk
/// scripts t370291 / t370296, layer bits 14 / 15 of the map states 1200 / 1201 that only DS3's engine picks) stands
/// in the fight's start region and runs the talk script that turns on 13705687. Aldrich's start event (m37 13705810)
/// waits for her in that region before it switches his AI on, and for 13705687 before it shows his bar; DS3's music
/// event waits for 13705687 too. With her left out, neither ever happened: Aldrich stood still, with no bar and no
/// music (Devin's 1.0.913 playtest, 2026-12-04). Measured on every DS3 boss start event: this is the only start that
/// asks about a character other than the player, and 13705687 the only flag one waits for that only a talk script of
/// a left-out character sets.
/// </para>
/// <list type="bullet">
/// <item><see cref="InArea"/>: "is this left-out character in this region" gets the answer DS3's map file gives
/// (<see cref="EventPort.AbsentInArea"/>).</item>
/// <item><see cref="TalkFlags"/>: flags the map's script reads that only left-out characters' talk scripts turn on
/// (no event script and no placed person's talk script does). The map's script turns them on when it loads, as the
/// helper's talk script did in DS3 (DS3's 5xxx map flags are reset on load and the helper set them again).</item>
/// </list>
/// </summary>
public sealed class LeftOutPeople
{
    private readonly Dictionary<int, System.Numerics.Vector3> _where = new();
    private readonly Dictionary<int, MSB3.Region> _regions = new();

    /// <summary>The left-out characters with an entity ID: DS3 entity -> name.</summary>
    public SortedDictionary<int, string> People { get; } = new();

    /// <summary>DS3 flags to turn on at load (see the class summary).</summary>
    public SortedSet<long> TalkFlags { get; } = new();

    public static readonly LeftOutPeople None = new();

    /// <summary>Whether DS3's map has the left-out character <paramref name="entity"/> in region <paramref name="region"/>; null for anyone else.</summary>
    public bool? InArea(long entity, long region) =>
        _where.TryGetValue((int)entity, out var p) && _regions.TryGetValue((int)region, out var r) ? MsbPort.Inside(r, p) : null;

    /// <summary>The DS3 SetEventFlag talk command (bank 1, id 11: flag, state).</summary>
    private const int TalkCommandBank = 1, TalkSetFlag = 11;

    /// <summary>
    /// Plans one DS3 map: <paramref name="layers"/> is the layer mask the port keeps (<see cref="MapStates.Layers"/>),
    /// <paramref name="talk"/> the map's talk binder (null: none), <paramref name="script"/> the map's script and
    /// <paramref name="eventScripts"/> every DS3 event script (for the flags any of them sets).
    /// </summary>
    public static LeftOutPeople Plan(MSB3 msb, uint layers, BND4? talk, EMEVD script, IEnumerable<EMEVD> eventScripts)
    {
        var plan = new LeftOutPeople();
        foreach (var r in msb.Regions.GetEntries())
            if (r.EntityID > 0)
                plan._regions.TryAdd(r.EntityID, r);
        var keptTalk = new HashSet<int>();
        var leftTalk = new HashSet<int>();
        foreach (var e in msb.Parts.Enemies)
        {
            bool left = MsbPort.OtherState(e, layers);
            if (left && e.EntityID > 0)
            {
                plan._where.TryAdd(e.EntityID, e.Position);
                plan.People.TryAdd(e.EntityID, e.Name);
            }
            if (e.TalkID > 0)
                (left ? leftTalk : keptTalk).Add(e.TalkID);
        }
        if (talk is null || leftTalk.Count == 0)
            return plan;

        var setByLeft = new HashSet<long>();
        var setByKept = new HashSet<long>();
        foreach (var file in talk.Files)
        {
            var leaf = ItemText.Leaf(file.Name);
            if (!leaf.StartsWith('t') || !leaf.EndsWith(".esd", StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(leaf.AsSpan(1, leaf.Length - 5), out var id) || !(leftTalk.Contains(id) || keptTalk.Contains(id)))
                continue;
            var into = keptTalk.Contains(id) ? setByKept : setByLeft;
            foreach (var flag in FlagsTurnedOn(ESD.Read(file.Bytes)))
                into.Add(flag);
        }
        setByLeft.ExceptWith(setByKept);
        if (setByLeft.Count == 0)
            return plan;
        var setByEvents = new HashSet<long>();
        foreach (var s in eventScripts)
            foreach (var ins in s.Events.SelectMany(e => e.Instructions))
                if (ins.Bank == 2003 && ins.ID is 2 or 62 && ins.ArgData.Length >= 4)
                    setByEvents.Add(BitConverter.ToUInt32(ins.ArgData, 0));
        var read = ScriptValues(script);
        foreach (var flag in setByLeft)
            if (FlagMap.IsDs3Temp(flag) && !setByEvents.Contains(flag) && read.Contains(flag))
                plan.TalkFlags.Add(flag);
        return plan;
    }

    /// <summary>The flags a talk script turns on with a fixed number (SetEventFlag(flag, 1) anywhere in it).</summary>
    public static IEnumerable<long> FlagsTurnedOn(ESD esd)
    {
        foreach (var group in esd.StateGroups.Values)
            foreach (var state in group.Values)
                foreach (var c in TalkPort.Commands(state))
                {
                    if (c.CommandBank != TalkCommandBank || c.CommandID != TalkSetFlag || c.Arguments.Count < 2)
                        continue;
                    if (BonfireTravel.Literal(c.Arguments[0]) is { } f and > 0 && BonfireTravel.Literal(c.Arguments[1]) == 1)
                        yield return f;
                }
    }

    /// <summary>Every 32-bit value at a 4-byte boundary of the script's instruction arguments (what it may read).</summary>
    private static HashSet<long> ScriptValues(EMEVD script)
    {
        var values = new HashSet<long>();
        foreach (var ins in script.Events.SelectMany(e => e.Instructions))
            for (int i = 0; i + 4 <= ins.ArgData.Length; i += 4)
                values.Add(BitConverter.ToUInt32(ins.ArgData, i));
        return values;
    }

    /// <summary>The map script's load lines: turn each of <see cref="TalkFlags"/> on (Elden Ring 2003[66]: flag type, flag, state).</summary>
    public IEnumerable<EMEVD.Instruction> LoadLines(Func<long, long> moveFlag) =>
        TalkFlags.Select(f => RunEvents.Make(2003, 66, (byte)0, (uint)moveFlag(f), (byte)1));
}
