using System.Text.Json;

namespace DarkSign.Core;

/// <summary>
/// A run-mode answer from the game: the test-menu DLL's new-game prompt (TestMenu/src/runmode.h) writes it when a new
/// character chooses a randomized world, a friend's world, or the normal game. The launcher takes it (at the next PLAY,
/// or as soon as the game closes), sets the profile's randomizer to match, makes the world (seconds, no rebuild) and
/// starts the game again in it. Format: {"Action":"new","Seed":0,"Items":true,"CrossGameItems":true,"Enemies":true,
/// "Bosses":true}, {"Action":"join","Code":"..."} or {"Action":"off"}.
/// </summary>
public sealed class RunRequest
{
    public string Action { get; set; } = "";
    public long Seed { get; set; }
    public bool Items { get; set; } = true;
    public bool CrossGameItems { get; set; } = true;
    public bool Enemies { get; set; } = true;
    public bool Bosses { get; set; } = true;
    public string? Code { get; set; }

    /// <summary>Environment the launcher gives the DLL: where to write a request, the loaded world's co-op code
    /// ("" = normal game), and "1" when this launch follows an answer (mark the character, don't ask again).</summary>
    public const string RequestVariable = "DKSIGN_RUNMODE_REQUEST";
    public const string WorldVariable = "DKSIGN_RUNMODE_WORLD";
    public const string MarkVariable = "DKSIGN_RUNMODE_MARK";

    public static string PathFor(string root)
    {
        var path = System.IO.Path.Combine(root, "TheDarkSign", "Randomizer", "run-request.json");
        PathGuard.EnsureInsideRoot(path, root);
        return path;
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static RunRequest? Parse(string text)
    {
        try
        {
            var r = JsonSerializer.Deserialize<RunRequest>(text, Json);
            return r is { Action: "new" or "join" or "off" } ? r : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads and removes a waiting request; null when there is none (an unreadable one is removed too).</summary>
    public static RunRequest? Take(string root)
    {
        var path = PathFor(root);
        if (!File.Exists(path))
            return null;
        string text;
        try
        {
            text = File.ReadAllText(path);
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // the game is still writing it (or holds it open); the next look takes it
        }
        return Parse(text);
    }

    /// <summary>Sets the profile's randomizer to the answer and returns a line for the status bar. A join code that
    /// doesn't decode leaves the profile as it was.</summary>
    public string ApplyTo(LaunchProfile profile)
    {
        switch (Action)
        {
            case "new":
            {
                var s = profile.Randomizer ?? new RandomizerSettings();
                s.Enabled = true;
                s.Seed = Seed > 0 ? Seed : RandomizerSettings.NewSeed();
                s.Items = Items;
                s.CrossGameItems = CrossGameItems;
                s.Enemies = Enemies;
                s.Bosses = Bosses;
                profile.Randomizer = s;
                profile.JoinCode = null;
                return $"Randomized run chosen in game: {s.Summary}.";
            }
            case "join":
                if (RandomizerCoop.Decode(Code) is null)
                    return $"The co-op code typed in game ({Code}) isn't valid, so the profile is unchanged.";
                profile.JoinCode = RandomizerCoop.Normalize(Code!);
                return "Joining a friend's randomized world (chosen in game).";
            default:
                if (profile.Randomizer is not null)
                    profile.Randomizer.Enabled = false;
                profile.JoinCode = null;
                return "Normal game chosen in game: the randomizer is off for this profile.";
        }
    }
}
