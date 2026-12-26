using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Whose moves a DS3 character plays. DS3 gives many characters a body of their own and another character's moves (the Undead
/// Clerics and the Devout of the Deep move as the Hollow Soldier, the Irithyll Dog as the Undead Dog, Ariandel's Great Crab as
/// the Giant Crab of the Road of Sacrifices), and says so itself, in two places (DarkSoulsIII.exe 1.15.2, read 2026-12-26):
/// <list type="bullet">
/// <item>NpcParam's normalChangeAnimChrId (+0x1c4): when it isn't -1, that character's animation binder and behaviour binder are
/// opened in place of the character's own (+0x8a5c58: both file names are made from it), and with the behaviour binder the
/// script it names (c1100.behbnd names c1100.hks). The character's own binder is then never read; it holds a skeleton and an
/// empty clip, or, like the Dreg Heap's Hollow Slave's, moves DS3 doesn't play.</item>
/// <item>An animation binder may name a second one: its file number 6,100,000 is called after the character whose binder is
/// opened as well (+0xe04d80, +0x8a6960). Its moves are there where the first has none.</item>
/// </list>
/// Up to 1.0.1549 the port guessed instead: the character's own binder, then that of the round number below it (c2191, c2190),
/// then that of a character with the same skeleton. Six characters got moves that aren't theirs (c1106 the small Hollow Soldier's,
/// c5225, c5226 and c5227 another deacon's, c1201 its unused ones, and c6130, whose files have no skeleton to compare, its Elden
/// Ring template's), the characters of a family were given each other's moves where their own lack one, and the 23 without a
/// behaviour binder of their own kept the template's head turns, feet, limbs and hand-overs between scripted moves.
/// </summary>
public static class MoveOwners
{
    /// <summary>The field of DS3's NpcParam (Paramdex).</summary>
    public const string Field = "normalChangeAnimChrId";

    /// <summary>The number of the file, in an animation binder, that is named after a second character.</summary>
    public const int SecondFile = 6_100_000;

    private static IReadOnlyDictionary<int, int> _named = new Dictionary<int, int>();
    private static readonly ConcurrentDictionary<int, int[]> Known = new();

    /// <summary>
    /// Reads DS3's NpcParam. <paramref name="placed"/> are the rows DS3's maps place each character with: the field belongs to the
    /// row, and a model may stand on rows of another number (the Ringed City's skeletons are c1071 on rows 1073xx).
    /// </summary>
    public static void Learn(PARAM? ds3Npc, IEnumerable<(int Chr, IEnumerable<int> Rows)>? placed = null)
    {
        var named = new Dictionary<int, int>();
        void Take(int chr, IEnumerable<PARAM.Row> rows)
        {
            named.Remove(chr);
            // A model is one character in the port. Where only some of its rows name an owner they name the character itself (c1280).
            if (rows.Select(r => Maps.PeopleArmour.Cell(r, Field)).Where(o => o > 0).GroupBy(o => o).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault() is { } most && most.Key != chr)
                named[chr] = most.Key;
        }
        if (ds3Npc is not null)
        {
            foreach (var rows in ds3Npc.Rows.Where(r => r.ID is >= 100_000 and < 1_000_000).GroupBy(r => r.ID / 100))
                Take(rows.Key, rows);
            foreach (var (chr, rows) in placed ?? [])
                Take(chr, rows.Select(id => ds3Npc[id]).OfType<PARAM.Row>().ToList());
        }
        _named = named;
        Known.Clear();
    }

    /// <summary>The character whose behaviour binder, behaviour script and first animation binder a character has.</summary>
    public static int Of(int chr) => _named.GetValueOrDefault(chr, chr);

    /// <summary>The characters whose animation binders a character plays, the first one's moves before the second's.</summary>
    public static int[] Sources(GameArchives ds3, int chr)
    {
        if (!Known.TryGetValue(chr, out var sources))
            (_, sources) = Read(chr, c => Binder(ds3, c));
        return sources;
    }

    /// <summary>The files of the animation binders a character plays.</summary>
    internal static List<BinderFile> Files(GameArchives ds3, int chr) => Read(chr, c => Binder(ds3, c)).Files;

    internal static (List<BinderFile> Files, int[] Sources) Read(int chr, Func<int, List<BinderFile>> binder)
    {
        int owner = Of(chr);
        var files = binder(owner);
        int[] sources = [owner];
        if (Second(files) is { } second && second != owner)
        {
            files = [.. files, .. binder(second)];
            sources = [owner, second];
        }
        Known[chr] = sources;
        return (files, sources);
    }

    /// <summary>The second character an animation binder names, if any.</summary>
    internal static int? Second(IEnumerable<BinderFile> files) =>
        files.FirstOrDefault(f => f.ID == SecondFile) is { } file && Regex.Match(ItemText.Leaf(file.Name), @"c(\d{4})\D*$", RegexOptions.IgnoreCase) is { Success: true } m
            ? int.Parse(m.Groups[1].Value) : null;

    private static List<BinderFile> Binder(GameArchives ds3, int chr) =>
        ds3.Entries.Where(e => e.Path is { } p && Regex.IsMatch(ItemText.Leaf(p), $@"^c{chr:D4}(_.*)?\.anibnd\.dcx$", RegexOptions.IgnoreCase))
            .OrderBy(e => e.Path, StringComparer.Ordinal)
            .SelectMany(e => BND4.Read(ds3.Read(e.Path!)).Files).ToList();
}
