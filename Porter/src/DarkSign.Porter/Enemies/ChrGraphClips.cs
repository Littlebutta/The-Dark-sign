using System.Text.RegularExpressions;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Every clip the ported character's behaviour graph plays gets an animation. The template's graph names clips the
/// template itself has no file or TAE entry for: Elden Ring gave them to it from another character (its NpcParam
/// RetargetReferenceChrId / normalChangeAnimChrId), and since 1.0.614 (<see cref="ChrPort.OwnResources"/>) a ported
/// character no longer reads that character's files, so those clips play nothing. A state with no clip holds the
/// skeleton in its rest pose and never ends (no TAE events, no animation end), so the enemy stands twisted and
/// frozen and never attacks: the Painted World's Corvian Villagers (c6080 on c4373, whose graph names 4,264 clips
/// against 447 TAE entries) sat in 43000 for good, and the Giant Serpent-man (c1391 on c4910) had no idle
/// (a000_000000) at all (in-game reads 2026-11-29, reports/enemy-glitch-1129). For each such clip the TAE gets an
/// entry that borrows the file of the DS3 move <see cref="ChrPort.ChooseMove"/> picks for it (its own ID, else the
/// nearest of the same block, else DS3's idle): no new animation file, the same rule as every other template move.
/// </summary>
public static partial class ChrGraphClips
{
    [GeneratedRegex(@"^a(\d{3})_(\d{6})$", RegexOptions.IgnoreCase)]
    private static partial Regex ClipName();

    /// <summary>The (section, animation) of every clip a behaviour graph plays (its clip generators' animation names).</summary>
    public static HashSet<(int Section, int Id)> Clips(IHavokObject root)
    {
        var keys = new HashSet<(int, int)>();
        foreach (var clip in HavokGraph.All(root).OfType<hkbClipGenerator>())
            if (clip.m_animationName is { } name && ClipName().Match(name) is { Success: true } m)
                keys.Add((int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)));
        return keys;
    }

    /// <summary>The clips every graph file in a behbnd plays.</summary>
    public static HashSet<(int Section, int Id)> Clips(BND4 behbnd)
    {
        var keys = new HashSet<(int, int)>();
        var compendium = behbnd.Files.FirstOrDefault(f => f.Name.EndsWith(".compendium", StringComparison.OrdinalIgnoreCase))?.Bytes;
        foreach (var file in behbnd.Files.Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)))
            lock (AnimPort.HavokLock)
            {
                IHavokObject root;
                try { root = AnimPort.ReadEr(file.Bytes, compendium); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { continue; }
                keys.UnionWith(Clips(root));
            }
        return keys;
    }

    /// <summary>A TAE ID for (section, animation): the bare number in section 0, else section * 1e6 + number.</summary>
    public static long TaeId((int Section, int Id) key) => key.Section == 0 ? key.Id : key.Section * 1_000_000L + key.Id;

    /// <summary>
    /// Adds a borrowing entry to <paramref name="tae"/> for each graph clip that has neither a TAE entry nor an animation
    /// file. <paramref name="source"/> names the file (section, animation) that should play for a clip, null when there
    /// is none; it must be a file the character has. Returns the clips given an entry.
    /// </summary>
    public static List<(int Section, int Id)> BorrowMissing(TAE tae, IEnumerable<(int Section, int Id)> graphClips,
        IReadOnlySet<(int Section, int Id)> files, Func<(int Section, int Id), (int Section, int Id)?> source)
    {
        var entries = tae.Animations.Select(a => ChrPort.AnimKey(a.ID, 0)).ToHashSet();
        var byId = tae.Animations.GroupBy(a => a.ID).ToDictionary(g => g.Key, g => g.First());
        var added = new List<(int, int)>();
        foreach (var key in graphClips.Distinct().OrderBy(k => k.Section).ThenBy(k => k.Id))
        {
            if (entries.Contains(key) || files.Contains(key) || source(key) is not { } from || !files.Contains(from))
                continue;
            long fromId = TaeId(from);
            var header = new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = (int)fromId };
            var entry = byId.TryGetValue(fromId, out var donor) ? ChrMoves.CloneEntry(donor, (int)TaeId(key)) : new TAE.Animation(TaeId(key), header, "");
            entry.MiniHeader = header;
            entry.AnimFileName = $"a{key.Section:D3}_{key.Id:D6}.hkt";
            tae.Animations.Add(entry);
            entries.Add(key);
            added.Add(key);
        }
        if (added.Count > 0)
            tae.Animations.Sort((x, y) => x.ID.CompareTo(y.ID));
        return added;
    }

    /// <summary>A short list for the report: "a000 x12 (0,43000,...) a001 x3 (...)".</summary>
    public static string Summary(IEnumerable<(int Section, int Id)> keys) =>
        string.Join(" ", keys.GroupBy(k => k.Section).OrderBy(g => g.Key)
            .Select(g => $"a{g.Key:D3} x{g.Count()} ({string.Join(",", g.Select(k => k.Id).Order().Take(6))}{(g.Count() > 6 ? ",..." : "")})"));
}
