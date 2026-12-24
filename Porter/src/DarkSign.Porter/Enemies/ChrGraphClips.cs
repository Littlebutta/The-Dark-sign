using System.Text.RegularExpressions;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Clips the ported character's behaviour graph plays that it has no animation for. The template's graph names clips
/// the template itself has no file or TAE entry for: Elden Ring gave them to it from another character (its NpcParam
/// RetargetReferenceChrId / normalChangeAnimChrId), and since 1.0.614 (<see cref="ChrPort.OwnResources"/>) a ported
/// character no longer reads that character's files, so those clips play nothing. A state with no clip holds the
/// skeleton in its rest pose and never ends, so the enemy stands twisted and frozen: the Giant Serpent-man (c1391 on
/// c4910) had no idle (a000_000000) although DS3 has one, because only IDs the template owns took DS3's moves
/// (in-game reads 2026-11-29, reports/enemy-glitch-1129). Where DS3 has a move of the same ID, it gets a file of its
/// own (a copy of a template clip that the animation port then fills with DS3's clip, as <see cref="ChrMoves"/> does)
/// and a TAE entry; a clip of another section (a001-a005) whose ID DS3 has only in its base section plays that base
/// file. Only DS3's own move of the same ID is ever used: a clip DS3 has no move of is left as it is and listed
/// (Devin, 2026-11-29: no stand-in moves).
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

    public sealed record Result(List<(int Section, int Id)> Files, List<(int Section, int Id)> Borrowed, List<(int Section, int Id)> Unmatched);

    /// <summary>
    /// For each graph clip with neither a TAE entry nor a file: DS3's base-section move of the same ID (<paramref name="ds3Whole"/>,
    /// whole clips only). A base-section move the character has no file for
    /// gets one: a copy of the nearest <paramref name="carriers"/> clip (same binder, file ID = carrier's ID - carrier
    /// animation + new animation, like <see cref="ChrMoves.AddAnimations"/>) and an entry of its own. A clip of another
    /// section gets an entry that plays that file. Clips DS3 has no move of are returned as Unmatched, untouched.
    /// </summary>
    public static Result AddDs3Moves(TAE tae, IEnumerable<(int Section, int Id)> graphClips, IReadOnlySet<(int Section, int Id)> files,
        IReadOnlySet<(int Section, int Id)> ds3Whole, IReadOnlyList<(BND4 Bnd, BinderFile File, int Id)> carriers)
    {
        var entries = tae.Animations.Select(a => ChrPort.AnimKey(a.ID, 0)).ToHashSet();
        var have = new HashSet<(int, int)>(files);
        var result = new Result([], [], []);
        foreach (var key in graphClips.Distinct().OrderBy(k => k.Section).ThenBy(k => k.Id))
        {
            if (entries.Contains(key) || have.Contains(key))
                continue;
            // DS3's base-section move of this ID; a section clip plays it too (the character's sections other than
            // DS3's variant sets have no move of their own).
            (int, int) target = (0, key.Id);
            if (!ds3Whole.Contains(target))
            {
                result.Unmatched.Add(key);
                continue;
            }
            if (!have.Contains(target))
            {
                if (carriers.Count == 0)
                {
                    result.Unmatched.Add(key);
                    continue;
                }
                var carrier = carriers.OrderBy(c => Math.Abs(c.Id - key.Id)).ThenBy(c => c.Id).First();
                long fileId = carrier.File.ID - carrier.Id + key.Id;
                if (carrier.Bnd.Files.Any(f => f.ID == fileId))
                {
                    result.Unmatched.Add(key);
                    continue;
                }
                var leaf = ItemText.Leaf(carrier.File.Name);
                carrier.Bnd.Files.Add(new BinderFile(carrier.File.Flags, (int)fileId, carrier.File.Name[..^leaf.Length] + $"a000_{key.Id:D6}.hkx", (byte[])carrier.File.Bytes.Clone()));
                carrier.Bnd.Files.Sort((x, y) => x.ID.CompareTo(y.ID));
                have.Add(target);
                result.Files.Add(target);
                if (!entries.Contains(target))
                {
                    var own = new TAE.Animation(key.Id, new TAE.Animation.AnimMiniHeader.Standard(), $"a000_{key.Id:D6}.hkt");
                    tae.Animations.Add(own);
                    entries.Add(target);
                }
            }
            if (key != target)
            {
                tae.Animations.Add(new TAE.Animation(TaeId(key),
                    new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = (int)TaeId(target) },
                    $"a{key.Section:D3}_{key.Id:D6}.hkt"));
                entries.Add(key);
                result.Borrowed.Add(key);
            }
        }
        tae.Animations.Sort((x, y) => x.ID.CompareTo(y.ID));
        return result;
    }

    /// <summary>
    /// Move IDs both games' graphs have but use for different things, so DS3's move is no candidate for Elden Ring's state
    /// (every CustomManualSelectorGenerator of DS3's c1100 c9997 graph compared with Elden Ring's by name, 2026-12-24: 357
    /// of the 376 shared IDs carry the same name): 8030-8035 are DS3's smallest flinches by direction and Elden Ring's
    /// small flinch from the front by height, 40005-40099 are DS3's animation test. 40000-40004 are the additive layers in both
    /// (<see cref="ChrTae.AdditiveType"/>).
    /// </summary>
    public static bool MeansAnotherMove(int id) => id is >= 8030 and <= 8035 || (id is >= 40000 and <= 40099 && !ChrTae.IsAdditiveLayer(id));

    /// <summary>
    /// For a character whose graph is trimmed again from the full one (<see cref="ChrGraphTrim"/>): each base-section move
    /// the full graph can play (<paramref name="playable"/>) that DS3 has under the same ID and the character has no file
    /// of its own for gets one, a copy of the nearest template clip of the same kind (whole or additive), which the
    /// animation port then fills with DS3's, and a TAE entry playing it. The graph is trimmed to these entries afterwards.
    /// </summary>
    /// <param name="kinds">DS3's moves of each kind, and the template clips of that kind a new file may be copied from.</param>
    public static Result AddPlayableMoves(TAE tae, IEnumerable<(int Section, int Id)> playable, IReadOnlySet<(int Section, int Id)> files,
        IReadOnlyList<(IReadOnlySet<(int Section, int Id)> Ds3, IReadOnlyList<(BND4 Bnd, BinderFile File, int Id)> Carriers)> kinds)
    {
        var result = new Result([], [], []);
        var ds3Ids = kinds.Select(k => k.Ds3.Select(m => m.Id).ToHashSet()).ToList();
        var changed = new HashSet<BND4>(ReferenceEqualityComparer.Instance);
        foreach (int id in playable.Where(k => k.Section == 0 && !files.Contains(k) && !MeansAnotherMove(k.Id)).Select(k => k.Id).Distinct().Order())
        {
            // A move DS3 has only in a variant section counts too: ChrVariants gives a section its clip next to a base move.
            int kind = ds3Ids.FindIndex(ids => ids.Contains(id));
            if (kind < 0)
                continue;
            var carrier = kinds[kind].Carriers.OrderBy(c => Math.Abs(c.Id - id)).ThenBy(c => c.Id).FirstOrDefault();
            if (carrier.File is null || carrier.Bnd.Files.Any(f => f.ID == carrier.File.ID - carrier.Id + id))
            {
                result.Unmatched.Add((0, id));
                continue;
            }
            var leaf = ItemText.Leaf(carrier.File.Name);
            carrier.Bnd.Files.Add(new BinderFile(carrier.File.Flags, carrier.File.ID - carrier.Id + id, carrier.File.Name[..^leaf.Length] + $"a000_{id:D6}.hkx", (byte[])carrier.File.Bytes.Clone()));
            changed.Add(carrier.Bnd);
            result.Files.Add((0, id));
            // An entry that borrowed another move's clip plays its own file from here on.
            if (tae.Animations.FirstOrDefault(a => a.ID == id) is { } entry)
                ChrMoves.OwnFile(entry);
            else
                tae.Animations.Add(new TAE.Animation(id, new TAE.Animation.AnimMiniHeader.Standard(), $"a000_{id:D6}.hkt"));
        }
        foreach (var bnd in changed)
            bnd.Files.Sort((x, y) => x.ID.CompareTo(y.ID));
        tae.Animations.Sort((x, y) => x.ID.CompareTo(y.ID));
        return result;
    }

    /// <summary>A short list for the report: "a000 x12 (0,43000,...) a001 x3 (...)".</summary>
    public static string Summary(IEnumerable<(int Section, int Id)> keys) =>
        string.Join(" ", keys.GroupBy(k => k.Section).OrderBy(g => g.Key)
            .Select(g => $"a{g.Key:D3} x{g.Count()} ({string.Join(",", g.Select(k => k.Id).Order().Take(6))}{(g.Count() > 6 ? ",..." : "")})"));
}
