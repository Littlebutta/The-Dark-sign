using DarkSign.Randomizer.Logic;

namespace DarkSign.Randomizer.Apply;

/// <summary>One item slot of an ItemLotParam_map row (Elden Ring has eight per row).</summary>
public readonly record struct LotSlot(int Item, int Category, int Count, int Points, int Luck, long Flag);

/// <summary>
/// An ItemLotParam_map row as the item shuffle sees it. <see cref="RowFlag"/> is the row's own "got it" flag
/// (getItemFlagId), <see cref="Slots"/> its eight slots (each with its own flag, getItemFlagId01-08).
/// <see cref="KeyItem"/>: the row gives an item the progression needs (a goods row whose goodsType is "key item"),
/// so it never moves.
/// </summary>
public sealed record LotRow(int Id, SourceGame Game, long RowFlag, IReadOnlyList<LotSlot> Slots, bool KeyItem, string Text = "");

/// <summary>
/// The run-mode item shuffle, applied straight to the regulation (stage 3 of docs/randomizer/randomizer-plan.md):
/// every one-time pickup of both games swaps contents with another, and each location keeps its own "got it" flag,
/// so a pickup is still taken once and the save remembers which spots were looted. Key items never move (the plan
/// is made with them vanilla), so the shuffle can't lock progression however it falls.
///
/// A row takes part when it is one guaranteed item behind one flag: exactly one slot holds an item, no slot weighs
/// "nothing" (that would be a random drop), and the row has a single flag (its own, or the same one on its slots).
/// Rows that award several items do so as consecutive rows, each of which takes part on its own.
/// </summary>
public static class LotShuffle
{
    public const int SlotCount = 8;

    /// <summary>The single flag that marks this location taken, or 0 when the row isn't a one-time pickup.</summary>
    public static long LocationFlag(LotRow row)
    {
        var flags = row.Slots.Select(s => s.Flag).Where(f => f > 0).Distinct().ToList();
        if (row.RowFlag > 0)
            return flags.All(f => f == row.RowFlag) ? row.RowFlag : 0;
        return flags.Count == 1 ? flags[0] : 0;
    }

    /// <summary>Why a row stays where it is, or null when it takes part in the shuffle.</summary>
    public static string? Excluded(LotRow row)
    {
        if (row.KeyItem) return "key item";
        var items = row.Slots.Where(s => s.Item > 0 && s.Category > 0).ToList();
        if (items.Count == 0) return "empty";
        if (items.Count > 1) return "random pick of several items";
        if (row.Slots.Any(s => (s.Item <= 0 || s.Category <= 0) && s.Points > 0)) return "random drop";
        if (LocationFlag(row) <= 0) return "no single \"got it\" flag";
        return null;
    }

    /// <summary>
    /// Shuffles the eligible rows' contents. Returns target row -> source row (the target gives what the source gave
    /// in the vanilla game); rows that keep their own contents are left out. With <paramref name="crossGame"/> off,
    /// DS3 items stay in DS3 locations and Elden Ring's in Elden Ring's.
    /// </summary>
    public static Dictionary<int, int> Shuffle(IEnumerable<LotRow> rows, bool crossGame, Rng rng)
    {
        var eligible = rows.Where(r => Excluded(r) is null).OrderBy(r => r.Id).ToList();
        var groups = crossGame ? [eligible] : eligible.GroupBy(r => r.Game).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
        var result = new Dictionary<int, int>();
        foreach (var group in groups)
        {
            var sources = group.Select(r => r.Id).ToList();
            rng.Shuffle(sources);
            for (int i = 0; i < group.Count; i++)
                if (sources[i] != group[i].Id)
                    result[group[i].Id] = sources[i];
        }
        return result;
    }

    /// <summary>
    /// The target row's new slots: the source's item, behind the target's own flag laid out the way the target
    /// had it (on the row, or on the item's slot). Row flag first, then the eight slots.
    /// </summary>
    public static (long RowFlag, LotSlot[] Slots) Move(LotRow target, LotRow source)
    {
        long flag = LocationFlag(target);
        bool onRow = target.RowFlag > 0;
        var item = source.Slots.First(s => s.Item > 0 && s.Category > 0);
        var slots = new LotSlot[SlotCount];
        slots[0] = item with { Points = Math.Max(item.Points, 1), Flag = onRow ? 0 : flag };
        for (int i = 1; i < SlotCount; i++)
            slots[i] = default;
        return (onRow ? flag : 0, slots);
    }
}
