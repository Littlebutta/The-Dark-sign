using SoulsFormats;

namespace DarkSign.Porter.Enemies;

/// <summary>
/// How a ported enemy resists what DS3 has no name for: Elden Ring's scarlet rot, sleep and madness. Up to PR #707 the
/// three were the template's, so 21 of 25 bosses and 116 of 132 enemies took rot by an Elden Ring character's number, and
/// 15 bosses fell asleep: Yhorm and Oceiros as fast as the Troll they are built on (20, where an ordinary soldier has 112).
/// <list type="bullet">
/// <item>Scarlet rot is DS3's toxic under another name: the same state (5), the same fields at the same places of a character's
/// and of an effect's row in both games. So it takes DS3's resistance to toxic.</item>
/// <item>Sleep exists in DS3 for nobody. Its bosses don't fall asleep, as 112 of Elden Ring's 161 bosses don't. Everybody else
/// resists it as they resist bleeding: of all rules by a value DS3 has, that one fits Elden Ring's own 6,702 other
/// characters best (the very same number on 57%, the same answer to "ever?" on 81%).</item>
/// <item>Madness takes hold of the player and of people in Elden Ring, never of an enemy or a boss (999 and an immunity on
/// 6,194 of its 6,261 rows). So it does here.</item>
/// </list>
/// 999 alone isn't "never": both games say that with an effect as well (DS3's 30010 for toxic, which is ported with its
/// bit; Elden Ring's <see cref="NoSleep"/> and <see cref="NoMadness"/>, added here).
/// </summary>
public static class Resistances
{
    /// <summary>"Never": what both games write next to the immunity effect.</summary>
    public const int Never = 999;

    /// <summary>The effects Elden Ring's own characters are immune by (255 and 539 of them): nothing else is in their rows.</summary>
    public const int NoSleep = 90300, NoMadness = 90060;

    /// <summary>
    /// Writes the three resistances, and their share when a hit is blocked, into a ported NpcParam row, and the immunity effects that go
    /// with them. After the template's own effects came off (<see cref="TemplateEffects"/>), before DS3's are added.
    /// </summary>
    /// <param name="boss">Whether DS3 has a boss bar for this enemy, or calls the row a boss's.</param>
    /// <param name="effects">Elden Ring's SpEffectParam, to ask for the immunities; null adds none.</param>
    public static void Apply(PARAM.Row ds3, PARAM.Row er, bool boss, PARAM? effects)
    {
        int bleeding = ParamDefaults.Int(ds3, "resistBlood");
        bool sleeps = !boss && !IsBoss(ds3) && bleeding < Never;
        ParamDefaults.Copy(ds3, "resistToxic", er, "resist_desease");
        ParamDefaults.Copy(ds3, "toxicGuardResist", er, "diseaseGuardResist");
        ParamDefaults.Set(er, "resist_sleep", sleeps ? bleeding : Never);
        ParamDefaults.Copy(ds3, "bloodGuardResist", er, "sleepGuardResist");
        ParamDefaults.Set(er, "resist_madness", Never);
        ParamDefaults.Copy(ds3, "bloodGuardResist", er, "madnessGuardResist");

        var kept = TemplateEffects.Effects(er).Where(id => !Says(effects, id, "disableSleep") && !Says(effects, id, "disableMadness")).ToList();
        if (!sleeps && Says(effects, NoSleep, "disableSleep"))
            kept.Insert(0, NoSleep);
        if (Says(effects, NoMadness, "disableMadness"))
            kept.Insert(0, NoMadness);
        for (int k = 0; k < TemplateEffects.Slots; k++)
            ParamDefaults.Set(er, $"spEffectID{k}", k < kept.Count ? kept[k] : 0);
    }

    /// <summary>DS3's own word for it: 1 is a boss, 2 a person (NpcParam npcType).</summary>
    private static bool IsBoss(PARAM.Row ds3) => ParamDefaults.Int(ds3, "npcType") == 1;

    private static bool Says(PARAM? effects, int id, string bit) => effects?[id] is { } effect && ParamDefaults.Int(effect, bit) != 0;
}
