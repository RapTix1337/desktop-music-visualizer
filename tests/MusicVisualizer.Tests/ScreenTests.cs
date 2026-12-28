using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Automation;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;
using Point = System.Drawing.Point;

namespace MusicVisualizer.Tests;

/// <summary>Shows real windows for a few seconds. Pictures for the eye are saved to the folder "measurements".</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public class ScreenTests
{
    [Fact]
    public void Overlay_is_transparent_lets_clicks_through_and_hides_in_silence() => Run(() =>
    {
        var foreground = GetForegroundWindow();
        var analyzer = new SpectrumAnalyzer();
        using var window = new OverlayWindow();
        var area = FullWidth();
        window.MoveTo(area, raise: true);
        using var backdrop = Backdrop.Show(area);
        using var renderer = new Renderer(window.Handle, new(area.Width, area.Height, MainScreen().Scale), analyzer, enabled: true);

        var music = Signal.Music(4, -20);
        Feed(music);
        using var picture = Screenshot(area);
        picture.Save(Path.Combine(Pictures(), "bars-full-width.png"));

        Assert.True(IsWindowVisible(window.Handle));
        Assert.Equal(Backdrop.Colour.ToArgb(), picture.GetPixel(area.Width / 2, 2).ToArgb());
        Assert.NotEqual(Backdrop.Colour.ToArgb(), picture.GetPixel((int)(area.Width / 72f * 10.5f), area.Height - 6).ToArgb());
        for (var x = 5; x < area.Width; x += area.Width / 40)
            for (var y = 5; y < area.Height; y += area.Height / 8)
                Assert.Equal(backdrop.Handle, WindowFromPoint(new Point(area.X + x, area.Y + y)));
        Assert.Equal(foreground, GetForegroundWindow());
        var style = GetWindowLong(window.Handle, -20);
        Assert.Equal(0x80, style & (0x80 | 0x40000)); // tool window, so neither in the taskbar nor in Alt+Tab
        Assert.Equal(0x08080020, style & 0x08080020); // never active; transparent for the mouse, also above other programs

        Wait(6.2);
        Assert.False(IsWindowVisible(window.Handle));
        Assert.False(renderer.Showing);

        var watch = Stopwatch.StartNew();
        while (!IsWindowVisible(window.Handle) && watch.Elapsed.TotalSeconds < 3) Feed(music.AsSpan(0, 960).ToArray());
        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 0.5);

        renderer.Enabled = false;
        Feed(music.AsSpan(0, 24000).ToArray());
        Assert.False(IsWindowVisible(window.Handle));

        // plays the samples in real time, then silence
        void Feed(float[] samples)
        {
            var playing = Stopwatch.StartNew();
            for (var i = 0; i < samples.Length; i += 480)
            {
                analyzer.Add(samples.AsSpan(i, Math.Min(480, samples.Length - i)));
                renderer.SoundArrived();
                while (playing.Elapsed.TotalSeconds < i / 48000.0) Wait(0.002);
            }
        }

        void Wait(double seconds)
        {
            if (seconds > 0.1) analyzer.Add(new float[4096]);
            Pump(seconds);
        }
    });

    [Fact]
    public void Menu_lists_programs_and_switches_between_them() => Run(() =>
    {
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        using var tone = new Tone("MenuTone.exe", 440);
        using (var visualizer = new Visualizer(Path.Combine(folder, "settings.json")))
        {
            var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
            Pump(1.2);
            menu.Toggle();
            Pump(0.6);
            Save(menu, "menu.png");

            var rows = Rows(menu);
            Assert.StartsWith("Spotify", rows[0].Current.Name);
            Assert.Contains(rows, r => r.Current.Name.StartsWith("ToneProbe"));
            var work = MainScreen().Work;
            Assert.True(work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {work}");

            using var late = new Tone("MenuLate.exe", 440); // the menu grows while it is open
            Pump(2);
            Assert.True(Rows(menu).Count > rows.Count);
            Assert.True(work.Contains(Sheets(menu)), $"{Sheets(menu)} is not inside {work}");
            Click(menu, "MenuTone.exe");
            Pump(0.3);
            Assert.Equal("MenuTone.exe", visualizer.Settings.Program);
            Assert.Equal("MenuTone.exe", Settings.Load(Path.Combine(folder, "settings.json")).Program);

            Assert.Contains(menu.Programs.Items.Cast<ProgramRow>(), r => r.File == "Spotify.exe");

            menu.Toggle();
            Assert.False(menu.IsVisible);

            visualizer.Show(false);
            Assert.False(Settings.Load(Path.Combine(folder, "settings.json")).Visible);
            menu.Close();
        }
        using (var again = new Visualizer(Path.Combine(folder, "settings.json"))) Assert.Equal("MenuTone.exe", again.Settings.Program);
        Directory.Delete(folder, true);
    });

    [Fact]
    public void Only_the_very_first_start_is_the_first() => Run(() =>
    {
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        var file = Path.Combine(folder, "settings.json");
        using (var first = new Visualizer(file)) Assert.True(first.FirstStart);
        using (var second = new Visualizer(file)) Assert.False(second.FirstStart);
        Assert.Equal(new Settings(), Settings.Load(file));
        Directory.Delete(folder, true);
    });

    [Fact]
    public void Real_sound_and_covers_reach_the_screen() => Run(() =>
    {
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        var file = Path.Combine(folder, "settings.json");
        var display = FullWidth();
        var screen = MainScreen();
        new Settings { Program = "ScreenA.exe", Size = Placement.SizeOf(display, screen), Spot = Placement.SpotOf(display, screen) }.Save(file);
        using var b = new Tone("ScreenB.exe", 3000, "#2040e0");
        using var c = new Tone("ScreenC.exe", 1000);
        using (var visualizer = new Visualizer(file))
        {
            Assert.Equal(display, visualizer.Picture);
            using var backdrop = Backdrop.Show(display);

            var a = new Tone("ScreenA.exe", 440, "#e02020");
            Assert.InRange(SecondsUntil(() => Bar(440) is { } x && x.R > x.B + 40), 0, 4); // start of the program, connection and cover
            Assert.Null(Bar(3000));

            a.Dispose();
            Assert.InRange(SecondsUntil(() => !visualizer.Showing), 5, 8);
            a = new Tone("ScreenA.exe", 440, "#e02020");
            Assert.InRange(SecondsUntil(() => Bar(440) is not null), 0, 2);

            visualizer.Listen("ScreenB.exe");
            Assert.InRange(SecondsUntil(() => Bar(3000) is { } x && x.B > x.R + 40), 0, 4);
            Assert.Null(Bar(440));

            visualizer.Listen("ScreenC.exe"); // has no cover
            Assert.InRange(SecondsUntil(() => Bar(1000) is { } x && Near(x, Palette.Ember.At(Bars.IndexOf(1000) / 71.0))), 0, 4);
            a.Dispose();

            // the colour of a bar in its middle, or null if it is low
            System.Drawing.Color? Bar(double hertz)
            {
                using var picture = Screenshot(display);
                var slot = display.Width / 72f;
                return Enumerable.Range(-1, 3)
                    .Select(i => (int)((Bars.IndexOf(hertz) + i + 0.5f) * slot))
                    .Where(x => Coloured(x, 0) && Coloured(x, 12)) // a cap falling past the middle is only a thin line
                    .Select(x => (System.Drawing.Color?)picture.GetPixel(x, display.Height / 2)).FirstOrDefault();

                bool Coloured(int x, int belowMiddle) => picture.GetPixel(x, display.Height / 2 + belowMiddle).ToArgb() != Backdrop.Colour.ToArgb();
            }
        }
        Directory.Delete(folder, true);

        static bool Near(System.Drawing.Color a, Rgb b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 40;
    });

    private static List<AutomationElement> Rows(Window menu) =>
        [.. AutomationElement.FromHandle(Handle(menu))
            .FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton)).Cast<AutomationElement>()];

    private static void Click(MenuWindow menu, string file)
    {
        var row = menu.Programs.Items.Cast<ProgramRow>().Single(r => r.File == file);
        Desktop.Click(Find<System.Windows.Controls.RadioButton>(menu.Programs.ItemContainerGenerator.ContainerFromItem(row))!);
    }
}
