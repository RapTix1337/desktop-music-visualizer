using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>Moves and resizes the picture on every screen as a user would. Do not touch the mouse for about a minute.</summary>
[Collection("Screen"), Trait("Category", "Windows"), Trait("Category", "Mouse")]
public class MouseTests
{
    [Fact]
    public void The_picture_can_be_moved_and_resized_on_every_screen() => Run(() =>
    {
        var user = GetForegroundWindow();
        using var tone = new Tone("MouseTone.exe", 0, "#20c0a0", 120);
        using (var mouse = new Mouse())
            foreach (var screen in Screens.All().OrderByDescending(s => s.Main)) MoveTo(screen, mouse, user);
        SetForegroundWindow(user);
    });

    [Fact]
    public void A_big_picture_keeps_its_size_on_the_way_to_a_smaller_screen_and_back() => Run(() =>
    {
        var user = GetForegroundWindow();
        var main = MainScreen();
        var full = new Area(main.Work.X, main.Work.Bottom - 240, main.Work.Width, 240);
        var size = Placement.SizeOf(full, main);
        if (Screens.All().FirstOrDefault(s => s.Work.Width / s.Scale < size.Width) is not { } smaller) return; // takes a second screen
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        var file = Path.Combine(folder, "settings.json");
        new Settings { Program = "NotRunning.exe", Size = size, Spot = Placement.SpotOf(full, main) }.Save(file);
        using (var visualizer = new Visualizer(file))
        using (var mouse = new Mouse())
        {
            Assert.Equal(full, visualizer.Picture);
            var frame = new MoveFrame(visualizer);
            frame.Start();
            Pump(0.3);

            mouse.Drag(full.X + full.Width / 2, full.Y + full.Height / 2, smaller.Work.X + smaller.Work.Width / 2, smaller.Work.Y + smaller.Work.Height / 2);
            var there = visualizer.Picture;
            Assert.Equal((smaller, smaller.Work.Width), (visualizer.Screen, there.Width));
            mouse.Drag(there.X + there.Width / 2, there.Y + there.Height / 2, full.X + full.Width / 2, full.Y + full.Height / 2);
            Assert.Equal((full.Width, full.Height), (visualizer.Picture.Width, visualizer.Picture.Height));
            frame.Stop();
        }
        using (var again = new Visualizer(file)) Assert.Equal((full.Width, full.Height), (again.Picture.Width, again.Picture.Height));
        Directory.Delete(folder, true);
        SetForegroundWindow(user);
    });

    [Fact]
    public void The_transparency_follows_the_mouse_and_is_saved_when_it_lets_go() => Run(() =>
    {
        var user = GetForegroundWindow();
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        var file = Path.Combine(folder, "settings.json");
        new Settings { Program = "FadeMouse.exe" }.Save(file);
        using (var tone = new Tone("FadeMouse.exe", 0, "", 40))
        using (var visualizer = new Visualizer(file))
        using (var mouse = new Mouse())
        {
            using var backdrop = Backdrop.Show(visualizer.Picture);
            Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 6);
            Pump(1.5);
            var full = TransparencyTests.Strength(visualizer.Picture);
            var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
            menu.Toggle();
            Pump(0.5);
            Click(menu.SettingsButton);
            Pump(0.3);
            Area slider = On(menu.TransparencySlider);
            mouse.Glide(slider.X + slider.Width / 5, slider.Y + slider.Height / 2, 0.1);
            mouse.Press();
            foreach (var part in new[] { 2.0 / 3, 2 }) // the second time far beyond the end
            {
                mouse.Glide((int)(slider.X + slider.Width * part), slider.Y + slider.Height / 2);
                Pump(0.1);
                var opacity = 1 - visualizer.Settings.Transparency / 100.0;
                Assert.InRange(visualizer.Settings.Transparency, part < 1 ? 58 : 90, part < 1 ? 63 : 90);
                Assert.InRange(TransparencyTests.Strength(visualizer.Picture) / full, opacity - 0.06, opacity + 0.06);
                Assert.Equal(0, Settings.Load(file).Transparency); // not with every step
            }
            mouse.Release();
            Assert.Equal(90, Settings.Load(file).Transparency);
            menu.Close();
        }
        Directory.Delete(folder, true);
        SetForegroundWindow(user);
    });

    [Fact]
    public void Colours_and_the_sensitivity_follow_the_mouse() => Run(() =>
    {
        var user = GetForegroundWindow();
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        var file = Path.Combine(folder, "settings.json");
        new Settings { Program = "NotRunning.exe", Colours = ColourName.Ice }.Save(file);
        using (var visualizer = new Visualizer(file))
        using (var mouse = new Mouse())
        {
            var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
            menu.Toggle();
            Pump(0.6);
            var editor = menu.Editor;
            mouse.Click((RadioButton)menu.ThemeTiles.Children[^1]);
            Assert.True(editor.IsVisible);
            mouse.Click((System.Windows.FrameworkElement)editor.Colours.Children[2]);

            Area field = On(editor.Field), hue = On(editor.HueSlider);
            mouse.Drag(hue.X + hue.Width / 10, hue.Y + hue.Height / 2, (int)editor.HueSlider.PointToScreen(new(10 + (editor.HueSlider.ActualWidth - 20) / 3, 0)).X, hue.Y + hue.Height / 2); // not at the handle
            mouse.Drag(field.X + 10, field.Y + 10, field.X + field.Width * 3 / 4, field.Y + field.Height / 4);
            Mixed(120, 0.75, 0.75);
            mouse.Drag(field.X + 10, field.Y + 10, field.X - 60, field.Bottom + 60); // beyond the corner: black, which has no hue
            Assert.Equal(new Rgb(0, 0, 0), editor.Draft.Colours[2]);
            mouse.Drag(field.X + 10, field.Y + 10, field.Right + 60, field.Y - 60);
            Mixed(120, 1, 1); // but the hue has not been forgotten
            var mixed = editor.Draft.Colours;
            mouse.Click(Find<Button>(editor, b => b.Content as string == "Save")!);
            Assert.False(editor.IsVisible);
            Assert.Equal(mixed, Settings.Load(file).Themes.Single().Colours);

            // Esc in the middle of a pull: what the mouse does after that has no effect
            foreach (var part in new[] { field, hue })
            {
                mouse.Click(menu.EditButton);
                mouse.Click((System.Windows.FrameworkElement)editor.Colours.Children[2]); // the first one is white, which has no hue
                mouse.Glide(part.X + part.Width / 4, part.Y + part.Height / 2, 0.1);
                mouse.Press();
                mouse.Glide(part.X + part.Width / 2, part.Y + part.Height / 2, 0.1);
                Assert.NotEqual(mixed, visualizer.Colours.Stops);
                Mouse.Escape(Handle(menu));
                mouse.Glide(part.X + part.Width * 3 / 4, part.Y + part.Height / 2, 0.1);
                mouse.Release();
                Assert.False(editor.IsVisible);
                Assert.Equal(mixed, visualizer.Colours.Stops);
            }

            mouse.Click(menu.EditButton);
            mouse.Click(editor.DeleteButton);
            mouse.Click(editor.DeleteButton); // a double click
            Assert.Equal("Really delete?", editor.DeleteButton.Content);
            Assert.Single(Settings.Load(file).Themes);
            Pump(0.6);
            mouse.Click(editor.DeleteButton);
            Assert.Empty(Settings.Load(file).Themes);

            Area slider = On(menu.SensitivitySlider);
            var before = File.GetLastWriteTimeUtc(file);
            mouse.Glide(slider.X + slider.Width / 5, slider.Y + slider.Height / 2, 0.1);
            mouse.Press();
            mouse.Glide(slider.X + slider.Width * 4 / 5, slider.Y + slider.Height / 2);
            Assert.InRange(visualizer.Sensitivity, 78, 84);
            Assert.False(menu.AutomaticSwitch.IsChecked);
            Assert.Equal(before, File.GetLastWriteTimeUtc(file)); // not with every step
            mouse.Release();
            Assert.Equal(visualizer.Sensitivity, Settings.Load(file).Sensitivity);
            mouse.Click(menu.AutomaticSwitch);
            Assert.Null(Settings.Load(file).Sensitivity);
            menu.Close();

            void Mixed(double hueWanted, double saturation, double value)
            {
                var colour = Hsv.From(editor.Draft.Colours[2]);
                Assert.True(Math.Abs(colour.Hue - hueWanted) < 3 && Math.Abs(colour.Saturation - saturation) < 0.02 && Math.Abs(colour.Value - value) < 0.02, $"{colour}");
            }
        }
        Directory.Delete(folder, true);
        SetForegroundWindow(user);
    });

    private static void MoveTo(ScreenInfo screen, Mouse mouse, IntPtr user)
    {
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        string file = Path.Combine(folder, "settings.json"), smoothness = Path.Combine(folder, "smoothness.txt");
        var settings = new Settings { Program = "MouseTone.exe" };
        settings.Save(file);
        const int room = 520;
        var (middleX, middleY) = FreePlace(screen, room);
        using var backdrop = Backdrop.Show(Around(new(middleX, middleY, 0, 0), room));
        Area end;
        using (var visualizer = new Visualizer(file, new FrameLog(9, smoothness, () => { })))
        {
            var frame = new MoveFrame(visualizer);
            var menu = new MenuWindow(visualizer, frame, NoAutostart, NoUpdates);
            var home = visualizer.Picture;
            var bigger = screen.Scale / visualizer.Screen.Scale;
            Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 5);

            Start();
            Mouse.Escape(Handle(frame)); // at once, without clicking the frame before
            Assert.False(frame.IsVisible);
            Pump(0.5);
            Start();
            Pump(0.5); // the measurement begins two seconds after the first picture
            Assert.False(File.Exists(smoothness));

            mouse.Click(home.X + home.Width / 2, home.Y + home.Height / 2); // touching it is not moving it
            Assert.Equal(settings, Settings.Load(file));

            // to the middle of the screen, or right beside it if another program is always in front there
            int insideX = home.Width / 3, insideY = home.Height / 2;
            mouse.Drag(home.X + insideX, home.Y + insideY, middleX, middleY, 0.8);
            Expect(middleX - insideX * bigger, middleY - insideY * bigger, home.Width * bigger, home.Height * bigger);

            Pull(Grip.TopLeft, -150, -90);
            Pull(Grip.TopRight, 90, 30);
            Pull(Grip.BottomLeft, 60, 50);
            Pull(Grip.BottomRight, -70, -20);

            // as far as the mouse goes, which is above the taskbar, and back to the middle; other programs may lie on top in the corner
            var before = visualizer.Picture;
            int width = before.Width, height = before.Height;
            mouse.Glide(before.X + width / 2, before.Y + height / 2, 0.1);
            mouse.Press();
            mouse.Glide(screen.Area.Right - 1, screen.Area.Bottom - 1);
            Expect(screen.Work.Right - width, screen.Work.Bottom - height, width, height);
            mouse.Glide(screen.Area.X, screen.Area.Y);
            Expect(screen.Work.X, screen.Work.Y, width, height);
            mouse.Glide(middleX, middleY);
            mouse.Release();
            Expect(middleX - width / 2, middleY - height / 2, width, height);

            Assert.False(File.Exists(smoothness)); // everything above was measured
            Assert.InRange(SecondsUntil(() => File.Exists(smoothness)), 0, 9.9);
            var result = File.ReadAllText(smoothness);
            Assert.InRange(double.Parse(Regex.Match(result, @"longest=([\d.]+)ms").Groups[1].Value, CultureInfo.InvariantCulture), 0, 100);
            File.AppendAllText(Path.Combine(Pictures(), "dragging.txt"), $"{screen.Area.Width}x{screen.Area.Height} {result}");

            SetForegroundWindow(user); // clicking elsewhere does not end it
            Pump(0.3);
            Assert.True(frame.IsVisible);
            Press("Done");
            Assert.False(frame.IsVisible);

            // it is really there, and clicks go through again
            end = visualizer.Picture;
            var levels = new float[Bars.Count];
            visualizer.CopyLevels(levels);
            using (var picture = Screenshot(end)) Assert.Equal(StyleName.Bars, Look.Style(picture, screen.Scale, levels, visualizer.Cover));
            var around = Around(end, 60);
            for (var x = 0; x < around.Width; x += 9)
                for (var y = 0; y < around.Height; y += 9)
                    Assert.Equal(backdrop.Handle, WindowFromPoint(new Point(around.X + x, around.Y + y)));
            var clicks = backdrop.Clicks;
            mouse.Click(middleX, middleY);
            Assert.Equal(clicks + 1, backdrop.Clicks);
            Assert.Equal(end, visualizer.Picture);
            frame.Close();
            menu.Close();

            void Start()
            {
                menu.Toggle();
                Pump(0.4);
                mouse.Click(menu.MoveButton);
                Assert.InRange(SecondsUntil(() => GetForegroundWindow() == Handle(frame)), 0, 1);
                Assert.True(frame.IsVisible);
                Assert.False(menu.IsVisible);
            }

            void Press(string button) => mouse.Click(Find<Button>(frame, b => Equals(b.Content, button))!);

            void Pull(Grip grip, int dx, int dy)
            {
                var before = visualizer.Picture;
                bool left = grip is Grip.TopLeft or Grip.BottomLeft, top = grip is Grip.TopLeft or Grip.TopRight;
                int x = left ? before.X : before.Right - 1, y = top ? before.Y : before.Bottom - 1;
                mouse.Drag(x, y, x + dx, y + dy, 0.3);
                Expect(left ? before.X + dx : before.X, top ? before.Y + dy : before.Y, before.Width + (left ? -dx : dx), before.Height + (top ? -dy : dy));
            }

            void Expect(double x, double y, double width, double height)
            {
                var real = Bounds(Overlays().Single());
                Assert.InRange(real.X, x - 1, x + 1);
                Assert.InRange(real.Y, y - 1, y + 1);
                Assert.InRange(real.Width, width - 1, width + 1);
                Assert.InRange(real.Height, height - 1, height + 1);
                Assert.True(screen.Work.Contains(real), $"{real} is not inside {screen.Work}");
                Assert.True(visualizer.Showing);
            }
        }

        using (var again = new Visualizer(file))
        {
            Assert.Equal(end, Bounds(Overlays().Single()));
            var frame = new MoveFrame(again);
            frame.Start();
            Pump(0.5);
            mouse.Click(Find<Button>(frame, b => Equals(b.Content, "Reset"))!);
            using (var first = new Visualizer(Path.Combine(folder, "first.json"))) Assert.Equal(first.Picture, again.Picture);
            Assert.Equal(settings, Settings.Load(file));
            mouse.Click(Find<Button>(frame, b => Equals(b.Content, "Done"))!); // the frame has moved along
            Assert.False(frame.IsVisible);
            frame.Close();
        }
        Directory.Delete(folder, true);
    }
}
