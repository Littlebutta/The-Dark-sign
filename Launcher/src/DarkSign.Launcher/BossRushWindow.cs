using System.Windows;
using System.Windows.Controls;
using DarkSign.Core;

namespace DarkSign.Launcher;

/// <summary>
/// The profile's boss rush: which bosses (Dark Souls III, Elden Ring or both) and the seed of the order. The game
/// starts the rush by itself once the character is loaded, no menu needed; nothing is rebuilt between runs.
/// </summary>
internal static class BossRushWindow
{
    private static readonly (string Mode, string Text)[] Modes =
    [
        ("Off", "Off: the normal game"),
        ("Ds3", "Dark Souls III bosses"),
        ("EldenRing", "Elden Ring bosses"),
        ("Both", "Both games' bosses"),
    ];

    /// <summary>True when saved (settings changed in place).</summary>
    public static bool Show(Window owner, string profileName, BossRushSettings settings)
    {
        var mode = new ComboBox { MinWidth = 260, Margin = new Thickness(0, 4, 0, 8) };
        foreach (var (_, text) in Modes) mode.Items.Add(text);
        mode.SelectedIndex = Math.Max(0, Array.FindIndex(Modes, m => string.Equals(m.Mode, settings.Mode, StringComparison.OrdinalIgnoreCase)));
        var seedBox = new TextBox { Text = (settings.Seed > 0 ? settings.Seed : BossRushSettings.NewSeed()).ToString(), MinWidth = 160 };
        var reroll = new Button { Content = "New run (new order)", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(8, 2, 8, 2) };
        reroll.Click += (_, _) => seedBox.Text = BossRushSettings.NewSeed().ToString();
        var seedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
        seedRow.Children.Add(new TextBlock { Text = "Seed ", VerticalAlignment = VerticalAlignment.Center });
        seedRow.Children.Add(seedBox);
        seedRow.Children.Add(reroll);

        var save = new Button { Content = "Save", IsDefault = true, Padding = new Thickness(16, 4, 16, 4), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        var panel = new StackPanel { Margin = new Thickness(16), MinWidth = 420 };
        panel.Children.Add(new TextBlock { Text = $"Profile \"{profileName}\"", FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "Boss rush: once your character is loaded you are taken from boss room to boss room in a random order. " +
                   "Walk through each fog wall to begin the fight; when the boss falls you go on to the next, and if you die " +
                   "you go back into the same room. Progress is kept when you quit. The same seed gives the same order " +
                   "(give it to co-op partners); a new seed starts a new run. Beaten bosses come back in this character's " +
                   "world, so use a profile of its own for the boss rush. You can also start or end a rush in game, at any Site " +
                   "of Grace or from the Fire Keeper in the Roundtable Hold.",
            TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Opacity = 0.8, Margin = new Thickness(0, 4, 0, 8),
        });
        panel.Children.Add(new TextBlock { Text = "Bosses" });
        panel.Children.Add(mode);
        panel.Children.Add(seedRow);
        panel.Children.Add(save);

        var window = new Window
        {
            Style = Theme.WindowStyle,
            Title = "Boss rush",
            Owner = owner,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var saved = false;
        save.Click += (_, _) =>
        {
            settings.Mode = Modes[Math.Max(0, mode.SelectedIndex)].Mode;
            settings.Seed = long.TryParse(seedBox.Text.Trim(), out var s) && s > 0 ? s : BossRushSettings.NewSeed();
            saved = true;
            window.DialogResult = true;
        };
        window.ShowDialog();
        return saved;
    }
}
