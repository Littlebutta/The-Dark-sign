using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What a DS3 enemy does once it sees you but you are still farther away than it starts to fight (BattleStartDist shorter
/// than eye_dist: 662 of the 2,535 enemies DS3 places). DS3 calls that state FIND, and its shared logic
/// (common_logic_func.lua, _COMMON_AddBattleGoal) acts by the think row's goalAction_ToFind: 1 and 4 stand and look at
/// you, 2 walk up to you (333 of the 662), 3 run up to you (the skeletons of the Catacombs from 40 m away, though they
/// fight from 15), 5 back away when you are close, 0 carry on as before.
/// <para>
/// Elden Ring's program still has the state (AI_TARGET_STATE__AWARE, 2), but its copy of the function asks for every state
/// except that one, so an enemy that saw you carried on as if it hadn't. The step goes where the function has run out of
/// questions. Elden Ring's own enemies must not take it (951 of its 2,215 think rows see farther than they fight), so a
/// ported row's action is written as <see cref="Own"/> and more, into the field for Elden Ring's higher search level that
/// already held it; the function that acts on that level is taught to read it as the number it was.
/// </para>
/// <para>
/// What DS3's enemies do about a noise or a target they only remember goes by the same numbers (goalAction_ToCaution,
/// _ToCautionImportant, _ToDisappear). Elden Ring's function has the numbers too, but walks to within 1.2 m where DS3's
/// walks to 1 m and then stands looking, stands still while the noise is being forgotten, and for "nothing" also makes
/// the enemy neglect its target, so that 153 of DS3's patrolling enemies walked on without turning to what they had heard.
/// A ported enemy does DS3's in all of these.
/// </para>
/// <para>An enemy out of a wave, of either game, fights at once (<see cref="Maps.WaveHunt"/>).</para>
/// </summary>
public static class FindStep
{
    /// <summary>Elden Ring's own actions end at 99, and its program compares the field with 14 only.</summary>
    public const int Own = 100;
    private const string Fight = "_COMMON_AddBattleGoal", Search = "_COMMON_AddCautionAndFindGoal", Idle = "_COMMON_AddNonBattleGoal";
    private const string Think = "AI_EXCEL_THINK_PARAM_TYPE__goalAction_", Field = Think + "ToSearchLv2";
    private const int OpLoadK = 1, OpGetGlobal = 5, OpSelf = 11, OpCall = 25;

    /// <summary>DS3's goalAction_ToFind as <see cref="Patch"/>'s functions read it.</summary>
    public static int Of(int ds3) => Own + ds3;

    /// <summary>Adds the step. False, with nothing changed, when the two functions aren't the ones expected.</summary>
    public static bool Patch(HksChunk logic)
    {
        var functions = logic.GlobalFunctions();
        if (!functions.TryGetValue(Fight, out var fight) || !functions.TryGetValue(Search, out var search) || LastCall(fight) is not { } last || Read(search) is not { } read)
            return false;
        Find(fight, last);
        Unmark(search, read);
        Notice(search);
        return true;
    }

    /// <summary>Goes on in a script if the enemy is a ported one; its action (<see cref="Of"/>) is then in the register.</summary>
    internal static void IfPorted(LuaCode lua, uint register, string otherwise)
    {
        lua.Ask(register, "GetExcelParam", 1, lua.G(Field));
        lua.IfFrom(register, Own, otherwise);
    }

    /// <summary>Goes on in a script if the enemy came with a wave (<see cref="Maps.WaveHunt"/>), of either game's.</summary>
    internal static void IfHunts(LuaCode lua, uint register, string otherwise)
    {
        lua.Ask(register, "HasSpecialEffectId", 1, lua.G("TARGET_SELF"), lua.N(Maps.WaveHunt.Effect));
        lua.IfIs(register, true, otherwise);
    }

    /// <summary>Another value for a ported enemy where an instruction loads one; the registers after it must be free there.</summary>
    internal static void Value(HksChunk.Function f, int at, Action<LuaCode, uint> ported)
    {
        const string own = "Elden Ring's own";
        uint load = f.Instructions[at], to = (uint)HksChunk.A(load);
        var lua = new LuaCode(f);
        f.Instructions[at] = JumpTo(at, lua.Start);
        IfPorted(lua, to + 1, own);
        ported(lua, to);
        lua.GoTo(at + 1);
        lua.Mark(own);
        lua.Raw(load);
        lua.GoTo(at + 1);
        lua.Done(to + 5);
    }

    private static void Find(HksChunk.Function f, int last)
    {
        uint first = f.Instructions[last], action = (uint)HksChunk.A(first);
        var lua = new LuaCode(f);
        f.Instructions[last] = JumpTo(last, lua.Start);
        const string leave = "carries on", ownWay = "not out of a wave", end = "end";

        lua.Ask(action, "GetCurrTargetState", 1);
        lua.Global(action + 1, "AI_TARGET_STATE__AWARE");
        lua.IfSame(action, action + 1, leave);
        IfHunts(lua, action, ownWay);
        lua.Ask(action, "AddTopGoal", 0, to => lua.Ask(to, "GetExcelParam", 1, lua.G("AI_EXCEL_THINK_PARAM_TYPE__battleGoalID")), lua.N(-1));
        lua.Go(end);
        lua.Mark(ownWay);
        IfPorted(lua, action, leave);
        lua.Ask(action + 1, "ReqPlatoonState", 0, lua.G("PLATOON_STATE_Find"));
        Acts(lua, action, Own, end);
        lua.Mark(end);
        lua.Raw(HksChunk.Return);
        lua.Mark(leave);
        lua.Raw(first);
        lua.GoTo(last + 1);
        lua.Done(action + 10);
    }

    /// <summary>
    /// Before anything the function does: what a ported enemy does about a target it remembers (the function's second value
    /// is 0) or a noise (1). None of them searches (3 and 4), DS3 has no such state.
    /// </summary>
    private static void Notice(HksChunk.Function f)
    {
        const uint state = 1, action = 2;
        uint first = f.Instructions[0];
        var lua = new LuaCode(f);
        f.Instructions[0] = JumpTo(0, lua.Start);
        const string own = "Elden Ring's own", heard = "not a memory", quiet = "an ordinary noise", acts = "acts", end = "end";

        void Read(string name) => lua.Ask(action, "GetExcelParam", 1, lua.G(Think + name));
        IfPorted(lua, action, own);
        lua.If(state, 0, heard);
        Read("ToDisappear");
        lua.Go(acts);
        lua.Mark(heard);
        lua.If(state, 1, own);
        lua.Ask(action, "GetLatestSoundTargetRank", 1);
        lua.Global(action + 1, "AI_SOUND_RANK__IMPORTANT");
        lua.IfSame(action, action + 1, quiet);
        Read("ToCautionImportant");
        lua.Go(acts);
        lua.Mark(quiet);
        Read("ToCaution");
        lua.Mark(acts);
        Acts(lua, action, 0, end);
        lua.Mark(end);
        lua.Raw(HksChunk.Return);
        lua.Mark(own);
        lua.Raw(first);
        lua.GoTo(1);
        lua.Done(action + 10);
    }

    /// <summary>DS3's actions by the number in a register, counted from <paramref name="from"/>; they end at the label, the last one just before it.</summary>
    private static void Acts(LuaCode lua, uint action, int from, string end)
    {
        const string stay = "stands and looks", idle = "does nothing about it", away = "backs away", near = "backs away in a hurry";
        uint r = action + 1;
        void Walk(bool walk)
        {
            lua.Ask(r, "GetDist", 1, lua.G("TARGET_ENE_0"));
            lua.IfFrom(r, 1.5, stay, more: true);
            lua.Ask(r, "AddTopGoal", 0, lua.G("GOAL_COMMON_MoveToSomewhere"), lua.N(-1), lua.G("TARGET_ENE_0"), lua.G("AI_DIR_TYPE_CENTER"), lua.N(1), lua.G("TARGET_SELF"), lua.B(walk));
            lua.Go(end);
        }
        void Leave(string looksAt, bool walk)
        {
            lua.Ask(r, "AddTopGoal", 0, lua.G("GOAL_COMMON_LeaveTarget"), lua.N(-1), lua.G("TARGET_ENE_0"), lua.N(1), lua.G(looksAt), lua.B(walk), lua.N(-1));
            lua.Go(end);
        }
        lua.If(action, from + 2, "not 2");
        Walk(true);
        lua.Mark("not 2");
        lua.If(action, from + 3, "not 3");
        Walk(false);
        lua.Mark("not 3");
        lua.If(action, from + 5, "not 5");
        lua.Ask(r, "GetDist", 1, lua.G("TARGET_ENE_0"));
        lua.IfFrom(r, 1, away);
        lua.Go(stay);
        lua.Mark(away);
        lua.IfFrom(r, 0.5, near);
        Leave("TARGET_ENE_0", true);
        lua.Mark(near);
        Leave("TARGET_SELF", false);
        lua.Mark("not 5");
        lua.If(action, from + 1, "not 1");
        lua.Go(stay);
        lua.Mark("not 1");
        lua.If(action, from + 4, idle);
        lua.Mark(stay);
        lua.Ask(r, "AddTopGoal", 0, lua.G("GOAL_COMMON_Stay"), lua.N(1), lua.N(0), lua.G("TARGET_ENE_0"));
        lua.Go(end);
        lua.Mark(idle);
        lua.Global(r, Idle);
        lua.Copy(r + 1, 0);
        lua.Number(r + 2, 1);
        lua.Number(r + 3, -1);
        lua.Bool(r + 4, false);
        lua.Call(r, 4);
    }

    /// <summary>The search level's action as the number it was before <see cref="Of"/>.</summary>
    private static void Unmark(HksChunk.Function f, (int At, uint Register) read)
    {
        uint next = f.Instructions[read.At];
        var lua = new LuaCode(f);
        f.Instructions[read.At] = JumpTo(read.At, lua.Start);
        lua.IfFrom(read.Register, Own, "Elden Ring's");
        lua.Less(read.Register, Own);
        lua.Mark("Elden Ring's");
        lua.Raw(next);
        lua.GoTo(read.At + 1);
        lua.Done(0);
    }

    /// <summary>The function's last act, once it is in none of the states it asks for: <c>_COMMON_AddNonBattleGoal(ai, -1, -1, true)</c>.</summary>
    private static int? LastCall(HksChunk.Function f)
    {
        int last = f.Instructions.FindLastIndex(i => HksChunk.Op(i) == OpGetGlobal && Text(f, HksChunk.Bx(i)) == Idle);
        return last > 0 && LuaCode.Fits(f, 32) && f.Constants.Any(c => c.AsString == "IsMemoryState") && f.Instructions.Count - last is 7 && f.Instructions[^1] == HksChunk.Return
            && f.Instructions[^2] is var call && HksChunk.Op(call) == OpCall && HksChunk.A(call) == HksChunk.A(f.Instructions[last]) ? last : null;
    }

    /// <summary>Where the function has just read the higher search level's action, and the register it is in.</summary>
    private static (int At, uint Register)? Read(HksChunk.Function f)
    {
        for (int i = 1; i + 2 < f.Instructions.Count && LuaCode.Fits(f, 32); i++)
            if (HksChunk.Op(f.Instructions[i]) == OpGetGlobal && Text(f, HksChunk.Bx(f.Instructions[i])) == Field && HksChunk.Op(f.Instructions[i - 1]) == OpSelf
                && HksChunk.Op(f.Instructions[i + 1]) == OpCall && HksChunk.Op(f.Instructions[i + 2]) == OpLoadK
                && HksChunk.A(f.Instructions[i + 1]) is var to && HksChunk.A(f.Instructions[i + 2]) != to)
                return (i + 2, (uint)to);
        return null;
    }

    private static string? Text(HksChunk.Function f, int constant) => constant < f.Constants.Count ? f.Constants[constant].AsString : null;
}
