using DarkSign.Core;

namespace DarkSign.Core.Tests;

public sealed class RunRequestTests
{
    [Fact]
    public void ReadsWhatTheDllWrites()
    {
        // The exact text TestMenu/tests/test_runmode.c expects dks_runmode_format to write.
        var r = RunRequest.Parse("{\"Action\":\"new\",\"Seed\":123456789012,\"Items\":true,\"CrossGameItems\":false,\"Enemies\":true,\"Bosses\":true}\n")!;
        Assert.Equal("new", r.Action);
        Assert.Equal(123456789012, r.Seed);
        Assert.False(r.CrossGameItems);
        Assert.Equal("0K3F-9QXA", RunRequest.Parse("{\"Action\":\"join\",\"Code\":\"0K3F-9QXA\"}\n")!.Code);
        Assert.NotNull(RunRequest.Parse("{\"Action\":\"off\"}\n"));
        Assert.Null(RunRequest.Parse("{\"Action\":\"delete everything\"}"));
        Assert.Null(RunRequest.Parse("not json"));
    }

    [Fact]
    public void NewWorldTurnsTheRandomizerOnAndLeavesAFriendsWorld()
    {
        var profile = new LaunchProfile { Name = "Run", JoinCode = "SOMETHING" };
        new RunRequest { Action = "new", Seed = 0, Items = false, Enemies = true, Bosses = false }.ApplyTo(profile);
        Assert.True(profile.Randomizer!.Enabled);
        Assert.True(profile.Randomizer.Seed > 0);
        Assert.False(profile.Randomizer.Items);
        Assert.False(profile.Randomizer.Bosses);
        Assert.Null(profile.JoinCode);
        Assert.Equal("Run", RandomizerCoop.ActiveWorld(profile)!.Value.WorldName);

        new RunRequest { Action = "off" }.ApplyTo(profile);
        Assert.Null(RandomizerCoop.ActiveWorld(profile));
    }

    [Fact]
    public void JoinNeedsAValidCode()
    {
        var host = new RandomizerSettings { Enabled = true, Seed = 987_654_321_000 };
        var code = RandomizerCoop.Encode(host);
        var profile = new LaunchProfile { Name = "Friend" };
        new RunRequest { Action = "join", Code = "NOT-A-CODE" }.ApplyTo(profile);
        Assert.Null(profile.JoinCode);
        new RunRequest { Action = "join", Code = code.ToLowerInvariant() }.ApplyTo(profile);
        Assert.Equal(host.Seed, RandomizerCoop.ActiveWorld(profile)!.Value.Settings.Seed);
    }

    [Fact]
    public void TakeRemovesTheRequest()
    {
        var root = Path.Combine(Path.GetTempPath(), "darksign-runreq-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = RunRequest.PathFor(root);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{\"Action\":\"off\"}");
            Assert.Equal("off", RunRequest.Take(root)!.Action);
            Assert.False(File.Exists(path));
            Assert.Null(RunRequest.Take(root));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
