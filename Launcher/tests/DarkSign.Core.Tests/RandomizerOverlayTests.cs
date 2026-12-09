using DarkSign.Core;

namespace DarkSign.Core.Tests;

public sealed class RandomizerOverlayTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "darksign-overlay-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Me3ProfileLoadsTheOverlayAfterTheContentMod()
    {
        var text = EldenRingSetup.Me3Profile(@"C:\mod", [@"C:\a.dll"], @"C:\TheDarkSign\Mods\ER-Rando\Run 1");
        Assert.Empty(Preflight.CheckMe3Profile(text));
        Assert.True(text.IndexOf("id = \"darksign\"", StringComparison.Ordinal) < text.IndexOf("id = \"darksign-rando\"", StringComparison.Ordinal));
        Assert.Contains("load_after = [{ id = \"darksign\", optional = false }]", text);
        Assert.DoesNotContain("darksign-rando", EldenRingSetup.Me3Profile(@"C:\mod", [@"C:\a.dll"]));
    }

    [Fact]
    public void OverlayIsRemadeForANewWorldOrARebuiltContentMod()
    {
        var modDir = Path.Combine(_root, "TheDarkSign", "Mods", "ER");
        Directory.CreateDirectory(modDir);
        var regulation = Path.Combine(modDir, "regulation.bin");
        File.WriteAllText(regulation, "content 1");
        var world = Path.Combine(_root, "TheDarkSign", "Randomizer", "Run 1");
        Directory.CreateDirectory(world);
        File.WriteAllText(Path.Combine(world, "plan.json"), "{\"WorldId\":\"AAAA1111\"}");

        Assert.Equal("not made yet", RandomizerOverlay.WhyStale(_root, "Run 1", modDir));
        var overlay = RandomizerOverlay.Dir(_root, "Run 1");
        Assert.EndsWith(Path.Combine("Mods", "ER-Rando", "Run 1"), overlay);
        Directory.CreateDirectory(overlay);
        void Stamp(string worldId) => File.WriteAllText(Path.Combine(overlay, RandomizerOverlay.StampFile),
            $"{{\"WorldId\":\"{worldId}\",\"Seed\":1,\"ContentRegulation\":\"{RandomizerOverlay.ContentStamp(regulation)}\",\"Applied\":[]}}");
        Stamp("AAAA1111");
        Assert.Null(RandomizerOverlay.WhyStale(_root, "Run 1", modDir));

        File.WriteAllText(Path.Combine(world, "plan.json"), "{\"WorldId\":\"BBBB2222\"}");
        Assert.Contains("world changed", RandomizerOverlay.WhyStale(_root, "Run 1", modDir));
        Stamp("BBBB2222");
        File.WriteAllText(regulation, "content 2, rebuilt");
        Assert.Contains("rebuilt", RandomizerOverlay.WhyStale(_root, "Run 1", modDir));
    }
}
