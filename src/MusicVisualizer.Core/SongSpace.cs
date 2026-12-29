namespace MusicVisualizer.Core;

/// <summary>A part of the picture, in pixels of a screen with 100 %.</summary>
public readonly record struct Box(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;

    public static Box Mix(Box a, Box b, float share) =>
        share >= 1 ? b : new(a.X + (b.X - a.X) * share, a.Y + (b.Y - a.Y) * share, a.Width + (b.Width - a.Width) * share, a.Height + (b.Height - a.Height) * share);
}

public enum Side { Left, Middle, Right }

/// <summary>
/// Who gets which part of the picture when there is something to read about the song. The picture itself keeps its size,
/// so the style makes room. Baselines are measured from the top of the text.
/// </summary>
/// <param name="Bars">What is left for the style.</param>
/// <param name="Cover">In the ring its biggest size, see <see cref="CoverAt"/>.</param>
/// <param name="OneRow">Whether title and artist share one row.</param>
/// <param name="TitleRows">Into how many rows a long title may be broken; the baseline is that of the last one.</param>
public sealed record SongSpace(Box Bars, Box Text, Box? Cover, Box? Progress, bool Ring, Side Side, bool OneRow, int TitleRows, float TitleSize, float TitleBaseline, float SecondSize, float SecondBaseline)
{
    /// <summary>From one row of a title to the next, and between title and artist on the line.</summary>
    public const float RowHeight = 21, Between = 11;

    private const float Gap = 14, ProgressRoom = 8, ProgressHeight = 3;
    private const float LineRoom = 25, CardRoom = 45, HighPicture = 200, SmallCover = 90, WidestCover = 0.4f, BesideShare = 0.48f;
    private const float NarrowestText = 110, NarrowestLine = 160, LowestBars = 15, LowestCardBars = 20, SmallestRing = 60, RingCover = 0.86f, RingProgress = 120;
    private const float TitleShare = 0.62f;

    /// <summary>The parts of a picture, or null if there is no room for text. A card or a text beside the bars becomes a line if it does not fit.</summary>
    /// <param name="second">Whether there is anything to write below the title.</param>
    /// <param name="progress">Whether to show it if there is room. The length of the song has to be known.</param>
    public static SongSpace? Arrange(SongLayout layout, bool ring, float width, float height, bool cover, bool second, bool progress)
    {
        if (layout == SongLayout.Off) return null;
        return Arrange(layout, ring, width, height, cover, second, progress ? ProgressRoom : 0) ?? Arrange(layout, ring, width, height, cover, second, 0);
    }

    private static SongSpace? Arrange(SongLayout layout, bool ring, float width, float height, bool cover, bool second, float below)
    {
        if (ring) return BelowRing(width, height, cover && layout != SongLayout.Line, second, below);
        return layout switch
        {
            SongLayout.Card => AsCard(width, height, cover, below),
            SongLayout.Beside => BesideBars(width, height, second, below),
            _ => null,
        } ?? AsLine(width, height, below);
    }

    /// <summary>The cover in the ring beats with the bass, like the disc in whose place it is.</summary>
    public Box CoverAt(ReadOnlySpan<float> levels)
    {
        var radius = RingCover * RingStyle.InnerRadius(levels, Math.Min(Bars.Width, Bars.Height) / 2);
        return Ring ? Around(Bars, radius) : Cover ?? default;
    }

    /// <summary>How wide the title may become on the line, if the artist would like to have so much.</summary>
    public static float TitleRoom(float width, float second) => second <= 0 ? width : Math.Max(width * TitleShare, width - second - Between);

    private static SongSpace? AsLine(float width, float height, float progress)
    {
        var room = LineRoom + progress;
        if (width < NarrowestLine || height < room + LowestBars) return null;
        return new(new(0, room, width, height - room), new(0, 0, width, LineRoom), null, Line(0, LineRoom - 1, width, progress), false, Side.Left, true, 1, 15, 16, 14, 16);
    }

    private static SongSpace? AsCard(float width, float height, bool cover, float progress)
    {
        var high = height >= HighPicture;
        var side = high ? SmallCover : Math.Min(height, width * WidestCover);
        float x = cover ? side + Gap : 0, room = CardRoom + progress;
        if (width - x < NarrowestText || height < room + LowestCardBars) return null;
        var top = cover && high ? side + Gap : room;
        var left = high ? 0 : x;
        return new(new(left, top, width - left, height - top), new(x, 0, width - x, CardRoom), cover ? new(0, 0, side, side) : null,
            Line(x, CardRoom, width - x, progress), false, Side.Left, false, 1, 17, 17, 14, 37);
    }

    private static SongSpace? BesideBars(float width, float height, bool second, float progress)
    {
        var half = width * BesideShare;
        var artist = second ? RowHeight : 0;
        var rows = height >= progress + artist + 2 * RowHeight + 3 ? 2 : 1;
        var room = artist + rows * RowHeight + 3;
        if (half < NarrowestText || height < room + progress) return null;
        return new(new(half + Gap, 0, width - half - Gap, height), new(0, height - progress - room, half, room), null,
            Line(0, height - ProgressHeight - 1, half, progress), false, Side.Right, false, rows, 17, room - artist - 6, 14, room - 6);
    }

    private static SongSpace? BelowRing(float width, float height, bool cover, bool second, float progress)
    {
        float room = second ? 42 : 23, ring = height - room - progress;
        if (width < NarrowestText || Math.Min(width, ring) < SmallestRing) return null;
        var bars = new Box(0, 0, width, ring);
        var line = Math.Min(RingProgress, width);
        return new(bars, new(0, ring, width, room), cover ? Around(bars, RingCover * RingStyle.LargestInnerRadius(Math.Min(width, ring) / 2)) : null,
            Line((width - line) / 2, height - ProgressHeight - 1, line, progress), true, Side.Middle, false, 1, 15, 17, 13.5f, 36);
    }

    private static Box? Line(float x, float y, float width, float progress) => progress > 0 ? new(x + 1, y, width - 2, ProgressHeight) : null;

    private static Box Around(Box box, float radius) => new(box.X + box.Width / 2 - radius, box.Y + box.Height / 2 - radius, 2 * radius, 2 * radius);
}
