using System.Windows;
using System.Windows.Controls;
using DarkSign.Core;

namespace DarkSign.Launcher;

/// <summary>
/// The profile's wave survival choices (Core <see cref="WaveSurvivalSettings"/>). They reach the game as environment
/// variables at launch, so a new run or a change here never rebuilds the content.
/// </summary>
internal static class WaveSurvivalWindow
{
    public static bool Show(Window owner, string profileName, WaveSurvivalSettings settings)
    {
        var enabled = new CheckBox { Content = "This profile plays wave survival", IsChecked = settings.Enabled, Margin = new Thickness(0, 3, 0, 3) };
        var autoStart = new CheckBox { Content = "Begin a run as soon as the character loads (else hold E for 2 s)", IsChecked = settings.AutoStart, Margin = new Thickness(0, 3, 0, 3) };
        var pool = Combo(["Both games' enemies and weapons", "Dark Souls III only", "Elden Ring only"], Array.IndexOf(WaveSurvivalSettings.Pools, settings.Pool));
        var difficulty = Combo(["Easy: smaller waves, enemies take more damage and deal less, fewer runes", "Normal",
            "Hard: bigger waves, bosses every 4th wave, tougher enemies, 1.5x runes", "Nightmare: huge waves, bosses every 3rd wave, 2x tougher, 2.25x runes"],
            Math.Max(0, Array.IndexOf(WaveSurvivalSettings.Difficulties, settings.Difficulty)));
        var arenaGame = Combo(["Elden Ring boss rooms (the boss is out during the run)", "Dark Souls III arenas", "Either game"],
            Math.Max(0, Array.IndexOf(WaveSurvivalSettings.ArenaGames, settings.ArenaGame)));
        var arena = new TextBox { Text = settings.Arena, MinWidth = 220 };
        var bossEvery = new TextBox { Text = settings.BossEvery.ToString(), MinWidth = 60 };
        var breakSeconds = new TextBox { Text = settings.BreakSeconds.ToString(), MinWidth = 60 };
        var seed = new TextBox { Text = settings.Seed.ToString(), MinWidth = 120 };

        var panel = new StackPanel { Margin = new Thickness(16), MinWidth = 420 };
        panel.Children.Add(new TextBlock { Text = $"Profile \"{profileName}\"", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "Hold out in a large boss room (Elden Ring's by default; its boss is out during the run and back afterwards) against waves of enemies, with bosses every few " +
                   "waves. Between waves the Fire Keeper (Dark Souls III weapons) and Melina (Elden Ring weapons) trade: walk up and " +
                   "press E to buy weapons, reforge them and level up. That shop exists only in this mode. Any profile can also begin a " +
                   "run from the Roundtable Hold's Fire Keeper (\"Wave survival\"). Nothing here needs a rebuild. In Seamless Co-op every " +
                   "player fights the same waves, scaled for the number of players; the next wave begins when everyone stands in the " +
                   "ready circle at the arena's bonfire, and the host's difficulty counts.",
            TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Opacity = 0.8, Margin = new Thickness(0, 4, 0, 8),
        });
        foreach (var c in new UIElement[]
                 {
                     enabled, autoStart, Label("Enemies and weapons"), pool, Label("Difficulty"), difficulty,
                     Label("Where"), arenaGame,
                     Label("Arena (part of a boss or area name, empty = a random large arena)"), arena,
                     Row(Label("Boss wave every"), bossEvery, Label(" waves (0 = none)")),
                     Row(Label("Break between waves"), breakSeconds, Label(" seconds")),
                     Row(Label("Seed (0 = new every run)"), seed),
                 })
            panel.Children.Add(c);
        var save = new Button { Content = "Save", IsDefault = true, Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(save);

        var window = new Window
        {
            Style = Theme.WindowStyle,
            Title = "Wave survival",
            Owner = owner,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var saved = false;
        save.Click += (_, _) =>
        {
            settings.Enabled = enabled.IsChecked == true;
            settings.AutoStart = autoStart.IsChecked == true;
            settings.Pool = WaveSurvivalSettings.Pools[Math.Max(0, pool.SelectedIndex)];
            settings.Difficulty = WaveSurvivalSettings.Difficulties[Math.Max(0, difficulty.SelectedIndex)];
            settings.ArenaGame = WaveSurvivalSettings.ArenaGames[Math.Max(0, arenaGame.SelectedIndex)];
            settings.Arena = arena.Text.Trim();
            settings.BossEvery = int.TryParse(bossEvery.Text.Trim(), out var b) ? Math.Clamp(b, 0, 50) : 5;
            settings.BreakSeconds = int.TryParse(breakSeconds.Text.Trim(), out var s) ? Math.Clamp(s, 10, 600) : 45;
            settings.Seed = int.TryParse(seed.Text.Trim(), out var sd) ? Math.Max(0, sd) : 0;
            saved = true;
            window.DialogResult = true;
        };
        window.ShowDialog();
        return saved;
    }

    private static ComboBox Combo(string[] items, int selected)
    {
        var box = new ComboBox { MinWidth = 220, Margin = new Thickness(0, 2, 0, 4) };
        foreach (var i in items) box.Items.Add(i);
        box.SelectedIndex = Math.Max(0, selected);
        return box;
    }

    private static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0, 6, 4, 0), VerticalAlignment = VerticalAlignment.Center };

    private static StackPanel Row(params UIElement[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var i in items) row.Children.Add(i);
        return row;
    }
}
