using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>Where the picture, the menu and the frame for moving appear.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public class PlaceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;
    private string SettingsFile => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "Program": "Spotify.exe", "Visible": true }""")] // written by the first version
    public void It_starts_small_in_the_bottom_right_corner(string? saved) => Run(() =>
    {
        if (saved is not null) File.WriteAllText(SettingsFile, saved);
        var main = MainScreen();
        int width = Pixels(480), height = Pixels(90), gap = Pixels(12);
        var corner = new Area(main.Work.Right - gap - width, main.Work.Bottom - gap - height, width, height);

        using var visualizer = new Visualizer(SettingsFile);

        Assert.Equal(corner, visualizer.Picture);
        Assert.Equal(corner, Bounds(Overlays().Single()));

        int Pixels(double length) => (int)Math.Round(length * main.Scale);
    });

    [Fact]
    public void Everything_chosen_survives_a_restart_on_every_screen() => Run(() =>
    {
        foreach (var screen in Screens.All())
        {
            var place = new Area(screen.Work.X + 311, screen.Work.Y + 207, 523, 171);
            using (var first = new Visualizer(SettingsFile))
            {
                first.Use(StyleName.Mirror);
                first.Use(ColourName.Ice);
                first.MoveTo(place, screen);
                first.KeepPlace(withSize: true);
            }
            using var again = new Visualizer(SettingsFile);
            Assert.Equal(place, Bounds(Overlays().Single()));
            Assert.Equal(screen, again.Screen);
            Assert.Equal((StyleName.Mirror, ColourName.Ice), (again.Settings.Style, again.Settings.Colours));
        }
    });

    [Fact]
    public void It_waits_on_the_main_screen_until_its_own_screen_is_back() => Run(() =>
    {
        var main = MainScreen();
        var other = Imagined(main);
        IReadOnlyList<ScreenInfo> plugged = [main, other];
        var place = new Area(other.Work.X + 500, other.Work.Y + 300, 700, 250);
        using (var visualizer = new Visualizer(SettingsFile, null, () => plugged))
        {
            visualizer.MoveTo(place, other);
            visualizer.KeepPlace(withSize: true);
            var saved = File.ReadAllText(SettingsFile);

            Plug(main);
            Assert.Equal(main, visualizer.Screen);
            Assert.True(main.Work.Contains(visualizer.Picture));
            Assert.Equal((560, 200), (visualizer.Picture.Width, visualizer.Picture.Height)); // as big as before to the eye
            Assert.Equal(saved, File.ReadAllText(SettingsFile));

            visualizer.Use(StyleName.Ring);
            visualizer.Use(ColourName.White);
            Assert.Equal(main, visualizer.Screen);

            Plug(main, other);
            Assert.Equal(other, visualizer.Screen);
            Assert.True(other.Work.Contains(visualizer.Picture));
            visualizer.Use(StyleName.Bars);
            Assert.Equal(place, visualizer.Picture);

            Plug(); // no screen at all for a moment
            Assert.Equal(place, visualizer.Picture);
            Plug(main);
        }

        // not there when the program starts
        using var later = new Visualizer(SettingsFile, null, () => plugged);
        Assert.Equal(main, later.Screen);
        Plug(main, other);
        Assert.Equal(place, Bounds(Overlays().Single()));

        void Plug(params ScreenInfo[] screens)
        {
            plugged = screens;
            ScreensHaveChanged();
        }
    });

    [Theory]
    [InlineData(480, 90, 1, 1, true)]     // almost in the corner
    [InlineData(220, 1250, 1, 1, true)]   // high at the right edge: no room above
    [InlineData(3400, 1350, 0.5, 0.5, false)] // almost the whole screen: no room anywhere
    public void The_menu_leaves_the_picture_visible_if_there_is_room(double width, double height, double x, double y, bool room) => Run(() =>
    {
        var main = MainScreen();
        new Settings { Program = "MenuPlace.exe", Size = new(width, height), Spot = new(main.Id, x, y) }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var menu = Open(visualizer);

        Assert.True(main.Work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {main.Work}");
        Assert.Equal(room, !Sheets(menu).Overlaps(visualizer.Picture));
        if (!room) Assert.Equal((main.Work.Right, main.Work.Bottom), (Sheets(menu).Right, Sheets(menu).Bottom));

        // it does not come in front of the menu when its size changes
        foreach (var tile in new[] { StyleName.Ring, StyleName.Bars }) Click((RadioButton)menu.StyleTiles.Children[(int)tile]);
        var windows = TopToBottom();
        Assert.InRange(windows.IndexOf(Handle(menu)), 0, windows.IndexOf(Overlays().Single()));
        menu.Close();
    });

    [Fact]
    public void The_menu_fits_on_a_small_screen_with_many_programs() => Run(() =>
    {
        var main = MainScreen();
        var small = main with { Area = new(0, 0, 1280, 720), Work = new(0, 0, 1280, 672), Scale = 1 };
        var tones = Enumerable.Range(0, 7).Select(i => new Tone($"Crowd{i}.exe", 440)).ToList();
        using (var visualizer = new Visualizer(SettingsFile, null, () => [small]))
        {
            Pump(1.5);
            var menu = Open(visualizer);
            Assert.True(menu.Programs.Items.Count > 7);
            Assert.True(small.Work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {small.Work}");
            menu.Close();
        }
        tones.ForEach(t => t.Dispose());
    });

    [Theory]
    [InlineData(480, 90, 1, 1)]
    [InlineData(480, 90, 0, 0)]
    [InlineData(120, 40, 0, 0.5)]
    [InlineData(120, 1300, 1, 1)]
    [InlineData(9999, 9999, 0, 0)]
    public void All_of_the_frame_can_be_reached_everywhere(double width, double height, double x, double y) => Run(() =>
    {
        foreach (var screen in Screens.All())
        {
            new Settings { Program = "NotRunning.exe", Size = new(width, height), Spot = new(screen.Id, x, y) }.Save(SettingsFile);
            using var visualizer = new Visualizer(SettingsFile);
            var frame = new MoveFrame(visualizer);
            frame.Start();
            Pump(0.3);

            Assert.True(screen.Area.Contains(Bounds(frame)), $"{Bounds(frame)} is not inside {screen.Area}");
            var buttons = new[] { "Done", "Reset" }.Select(text => OnScreen(Find<Button>(frame, b => Equals(b.Content, text))!)).ToList();
            var squares = new[] { frame.TopLeft, frame.TopRight, frame.BottomLeft, frame.BottomRight }.Select(corner => OnScreen((System.Windows.FrameworkElement)corner.Child)).ToList();
            Assert.All(buttons.Concat(squares), part => Assert.True(screen.Work.Contains(part) && Bounds(frame).Contains(part), $"{part} cannot be reached on {screen.Work}"));
            Assert.All(squares, square => Assert.DoesNotContain(buttons, square.Overlaps));
            Assert.Equal(visualizer.Picture, OnScreen(frame.Inside));
            frame.Close();
        }

        static Area OnScreen(System.Windows.FrameworkElement element)
        {
            System.Windows.Point start = element.PointToScreen(new(0, 0)), end = element.PointToScreen(new(element.ActualWidth, element.ActualHeight));
            return new((int)Math.Round(start.X), (int)Math.Round(start.Y), (int)Math.Round(end.X) - (int)Math.Round(start.X), (int)Math.Round(end.Y) - (int)Math.Round(start.Y));
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void While_moving_it_is_visible_without_music_and_even_when_hidden(bool visible) => Run(() =>
    {
        var settings = new Settings { Program = "NotRunning.exe", Visible = visible };
        settings.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var frame = new MoveFrame(visualizer);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture, 70));
        Pump(0.5);
        Assert.False(visualizer.Showing);

        frame.Start();
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 0.5);
        Pump(1);
        using (var around = Screenshot(Around(visualizer.Picture, 70))) around.Save(Path.Combine(Pictures(), "move-frame.png"));
        var levels = new float[Bars.Count];
        visualizer.CopyLevels(levels);
        using (var picture = Screenshot(visualizer.Picture))
            Assert.Equal(StyleName.Bars, Look.Style(picture, visualizer.Screen.Scale, levels, Palette.Ember));

        Click(Find<Button>(frame, b => Equals(b.Content, "Done"))!);
        Assert.False(frame.IsVisible);
        Assert.InRange(SecondsUntil(() => !visualizer.Showing && !IsWindowVisible(Overlays().Single())), 0, 0.5);
        Assert.Equal(settings, Settings.Load(SettingsFile));
        frame.Close();
    });

    [Fact]
    public void Closing_the_frame_with_the_keyboard_is_the_same_as_Done() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var frame = new MoveFrame(visualizer);
        frame.Start();
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 0.5);

        PressAltF4(frame);
        Assert.False(frame.IsVisible);
        Assert.InRange(SecondsUntil(() => !visualizer.Showing), 0, 0.5);

        frame.Start();
        Assert.True(frame.IsVisible);
        frame.Stop();
    });

    [Fact]
    public void Closing_the_menu_with_the_keyboard_only_hides_it() => Run(() =>
    {
        using var visualizer = new Visualizer(SettingsFile);
        var menu = Open(visualizer);
        PressAltF4(menu);
        Assert.False(menu.IsVisible);
        Pump(0.3);
        menu.Toggle();
        Assert.True(menu.IsVisible);
        menu.Toggle();
    });

    [Fact]
    public void It_comes_to_the_front_again_when_a_game_has_changed_the_screen() => Run(() =>
    {
        var main = MainScreen();
        IReadOnlyList<ScreenInfo> screens = [main];
        new Settings { Program = "NotRunning.exe", Spot = new(main.Id, 0, 0) }.Save(SettingsFile); // this corner stays where it is
        using var visualizer = new Visualizer(SettingsFile, null, () => screens);
        var place = visualizer.Picture;
        visualizer.Pin(true);
        Pump(0.3);
        using var game = Backdrop.Show(place);
        SetWindowPos(game.Handle, -1, 0, 0, 0, 0, 0x13);
        Assert.False(InFront());

        screens = [main with { RefreshRate = main.RefreshRate + 1 }];
        ScreensHaveChanged();
        Assert.True(InFront());
        Assert.Equal(place, Bounds(Overlays().Single()));

        bool InFront() => TopToBottom() is var windows && windows.IndexOf(Overlays().Single()) < windows.IndexOf(game.Handle);
    });

    [Fact]
    public void The_frame_stays_behind_the_menu() => Run(() =>
    {
        using var visualizer = new Visualizer(SettingsFile);
        var frame = new MoveFrame(visualizer);
        var menu = new MenuWindow(visualizer, frame, NoAutostart, NoUpdates);
        frame.Start();
        Pump(0.2);
        menu.Toggle();
        Pump(0.4);
        foreach (var tile in new[] { StyleName.Ring, StyleName.Bars })
        {
            Click((RadioButton)menu.StyleTiles.Children[(int)tile]);
            var windows = TopToBottom();
            int[] order = [windows.IndexOf(Handle(menu)), windows.IndexOf(Handle(frame)), windows.IndexOf(Overlays().Single())];
            Assert.Equal(order.Order(), order);
        }
        menu.Toggle();
        frame.Stop();
    });

    [Fact]
    public void Losing_its_screen_ends_a_pull_and_keeps_the_remembered_place() => Run(() =>
    {
        var main = MainScreen();
        var other = Imagined(main);
        IReadOnlyList<ScreenInfo> plugged = [main, other];
        using var visualizer = new Visualizer(SettingsFile, null, () => plugged);
        visualizer.MoveTo(new(other.Work.X + 500, other.Work.Y + 300, 600, 113), other);
        visualizer.KeepPlace(withSize: false);
        var saved = File.ReadAllText(SettingsFile);
        var frame = new MoveFrame(visualizer);
        frame.Start();
        Pump(0.2);

        Button(frame.Inside, UIElement.MouseLeftButtonDownEvent);
        Assert.True(frame.IsMouseCaptured);
        plugged = [main];
        ScreensHaveChanged();
        Assert.False(frame.IsMouseCaptured);
        Button(frame, UIElement.MouseLeftButtonUpEvent);

        Assert.True(frame.IsVisible);
        Assert.Equal(main, visualizer.Screen);
        Assert.Equal(saved, File.ReadAllText(SettingsFile));
        frame.Stop();

        static void Button(UIElement on, RoutedEvent what) => on.RaiseEvent(new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = what });
    });

    /// <summary>A screen right of the main one that does not have to exist.</summary>
    private static ScreenInfo Imagined(ScreenInfo main) =>
        new(@"\\?\DISPLAY#TEST01#1#{0}", new(main.Area.Right, 0, 2560, 1440), new(main.Area.Right, 0, 2560, 1380), 1.25, 60, false);

    /// <summary>What Windows sends in this case.</summary>
    private static void ScreensHaveChanged() => SendMessageW(Overlays().Single(), 0x7E, 0, 0);

    private static void PressAltF4(Window window) => SendMessageW(Handle(window), 0x112, 0xF060, 0);

    private static MenuWindow Open(Visualizer visualizer)
    {
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(1);
        return menu;
    }
}
