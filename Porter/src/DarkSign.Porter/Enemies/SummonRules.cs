using static DarkSign.Porter.Enemies.PathActs;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// What a summoned phantom does next. Both games keep it in one goal of the same name (npc_whiteghost_battle.lua,
/// GOAL_NPC_WhiteGhost_Battle), with the same six acts: run to you, stand by, fight, and so on. They differ in when: DS3's
/// phantom comes back to you once you are 15 m away, whatever it is fighting; Elden Ring's, made for open fields, only from
/// 70 m, and it takes on enemies 30 to 45 m off where DS3's looks no farther than 15. DS3's also knows the way to the fog walls of
/// Archdragon Peak (Hawkwood, who goes ahead).
/// <para>
/// A ported phantom takes DS3's choice (<see cref="Rule"/>, DS3's own function), Elden Ring's phantoms keep theirs. The acts are
/// the same code in both games and stay Elden Ring's.
/// </para>
/// </summary>
public static class SummonRules
{
    public const string Leaf = "npc_whiteghost_battle.lua";

    /// <summary>The name DS3's function gets in Elden Ring's shared scripts.</summary>
    public const string Rule = AiPort.Ds3Prefix + "NPC_WhiteGhost_Activate";

    private const string Goal = "GOAL_NPC_WhiteGhost_Battle", Choice = "Activate";

    /// <summary>DS3's choice, if this is the script that holds it.</summary>
    public static HksChunk.Function? Ds3Rule(HksChunk ds3) => ds3.TableGoals().GetValueOrDefault((Goal, Choice));

    /// <summary>Has Elden Ring's choice hand a ported phantom over to <see cref="Rule"/>.</summary>
    public static bool Patch(HksChunk er)
    {
        // function Goal.Activate(self, ai, goal)
        if (!er.TableGoals().TryGetValue((Goal, Choice), out var f) || f.Instructions.Count == 0 || f.Fixed[5] != 3 || !LuaCode.Fits(f, 4))
            return false;
        const uint self = 0, ai = 1, goal = 2, r = 3;
        const string own = "Elden Ring's own";
        uint first = f.Instructions[0];
        var lua = new LuaCode(f, ai);
        f.Instructions[0] = JumpTo(0, lua.Start);
        FindStep.IfPorted(lua, r, own);
        lua.Global(r, Rule);
        lua.Copy(r + 1, self);
        lua.Copy(r + 2, ai);
        lua.Copy(r + 3, goal);
        lua.Call(r, 3);
        lua.Raw(HksChunk.Return);
        lua.Mark(own);
        lua.Raw(first);
        lua.GoTo(1);
        lua.Done(r + 4);
        return true;
    }
}
