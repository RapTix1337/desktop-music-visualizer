using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;
using Theme = MusicVisualizer.Core.Theme;

namespace MusicVisualizer.Tests;

/// <summary>Mixes colours and sets the sensitivity in the real menu, without the mouse. See <see cref="MouseTests"/> for that.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public sealed class ThemeTests : IDisposable
{
    private static readonly Theme Lagoon = new("Lagoon", [new(0x7d, 0xf9, 0xd0), new(0x2b, 0xb7, 0xff), new(0x7a, 0x5c, 0xff)]);
    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;
    private string SettingsFile => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void A_mixed_theme_is_kept_and_is_there_after_a_restart() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe", Colours = ColourName.Ice }.Save(SettingsFile);
        using (var visualizer = new Visualizer(SettingsFile))
        {
            var (menu, editor) = Open(visualizer);
            Click(Tile(menu, "New"));
            Assert.Equal(("Theme 1", 4), (editor.NameBox.Text, editor.Colours.Children.Count)); // three colours and the plus
            editor.NameBox.Text = " My colours ";
            editor.HexBox.Text = "#ff8800";
            Click(Chip(editor, 2));
            editor.HueSlider.Value = 200;
            for (var i = 0; i < 60; i++) Press(editor.Field, i % 2 == 0 ? Key.Right : Key.Down);
            var mixed = editor.Draft.Colours;
            Assert.Equal(new Rgb(0xff, 0x88, 0), mixed[0]);
            Assert.Equal(Palette.Fixed(ColourName.Ice)!.Stops[1], mixed[1]);
            Assert.InRange(Hsv.From(mixed[2]).Hue, 199, 201);
            Pump(0.1); // until all of it has been drawn
            Save(menu, "theme-editor.png");
            Click(Button(editor, "Save"));
            Pump(0.1);
            Assert.False(editor.IsVisible);
            Assert.Equal(["My colours"], Checked(menu));
            Assert.Equal("My colours", visualizer.Settings.ChosenTheme);
            Assert.Equal(mixed, visualizer.Settings.Themes.Single().Colours);
            menu.Close();

            using var again = new Visualizer(Copy());
            Assert.Equal(mixed, again.Colours.Stops);
            Assert.Equal(["My colours"], Checked(Open(again).Menu));
        }
    });

    [Fact]
    public void The_strip_shows_the_hue_that_the_mouse_gets_there() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, editor) = Open(visualizer);
        Click(Tile(menu, "New"));
        var slider = editor.HueSlider;
        var track = Find<Track>(slider)!;
        for (var hue = 0; hue < 360; hue += 10)
        {
            slider.Value = hue;
            menu.UpdateLayout();
            var middle = track.Thumb.TranslatePoint(new(track.Thumb.ActualWidth / 2, 0), slider).X;
            slider.Value = hue < 180 ? 359 : 0; // the handle out of the way
            menu.UpdateLayout();
            var picture = new RenderTargetBitmap((int)slider.ActualWidth, (int)slider.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var copy = new DrawingVisual();
            using (var drawing = copy.RenderOpen()) drawing.DrawRectangle(new VisualBrush(slider), null, new(0, 0, slider.ActualWidth, slider.ActualHeight));
            picture.Render(copy);
            var pixel = new byte[4];
            picture.CopyPixels(new Int32Rect((int)middle, picture.PixelHeight / 2, 1, 1), pixel, 4, 0);
            var shown = Hsv.From(new(pixel[2], pixel[1], pixel[0])).Hue;
            Assert.True(Math.Abs((shown - hue + 540) % 360 - 180) < 3, $"{shown:F0} instead of {hue}");
        }
        menu.Close();
    });

    [Fact]
    public void Every_change_is_on_the_screen_at_once() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe", Style = StyleName.Mirror, Size = new(400, 200) }.WithTheme(new("One", [new(255, 0, 0)])).Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(visualizer.Picture);
        var (menu, editor) = Open(visualizer);
        Assert.False(visualizer.Showing); // there is no music
        Click(menu.EditButton);
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 0.5);

        // pulled without a pause for two seconds: the picture never shows a colour that is older than 0.2 seconds
        var watch = Stopwatch.StartNew();
        var history = new List<(double At, Palette Palette)> { (0, visualizer.Colours) };
        var oldest = 0.0;
        while (watch.Elapsed.TotalSeconds < 2)
        {
            for (var i = 0; i < 8; i++)
            {
                editor.HueSlider.Value = watch.Elapsed.TotalSeconds * 100;
                history.Add((watch.Elapsed.TotalSeconds, visualizer.Colours));
                Pump(0.005);
            }
            var levels = new float[Bars.Count];
            visualizer.CopyLevels(levels);
            var taken = watch.Elapsed.TotalSeconds;
            using var picture = Screenshot(visualizer.Picture);
            var recent = history.Where(h => h.At > taken - 1).Where((_, i) => i % 2 == 0).ToList();
            var shown = recent.MinBy(h => Look.Difference(picture, visualizer.Screen.Scale, StyleName.Mirror, levels, h.Palette));
            oldest = Math.Max(oldest, taken - shown.At);
        }
        Assert.InRange(oldest, 0, 0.2);

        var file = File.ReadAllBytes(SettingsFile);
        Press(editor.NameBox, Key.Escape);
        Assert.False(editor.IsVisible);
        Assert.True(menu.IsVisible); // Esc has ended the mixing only
        Assert.Equal(file, File.ReadAllBytes(SettingsFile));
        Assert.Equal([new Rgb(255, 0, 0)], visualizer.Colours.Stops);
        Pump(0.2);
        Assert.False(visualizer.Showing);
        menu.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Cancelling_brings_the_colours_back(bool escape) => Run(() =>
    {
        new Settings { Program = "ThemeTone.exe", Style = StyleName.Mirror }.WithTheme(Lagoon).Save(SettingsFile);
        using var tone = new Tone("ThemeTone.exe", 0);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(visualizer.Picture);
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 5);
        var (menu, editor) = Open(visualizer);
        var file = File.ReadAllBytes(SettingsFile);
        Click(Tile(menu, "New"));
        while (editor.RemoveButton.IsEnabled) Click(editor.RemoveButton);
        editor.HexBox.Text = "ff0000";
        Assert.InRange(SecondsUntilShown(visualizer, new([new(255, 0, 0)])), 0, 0.2);
        if (escape) Press(editor.HexBox, Key.Escape);
        else Click(Button(editor, "Cancel"));
        Assert.InRange(SecondsUntilShown(visualizer, Lagoon.Palette), 0, 1);
        Assert.Equal(file, File.ReadAllBytes(SettingsFile));
        Assert.Equal(["Lagoon"], Checked(menu));
        menu.Close();
    });

    /// <summary>For example a movement of the mouse that was already on its way when Esc was pressed.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nothing_is_mixed_any_more_afterwards(bool escape) => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.WithTheme(Lagoon).Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, editor) = Open(visualizer);
        Click(menu.EditButton);
        editor.Field.CaptureMouse();
        editor.HueSlider.Value = 100;
        Assert.NotEqual(Lagoon.Colours, visualizer.Colours.Stops);
        if (escape) Press(editor.Field, Key.Escape);
        else menu.Close(); // as Alt+F4 does
        Assert.False(editor.Field.IsMouseCaptured);
        editor.HueSlider.Value = 200;
        Assert.Equal(Lagoon.Colours, visualizer.Colours.Stops);
        Pump(0.2);
        Assert.False(visualizer.Showing);
        menu.Close();
    });

    [Fact]
    public void Discarded_colours_do_not_come_back_with_the_music() => Run(() =>
    {
        new Settings { Program = "ThemeTone.exe" }.WithTheme(new("Red", [new(255, 0, 0)])).Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(visualizer.Picture);
        var (menu, editor) = Open(visualizer);
        Click(menu.EditButton);
        editor.HexBox.Text = "#00ff00";
        Assert.InRange(SecondsUntil(() => Green() > 100), 0, 1);
        Press(editor.HexBox, Key.Escape);
        menu.Close();
        Assert.InRange(SecondsUntil(() => !visualizer.Showing), 0, 1);
        using var tone = new Tone("ThemeTone.exe", 0);
        Assert.InRange(SecondsUntil(() => visualizer.Showing, 0.002), 0, 8);
        var watch = Stopwatch.StartNew();
        var most = 0;
        while (watch.Elapsed.TotalSeconds < 1) most = Math.Max(most, Green());
        Assert.Equal(0, most);

        int Green()
        {
            using var picture = Screenshot(visualizer.Picture);
            var found = 0;
            for (var y = 0; y < picture.Height; y += 2)
                for (var x = 0; x < picture.Width; x += 2)
                    if (picture.GetPixel(x, y) is var p && p.G > Backdrop.Colour.G + 25) found++;
            return found;
        }
    });

    [Fact]
    public void Style_program_and_cover_may_change_while_mixing() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, editor) = Open(visualizer);
        Click(Tile(menu, "New"));
        editor.HexBox.Text = "#123456";
        var draft = editor.Draft.Colours;
        using var tone = new Tone("ThemeTone.exe", 0, "#20c0a0");
        visualizer.Listen("ThemeTone.exe");
        Click((RadioButton)menu.StyleTiles.Children[(int)StyleName.Ring]);
        Assert.InRange(SecondsUntil(() => visualizer.Cover != Palette.Ember), 0, 8);
        Assert.Equal(draft, editor.Draft.Colours);
        Assert.Equal(draft, visualizer.Colours.Stops);
        Assert.True(editor.IsVisible);
        Click(Button(editor, "Cancel"));
        Assert.Equal(visualizer.Cover, visualizer.Colours);
        Assert.Equal((StyleName.Ring, "ThemeTone.exe"), (Settings.Load(SettingsFile).Style, Settings.Load(SettingsFile).Program));
        menu.Close();
    });

    /// <summary>Without moving the mouse: the slider goes to wherever it is.</summary>
    [Fact]
    public void Pulling_the_sensitivity_is_saved_when_the_mouse_lets_go() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe", Sensitivity = 20 }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, _) = Open(visualizer);
        var slider = menu.SensitivitySlider;
        var steps = 0;
        slider.ValueChanged += (_, _) => { if (visualizer.Sensitivity != Settings.Load(SettingsFile).Sensitivity) steps++; };
        foreach (var from in new[] { 20, 80 }) // the mouse can be at one of them, but not at both
        {
            visualizer.Adjust(from);
            menu.Update();
            steps = 0;
            slider.RaiseEvent(Button(UIElement.PreviewMouseLeftButtonDownEvent));
            Assert.Equal(from, Settings.Load(SettingsFile).Sensitivity);
            Assert.Equal(visualizer.Sensitivity == from ? 0 : 1, steps);
            Find<Thumb>(slider)!.RaiseEvent(Button(UIElement.MouseLeftButtonUpEvent));
            Assert.Equal(visualizer.Sensitivity, Settings.Load(SettingsFile).Sensitivity);
            Assert.False(slider.Pulling);
        }
        menu.Close();

        static MouseButtonEventArgs Button(RoutedEvent what) => new(System.Windows.Input.Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = what };
    });

    [Fact]
    public void A_new_theme_begins_with_the_colours_of_the_cover() => Run(() =>
    {
        new Settings { Program = "ThemeTone.exe" }.Save(SettingsFile);
        using var tone = new Tone("ThemeTone.exe", 0, "#20c0a0");
        using var visualizer = new Visualizer(SettingsFile);
        Assert.InRange(SecondsUntil(() => visualizer.Cover != Palette.Ember), 0, 8);
        var (menu, editor) = Open(visualizer);
        Click(Tile(menu, "New"));
        Assert.Equal(visualizer.Cover.Stops, editor.Draft.Colours);
        Click(Button(editor, "Save"));
        Assert.Equal(visualizer.Cover.Stops, Settings.Load(SettingsFile).Themes.Single().Colours);
        menu.Close();
    });

    [Fact]
    public void Themes_can_be_changed_and_deleted() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.WithTheme(new("Candy", [new(255, 0, 128)])).WithTheme(Lagoon).Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, editor) = Open(visualizer);
        Click(menu.EditButton);
        Assert.Equal("Lagoon", editor.NameBox.Text);
        Assert.False(menu.ColourTiles.IsEnabled || menu.ThemeTiles.IsEnabled || menu.MoveButton.IsEnabled || menu.VisibleButton.IsEnabled || menu.SettingsButton.IsEnabled);
        Assert.True(menu.StyleTiles.IsEnabled && menu.Programs.IsEnabled && menu.SensitivitySlider.IsEnabled);

        // first to last, then two more
        Assert.False(editor.LeftButton.IsEnabled);
        Click(editor.RightButton);
        Click(editor.RightButton);
        Assert.False(editor.RightButton.IsEnabled);
        var (a, b, c) = (Lagoon.Colours[0], Lagoon.Colours[1], Lagoon.Colours[2]);
        Assert.Equal([b, c, a], editor.Draft.Colours);
        Click(Chip(editor, 3));
        editor.HexBox.Text = "#010203";
        Click(Chip(editor, 4));
        Assert.Equal([b, c, a, new Rgb(1, 2, 3), new Rgb(1, 2, 3)], editor.Draft.Colours);
        Assert.Equal(Theme.MostColours, editor.Colours.Children.Count); // no plus any more
        Click(Chip(editor, 1));
        Click(editor.RemoveButton);
        editor.NameBox.Text = "CANDY";
        Click(Button(editor, "Save"));
        var saved = Settings.Load(SettingsFile);
        Assert.Equal(("CANDY 2", "Candy, CANDY 2"), (saved.ChosenTheme, string.Join(", ", saved.Themes.Select(t => t.Name))));
        Assert.Equal([b, a, new Rgb(1, 2, 3), new Rgb(1, 2, 3)], saved.Themes[1].Colours);

        Click(Tile(menu, "Candy"));
        Click(menu.EditButton);
        Assert.False(editor.RemoveButton.IsEnabled); // the only one
        Click(editor.DeleteButton);
        Assert.Equal(2, Settings.Load(SettingsFile).Themes.Count);
        Assert.Equal("Really delete?", editor.DeleteButton.Content);
        Click(editor.DeleteButton); // nobody has read the question so fast
        Assert.Equal((2, "Really delete?"), (Settings.Load(SettingsFile).Themes.Count, editor.DeleteButton.Content));
        Pump(0.6);
        Click(editor.DeleteButton);
        Assert.False(editor.IsVisible);
        saved = Settings.Load(SettingsFile);
        Assert.Equal((null, ColourName.AlbumCover, "CANDY 2"), (saved.ChosenTheme, saved.Colours, saved.Themes.Single().Name));
        Assert.Equal(["Album cover"], Checked(menu));
        Assert.Equal(Visibility.Hidden, menu.EditButton.Visibility);

        // a question that was not answered is asked again
        Click(Tile(menu, "CANDY 2"));
        Click(menu.EditButton);
        Click(editor.DeleteButton);
        Click(Button(editor, "Cancel"));
        Click(menu.EditButton);
        Pump(0.6);
        Click(editor.DeleteButton);
        Assert.Single(Settings.Load(SettingsFile).Themes);
        menu.Close();
    });

    [Fact]
    public void Mixing_goes_on_while_the_user_is_somewhere_else() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, editor) = Open(visualizer);
        var elsewhere = new Window { Width = 200, Height = 100, Left = 300, Top = 300, Title = "Elsewhere", ShowInTaskbar = false };
        Click(Tile(menu, "New"));
        editor.HexBox.Text = "#123456";
        elsewhere.Show();
        elsewhere.Activate();
        Pump(0.5);
        Assert.False(menu.IsActive);
        Assert.True(menu.IsVisible && editor.IsVisible && visualizer.Showing);
        Assert.Equal(new Rgb(0x12, 0x34, 0x56), editor.Draft.Colours[0]);
        menu.Toggle(); // the icon beside the clock
        Assert.True(menu.IsVisible && editor.IsVisible && menu.IsActive);
        Click(Button(editor, "Cancel"));
        elsewhere.Activate();
        Pump(0.5);
        Assert.False(menu.IsVisible); // as always
        elsewhere.Close();
    });

    [Theory]
    [InlineData(480, 90, 1, 1, true, true)]
    [InlineData(220, 1250, 1, 1, true, true)]
    [InlineData(400, 1250, 0.855, 1, true, false)] // only the picker would cover it, so both go to its other side
    [InlineData(3400, 1350, 0.5, 0.5, false, true)]
    public void The_colour_picker_opens_beside_the_menu(double width, double height, double x, double y, bool room, bool stays) => Run(() =>
    {
        var main = MainScreen();
        var settings = new Settings { Program = "NotRunning.exe", Size = new(width, height), Spot = new(main.Id, x, y) };
        for (var i = 0; i < 12; i++) settings = settings.WithTheme(new($"Number {i}", [new((byte)(i * 20), 90, 200)]));
        settings.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, editor) = Open(visualizer);
        var before = On(menu.MenuPanel);
        Assert.Equal(room, !Sheets(menu).Overlaps(visualizer.Picture));
        Click(menu.EditButton);
        Pump(0.3);
        var after = On(menu.MenuPanel);
        Assert.Equal(stays, before == after);
        Assert.True(On(menu.EditorPanel).Right <= after.X && On(menu.EditorPanel).Bottom == after.Bottom);
        Assert.True(main.Work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {main.Work}");
        Assert.Equal(room, !Sheets(menu).Overlaps(visualizer.Picture));
        Assert.Equal((0, 0), (menu.MenuScroll.ScrollableHeight, menu.EditorScroll.ScrollableHeight));
        Assert.True(menu.ThemeList.ScrollableHeight > 0);
        Assert.True(On(menu.ThemeList).Contains(On(Tile(menu, "Number 11")))); // the chosen one is in sight
        if (room && height < 100) Save(menu, "menu-with-editor.png");
        menu.Close();
    });

    [Fact]
    public void On_a_small_screen_everything_can_be_reached() => Run(() =>
    {
        var small = MainScreen() with { Area = new(0, 0, 1280, 720), Work = new(0, 0, 1280, 672), Scale = 1 };
        var settings = new Settings { Program = "NotRunning.exe" };
        for (var i = 0; i < 12; i++) settings = settings.WithTheme(new($"Number {i}", [new((byte)(i * 20), 90, 200)]));
        settings.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile, null, () => [small]);
        var (menu, editor) = Open(visualizer);
        Click(menu.EditButton);
        Pump(0.3);
        Assert.True(small.Work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {small.Work}");
        foreach (var part in new FrameworkElement[] { menu.StyleTiles, Tile(menu, "New"), Tile(menu, "Number 0"), menu.SensitivitySlider, menu.VisibleButton, menu.SettingsButton, editor.NameBox, editor.DeleteButton })
        {
            part.BringIntoView();
            Pump(0.1);
            Assert.True(Sheets(menu).Contains(On(part)), $"{part} at {On(part)} is not inside {Sheets(menu)}");
        }
        menu.Close();
    });

    [Fact]
    public void Mixing_a_hundred_times_leaves_nothing_behind() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.WithTheme(Lagoon).Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var (menu, editor) = Open(visualizer);
        Mix(20); // until everything has been needed once
        var before = Megabytes();
        Mix(100);
        Assert.InRange(Megabytes() - before, -1000, 20);
        menu.Close();

        void Mix(int times)
        {
            for (var i = 0; i < times; i++)
            {
                Click(i % 2 == 0 ? menu.EditButton : Tile(menu, "New"));
                editor.HueSlider.Value = i;
                Pump(0.03);
                Click(Button(editor, "Cancel"));
                Pump(0.03);
            }
        }

        static double Megabytes()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var process = Process.GetCurrentProcess();
            return process.PrivateMemorySize64 / 1048576.0;
        }
    });

    [Fact]
    public void Every_style_shows_an_own_theme() => Run(() =>
    {
        new Settings { Program = "ThemeTone.exe" }.WithTheme(Lagoon).WithTheme(new("One", [new(255, 60, 160)])).Save(SettingsFile);
        using var tone = new Tone("ThemeTone.exe", 0);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture.Union(visualizer.OtherPicture), 12));
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 5);
        foreach (var theme in visualizer.Settings.Themes)
        {
            visualizer.Use(theme);
            Pump(0.8);
            foreach (var style in Enum.GetValues<StyleName>())
            {
                visualizer.Use(style);
                Pump(0.25);
                var levels = new float[Bars.Count];
                visualizer.CopyLevels(levels);
                using var picture = Screenshot(visualizer.Picture);
                Assert.InRange(Look.Difference(picture, visualizer.Screen.Scale, style, levels, theme.Palette), 0, 12);
                Assert.Equal(style, Look.Style(picture, visualizer.Screen.Scale, levels, theme.Palette));
            }
        }
    });

    [Fact]
    public void Sensitivity_is_automatic_until_the_user_takes_over() => Run(() =>
    {
        new Settings { Program = "ThemeTone.exe" }.Save(SettingsFile);
        using var tone = new Tone("ThemeTone.exe", 0, seconds: 40);
        int? taken;
        using (var visualizer = new Visualizer(SettingsFile))
        {
            Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 5);
            var (menu, _) = Open(visualizer);
            Pump(3);
            var usual = Mean(visualizer);
            Assert.True(menu.AutomaticSwitch.IsChecked);
            menu.Update(); // it follows a few times per second only, and the sensitivity never stands completely still
            Assert.InRange(menu.SensitivitySlider.Value, visualizer.Sensitivity - 1, visualizer.Sensitivity + 1);
            Assert.NotEqual(50, visualizer.Sensitivity); // that would be the value for no music at all

            Flip(menu.AutomaticSwitch);
            taken = visualizer.Settings.Sensitivity;
            Assert.Equal(visualizer.Sensitivity, taken);
            Assert.Equal(taken, Settings.Load(SettingsFile).Sensitivity);
            Assert.InRange(Mean(visualizer) / usual, 0.95, 1.05);

            menu.SensitivitySlider.Value = 5;
            Assert.InRange(SecondsUntil(() => Now(visualizer) < usual * 0.8, 0.01), 0, 0.2);
            Assert.InRange(SecondsUntil(() => Now(visualizer) < 0.02, 0.01), 0, 1); // the bars fall at their usual speed
            menu.SensitivitySlider.Value = taken!.Value;
            Assert.InRange(SecondsUntil(() => Now(visualizer) > usual * 0.8, 0.01), 0, 0.2);
            menu.SensitivitySlider.Value = 71;
            Assert.Equal("71", menu.SensitivityValue.Text);
            Assert.False(menu.AutomaticSwitch.IsChecked);
            menu.Close();
        }
        using (var again = new Visualizer(SettingsFile))
        {
            Assert.Equal(71, again.Sensitivity);
            Assert.InRange(SecondsUntil(() => again.Showing), 0, 5);
            var (menu, _) = Open(again);
            Assert.False(menu.AutomaticSwitch.IsChecked);
            Flip(menu.AutomaticSwitch);
            Assert.Null(Settings.Load(SettingsFile).Sensitivity);
            Pump(1.2);
            Assert.InRange(menu.SensitivitySlider.Value, taken!.Value - 2, taken.Value + 2); // follows again
            menu.Close();
        }
    });

    private static (MenuWindow Menu, ThemeEditor Editor) Open(Visualizer visualizer)
    {
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(0.6);
        return (menu, menu.Editor);
    }

    private static IEnumerable<RadioButton> Tiles(MenuWindow menu) => menu.ColourTiles.Children.Cast<RadioButton>().Concat(menu.ThemeTiles.Children.Cast<RadioButton>());

    private static RadioButton Tile(MenuWindow menu, string name) => Tiles(menu).Single(t => AutomationProperties.GetName(t) == name);

    private static List<string> Checked(MenuWindow menu)
    {
        Pump(0.15);
        return [.. Tiles(menu).Where(t => t.IsChecked == true).Select(AutomationProperties.GetName)];
    }

    private static ToggleButton Chip(ThemeEditor editor, int index) => (ToggleButton)editor.Colours.Children[index];

    private static Button Button(ThemeEditor editor, string text) => Find<Button>(editor, b => b.Content as string == text)!;

    private static void Flip(ToggleButton button)
    {
        button.IsChecked = button.IsChecked != true;
        Click(button);
    }

    private static void Press(UIElement element, Key key)
    {
        var source = PresentationSource.FromVisual(element)!;
        var before = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        element.RaiseEvent(before);
        if (!before.Handled) element.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }

    private static double SecondsUntilShown(Visualizer visualizer, Palette palette)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalSeconds < 5)
        {
            var levels = new float[Bars.Count];
            visualizer.CopyLevels(levels);
            var taken = watch.Elapsed.TotalSeconds;
            using var picture = Screenshot(visualizer.Picture);
            if (Look.Difference(picture, visualizer.Screen.Scale, visualizer.Settings.Style, levels, palette) < 7) return taken;
            Pump(0.01);
        }
        return double.PositiveInfinity;
    }

    private static double Now(Visualizer visualizer)
    {
        var levels = new float[Bars.Count];
        visualizer.CopyLevels(levels);
        return levels.Average();
    }

    private static double Mean(Visualizer visualizer)
    {
        var watch = Stopwatch.StartNew();
        var all = new List<double>();
        while (watch.Elapsed.TotalSeconds < 2)
        {
            all.Add(Now(visualizer));
            Pump(0.02);
        }
        return all.Average();
    }

    private string Copy()
    {
        var copy = Path.Combine(_folder, "copy.json");
        File.Copy(SettingsFile, copy, true);
        return copy;
    }
}
