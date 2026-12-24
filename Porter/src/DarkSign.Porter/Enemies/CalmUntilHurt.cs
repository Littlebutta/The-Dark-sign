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
    private const uint OpBool = 2, OpGetGlobal = 5, OpSelf = 11, OpEq = 21, OpLe = 23, OpTest = 24, OpCall = 25;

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
        var code = f.Instructions;
        var leave = new List<int>();
        f.Instructions[at] = JumpTo(at, code.Count);

        void Leave() { leave.Add(code.Count); code.Add(0); }
        void Global(uint to, string name) => code.Add(OpGetGlobal | to << 24 | (uint)Constant(f, HksChunk.Constant.Text(name)) << 6);
        void Number(uint to, double value) => code.Add(HksChunk.LoadK(Constant(f, HksChunk.Constant.Number(value))) | to << 24);
        void Self(string name) => code.Add(OpSelf | r << 24 | Rk(Constant(f, HksChunk.Constant.Text(name))) << 6);
        void Call(uint values, uint results) => code.Add(OpCall | r << 24 | (values + 1) << 15 | (results + 1) << 6);
        void Carries(string who, int ds3Id, uint leaveIf)
        {
            Self("HasSpecialEffectId");
            Global(r + 2, who);
            Number(r + 3, ChrEffects.SpEffectId(ds3Id));
            Call(3, 1);
            code.Add(OpTest | r << 24 | r << 15 | leaveIf << 6);
            Leave();
        }

        code.Add(first);
        code.Add(OpEq | hasTarget << 15 | r << 6);
        Leave();
        Carries("TARGET_SELF", Mark, 0);
        Carries("TARGET_ENE_0", InWater, 1);
        Carries("TARGET_ENE_0", InPlace, 1);
        Self("GetHpRate");
        Global(r + 2, "TARGET_SELF");
        Call(2, 1);
        code.Add(OpLe | Rk(Constant(f, HksChunk.Constant.Number(Healthy))) << 15 | r << 6);
        Leave();
        Global(r, "_COMMON_AddNonBattleGoal");
        code.Add((r + 1) << 24); // MOVE: the AI, the function's first value
        Number(r + 2, 1);
        Number(r + 3, -1);
        code.Add(OpBool | (r + 4) << 24);
        Call(4, 0);
        code.Add(first); // true
        code.Add(HksChunk.Return & 0x3F | r << 24 | 2 << 15);
        foreach (int i in leave)
            code[i] = JumpTo(i, code.Count);
        code.Add(first);
        code.Add(JumpTo(code.Count, at + 1));
        return true;
    }

    /// <summary>Where the function asks "has it a target, or does it search for one": <c>if target == true or IsSearchLowState()</c>.</summary>
    private static int? Ask(HksChunk.Function f)
    {
        string? Name(uint i) => HksChunk.Op(i) == OpSelf && HksChunk.C(i) - FirstConstant is >= 0 and var k && k < f.Constants.Count ? f.Constants[k].AsString : null;
        // The registers the rule uses are free there, and a constant's number has nine bits.
        if (f.Constants.Count + 16 > 0x1FF - FirstConstant || f.Instructions.FirstOrDefault(i => Name(i) == "IsSearchTarget") is var target && target == 0)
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
