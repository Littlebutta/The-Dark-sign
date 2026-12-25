using DarkSign.Porter.Enemies;
using DarkSign.Porter.Maps;
using DarkSign.Porter.Havok;
using HKLib.hk2018;
using SoulsFormats;

namespace DarkSign.Porter;

// The player's side of DS3's grabs (see Enemies/ThrowVictims.cs): written with the movesets, because they share the
// behaviour graph, its animation IDs and the player's binders.
public static partial class MovesetPort
{
    /// <summary>The moves DS3's player plays in the grabs of DS3's ThrowParam, by its own behaviour graph.</summary>
    private static List<ThrowVictims.Move> VictimMoves(GameArchives ds3Archives, ParamStore ds3)
    {
        var wanted = ThrowVictims.Wanted(ds3.Get("ThrowParam"));
        if (wanted.Count == 0 || !ds3Archives.Contains(PlayerEventAnims.BehaviorBinder))
            return [];
        var graph = Ds3BehaviorGraph.Read(BND4.Read(ds3Archives.Read(PlayerEventAnims.BehaviorBinder)).Files
            .Where(f => f.Name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)).MaxBy(f => f.Bytes.Length)!.Bytes);
        return ThrowVictims.Plan(wanted, graph.Selectors);
    }

    private static IEnumerable<TAE.Event> VictimEvents(Func<int, TAE?> ds3Tae, IEnumerable<ThrowVictims.Move> moves) =>
        ds3Tae(0) is { } a00 ? moves.Select(m => m.Ds3Anim).Distinct().SelectMany(id => PlayerEventAnims.Source(a00, id)?.Entry.Events ?? []) : [];

    /// <summary>
    /// Converts the clips into a section of their own, writes the entries that play them into a00.tae and the children
    /// into the graph's throw blends. Returns how many moves came along.
    /// </summary>
    private static int PortVictims(GameArchives erArchives, BND4 erMain, PlayerAnimBinders animFiles, Func<int, TAE?> ds3Tae, Ds3AnimFiles ds3Hkx,
        AnimPort.Ds3Skeleton ds3Skeleton, AnimPort.ErSkeleton erSkeleton, IHavokObject behavior, List<ThrowVictims.Move> moves, ref int nextInternalId,
        EffectEvents effectEvents, FxrPort.Result effects, SoundEvents soundPort)
    {
        const string head = "grabs";
        if (ds3Tae(0) is not { } ds3A00 || BinderLeaf(erMain, "a00.tae") is not { } a00File || ErAnimFile(erArchives, "a000_000000") is not { } template)
        {
            Console.WriteLine($"{head}: FAIL no a00.tae in one of the games, or no a000_000000 in Elden Ring's; the player is not held in DS3's grabs");
            return 0;
        }
        TAE.ValidateEventBank = false;
        var erTae = TAE.Read(a00File.Bytes);
        var style = ThrowVictims.ErStyle.Read(erTae);
        var taken = erTae.Animations.Select(a => a.ID).ToHashSet();
        int section = FreeSection(erMain, animFiles.MainBinder, behavior);
        if (section < 0)
        {
            Console.WriteLine($"{head}: FAIL no free animation section for DS3's clips; the player is not held in DS3's grabs");
            return 0;
        }
        var sectionTae = TAE.Read(a00File.Bytes);
        sectionTae.ID = 2000 + section;
        sectionTae.Animations.Clear();
        var lines = new List<string>();
        var dropped = new Dictionary<string, int>();
        var files = new Dictionary<int, bool>();
        var missing = new SortedSet<int>(); // DS3 has an entry and no file for ten of them: 70853 to 70954
        var ready = new List<ThrowVictims.Move>();
        var entries = new List<TAE.Animation>();
        foreach (var move in moves)
        {
            if (PlayerEventAnims.Source(ds3A00, move.Ds3Anim) is not { } source)
            {
                // Struggles DS3's graph names but has no entry or file for (70564 to 70864): there the player just hangs.
                if (move.Part != ThrowVictims.Struggle)
                    lines.Add($"  FAIL {move.Throw}: DS3 has no entry for its {ThrowVictims.Parts[move.Part].Prefix} {move.Ds3Anim}");
                continue;
            }
            if (taken.Contains(move.NewAnim))
            {
                lines.Add($"  FAIL {move.Throw}: Elden Ring's player has an animation {move.NewAnim} of its own");
                continue;
            }
            string fileName = $"a{section:D3}_{source.FileId:D6}";
            if (!files.TryGetValue(source.FileId, out bool converted))
            {
                converted = files[source.FileId] = Convert(source.FileId, fileName);
                if (converted)
                    sectionTae.Animations.Add(new TAE.Animation(source.FileId, new TAE.Animation.AnimMiniHeader.Standard(), fileName + ".hkt"));
            }
            if (!converted)
                continue;
            var entry = new TAE.Animation(move.NewAnim, new TAE.Animation.AnimMiniHeader.Standard { ImportsHKX = true, ImportHKXSourceAnimID = section * 1_000_000 + source.FileId }, fileName + ".hkt");
            entry.Events = ThrowVictims.ConvertEvents(source.Entry, move.Part, style, e => effectEvents.Convert(e, effects), e => soundPort.Convert(e, null), entry.EventGroups, dropped,
                id => SpEffectPort.AskedByAi.Contains(id) && ChrEffects.SpEffectId(id) is > 0 and var row ? row : null);
            entries.Add(entry);
            ready.Add(move);
        }
        var added = ThrowVictims.AddChildren(behavior, ready, ref nextInternalId, lines).Select(m => m.NewAnim).ToHashSet();
        erTae.Animations.AddRange(entries.Where(e => added.Contains((int)e.ID)));
        erTae.Animations.Sort((x, y) => x.ID.CompareTo(y.ID));
        sectionTae.Animations.Sort((x, y) => x.ID.CompareTo(y.ID));
        if (added.Count > 0)
        {
            a00File.Bytes = erTae.Write();
            AddFile(erMain, $"a{section}.tae", sectionTae.Write(), a00File);
        }
        Console.WriteLine($"{head}: the player's side of {moves.Select(m => m.Throw).Distinct().Count()} DS3 grabs: " +
                          string.Join(", ", ready.Where(m => added.Contains(m.NewAnim)).GroupBy(m => m.Part).OrderBy(g => g.Key).Select(g => $"{g.Count()} {ThrowVictims.Parts[g.Key].Prefix}")) +
                          $" under DS3's number + {ThrowVictims.Shift} ({files.Count(f => f.Value)} clips in section a{section})" +
                          (dropped.Count > 0 ? $"; DS3 events left out: {string.Join(", ", dropped.OrderByDescending(d => d.Value).Select(d => $"{d.Value} {d.Key}"))}" : ""));
        if (missing.Count > 0)
            Console.WriteLine($"  DS3 itself has no clip for {missing.Count}: {string.Join(" ", missing)}");
        foreach (var line in lines)
            Console.WriteLine(line);
        return added.Count;

        bool Convert(int fileId, string fileName)
        {
            if (ds3Hkx.Read($"a000_{fileId:D6}.hkx") is not { } ds3Clip)
            {
                missing.Add(fileId);
                return false;
            }
            if (!animFiles.Room(1))
            {
                lines.Add($"  FAIL a000_{fileId:D6}: every player animation binder is full");
                return false;
            }
            try
            {
                AddFile(animFiles.MainBinder, fileName + ".hkx", AnimPort.ConvertTimed(ds3Clip, ds3Skeleton, erSkeleton, template.Bytes, template.Compendium, true).Hkx);
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                lines.Add($"  FAIL a000_{fileId:D6} not converted ({ex.Message})");
                return false;
            }
        }
    }

    /// <summary>The highest animation section of 90 to 399 nothing uses (the movesets take theirs from the bottom), -1 for none.</summary>
    private static int FreeSection(BND4 main, BND4 anims, IHavokObject behavior)
    {
        static int Section(string? name) => name is { Length: >= 4 } && name[0] == 'a' && int.TryParse(name.AsSpan(1, 3), out int s) ? s : -1;
        var used = HavokGraph.All(behavior).OfType<hkbClipGenerator>().Select(c => Section(c.m_animationName)).ToHashSet();
        used.UnionWith(main.Files.Select(f => ItemText.Leaf(f.Name)).Where(n => n.EndsWith(".tae", StringComparison.OrdinalIgnoreCase)).Select(n => int.TryParse(n[1..^4], out int s) ? s : -1));
        used.UnionWith(anims.Files.Select(f => Section(ItemText.Leaf(f.Name))));
        return Enumerable.Range(90, 310).Reverse().FirstOrDefault(s => !used.Contains(s), -1);
    }
}
