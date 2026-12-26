using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// Writes Lua 5.0 instructions onto the end of a function of an AI script, for the rules the port adds to Elden Ring's
/// shared scripts (<see cref="FightRules"/>, <see cref="FindStep"/>, <see cref="OnlyEldenRing"/>). A rule starts where a jump leads to
/// <see cref="Start"/>. Its questions are written as "go on if", each with the label to go to otherwise; labels are set with
/// <see cref="Mark"/> and the jumps are filled in by <see cref="Done"/>. The register <paramref name="ai"/> holds the AI
/// object every method is called on: the function's first value (0) in all of the shared logic's functions, the second in a goal's.
/// </summary>
internal sealed class LuaCode(HksChunk.Function f, uint ai = 0)
{
    private const uint OpBool = 2, OpGetGlobal = 5, OpSelf = 11, OpSub = 13, OpEq = 21, OpLt = 22, OpLe = 23, OpTest = 24, OpCall = 25;
    private readonly List<(int At, string Label)> _jumps = [];
    private readonly Dictionary<string, int> _labels = [];

    /// <summary>The number of the next instruction.</summary>
    public int Start { get; } = f.Instructions.Count;

    public void Raw(uint instruction) => f.Instructions.Add(instruction);

    public void Mark(string label) => _labels[label] = f.Instructions.Count;

    public void Go(string label)
    {
        _jumps.Add((f.Instructions.Count, label));
        Raw(0);
    }

    /// <summary>Jumps to an instruction the function already had.</summary>
    public void GoTo(int instruction) => Raw(JumpTo(f.Instructions.Count, instruction));

    public void Global(uint to, string name) => Raw(OpGetGlobal | to << 24 | (uint)Constant(f, HksChunk.Constant.Text(name)) << 6);
    public void Number(uint to, double value) => Raw(HksChunk.LoadK(Constant(f, HksChunk.Constant.Number(value))) | to << 24);
    public void Bool(uint to, bool value) => Raw(OpBool | to << 24 | (value ? 1u : 0) << 15);
    public void Copy(uint to, uint from) => Raw(to << 24 | from << 15);
    public void Less(uint register, double value) => Raw(OpSub | register << 24 | register << 15 | Number(value) << 6);

    /// <summary>Calls the function in <paramref name="at"/> with the values in the registers after it, or its result count.</summary>
    public void Call(uint at, uint values, uint results = 0) => Raw(OpCall | at << 24 | (values + 1) << 15 | (results + 1) << 6);

    /// <summary>Asks the AI: <paramref name="to"/> = ai:<paramref name="method"/>(the values <paramref name="fill"/> puts from to + 2 on).</summary>
    public void Ask(uint to, string method, uint results, params Action<uint>[] fill)
    {
        Raw(OpSelf | to << 24 | ai << 15 | Rk(Constant(f, HksChunk.Constant.Text(method))) << 6);
        for (uint i = 0; i < fill.Length; i++)
            fill[i](to + 2 + i);
        Call(to, (uint)fill.Length + 1, results);
    }

    /// <summary>The values <see cref="Ask"/> passes on.</summary>
    public Action<uint> G(string name) => to => Global(to, name);
    public Action<uint> N(double value) => to => Number(to, value);
    public Action<uint> B(bool value) => to => Bool(to, value);

    /// <summary>Goes on if the register is this number.</summary>
    public void If(uint register, double value, string otherwise) => Question(OpEq | Number(value) << 15 | register << 6, otherwise);

    /// <summary>Goes on if both registers hold the same.</summary>
    public void IfSame(uint a, uint b, string otherwise) => Question(OpEq | a << 15 | b << 6, otherwise);

    /// <summary>Goes on if the first register holds less than the second.</summary>
    public void IfLess(uint a, uint b, string otherwise) => Question(OpLt | a << 15 | b << 6, otherwise);

    /// <summary>Goes on if the register is at least (more than, for <paramref name="more"/>) this number.</summary>
    public void IfFrom(uint register, double value, string otherwise, bool more = false) =>
        Question((more ? OpLt : OpLe) | Number(value) << 15 | register << 6, otherwise);

    /// <summary>Goes on if the register is true (false).</summary>
    public void IfIs(uint register, bool value, string otherwise) => Question(OpTest | register << 24 | register << 15 | (value ? 0u : 1) << 6, otherwise);

    private void Question(uint test, string otherwise)
    {
        Raw(test);
        Go(otherwise);
    }

    private uint Number(double value) => Rk(Constant(f, HksChunk.Constant.Number(value)));

    /// <summary>Fills in the jumps, gives the function room for <paramref name="registers"/> registers and ends it as the loader wants.</summary>
    public void Done(uint registers)
    {
        foreach (var (at, label) in _jumps)
            f.Instructions[at] = JumpTo(at, _labels[label]);
        f.Fixed[7] = (byte)Math.Max(f.Fixed[7], registers); // maxstacksize
        // Lua's loader refuses a function that doesn't end with a return, and with it the whole file, also where the end is
        // never reached ("bad code in %s", luaG_checkcode; both games have it, see LuaCheck).
        if (f.Instructions[^1] != HksChunk.Return)
            Raw(HksChunk.Return);
    }

    /// <summary>Whether there is room for this many more constants: a question's constant has nine bits, 250 of them registers.</summary>
    public static bool Fits(HksChunk.Function f, int constants) => f.Constants.Count + constants <= 0x1FF - FirstConstant;
}
