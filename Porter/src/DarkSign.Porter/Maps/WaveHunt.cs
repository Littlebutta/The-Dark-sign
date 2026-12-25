using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// Every enemy of a wave comes for you, from wherever in the room it stands, and stays on you.
/// <para>A roster copy has the think row (NpcThinkParam) of the spot its kind was taken from, made for a corridor: most DS3 kinds see 15 m in a narrow
/// cone (the Ghrus lying in wait 2 m), start to fight later still (BattleStartDist), and turn home past maxBackhomeDist. In a room of 34 to 60 m part
/// of a wave stood on its spot until you walked up to it, and walked back there when you led it away. The bosses' rows see 100 to 999 m all round.</para>
/// <para>So the flow event puts one more SpEffect on the roster. Its fields give the wearer eyes for the whole room (Elden Ring's own way to make a
/// spirit fight what it doesn't see: SpEffectParam 3381, the Cursed-Blood Pot's PLAN_SP_EFFECT_BUDDY_AGGRESSIVE, has both angles at 180 and 30 m more).
/// The shared AI scripts know it by its number: who wears it takes no notice of how far it is from home
/// (<see cref="Enemies.FightRules"/>) and fights as soon as it sees you (<see cref="Enemies.FindStep"/>), as Elden Ring's script has it for 5015,
/// the mark of nine of its own enemies. The think rows themselves stay the kind's: scripts ask for their numbers.</para>
/// </summary>
public static class WaveHunt
{
    /// <summary>After the strength's (<see cref="WaveStrength"/>).</summary>
    public const int Effect = 39_294_146;

    /// <summary>Metres added to how far the wearer sees: more than any arena is wide.</summary>
    public const float Sees = 150;

    /// <summary>The state both programs look for when they want the angles (<see cref="SpEffectPort"/>); without it they are not read.</summary>
    public const int Sight = 267;

    /// <summary>The SpEffect's fields: sight all round, farther, and a new decision as it takes hold.</summary>
    public static IReadOnlyList<(string Field, object Value)> Fields { get; } =
        [("stateInfo", Sight), ("sightSearchAdd", Sees), ("eye_angX", 180), ("eye_angY", 180), ("replanningOnFire", 1)];

    /// <summary>The flow event's line, once the wave is out.</summary>
    public static EMEVD.Instruction Line(uint group) => RunEvents.Make(2004, 8, group, Effect); // Set SpEffect
}
