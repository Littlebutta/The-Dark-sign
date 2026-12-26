namespace DarkSign.Porter.Enemies;

/// <summary>
/// The check both games' script loader does on every function of an AI script before it takes the file (Lua 5.0's
/// luaG_checkcode; the program's message is "bad code in %s", +0x203f6b7 of Elden Ring 2.7.2). One function that fails
/// costs the whole file: for Elden Ring's shared scripts that is every enemy of both games. All 18,831 functions of DS3's
/// scripts and the 1,235 of Elden Ring's shared ones pass it, so whatever the port writes must too. From PR 610 to 695
/// eleven shared functions the port had added rules to ended with a jump and would have been refused; no build with them
/// was ever played.
/// </summary>
public static class LuaCheck
{
    private const int MaxStack = 250;
    private const int LoadBool = 2, GetUpval = 4, GetGlobal = 5, SetGlobal = 7, SetUpval = 8, Self = 11, Concat = 19, Jmp = 20, Call = 25, TailCall = 26, Return = 27,
        ForLoop = 28, TForLoop = 29, TForPrep = 30, SetListO = 32, Closure = 34;
    // Which operands are registers (B) or registers and constants (B, C), which name a constant, and which are followed by a jump.
    private static readonly HashSet<int> RegisterB = [0, 3, 6, Self, 17, 18, Concat, 24], ValueB = [9, 12, 13, 14, 15, 16, 21, 22, 23], ValueC = [6, 9, Self, 12, 13, 14, 15, 16, 21, 22, 23],
        ConstantBx = [1, GetGlobal, SetGlobal], Tests = [21, 22, 23, 24, TForLoop];

    /// <summary>The functions of a script the game refuses, each with the reason; empty when it takes the file.</summary>
    public static IEnumerable<string> Refused(HksChunk script)
    {
        var names = script.GlobalFunctions().GroupBy(f => f.Value).ToDictionary(g => g.Key, g => g.First().Key);
        foreach (var f in script.Main.All())
            if (Refusal(f) is { } why)
                yield return $"{(f == script.Main ? "the main part" : names.GetValueOrDefault(f, "a goal's function"))}: {why}";
    }

    /// <summary>Why the game refuses the function, or null.</summary>
    public static string? Refusal(HksChunk.Function f)
    {
        var code = f.Instructions;
        int count = code.Count, stack = f.Fixed[7];
        if (stack > MaxStack)
            return $"it wants {stack} registers";
        if (count == 0 || HksChunk.Op(code[^1]) != Return)
            return "it doesn't end with a return";
        for (int at = 0; at < count; at++)
            if (Bad(at) is { } why)
                return $"{why} (instruction {at}, operation {HksChunk.Op(code[at])}, {stack} registers)";
        return null;

        bool Register(int r) => r < stack;
        bool Value(int r) => r < stack || (r >= MaxStack && r - MaxStack < f.Constants.Count);
        // An open call's values go to the next instruction, which must take them.
        bool Taken(int at) => at < count && HksChunk.Op(code[at]) switch { Call or TailCall or Return => HksChunk.B(code[at]) == 0, SetListO => true, _ => false };
        bool Binds(int at, HksChunk.Function inner) =>
            at + inner.Fixed[4] < count && Enumerable.Range(at + 1, inner.Fixed[4]).All(i => HksChunk.Op(code[i]) is 0 or GetUpval);

        string? Bad(int at)
        {
            uint i = code[at];
            int op = HksChunk.Op(i), a = HksChunk.A(i), b = HksChunk.B(i), c = HksChunk.C(i), bx = HksChunk.Bx(i);
            if (op > Closure)
                return "no such operation";
            if (!Register(a) || (RegisterB.Contains(op) && !Register(b)) || (ValueB.Contains(op) && !Value(b)) || (ValueC.Contains(op) && !Value(c)) || (op == Self && !Register(a + 1)))
                return "a register it has no room for, or a constant it doesn't have";
            if (ConstantBx.Contains(op) && (bx >= f.Constants.Count || (op != 1 && f.Constants[bx].AsString is null)))
                return "a constant it doesn't have";
            if (Tests.Contains(op) && (at + 2 >= count || HksChunk.Op(code[at + 1]) != Jmp))
                return "a question without a jump after it";
            return op switch
            {
                LoadBool when c != 0 && at + 2 >= count => "it goes on past its end",
                GetUpval or SetUpval when b >= f.Fixed[4] => "a value of its surroundings it doesn't have",
                Concat when b >= c => "nothing to join",
                Jmp or ForLoop or TForPrep when PathActs.Target(at, i) is var to && (to < 0 || to >= count) => "a jump out of the function",
                ForLoop when !Register(a + 2) => "a loop it has no room for",
                Call or TailCall when b != 0 && !Register(a + b - 1) => "a call it has no room for",
                Call or TailCall when c == 0 && !Taken(at + 1) => "a call whose results nobody takes",
                Call or TailCall when c > 1 && !Register(a + c - 2) => "a call whose results it has no room for",
                Return when b > 1 && !Register(a + b - 2) => "results it doesn't have",
                Closure when bx >= f.Functions.Count || !Binds(at, f.Functions[bx]) => "a function inside it that isn't there or isn't bound",
                _ => null,
            };
        }
    }
}
