using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// When an enemy's reaction counts as one. A goal's Interrupt function answers whether it did something about what happened
/// (it was hit, you drink, you shoot). DS3 also counts it when the function changed the goal's plan and said no: its
/// shared InterruptTableGoal_Common (table_ai_common.lua) asks goal:IsInterruptSubGoalChanged() after it, and its program
/// does the same for goals without a table. Elden Ring's function lost the question (its program still answers it,
/// +0x313760 of 2.7.2), and after a "no" the program doesn't begin the new plan at once (+0x31a4e9) and asks the goals above
/// too, which may plan something else. 38 of DS3's fighting scripts change their plan and say no.
/// </summary>
public static class Reactions
{
    public const string Leaf = "table_ai_common.lua";
    private const string Function = "InterruptTableGoal_Common", Asks = "Interrupt", No = "unchanged";
    private const uint Goal = 1, OpBool = 2, OpGetTable = 6, OpTest = 24, OpCall = 25, OpReturn = 27;

    /// <summary>Adds DS3's question for ported enemies. False, with nothing changed, when the function isn't the one expected.</summary>
    public static bool Patch(HksChunk tables)
    {
        if (!tables.GlobalFunctions().TryGetValue(Function, out var f) || Answer(f) is not { } at)
            return false;
        // if the goal's own function says no: jump to the return with "false", which now goes past the question.
        int returns = Target(at, f.Instructions[at]);
        uint result = (uint)HksChunk.A(f.Instructions[returns]), r = (uint)HksChunk.A(f.Instructions[at - 1]);
        var lua = new LuaCode(f);
        f.Instructions[at] = JumpTo(at, lua.Start);
        FindStep.IfPorted(lua, r, No);
        new LuaCode(f, Goal).Ask(r, "IsInterruptSubGoalChanged", 1);
        lua.IfIs(r, true, No);
        lua.Bool(result, true);
        lua.Mark(No);
        lua.GoTo(returns);
        lua.Done(r + 4);
        return true;
    }

    /// <summary>
    /// The jump taken when the goal's function answers no: <c>if table.Interrupt(table, ai, goal) then result = true end return result</c>.
    /// </summary>
    private static int? Answer(HksChunk.Function f)
    {
        int call = f.Instructions.FindLastIndex(i => HksChunk.Op(i) == OpCall);
        if (call < 0 || call + 4 >= f.Instructions.Count || !LuaCode.Fits(f, 4) || !f.Instructions.Take(call).Any(Interrupt))
            return null;
        uint test = f.Instructions[call + 1], jump = f.Instructions[call + 2], yes = f.Instructions[call + 3], end = f.Instructions[call + 4];
        return HksChunk.Op(test) == OpTest && HksChunk.A(test) == HksChunk.A(f.Instructions[call]) && HksChunk.Op(jump) == OpJmp && Target(call + 2, jump) == call + 4
            && HksChunk.Op(yes) == OpBool && HksChunk.B(yes) == 1 && HksChunk.Op(end) == OpReturn && HksChunk.A(end) == HksChunk.A(yes) ? call + 2 : null;

        bool Interrupt(uint i) => HksChunk.Op(i) == OpGetTable && HksChunk.C(i) - FirstConstant is >= 0 and var k && k < f.Constants.Count && f.Constants[k].AsString == Asks;
    }
}
