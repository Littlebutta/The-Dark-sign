using DarkSign.Core;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Which DS3 event flags something in DS3's own files can turn on: an event script (with the values it hands on to the
/// events it starts), an item lot once picked up, or a talk script. The shops ask before they make a ware wait for a flag
/// (<see cref="ShopShelves"/>): a ware whose flag nothing turns on would never be for sale.
/// </summary>
public static class Ds3FlagSources
{
    /// <summary>How deep events starting events are followed (DS3's own go two deep).</summary>
    private const int Depth = 4;

    /// <summary>The flags the event scripts of these maps, DS3's common scripts and its item lots can turn on.</summary>
    public static HashSet<long> Read(GameArchives ds3, IEnumerable<MapId> maps, ParamStore? ds3Params, List<string> notes)
    {
        var flags = new HashSet<long>();
        EMEVD? Script(string path)
        {
            try { return ds3.Contains(path) ? EMEVD.Read(ds3.Read(path)) : null; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                notes.Add($"  shops: {path} not read ({ex.GetType().Name}: {ex.Message}); wares waiting for its flags are for sale from the start");
                return null;
            }
        }
        var common = Script(MapEvents.CommonFunc);
        foreach (var path in maps.Distinct().Select(MapEvents.ScriptPath).Append("/event/common.emevd.dcx"))
            if (Script(path) is { } script)
                flags.UnionWith(TurnedOn(script, common));
        if (ds3Params?.Get("ItemLotParam") is { } lots)
            flags.UnionWith(TurnedOn(lots));
        return flags;
    }

    /// <summary>The flags an event script turns on. <paramref name="common"/> holds the shared events it starts.</summary>
    public static HashSet<long> TurnedOn(EMEVD script, EMEVD? common)
    {
        var flags = new HashSet<long>();
        var own = ById(script);
        var shared = common is null ? [] : ById(common);
        var seen = new HashSet<string>();

        void Run(EMEVD.Event e, Dictionary<long, EMEVD.Event> among, byte[] values, int depth)
        {
            if (depth > Depth || !seen.Add($"{(among == shared ? "s" : "")}{e.ID}:{Convert.ToHexString(values)}"))
                return;
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins.Bank is not (2000 or 2003))
                    continue;
                var a = Filled(e, i, values);
                switch (ins.Bank, ins.ID)
                {
                    case (2000, 0) when a.Length >= 8 && among.TryGetValue(BitConverter.ToUInt32(a, 4), out var started):    // Initialize Event (slot, event, values)
                        Run(started, among, a[8..], depth + 1);
                        break;
                    case (2000, 6) when a.Length >= 4 && shared.TryGetValue(BitConverter.ToUInt32(a, 0), out var started):   // Initialize Common Event (event, values)
                        Run(started, shared, a[4..], depth + 1);
                        break;
                    case (2003, 2 or 62) when a.Length >= 5 && a[4] != 0:                 // Set Event Flag (flag, state), alone or for the session
                        flags.Add(BitConverter.ToUInt32(a, 0));
                        break;
                    case (2003, 17 or 22 or 63) when a.Length >= 9 && a[8] != 0:          // one at random, or all, of a range (first, last, state)
                        uint first = BitConverter.ToUInt32(a, 0), last = BitConverter.ToUInt32(a, 4);
                        for (uint f = first; f <= last && f - first < 10_000; f++)
                            flags.Add(f);
                        break;
                }
            }
        }

        // An event that takes values is run where it is started (with them); the others by themselves.
        foreach (var e in script.Events.Where(e => e.Parameters.Count == 0))
            Run(e, own, [], 0);
        flags.Remove(0);
        return flags;
    }

    /// <summary>The flags DS3's item lots turn on once they are picked up.</summary>
    public static IEnumerable<long> TurnedOn(PARAM lots) =>
        lots.Rows.Select(r => (long)PeopleArmour.Cell(r, "getItemFlagId")).Where(f => f > 0);

    /// <summary>
    /// The flags a talk script turns on: named in its "set a flag" commands (1:11, and 5:11 with a condition in front), or
    /// handed to a state group that does.
    /// </summary>
    public static HashSet<long> TurnedOn(ESD esd)
    {
        var flags = new HashSet<long>();
        // (state group, argument) a group turns on
        var handed = new HashSet<(long Group, int Arg)>();

        IEnumerable<byte[]> Flags(ESD.CommandCall c)
        {
            if (c.CommandBank == TalkPort.GroupBank)
                return c.Arguments.Where((_, i) => handed.Contains((c.CommandID, i)));
            if (c.CommandID != TalkPort.SetFlagCommand || c.CommandBank is not (1 or 5))
                return [];
            int at = c.CommandBank == 5 ? 1 : 0;
            return c.Arguments.Count > at + 1 && Single(c.Arguments[at + 1]) is not TalkPort.Lit { Value: 0 } ? [c.Arguments[at]] : [];
        }

        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var (group, states) in esd.StateGroups)
                foreach (var flag in states.Values.SelectMany(TalkPort.Commands).SelectMany(Flags).ToList())
                    if (Single(flag) is { } n)
                    {
                        if (n is TalkPort.Lit { Value: > 0 } l)
                            flags.Add(l.Value);
                        else if (TalkPort.ArgIndex(n) is >= 0 and var arg)
                            grew |= handed.Add((group, arg));
                    }
        }
        return flags;
    }

    /// <summary>An argument that is one value (a number, a state group's argument), without its wrapping; null for anything else.</summary>
    private static TalkPort.Node? Single(byte[] argument) => TalkPort.Parse(argument) is [var n] ? TalkPort.Core(n) : null;

    private static Dictionary<long, EMEVD.Event> ById(EMEVD script) => script.Events.GroupBy(e => e.ID).ToDictionary(g => g.Key, g => g.First());

    /// <summary>An instruction's arguments with the values its event was started with filled in.</summary>
    private static byte[] Filled(EMEVD.Event e, int instruction, byte[] values)
    {
        var a = (byte[])e.Instructions[instruction].ArgData.Clone();
        foreach (var p in e.Parameters.Where(p => p.InstructionIndex == instruction))
            if (p.SourceStartByte + p.ByteCount <= values.Length && p.TargetStartByte + p.ByteCount <= a.Length)
                Array.Copy(values, p.SourceStartByte, a, p.TargetStartByte, p.ByteCount);
        return a;
    }
}
