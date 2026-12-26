using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The boss kits (<see cref="BossKits"/>) for bosses the F1 menu spawns: Pontiff's clone at half health, Friede's three
/// stages, the Nameless King after the Storm King, Gael's change. Without them Pontiff stopped for good at half health: his
/// AI asks DS3's map script for the clone and waits.
/// <para>The menu's characters are made by Elden Ring's debug creator, and no script line finds those: a line asks one
/// function of the game for an entity number (eldenring.exe 2.7.2 +0x508d80, from all 180 places that look a character up),
/// which asks every set of characters for its own list of numbers, and the debug creator's set never fills its list.
/// The menu answers for its own characters there (TestMenu spawnlookup.c), so these scripts see them.</para>
/// <para>A spawned boss can be in any map, so its events are in common.emevd, which links no common_func.emevd: the templates
/// are there a second time under numbers of their own. Up to <see cref="Rounds"/> fights can be started between two loads,
/// each with its own flags and entity numbers, since a script event that has run isn't started again before the next load
/// (+0x5887d0). The menu spawns the characters of a round, then turns the kit's <see cref="StartFlag"/> on; the round's
/// event starts the kit's events with that round's values.</para>
/// </summary>
public static class SpawnKits
{
    /// <summary>Fights of spawned bosses that can run between two loads.</summary>
    public const int Rounds = 4;

    /// <summary>Kits a round can start; the flag after theirs says the round is taken.</summary>
    public const int MaxKits = 24;

    /// <summary>The kit flags' slot of a round, after wave survival's.</summary>
    public static int Slot(int round) => WaveRosters.Bosses + round;

    /// <summary>On from the menu once the kit's characters stand: the round's event starts the kit's scripts.</summary>
    public static uint StartFlag(int round, int kit) => BossKits.SlotFlag(Slot(Rounds), 0) + (uint)(round * (MaxKits + 1) + kit);

    /// <summary>On from the menu while it still spawns the round's characters, until the next load.</summary>
    public static uint TakenFlag(int round) => StartFlag(round, MaxKits);

    /// <summary>
    /// A round's entity numbers: the last of the menu's own (spawnlookup.h, 1039298000 to 1039298999; the ones it counts up
    /// stop at 899). Never one a script line takes for a group (<see cref="EntityGroups.IsGroup"/>).
    /// </summary>
    public static uint Entity(int round, int character) => RunEvents.FlagBlock + 8900 + (uint)(round * EntityStep + character);
    public const int EntityStep = 10;

    // Event numbers outside every block of flags, like common_func.emevd's own 90005000s: nothing asks whether these have run.
    private const uint FirstEvent = 1_179_000_000, FirstTemplate = FirstEvent + 100, EventCount = 1000;
    public static uint RoundEvent(int round) => FirstEvent + (uint)round;
    public static bool IsOurs(long id) => id >= FirstEvent && id < FirstEvent + EventCount;

    /// <summary>A kit the menu may start: its number, and its characters (the first stage, then the partners).</summary>
    public sealed record Entry(int Index, BossKits.Kit Kit);

    /// <summary>
    /// Adds the kits <paramref name="commonFunc"/> carries (<see cref="BossKits.AddTo"/>) to common.emevd, in place of an
    /// earlier build's, with the event of each round. Returns the kits the menu may start and a note.
    /// </summary>
    public static (IReadOnlyList<Entry> Kits, string Note) AddTo(EMEVD common, EMEVD commonFunc, IReadOnlyList<BossKits.Kit> kits)
    {
        RemoveFrom(common);
        var templates = BossKits.Templates(kits);
        var entries = new List<Entry>();
        if (templates.Count == 0)
            return (entries, "");
        var source = commonFunc.Events.Where(e => BossKits.IsKitEvent(e.ID)).ToDictionary(e => (uint)e.ID);
        var number = new Dictionary<uint, uint>();
        foreach (var template in templates.Take(MaxKits))
        {
            entries.Add(new Entry(entries.Count, template.Kit));
            foreach (var (id, _) in template.Events)
                number[id] = FirstTemplate + (uint)number.Count;
        }
        foreach (var (from, to) in number)
            common.Events.Add(Copy(source[from], to, number));
        var constructor = common.Events.FirstOrDefault(e => e.ID == 0);
        if (constructor is null)
            common.Events.Insert(0, constructor = new EMEVD.Event(0, EMEVD.Event.RestBehaviorType.Default));
        for (var round = 0; round < Rounds; round++)
        {
            common.Events.Add(RoundOf(round, entries, templates, number));
            constructor.Instructions.Insert(round, RunEvents.Make(2000, 0, 0, RoundEvent(round), 0u)); // first: the constructor may end early
        }
        return (entries, $"; bosses spawned from the F1 menu: {entries.Count} run their fight's own scripts ({number.Count} events, {Rounds} fights between two loads)"
                         + (templates.Count > MaxKits ? $", FAIL {templates.Count - MaxKits} more have no room" : ""));
    }

    /// <summary>Takes an earlier build's events and their starts out of common.emevd.</summary>
    public static void RemoveFrom(EMEVD common)
    {
        common.Events.RemoveAll(e => IsOurs(e.ID));
        foreach (var e in common.Events.Where(e => e.ID == 0))
            e.Instructions.RemoveAll(i => i.Bank == 2000 && i.ID == 0 && i.ArgData.Length >= 8 && IsOurs(BitConverter.ToUInt32(i.ArgData, 4)));
    }

    private const sbyte AtLeast = 4; // a comparison of IF Character HP Ratio

    // A template under its number in common.emevd. It stays as it is when the player rests: the menu's characters do too.
    private static EMEVD.Event Copy(EMEVD.Event of, uint id, IReadOnlyDictionary<uint, uint> number)
    {
        var e = new EMEVD.Event(id, EMEVD.Event.RestBehaviorType.Default);
        foreach (var i in of.Instructions)
        {
            var args = (byte[])i.ArgData.Clone();
            if (i is { Bank: 4, ID: 7 } && args.Length > 8 && args[8] == 1)
            {
                // IF Character Backread Status: is the map's character near enough to be there. Whether the debug creator's
                // ever count as that is not known; that one with any health at all is found says the same of them.
                e.Instructions.Add(RunEvents.Make(4, 2, (sbyte)args[0], BitConverter.ToUInt32(args, 4), AtLeast, 0f, (sbyte)0, 1f));
                continue;
            }
            if (i.Bank == 2000 && i.ID is 0 or 1 && args.Length >= 8 && number.TryGetValue(BitConverter.ToUInt32(args, 4), out var to))
                BitConverter.TryWriteBytes(args.AsSpan(4), to); // one of the kit's own events starts another
            // Wave survival's difficulty (a saved choice) is not for these: its partners would be stronger than the boss.
            e.Instructions.Add(IsDifficulty(i)
                ? RunEvents.Make(1000, 3, args[0]) // SKIP
                : new EMEVD.Instruction(i.Bank, i.ID, args) { Layer = i.Layer });
        }
        e.Parameters.AddRange(of.Parameters.Select(p => new EMEVD.Parameter(p.InstructionIndex, p.TargetStartByte, p.SourceStartByte, p.ByteCount)));
        return e;
    }

    /// <summary>
    /// A line that asks for wave survival's difficulty. Normal has no flag (0), and a line that takes its flag from the event's
    /// start has 0 there as well: that one is the fight's own (whether Wolnir has lost a bracelet) and stays.
    /// </summary>
    internal static bool IsDifficulty(EMEVD.Instruction i) => i is { Bank: 1003, ID: 1 } && i.ArgData.Length >= 8
        && BitConverter.ToUInt32(i.ArgData, 4) is > 0 and var flag && WaveRosters.Difficulties.Any(d => WaveRosters.DifficultyFlag(d) == flag);

    // A round: its flags off (a load has taken the characters away), then whichever kit the menu asks for is started.
    private static EMEVD.Event RoundOf(int round, IReadOnlyList<Entry> entries, IReadOnlyList<BossKits.Template> templates, IReadOnlyDictionary<uint, uint> number)
    {
        const byte NotAllOff = 2, Off = 0;
        var slot = Slot(round);
        var e = new EMEVD.Event(RoundEvent(round), EMEVD.Event.RestBehaviorType.Default);
        var ins = e.Instructions;
        ins.Add(RunEvents.Make(2003, 22, BossKits.SlotFlag(slot, 0), BossKits.SlotFlag(slot, BossKits.SlotFlags - 1), Off));
        ins.Add(RunEvents.Make(2003, 22, StartFlag(round, 0), TakenFlag(round), Off));
        ins.Add(RunEvents.Make(3, 1, (sbyte)0, NotAllOff, (byte)0, StartFlag(round, 0), StartFlag(round, MaxKits - 1))); // IF Batch Event Flags
        foreach (var entry in entries)
        {
            var template = templates[entry.Index];
            var copy = new BossKits.Copy(slot, entry.Kit, Entity(round, 0), entry.Kit.Companions.Select((_, n) => Entity(round, n + 1)).ToList());
            var values = BossKits.Values(StartFlag(round, entry.Index), copy, template);
            var runs = template.Runs(spots: false).ToList(); // a spawned boss may be in any map, which has no places for it to jump to
            ins.Add(RunEvents.Make(1003, 1, (byte)runs.Count, Off, (byte)0, StartFlag(round, entry.Index))); // SKIP IF Event Flag: off
            ins.AddRange(runs.Select(t => RunEvents.Make(2000, 0, [round, number[t.Event], .. t.Takes.Select(at => values[at])])));
        }
        ins.Add(RunEvents.Make(2003, 66, (byte)0, BossKits.Out(slot), (byte)1));
        return e;
    }

    /// <summary>
    /// The menu's column for a fight whose kit it may start: "rounds:start flag:step:taken flag:step:done flag:step:entity:step",
    /// then '|' and the kit's characters as in the other column with one more field, the character's place in that column (-1:
    /// only the kit has it). Null when one of them wasn't ported.
    /// </summary>
    public static string? Column(Entry entry, IEnumerable<string?> characters)
    {
        var list = characters.ToList();
        return list.Count == 0 || list.Count > EntityStep || list.Any(c => c is null) ? null
            : string.Join(':', Rounds, StartFlag(0, entry.Index), StartFlag(1, 0) - StartFlag(0, 0), TakenFlag(0), TakenFlag(1) - TakenFlag(0),
                  BossKits.Done(Slot(0)), BossKits.SlotFlags, Entity(0, 0), EntityStep) + "|" + string.Join(',', list);
    }
}
