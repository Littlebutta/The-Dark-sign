namespace DarkSign.Porter.Maps;

/// <summary>
/// The entity group numbers the port gives out.
/// <para>
/// <b>The rule (read in eldenring.exe, 2026-12-24):</b> a script line takes the number it names for an entity group only
/// when the number's thousands digit is 5, 6 or 7 (<c>id % 10000 / 1000</c>; one test, called first by "Change Asset
/// Enable State", "Change Character Enable State" and the other lines that take either). Any other number is looked up
/// as one entity. DS3's maps keep to the same rule: of the 119 groups on its 16 maps, 118 have such a number (the
/// Cathedral's 3500655 is the exception) and no single part has one.
/// </para>
/// <para>
/// <b>What was wrong:</b> the port's own groups were numbered 9600 and up (the posed copies of cut rope bridges,
/// <see cref="ScriptPoses"/>) and 9860 and up (the co-op waves' rosters, <see cref="WaveRosters"/>). Every line that
/// named one was looked up as a single entity, found none and did nothing: the hanging bridge was never hidden, so it
/// hung beside the intact one from the start, and a wave roster was neither switched off as its map loaded nor given
/// the SpEffects that make early waves easier.
/// </para>
/// </summary>
public static class EntityGroups
{
    /// <summary>Whether Elden Ring's (and DS3's) scripts take this entity number for a group.</summary>
    public static bool IsGroup(long id) => id > 0 && id % 10_000 / 1000 is >= 5 and <= 7;

    /// <summary>Map-local numbers of the groups the port adds, above every group of DS3's maps (none reaches 7900).</summary>
    public const int FirstPose = 7900, LastPose = 7959, FirstWave = 7960, LastWave = 7989, FirstSky = 7990, LastSky = 7999;
}
