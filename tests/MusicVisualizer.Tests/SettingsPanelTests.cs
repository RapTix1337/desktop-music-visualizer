using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>The panel to the left of the menu. What its switches do is tested elsewhere.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public class SettingsPanelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void It_opens_beside_the_menu_and_closes_in_three_ways() => WithMenu(menu =>
    {
        var before = On(menu.MenuPanel);
        Assert.False(menu.SettingsPanel.IsVisible);
        foreach (var close in new Action[] { () => Click(menu.CloseButton), () => Click(menu.SettingsButton), () => PressEscape(menu) })
        {
            Click(menu.SettingsButton);
            Pump(0.2);
            Assert.True(menu.SettingsPanel.IsVisible && menu.SettingsButton.IsChecked == true);
            Assert.Equal(before, On(menu.MenuPanel)); // the menu does not jump
            Assert.True(On(menu.SettingsPanel).Right <= before.X && On(menu.SettingsPanel).Bottom == before.Bottom);
            Assert.True(MainScreen().Work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {MainScreen().Work}");
            menu.CloseButton.Focus();
            close();
            Pump(0.1);
            Assert.False(menu.SettingsPanel.IsVisible || menu.SettingsButton.IsChecked == true);
            Assert.True(menu.IsVisible && menu.IsKeyboardFocusWithin); // or the next Esc would reach nobody
        }
        PressEscape(menu);
        Assert.False(menu.IsVisible);
    });

    [Fact]
    public void A_click_elsewhere_closes_both() => WithMenu(menu =>
    {
        Click(menu.SettingsButton);
        var elsewhere = new Window { Width = 200, Height = 100, Left = 300, Top = 300, Title = "Elsewhere", ShowInTaskbar = false };
        elsewhere.Show();
        elsewhere.Activate();
        Pump(0.5);
        Assert.False(menu.IsVisible);
        menu.Toggle();
        Pump(0.3);
        Assert.True(menu.IsVisible);
        Assert.False(menu.SettingsPanel.IsVisible);
        elsewhere.Close();
    });

    [Fact]
    public void Only_one_panel_is_open_at_a_time() => WithMenu(menu =>
    {
        Click(menu.SettingsButton);
        Pump(0.2);
        var menuAt = On(menu.MenuPanel);
        Click((RadioButton)menu.ThemeTiles.Children[^1]); // New
        Pump(0.2);
        Assert.True(menu.EditorPanel.IsVisible);
        Assert.False(menu.SettingsPanel.IsVisible || menu.SettingsButton.IsChecked == true || menu.SettingsButton.IsEnabled);
        Assert.Equal(menuAt, On(menu.MenuPanel));
        PressEscape(menu);
        Assert.True(menu.IsVisible && menu.SettingsButton.IsEnabled);
        Assert.False(menu.EditorPanel.IsVisible || menu.SettingsPanel.IsVisible);
    });

    private void WithMenu(Action<MenuWindow> test) => Run(() =>
    {
        var file = Path.Combine(_folder, "settings.json");
        new Settings { Program = "NotRunning.exe" }.Save(file);
        using var visualizer = new Visualizer(file);
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(0.6);
        test(menu);
        menu.Close();
    });

    private static void PressEscape(MenuWindow menu) =>
        ((UIElement)(Keyboard.FocusedElement as UIElement ?? menu)).RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu)!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
}
