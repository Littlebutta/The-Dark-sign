using SoulsFormats;

namespace DarkSign.Porter;

/// <summary>
/// The numbers a player's move asks its hits by ("behaviour judges"), and which rows a DS3 weapon answers with. Both games look a
/// hit up as the weapon's variation and the move's number, so a ported weapon's variation holds DS3's rows for DS3's moves and the
/// Elden Ring template's for the moves that stay Elden Ring's (jump attacks, critical hits, two weapons of a kind at once). Two
/// things went wrong there, the same for every weapon:
/// <list type="bullet">
/// <item><b>Rows a class shares.</b> A variation that lacks a number is answered by its class's first one (2001 by 2000). Both
/// programs do it (DS3 1.15.2 +0x8b8237: row (100000 + variation) * 1000 + number, then (1000 + variation / 100) * 100000 + number;
/// Elden Ring 2.7.2 +0x65369a the same), and most DS3 weapons hold only what sets them apart. The port took a
/// variation's own rows alone, so 179 of 296 weapons made most of their swings with the Elden Ring template's attack:
/// its share of the weapon's damage, stamina, stagger, reach and hit effects.</item>
/// <item><b>Numbers that mean something else.</b> 530 is DS3's two-handed running attack (105 % of the weapon) and Elden Ring's
/// critical hit on a broken stance (420 %); 460 and 470 are an attack from behind a shield and a plunging one in DS3 and Elden Ring's guards; 800
/// to 865 are DS3 weapon arts and Elden Ring's two weapons at once. Elden Ring's move was given DS3's row. DS3's
/// moves are the ones the port writes, so theirs move to a number neither game uses (<see cref="Plan"/>).</item>
/// </list>
/// </summary>
public static class AttackNumbers
{
    /// <summary>
    /// The critical hits both games have (backstab, riposte): the same moves with the hits at the same moments, so Elden Ring's
    /// animation deals DS3's damage.
    /// </summary>
    internal static readonly int[] SharedCriticals = [500, 501, 505, 506, 510, 511];

    /// <summary>Numbers of an ordinary weapon row; from 1000 on the first digit picks another table (Ashes of War).</summary>
    private const int Limit = 1000;

    /// <summary>Where an event holds its attack number: a swing, a projectile, a hit of a critical, and 307 (kicks, plunging attacks).</summary>
    private static int Offset(int type) => type switch { 1 or 2 or 307 => 8, 304 => 4, _ => -1 };

    /// <summary>What DS3's numbers became in this build (<see cref="Plan"/>), DS3's number to the port's.</summary>
    internal static IReadOnlyDictionary<int, int> Moved { get; set; } = new Dictionary<int, int>();

    /// <summary>The attack number of an event, or null when it has none (or one of another table).</summary>
    private static int? Of(TAE.Event e)
    {
        int at = Offset(e.Type);
        if (at < 0 || e.GetParameterBytes(false) is not { } bytes || bytes.Length < at + 4)
            return null;
        return BitConverter.ToInt32(bytes, at) is > 0 and < Limit and var number ? number : null;
    }

    /// <summary>The attack numbers a move's hits ask for, and with <paramref name="guards"/> those of its guard windows.</summary>
    internal static IEnumerable<int> Asked(IEnumerable<TAE.Event> events, bool guards = false)
    {
        foreach (var e in events)
            if (Of(e) is { } number)
                yield return number;
            else if (guards && e.Type == 0 && e.GetParameterBytes(false) is { Length: >= 12 } b && BitConverter.ToInt32(b, 0) == MovesetPort.GuardJumpTable
                     && BitConverter.ToInt32(b, 8) is > 0 and < Limit and var guard)
                yield return guard;
    }

    /// <summary>Writes the port's number over DS3's in an event taken from a DS3 move.</summary>
    internal static bool Rewrite(int type, byte[] bytes)
    {
        int at = Offset(type);
        if (at < 0 || bytes.Length < at + 4 || !Moved.TryGetValue(BitConverter.ToInt32(bytes, at), out var number))
            return false;
        BitConverter.GetBytes(number).CopyTo(bytes, at);
        return true;
    }

    /// <summary>
    /// The DS3 numbers that need another one: those a DS3 weapon has a row for and an Elden Ring move asks for in its own sense.
    /// A number means the same in both games when a move and its DS3 counterpart both ask for it.
    /// </summary>
    /// <param name="er">Elden Ring's weapon moves: number and events, any class.</param>
    /// <param name="ds3">DS3's, the same way.</param>
    /// <param name="erToDs3">Which DS3 move replaces which of Elden Ring's.</param>
    /// <param name="ds3Rows">The numbers DS3's weapons have rows for.</param>
    /// <param name="free">Numbers neither game uses; what is taken leaves the queue.</param>
    /// <param name="left">Numbers that stay in conflict because none was free.</param>
    internal static Dictionary<int, int> Plan(IEnumerable<(int Move, IEnumerable<TAE.Event> Events)> er, IEnumerable<(int Move, IEnumerable<TAE.Event> Events)> ds3,
        IReadOnlyDictionary<int, int> erToDs3, IReadOnlySet<int> ds3Rows, Queue<int> free, out List<int> left)
    {
        var theirs = new SortedSet<int>();
        // Some moves ask for a number no row has.
        var askedAnywhere = new HashSet<int>();
        var paired = new Dictionary<int, HashSet<int>>();
        foreach (var (move, events) in er)
        {
            var numbers = Asked(events).ToList();
            askedAnywhere.UnionWith(numbers);
            if (!erToDs3.TryGetValue(move, out var counterpart))
                theirs.UnionWith(Asked(events, guards: true));
            else
            {
                if (!paired.TryGetValue(counterpart, out var asked))
                    paired[counterpart] = asked = [];
                asked.UnionWith(numbers);
            }
        }
        var same = SharedCriticals.ToHashSet();
        foreach (var (move, events) in ds3)
        {
            var numbers = Asked(events).ToList();
            askedAnywhere.UnionWith(numbers);
            if (paired.TryGetValue(move, out var asked))
                same.UnionWith(numbers.Where(asked.Contains));
        }
        var moved = new Dictionary<int, int>();
        left = [];
        foreach (var number in theirs.Where(n => ds3Rows.Contains(n) && !same.Contains(n)))
        {
            int own = 0;
            while (own == 0 && free.TryDequeue(out var next))
                own = askedAnywhere.Contains(next) ? 0 : next;
            if (own > 0)
                moved[number] = own;
            else
                left.Add(number);
        }
        return moved;
    }

    /// <summary>
    /// The rows a DS3 weapon's variation answers with: its own, then its class's first variation's (2000 for 2001) for the numbers it lacks.
    /// </summary>
    internal static List<T> WithShared<T>(Func<int, IEnumerable<T>> rowsOf, Func<T, int> number, int variation)
    {
        var rows = rowsOf(variation).ToList();
        int shared = variation / 100 * 100;
        if (shared <= 0 || shared == variation)
            return rows;
        var own = rows.Select(number).ToHashSet();
        rows.AddRange(rowsOf(shared).Where(r => !own.Contains(number(r))));
        return rows;
    }

    internal static void Checks(Action<bool, string> check)
    {
        static TAE.Event Hit(int type, int number)
        {
            var bytes = new byte[16];
            BitConverter.GetBytes(number).CopyTo(bytes, Offset(type));
            return new TAE.Event(0, 0.1f, type, 0, bytes, false);
        }
        var guard = new byte[16];
        BitConverter.GetBytes(MovesetPort.GuardJumpTable).CopyTo(guard, 0);
        BitConverter.GetBytes(460).CopyTo(guard, 8);
        // Elden Ring: a swing with a DS3 counterpart, a critical, a backstab, a guard that opens in an attack from behind a shield.
        (int, IEnumerable<TAE.Event>)[] er =
        [
            (30000, [Hit(1, 0), Hit(1, 5)]), (30050, [Hit(1, 5)]), (31720, [Hit(304, 530)]), (31710, [Hit(304, 500)]),
            (31030, [Hit(1, 150), new TAE.Event(0, 1, 0, 0, guard, false)]), (40000, [Hit(1, 3530)]), (30900, [Hit(1, 21)]),
        ];
        (int, IEnumerable<TAE.Event>)[] ds3 = [(30000, [Hit(1, 5)]), (34500, [Hit(1, 530)]), (30050, [Hit(1, 460)])];
        var free = new Queue<int>([21, 22, 23, 24]);
        var moved = Plan(er, ds3, new Dictionary<int, int> { [30000] = 30000 }, new HashSet<int> { 0, 5, 460, 500, 530 }, free, out var left);
        check(moved.Count == 2 && moved[460] == 22 && moved[530] == 23 && free.Count == 1 && left.Count == 0,
            "attack numbers: DS3's running attack and its attack from behind a shield give up the numbers of Elden Ring's critical hit and guard; swings and backstabs keep theirs");
        Plan(er, ds3, new Dictionary<int, int>(), new HashSet<int> { 5, 530 }, new Queue<int>([22]), out left);
        check(left.SequenceEqual([530]), "attack numbers: one that finds no free number is named");
        var before = Moved;
        Moved = moved;
        var (swing, critical, other) = (Hit(1, 530).GetParameterBytes(false), Hit(304, 530).GetParameterBytes(false), Hit(1, 540).GetParameterBytes(false));
        check(Rewrite(1, swing) && BitConverter.ToInt32(swing, 8) == 23 && Rewrite(304, critical) && BitConverter.ToInt32(critical, 4) == 23
              && !Rewrite(1, other) && !Rewrite(128, swing), "attack numbers: DS3's events ask for the new number");
        Moved = before;
        (int Variation, int Number, string Row)[] table = [(2000, 0, "class"), (2000, 100, "class"), (2001, 100, "own"), (2100, 0, "other")];
        string Rows(int variation) => string.Join(" ", WithShared(v => table.Where(t => t.Variation == v), t => t.Number, variation).OrderBy(t => t.Number).Select(t => $"{t.Number}:{t.Row}"));
        check(Rows(2001) == "0:class 100:own" && Rows(2012) == "0:class 100:class" && Rows(2000) == "0:class 100:class" && Rows(50) == "",
            "attack rows: what a weapon lacks comes from its class's first variation, as in both games");
    }
}
