using System.Text;
using System.Text.RegularExpressions;

namespace DarkSign.Porter.Havok;

/// <summary>
/// Elden Ring's behaviour name lists: /action/eventnameid.txt, statenameid.txt and variablenameid.txt, one list for
/// every character in the game. The game finds a behaviour event by its place in eventnameid.txt, so an event a graph
/// names but the list doesn't can never be fired: the script's ExecEvent("W_Event90250") and the engine's own
/// request for a scripted animation both do nothing, whatever state and clip the graph holds for it.
/// <para>
/// That is what kept every DS3 scripted player animation from playing (PlayerEventAnims, 1.0.669-1.0.739): the port
/// added the states, clips and events "W_Event" + N to the player's graph and never listed the new events. Devin's
/// 1.0.739 log shows the level-up kneel asked for and answered in the same instant (the request flag and the "player
/// is kneeling" flag turn on together), with no kneel on screen.
/// </para>
/// <para>
/// Layout (read off ndahn's HkbEditor, hkb_editor/workflows/update_name_ids.py, which keeps these files for
/// behaviour mods; RULE 3): a line "Num  = N", then one line per name, <c>index = "name"</c> with the index counting
/// up, then four zero bytes. Names are only ever added at the end: the game goes by the numbers.
/// </para>
/// </summary>
public static class BehaviourNameIds
{
    public const string Events = "eventnameid.txt", States = "statenameid.txt", Variables = "variablenameid.txt";

    private static readonly Regex Entry = new(@"^\s*([0-9]+)\s*=\s*""(.*)""\s*$", RegexOptions.Compiled);
    private static readonly Regex Count = new(@"^(\s*Num\s*=\s*)([0-9]+)(\s*)$", RegexOptions.Compiled);

    /// <summary>
    /// The list with every name of <paramref name="names"/> it lacks added at the end, and how many were added
    /// (<paramref name="added"/>). Lines already there stay byte for byte. Throws when the text isn't a name list.
    /// </summary>
    public static byte[] Add(byte[] list, IEnumerable<string> names, out List<string> added)
    {
        // Latin-1 keeps every byte as it is (the names are ASCII; anything else passes through untouched).
        string text = Encoding.Latin1.GetString(list);
        int end = text.IndexOf('\0');
        string tail = end < 0 ? "" : text[end..];
        string body = end < 0 ? text : text[..end];
        string newline = body.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = body.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        while (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        var known = new HashSet<string>(StringComparer.Ordinal);
        int last = -1, entries = 0, countLine = -1, width = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            if (Entry.Match(lines[i]) is { Success: true } m)
            {
                known.Add(m.Groups[2].Value);
                last = Math.Max(last, int.Parse(m.Groups[1].Value));
                entries++;
                // The index column's width, as the file pads it ("12   = ").
                width = Math.Max(width, lines[i].IndexOf('=') - 1);
            }
            else if (countLine < 0 && Count.IsMatch(lines[i]))
                countLine = i;
        }
        if (entries == 0 || countLine < 0)
            throw new InvalidDataException("not a behaviour name list (no \"Num = N\" line or no entries)");
        added = names.Where(n => !string.IsNullOrEmpty(n)).Distinct(StringComparer.Ordinal).Where(n => !known.Contains(n)).ToList();
        if (added.Count == 0)
            return list;
        foreach (var name in added)
            lines.Add($"{(++last).ToString().PadRight(width)} = \"{name}\"");
        var count = Count.Match(lines[countLine]);
        lines[countLine] = count.Groups[1].Value + (int.Parse(count.Groups[2].Value) + added.Count) + count.Groups[3].Value;
        return Encoding.Latin1.GetBytes(string.Join(newline, lines) + newline + tail);
    }

    /// <summary>The names of a list.</summary>
    public static HashSet<string> Names(byte[] list) =>
        Encoding.Latin1.GetString(list).Split('\n').Select(l => Entry.Match(l.TrimEnd('\r', '\0'))).Where(m => m.Success).Select(m => m.Groups[2].Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Lists <paramref name="names"/> in the mod's copy of a name list (the mod's own when it has one, else Elden
    /// Ring's). Returns a line for the port log. The enemy port and the player's scripted moves both add to the same list.
    /// </summary>
    public static string Register(PorterContext ctx, GameArchives er, string file, IEnumerable<string> names)
    {
        lock (Gate)
            return RegisterOne(ctx, er, file, names);
    }

    private static readonly object Gate = new();

    private static string RegisterOne(PorterContext ctx, GameArchives er, string file, IEnumerable<string> names)
    {
        string path = ctx.ModPath("action", file), archive = "/action/" + file;
        byte[] list;
        if (File.Exists(path))
            list = File.ReadAllBytes(path);
        else if (er.Contains(archive))
            list = er.Read(archive);
        else
            return $"FAIL Elden Ring has no {archive}; new behaviour names can't be listed, so their states never start";
        byte[] output;
        List<string> added;
        try { output = Add(list, names, out added); }
        catch (InvalidDataException ex) { return $"FAIL {file}: {ex.Message}; new behaviour names aren't listed, so their states never start"; }
        if (added.Count > 0 || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, output);
        }
        return $"{file}: {added.Count} name(s) added to the game's list ({Names(output).Count} in all)"
               + (added.Count > 0 ? $": {string.Join(", ", added.Take(40))}{(added.Count > 40 ? ", ..." : "")}" : "");
    }
}
