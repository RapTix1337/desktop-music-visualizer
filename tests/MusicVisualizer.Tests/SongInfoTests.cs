using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>Infos about invented songs on the real screen. Saves a picture of each arrangement in each style.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public class SongInfoTests : IDisposable
{
    private const string Lanterns = "\"Paper Lanterns|The Low Tide Club|Harbour Lights|200|60\"";
    private static readonly SongLayout[] Layouts = [SongLayout.Line, SongLayout.Card, SongLayout.Beside];

    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;
    private string SettingsFile => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Every_arrangement_can_be_seen_in_every_style() => Run(() =>
    {
        new Settings { Program = "SongLook.exe" }.Save(SettingsFile);
        using var tone = new Tone("SongLook.exe", 0, $"--song #c04060 {Lanterns}", 90);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture.Union(visualizer.OtherPicture), 12));
        Assert.InRange(SecondsUntil(() => visualizer.Showing && visualizer.Cover != Palette.Ember), 0, 6);
        Pump(1.2);
        foreach (var style in Enum.GetValues<StyleName>())
        {
            visualizer.Use(style);
            visualizer.Use(new SongInfo());
            Pump(0.8);
            // without infos it is the same as ever
            Assert.InRange(DifferenceOf(visualizer, new(0, 0, Width(visualizer), Height(visualizer))), 0, 12);
            foreach (var layout in Layouts)
                foreach (var extras in new[] { false, true })
                {
                    visualizer.Use(new SongInfo { Layout = layout, Album = extras, Progress = extras, Backdrop = extras });
                    Pump(0.8);
                    var space = Space(visualizer, layout, extras);
                    using (var picture = Screenshot(Around(visualizer.Picture, 12)))
                        picture.Save(Path.Combine(Pictures(), $"song-{layout}-{style}{(extras ? "-extras" : "")}.png".ToLowerInvariant()));
                    if (!extras && !(style == StyleName.Ring && layout != SongLayout.Line)) Assert.InRange(DifferenceOf(visualizer, space.Bars), 0, 12);
                    Assert.True(Bright(visualizer, space.Text) > 100, $"no text in {style} {layout}");
                }
        }
    });

    [Fact]
    public void Only_the_chosen_program_counts_and_its_next_song_appears_quickly() => Run(() =>
    {
        new Settings { Program = "SongChosen.exe", Song = new() { Layout = SongLayout.Card, Progress = true } }.Save(SettingsFile);
        var other = new Tone("SongOther.exe", 0, "--song #2040e0 \"Night Drive|Slow Radio Channel|\"", 60);
        var started = Stopwatch.StartNew();
        using var chosen = new Tone("SongChosen.exe", 0, $"--song #c04060 {Lanterns} 6 - \"Umbrella Weather|Nora Fieldgate|\"", 60);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture, 12));
        var seen = new List<(double At, string? Title)>();
        Watch(9);
        Assert.Equal(["Paper Lanterns", "Umbrella Weather"], seen.Select(s => s.Title).OfType<string>());
        // the second song comes six seconds after the program has started up
        Assert.InRange(seen[^1].At, 6, 8);

        seen.Clear();
        visualizer.Listen("SongOther.exe");
        Watch(4);
        Assert.Equal([null, "Night Drive"], seen.Where(s => s.Title != "Umbrella Weather").Select(s => s.Title));
        Assert.InRange(seen.First(s => s.Title is null).At - (started.Elapsed.TotalSeconds - 4), 0, 0.35); // gone at once

        other.Dispose();
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is null), 0, 2.5);

        void Watch(double seconds)
        {
            var end = started.Elapsed.TotalSeconds + seconds;
            while (started.Elapsed.TotalSeconds < end)
            {
                var title = visualizer.ShownSong?.Title;
                if (seen.Count == 0 || seen[^1].Title != title) seen.Add((started.Elapsed.TotalSeconds, title));
                Pump(0.01);
            }
        }
    });

    [Fact]
    public void The_line_follows_pausing_and_seeking() => Run(() =>
    {
        new Settings { Program = "SongSeek.exe", Song = new() { Layout = SongLayout.Line, Progress = true } }.Save(SettingsFile);
        using var tone = new Tone("SongSeek.exe", 0, "--song - \"Paper Lanterns|||200|60\" 7 - \"Paper Lanterns|||200|150|paused\" 4 - \"Paper Lanterns|||40|8\"", 60);
        var started = Stopwatch.StartNew();
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture, 12));
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null), 0, 5);
        Pump(0.8);
        Assert.InRange(Done(visualizer), 0.29, 0.34);
        Assert.InRange(SecondsUntil(() => Done(visualizer) > 0.6), 0, 9);
        Pump(0.2);
        Assert.InRange(Done(visualizer), 0.74, 0.76);
        Pump(1.5);
        Assert.InRange(Done(visualizer), 0.74, 0.76); // paused: it stands still
        Assert.InRange(SecondsUntil(() => Done(visualizer) < 0.5), 0, 5);
        var (at, before) = (started.Elapsed.TotalSeconds, Done(visualizer));
        Assert.InRange(before, 0.19, 0.27);
        Pump(3);
        Assert.InRange(Done(visualizer) - before - (started.Elapsed.TotalSeconds - at) / 40, -0.01, 0.01); // it goes on with the clock
    });

    [Fact]
    public void A_moment_without_a_title_does_not_flicker() => Run(() =>
    {
        new Settings { Program = "SongGap.exe", Song = new() { Layout = SongLayout.Line } }.Save(SettingsFile);
        // the program is asked once a second, so it is caught once at most each time
        using var tone = new Tone("SongGap.exe", 0, $"--song #2040e0 {Lanterns} 5 - \"\" 0.9 #2040e0 {Lanterns} 3.4 - \"\" 0.9 #2040e0 {Lanterns} 3.7 - \"\" 0.9 #2040e0 {Lanterns}", 60);
        using var visualizer = new Visualizer(SettingsFile);
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null && visualizer.Cover != Palette.Ember), 0, 5);
        var cover = visualizer.Cover;
        Assert.False(Within(14, () => visualizer.ShownSong is null || visualizer.Cover != cover));
    });

    [Fact]
    public void What_a_program_does_not_tell_is_left_out() => Run(() =>
    {
        new Settings { Program = "SongBare.exe", Song = new() { Layout = SongLayout.Card, Album = true, Progress = true } }.Save(SettingsFile);
        using var tone = new Tone("SongBare.exe", 0, "--song - \"Paper Lanterns\" 6 - \"\"", 60);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture, 12));
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null), 0, 5);
        Pump(1);
        Assert.Equal(new Song("Paper Lanterns", "", ""), visualizer.ShownSong);
        var space = Space(visualizer, SongLayout.Card, progress: false, cover: false, second: false);
        Assert.Equal(0, space.Text.X);
        Assert.InRange(DifferenceOf(visualizer, space.Bars), 0, 12); // no room is kept for a cover or a line
        using (var picture = Screenshot(Around(visualizer.Picture, 12))) picture.Save(Path.Combine(Pictures(), "song-title-only.png"));

        // without a title everything looks as ever
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is null), 0, 10);
        Pump(0.6);
        Assert.InRange(DifferenceOf(visualizer, new(0, 0, Width(visualizer), Height(visualizer))), 0, 12);
    });

    [Fact]
    public void Only_when_the_song_changes_it_is_seen_for_five_seconds() => Run(() =>
    {
        new Settings { Program = "SongBrief.exe", Song = new() { Layout = SongLayout.Line, OnlyOnChange = true } }.Save(SettingsFile);
        using var tone = new Tone("SongBrief.exe", 0, $"--song - {Lanterns}", 60);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture, 12));
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null, 0.01), 0, 5);
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is null, 0.01), 4.5, 5.5);
        Pump(0.5);
        Assert.True(visualizer.Showing);
        Assert.InRange(DifferenceOf(visualizer, new(0, 0, Width(visualizer), Height(visualizer))), 0, 12); // the bars have everything again
        Assert.False(Within(2, () => visualizer.ShownSong is not null));

        // opening the settings shows once more what it is like, closing them does not
        visualizer.Preview(true);
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null), 0, 1);
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is null), 4.3, 5.5);
        visualizer.Preview(false);
        Assert.False(Within(1.5, () => visualizer.ShownSong is not null));
    });

    [Fact]
    public void What_was_seen_before_the_picture_was_hidden_does_not_come_back() => Run(() =>
    {
        new Settings { Program = "SongLater.exe", Song = new() { Layout = SongLayout.Card } }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        visualizer.Preview(true);
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong == Song.Sample), 0, 5);
        Pump(1);
        visualizer.Preview(false);
        Assert.InRange(SecondsUntil(() => !visualizer.Showing), 0, 1);
        using var tone = new Tone("SongLater.exe", 0, $"--song - {Lanterns}", 60);
        Assert.True(Within(8, () => visualizer.ShownSong is { } song && (song == Song.Sample ? throw new InvalidOperationException("the sample is back") : true)));
    });

    [Fact]
    public void Each_extra_can_be_seen_on_its_own() => Run(() =>
    {
        new Settings { Program = "SongExtras.exe", Song = new() { Layout = SongLayout.Card } }.Save(SettingsFile);
        using var tone = new Tone("SongExtras.exe", 0, $"--song #c04060 {Lanterns}", 60);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture, 20), Color.White);
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null && visualizer.Cover != Palette.Ember), 0, 6);
        Pump(1.5);
        var plain = Look();
        Assert.True(plain.Cover && !plain.Line && !plain.Plate, $"{plain}");
        var album = With(new() { Layout = SongLayout.Card, Album = true });
        Assert.True(album.Cover && album.Second > plain.Second * 1.3 && !album.Line && !album.Plate, $"{plain} {album}");
        var progress = With(new() { Layout = SongLayout.Card, Progress = true });
        Assert.True(progress.Cover && Math.Abs(progress.Second - plain.Second) < plain.Second * 0.1 && progress.Line && !progress.Plate, $"{plain} {progress}");
        var plate = With(new() { Layout = SongLayout.Card, Backdrop = true });
        Assert.True(plate.Cover && !plate.Line && plate.Plate, $"{plate}");

        (bool Cover, int Second, bool Line, bool Plate) With(SongInfo info)
        {
            visualizer.Use(info);
            Pump(0.8);
            using (var picture = Screenshot(Around(visualizer.Picture, 20)))
                picture.Save(Path.Combine(Pictures(), $"song-only-{(info.Album ? "album" : info.Progress ? "progress" : "backdrop")}.png"));
            return Look();
        }

        (bool Cover, int Second, bool Line, bool Plate) Look()
        {
            var space = Space(visualizer, SongLayout.Card, false);
            using var cover = Screenshot(Part(visualizer, space.Cover!.Value));
            using var second = Screenshot(Part(visualizer, space.Text with { Y = 25, Height = 18 }));
            var place = Space(visualizer, SongLayout.Card, true).Progress!.Value;
            using var line = Screenshot(Part(visualizer, place with { Height = 7 }));
            using var edge = Screenshot(new(visualizer.Picture.X - 6, visualizer.Picture.Y + 20, 3, 3));
            Color middle = cover.GetPixel(cover.Width / 2, cover.Height * 3 / 4), corner = cover.GetPixel(cover.Width * 5 / 16, cover.Height * 5 / 16), on = line.GetPixel(line.Width * 19 / 20, 1), below = line.GetPixel(line.Width * 19 / 20, line.Height - 1);
            var dark = 0; // the outline of the letters
            for (var y = 0; y < second.Height; y++) for (var x = 0; x < second.Width; x++) if (second.GetPixel(x, y).GetBrightness() < 0.3) dark++;
            return (Math.Abs(middle.R - 0xc0) + Math.Abs(middle.G - 0x40) + Math.Abs(middle.B - 0x60) < 12 && corner is { R: > 250, G: > 250, B: > 250 }, dark,
                Math.Abs(on.GetBrightness() - below.GetBrightness()) > 0.15, edge.GetPixel(1, 1).GetBrightness() < 0.5);
        }
    });

    [Fact]
    public void Nothing_about_a_song_is_written_anywhere()
    {
        using var tone = new Tone("SongSecret.exe", 0, $"--song #c04060 {Lanterns}", 60);
        Run(() =>
        {
            new Settings { Program = "SongSecret.exe", Song = new() { Layout = SongLayout.Card, Album = true, Progress = true } }.Save(SettingsFile);
            var log = new FrameLog(1, Path.Combine(_folder, "measured.txt"), () => { });
            using var visualizer = new Visualizer(SettingsFile, log);
            Assert.InRange(SecondsUntil(() => visualizer.ShownSong?.Title == "Paper Lanterns"), 0, 6);
            visualizer.Use(StyleName.Dots);
            Pump(4);
        });
        var files = Directory.GetFiles(_folder, "*", SearchOption.AllDirectories);
        Assert.Equal(["measured.txt", "settings.json"], files.Select(Path.GetFileName).Order());
        foreach (var file in files)
            foreach (var secret in new[] { "Paper", "Lanterns", "Tide", "Harbour" })
                foreach (var encoding in new[] { Encoding.UTF8, Encoding.Unicode })
                    Assert.True(File.ReadAllBytes(file).AsSpan().IndexOf(encoding.GetBytes(secret)) < 0, $"{secret} is in {file}");
    }

    [Fact]
    public void Everything_can_be_set_and_is_there_after_a_restart() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe" }.Save(SettingsFile);
        using (var visualizer = new Visualizer(SettingsFile))
        {
            using var backdrop = Backdrop.Show(Around(visualizer.Picture.Union(visualizer.OtherPicture), 12));
            var menu = Open(visualizer);
            Click(menu.SettingsButton);
            Pump(0.5);
            Assert.Equal(["Off", "Line", "Card", "Beside"], Tiles(menu).Select(AutomationProperties.GetName));
            Assert.Equal("Off", Chosen(menu));
            var switches = new[] { menu.AlbumSwitch, menu.ProgressSwitch, menu.BackdropSwitch, menu.ChangeSwitch };
            Assert.All(switches, s => Assert.False(s.IsEnabled || s.IsChecked == true));
            Assert.Null(visualizer.ShownSong);
            Assert.True(visualizer.Showing); // the picture itself is there to try things out

            // each arrangement at once, with an invented song because nothing plays
            foreach (var layout in Layouts)
            {
                Click(Tile(menu, layout.ToString()));
                Assert.Equal(layout, Settings.Load(SettingsFile).Song.Layout);
                Assert.Equal(layout.ToString(), Chosen(menu));
                Pump(1);
                Assert.Same(Song.Sample, visualizer.ShownSong);
                Assert.True(Bright(visualizer, Space(visualizer, layout, false).Text) > 100);
                Assert.True(menu.IsVisible && menu.SettingsPanel.IsVisible);
            }
            Save(menu, "menu-settings.png");

            // each switch on its own
            foreach (var one in switches)
            {
                Flip(one);
                var saved = Settings.Load(SettingsFile).Song;
                Assert.Equal(switches.Select(s => s == one), new[] { saved.Album, saved.Progress, saved.Backdrop, saved.OnlyOnChange });
                Pump(0.3);
                Assert.Equal(switches.Select(s => s == one), switches.Select(s => s.IsChecked == true)); // the menu has looked again
                Flip(one);
            }

            // off: greyed out, but nothing is forgotten
            Flip(menu.AlbumSwitch);
            Flip(menu.BackdropSwitch);
            Click(Tile(menu, "Off"));
            Assert.All(switches, s => Assert.False(s.IsEnabled));
            Assert.InRange(SecondsUntil(() => visualizer.ShownSong is null), 0, 1);
            Click(Tile(menu, "Card"));
            Assert.All(switches, s => Assert.True(s.IsEnabled));
            Assert.Equal([true, false, true, false], switches.Select(s => s.IsChecked == true));

            Click(menu.CloseButton);
            Assert.InRange(SecondsUntil(() => !visualizer.Showing), 0, 1); // nothing plays, so there is nothing to see any more
            menu.Close();
        }
        using var again = new Visualizer(SettingsFile);
        Assert.Equal(new SongInfo { Layout = SongLayout.Card, Album = true, Backdrop = true }, again.Settings.Song);
        var menuAgain = Open(again);
        Click(menuAgain.SettingsButton);
        Assert.Equal("Card", Chosen(menuAgain));
        menuAgain.Close();
    });

    [Fact]
    public void A_moved_frame_and_the_settings_do_not_get_into_each_others_way() => Run(() =>
    {
        new Settings { Program = "NotRunning.exe", Visible = false }.Save(SettingsFile);
        using var visualizer = new Visualizer(SettingsFile);
        var frame = new MoveFrame(visualizer);
        var menu = new MenuWindow(visualizer, frame, NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(0.4);
        Click(menu.SettingsButton);
        Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 1); // even while it is hidden
        menu.MoveButton.IsChecked = true;
        Click(menu.MoveButton);
        Pump(0.8);
        Assert.True(frame.IsVisible && visualizer.Showing);
        Assert.False(menu.IsVisible);
        menu.Toggle();
        Click(menu.SettingsButton);
        Pump(0.3);
        Assert.False(frame.IsVisible);
        Assert.True(visualizer.Showing);
        menu.Close();
        Assert.InRange(SecondsUntil(() => !visualizer.Showing), 0, 1);
    });

    private static MenuWindow Open(Visualizer visualizer)
    {
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(0.6);
        return menu;
    }

    private static IEnumerable<RadioButton> Tiles(MenuWindow menu) => menu.LayoutTiles.Children.Cast<RadioButton>();

    private static RadioButton Tile(MenuWindow menu, string name) => Tiles(menu).Single(t => AutomationProperties.GetName(t) == name);

    private static string Chosen(MenuWindow menu) => AutomationProperties.GetName(Tiles(menu).Single(t => t.IsChecked == true));

    private static void Flip(ToggleButton button)
    {
        button.IsChecked = button.IsChecked != true;
        Click(button);
    }

    /// <summary>Whether something happens in the next seconds.</summary>
    private static bool Within(double seconds, Func<bool> happens)
    {
        for (var time = Stopwatch.StartNew(); time.Elapsed.TotalSeconds < seconds; Pump(0.01)) if (happens()) return true;
        return false;
    }

    /// <summary>How much of the progress line is filled, as it is on the screen.</summary>
    private static double Done(Visualizer visualizer)
    {
        var line = Space(visualizer, visualizer.Settings.Song.Layout, true, cover: false, second: false).Progress!.Value;
        using var picture = Screenshot(Part(visualizer, line));
        var (colour, y) = (visualizer.Colours.Text, picture.Height / 2);
        var filled = Enumerable.Range(0, picture.Width).Count(x => picture.GetPixel(x, y) is var p && Math.Abs(p.R - colour.R) + Math.Abs(p.G - colour.G) + Math.Abs(p.B - colour.B) < 60);
        return (double)filled / picture.Width;
    }

    private static float Width(Visualizer visualizer) => (float)(visualizer.Picture.Width / visualizer.Screen.Scale);

    private static float Height(Visualizer visualizer) => (float)(visualizer.Picture.Height / visualizer.Screen.Scale);

    private static SongSpace Space(Visualizer visualizer, SongLayout layout, bool progress, bool cover = true, bool second = true) =>
        SongSpace.Arrange(layout, visualizer.Settings.Style == StyleName.Ring, Width(visualizer), Height(visualizer), cover, second, progress)!;

    /// <summary>A part of the picture on the screen, in pixels.</summary>
    private static Area Part(Visualizer visualizer, Box box)
    {
        var (picture, scale) = (visualizer.Picture, visualizer.Screen.Scale);
        int left = (int)Math.Round(box.X * scale), top = (int)Math.Round(box.Y * scale);
        return new(picture.X + left, picture.Y + top, (int)Math.Round(box.Right * scale) - left, (int)Math.Round(box.Bottom * scale) - top);
    }

    /// <summary>How much the style in this part of the picture differs from what it should look like there.</summary>
    private static double DifferenceOf(Visualizer visualizer, Box bars)
    {
        var levels = new float[Bars.Count];
        visualizer.CopyLevels(levels);
        using var picture = Screenshot(Part(visualizer, bars));
        return Look.Difference(picture, visualizer.Screen.Scale, visualizer.Settings.Style, levels, visualizer.Colours);
    }

    /// <summary>The number of almost white pixels, as only the title has them.</summary>
    private static int Bright(Visualizer visualizer, Box box)
    {
        using var picture = Screenshot(Part(visualizer, box));
        var count = 0;
        for (var y = 0; y < picture.Height; y++)
            for (var x = 0; x < picture.Width; x++)
                if (picture.GetPixel(x, y) is { R: > 235, G: > 235, B: > 235 }) count++;
        return count;
    }
}
