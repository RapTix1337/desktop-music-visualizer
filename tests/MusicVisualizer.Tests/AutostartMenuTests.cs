using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>The switch in the menu. Its entry goes to a place of its own, never to what really starts with Windows.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public class AutostartMenuTests : IDisposable
{
    private const string Program = @"D:\My Programs\MusicVisualizer.exe", Name = "MusicVisualizer";

    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;
    private readonly TestStart _place = new();

    public void Dispose()
    {
        _place.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public void It_is_off_until_the_user_switches_it_on() => WithMenu(menu =>
    {
        var row = menu.AutostartSwitch;
        Assert.False(row.IsChecked);
        Assert.Null(Microsoft.Win32.Registry.CurrentUser.OpenSubKey(_place.Path)); // looking has not written anything

        Click(row);
        Assert.True(row.IsChecked);
        Assert.True(menu.IsVisible);
        Assert.Equal($"\"{Program}\"", _place.Commands.GetValue(Name));
        Pump(0.1);
        Save(menu, "menu-autostart.png");

        foreach (var (mark, on) in new[] { ((byte)3, false), ((byte)2, true) })
        {
            menu.Toggle();
            _place.Marks.SetValue(Name, new byte[] { mark, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }); // the task manager, while the menu is closed
            Pump(0.4); // sooner a click on the icon only closes it
            menu.Toggle();
            Assert.Equal(on, row.IsChecked); // at once
        }

        Click(row);
        Assert.False(row.IsChecked);
        Assert.Empty(_place.Commands.GetValueNames());
        Pump(1.2);
        Assert.False(row.IsChecked);
    });

    [Fact]
    public void It_follows_the_task_manager_while_the_menu_is_open() => WithMenu(menu =>
    {
        var row = menu.AutostartSwitch;
        Click(row);
        _place.Marks.SetValue(Name, new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        Assert.InRange(SecondsUntil(() => row.IsChecked == false), 0, 2);
        _place.Marks.SetValue(Name, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
        Assert.InRange(SecondsUntil(() => row.IsChecked == true), 0, 2);
    });

    [Fact]
    public void It_goes_back_if_windows_refuses() => WithMenu(menu =>
    {
        using (AutostartTests.Refuse(_place.Commands)) Click(menu.AutostartSwitch);
        Assert.False(menu.AutostartSwitch.IsChecked);
        Assert.True(menu.IsVisible);
        Assert.Empty(_place.Commands.GetValueNames());
    });

    [Fact]
    public void The_whole_row_above_exit_reacts() => WithMenu(menu =>
    {
        var row = menu.AutostartSwitch;
        var exit = Find<Button>(menu, b => Equals(b.Content, "Exit"))!;
        Assert.Equal(On(menu.VisibleButton).Bottom, On(row).Y);
        Assert.Equal(On(row).Bottom, On(exit).Y);
        Assert.Equal((On(exit).X, On(exit).Width, On(exit).Height), (On(row).X, On(row).Width, On(row).Height));

        for (var x = 1.0; x < row.ActualWidth; x += 4)
            foreach (var y in new[] { 1, row.ActualHeight / 2, row.ActualHeight - 1 })
            {
                if ((x < 6 || x > row.ActualWidth - 6) && y != row.ActualHeight / 2) continue; // round corners
                var at = row.TranslatePoint(new(x, y), menu);
                var hit = menu.InputHitTest(at) as DependencyObject;
                while (hit is not null and not ButtonBase) hit = VisualTreeHelper.GetParent(hit);
                Assert.True(hit == row, $"({x}, {y}) belongs to {hit}");
            }

        row.Focus();
        PressSpace(row);
        Assert.True(row.IsChecked);
        Assert.Equal($"\"{Program}\"", _place.Commands.GetValue(Name));
        PressSpace(row);
        Assert.False(row.IsChecked);
        Assert.True(menu.IsVisible);
    });

    [Fact]
    public void It_can_be_used_while_colours_are_mixed() => WithMenu(menu =>
    {
        Click((RadioButton)menu.ThemeTiles.Children[^1]);
        Assert.True(menu.Editor.IsVisible);
        Assert.True(menu.AutostartSwitch.IsEnabled);
        Click(menu.AutostartSwitch);
        Assert.True(menu.AutostartSwitch.IsChecked);
        Assert.True(menu.Editor.IsVisible);
    });

    private void WithMenu(Action<MenuWindow> test) => Run(() =>
    {
        using var visualizer = new Visualizer(Path.Combine(_folder, "settings.json"));
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), _place.For(Program), NoUpdates);
        menu.Toggle();
        Pump(0.6);
        test(menu);
        menu.Close();
    });

    private static void Click(ToggleButton button)
    {
        button.IsChecked = button.IsChecked != true;
        Desktop.Click(button);
    }

    private static void Click(RadioButton tile) => Desktop.Click(tile);

    private static void PressSpace(UIElement element)
    {
        SecondsUntil(() => System.Windows.Input.Mouse.LeftButton == MouseButtonState.Released); // while the user holds it, buttons ignore the space bar
        var source = PresentationSource.FromVisual(element)!;
        foreach (var what in new[] { Keyboard.KeyDownEvent, Keyboard.KeyUpEvent })
            element.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space) { RoutedEvent = what });
    }
}
