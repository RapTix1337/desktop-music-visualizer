using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>The hotkey with the real keyboard: choosing it in the settings and pressing it while another window is in front.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public sealed class HotkeyMenuTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;
    private string SettingsFile => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void It_hides_and_shows_at_once_and_leaves_the_window_in_front_alone() => Run(() =>
    {
        new Settings { Program = "HotkeyTone.exe", Hotkey = Hotkey.Parse("F24") }.Save(SettingsFile);
        using var tone = new Tone("HotkeyTone.exe", 0, "", 60);
        using var visualizer = new Visualizer(SettingsFile);
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
        Assert.True(visualizer.HotkeyWorks);
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 6);
        var elsewhere = new Window { Width = 200, Height = 100, Left = 300, Top = 300, Title = "Elsewhere", ShowInTaskbar = false };
        elsewhere.Show();
        elsewhere.Activate();
        Pump(0.5);
        var inFront = GetForegroundWindow();
        for (var round = 0; round < 3; round++)
            foreach (var visible in new[] { false, true })
            {
                Keys.Press(0, [Keys.F24], whileHeld: () => Assert.InRange(SecondsUntil(() => visualizer.Showing == visible && IsWindowVisible(Overlays().Single()) == visible, 0.005), 0, 0.2));
                Assert.Equal(visible, Settings.Load(SettingsFile).Visible);
                Assert.Equal(inFront, GetForegroundWindow());
            }
        Keys.Press(0, [Keys.F24], repeats: 13); // holding it is pressing it once; an odd number, or all of them together would change nothing either
        Assert.False(visualizer.Settings.Visible);
        Keys.Press(0, [Keys.Ctrl, Keys.F24]); // these are other keys
        Assert.False(visualizer.Settings.Visible);
        elsewhere.Close();
        menu.Close();
    });

    [Fact]
    public void It_is_chosen_by_pressing_it() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.Save(SettingsFile);
        using var other = new GlobalHotkey(); // stands in for another program
        Assert.True(other.Use(Hotkey.Parse("Ctrl+Shift+F23")));
        var taken = 0;
        other.Pressed += () => taken++;
        using (var visualizer = new Visualizer(SettingsFile))
        {
            var menu = Open(visualizer);
            var window = Handle(menu);
            Assert.Equal(("Set hotkey", Visibility.Collapsed), (menu.HotkeyButton.Content, menu.ForgetHotkeyButton.Visibility));

            Choose(menu);
            Assert.Equal("Press keys…", menu.HotkeyButton.Content);
            Keys.Press(window, [Keys.Ctrl, Keys.Shift, Keys.F24], repeats: 5, whileHeld: () => Assert.Null(visualizer.Settings.Hotkey)); // only when it is let go
            Assert.Equal(("Ctrl+Shift+F24", Visibility.Visible), (menu.HotkeyButton.Content, menu.ForgetHotkeyButton.Visibility));
            Assert.Equal(Hotkey.Parse("Ctrl+Shift+F24"), Settings.Load(SettingsFile).Hotkey);
            Assert.True(visualizer.Settings.Visible); // choosing it is not pressing it
            PressesIt(Keys.Ctrl, Keys.Shift, Keys.F24);

            // refused: the old one stays, and the next keys can be tried right away
            var panel = On(menu.SettingsPanel);
            Choose(menu);
            Refused("Ctrl+Alt", Keys.Ctrl, 'C');
            Refused("cannot be", Keys.Ctrl, 0x08);
            Refused("F12", Keys.F12);
            Refused("Windows key", Keys.Windows, Keys.F13); // Windows itself may use it with others
            var typing = Enumerable.Range('A', 26).Concat(Enumerable.Range('0', 10)).Select(k => new Hotkey(true, true, false, k)).FirstOrDefault(h => GlobalHotkey.TypedBy(h) is not null);
            if (typing is not null) Refused($"types {GlobalHotkey.TypedBy(typing)}", Keys.Ctrl, Keys.Alt, typing.Key); // AltGr, not on every keyboard
            Refused("already used", Keys.Ctrl, Keys.Shift, 0x86); // F23, which does not even arrive here
            Assert.Equal(1, taken);
            Refused("Ctrl+Alt", Keys.Ctrl, 'C'); // another hint, so that the next one is new
            Keys.Press(window, [Keys.Ctrl, Keys.Shift, 0x86], firstOneFirst: true);
            Assert.Equal((2, "This hotkey is already used by Windows or another program."), (taken, menu.HotkeyHint.Text));
            Refused("already used", Keys.Alt, 0x73); // Alt+F4, which does
            Save(menu, "menu-hotkey-refused.png");
            Assert.Equal(panel, On(menu.SettingsPanel)); // it has not jumped
            Keys.Press(window, [Keys.Escape], repeats: 5);
            Assert.True(menu.SettingsPanel.IsVisible); // Esc only ends the choosing
            Assert.Equal("Ctrl+Shift+F24", menu.HotkeyButton.Content);
            PressesIt(Keys.Ctrl, Keys.Shift, Keys.F24);

            // the one there is, a click elsewhere and closing all end it without a change
            foreach (var end in new Action[] { () => Keys.Press(window, [Keys.Ctrl, Keys.Shift, Keys.F24]), () => menu.TransparencySlider.Focus(), () => PressMouse(menu.HotkeyHint), () => Click(menu.CloseButton) })
            {
                Choose(menu);
                end();
                Pump(0.1);
                Assert.Equal("Ctrl+Shift+F24", menu.HotkeyButton.Content);
                Assert.True(visualizer.Settings.Visible);
            }
            Click(menu.SettingsButton);
            Pump(0.2);

            // another one takes its place
            Choose(menu);
            Keys.Press(window, [Keys.Ctrl, Keys.Alt, Keys.Shift, 0x2D], firstOneFirst: true); // one of the longest names
            Assert.Equal("Ctrl+Alt+Shift+Insert", menu.HotkeyButton.Content);
            Pump(0.1);
            Save(menu, "menu-hotkey.png");
            var label = new TextBlock { Text = menu.HotkeyLabel.Text, FontFamily = menu.FontFamily, FontSize = menu.FontSize };
            label.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            var room = menu.HotkeyButton.TranslatePoint(new(), menu.HotkeyLabel).X;
            Assert.True(room > label.DesiredSize.Width, $"{room} is not enough room for the label, which needs {label.DesiredSize.Width}");
            Choose(menu);
            Keys.Press(window, [0x85]); // F22
            Keys.Press(0, [Keys.Ctrl, Keys.Shift, Keys.F24]);
            Assert.True(visualizer.Settings.Visible);
            PressesIt(0x85);
            menu.Close();

            void Refused(string why, params int[] keys)
            {
                Keys.Press(window, keys);
                Assert.Equal("Press keys…", menu.HotkeyButton.Content);
                Assert.Contains(why, menu.HotkeyHint.Text);
                Assert.Equal(Hotkey.Parse("Ctrl+Shift+F24"), visualizer.Settings.Hotkey);
            }

            void PressesIt(params int[] keys)
            {
                foreach (var visible in new[] { false, true })
                {
                    Keys.Press(0, keys);
                    Assert.Equal(visible, visualizer.Settings.Visible);
                }
            }
        }
        using (var again = new Visualizer(SettingsFile))
        {
            var menu = Open(again);
            Assert.Equal("F22", menu.HotkeyButton.Content);
            Keys.Press(0, [0x85]);
            Assert.False(again.Settings.Visible);
            Keys.Press(0, [0x85]);
            Click(menu.ForgetHotkeyButton);
            Assert.Equal(("Set hotkey", Visibility.Collapsed), (menu.HotkeyButton.Content, menu.ForgetHotkeyButton.Visibility));
            Assert.Null(Settings.Load(SettingsFile).Hotkey);
            Keys.Press(0, [0x85]);
            Assert.True(again.Settings.Visible);
            menu.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void It_also_hides_what_is_only_there_as_a_preview(bool visible) => Run(() =>
    {
        new Settings { Program = "NotRunning.exe", Visible = visible, Hotkey = Hotkey.Parse("F24") }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var frame = new MoveFrame(visualizer);
        var menu = new MenuWindow(visualizer, frame, NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(0.4);
        Click(menu.SettingsButton);
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 1);
        foreach (var shown in new[] { false, true, false, true })
        {
            Keys.Press(0, [Keys.F24]);
            Assert.InRange(SecondsUntil(() => visualizer.Showing == shown), 0, 0.2);
            Assert.True(menu.SettingsPanel.IsVisible);
        }
        Click(menu.CloseButton);
        Assert.InRange(SecondsUntil(() => !visualizer.Showing), 0, 1); // nothing plays
        Assert.True(visualizer.Settings.Visible); // what was seen last

        // while it is being moved: that ends as well
        visualizer.Show(visible);
        frame.Start();
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 1);
        Keys.Press(0, [Keys.F24]);
        Assert.InRange(SecondsUntil(() => !visualizer.Showing), 0, 0.2);
        Assert.False(frame.IsVisible || visualizer.Settings.Visible);
        menu.Close();
    });

    [Fact]
    public void One_that_is_taken_is_kept_and_tried_again() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe", Hotkey = Hotkey.Parse("F24") }.Save(SettingsFile);
        var other = new GlobalHotkey();
        Assert.True(other.Use(Hotkey.Parse("F24")));
        using var visualizer = new Visualizer(SettingsFile);
        Assert.False(visualizer.HotkeyWorks);
        var menu = Open(visualizer);
        Assert.Equal("F24", menu.HotkeyButton.Content);
        Assert.Contains("already used", menu.HotkeyHint.Text);
        menu.Toggle();
        other.Dispose();
        Pump(0.4);
        menu.Toggle();
        Assert.True(visualizer.HotkeyWorks);
        Assert.DoesNotContain("already used", menu.HotkeyHint.Text);
        menu.Close();
    });

    [Fact]
    public void It_works_while_colours_are_being_mixed() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe", Hotkey = Hotkey.Parse("F24") }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var menu = Open(visualizer);
        Click((RadioButton)menu.ThemeTiles.Children[^1]); // New
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 1);
        foreach (var shown in new[] { false, true })
        {
            Keys.Press(0, [Keys.F24]);
            Assert.InRange(SecondsUntil(() => visualizer.Showing == shown), 0, 0.2);
            Assert.True(menu.EditorPanel.IsVisible); // what has been mixed is not lost
        }
        menu.Close();
    });

    private static void PressMouse(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent });

    private static MenuWindow Open(Visualizer visualizer)
    {
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(0.5);
        Click(menu.SettingsButton);
        Pump(0.2);
        return menu;
    }

    private static void Choose(MenuWindow menu)
    {
        if (!menu.SettingsPanel.IsVisible) Click(menu.SettingsButton);
        Pump(0.1);
        Click(menu.HotkeyButton);
    }
}
