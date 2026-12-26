using System.Text;
using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>enemy-selftest's checks of <see cref="EnemyParity"/>: it finds each kind of difference, and only those.</summary>
public static class EnemyParitySelfTest
{
    public static void Run(Action<string, bool> check)
    {
        // A move with two hits, a shot, a flag, an effect and an event both games read alike.
        static byte[] At(int offset, int value, int length = 16) { var b = new byte[length]; BitConverter.GetBytes(value).CopyTo(b, offset); return b; }
        static TAE.Event Hit(float start, int judge, sbyte priority = -1) { var b = At(8, judge); b[12] = (byte)priority; return new(start, start + 0.2f, 1, 0, b, false); }
        static ChrPort.Ds3Move Move(params TAE.Event[] events) => new([.. events], (0, 3000));
        TAE.Event first = Hit(0.5f, 10), second = Hit(1f, 10), shot = new(1.5f, 1.6f, 2, 0, At(8, 20), false), flag = new(0f, 0.4f, 0, 0, At(0, 28), false),
            effect = new(0.1f, 0.2f, 67, 0, At(0, 5110), false), step = new(0.3f, 0.3f, 16, 0, new byte[16], false);
        TAE.Event ported = new(0.1f, 0.2f, 67, 0, At(0, 16_005_110), false);
        var whole = Move(first, second, shot, flag, effect, step);
        var good = Move(first, second, shot, flag, ported, step);
        Dictionary<(int, int), ChrPort.Ds3Move> Of(ChrPort.Ds3Move move, params (int, int)[] at) => at.ToDictionary(k => k, _ => move);
        var ds3Rows = new EnemyParity.Rows((npc, judge) => npc == 100 && judge == 10, id => id == 5110);
        EnemyParity.Rows Er(int judge, bool effects = true) => new((npc, j) => npc == 200 && j == judge, id => effects && id == 16_005_110);
        (int, int)[] npcs = [(100, 200)], moves = [(0, 3000), (1, 3000)];
        var ds3 = Of(whole, moves);
        string Found(Dictionary<(int, int), ChrPort.Ds3Move> port, EnemyParity.Rows? er = null, IReadOnlySet<(int, int)>? states = null,
            IReadOnlySet<(int, int)>? ds3States = null, IReadOnlySet<int>? asked = null) =>
            string.Join(" | ", EnemyParity.Compare(ds3, port, npcs, ds3Rows, er ?? Er(10), states, ds3States, asked).Findings
                .Select(f => $"{(f.Fail ? "" : "note ")}{f.What} {f.Count}"));

        check("enemies against DS3: the same hits, shots, flags, events and effects are no difference, also when a variant without its own move plays the base one",
            Found(Of(good, moves)) == "" && Found(Of(good, (0, 3000))) == "" && EnemyParity.Compare(ds3, Of(good, moves), npcs, ds3Rows, Er(10)).Attacks == 6);
        check("enemies against DS3: a lost, an added and a moved hit are found, one a hundredth of a second off isn't",
            Found(Of(Move(first, shot, flag, ported, step), moves)) == "attacks lost 2"
            && Found(Of(Move(first, second, Hit(2f, 11), shot, flag, ported, step), moves)) == "attacks DS3's move doesn't have 2"
            && Found(Of(Move(first, Hit(1.1f, 10), shot, flag, ported, step), moves)) == "attacks at another moment 2"
            && Found(Of(Move(first, Hit(1.005f, 10), shot, flag, ported, step), moves)) == "");
        check("enemies against DS3: a lost flag and a lost event are found, a lost effect is a note",
            Found(Of(Move(first, second, shot, ported, step), moves)) == "engine flags lost 2" && Found(Of(Move(first, second, shot, flag, ported), moves)) == "events lost 2"
            && Found(Of(Move(first, second, shot, flag, step), moves)) == "note effects a move puts on its character lost 2");
        check("enemies against DS3: a hit or an effect whose row is missing is found, and a shot that has one DS3's hasn't",
            Found(Of(good, moves), Er(10, false)) == "effects without a row 2" && Found(Of(good, moves), Er(99)) == "attacks without a row 1"
            && Found(Of(good, moves), new((_, _) => true, _ => true)) == "attacks DS3 has no row for 1");

        // A swing and the shock on the ground, which DS3 counts as one blow: Elden Ring does only in a one-hit window (341).
        TAE.Event swing = Hit(0.5f, 10, 0), shock = Hit(0.65f, 10, 1);
        TAE.Event Window(float from, float to) => new(from, to, ChrTae.OneHitType, 0, new byte[16], false);
        string Blow(TAE.Event[] own, params TAE.Event[] made) => string.Join(" | ", EnemyParity.Compare(Of(Move(own), moves), Of(Move(made), moves), npcs, ds3Rows, Er(10)).Findings.Select(f => $"{f.What} {f.Count}"));
        check("enemies against DS3: a blow whose parts can each hurt is found, and hits Elden Ring counts as one that DS3 doesn't",
            Blow([swing, shock], swing, shock, Window(0.47f, 0.88f)) == "" && Blow([swing, shock], swing, shock) == "blows that can hurt more than once 2"
            && Blow([swing, shock], swing, shock, Window(0.47f, 0.6f)) == "blows that can hurt more than once 2"
            && Blow([first, second], first, second) == "" && Blow([first, second], first, second, Window(0.47f, 1.2f)) == ""
            && Blow([swing, second], swing, Hit(1f, 10, 0), Window(0.47f, 1.2f)) == "attacks that count for more or less in their blow 2 | attacks that hurt once and not each time 2");

        // A parried enemy takes 40% more in DS3 for as long as its engine flag 41 is on (Openings).
        TAE.Event open = new(0f, 1.67f, 0, 0, At(0, Openings.Flag), false), mark = new(0f, 1.67f, 67, 0, At(0, Openings.Effect), false), brief = new(0f, 0.5f, 67, 0, At(0, Openings.Effect), false);
        string Opening(params TAE.Event[] made) => string.Join(" | ", EnemyParity.Compare(Of(Move(first, open), moves), Of(Move([first, .. made]), moves), npcs, ds3Rows,
            new((npc, j) => npc == 200 && j == 10, _ => true)).Findings.Select(f => $"{f.What} {f.Count}"));
        check("enemies against DS3: an opening in which a hit does no more damage, or not for as long, is found",
            Opening(open, mark) == "" && Opening(open) == "openings in which a hit does no more damage 2" && Opening(open, brief) == "openings in which a hit does no more damage 2");

        // The Greatwood's step at its dummy poly 20, as the port writes it, and the two ways it was wrong until PR 703.
        TAE.Event Sound(int id, params int[] rest) => new(0.7f, 0.8f, 129, 0, [.. BitConverter.GetBytes(1), .. BitConverter.GetBytes(id), .. rest.SelectMany(BitConverter.GetBytes)], false);
        var steps = Of(Move(first, second, shot, flag, effect, step, Sound(518001101, 20, -1, 0, 0, 0, 0)), moves);
        string Heard(params int[] rest) => string.Join(" | ", EnemyParity.Compare(steps, Of(Move(first, second, shot, flag, ported, step, Sound(711401101, rest)), moves), npcs, ds3Rows, Er(10)).Findings
            .Select(f => $"{f.What} {f.Count}"));
        check("enemies against DS3: a sound that plays twice, gets Elden Ring's footfall or comes from elsewhere on the body is found",
            Heard(20, -1, 0, 1, -1, 255) == "" && Heard(20, -1, 0, 1, 711401101, 255) == "sounds with a second one over them 2"
            && Heard(20, -1, 0, 1, 0, 255) == "sounds with a second one over them 2" && Heard(-1, -1, 0, 1, -1, 255) == "sounds at another place of the body, or held another way 2");

        // What DS3's graph plays: whole strings of the behaviour files, not the lists of paths beside them.
        BinderFile Havok(string name, string text) => new(Binder.FileFlags.Flag1, 0, name, Encoding.Latin1.GetBytes(text));
        var played = EnemyParity.Ds3Clips(new BND4
        {
            Files = [Havok(@"N:\x\Export\Behaviors\c9997.hkx", "\0a000_003000\0a001_003000\0\0x\\a000_008400.hkt\0"), Havok(@"N:\x\Export\Characters\c1100.hkx", "\0a000_009000\0")],
        });
        var both = Of(good, moves);
        check("enemies against DS3: a move DS3's graph plays is missing without its file or its state, one it never plays isn't",
            played.SetEquals(moves) && Found([], null, null, played) == "moves not in the port 2" && Found([], null, null, new HashSet<(int, int)>()) == ""
            && Found([]) == "note moves not in the port 2" && Found(both, null, played, played) == ""
            && Found(both, null, new HashSet<(int, int)> { (0, 3000) }, played) == "moves without a state 1"
            && Found(both, null, new HashSet<(int, int)>(), null, new HashSet<int> { 3000 }) == "moves the AI asks for without a state 1");

        var characters = EnemyParity.Characters(["# head", "npc\t110000\tc7005\t900110000\t1\tHollow\tc1100", "npc\t110010\tc7005\t900110010\t1\tHollow 2\tc1100", "chr\tx"]);
        var one = new EnemyParity.Checked("c7005", "c1100", "Hollow", 2, 6, [new("attacks lost", 2, "a000_003000 attack 10; more", true)]);
        var same = one with { Ds3Model = "c1110", Findings = [new("moves not in the port", 1, "a000_000001", false)] };
        var summary = EnemyParity.Summary([one, same], 1);
        check("enemies against DS3: a character with its rows from the map file; a FAIL line per kind of difference, none for notes",
            characters.Count == 1 && characters[0] is { Model: "c7005", Ds3: 1100, Npcs.Count: 2 } && characters[0].Npcs[1] == (110010, 900110010)
            && summary.Contains("1 of 2 characters") && summary.Contains("FAIL enemies against DS3: attacks lost on 1 characters: c1100 Hollow: 2 (a000_003000 attack 10)")
            && !EnemyParity.Summary([same], 0).Contains("FAIL") && EnemyParity.ReportLines([one, same], ["c1 x"]).Count() == 5);
    }
}
