namespace DarkSign.Porter.Enemies;

/// <summary>
/// DS3 button presses of people that no longer do anything in Elden Ring. A person's script asks for a move with an
/// <c>NPC_ATK_*</c> number, a row of NpcAiActionParam that says which buttons go down. The numbers and rows both games
/// share press the same buttons (compared field by field 2026-12-25), but two of DS3's rows also press a button that
/// stands for a move of its own, the kick (18, row 10) and the leaping attack (19, row 11). Elden Ring still has the rows
/// and calls the second one <c>NPC_ATK_JumpAttackOld</c>; its player script has neither move, and none of its people's
/// scripts asks for either.
/// <para>
/// The leaping attack is a real loss: 42 of DS3's 55 kinds of fighting people start it from 4.4 to 5.6 m away, and with
/// only the strong attack left of it they swung at the air there. Elden Ring's people jump and then attack
/// (029999_battle.lua, four acts: Up_Jump or Dash_Jump for half a second, then the strong attack), so DS3's do too.
/// The kick is asked for from arm's length, where the light attack that is left of it reaches.
/// </para>
/// </summary>
public static class PersonMoves
{
    /// <summary>DS3's "forward and strong attack".</summary>
    public const string Leap = "NPC_ATK_Up_R2";

    /// <summary>The function the scripts call for it.</summary>
    public const string Function = AiPort.Ds3Prefix + "LeapingAttack";

    /// <summary>
    /// Makes every <c>goal:AddSubGoal(kind, life, NPC_ATK_Up_R2, target, ...)</c> of a script call <see cref="Function"/>
    /// with the same values; returns how many, and in <paramref name="left"/> how often the name is used another way.
    /// </summary>
    public static int Rewrite(HksChunk chunk, out int left) => chunk.CallInstead("AddSubGoal", 3, Leap, 7, Function, out left);

    /// <summary>
    /// <code>
    /// function Ds3_LeapingAttack(goal, kind, life, key, target, distance, turn, angle)
    ///     goal:AddSubGoal(GOAL_COMMON_AttackTunableSpin, 0.5, NPC_ATK_Up_Jump, target, distance, turn, 90)
    ///     return goal:AddSubGoal(GOAL_COMMON_AttackTunableSpin, 2, NPC_ATK_R2, target, distance, turn, 90)
    /// end
    /// </code>
    /// The two goals, their times and the angle are Elden Ring's own.
    /// </summary>
    public static HksChunk.Function Build(HksChunk.Function like)
    {
        const uint move = 0, global = 5, self = 11, call = 25, ret = 27;
        const int constants = 250, target = 4, first = 8;
        static uint reg(int a) => (uint)a << 24;
        var f = new HksChunk.Function
        {
            Constants = [HksChunk.Constant.Text("AddSubGoal"), HksChunk.Constant.Text("GOAL_COMMON_AttackTunableSpin"), HksChunk.Constant.Number(0.5),
                HksChunk.Constant.Text("NPC_ATK_Up_Jump"), HksChunk.Constant.Number(90), HksChunk.Constant.Number(2), HksChunk.Constant.Text("NPC_ATK_R2")],
            Name = like.Name, Fixed = (byte[])like.Fixed.Clone(),
        };
        void Add(int life, int key, uint results) => f.Instructions.AddRange(
        [
            self | reg(first) | ((uint)constants << 6),                       // R8, R9 = goal.AddSubGoal, goal (R0)
            global | reg(first + 2) | (1u << 6),
            HksChunk.LoadK(life) | reg(first + 3),
            global | reg(first + 4) | ((uint)key << 6),
            move | reg(first + 5) | ((uint)target << 15),                     // target, distance and turn as given
            move | reg(first + 6) | ((uint)(target + 1) << 15),
            move | reg(first + 7) | ((uint)(target + 2) << 15),
            HksChunk.LoadK(4) | reg(first + 8),
            call | reg(first) | (9u << 15) | (results << 6),
        ]);
        Add(2, 3, 1);
        Add(5, 6, 2);
        f.Instructions.Add(ret | reg(first) | (2u << 15));
        f.Instructions.Add(HksChunk.Return);
        (f.Fixed[4], f.Fixed[5], f.Fixed[6], f.Fixed[7]) = (0, 8, 0, first + 9);   // no upvalues, eight parameters, no "...", registers
        return f;
    }
}
