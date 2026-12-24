using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3's giant crabs (the mark 12043, NpcParam 227000 and 227001: the Road of Sacrifices) see you and do nothing about it
/// while you stand on dry land and they have three quarters of their health: DS3's shared fight logic
/// (common_logic_func.lua, _COMMON_SetBattleActLogic) sends them back to what they do without a fight. In the water, in the
/// places DS3's map script marks (4310) or once hurt they fight. Elden Ring's copy of that function, which the ported
/// enemies run, is the same around it but lacks the rule, so the crabs came for you across the whole swamp.
/// </summary>
public static class CalmUntilHurt
{
    private const int Mark = 12043, InWater = 4300, InPlace = 4310;
    private const double Healthy = 0.75;
    private const string Function = "_COMMON_SetBattleActLogic";
    private const uint OpBool = 2, OpSelf = 11, OpEq = 21;

    /// <summary>
    /// Adds the rule where DS3 has it: before the function's first question about what an enemy with a target does.
    /// False, with nothing changed, when the function isn't the one expected.
    /// </summary>
    public static bool Patch(HksChunk logic)
    {
        if (!logic.GlobalFunctions().TryGetValue(Function, out var f) || Ask(f) is not { } at)
            return false;
        // The instruction that starts the question becomes a jump to the rule, which ends with it and jumps back.
        uint first = f.Instructions[at], r = (uint)HksChunk.A(first), hasTarget = (uint)HksChunk.B(f.Instructions[at + 1]);
        var lua = new LuaCode(f);
        f.Instructions[at] = JumpTo(at, lua.Start);
        const string fight = "it fights";
        lua.Raw(first);
        lua.IfSame(hasTarget, r, fight);
        foreach (var (who, ds3Id, carries) in new[] { ("TARGET_SELF", Mark, true), ("TARGET_ENE_0", InWater, false), ("TARGET_ENE_0", InPlace, false) })
        {
            lua.Ask(r, "HasSpecialEffectId", 1, lua.G(who), lua.N(ChrEffects.SpEffectId(ds3Id)));
            lua.IfIs(r, carries, fight);
        }
        lua.Ask(r, "GetHpRate", 1, lua.G("TARGET_SELF"));
        lua.IfFrom(r, Healthy, fight);
        lua.Global(r, "_COMMON_AddNonBattleGoal");
        lua.Copy(r + 1, 0);
        lua.Number(r + 2, 1);
        lua.Number(r + 3, -1);
        lua.Bool(r + 4, false);
        lua.Call(r, 4);
        lua.Raw(first); // true
        lua.Raw(HksChunk.Return & 0x3F | r << 24 | 2 << 15);
        lua.Mark(fight);
        lua.Raw(first);
        lua.GoTo(at + 1);
        lua.Done(r + 5);
        return true;
    }

    /// <summary>Where the function asks "has it a target, or does it search for one": <c>if target == true or IsSearchLowState()</c>.</summary>
    private static int? Ask(HksChunk.Function f)
    {
        string? Name(uint i) => HksChunk.Op(i) == OpSelf && HksChunk.C(i) - FirstConstant is >= 0 and var k && k < f.Constants.Count ? f.Constants[k].AsString : null;
        // The registers the rule uses are free there, and a constant's number has nine bits.
        if (!LuaCode.Fits(f, 16) || f.Instructions.FirstOrDefault(i => Name(i) == "IsSearchTarget") is var target && target == 0)
            return null;
        for (int i = 0; i + 3 < f.Instructions.Count; i++)
        {
            uint set = f.Instructions[i], test = f.Instructions[i + 1];
            int r = HksChunk.A(set);
            if (HksChunk.Op(set) == OpBool && HksChunk.B(set) == 1 && HksChunk.C(set) == 0 && HksChunk.Op(test) == OpEq && HksChunk.A(test) == 1 && HksChunk.B(test) == HksChunk.A(target)
                && HksChunk.C(test) == r && HksChunk.Op(f.Instructions[i + 2]) == OpJmp && Name(f.Instructions[i + 3]) == "IsSearchLowState" && f.Fixed[7] > r + 4)
                return i;
        }
        return null;
    }
}
