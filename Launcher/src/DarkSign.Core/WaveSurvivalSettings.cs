namespace DarkSign.Core;

/// <summary>
/// One profile's wave survival choices (the test menu's waves.c): the player is warped into a large boss room (Elden
/// Ring's by default, or a ported DS3 arena) with its boss kept out, and waves of enemies and bosses come in; between waves the Fire Keeper or Melina sells
/// weapons, reforges them and levels the character up. Everything here goes to the game as environment variables at
/// launch, so starting another run, or changing the choices, never rebuilds the content.
/// </summary>
public sealed class WaveSurvivalSettings
{
    public const string EnabledVariable = "DKSIGN_WAVES";
    public const string PoolVariable = "DKSIGN_WAVES_POOL";
    public const string ArenaVariable = "DKSIGN_WAVES_ARENA";
    public const string VendorVariable = "DKSIGN_WAVES_VENDOR";
    public const string BossEveryVariable = "DKSIGN_WAVES_BOSS_EVERY";
    public const string BreakVariable = "DKSIGN_WAVES_BREAK";
    public const string SeedVariable = "DKSIGN_WAVES_SEED";
    public const string AutoStartVariable = "DKSIGN_WAVES_AUTOSTART";
    public const string DifficultyVariable = "DKSIGN_WAVES_DIFFICULTY";
    public const string ArenasVariable = "DKSIGN_WAVES_ARENAS";

    public static readonly string[] Pools = ["both", "ds3", "er"];
    public static readonly string[] Vendors = ["firekeeper", "melina"];
    public static readonly string[] Difficulties = ["easy", "normal", "hard", "nightmare"];
    public static readonly string[] ArenaGames = ["er", "ds3", "any"];

    public bool Enabled { get; set; }
    /// <summary>"both", "ds3" or "er": whose enemies come and whose weapons are sold.</summary>
    public string Pool { get; set; } = "both";
    /// <summary>Part of an arena's boss or map name ("Friede", "Profaned"); empty = a random large arena each run.</summary>
    public string Arena { get; set; } = "";
    /// <summary>"firekeeper" or "melina".</summary>
    public string Vendor { get; set; } = "firekeeper";
    /// <summary>A boss wave every N waves (0 = never).</summary>
    public int BossEvery { get; set; } = 5;
    /// <summary>Seconds between waves.</summary>
    public int BreakSeconds { get; set; } = 45;
    /// <summary>0 = a new seed every run.</summary>
    public int Seed { get; set; }
    /// <summary>
    /// "easy", "normal", "hard" or "nightmare": wave sizes, how often bosses come, how much damage the enemies take
    /// and deal, and the runes a wave gives. In Seamless Co-op the host's choice counts for everyone.
    /// </summary>
    public string Difficulty { get; set; } = "normal";
    /// <summary>
    /// "er" (Elden Ring's larger boss rooms, their boss kept out for the run and back afterwards; the default), "ds3"
    /// (ported DS3 arenas) or "any". A name in <see cref="Arena"/> picks from either game.
    /// </summary>
    public string ArenaGame { get; set; } = "er";
    /// <summary>Begin the run as soon as a character is loaded.</summary>
    public bool AutoStart { get; set; } = true;

    /// <summary>The variables for the game; empty when the mode is off.</summary>
    public Dictionary<string, string> Environment()
    {
        if (!Enabled)
            return [];
        return new Dictionary<string, string>
        {
            [EnabledVariable] = "1",
            [PoolVariable] = Pools.Contains(Pool) ? Pool : "both",
            [ArenaVariable] = (Arena ?? "").Trim(),
            [VendorVariable] = Vendors.Contains(Vendor) ? Vendor : "firekeeper",
            [BossEveryVariable] = Math.Clamp(BossEvery, 0, 50).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [BreakVariable] = Math.Clamp(BreakSeconds, 10, 600).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [SeedVariable] = Math.Max(0, Seed).ToString(System.Globalization.CultureInfo.InvariantCulture),
            [AutoStartVariable] = AutoStart ? "1" : "0",
            [DifficultyVariable] = Difficulties.Contains(Difficulty) ? Difficulty : "normal",
            [ArenasVariable] = ArenaGames.Contains(ArenaGame) ? ArenaGame : "er",
        };
    }

    public string Summary => !Enabled ? "off"
        : $"{(Pool == "ds3" ? "DS3" : Pool == "er" ? "Elden Ring" : "both games'")} enemies, "
          + (string.IsNullOrWhiteSpace(Arena) ? $"a random large {(ArenaGame == "ds3" ? "DS3 arena" : ArenaGame == "any" ? "arena" : "Elden Ring boss room")}" : $"arena \"{Arena.Trim()}\"")
          + $", {(Difficulties.Contains(Difficulty) ? Difficulty : "normal")}"
          + (BossEvery > 0 ? $", a boss every {BossEvery} waves" : ", no boss waves");
}
