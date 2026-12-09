namespace DarkSign.Core.Tests;

public class WaveSurvivalTests
{
    [Fact]
    public void OffGivesNoVariables() => Assert.Empty(new WaveSurvivalSettings().Environment());

    [Fact]
    public void OnGivesEveryVariableTheTestMenuReads()
    {
        var env = new WaveSurvivalSettings { Enabled = true, Pool = "ds3", Arena = " Friede ", Vendor = "melina", BossEvery = 3, BreakSeconds = 30, Seed = 42, AutoStart = false, Difficulty = "nightmare" }.Environment();
        Assert.Equal("1", env["DKSIGN_WAVES"]);
        Assert.Equal("ds3", env["DKSIGN_WAVES_POOL"]);
        Assert.Equal("Friede", env["DKSIGN_WAVES_ARENA"]);
        Assert.Equal("melina", env["DKSIGN_WAVES_VENDOR"]);
        Assert.Equal("3", env["DKSIGN_WAVES_BOSS_EVERY"]);
        Assert.Equal("30", env["DKSIGN_WAVES_BREAK"]);
        Assert.Equal("42", env["DKSIGN_WAVES_SEED"]);
        Assert.Equal("0", env["DKSIGN_WAVES_AUTOSTART"]);
        Assert.Equal("nightmare", env["DKSIGN_WAVES_DIFFICULTY"]);
        Assert.Equal("er", env["DKSIGN_WAVES_ARENAS"]);
        Assert.Equal("ds3", new WaveSurvivalSettings { Enabled = true, ArenaGame = "ds3" }.Environment()["DKSIGN_WAVES_ARENAS"]);
    }

    [Fact]
    public void BadValuesFallBackToDefaults()
    {
        var env = new WaveSurvivalSettings { Enabled = true, Pool = "bloodborne", Vendor = "patches", BossEvery = -4, BreakSeconds = 1, Seed = -9, Difficulty = "souls" }.Environment();
        Assert.Equal("both", env["DKSIGN_WAVES_POOL"]);
        Assert.Equal("firekeeper", env["DKSIGN_WAVES_VENDOR"]);
        Assert.Equal("0", env["DKSIGN_WAVES_BOSS_EVERY"]);
        Assert.Equal("10", env["DKSIGN_WAVES_BREAK"]);
        Assert.Equal("0", env["DKSIGN_WAVES_SEED"]);
        Assert.Equal("normal", env["DKSIGN_WAVES_DIFFICULTY"]);
        Assert.Equal("er", new WaveSurvivalSettings { Enabled = true, ArenaGame = "pc98" }.Environment()["DKSIGN_WAVES_ARENAS"]);
    }

    [Fact]
    public void SettingsRoundTripWithTheProfile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dks-waves-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new LauncherSettings();
            settings.GetActiveProfile().WaveSurvival = new WaveSurvivalSettings { Enabled = true, Arena = "Yhorm", Difficulty = "hard" };
            settings.Save(path);
            var back = LauncherSettings.Load(path).GetActiveProfile().WaveSurvival;
            Assert.NotNull(back);
            Assert.True(back!.Enabled);
            Assert.Equal("Yhorm", back.Arena);
            Assert.Contains("Yhorm", back.Summary);
            Assert.Equal("hard", back.Difficulty);
            Assert.Contains("hard", back.Summary);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
