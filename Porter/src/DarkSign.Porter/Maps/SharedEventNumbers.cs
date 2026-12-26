using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Keeps the flags that Elden Ring switches on for finished shared events away from the flags a map's own script uses.
/// <para>
/// <b>What the game does (eldenring.exe 2.7.2, 2026-12-26):</b> an event that ends switches on the flag with its own
/// number (+0x5844e0). A shared one (2000[06] Initialize Common Event) may run many times over, so each start gets a
/// number of its own: map AA_BB's first is AABB5000, the next AABB5001 and so on (+0x575d10, +0x5cc510). The place
/// counted is the start's among all lines of the script file whose index is 6, whatever their bank (gathered when the file
/// loads, +0xce3de0; a line without values counts once in all).
/// </para>
/// <para>
/// <b>What went wrong:</b> DS3 counts the same way but in a block no map uses (map AA_B's first is 2AAB5000: +0x7b50ec,
/// +0x4c29c0), so its map events are free to use 1AAB5000 and up, which the port keeps as AABB5000 and up. In the
/// Undead Settlement the starts 160 to 163 had the four flags of Holy Knight Hodrick's invasion (45025161: he has come):
/// any of those shared events ending told his events that he had come or was gone.
/// </para>
/// <para>
/// <b>The fix:</b> in front of a start whose number a script uses go as many lines that start nothing as it takes to
/// reach a free one. Such a line has a place like any other start, and the game passes it over: Elden Ring's own scripts
/// have some (m10_00_00_00 starts an event 10003710 no file has). Its scripts need none of this, they use no flag in AABB5xxx.
/// </para>
/// </summary>
public static class SharedEventNumbers
{
    /// <summary>The event the added lines name. No file has it.</summary>
    public const uint Nothing = 1_179_999_999;

    /// <summary>Numbers a map has for its shared events before they run into its flags AABB6000 and up.</summary>
    public const int Room = 1000;

    private const int Index = 6, LongestRange = 100;

    // Lines that skip others, with their number in the first byte (DarkScript3's er-common.emedf.json: "Number Of Skipped Lines").
    private static readonly HashSet<(int Bank, int Id)> Skips =
    [
        (1000, 1), (1000, 3), (1000, 5), (1000, 7), (1000, 10), (1000, 109),
        (1003, 1), (1003, 3), (1003, 5), (1003, 7), (1003, 9), (1003, 12), (1003, 202), (1003, 203), (1003, 206), (1003, 212),
        (1004, 0), (1004, 3), (1005, 1),
    ];

    /// <summary>The number of a map's first shared event, or null for the open world, which counts another way.</summary>
    public static uint? First(MapId map) => map.Area is >= 10 and < 50 ? (uint)((map.Area * 100 + map.Block) * 10_000 + 5000) : null;

    /// <summary>Each start of a shared event: its place, the event it is in and the line.</summary>
    public static List<(int Place, EMEVD.Event Event, int Line)> Starts(EMEVD script)
    {
        var starts = new List<(int, EMEVD.Event, int)>();
        int place = 0;
        bool bare = false;
        foreach (var e in script.Events)
            for (int i = 0; i < e.Instructions.Count; i++)
                if (Counts(e.Instructions[i], ref bare))
                {
                    if (IsStart(e.Instructions[i]))
                        starts.Add((place, e, i));
                    place++;
                }
        return starts;
    }

    // Whether a line has a place of its own. The game tells lines apart by where their values are, so all without any share one.
    private static bool Counts(EMEVD.Instruction line, ref bool bare)
    {
        if (line.ID != Index || line.ArgData.Length == 0 && bare)
            return false;
        bare |= line.ArgData.Length == 0;
        return true;
    }

    private static bool IsStart(EMEVD.Instruction line) =>
        line is { Bank: 2000, ID: Index } && line.ArgData.Length >= 8 && BitConverter.ToUInt32(line.ArgData, 4) != Nothing;

    /// <summary>
    /// The numbers from <paramref name="first"/> on that a script names anywhere, in a line or among an event's start
    /// values. Two in a row that rise are taken for a range (Batch Set Event Flags) with all it holds. The event a line
    /// starts is not among them: its number is no question about a flag.
    /// </summary>
    public static HashSet<uint> Named(EMEVD script, uint first)
    {
        var named = new HashSet<uint>();
        foreach (var line in script.Events.SelectMany(e => e.Instructions))
        {
            uint before = 0;
            for (int at = line is { Bank: 2000, ID: 0 or Index } ? 8 : 0; at + 4 <= line.ArgData.Length; at += 4)
            {
                uint value = BitConverter.ToUInt32(line.ArgData, at);
                bool ours = value >= first && value < first + Room;
                if (ours)
                    for (uint n = before > 0 && before < value && value - before <= LongestRange ? before : value; n <= value; n++)
                        named.Add(n);
                before = ours ? value : 0;
            }
        }
        return named;
    }

    /// <summary>The starts whose number the script itself names.</summary>
    public static List<string> Clashes(EMEVD script, MapId map)
    {
        if (First(map) is not { } first)
            return [];
        var taken = Named(script, first);
        return Starts(script).Where(s => taken.Contains(first + (uint)s.Place)).Select(s => $"flag {first + (uint)s.Place} (event {s.Event.ID} line {s.Line})").ToList();
    }

    /// <summary>
    /// Moves the script's shared starts clear of the flags it and <paramref name="others"/> name. To be called last, on the
    /// script as it will be written: a line added later moves the numbers behind it. Returns how many starts got another
    /// number for it and how many are still in the way.
    /// </summary>
    public static (int Moved, int Left) Settle(EMEVD script, MapId map, IEnumerable<EMEVD>? others = null, IEnumerable<long>? flags = null)
    {
        if (First(map) is not { } first)
            return (0, 0);
        var taken = Named(script, first);
        foreach (var other in others ?? [])
            taken.UnionWith(Named(other, first));
        taken.UnionWith((flags ?? []).Where(f => f >= first && f < first + Room).Select(f => (uint)f));
        int place = 0, moved = 0, left = 0;
        bool bare = false;
        foreach (var e in script.Events)
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                if (!Counts(e.Instructions[i], ref bare))
                    continue;
                if (IsStart(e.Instructions[i]) && taken.Contains(first + (uint)place))
                {
                    int by = 1;
                    while (place + by < Room && taken.Contains(first + (uint)(place + by)))
                        by++;
                    if (place + by < Room && Insert(e, i, by))
                    {
                        moved++;
                        i += by;
                        place += by;
                    }
                    else
                        left++;
                }
                place++;
            }
        return (moved, left);
    }

    // Puts lines that start nothing in front of a line; false when a line that skips past it can't be made to skip them too.
    private static bool Insert(EMEVD.Event e, int at, int count)
    {
        var over = Enumerable.Range(0, at).Where(k => Skips.Contains((e.Instructions[k].Bank, e.Instructions[k].ID)) && e.Instructions[k].ArgData.Length > 0).ToList();
        if (over.Any(k => e.Parameters.Any(p => p.InstructionIndex == k && p.TargetStartByte == 0)))
            return false; // how far it skips is a start value
        over.RemoveAll(k => k + 1 + e.Instructions[k].ArgData[0] <= at);
        if (over.Any(k => e.Instructions[k].ArgData[0] + count > byte.MaxValue))
            return false;
        foreach (int k in over)
            e.Instructions[k].ArgData[0] += (byte)count;
        foreach (var p in e.Parameters.Where(p => p.InstructionIndex >= at))
            p.InstructionIndex += count;
        e.Instructions.InsertRange(at, Enumerable.Range(0, count).Select(_ => RunEvents.Make(2000, Index, 0, Nothing)));
        return true;
    }
}
