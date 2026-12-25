using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What only Elden Ring's shared scripts do, and a ported enemy passes over:
/// <list type="bullet">
/// <item>Two interruptions its program raises when you stand above an enemy, close and steep, where it has no way to
/// (+0xbec3f0 of 2.7.2). INTERUPT_FindUnfavorableFailedPoint (COMMON_Interrupt): it runs to a spot where you can't see it
/// and waits there. INTERUPT_UnfavorableAttack (TopGoal_Interupt), when it is hit there: it charges for fifteen seconds.
/// DS3's enemies know neither: they stay where their way ends and wait, walk about or go home (<see cref="PathActs"/>).</item>
/// <item>Orders from the map's script. Elden Ring's most common logic (common10000_Logic) answers 100 and 110 by walking or
/// running home and 80 with a gesture before the enemy's own scripts see them. DS3's leaves them all to the enemy's own:
/// the four Devout of the Deep 3500204..3500258 and the Tree Woman 4500350 get a 100 for the first seconds of their fight,
/// and turned round and went home.</item>
/// </list>
/// </summary>
public static class OnlyEldenRing
{
    public const string TopLeaf = "top_goal.lua", CommonLogicLeaf = "010000_logic.lua";
    private const string Own = "Elden Ring's own";
    private const int OpGetGlobal = 5, OpSelf = 11, OpTest = 24, OpCall = 25;

    public static bool PatchLogic(HksChunk logic) => PassInterrupt(logic, "COMMON_Interrupt", "INTERUPT_FindUnfavorableFailedPoint");
    public static bool PatchTop(HksChunk top) => PassInterrupt(top, "TopGoal_Interupt", "INTERUPT_UnfavorableAttack");

    /// <summary>From the logic's first question about an order straight to what it does without one (COMMON_EasySetup3).</summary>
    public static bool PatchOrders(HksChunk common)
    {
        if (!common.GlobalFunctions().TryGetValue("common10000_Logic", out var f))
            return false;
        int order = f.Instructions.FindIndex(i => Method(f, i) == "GetEventRequest"), without = f.Instructions.FindLastIndex(i => Global(f, i) == "COMMON_EasySetup3");
        return order >= 0 && without > order && PassOver(f, order, without);
    }

    /// <summary>Past <c>if ai:IsInterupt(that) then ... end</c>.</summary>
    private static bool PassInterrupt(HksChunk chunk, string function, string interrupt)
    {
        if (!chunk.GlobalFunctions().TryGetValue(function, out var f))
            return false;
        for (int i = 0; i + 4 < f.Instructions.Count; i++)
            if (Method(f, f.Instructions[i]) == "IsInterupt" && Global(f, f.Instructions[i + 1]) == interrupt && HksChunk.Op(f.Instructions[i + 2]) == OpCall
                && HksChunk.Op(f.Instructions[i + 3]) == OpTest && HksChunk.Op(f.Instructions[i + 4]) == OpJmp)
                return PassOver(f, i, Target(i + 4, f.Instructions[i + 4]));
        return false;
    }

    /// <summary>Sends a ported enemy from the question at <paramref name="from"/> (<c>ai:Method(</c>) on to <paramref name="to"/>.</summary>
    private static bool PassOver(HksChunk.Function f, int from, int to)
    {
        if (!LuaCode.Fits(f, 4))
            return false;
        uint ask = f.Instructions[from], r = (uint)HksChunk.A(ask);
        var lua = new LuaCode(f);
        f.Instructions[from] = JumpTo(from, lua.Start);
        FindStep.IfPorted(lua, r, Own);
        lua.GoTo(to);
        lua.Mark(Own);
        lua.Raw(ask);
        lua.GoTo(from + 1);
        lua.Done(r + 3);
        return true;
    }

    internal static string? Method(HksChunk.Function f, uint i) =>
        HksChunk.Op(i) == OpSelf && HksChunk.B(i) == 0 && HksChunk.C(i) - FirstConstant is >= 0 and var k && k < f.Constants.Count ? f.Constants[k].AsString : null;

    internal static string? Global(HksChunk.Function f, uint i) => HksChunk.Op(i) == OpGetGlobal && HksChunk.Bx(i) < f.Constants.Count ? f.Constants[HksChunk.Bx(i)].AsString : null;
}
