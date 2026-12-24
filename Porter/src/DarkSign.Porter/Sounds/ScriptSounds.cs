using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The sounds DS3's event scripts play themselves ("Play SE", 2010[02]: entity, sound type, sound ID; Elden Ring's
/// line is the same). The scripts kept DS3's numbers, which name nothing in Elden Ring, so the sound of a defeated
/// boss (s777777777, 27 fights), the Deacons' chanting (c522008010, 66 lines) and the wheels, thunder and falling rocks of
/// eight maps were silent (found 2026-12-24 by comparing every DS3 script line with its converted form).
/// <para>Each goes where DS3 keeps it (<see cref="HomeOf"/>), so it is loaded whenever DS3 has it loaded:</para>
/// <list type="bullet">
/// <item>an event of DS3's main files (fdp_main, fdp_smain: always in memory) into Elden Ring's main bank with the
/// weapons' sounds (<see cref="SoundPort"/>), under <see cref="SoundPort.Number"/>;</item>
/// <item>an event of a character's file (fdp_c5220) into that character's own bank (<see cref="Enemies.ChrSounds"/>);</item>
/// <item>an event of a map's file (fdp_m32), or of a character the map hasn't placed, into the map's own bank with its
/// ambience (<see cref="Maps.MapAmbientSound"/>).</item>
/// </list>
/// The numbers go into <see cref="TableFile"/>, which the events step reads (<see cref="Maps.Ds3Ids.Sound"/>).
/// </summary>
public static class ScriptSounds
{
    /// <summary>Both games' "Play SE": s32 entity, s32 sound type, s32 sound ID.</summary>
    public const int Bank = 2010, PlaySe = 2;
    private const int TypeAt = 4, IdAt = 8;

    /// <summary>Next to the mod: map slot ("*": anywhere), DS3 sound ID, its number in Elden Ring.</summary>
    public const string TableFile = "darksign_script_sounds.tsv";
    public const string Anywhere = "*";

    /// <summary>The letters of the sound types, the same in both games (Elden Ring's executable holds the table
    /// "acfopsmvxbiyzegdw", which it names a sound's Wwise event from; DS3's events use the first eight).</summary>
    private const string Letters = "acfopsmv";

    /// <summary>The letter of a sound type, or null for one DS3 has no sounds of.</summary>
    public static char? Letter(int kind) => kind >= 0 && kind < Letters.Length ? Letters[kind] : null;

    /// <summary>The name of DS3's event for a sound type and number (5, 777777777: s777777777), or null for a type DS3 has none of.</summary>
    public static string? Name(int kind, int id) => Letter(kind) is { } letter ? $"{letter}{id:D9}" : null;

    public enum Home { Main, Character, Map }

    /// <summary>Which of DS3's event files a sound is in (<paramref name="file"/>: fdp_main, fdp_c5220, fdp_sm32), and the character's number.</summary>
    public static (Home Home, int Chr) HomeOf(string file)
    {
        if (file.StartsWith("fdp_main", StringComparison.OrdinalIgnoreCase) || file.StartsWith("fdp_smain", StringComparison.OrdinalIgnoreCase))
            return (Home.Main, 0);
        return file.StartsWith("fdp_c", StringComparison.OrdinalIgnoreCase) && file.Length >= 9 && int.TryParse(file.AsSpan(5, 4), out int chr)
            ? (Home.Character, chr) : (Home.Map, 0);
    }

    /// <summary>
    /// The sounds these scripts play, as (type, ID): written in the line, or passed to the event that holds it by the
    /// lines that start it ("Initialize Event" 2000[00], "Initialize Common Event" 2000[06]).
    /// </summary>
    public static SortedSet<(int Kind, int Id)> Of(IEnumerable<EMEVD> scripts)
    {
        var found = new SortedSet<(int, int)>();
        var passed = new Dictionary<long, HashSet<(long Source, int Kind)>>();
        var all = scripts.SelectMany(s => s.Events).ToList();
        foreach (var e in all)
            for (int i = 0; i < e.Instructions.Count; i++)
            {
                var ins = e.Instructions[i];
                if (ins.Bank != Bank || ins.ID != PlaySe || ins.ArgData.Length < IdAt + 4
                    || e.Parameters.Any(p => p.InstructionIndex == i && p.TargetStartByte == TypeAt))
                    continue;
                int kind = BitConverter.ToInt32(ins.ArgData, TypeAt), id = BitConverter.ToInt32(ins.ArgData, IdAt);
                if (e.Parameters.FirstOrDefault(p => p.InstructionIndex == i && p.TargetStartByte == IdAt) is { } parameter)
                {
                    if (!passed.TryGetValue(e.ID, out var uses))
                        passed[e.ID] = uses = [];
                    uses.Add((parameter.SourceStartByte, kind));
                }
                else if (id > 0)
                    found.Add((kind, id));
            }
        foreach (var ins in all.SelectMany(e => e.Instructions).Where(i => i.Bank == 2000 && i.ID is 0 or 6))
        {
            int head = ins.ID == 0 ? 8 : 4;
            if (ins.ArgData.Length < head || !passed.TryGetValue(BitConverter.ToUInt32(ins.ArgData, head - 4), out var uses))
                continue;
            foreach (var (source, kind) in uses)
                if (head + source + 4 <= ins.ArgData.Length && BitConverter.ToInt32(ins.ArgData, head + (int)source) is var id and > 0)
                    found.Add((kind, id));
        }
        return found;
    }

    /// <summary>The sounds every DS3 script plays that DS3 has an event of, with where each is kept.</summary>
    internal static List<(int Kind, int Id, Home Home, int Chr)> OfGame(GameArchives ds3, IReadOnlyDictionary<string, (Fev.Event Event, string Fsb)> events)
    {
        var scripts = new List<EMEVD>();
        foreach (var path in ds3.Entries.Select(e => e.Path).OfType<string>()
                     .Where(p => p.StartsWith("/event/", StringComparison.OrdinalIgnoreCase) && p.EndsWith(".emevd.dcx", StringComparison.OrdinalIgnoreCase)))
            try { scripts.Add(EMEVD.Read(ds3.Read(path))); }
            catch (Exception e) when (e is not OutOfMemoryException) { }
        return Homes(Of(scripts), events);
    }

    /// <summary>The sounds the main bank gets for DS3's scripts: those its main files hold, and the boss banners' (<see cref="Maps.Ds3Banners"/>).</summary>
    internal static List<(int Kind, int Id)> InMainBank(GameArchives ds3, IReadOnlyDictionary<string, (Fev.Event Event, string Fsb)> events) =>
        [.. OfGame(ds3, events).Where(s => s.Home == Home.Main).Select(s => (s.Kind, s.Id))
            .Concat(Maps.Ds3Banners.Sounds.Where(s => events.ContainsKey(Name(s.Kind, s.Id)!)))];

    /// <summary>Each of these sounds DS3 has an event of, with where DS3 keeps it.</summary>
    internal static List<(int Kind, int Id, Home Home, int Chr)> Homes(IEnumerable<(int Kind, int Id)> sounds,
        IReadOnlyDictionary<string, (Fev.Event Event, string Fsb)> events) =>
        [.. sounds.Where(s => Name(s.Kind, s.Id) is { } name && events.ContainsKey(name))
            .Select(s => (s.Kind, s.Id, Home: HomeOf(events[Name(s.Kind, s.Id)!].Fsb))).Select(s => (s.Kind, s.Id, s.Home.Home, s.Home.Chr))];

    public static void Write(PorterContext ctx, IEnumerable<(string Slot, int Ds3, int Er)> rows) =>
        File.WriteAllLines(ctx.ModPath(TableFile), ["# map slot (*: anywhere)\tDS3 sound\tElden Ring sound (written by DarkSignPorter port-maps)",
            .. rows.OrderBy(r => r.Slot, StringComparer.Ordinal).ThenBy(r => r.Ds3).Select(r => $"{r.Slot}\t{r.Ds3}\t{r.Er}")]);

    /// <summary>The table <see cref="Write"/> wrote (empty when there is none).</summary>
    public static Dictionary<(string Slot, long Ds3), long> Read(PorterContext ctx)
    {
        var path = ctx.ModPath(TableFile);
        return File.Exists(path) ? Parse(File.ReadAllLines(path)) : [];
    }

    public static Dictionary<(string Slot, long Ds3), long> Parse(IEnumerable<string> lines)
    {
        var table = new Dictionary<(string, long), long>();
        foreach (var line in lines.Where(l => !l.StartsWith('#')))
            if (line.Split('\t') is [var slot, var a, var b, ..] && long.TryParse(a, out var ds3) && long.TryParse(b, out var er))
                table[(slot, ds3)] = er;
        return table;
    }
}
