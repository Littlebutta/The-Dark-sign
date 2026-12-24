namespace DarkSign.Porter.Enemies;

/// <summary>
/// What an enemy does in a fight when it can't get to its target: the way there ends short of it (a ledge, a gap, a
/// closed gate). Both engines stop the move, raise the same interrupt and hand the scripts the think row's
/// actTypeOnFailedPath as it stands (GetActTypeOnFailedPathEnd: DS3 1.15.2 +0x3e2b20 reads byte 0x8E, Elden Ring 2.7.2
/// +0x2fdb20 byte 0x92), but the shared scripts (common_logic_func.lua) do something else for each number:
/// <list type="table">
/// <item>DS3: 0 carry on, 1 wait until there is a way, 2 wait two seconds, 3 walk about, 4 walk home.</item>
/// <item>Elden Ring: 0 carry on, 1 walk home, 2 and 3 step from side to side, and throw what they have.</item>
/// </list>
/// 619 of DS3's 749 rows are 2. The port gave every row 0 (Paramdex calls the DS3 field changeStateAction_ToInterest), so
/// DS3's enemies carried on with the attack they were walking up for and swung at the air below a ledge. Elden Ring's
/// scripts still have DS3's goals for waiting and walking about, but nothing asks for them: the two functions that read
/// the number get numbers of their own for them.
/// </summary>
public static class PathActs
{
    /// <summary>Elden Ring's numbers end at 3; DS3's 1, 2 and 3 are these.</summary>
    public const int Wait = 11, WaitShortly = 12, WalkAbout = 13;
    private const int WalkHome = 1;

    /// <summary>DS3's number for a ported row, as <see cref="Patch"/>'s functions read it.</summary>
    public static int Of(int ds3) => ds3 switch { 1 => Wait, 2 => WaitShortly, 3 => WalkAbout, 4 => WalkHome, _ => 0 };

    public const string Leaf = "common_logic_func.lua";
    private const string OnFailedPath = "_COMMON_Add_On_FailedPathGoal", AtHomeLimit = "_COMMON_AddReturnLimitGoal", Ask = "GetActTypeOnFailedPathEnd";
    private const int OpSelf = 11, OpGetGlobal = 5, OpEq = 21, OpCall = 25, JumpZero = 131071;
    internal const int OpJmp = 20, FirstConstant = 250;

    /// <summary>
    /// Teaches Elden Ring's two functions the three numbers. In the first, a number none of its tests knows goes on to
    /// the tests for DS3's, added at its end. In the second (the enemy is as far from home as it may go; its scripts ask
    /// the same field) it walks home, as DS3's enemies do there whatever their number. False, with nothing changed, when
    /// the functions aren't the ones expected.
    /// </summary>
    public static bool Patch(HksChunk logic)
    {
        var functions = logic.GlobalFunctions();
        if (!functions.TryGetValue(OnFailedPath, out var path) || !functions.TryGetValue(AtHomeLimit, out var limit)
            || LastTest(path) is not { } unknown || LastTest(limit) is not { } unknownAtLimit || Test(limit, WalkHome) is not { } home || path.Fixed[7] < 12)
            return false;
        limit.Instructions[unknownAtLimit.Jump] = JumpTo(unknownAtLimit.Jump, home.Jump + 1);

        uint number = (uint)unknown.Register;
        int add = Constant(path, HksChunk.Constant.Text("AddSubGoal")), once = Constant(path, HksChunk.Constant.Number(1));
        path.Instructions[unknown.Jump] = JumpTo(unknown.Jump, path.Instructions.Count);
        foreach (var (act, goal, life) in new[] { (Wait, "GOAL_COMMON_Wait_On_FailedPath", -1.0), (WaitShortly, "GOAL_COMMON_Wait_On_FailedPath", 2.0), (WalkAbout, "GOAL_COMMON_WalkAround_On_FailedPath", -1.0) })
        {
            // if number == act then goal:AddSubGoal(<goal>, life, 1) return end, as DS3's COMMON_Interrupt has it.
            path.Instructions.Add(OpEq | Rk(Constant(path, HksChunk.Constant.Number(act))) << 15 | number << 6);
            path.Instructions.Add(JumpTo(path.Instructions.Count, path.Instructions.Count + 7));
            path.Instructions.Add(OpSelf | 6u << 24 | 1u << 15 | Rk(add) << 6);
            path.Instructions.Add(OpGetGlobal | 8u << 24 | (uint)Constant(path, HksChunk.Constant.Text(goal)) << 6);
            path.Instructions.Add(HksChunk.LoadK(Constant(path, HksChunk.Constant.Number(life))) | 9u << 24);
            path.Instructions.Add(HksChunk.LoadK(once) | 10u << 24);
            path.Instructions.Add(OpCall | 6u << 24 | 5u << 15 | 1u << 6);
            path.Instructions.Add(HksChunk.Return);
        }
        path.Instructions.Add(HksChunk.Return);
        return true;
    }

    /// <summary>The function's test of the highest number it knows (3) and the jump taken when it isn't that.</summary>
    private static (int Jump, int Register)? LastTest(HksChunk.Function f) => Test(f, 3);

    private static (int Jump, int Register)? Test(HksChunk.Function f, double number)
    {
        if (!f.Constants.Any(c => c.AsString == Ask))
            return null;
        for (int i = 0; i + 1 < f.Instructions.Count; i++)
        {
            uint test = f.Instructions[i];
            if (HksChunk.Op(test) == OpEq && HksChunk.A(test) == 0 && HksChunk.Op(f.Instructions[i + 1]) == OpJmp && HksChunk.C(test) < FirstConstant
                && HksChunk.B(test) - FirstConstant is >= 0 and var k && k < f.Constants.Count && f.Constants[k].AsNumber == number)
                return (i + 1, HksChunk.C(test));
        }
        return null;
    }

    internal static uint JumpTo(int from, int to) => OpJmp | (uint)(to - from - 1 + JumpZero) << 6;

    /// <summary>The instruction a jump at this place leads to.</summary>
    internal static int Target(int at, uint jump) => at + 1 + HksChunk.Bx(jump) - JumpZero;

    internal static uint Rk(int constant) => (uint)(constant + FirstConstant);

    internal static int Constant(HksChunk.Function f, HksChunk.Constant value)
    {
        int at = f.Constants.IndexOf(value);
        if (at >= 0)
            return at;
        f.Constants.Add(value);
        return f.Constants.Count - 1;
    }
}
