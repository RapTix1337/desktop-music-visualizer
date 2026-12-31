using System.Diagnostics;
using System.Drawing;
using System.Windows.Automation;
using System.Windows.Controls;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;
using Graphics = MusicVisualizer.App.Overlay.Graphics;

namespace MusicVisualizer.Tests;

/// <summary>Chooses styles and colours in the real menu and looks at the screen. Saves a picture of each style.</summary>
[Collection("Screen"), Trait("Category", "Windows")]
public class LookTests
{
    [Theory]
    [InlineData(StyleName.Bars)]
    [InlineData(StyleName.Wave)]
    [InlineData(StyleName.Mirror)]
    [InlineData(StyleName.Dots)]
    [InlineData(StyleName.Ring)]
    public void The_graphics_card_draws_exactly_what_the_style_wants(StyleName style) => Run(() =>
    {
        var levels = Enumerable.Range(0, Bars.Count).Select(i => 0.1f + 0.8f * i / Bars.Count).ToArray();
        var palette = Palette.Fixed(ColourName.Ice)!;
        var tolerance = style == StyleName.Mirror ? 10 : 4; // its thin bars consist mostly of smoothed edges
        foreach (var (scale, opacity) in new[] { (1, 1f), (1.25, 1f), (1, 0.4f) })
        {
            if (style == StyleName.Wave && opacity < 1) continue; // its layers lie on top of each other and fade one by one
            var area = Around(new(MainScreen().Work.Right - 400, MainScreen().Work.Bottom - 200, 0, 0), 160);
            using var backdrop = Backdrop.Show(area);
            using var window = new OverlayWindow();
            window.MoveTo(area, raise: true);
            using var graphics = new Graphics(window.Handle, new(area.Width, area.Height, scale), allowSoftware: false);
            graphics.Use(palette);
            graphics.Begin(opacity);
            Styles.Create(style).Draw(graphics, levels, (float)(area.Width / scale), (float)(area.Height / scale), 0);
            graphics.End(1);
            SetWindowPos(window.Handle, -1, 0, 0, 0, 0, 0x53); // shows it
            Pump(0.15);
            using var picture = Screenshot(area);
            Assert.InRange(Look.WorstSquare(picture, scale, style, levels, palette, opacity), 0, tolerance);
        }
    });

    /// <summary>The window makes everything transparent, a group only the style. In both ways no shape may shine through another.</summary>
    [Theory]
    [InlineData(StyleName.Bars)]
    [InlineData(StyleName.Wave)]
    [InlineData(StyleName.Mirror)]
    [InlineData(StyleName.Dots)]
    [InlineData(StyleName.Ring)]
    public void Transparency_goes_for_the_style_as_a_whole(StyleName style) => Run(() =>
    {
        var levels = Enumerable.Range(0, Bars.Count).Select(i => 0.1f + 0.8f * i / Bars.Count).ToArray();
        var palette = Palette.Fixed(ColourName.Ice)!;
        var tolerance = style == StyleName.Mirror ? 10 : 4; // as above
        foreach (var opacity in new[] { 0.4f, 0.1f }) // 0.1 is the least there is
            foreach (var group in new[] { false, true })
            {
                var area = Around(new(MainScreen().Work.Right - 400, MainScreen().Work.Bottom - 200, 0, 0), 160);
                using var backdrop = Backdrop.Show(area);
                using var window = new OverlayWindow();
                if (!group) OverlayWindow.SetOpacity(window.Handle, opacity);
                window.MoveTo(area, raise: true);
                using var graphics = new Graphics(window.Handle, new(area.Width, area.Height, 1), allowSoftware: false);
                graphics.Use(palette);
                graphics.Begin(1);
                if (group) graphics.BeginGroup(opacity);
                Styles.Create(style).Draw(graphics, levels, area.Width, area.Height, 0);
                if (group) graphics.EndGroup();
                graphics.End(1);
                SetWindowPos(window.Handle, -1, 0, 0, 0, 0, 0x53); // shows it
                Pump(0.15);
                using var picture = Screenshot(area);
                Assert.InRange(Look.WorstSquare(picture, 1, style, levels, palette, opacity), 0, tolerance);
                Assert.True(Look.WorstSquare(picture, 1, style, levels, palette, 0) > 5, "nothing to be seen");
            }
    });

    [Fact]
    public void It_is_drawn_in_the_scaling_of_its_screen() => Run(() =>
    {
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        var file = Path.Combine(folder, "settings.json");
        var screen = MainScreen() with { Scale = 1.5 };
        // so high that the dots have their full size, which depends on nothing but the scaling
        new Settings { Program = "NotRunning.exe", Style = StyleName.Dots, Colours = ColourName.Ice, Size = new(400, 250) }.Save(file);
        using (var visualizer = new Visualizer(file, null, () => [screen]))
        {
            Assert.Equal((600, 375), (visualizer.Picture.Width, visualizer.Picture.Height));
            using var backdrop = Backdrop.Show(visualizer.Picture);
            visualizer.Pin(true);
            Assert.InRange(SecondsUntil(() => visualizer.Showing), 0, 0.5);
            Pump(1);
            var levels = new float[Bars.Count];
            visualizer.CopyLevels(levels);
            using var picture = Screenshot(visualizer.Picture);
            Assert.InRange(Look.Difference(picture, screen.Scale, StyleName.Dots, levels, Palette.Fixed(ColourName.Ice)!), 0, 12);
        }
        Directory.Delete(folder, true);
    });

    [Fact]
    public void Every_style_and_palette_can_be_chosen_in_the_menu() => Run(() =>
    {
        var folder = Directory.CreateTempSubdirectory("mv-").FullName;
        var file = Path.Combine(folder, "settings.json");
        new Settings { Program = "LookTone.exe", Style = StyleName.Ring, Colours = ColourName.White }.Save(file); // not what is chosen first
        using var tone = new Tone("LookTone.exe", 0, "#20c0a0", 60);
        using (var visualizer = new Visualizer(file))
        {
            var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), NoAutostart, NoUpdates);
            using var backdrop = Backdrop.Show(Around(visualizer.Picture.Union(visualizer.OtherPicture), 12));
            Assert.InRange(SecondsUntil(() => visualizer.Showing && visualizer.Cover != Palette.Ember), 0, 5);
            menu.Toggle();
            Pump(1);

            foreach (var colours in Enum.GetValues<ColourName>())
            {
                var palette = Palette.Fixed(colours) ?? visualizer.Cover;
                var before = visualizer.Settings.Style;
                Assert.InRange(Choose(colours == ColourName.AlbumCover ? "Album cover" : colours.ToString(), 1, (picture, levels) =>
                    Look.Colours(picture, visualizer.Screen.Scale, levels, before, visualizer.Cover) == colours), 0, 1);
                foreach (var style in Enum.GetValues<StyleName>())
                {
                    Assert.InRange(Choose(style.ToString(), 0.2, (picture, levels) => Look.Style(picture, visualizer.Screen.Scale, levels, palette) == style), 0, 0.2);
                    Pump(0.05);
                    var levels = new float[Bars.Count];
                    visualizer.CopyLevels(levels);
                    using var picture = Screenshot(visualizer.Picture);
                    Assert.InRange(Look.Difference(picture, visualizer.Screen.Scale, style, levels, palette), 0, 12);
                    if (colours == ColourName.AlbumCover) picture.Save(Path.Combine(Pictures(), $"style-{style}.png".ToLowerInvariant()));

                    var saved = Settings.Load(file);
                    Assert.Equal((style, colours), (saved.Style, saved.Colours));
                    Assert.Equal([style.ToString(), colours == ColourName.AlbumCover ? "Album cover" : colours.ToString()], Tiles().Where(t => t.IsChecked == true).Select(AutomationProperties.GetName));
                }
            }
            menu.Close();

            // clicks a tile, takes pictures of the screen for so many seconds and returns when the first one was taken in which it has worked
            double Choose(string tile, double within, Func<Bitmap, float[], bool> worked)
            {
                Click(Tiles().Single(t => AutomationProperties.GetName(t) == tile));
                var watch = Stopwatch.StartNew();
                var taken = new List<(double Seconds, Bitmap Picture, float[] Levels)>(); // comparing them in between would take too long
                do
                {
                    var levels = new float[Bars.Count];
                    visualizer.CopyLevels(levels);
                    var picture = Screenshot(visualizer.Picture);
                    taken.Add((watch.Elapsed.TotalSeconds, picture, levels));
                    Pump(within / 20);
                }
                while (taken[^1].Seconds < within);
                Assert.True(menu.IsVisible);
                var first = taken.Where(t => worked(t.Picture, t.Levels)).Select(t => t.Seconds).FirstOrDefault(double.PositiveInfinity);
                taken.ForEach(t => t.Picture.Dispose());
                return first;
            }

            IEnumerable<RadioButton> Tiles() => menu.StyleTiles.Children.Cast<RadioButton>().Concat(menu.ColourTiles.Children.Cast<RadioButton>());
        }
        Directory.Delete(folder, true);
    });
}
