using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>What the menu says about updates, and its last line.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public class UpdatesMenuTests : UpdatesTest
{
    private string SettingsFile => Path.Combine(_packages, "settings.json");

    [Fact]
    public void Without_an_installation_there_is_nothing_to_switch() => WithMenu(NoUpdates, menu =>
    {
        Assert.False(menu.UpdatesSwitch.IsVisible);
        Assert.False(menu.UpdateButton.IsVisible);
        Assert.True(menu.AutostartSwitch.IsVisible);
        Assert.Equal(On(menu.SettingsButton).Bottom, On(Exit(menu)).Y);
    });

    [Fact]
    public void The_switch_is_on_until_the_user_switches_it_off()
    {
        using var updates = Installed("1.0.0");
        updates.Automatic = true;
        WithMenu(updates, menu =>
        {
            var row = menu.UpdatesSwitch;
            Assert.True(On(menu.SettingsPanel).Contains(On(row)));
            Assert.Equal(On(menu.AutostartSwitch).Bottom, On(row).Y);
            Assert.True(row.IsChecked);

            Click(row);
            Assert.False(row.IsChecked);
            Assert.False(updates.Automatic);
            Assert.False(Settings.Load(SettingsFile).AutomaticUpdates);
            Pump(0.3);
            var before = _github.Asked.Count;
            Pump(1);
            Assert.Equal(before, _github.Asked.Count);
            Assert.False(row.IsChecked);
            Assert.True(menu.IsVisible);

            Click(row);
            Assert.True(row.IsChecked);
            Assert.True(Settings.Load(SettingsFile).AutomaticUpdates);
            Assert.InRange(SecondsUntil(() => _github.Asked.Count > before), 0, 2);
        });
    }

    [Fact]
    public void A_new_version_appears_above_exit_while_the_menu_is_open()
    {
        using var updates = Installed("1.0.0");
        updates.Automatic = true;
        WithMenu(updates, menu =>
        {
            Assert.False(menu.UpdateButton.IsVisible);
            _github.Publish("1.1.0");
            Assert.InRange(SecondsUntil(() => menu.UpdateButton.IsVisible), 0, 5);
            Pump(0.3);
            Assert.Equal((On(menu.SettingsButton).Bottom, On(Exit(menu)).Y), (On(menu.UpdateButton).Y, On(menu.UpdateButton).Bottom));
            Assert.NotNull(Find<TextBlock>(menu.UpdateButton, t => t.Text == "Restart to update"));
            Assert.NotNull(Find<TextBlock>(menu.UpdateButton, t => t.Text == "1.1.0"));
            Assert.True(MainScreen().Work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {MainScreen().Work}");
            Save(menu, "menu-update.png");

            Desktop.Click(menu.UpdateButton); // the updater is missing here
            Assert.True(menu.IsVisible);
        });
    }

    [Fact]
    public void A_version_that_waits_is_offered_even_when_switched_off()
    {
        File.WriteAllBytes(Path.Combine(_packages, FakeGithub.FileName("1.1.0")), FakeGithub.Package("1.1.0"));
        new Settings { AutomaticUpdates = false }.Save(SettingsFile);
        using var updates = Installed("1.0.0");
        WithMenu(updates, menu =>
        {
            Assert.False(menu.UpdatesSwitch.IsChecked);
            Assert.True(menu.UpdateButton.IsVisible);
        });
        Assert.Empty(_github.Asked);
    }

    [Fact]
    public void The_last_line_shows_version_copyright_and_licences() => WithMenu(NoUpdates, menu =>
    {
        var line = menu.Footer;
        Assert.True(On(line).Y >= On(Exit(menu)).Bottom);
        Assert.Equal($"Version {typeof(Updates).Assembly.GetName().Version!.ToString(3)}", menu.VersionText.Text);
        var right = Find<TextBlock>(line, t => t != menu.VersionText)!;
        var link = right.Inlines.OfType<Hyperlink>().Single();
        Assert.Equal("© 2026 RapTix1337 · Licences", string.Concat(right.Inlines.Concat(link.Inlines).OfType<Run>().Select(r => r.Text)));
        Assert.True(On(menu.VersionText).Right < On(right).X, "the two overlap");
        var usual = ((System.Windows.Media.SolidColorBrush)link.Foreground).Color;
        link.Focus();
        Assert.True(link.IsKeyboardFocused);
        Assert.NotEqual(usual, ((System.Windows.Media.SolidColorBrush)link.Foreground).Color); // or nobody would see where the keyboard is
        var notices = File.ReadAllText(MenuWindow.Notices);
        foreach (var part in new[] { "RapTix1337", "Velopack", "Vortice", "SharpGen", ".NET", "Microsoft" }) Assert.Contains(part, notices);
    });

    [Fact]
    public void On_a_small_screen_the_last_line_can_still_be_reached()
    {
        File.WriteAllBytes(Path.Combine(_packages, FakeGithub.FileName("1.1.0")), FakeGithub.Package("1.1.0"));
        using var updates = Installed("1.0.0");
        var small = new ScreenInfo("small", new(0, 0, 1280, 720), new(0, 0, 1280, 672), 1, 60, true);
        WithMenu(updates, menu =>
        {
            var sheets = Sheets(menu);
            Assert.True(sheets.Height <= small.Work.Height * System.Windows.Media.VisualTreeHelper.GetDpi(menu).DpiScaleY, $"{sheets} is too high");
            menu.MenuScroll.ScrollToEnd();
            Pump(0.2);
            var room = On(menu.MenuScroll);
            foreach (var part in new FrameworkElement[] { menu.SettingsButton, menu.UpdateButton, Exit(menu), menu.Footer })
                Assert.True(room.Contains(On(part)), $"{part.Name} at {On(part)} is outside {room}");
            foreach (var part in new FrameworkElement[] { menu.CloseButton, menu.LayoutTiles, menu.ChangeSwitch, menu.AutostartSwitch, menu.UpdatesSwitch })
            {
                part.BringIntoView();
                Pump(0.1);
                Assert.True(On(menu.SettingsScroll).Contains(On(part)), $"{part.Name} at {On(part)} is outside {On(menu.SettingsScroll)}");
            }
            Save(menu, "menu-update-small.png");
        }, () => [small]);
    }

    private void WithMenu(Updates updates, Action<MenuWindow> test, Func<IReadOnlyList<ScreenInfo>>? screens = null) => Run(() =>
    {
        using var visualizer = screens is null ? new Visualizer(SettingsFile) : new Visualizer(SettingsFile, null, screens);
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, updates);
        menu.Toggle();
        Desktop.Click(menu.SettingsButton);
        Pump(0.6);
        test(menu);
        menu.Close();
    });

    private static Button Exit(MenuWindow menu) => Find<Button>(menu, b => Equals(b.Content, "Exit"))!;

    private static void Click(ToggleButton button)
    {
        button.IsChecked = button.IsChecked != true;
        Desktop.Click(button);
    }
}
