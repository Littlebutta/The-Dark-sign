using System.Text.Json.Serialization;

namespace DarkSign.Core;

/// <summary>
/// One profile's boss rush (Devin, 2026-12-09): the player goes from boss room to boss room, Dark Souls III bosses,
/// Elden Ring bosses or both, in a random order. Nothing is rebuilt between runs: the content build lists every boss
/// room with its warp (porter BossArenas / ErBossArenas), and the game DLL (TestMenu bossrush.c) picks the order from
/// the mode and the seed passed here. A new seed is a new run; partners in co-op use the same seed for the same order.
/// Bosses come back in the world of a boss rush character, so a boss rush wants a profile (and save) of its own.
/// </summary>
public sealed class BossRushSettings
{
    /// <summary>Game variables read by bossrush.c.</summary>
    public const string ModeVariable = "DKSIGN_BOSS_RUSH", SeedVariable = "DKSIGN_BOSS_RUSH_SEED";

    /// <summary>"Off", "Ds3", "EldenRing" or "Both".</summary>
    public string Mode { get; set; } = "Off";

    public long Seed { get; set; }

    [JsonIgnore]
    public bool Enabled => ModeValue(Mode) is not null;

    /// <summary>The DLL's spelling of a mode ("ds3", "er", "both"), or null when the rush is off.</summary>
    public static string? ModeValue(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        "ds3" => "ds3",
        "eldenring" or "er" => "er",
        "both" => "both",
        _ => null,
    };

    /// <summary>The game variables for this profile's rush (none when off). A seed of 0 gets a fresh one.</summary>
    public IReadOnlyDictionary<string, string> Environment()
    {
        if (ModeValue(Mode) is not { } mode)
            return new Dictionary<string, string>();
        if (Seed <= 0)
            Seed = NewSeed();
        return new Dictionary<string, string> { [ModeVariable] = mode, [SeedVariable] = Seed.ToString() };
    }

    public static long NewSeed() => Random.Shared.NextInt64(100_000_000L, 1_000_000_000L);

    [JsonIgnore]
    public string Summary => ModeValue(Mode) switch
    {
        "ds3" => $"Dark Souls III bosses, seed {Seed}",
        "er" => $"Elden Ring bosses, seed {Seed}",
        "both" => $"both games' bosses, seed {Seed}",
        _ => "off",
    };
}
