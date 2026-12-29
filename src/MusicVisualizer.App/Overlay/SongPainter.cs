using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Overlay;

/// <summary>What to write about a song, and into what kind of picture.</summary>
/// <param name="Cover">A picture file, or null.</param>
/// <param name="HasLength">Whether there can be a progress line.</param>
/// <param name="Colour">Of everything but the title.</param>
/// <param name="Width">Of the picture, in pixels of a screen with 100 %.</param>
internal sealed record SongRequest(SongCue Cue, SongInfo Info, byte[]? Cover, bool HasLength, Rgb Colour, bool Ring, float Width, float Height, double Scale);

/// <summary>The finished text and cover.</summary>
/// <param name="HasCover">Whether there is one at all. <paramref name="Cover"/> is null as well if there is no room for it.</param>
/// <param name="HasSecond">Whether there is anything below the title.</param>
/// <param name="Text">With a margin of <see cref="Margin"/> around it.</param>
internal sealed record SongPicture(SongRequest Request, bool HasCover, bool HasSecond, Pixels Text, Pixels? Cover)
{
    /// <summary>Room for the shadow of the text, in pixels of a screen with 100 %.</summary>
    public const float Margin = 6;

    public SongCue Cue => Request.Cue;
    public SongInfo Info => Request.Info;

    /// <summary>The parts of a picture that may have got another size in the meantime.</summary>
    public SongSpace? SpaceIn(float width, float height) => Arrange(Request, HasCover, HasSecond, width, height);

    public static SongSpace? Arrange(SongRequest request, bool cover, bool second, float width, float height) =>
        SongSpace.Arrange(request.Info.Layout, request.Ring, width, height, cover, second, request.Info.Progress && request.HasLength);
}

/// <summary>
/// Writes text and prepares covers, on a thread of its own because that takes longer than there is time between two pictures.
/// While it is busy, only the latest request waits.
/// </summary>
internal sealed class SongPainter : IDisposable
{
    private const float Inset = 2; // so that the outline is not cut off
    private const int BiggestSource = 1024;
    private static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    private static readonly Brush Dark = Frozen(new SolidColorBrush(Color.FromArgb(209, 0x1c, 0x0f, 0x22)));
    private static readonly Pen Outline = Frozen(new Pen(Dark, 3) { LineJoin = PenLineJoin.Round });
    private static readonly Effect Shadow = Frozen(new DropShadowEffect { BlurRadius = Margin, ShadowDepth = 0, Opacity = 0.7, Color = Color.FromRgb(0x12, 0x08, 0x1a) });
    private const float Margin = SongPicture.Margin;

    private readonly Action<SongPicture?> _done;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Lock _gate = new();
    private SongRequest? _wanted;
    private volatile bool _stopping;
    private (byte[]? File, BitmapSource? Picture) _source;
    private (byte[]? File, bool Ring, int Side, Rgb Colour, Pixels? Pixels) _cover;

    /// <param name="done">Receives everything that has been asked for or replaced it, in the same order; null for nothing.</param>
    public SongPainter(Action<SongPicture?> done)
    {
        _done = done;
        _thread = new Thread(Run) { IsBackground = true, Name = "Song infos" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>Costs nothing if it is the same as last time.</summary>
    public void Paint(SongRequest? request)
    {
        lock (_gate)
        {
            if (request == _wanted) return;
            _wanted = request;
        }
        if (!_stopping) _wake.Set();
    }

    public void Dispose()
    {
        _stopping = true;
        _wake.Set();
        _thread.Join();
    }

    private void Run()
    {
        while (_wake.WaitOne() && !_stopping)
        {
            SongRequest? request;
            lock (_gate) request = _wanted;
            SongPicture? picture = null;
            try { picture = request is null ? null : Paint(request, ref _source, ref _cover); }
            catch (Exception e) { Debug.WriteLine(e); } // an odd font or character must not end the program
            _done(picture);
        }
    }

    private static SongPicture? Paint(SongRequest request, ref (byte[]? File, BitmapSource? Picture) source, ref (byte[]? File, bool Ring, int Side, Rgb Colour, Pixels? Pixels) cover)
    {
        var second = request.Cue.Song.SecondRow(request.Info.Album);
        var sample = request.Cue.Song == Song.Sample;
        if (source.File != request.Cover) source = (request.Cover, request.Cover is null ? null : Read(request.Cover));
        var hasCover = sample || source.Picture is not null;
        if (SongPicture.Arrange(request, hasCover, second.Length > 0, request.Width, request.Height) is not { } space) return null;
        if (space.Cover is { } place)
        {
            var side = Math.Max(1, (int)Math.Round(place.Width * request.Scale));
            if ((request.Cover, request.Ring, side, request.Colour) != (cover.File, cover.Ring, cover.Side, cover.Colour) || cover.Pixels is null)
                cover = (request.Cover, request.Ring, side, request.Colour, PaintCover(source.Picture, request.Ring, side, 8 * request.Scale, request.Colour));
        }
        else cover = default;
        return new(request, hasCover, second.Length > 0, PaintText(request, space, second), cover.Pixels);
    }

    private static Pixels PaintText(SongRequest request, SongSpace space, string second)
    {
        var visual = new DrawingVisual { Effect = Shadow };
        using (var drawing = visual.RenderOpen())
        {
            var width = space.Text.Width - 2 * Inset;
            var (title, colour) = (request.Cue.Song.Title, Frozen(new SolidColorBrush(Color.FromRgb(request.Colour.R, request.Colour.G, request.Colour.B))));
            if (space.OneRow)
            {
                var beside = Row(second, space.SecondSize, FontWeights.Normal, width, Side.Left).WidthIncludingTrailingWhitespace;
                var first = Row(title, space.TitleSize, FontWeights.SemiBold, SongSpace.TitleRoom(width, (float)beside), Side.Left);
                var from = second.Length == 0 ? width : first.WidthIncludingTrailingWhitespace + SongSpace.Between;
                Write(first, Brushes.White, 0, space.TitleBaseline);
                if (width - from > 1) Write(Row(second, space.SecondSize, FontWeights.Normal, width - from, Side.Left), colour, from, space.SecondBaseline);
            }
            else
            {
                Write(Row(title, space.TitleSize, FontWeights.SemiBold, width, space.Side, space.TitleRows), Brushes.White, 0, space.TitleBaseline);
                if (second.Length > 0) Write(Row(second, space.SecondSize, FontWeights.Normal, width, space.Side), colour, 0, space.SecondBaseline);
            }

            void Write(FormattedText text, Brush brush, double x, double baseline)
            {
                var rows = Math.Max(1, Math.Round(text.Height / SongSpace.RowHeight));
                var top = baseline - text.Baseline - (rows - 1) * SongSpace.RowHeight;
                var shape = text.BuildGeometry(new(Margin + Inset + x, Margin + top));
                drawing.DrawGeometry(null, Outline, shape);
                drawing.DrawGeometry(brush, null, shape);
            }
        }
        return Finish(visual, (int)Math.Ceiling((space.Text.Width + 2 * Margin) * request.Scale), (int)Math.Ceiling((space.Text.Height + 2 * Margin) * request.Scale), request.Scale);

        FormattedText Row(string text, float size, FontWeight weight, double room, Side side, int rows = 1)
        {
            var backwards = IsRightToLeft(text);
            return new(text, CultureInfo.CurrentUICulture, backwards ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, new(Font, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.White, request.Scale)
            {
                MaxTextWidth = room, MaxLineCount = rows, LineHeight = SongSpace.RowHeight, Trimming = TextTrimming.CharacterEllipsis,
                // for text that runs to the left, left and right change places
                TextAlignment = side == Side.Middle ? TextAlignment.Center : side == Side.Right != backwards ? TextAlignment.Right : TextAlignment.Left,
            };
        }
    }

    /// <summary>Whether the first letter belongs to Hebrew, Arabic or a script like them.</summary>
    private static bool IsRightToLeft(string text) =>
        text.EnumerateRunes().FirstOrDefault(System.Text.Rune.IsLetter).Value is >= 0x590 and < 0x900 or >= 0xFB1D and < 0xFE00 or >= 0xFE70 and < 0xFF00 or >= 0x10800 and < 0x11000 or >= 0x1E800 and < 0x1F000;

    /// <summary>Round for the ring, otherwise with round corners. Without a picture it is a stand-in for the sample.</summary>
    private static Pixels PaintCover(BitmapSource? picture, bool ring, int side, double corners, Rgb colour)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var drawing = visual.RenderOpen())
        {
            var radius = ring ? side / 2.0 : corners;
            var light = Color.FromRgb(colour.R, colour.G, colour.B);
            Brush fill = picture is null ? new LinearGradientBrush(Color.Multiply(light, 0.45f), Color.Multiply(light, 0.2f), 60) : new ImageBrush(picture) { Stretch = Stretch.Fill };
            drawing.DrawRoundedRectangle(fill, null, new(0, 0, side, side), radius, radius);
            if (picture is null)
            {
                var note = new FormattedText("♪", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), side * 0.55, new SolidColorBrush(light), 1);
                drawing.DrawText(note, new((side - note.Width) / 2, (side - note.Height) / 2));
            }
        }
        return Finish(visual, side, side, 1);
    }

    /// <summary>The middle square of a picture file, or null if it is broken.</summary>
    private static BitmapSource? Read(byte[] file)
    {
        try
        {
            var size = BitmapFrame.Create(new MemoryStream(file), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var (width, height) = (size.PixelWidth, size.PixelHeight);
            var picture = new BitmapImage();
            picture.BeginInit();
            (picture.StreamSource, picture.CacheOption, picture.CreateOptions) = (new MemoryStream(file), BitmapCacheOption.OnLoad, BitmapCreateOptions.IgnoreColorProfile);
            if (Math.Min(width, height) > BiggestSource) picture.DecodePixelWidth = (int)((long)width * BiggestSource / Math.Min(width, height));
            picture.EndInit();
            var side = Math.Min(picture.PixelWidth, picture.PixelHeight);
            return Frozen(new CroppedBitmap(picture, new((picture.PixelWidth - side) / 2, (picture.PixelHeight - side) / 2, side, side)));
        }
        catch (Exception e) // whatever is wrong with the file, the text can do without it
        {
            Debug.WriteLine(e);
            return null;
        }
    }

    private static Pixels Finish(Visual visual, int width, int height, double scale)
    {
        var target = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        target.Render(visual);
        var data = new byte[width * height * 4];
        target.CopyPixels(data, width * 4, 0);
        return new(width, height, data);
    }

    private static T Frozen<T>(T part) where T : Freezable
    {
        part.Freeze();
        return part;
    }
}
