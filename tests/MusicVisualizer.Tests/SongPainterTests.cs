using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;
using Graphics = MusicVisualizer.App.Overlay.Graphics;

namespace MusicVisualizer.Tests;

/// <summary>Text and covers of invented songs. One of the tests shows windows, so they do not run together with others that do.</summary>
[Collection("Screen")]
public sealed class SongPainterTests : IDisposable
{
    private readonly BlockingCollection<SongPicture?> _painted = [];
    private readonly SongPainter _painter;

    public SongPainterTests() => _painter = new(_painted.Add);

    public void Dispose() => _painter.Dispose();

    internal static readonly Song[] Songs =
    [
        new("Paper Lanterns", "The Low Tide Club", "Harbour Lights"),
        new("We Never Quite Made It Home Before the Rain Came Down on the Old Harbour Road (Extended Mix)", "Nora Fieldgate & The Weekday Choir with the Orchestra of the Second Floor", "Umbrella Weather"),
        new("夜に駆ける雨の歌", "東京の週末", "傘の天気"),
        new("夜に駆ける雨の歌と海の向こうの小さな町の長い長い冬の物語と春を待つ人たちの声と灯り", "東京の週末と港の合唱団と二階の小さなオーケストラ、そして雨の日の友人たち", ""),
        new("أغنية المطر الطويلة", "فرقة المساء", "أضواء الميناء"),
        new("أغنية المطر الطويلة التي لم تنته قبل أن نصل إلى البيت القديم على طريق الميناء في المساء", "فرقة المساء مع جوقة أيام الأسبوع وأوركسترا الطابق الثاني في المدينة", ""),
        new("Дождь 🎵 ночь ❤️", "", ""),
        new("ÄÖÜ Ångström fjørd gypsy jqy|{}", "Çağrı Ğüneş jqy", "Ñandú"),
        new("Donaudampfschifffahrtsgesellschaftskapitänsmützenabzeichenverkäuferin", "Ohneleerzeichenundohnependeimtextdergarnichtaufhoert", ""),
    ];

    public static TheoryData<int> Numbers => [.. Enumerable.Range(0, Songs.Length)];

    [Theory]
    [MemberData(nameof(Numbers))]
    public void No_text_is_cut_off(int song)
    {
        foreach (var layout in new[] { SongLayout.Line, SongLayout.Card, SongLayout.Beside })
            foreach (var ring in new[] { false, true })
                foreach (var scale in new[] { 1, 1.25 }) NothingIsCutOff(song, layout, ring, scale);
    }

    private void NothingIsCutOff(int song, SongLayout layout, bool ring, double scale)
    {
        var picture = Paint(Songs[song], layout, ring, scale, null)!;
        var (text, margin) = (picture.Text, (int)((SongPicture.Margin - 1) * scale));
        var touched = Enumerable.Range(0, text.Width * text.Height).Where(i => text.Data[i * 4 + 3] > 200).Select(i => (X: i % text.Width, Y: i / text.Width)).ToList();
        Assert.True(touched.Count > 300);
        var where = $"{layout}, ring {ring}, {scale}: x {touched.Min(p => p.X)}..{touched.Max(p => p.X)}, y {touched.Min(p => p.Y)}..{touched.Max(p => p.Y)} in {text.Width} x {text.Height}";
        Assert.True(touched.All(p => p.X >= margin && p.X < text.Width - margin && p.Y >= margin && p.Y < text.Height - margin), where);
        // a short title stays where it belongs
        if (Songs[song].Title.Length > 25 || ring) return;
        var middle = touched.Average(p => p.X) / text.Width;
        Assert.True(layout == SongLayout.Beside ? middle > 0.6 : middle < 0.4, $"{middle} {where}");
    }

    [Theory]
    [InlineData(SongLayout.Card, 200, 90)]
    [InlineData(SongLayout.Card, 480, 60)]
    [InlineData(SongLayout.Card, 480, 90)]
    [InlineData(SongLayout.Beside, 200, 90)]
    public void The_text_is_painted_for_the_place_where_it_is_drawn(SongLayout layout, int width, int height)
    {
        var picture = Paint(Songs[0], layout, false, 1, Picture(64, 64, (0, 0)), width, height)!;
        Assert.Equal(SongPicture.Arrange(picture.Request, true, true, width, height), picture.SpaceIn(width, height));
    }

    [Fact]
    public void Covers_are_cut_to_a_square_and_broken_ones_do_without()
    {
        var wide = Paint(Songs[0], SongLayout.Card, false, 1, Picture(160, 90, (40, 0)))!.Cover!;
        Assert.Equal((90, 90), (wide.Width, wide.Height));
        Assert.Equal((0, 0, 255, 255), At(wide, 45, 45)); // red in the middle
        Assert.Equal((0, 0, 255, 255), At(wide, 2, 45)); // the green parts at the sides are gone
        Assert.Equal(0, At(wide, 0, 0).Opacity); // round corners

        var round = Paint(Songs[0], SongLayout.Card, true, 1, Picture(64, 64, (0, 0)))!.Cover!;
        Assert.Equal(round.Width, round.Height);
        Assert.Equal((0, 255), (At(round, round.Width / 8, round.Width / 8).Opacity, At(round, round.Width / 2, 1).Opacity));

        Assert.Null(Paint(Songs[0], SongLayout.Card, false, 1, [1, 2, 3])!.Cover);
        Assert.Null(Paint(Songs[0], SongLayout.Line, false, 1, Picture(64, 64, (0, 0)))!.Cover);
        Assert.Null(Paint(Songs[0], SongLayout.Card, false, 1, null, width: 120, height: 40)); // no room

        static (int Blue, int Green, int Red, int Opacity) At(Pixels p, int x, int y) => (p.Data[(y * p.Width + x) * 4], p.Data[(y * p.Width + x) * 4 + 1], p.Data[(y * p.Width + x) * 4 + 2], p.Data[(y * p.Width + x) * 4 + 3]);
    }

    [Fact]
    public void Only_the_latest_request_counts_and_nothing_is_painted_twice()
    {
        var done = new List<SongPicture?>();
        using (var painter = new SongPainter(p => { lock (done) done.Add(p); Thread.Sleep(20); }))
        {
            for (var i = 0; i < 200; i++) painter.Paint(Request(new($"Number {i}", "", ""), SongLayout.Card, false, 1, null, 480, 90));
            Assert.True(SpinWait.SpinUntil(() => { Thread.Sleep(20); lock (done) return done is [.., { Cue.Song.Title: "Number 199" }]; }, 10000));
            lock (done)
            {
                Assert.InRange(done.Count, 1, 20);
                done.Clear();
            }
            painter.Paint(Request(new("Number 199", "", ""), SongLayout.Card, false, 1, null, 480, 90));
            Thread.Sleep(200);
            lock (done) Assert.Empty(done);
            painter.Paint(null);
            Thread.Sleep(200);
            lock (done) Assert.Equal([null], done);
        }
    }

    /// <summary>Saves a sheet for the eye: odd songs on light and dark ground, at 100 % and 125 %.</summary>
    [Theory, Trait("Category", "Windows")]
    [InlineData(1)]
    [InlineData(1.25)]
    public void Odd_songs_on_the_real_screen(double scale) => Run(() =>
    {
        const int width = 480, height = 90, gap = 14;
        var layouts = new[] { SongLayout.Line, SongLayout.Card, SongLayout.Beside };
        int pitchX = (int)((width + 2 * gap) * scale), pitchY = (int)((height + 2 * gap) * scale);
        foreach (var (name, ground) in new[] { ("light", Color.FromArgb(255, 250, 246)), ("dark", Color.FromArgb(24, 28, 40)) })
        {
            using var sheet = new Bitmap(pitchX * layouts.Length, pitchY * Songs.Length);
            using var pen = System.Drawing.Graphics.FromImage(sheet);
            var work = MainScreen().Work;
            var area = new Area(work.Right - pitchX - 20, work.Bottom - pitchY - 20, pitchX, pitchY);
            using var backdrop = Backdrop.Show(area, ground);
            using var window = new OverlayWindow();
            window.MoveTo(area, raise: true);
            using var graphics = new Graphics(window.Handle, new(area.Width, area.Height, scale), allowSoftware: false);
            graphics.Use(Palette.Ember);
            var levels = Enumerable.Range(0, Bars.Count).Select(i => 0.2f + 0.6f * i / Bars.Count).ToArray();
            for (var row = 0; row < Songs.Length; row++)
                for (var column = 0; column < layouts.Length; column++)
                {
                    var song = Paint(Songs[row], layouts[column], false, scale, row % 2 == 0 ? Picture(64, 64, (0, 0)) : null)!;
                    var space = song.SpaceIn(width, height)!;
                    graphics.Begin(1);
                    graphics.StartAt(gap + space.Bars.X, gap + space.Bars.Y);
                    Styles.Create(StyleName.Bars).Draw(graphics, levels, space.Bars.Width, space.Bars.Height, 0);
                    graphics.StartAt(gap, gap);
                    Renderer.Draw(graphics, song, space, new(80, 200, false, 1, default), levels, 1);
                    graphics.End(1);
                    SetWindowPos(window.Handle, -1, 0, 0, 0, 0, 0x53); // shows it
                    Pump(0.1);
                    using var picture = Screenshot(area);
                    pen.DrawImage(picture, column * pitchX, row * pitchY);
                }
            sheet.Save(Path.Combine(Pictures(), $"song-texts-{name}-{scale * 100:0}.png"));
        }
    });

    private SongPicture? Paint(Song song, SongLayout layout, bool ring, double scale, byte[]? cover, int width = 480, int height = 90)
    {
        _painter.Paint(Request(song, layout, ring, scale, cover, ring ? 220 : width, ring ? 220 : height));
        Assert.True(_painted.TryTake(out var picture, 10000));
        return picture;
    }

    private static SongRequest Request(Song song, SongLayout layout, bool ring, double scale, byte[]? cover, int width, int height) =>
        new(new(song, layout, 0), new() { Layout = layout, Album = true, Progress = true }, cover, true, Palette.Ember.Text, ring, width, height, scale);

    /// <summary>Red, with green stripes of some width at the sides and at top and bottom.</summary>
    private static byte[] Picture(int width, int height, (int Sides, int Ends) green)
    {
        using var bitmap = new Bitmap(width, height);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Lime);
            g.FillRectangle(Brushes.Red, green.Sides / 2, green.Ends, width - green.Sides, height - 2 * green.Ends);
        }
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        return png.ToArray();
    }
}
