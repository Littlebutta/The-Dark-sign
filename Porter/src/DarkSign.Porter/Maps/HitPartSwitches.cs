using System.Collections.Concurrent;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// "Change Character HitMask" (2004[27]): the line of a boss script that makes a part of a body impossible to hit, or
/// possible again. Both games keep the switches as 32 bits per character, a bit that is on takes the part away, but
/// they tie a part of the body to a bit in different ways:
/// <list type="bullet">
/// <item><b>DS3</b> (DarkSoulsIII.exe +0x7f3650): the body's .hkxpwv record names a group (bytes 0-1), the group is a
/// RagdollParam row, and the row's partsHitMaskNo is the bit.</item>
/// <item><b>Elden Ring</b> (2.7.2, +0x473570 and +0x4736d0) has no RagdollParam: the bit is the part number in byte 4 of
/// the record, the one "Create NPC Part" goes by too. The group is never read.</item>
/// </list>
/// So a DS3 line converted as it stood switched another part of the body or none: Iudex Gundyr's Pus of Man could be
/// hit before it breaks out (group 1000, bit 0, parts 1 to 3), and the Curse-rotted Greatwood's sacs answered to each
/// other's bits (bit 7 is part 9). Here each line, and each value a script passes to such a line, names the parts DS3's
/// bit stands for on that character, before the scripts are converted.
/// </summary>
public sealed class HitPartSwitches(Func<string, HitPartSwitches.Body?> bodyOf, Emedf ds3Defs)
{
    /// <summary>Elden Ring's part numbers and hit-mask bits: 0 to 31 (it shifts a 32-bit one by the part number).</summary>
    private const int PartNumbers = 32;

    private const int EntityAt = 0, BitAt = 4;

    /// <summary>The parts of one DS3 character behind each hit-mask bit, and a part number none of its bodies has.</summary>
    public sealed record Body(IReadOnlyDictionary<int, int[]> Parts, int Unused)
    {
        /// <summary>What Elden Ring's line must name for DS3's <paramref name="bit"/>: a bit no body answers to does nothing in DS3.</summary>
        public int[] For(int bit) => Parts.GetValueOrDefault(bit) ?? [Unused];
    }

    /// <summary>A DS3 map's script and the models its scripts' entity numbers (and entity groups) stand for.</summary>
    public sealed record Map(string Name, EMEVD Script, Func<int, IReadOnlyCollection<string>> Models);

    // A line that starts an event, and where the values it passes begin.
    private sealed record Call(Map Map, EMEVD.Event In, int Line, EMEVD.Instruction Start, int Values);

    /// <summary>Reads a DS3 .hkxpwv. <paramref name="bitOfGroup"/>: RagdollParam's partsHitMaskNo of a group, null without a row.</summary>
    public static Body Read(byte[] pwv, Func<int, int?> bitOfGroup)
    {
        var parts = new SortedDictionary<int, SortedSet<int>>();
        var used = new HashSet<int>();
        for (int i = 0; Enemies.ChrHitShapes.Ds3Record(pwv, i) is { } record; i++)
        {
            int part = record[4] % PartNumbers;
            used.Add(part);
            if (bitOfGroup(BitConverter.ToInt16(record, 0)) is not (>= 0 and < 32 and var bit))
                continue;
            if (!parts.TryGetValue(bit, out var set))
                parts[bit] = set = [];
            set.Add(part);
        }
        // From the top: part numbers count from 0, and 31 is the weak spot of both games' bodies.
        int unused = Enumerable.Range(0, PartNumbers - 1).Reverse().Where(p => !used.Contains(p)).DefaultIfEmpty(PartNumbers - 2).First();
        return new Body(parts.ToDictionary(p => p.Key, p => p.Value.ToArray()), unused);
    }

    /// <summary>
    /// Points every hit-mask line of these scripts (and of DS3's common events they start) at the parts it means.
    /// Returns what was done; a line that can't be told is named with FAIL and stays as DS3 wrote it.
    /// </summary>
    public string Apply(IReadOnlyCollection<Map> maps, EMEVD? common = null)
    {
        int lines = 0, added = 0;
        var values = new Dictionary<(EMEVD.Instruction Line, int At), int>();
        var done = new SortedSet<string>(StringComparer.Ordinal);
        var failed = new SortedSet<string>(StringComparer.Ordinal);

        void Script(EMEVD script, string name, IReadOnlyCollection<Map> at, Func<long, List<Call>> calls)
        {
            foreach (var e in script.Events)
                for (int k = e.Instructions.Count - 1; k >= 0; k--) // from the end: lines added below don't move the rest
                {
                    var line = e.Instructions[k];
                    if (line is not { Bank: 2004, ID: 27 } || line.ArgData.Length < BitAt + 2)
                        continue;
                    lines++;
                    try
                    {
                        added += Line(e, k, at, calls(e.ID), values, done);
                    }
                    catch (InvalidDataException ex)
                    {
                        failed.Add($"{name} event {e.ID} line {k}: {ex.Message}");
                    }
                }
        }

        foreach (var map in maps)
            Script(map.Script, map.Name, [map], id => Calls(map, 0, id));
        if (common is not null)
            Script(common, "common_func", maps, id => maps.SelectMany(m => Calls(m, 6, id)).ToList());
        foreach (var ((line, at), part) in values)
            line.ArgData[at] = (byte)part;

        return lines == 0 ? "" : $"hit parts: {lines} lines of DS3's scripts that switch parts of a body name the parts they mean "
            + $"({string.Join(", ", done)}{(added > 0 ? $"; {added} lines added, for bits that stand for several parts" : "")})"
            + string.Concat(failed.Select(f => $"{Environment.NewLine}  FAIL hit parts: {f}; the line switches another part than DS3's"));
    }

    /// <summary>One hit-mask line; returns how many lines it was given company by.</summary>
    private int Line(EMEVD.Event e, int k, IReadOnlyCollection<Map> maps, List<Call> calls,
        Dictionary<(EMEVD.Instruction, int), int> values, SortedSet<string> done)
    {
        var line = e.Instructions[k];
        EMEVD.Parameter? Passed(int at) => e.Parameters.FirstOrDefault(p => p.InstructionIndex == k && p.TargetStartByte <= at && at < p.TargetStartByte + p.ByteCount);
        var entity = Passed(EntityAt);
        var bit = Passed(BitAt);
        if ((entity is not null || bit is not null) && calls.Count == 0)
            return 0; // no ported map starts the event

        // The character and the parts of each start of the event (or of the line's own values).
        var starts = new List<(Call? Call, string Model, int Bit, int[] Parts)>();
        foreach (var call in entity is null && bit is null ? [null] : calls.Cast<Call?>())
        {
            int who = entity is null ? BitConverter.ToInt32(line.ArgData, EntityAt) : Value(call!, entity, 4);
            int which = bit is null ? line.ArgData[BitAt] : Value(call!, bit, 1);
            var models = (call is null ? maps : [call.Map]).SelectMany(m => m.Models(who)).Distinct().ToList();
            if (models.Count == 0)
                throw new InvalidDataException($"no character has the number {who}");
            foreach (var model in models)
                starts.Add((call, model, which, (bodyOf(model) ?? throw new InvalidDataException($"DS3's {model} has no body records")).For(which)));
        }

        foreach (var same in starts.GroupBy(s => bit is null ? null : s.Call))
            if (same.Select(s => string.Join(' ', s.Parts)).Distinct().Skip(1).Any())
                throw new InvalidDataException("the characters it is for keep different parts there: "
                    + string.Join(", ", same.Select(s => $"{s.Model} {string.Join(' ', s.Parts)}").Distinct()));
        done.UnionWith(starts.Select(s => $"{s.Model} bit {s.Bit} = part {string.Join(' ', s.Parts)}"));

        if (bit is not null)
        {
            // The value is passed in: it changes where the event is started, so nothing else may go by it.
            long from = bit.SourceStartByte + (BitAt - bit.TargetStartByte);
            if (e.Parameters.Any(p => p.SourceStartByte <= from && from < p.SourceStartByte + p.ByteCount
                    && !(e.Instructions[(int)p.InstructionIndex] is { Bank: 2004, ID: 27 } && p.TargetStartByte == BitAt)))
                throw new InvalidDataException("the bit it is given serves another line too");
            foreach (var (call, model, which, parts) in starts)
            {
                if (parts.Length > 1)
                    throw new InvalidDataException($"{model}'s bit {which} stands for {parts.Length} parts, and the event is given one");
                values[(call!.Start, (int)(call.Values + from))] = parts[0];
            }
            return 0;
        }

        var all = starts[0].Parts;
        line.ArgData[BitAt] = (byte)all[0];
        var more = all.Skip(1).Select(part =>
        {
            var copy = new EMEVD.Instruction(line.Bank, line.ID, (byte[])line.ArgData.Clone()) { Layer = line.Layer };
            copy.ArgData[BitAt] = (byte)part;
            return copy;
        }).ToList();
        InsertAfter(e, k, more, ds3Defs);
        if (entity is not null)
            for (int i = 1; i <= more.Count; i++)
                e.Parameters.Add(new EMEVD.Parameter(k + i, entity.TargetStartByte, entity.SourceStartByte, entity.ByteCount));
        return more.Count;
    }

    /// <summary>The value a start of an event passes to one of its parameters (0 where it passes none).</summary>
    private static int Value(Call call, EMEVD.Parameter p, int bytes)
    {
        long at = call.Values + p.SourceStartByte + (bytes == 1 ? BitAt - p.TargetStartByte : 0);
        if (call.In.Parameters.Any(q => q.InstructionIndex == call.Line && q.TargetStartByte < at + bytes && at < q.TargetStartByte + q.ByteCount))
            throw new InvalidDataException($"event {call.In.ID} passes on a value it was given");
        return at + bytes > call.Start.ArgData.Length ? 0
            : bytes == 1 ? call.Start.ArgData[at] : BitConverter.ToInt32(call.Start.ArgData, (int)at);
    }

    /// <summary>The lines of a map's script that start an event: 2000[00] (slot, event, values), 2000[06] a common one (event, values).</summary>
    private static List<Call> Calls(Map map, int id, long eventId)
    {
        int number = id == 6 ? 0 : 4;
        return map.Script.Events.SelectMany(e => e.Instructions.Select((ins, k) => new Call(map, e, k, ins, number + 4)))
            .Where(c => c.Start.Bank == 2000 && c.Start.ID == id && c.Start.ArgData.Length >= number + 4 && BitConverter.ToUInt32(c.Start.ArgData, number) == eventId)
            .ToList();
    }

    /// <summary>Puts lines behind a line of an event; the event's parameters and the lines that skip past the spot follow.</summary>
    public static void InsertAfter(EMEVD.Event e, int at, IReadOnlyList<EMEVD.Instruction> lines, Emedf defs)
    {
        if (lines.Count == 0)
            return;
        foreach (var p in e.Parameters.Where(p => p.InstructionIndex > at))
            p.InstructionIndex += lines.Count;
        for (int k = 0; k < at; k++)
        {
            var ins = e.Instructions[k];
            if (defs.Get(ins.Bank, ins.ID) is not { } def || !def.Name.StartsWith("SKIP", StringComparison.OrdinalIgnoreCase)
                || def.Args.FirstOrDefault(a => a.Name.Contains("Skipped Lines", StringComparison.OrdinalIgnoreCase)) is not { } count
                || count.Offset >= ins.ArgData.Length || k + 1 + ins.ArgData[count.Offset] <= at)
                continue;
            ins.ArgData[count.Offset] = checked((byte)(ins.ArgData[count.Offset] + lines.Count));
        }
        e.Instructions.InsertRange(at + 1, lines);
    }

    // ---- DS3's files ----

    // The scripts are read once for each kind of number the port looks for: DS3's files are not.
    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<int, string[]>> _models = new();
    private static readonly ConcurrentDictionary<string, Lazy<Body?>> _bodies = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The switches with DS3's own bodies and RagdollParam.</summary>
    public static HitPartSwitches Load(PorterContext ctx, GameArchives ds3, Emedf ds3Defs)
    {
        var ragdoll = new Lazy<PARAM>(() => ctx.LoadParams(PorterGame.DarkSouls3).Get("RagdollParam") ?? throw new InvalidDataException("DS3 has no RagdollParam"));
        return new HitPartSwitches(model => _bodies.GetOrAdd(model, m => new Lazy<Body?>(() =>
        {
            var path = $"/chr/{m.ToLowerInvariant()}.chrbnd.dcx";
            var pwv = ds3.Contains(path) ? BND4.Read(ds3.Read(path)).Files.FirstOrDefault(f => f.Name.EndsWith(".hkxpwv", StringComparison.OrdinalIgnoreCase)) : null;
            return pwv is null ? null : Read(pwv.Bytes, group => group >= 0 && ragdoll.Value[group] is { } row ? ParamDefaults.Int(row, "partsHitMaskNo") : null);
        })).Value, ds3Defs);
    }

    /// <summary>A DS3 map for <see cref="Apply"/>; its layout is read when a line asks for a character.</summary>
    public static Map Of(GameArchives ds3, MapId id, EMEVD script) => new(id.ToString(), script, entity =>
        _models.GetOrAdd(id.ToString(), _ => Models(MSB3.Read(ds3.Read(MapPorter.MsbPath(id))))).GetValueOrDefault(entity) ?? []);

    /// <summary>The models behind each entity number and entity group of a layout.</summary>
    public static IReadOnlyDictionary<int, string[]> Models(MSB3 msb) =>
        msb.Parts.Enemies.Cast<MSB3.Part.EnemyBase>().Concat(msb.Parts.DummyEnemies)
            .SelectMany(e => e.EntityGroups.Append(e.EntityID).Where(n => n > 0).Select(n => (Number: n, e.ModelName)))
            .GroupBy(x => x.Number).ToDictionary(g => g.Key, g => g.Select(x => x.ModelName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
}
