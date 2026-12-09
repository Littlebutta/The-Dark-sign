using DarkSign.Randomizer.Apply;
using DarkSign.Randomizer.Logic;
using Xunit;

namespace DarkSign.Randomizer.Tests;

public class LotShuffleTests
{
    private static LotSlot[] Slots(params LotSlot[] used) =>
        used.Concat(Enumerable.Repeat(default(LotSlot), LotShuffle.SlotCount - used.Length)).ToArray();

    private static LotRow Pickup(int id, SourceGame game, int item, long flag, bool onRow = true, bool key = false) =>
        new(id, game, onRow ? flag : 0, Slots(new LotSlot(item, 1, 1, 1000, 0, onRow ? 0 : flag)), key, $"row {id}");

    [Fact]
    public void OnlyOneTimeGuaranteedNonKeyPickupsMove()
    {
        Assert.Null(LotShuffle.Excluded(Pickup(1, SourceGame.ER, 100, 5000)));
        Assert.Null(LotShuffle.Excluded(Pickup(2, SourceGame.ER, 100, 5001, onRow: false)));
        Assert.Equal("key item", LotShuffle.Excluded(Pickup(3, SourceGame.ER, 100, 5002, key: true)));
        Assert.Equal("no single \"got it\" flag", LotShuffle.Excluded(Pickup(4, SourceGame.ER, 100, 0)));
        var randomDrop = new LotRow(5, SourceGame.ER, 5003, Slots(new LotSlot(0, 0, 0, 900, 0, 0), new LotSlot(100, 1, 1, 100, 1, 0)), false);
        Assert.Equal("random drop", LotShuffle.Excluded(randomDrop));
        var several = new LotRow(6, SourceGame.ER, 5004, Slots(new LotSlot(100, 1, 1, 500, 0, 0), new LotSlot(101, 1, 1, 500, 0, 0)), false);
        Assert.Equal("random pick of several items", LotShuffle.Excluded(several));
        var twoFlags = new LotRow(7, SourceGame.ER, 5005, Slots(new LotSlot(100, 1, 1, 1000, 0, 6000)), false);
        Assert.Equal("no single \"got it\" flag", LotShuffle.Excluded(twoFlags));
        Assert.Equal("empty", LotShuffle.Excluded(new LotRow(8, SourceGame.ER, 5006, Slots(), false)));
    }

    [Fact]
    public void ShuffleIsAPermutationOfEligibleRowsAndRepeatsForTheSameSeed()
    {
        var rows = Enumerable.Range(0, 200).Select(i => Pickup(1000 + i, i % 3 == 0 ? SourceGame.DS3 : SourceGame.ER, 50 + i, 9000 + i, onRow: i % 2 == 0))
            .Append(Pickup(5000, SourceGame.ER, 8, 1, key: true)).ToList();
        var a = LotShuffle.Shuffle(rows, crossGame: true, new Rng(42, 7000));
        var b = LotShuffle.Shuffle(rows, crossGame: true, new Rng(42, 7000));
        Assert.Equal(a.OrderBy(p => p.Key), b.OrderBy(p => p.Key));
        Assert.True(a.Count > 150, $"most rows should move, {a.Count} did");
        Assert.DoesNotContain(5000, a.Keys);
        Assert.DoesNotContain(5000, a.Values);
        Assert.Equal(a.Keys.Order(), a.Values.Order());   // every moved source lands exactly once
        Assert.Contains(a, m => rows.First(r => r.Id == m.Key).Game != rows.First(r => r.Id == m.Value).Game);
        Assert.NotEqual(a.OrderBy(p => p.Key), LotShuffle.Shuffle(rows, true, new Rng(43, 7000)).OrderBy(p => p.Key));
    }

    [Fact]
    public void WithinEachGameKeepsDs3ItemsInDs3()
    {
        var rows = Enumerable.Range(0, 100).Select(i => Pickup(i + 1, i % 2 == 0 ? SourceGame.DS3 : SourceGame.ER, 10 + i, 100 + i)).ToList();
        var moves = LotShuffle.Shuffle(rows, crossGame: false, new Rng(7, 0));
        Assert.All(moves, m => Assert.Equal(rows[m.Key - 1].Game, rows[m.Value - 1].Game));
    }

    [Fact]
    public void MovedItemKeepsTheTargetLocationsFlagLaidOutTheTargetsWay()
    {
        var onRow = Pickup(1, SourceGame.ER, 100, 5000);
        var onSlot = Pickup(2, SourceGame.DS3, 200, 6000, onRow: false);
        var (flag, slots) = LotShuffle.Move(onRow, onSlot);
        Assert.Equal(5000, flag);
        Assert.Equal(200, slots[0].Item);
        Assert.Equal(0, slots[0].Flag);
        (flag, slots) = LotShuffle.Move(onSlot, onRow);
        Assert.Equal(0, flag);
        Assert.Equal(100, slots[0].Item);
        Assert.Equal(6000, slots[0].Flag);
        Assert.All(slots.Skip(1), s => Assert.Equal(default, s));
    }
}
