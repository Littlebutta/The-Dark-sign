using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What a ported enemy does without a fight where Elden Ring's shared idle script (NonBattleAct_Activate, _Common and
/// _Interupt) does something else than DS3's. The two were run side by side over groups, routes, distances and
/// dead ends (2026-12-25); these were the differences:
/// <list type="bullet">
/// <item><b>Leaving a marching group:</b> DS3's mark 5002, put on by a map's script, takes a member out of its group. It
/// then does what its own row and route say. Elden Ring's script has the groups and their orders but not the question, so in the
/// Undead Settlement's procession (an Evangelist, villagers and two dogs behind an unseen leader) the dogs the map's script
/// sends running ahead on routes of their own (13105340) kept walking in line, and the procession never broke up where it
/// ends (13105290). The row keeps its number (<see cref="ScriptMarks"/>).</item>
/// <item><b>Keeping its place in the group:</b> a DS3 member who has fallen a metre behind walks until he is within 0.1 m of his
/// place, and faces it while he stands. Elden Ring's stop at 1 m, where they started from, so they walked and stood by turns.</item>
/// <item><b>A place it can't get to:</b> when a way ends short (a place in the group beside a wall, a route's point off the
/// floor), DS3's leader takes no notice and its members set out for their place again. Elden Ring's stand there for a while,
/// or walk about, and with the leader the whole group. One without a group makes the place where the way ended its home in
/// DS3 and stands or walks about there until it is loaded anew; Elden Ring's forgets it and tries the same way again.</item>
/// <item><b>Wandering:</b> enemies that walk about near their spot (move type 6) turn back 5 m from it in DS3, 12 m in Elden
/// Ring; and one that stands goes back to its spot from 5 m away, not 2 m.</item>
/// </list>
/// </summary>
public static class IdleActs
{
    public const string Leaf = "non_battle_act.lua";
    private const int LeftGroup = 5002;
    private const double Place = 0.1, FromHome = 5, FromHomeEr = 2, WanderEr = 12;
    private const string Own = "Elden Ring's own";
    private const uint OpMove = 0, OpLoadK = 1, OpSelf = 11, OpLe = 23, OpCall = 25;

    /// <summary>Whether every place was found; nothing is changed otherwise.</summary>
    public static bool Patch(HksChunk idle)
    {
        var functions = idle.GlobalFunctions();
        if (!functions.TryGetValue("NonBattleAct_Activate", out var starts) || !functions.TryGetValue("NonBattleAct_Common", out var alone)
            || !functions.TryGetValue("NonBattleAct_Interupt", out var ends) || !LuaCode.Fits(starts, 8) || !LuaCode.Fits(alone, 5) || !LuaCode.Fits(ends, 6))
            return false;

        // The first question about a group, and what is done without one.
        int group = Next(starts, 0, i => OnlyEldenRing.Method(starts, i) == "IsValidPlatoon"),
            without = starts.Instructions.FindLastIndex(i => OnlyEldenRing.Global(starts, i) == "NonBattleAct_Common");
        // The order to march: stands facing itself (GOAL_COMMON_Stay, TARGET_SELF), or walks to within so far of its place.
        int march = Next(starts, group, i => OnlyEldenRing.Global(starts, i) == "PLAN_PLATOON_COMMAND__MOVE"),
            faces = Next(starts, Next(starts, march, i => OnlyEldenRing.Global(starts, i) == "GOAL_COMMON_Stay"), i => OnlyEldenRing.Global(starts, i) == "TARGET_SELF"),
            near = Next(starts, Next(starts, faces, i => OnlyEldenRing.Global(starts, i) == "AI_DIR_TYPE_CENTER"), i => HksChunk.Op(i) == OpMove);
        // How far from home: a wanderer's, and that of one who stands (after the last question about the distance).
        int wander = Next(alone, 0, i => HksChunk.Op(i) == OpLe && HksChunk.B(i) >= FirstConstant && alone.Constants[HksChunk.B(i) - FirstConstant].AsNumber == WanderEr),
            distance = alone.Instructions.FindLastIndex(i => OnlyEldenRing.Method(alone, i) == "GetMovePointEffectRange"),
            stands = Next(alone, distance, i => HksChunk.Op(i) == OpLoadK && alone.Constants[HksChunk.Bx(i)].AsNumber == FromHomeEr);
        // if ai:IsInterupt(a way that ended short) then (stand or walk about from now on) goal:ClearSubGoal() ai:Replaning() return true end
        // and where the first script forgets that it did: ai:SetStringIndexedNumber(that note, 0).
        int forgets = Next(starts, 0, i => OnlyEldenRing.Method(starts, i) == "SetStringIndexedNumber");
        int ended = Next(ends, 0, i => OnlyEldenRing.Global(ends, i) == "INTERUPT_MovedEnd_OnFailedPath") + 3,
            again = Next(ends, Next(ends, ended, i => OnlyEldenRing.Method(ends, i) == "SetNonBattleWalkAroundMode"),
                i => HksChunk.Op(i) == OpSelf && HksChunk.C(i) >= FirstConstant && ends.Constants[HksChunk.C(i) - FirstConstant].AsString == "ClearSubGoal");
        if (new[] { group, march, faces, near, wander, distance, stands }.Any(i => i < 0) || without < near || HksChunk.Op(alone.Instructions[wander + 1]) != OpJmp
            || ended < 3 || again < 0 || forgets < 0 || HksChunk.Op(starts.Instructions[forgets + 3]) != OpCall || HksChunk.Op(ends.Instructions[ended]) != OpJmp || OnlyEldenRing.Method(ends, ends.Instructions[ended + 1]) is null)
            return false;

        PassOver(starts, group, without, (lua, r) =>
        {
            lua.Ask(r, "HasSpecialEffectId", 1, lua.G("TARGET_SELF"), lua.N(LeftGroup));
            lua.IfIs(r, true, Own);
        });
        PassOver(ends, ended + 1, Target(ended, ends.Instructions[ended]), (lua, r) =>
        {
            lua.Ask(r, "IsValidPlatoon", 1);
            lua.IfIs(r, true, Own);
            lua.Ask(r, "IsPlatoonLeader", 1);
            lua.IfIs(r, false, "leads");
            lua.GoTo(again);
            lua.Mark("leads");
        });
        PassOver(starts, forgets, forgets + 4, (_, _) => { });
        Settles(ends, again);
        FindStep.Value(starts, faces, (lua, to) => lua.Global(to, "TARGET_TEAM_FORMATION"));
        FindStep.Value(starts, near, (lua, to) => lua.Number(to, Place));
        Wander(alone, wander);
        FindStep.Value(alone, stands, (lua, to) => lua.Number(to, FromHome));
        return true;
    }

    /// <summary>Before it plans anew: where a ported enemy's way ended is its home from now on.</summary>
    private static void Settles(HksChunk.Function f, int again)
    {
        uint clear = f.Instructions[again], r = (uint)HksChunk.A(clear);
        var lua = new LuaCode(f);
        f.Instructions[again] = JumpTo(again, lua.Start);
        FindStep.IfPorted(lua, r, Own);
        lua.Ask(r, "ResetInitialPosition", 0);
        lua.Mark(Own);
        lua.Raw(clear);
        lua.GoTo(again + 1);
        lua.Done(r + 4);
    }

    private static int Next(HksChunk.Function f, int from, Predicate<uint> what) => from < 0 ? -1 : f.Instructions.FindIndex(from, what);

    /// <summary>From a question (<c>ai:Method(</c>) on to another place, for a ported enemy <paramref name="when"/> says yes to.</summary>
    private static void PassOver(HksChunk.Function f, int from, int to, Action<LuaCode, uint> when)
    {
        uint ask = f.Instructions[from], r = (uint)HksChunk.A(ask);
        var lua = new LuaCode(f);
        f.Instructions[from] = JumpTo(from, lua.Start);
        FindStep.IfPorted(lua, r, Own);
        when(lua, r);
        lua.GoTo(to);
        lua.Mark(Own);
        lua.Raw(ask);
        lua.GoTo(from + 1);
        lua.Done(r + 4);
    }

    /// <summary><c>if 12 &lt;= distance then goes home else wanders</c>, which a ported enemy asks as <c>5 &lt; distance</c>.</summary>
    private static void Wander(HksChunk.Function f, int at)
    {
        uint ask = f.Instructions[at], distance = (uint)HksChunk.C(ask);
        int wanders = Target(at + 1, f.Instructions[at + 1]);
        var lua = new LuaCode(f);
        f.Instructions[at] = JumpTo(at, lua.Start);
        FindStep.IfPorted(lua, distance + 1, Own);
        lua.IfFrom(distance, FromHome, "wanders", more: true);
        lua.GoTo(at + 2);
        lua.Mark(Own);
        lua.Raw(ask);
        lua.Go("wanders");
        lua.GoTo(at + 2);
        lua.Mark("wanders");
        lua.GoTo(wanders);
        lua.Done(distance + 5);
    }
}
