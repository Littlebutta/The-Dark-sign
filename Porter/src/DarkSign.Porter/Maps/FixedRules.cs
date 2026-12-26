using System.Buffers.Binary;
using System.Globalization;
using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// The numbers of DS3's own rules for every body in the game: how fast poison, bleeding and frost that has built up drains
/// again (for the player and for enemies), how long poise takes to come back, what a weapon too heavy for its owner costs.
/// DS3 keeps them outside its param tables, in small files of the binder StayParam that hold nothing but one row's bytes
/// (DarkSoulsIII.exe 1.15.2: the loader +0xe21740 copies the file as it is, +0xe21240 finds it by its number in the list at
/// +0x2986c00: 1 TentativePlayerParam, 3 GameSystemParam). Elden Ring has them as row 0 of PlayerCommonParam and
/// GameSystemCommonParam, with these numbers at the same places. Each one here was followed to where both programs use it
/// and is used alike there:
/// <list type="bullet">
/// <item>draining: DS3 +0x9e74c0 with the speeds from +0x9e7930, Elden Ring 2.7.2 +0x43ea30 and +0x43ed30, points a second;</item>
/// <item>poise: the time at DS3 +0x636db0, Elden Ring +0x68a150, times the player's part at +0x9ef984 and +0x488270;</item>
/// <item>a weapon its owner lacks the attributes for: attack DS3 +0x6421c3, Elden Ring +0x691bdb; stamina +0x6326ec, +0x685730;
/// how hard it is on a shield +0x63e0f0, +0x68d5d5;</item>
/// <item>what still hurts of a blow that bounces off a raised shield: DS3 +0x633bc0, Elden Ring +0x447879.</item>
/// </list>
/// Left as they are: numbers for playing online, sleep and madness (DS3 has neither), and the two of DS3's EnemyCommonParam
/// (how far above or below an enemy still goes for a target), whose places are empty in Elden Ring.
/// Like the other rows of <see cref="RunRows"/>, DS3's go beside Elden Ring's and are laid over them during a DS3 run.
/// </summary>
public static class FixedRules
{
    /// <summary>DS3's files, and the ones a game update brings in their place (the program looks for both).</summary>
    internal static readonly string[] Binders = ["/param/stayparam/stayparam.parambnd.dcx", "/param/stayparam/stayparampatch.parambnd.dcx"];

    /// <summary>A number of a rule: the param in Elden Ring, the file in DS3, where it is in both, and between what it can be:
    /// outside of that the file isn't what the program of DS3 1.15.2 reads, and nothing of it is used.</summary>
    internal sealed record Rule(string Param, string File, int At, string What, double Least, double Most, bool Short = false);

    private const string Player = "PlayerCommonParam", Ds3Player = "TentativePlayerParam", Game = "GameSystemCommonParam", Ds3Game = "GameSystemParam";

    internal static readonly IReadOnlyList<Rule> All =
    [
        new(Player, Ds3Player, 0x08, "poise recovery of the player", 0.01, 100),
        new(Player, Ds3Player, 0x2c, "attack lost, weapon too heavy", 0, 1),
        new(Player, Ds3Player, 0x30, "stamina, weapon too heavy", 0.1, 100),
        new(Player, Ds3Player, 0x34, "force on shields, weapon too heavy", -1000, 1000, Short: true),
        .. new[] { "poison", "toxic", "bleeding", "curse", "frost" }.SelectMany((kind, i) => new[]
        {
            new Rule(Player, Ds3Player, 0x70 + 4 * i, $"{kind} drains from the player", 0, 1000),
            new Rule(Player, Ds3Player, 0x84 + 4 * i, $"{kind} drains from enemies", 0, 1000),
        }),
        new(Game, Ds3Game, 0x00, "seconds until poise is back", 0.1, 600),
        new(Game, Ds3Game, 0x1c, "damage of a blow that bounces off", 0, 1),
    ];

    /// <summary>DS3's files by name, a later binder's in place of an earlier one's.</summary>
    internal static Dictionary<string, byte[]> Files(IEnumerable<BND4> binders)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in binders.SelectMany(b => b.Files))
            files[Path.GetFileNameWithoutExtension(file.Name.Split('\\', '/')[^1])] = file.Bytes.ToArray();
        return files;
    }

    /// <summary>
    /// Puts DS3's numbers into a second version of each param's row 0 (a second run writes the same) and returns the list's
    /// lines for the menu. <paramref name="er"/> gives a param with each row as one run of bytes; <paramref name="told"/> gets
    /// what differs, <paramref name="notes"/> what couldn't be done.
    /// </summary>
    internal static List<string> AddRows(Func<string, PARAM?> er, IReadOnlyDictionary<string, byte[]> ds3, List<string> told, List<string> notes)
    {
        var lines = new List<string>();
        foreach (var rules in All.GroupBy(r => (r.Param, r.File)))
        {
            var (name, file) = rules.Key;
            int size = rules.Max(r => r.At + (r.Short ? 2 : 4));
            if (!ds3.TryGetValue(file, out var theirs) || theirs.Length < size)
            {
                notes.Add($"DS3's rules of {file} aren't in {Binders[0]} ({(theirs is null ? string.Join(" ", ds3.Keys.Take(8)) : $"{theirs.Length} bytes")}); Elden Ring's {name} stays");
                continue;
            }
            if (er(name) is not { } param || param[0] is not { Cells: [{ Value: byte[] own }] } row || own.Length < size)
            {
                notes.Add($"Elden Ring's {name} has no row 0 of {size} bytes or more; its rules stay as they are");
                continue;
            }
            if (rules.FirstOrDefault(r => !(Value(theirs, r) >= r.Least && Value(theirs, r) <= r.Most)) is { } odd)
            {
                notes.Add($"DS3's {file} isn't laid out as its program reads it (\"{odd.What}\" at 0x{odd.At:x} would be {Text(Value(theirs, odd))}); Elden Ring's {name} stays");
                continue;
            }
            var other = rules.Where(r => Value(theirs, r) != Value(own, r)).ToList();
            told.AddRange(other.Select(r => $"{r.What} {Text(Value(theirs, r))} (Elden Ring {Text(Value(own, r))})"));
            var run = MapSoundPlace.Copy(param, row, RunRows.Base, "[DS3] fixed rules");
            var bytes = (byte[])run.Cells[0].Value;
            foreach (var rule in other)
                theirs.AsSpan(rule.At, rule.Short ? 2 : 4).CopyTo(bytes.AsSpan(rule.At));
            param.Rows.RemoveAll(r => r.ID == run.ID);
            param.Rows.Add(run);
            param.Rows.Sort((a, b) => a.ID.CompareTo(b.ID));
            lines.Add($"{param.ParamType}\t0\t{run.ID}\t{(name == Player ? "rules of draining and heavy weapons" : "rules of poise")}");
        }
        return lines;
    }

    private static double Value(byte[] row, Rule rule) => rule.Short
        ? BinaryPrimitives.ReadInt16LittleEndian(row.AsSpan(rule.At))
        : BinaryPrimitives.ReadSingleLittleEndian(row.AsSpan(rule.At));

    private static string Text(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}
