using System.Text;
using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The cries of DS3's people (c0000: Sirris, Creighton, the Drang knights): what they shout when they are hit, fall and die.
/// They stand on a copy of an Elden Ring person, whose CharaInitParam voiceType names that person's own actor, so 27 of them
/// cried like a nameless man (7 are women) and the others like Millicent or Alexander's friends.
/// <para><b>DS3</b> (1.15.2, read 2026-12-24): the moves ask for the odd numbers 44441 to 44459 (TAE type 130), and the program
/// adds 1 for a woman (+0x829a5c, +0x636e10; a voice set is added for the talk's sounds alone). So all of DS3's people share
/// one man's and one woman's cries, c000044441 to c000044450 in fdp_main, whatever CharaInitParam VoiceType says (0 in all
/// 135). They make none when they strike.</para>
/// <para><b>Elden Ring</b>: its moves ask for the events Play_c100008000 to 8600 of /enus/vcmain.bnk, each a switch container
/// that picks a recording by the switch "PlayerVoiceType". WwiseValueToStrParam_Switch_PlayerVoiceType turns a voiceType into
/// the switch's value. DS3's man and woman get a voiceType and a value of their own, and in every such container a branch:
/// DS3's cry, or silence where DS3's people make no sound. The players and Elden Ring's people keep theirs.</para>
/// <para>What of this is read and what is taken over: the table and the events' bank are read from the game's files (the
/// sound index lists them under vcmain's number), the switch containers' layout is that of wwiser and rewwise, checked on the
/// 501 in cs_main. How vcmain itself is laid out was not seen when this was written, so the step says what it found.</para>
/// </summary>
public static class PeopleVoices
{
    internal const string Bank = "/enus/vcmain.bnk";
    public const string SwitchTable = "WwiseValueToStrParam_Switch_PlayerVoiceType";

    /// <summary>The switch group's name: the table's, as DeffensiveMaterial is that of its own (checked in cs_main).</summary>
    internal const string Group = "PlayerVoiceType";

    /// <summary>DS3's voices: numbers Elden Ring's table leaves free (it has 0-5, 10-15, 50-52, 60-62 and 100 up).</summary>
    public const byte Man = 90, Woman = 91;
    internal static readonly (byte Type, string Value, int Add)[] Voices = [(Man, "DS3_Man", 0), (Woman, "DS3_Woman", 1)];

    /// <summary>Elden Ring's nameless young man and woman, for a build that can't bring DS3's cries.</summary>
    public const byte ErMan = 50, ErWoman = 60;

    private const int ErFirst = 100_008_000, ErLast = 100_008_999;

    /// <summary>
    /// The DS3 cry (a man's number) in the place of an Elden Ring voice event, 0 for none. Both games' player moves are
    /// numbered alike; how strong the blow is and the moves they share decide: 8000 to 8002 are the three hits (moves 5100,
    /// 5200, 5300), 8003 and 8006 being bitten and thrown, 8007 the broken guard, 8004 and 8100 to 8107 deaths, 8103 the
    /// long fall. The rest are strikes (8600), gestures and illnesses DS3's people are silent in.
    /// </summary>
    public static int Cry(int erEvent) => (erEvent - ErFirst) switch
    {
        0 or 7 => 44441,
        1 => 44443,
        2 or 3 or 6 => 44445,
        103 => 44449,
        4 or >= 100 and <= 107 => 44447,
        _ => 0,
    };

    /// <summary>
    /// Puts DS3's cries into Elden Ring's voice bank and their numbers into the table. Returns the voiceType of a man and
    /// of a woman (Elden Ring's nameless ones when it can't be done) and the log lines.
    /// </summary>
    public static (byte Man, byte Woman, string Log) Apply(PorterContext ctx, GameArchives er, GameArchives ds3, ParamStore regulation)
    {
        var path = ctx.ModPath(["sd", .. Bank.TrimStart('/').Split('/')]);
        if (File.Exists(path))
            File.Delete(path); // an earlier build's
        (byte, byte, string) Without(string why) => (ErMan, ErWoman, $"FAIL people's voices: {why}; DS3's people cry like Elden Ring's nameless man and woman");
        try
        {
            if (!er.Contains(Bank))
                return Without($"{Bank} is not in Elden Ring's archives");
            if (regulation.GetPlain(SwitchTable) is not { } table)
                return Without($"Elden Ring has no {SwitchTable}");
            var numbers = Enumerable.Range(ErFirst, ErLast - ErFirst + 1).Select(Cry).Where(c => c > 0).Distinct().SelectMany(c => Voices.Select(v => c + v.Add)).ToList();
            var events = SoundPort.Ds3Events(ctx, ds3);
            var waves = numbers.ToDictionary(n => n, n => events.TryGetValue(Name(n), out var e) ? e : default);
            var samples = SoundPort.Ds3Samples(ctx, ds3,
                waves.Values.Where(e => e.Event is not null).SelectMany(e => e.Event.Layers).SelectMany(l => l.Waves).Select(Fev.SampleName).ToHashSet(StringComparer.OrdinalIgnoreCase));
            var bank = WwiseBank.Read(er.Read(Bank));
            var missing = new SortedSet<int>();
            var taken = new HashSet<uint>();
            WwiseBank.Layer? Layer(int number, int copy)
            {
                // Each of these DS3 events has one layer, whose waves are takes of the same cry.
                if (waves.GetValueOrDefault(number) is not { Event: { } ds3Event } found || ds3Event.Layers.FirstOrDefault(l => l.Waves.Count > 0) is not { } layer)
                {
                    missing.Add(number);
                    return null;
                }
                var takes = new List<(uint, uint, byte[])>();
                foreach (var name in layer.Waves.Select(Fev.SampleName).Distinct())
                    if (samples.TryGetValue(name, out var all))
                    {
                        var s = all.FirstOrDefault(x => x.Fsb == found.Fsb, all[0]).Sample;
                        var wem = WwiseBank.PcmWem(SoundPort.Pcm(s), s.Channels, s.Rate);
                        // The same take in another container is the same media.
                        takes.Add((SoundPort.UnusedId(bank, $"darksign_voice_{number}_{copy}_{takes.Count}", taken), FxSoundExplore.Fnv1(SoundPort.MediaName(s.Name, wem, false)), wem));
                    }
                if (takes.Count == 0)
                {
                    missing.Add(number);
                    return null;
                }
                return new WwiseBank.Layer(0, SoundPort.UnusedId(bank, $"darksign_voice_{number}_{copy}", taken), takes) { Tuning = SoundPort.TuningOf(ds3Event, layer) };
            }
            var (cries, silent, containers, left) = AddTo(bank, Layer);
            if (containers == 0 || cries == 0)
                return Without(containers == 0 ? $"none of the {bank.Objects.Count(o => o.Type == WwiseBank.SwitchCntrType)} switch containers in {Bank} goes by \"{Group}\""
                    : $"no DS3 cry could be put in any of the {containers} voice containers of {Bank}");
            foreach (var (type, value, _) in Voices)
                if (AddValue(table, type, value) is { } problem)
                    return Without(problem);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bank.Write());
            return (Man, Woman, $"people's voices: DS3's people have DS3's cries for hits, falls and deaths (voiceType {Man} a man, {Woman} a woman): {cries} branches with a cry and {silent} silent ones " +
                $"in the {containers} voice containers of sd{Bank}" + (left > 0 ? $"; FAIL {left} cries could not be added there" : "")
                + (missing.Count > 0 ? $"; FAIL no DS3 recording of {string.Join(", ", missing.Select(Name))}" : ""));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or IndexOutOfRangeException or ArgumentException)
        {
            return Without($"{e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>The DS3 event of a cry.</summary>
    internal static string Name(int number) => $"c{number:D9}";

    /// <summary>
    /// Gives each switch container that goes by the voice DS3's man and woman: the cry of the first event that plays it, or
    /// silence. <paramref name="cry"/> makes the sounds of a DS3 number, once for every container (its second argument counts
    /// them: a node has one parent), null when DS3 has none. Returns how many branches have a cry, how many are silent, how
    /// many containers there are and how many cries could not be added (silent too).
    /// </summary>
    internal static (int Cries, int Silent, int Containers, int Left) AddTo(WwiseBank bank, Func<int, int, WwiseBank.Layer?> cry, string groupName = Group)
    {
        uint group = FxSoundExplore.Fnv1(groupName);
        var containers = bank.Objects.Where(o => WwiseBank.BranchesOf(o) is { } b && b.Group == group).ToHashSet();
        var cries = new Dictionary<uint, int>();
        for (int id = ErFirst; id <= ErLast; id++)
            foreach (var node in bank.Targets(FxSoundExplore.Fnv1($"Play_c{id:D9}")).SelectMany(bank.Below).Where(containers.Contains).ToList())
                cries.TryAdd(node.Id, Cry(id));
        int with = 0, silent = 0, left = 0, copy = 0;
        foreach (var container in containers)
        {
            int number = cries.GetValueOrDefault(container.Id);
            foreach (var (_, value, add) in Voices)
            {
                var layer = number > 0 ? cry(number + add, copy++) : null;
                uint branch = FxSoundExplore.Fnv1(value);
                if (bank.AddBranch(container, branch, layer))
                {
                    if (layer is null) silent++;
                    else with++;
                    continue;
                }
                left++;
                bank.AddBranch(container, branch, null); // silent rather than the default's voice
            }
        }
        return (with, silent, containers.Count, left);
    }

    /// <summary>
    /// A row of the table: four bytes, then the switch value's name in 32 (its rows are 36 bytes; Paramdex has no def, so they
    /// come as <see cref="ParamStore.GetPlain"/> reads them). Returns what is wrong, null when the row is in.
    /// </summary>
    internal static string? AddValue(PARAM table, int id, string value)
    {
        if (table.Rows.FirstOrDefault(r => r.ID != id) is not { } like || like.Cells[0].Value is not byte[] { Length: 36 } bytes)
            return $"{SwitchTable} no longer has rows of a 32-character name";
        if (table[id] is { } own && Text((byte[])own.Cells[0].Value) != value)
            return $"{SwitchTable} has a row {id} of Elden Ring's now";
        table.Rows.RemoveAll(r => r.ID == id);
        var row = new PARAM.Row(id, "[DS3] " + value, table.AppliedParamdef);
        var data = new byte[36];
        bytes.AsSpan(0, 4).CopyTo(data);
        Encoding.ASCII.GetBytes(value).CopyTo(data, 4);
        row.Cells[0].Value = data;
        table.Rows.Add(row);
        table.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
        return null;
    }

    internal static string Text(byte[] row) => Encoding.ASCII.GetString(row, 4, 32).TrimEnd('\0');
}
