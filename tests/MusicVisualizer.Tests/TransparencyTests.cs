using System.Drawing;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>The transparency from the settings, as it arrives on the screen.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public sealed class TransparencyTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;
    private string SettingsFile => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, true);

    /// <summary>Without the mouse; <see cref="MouseTests"/> pulls it for real.</summary>
    [Fact]
    public void The_slider_is_seen_at_once_and_is_there_after_a_restart() => Run(() =>
    {
        new Settings { Program = "FadeTone.exe" }.Save(SettingsFile);
        using var tone = new Tone("FadeTone.exe", 0, "", 60);
        using (var visualizer = new Visualizer(SettingsFile))
        {
            using var backdrop = Backdrop.Show(visualizer.Picture);
            Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 6);
            Pump(1.5);
            var full = Strength(visualizer.Picture);
            var menu = Open(visualizer);
            var slider = menu.TransparencySlider;
            foreach (var percent in new[] { 60, 90, 30 })
            {
                slider.Value = percent;
                Pump(0.15);
                Assert.Equal($"{percent} %", menu.TransparencyValue.Text);
                Assert.InRange(Strength(visualizer.Picture) / full, 1 - percent / 100.0 - 0.06, 1 - percent / 100.0 + 0.06);
                Assert.Equal(percent, Settings.Load(SettingsFile).Transparency);
            }
            Assert.Equal(90, slider.Maximum);
            slider.Value = 60;
            menu.Close();
        }
        using var again = new Visualizer(SettingsFile);
        var menuAgain = Open(again);
        Assert.Equal((60, "60 %"), (menuAgain.TransparencySlider.Value, menuAgain.TransparencyValue.Text));
        menuAgain.Close();
    });

    [Fact]
    public void The_song_info_can_be_left_as_it_is() => Run(() =>
    {
        new Settings { Program = "FadeSong.exe", Song = new() { Layout = SongLayout.Card, Progress = true, Backdrop = true } }.Save(SettingsFile);
        // paused, so that the line for the progress stands still
        using var tone = new Tone("FadeSong.exe", 0, "--song #c04060 \"Paper Lanterns|The Low Tide Club|Harbour Lights|200|60|paused\"", 60);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(Around(visualizer.Picture, 20));
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null && visualizer.Cover != Palette.Ember), 0, 6);
        var menu = Open(visualizer);
        Assert.True(menu.FadeSongSwitch.IsChecked == true && menu.FadeSongSwitch.IsEnabled);
        Pump(1);
        var space = SongSpace.Arrange(SongLayout.Card, false, (float)(visualizer.Picture.Width / visualizer.Screen.Scale), (float)(visualizer.Picture.Height / visualizer.Screen.Scale), true, true, true)!;
        Area bars = Part(space.Bars), edge = new(visualizer.Picture.X - 6, visualizer.Picture.Y + 20, 4, 20);
        Area[] infos = [Part(space.Cover!.Value), Part(space.Text), Part(space.Progress!.Value), edge];
        var before = infos.Select(Pixels).ToList();
        var plate = Pixels(edge)[0]; // what the bars stand on
        var full = Strength(bars, plate);

        menu.FadeSongSwitch.IsChecked = false;
        Click(menu.FadeSongSwitch);
        visualizer.Fade(60);
        Pump(0.4);
        using (var picture = Screenshot(Around(visualizer.Picture, 20))) picture.Save(Path.Combine(Pictures(), "transparent-without-song.png"));
        Assert.Equal((false, 60), (Settings.Load(SettingsFile).TransparentSong, Settings.Load(SettingsFile).Transparency));
        for (var i = 0; i < infos.Length; i++) Assert.InRange(Pixels(infos[i]).Zip(before[i], Distance).Max(), 0, 3); // exactly as before
        Assert.InRange(Strength(bars, plate) / full, 0.34, 0.46);

        menu.FadeSongSwitch.IsChecked = true;
        Click(menu.FadeSongSwitch);
        Pump(0.4);
        using (var picture = Screenshot(Around(visualizer.Picture, 20))) picture.Save(Path.Combine(Pictures(), "transparent-with-song.png"));
        for (var i = 0; i < infos.Length; i++)
            Assert.InRange(Pixels(infos[i]).Zip(before[i], (now, then) => Distance(now, Mixed(then, 0.4))).Max(), 0, 4);

        // without infos there is nothing to leave as it is
        visualizer.FadeSong(false);
        Click((System.Windows.Controls.RadioButton)menu.LayoutTiles.Children[0]);
        Assert.False(menu.FadeSongSwitch.IsEnabled);
        Pump(1);
        using (var picture = Screenshot(visualizer.Picture)) Assert.InRange(Brightest(picture), 0.25 * 255, 0.6 * 255); // it is there, and transparent
        menu.Close();

        Area Part(Box box)
        {
            var (picture, scale) = (visualizer.Picture, visualizer.Screen.Scale);
            int left = (int)Math.Round(box.X * scale), top = (int)Math.Round(box.Y * scale);
            return new(picture.X + left, picture.Y + top, (int)Math.Round(box.Right * scale) - left, (int)Math.Round(box.Bottom * scale) - top);
        }
    });

    [Fact]
    public void The_bars_do_not_flash_when_the_song_info_is_left_out() => Run(() =>
    {
        new Settings { Program = "FlashTone.exe", Colours = ColourName.White, Transparency = 60, Song = new() { Layout = SongLayout.Line } }.Save(SettingsFile);
        using var tone = new Tone("FlashTone.exe", 0, "--song - \"Paper Lanterns|||200|60|paused\"", 60);
        using var visualizer = new Visualizer(SettingsFile);
        using var backdrop = Backdrop.Show(visualizer.Picture);
        Assert.InRange(SecondsUntil(() => visualizer.ShownSong is not null), 0, 6);
        Pump(1.5);
        var foot = new Area(visualizer.Picture.X + 5, visualizer.Picture.Bottom - 8, 60, 6); // there is always something of the bars
        for (var i = 0; i < 6; i++)
        {
            var (seen, stop) = (new List<int>(), false);
            var watcher = new Thread(() => { while (!Volatile.Read(ref stop)) { using var picture = Screenshot(foot); seen.Add(Brightest(picture)); } });
            watcher.Start();
            Pump(0.15);
            visualizer.FadeSong(i % 2 == 1);
            Pump(0.5);
            Volatile.Write(ref stop, true);
            watcher.Join();
            var usual = seen.Order().ElementAt(seen.Count / 2);
            Assert.InRange(usual, 0.3 * 255, 0.6 * 255);
            Assert.True(seen.Count > 60, $"only looked {seen.Count} times");
            Assert.All(seen, now => Assert.InRange(now, usual * 0.8, usual * 1.2));
        }
    });

    private static MenuWindow Open(Visualizer visualizer)
    {
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
        menu.Toggle();
        Pump(0.4);
        Click(menu.SettingsButton);
        Pump(0.3);
        return menu;
    }

    private static Color Mixed(Color then, double opacity) =>
        Color.FromArgb(Mix(then.R, Backdrop.Colour.R, opacity), Mix(then.G, Backdrop.Colour.G, opacity), Mix(then.B, Backdrop.Colour.B, opacity));

    private static int Mix(int then, int below, double opacity) => (int)Math.Round(then * opacity + below * (1 - opacity));

    private static int Distance(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    /// <summary>How far the picture stands out from what is below it, on average over a moment, because the music moves it a little.</summary>
    internal static double Strength(Area area, Color? below = null) => Enumerable.Range(0, 5).Average(_ =>
    {
        Pump(0.03);
        return Pixels(area).Average(p => Distance(p, below ?? Backdrop.Colour));
    });

    private static int Brightest(Bitmap picture)
    {
        var brightest = 0;
        for (var y = 0; y < picture.Height; y++) for (var x = 0; x < picture.Width; x++) brightest = Math.Max(brightest, Distance(picture.GetPixel(x, y), Color.Black));
        return brightest;
    }

    private static List<Color> Pixels(Area area)
    {
        using var picture = Screenshot(area);
        var pixels = new List<Color>(area.Width * area.Height);
        for (var y = 0; y < picture.Height; y++) for (var x = 0; x < picture.Width; x++) pixels.Add(picture.GetPixel(x, y));
        return pixels;
    }
}
