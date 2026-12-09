using DarkSign.Core;

namespace DarkSign.Core.Tests;

public sealed class BossRushSettingsTests
{
    [Theory]
    [InlineData("Ds3", "ds3")]
    [InlineData("EldenRing", "er")]
    [InlineData("Both", "both")]
    public void ModesBecomeTheDllsValues(string mode, string value)
    {
        var env = new BossRushSettings { Mode = mode, Seed = 1234 }.Environment();
        Assert.Equal(value, env[BossRushSettings.ModeVariable]);
        Assert.Equal("1234", env[BossRushSettings.SeedVariable]);
    }

    [Theory]
    [InlineData("Off")]
    [InlineData("")]
    [InlineData(null)]
    public void OffPassesNothing(string? mode)
    {
        var rush = new BossRushSettings { Mode = mode! };
        Assert.False(rush.Enabled);
        Assert.Empty(rush.Environment());
    }

    [Fact]
    public void AMissingSeedGetsOneThatIsKept()
    {
        var rush = new BossRushSettings { Mode = "Both" };
        var first = rush.Environment()[BossRushSettings.SeedVariable];
        Assert.True(rush.Seed > 0);
        Assert.Equal(first, rush.Environment()[BossRushSettings.SeedVariable]);
    }

    [Fact]
    public void TheProfileKeepsItsBossRushThroughTheSettingsFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rush-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new LauncherSettings();
            settings.GetActiveProfile().BossRush = new BossRushSettings { Mode = "EldenRing", Seed = 42 };
            settings.Save(path);
            var back = LauncherSettings.Load(path).GetActiveProfile().BossRush!;
            Assert.Equal("EldenRing", back.Mode);
            Assert.Equal(42, back.Seed);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TheDllIsNeededWhenTheContentHasBossRooms()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"rushmod-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            Assert.False(ModRuntime.HasBossRush(dir));
            File.WriteAllText(Path.Combine(dir, "darksign_er_bosses.tsv"), "#");
            Assert.True(ModRuntime.HasBossRush(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
