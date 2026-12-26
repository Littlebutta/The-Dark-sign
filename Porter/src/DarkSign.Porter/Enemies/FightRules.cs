using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What DS3's shared fight logic (common_logic_func.lua, _COMMON_SetBattleActLogic) does about a target and Elden Ring's
/// copy of it, which the ported enemies run, does differently:
/// <list type="bullet">
/// <item>DS3's giant crabs (the mark 12043, NpcParam 227000 and 227001: the Road of Sacrifices) see you and do nothing
/// about it while you stand on dry land and they have three quarters of their health. In the water, in the places DS3's map
/// script marks (4310) or once hurt they fight. Elden Ring's copy lacks the rule, so they came for you across the whole swamp.</item>
/// <item>How far from home an enemy goes for you. DS3's turns back for as long as its row says (nonBattleActLife, mostly a
/// second, then it looks again) past maxBackhomeDist, and past backhomeDist unless you are within backhomeBattleDist (6 m
/// or 50 m on most rows). Elden Ring's goes on past backhomeDist as long as you are nearer to its home than it is, and once
/// it does turn back it runs home for ten seconds.</item>
/// <item>How long it does what it does without a target before it looks again: DS3's as long as its row says
/// (mostly a second, people five), Elden Ring's thirty. Until then it doesn't notice that it stands too far from its place, or that a mark of the
/// map's script is on it.</item>
/// <item>An enemy out of a wave, of either game, goes for you however far that is (<see cref="Maps.WaveHunt"/>).</item>
/// </list>
/// </summary>
public static class FightRules
{
    private const int Mark = 12043, InWater = 4300, InPlace = 4310;
    private const double Healthy = 0.75;
    private const string Function = "_COMMON_SetBattleActLogic", Field = "AI_EXCEL_THINK_PARAM_TYPE__";
    private const uint OpLoadK = 1, OpBool = 2, OpSelf = 11, OpEq = 21;

    /// <summary>
    /// Adds the rules where DS3 has them: before the function's first question about what an enemy with a target does.
    /// False, with nothing changed, when the function isn't the one expected.
    /// </summary>
    public static bool Patch(HksChunk logic)
    {
        if (!logic.GlobalFunctions().TryGetValue(Function, out var f) || Ask(f) is not { } at || Calm(f) is not { } life)
            return false;
        FindStep.Value(f, life, (lua, to) => lua.Ask(to, "GetExcelParam", 1, lua.G(Field + "nonBattleActLife")));
        // The instruction that starts the question becomes a jump to the rules, which end with it and jump back.
        uint first = f.Instructions[at], r = (uint)HksChunk.A(first), hasTarget = (uint)HksChunk.B(f.Instructions[at + 1]);
        var lua = new LuaCode(f);
        f.Instructions[at] = JumpTo(at, lua.Start);

        // Goes back to what it does without a fight, for so long and until a target is so near.
        void Idle(Action<uint> life, Action<uint> until)
        {
            lua.Global(r, "_COMMON_AddNonBattleGoal");
            lua.Copy(r + 1, 0);
            life(r + 2);
            until(r + 3);
            lua.Bool(r + 4, false);
            lua.Call(r, 4);
            Done();
        }
        void Fight()
        {
            lua.Global(r, "_COMMON_AddBattleGoal");
            lua.Copy(r + 1, 0);
            lua.Call(r, 1);
            Done();
        }
        void Done()
        {
            lua.Raw(first); // true
            lua.Raw(HksChunk.Return & 0x3F | r << 24 | 2 << 15);
        }
        Action<uint> Think(string name) => to => lua.Ask(to, "GetExcelParam", 1, lua.G(Field + name));

        const string ownWay = "not out of a wave", crab = "no calm crab", near = "not past its last step", fight = "it fights", eldenRing = "Elden Ring's own";
        lua.Raw(first);
        lua.IfSame(hasTarget, r, eldenRing);
        FindStep.IfHunts(lua, r, ownWay);
        Fight();
        lua.Mark(ownWay);
        foreach (var (who, ds3Id, carries) in new[] { ("TARGET_SELF", Mark, true), ("TARGET_ENE_0", InWater, false), ("TARGET_ENE_0", InPlace, false) })
        {
            lua.Ask(r, "HasSpecialEffectId", 1, lua.G(who), lua.N(ChrEffects.SpEffectId(ds3Id)));
            lua.IfIs(r, carries, crab);
        }
        lua.Ask(r, "GetHpRate", 1, lua.G("TARGET_SELF"));
        lua.IfFrom(r, Healthy, crab);
        Idle(lua.N(1), lua.N(-1));

        lua.Mark(crab);
        FindStep.IfPorted(lua, r, eldenRing);
        Think("maxBackhomeDist")(r);
        lua.Ask(r + 1, "GetMovePointEffectRange", 1);
        lua.IfLess(r, r + 1, near);
        Idle(Think("nonBattleActLife"), lua.N(-1));
        lua.Mark(near);
        Think("backhomeDist")(r);
        lua.Ask(r + 1, "GetMovePointEffectRange", 1);
        lua.IfLess(r, r + 1, fight);
        lua.Ask(r + 1, "GetDist", 1, lua.G("TARGET_ENE_0"));
        Think("backhomeBattleDist")(r + 2);
        const string far = "too far from home and from you";
        lua.IfLess(r + 1, r + 2, far);
        lua.Ask(r, "ReqPlatoonState", 0, lua.G("PLATOON_STATE_Battle"));
        lua.Mark(fight);
        Fight();
        lua.Mark(far);
        Idle(Think("nonBattleActLife"), Think("backhomeBattleDist"));

        lua.Mark(eldenRing);
        lua.Raw(first);
        lua.GoTo(at + 1);
        lua.Done(r + 6);
        return true;
    }

    /// <summary>Where the function loads how long an enemy without a target goes on as it does: <c>_COMMON_AddNonBattleGoal(ai, 30, -1, true)</c>.</summary>
    private static int? Calm(HksChunk.Function f)
    {
        for (int i = 2; i + 2 < f.Instructions.Count; i++)
            if (OnlyEldenRing.Global(f, f.Instructions[i - 2]) == "_COMMON_AddNonBattleGoal" && Load(i) == 30 && Load(i + 1) == -1
                && HksChunk.Op(f.Instructions[i + 2]) == OpBool && HksChunk.B(f.Instructions[i + 2]) == 1)
                return i;
        return null;

        double? Load(int i) => HksChunk.Op(f.Instructions[i]) == OpLoadK && HksChunk.Bx(f.Instructions[i]) < f.Constants.Count ? f.Constants[HksChunk.Bx(f.Instructions[i])].AsNumber : null;
    }

    /// <summary>Where the function asks "has it a target, or does it search for one": <c>if target == true or IsSearchLowState()</c>.</summary>
    private static int? Ask(HksChunk.Function f)
    {
        string? Name(uint i) => HksChunk.Op(i) == OpSelf && HksChunk.C(i) - FirstConstant is >= 0 and var k && k < f.Constants.Count ? f.Constants[k].AsString : null;
        // The registers the rules use are free there, and a constant's number has nine bits.
        if (!LuaCode.Fits(f, 32) || f.Instructions.FirstOrDefault(i => Name(i) == "IsSearchTarget") is var target && target == 0)
            return null;
        for (int i = 0; i + 3 < f.Instructions.Count; i++)
        {
            uint set = f.Instructions[i], test = f.Instructions[i + 1];
            int r = HksChunk.A(set);
            if (HksChunk.Op(set) == OpBool && HksChunk.B(set) == 1 && HksChunk.C(set) == 0 && HksChunk.Op(test) == OpEq && HksChunk.A(test) == 1 && HksChunk.B(test) == HksChunk.A(target)
                && HksChunk.C(test) == r && HksChunk.Op(f.Instructions[i + 2]) == OpJmp && Name(f.Instructions[i + 3]) == "IsSearchLowState")
                return i;
        }
        return null;
    }
}
