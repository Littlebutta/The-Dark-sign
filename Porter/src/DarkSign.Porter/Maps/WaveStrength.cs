using SoulsFormats;

namespace DarkSign.Porter.Maps;

/// <summary>
/// How strong a wave run's enemies are: one strength from its first arena to its last, fitted to the character who starts it.
/// <para>The rooms a run draws are of every area: Stormveil's (health x1.656 of the first area's), Elphael's (x7.328). With each roster as strong as its
/// own room a fresh character's first wave had seven times the health in one run and the usual in the next, and every move to another arena, up
/// or down, broke the ramp Devin asked for ("it needs to ramp gradually", 2026-12-10). So everybody stands on a row with the first area's level (<see cref="Base"/>), and
/// the flow event puts the run's strength on them in <see cref="Bits"/> SpEffects of 1, 2 and 4 steps, whose rates multiply to any of 0 to
/// <see cref="Highest"/> steps. The test menu turns the steps' flags on by the character's level as the run starts (waves_logic.c dks_wave_strength_for_level);
/// the host's game passes them on with the difficulty.</para>
/// <para>Who has no level on his row (High Lord Wolnir) has final values, those of his own area: he gets that area's steps taken off again.</para>
/// Method (RULE 3): the sizes of the steps are fitted to Elden Ring's own levels, SpEffectParam 7000 to 7200 (health and attack rates) and the middle of what their enemies
/// give (NpcParam getSoul), read 2026-12-25. As damage taken and dealt, since a health rate set on a living character leaves its bar part empty.
/// </summary>
public static class WaveStrength
{
    public const int Bits = 3, Highest = (1 << Bits) - 1;

    /// <summary>The level every roster row gets: Elden Ring's for its first area (health x1.141, attack x1.097).</summary>
    public const int Base = 7010;

    /// <summary>One step: how much more health, attack and souls. Seven of them are the way from <see cref="Base"/> to the last level.</summary>
    public const double Health = 1.307, Attack = 1.194, Souls = 1.72;

    /// <summary>Elden Ring's health rates of the levels 7000, 7010 ... 7200; DS3's 7000 to 7170 are nearly the same step for step.</summary>
    private static readonly double[] LevelHealth =
        [1, 1.141, 1.281, 1.656, 1.813, 1.953, 2.266, 2.406, 2.688, 3.25, 3.703, 4.125, 4.844, 5.484, 6.563, 6.688, 6.875, 7.047, 7.203, 7.328, 7.422];

    /// <summary>The run's steps as a binary number, saved flags 4123-4125 of the run's block (after the difficulty's).</summary>
    public static uint Flag(int bit) => RunEvents.FlagBlock + 4123 + (uint)bit;

    private const int FirstEffect = 39_294_140;
    /// <summary>The SpEffect of 2^bit steps up.</summary>
    public static int Up(int bit) => FirstEffect + bit;
    /// <summary>The SpEffect of 2^bit steps down, for who has his area's strength in his row's own values.</summary>
    public static int Down(int bit) => FirstEffect + Bits + bit;

    /// <summary>The steps a level is above <see cref="Base"/>: DS3's (in the port's numbers), Elden Ring's, and the Shadow of the Erdtree's (all beyond the last step).</summary>
    public static int StepsOf(int level)
    {
        int number = level % 1_000_000;
        if (number is < 7000 or >= 8000)
            return 0;
        double health = LevelHealth[level / 1_000_000 == 20 ? ^1 : Math.Min((number - 7000) / 10, LevelHealth.Length - 1)];
        return Math.Clamp((int)Math.Round(Math.Log(health / LevelHealth[1]) / Math.Log(Health)), 0, Highest);
    }

    /// <summary>The SpEffects: damage taken from players, damage dealt to them, souls given.</summary>
    public static IEnumerable<(int Effect, float Taken, float Dealt, float Souls, string Name)> Rows() =>
        from way in new[] { 1, -1 }
        from bit in Enumerable.Range(0, Bits)
        let steps = way * (1 << bit)
        select (way > 0 ? Up(bit) : Down(bit), Rate(1 / Health, steps), Rate(Attack, steps), Rate(Souls, steps), $"strength {steps:+0;-0}");

    private static float Rate(double step, int steps) => (float)Math.Pow(step, steps);

    /// <summary>The flow event's lines, after the roster is out: the run's steps on the group, and their own area's off those whose rows have none to change.</summary>
    public static IEnumerable<EMEVD.Instruction> Lines(uint group, IReadOnlyDictionary<uint, int> own)
    {
        for (int bit = 0; bit < Bits; bit++)
        {
            yield return RunEvents.Make(1003, 1, (byte)1, (byte)0, (byte)0, Flag(bit)); // SKIP IF the flag is off
            yield return RunEvents.Make(2004, 8, group, Up(bit));                       // Set SpEffect
        }
        foreach (var (entity, steps) in own.OrderBy(o => o.Key))
            for (int bit = 0; bit < Bits; bit++)
                if ((steps >> bit & 1) != 0)
                    yield return RunEvents.Make(2004, 8, entity, Down(bit));
    }
}
