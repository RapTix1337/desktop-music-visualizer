namespace MusicVisualizer.Core;

/// <summary>A rectangle on the desktop, in pixels.</summary>
public readonly record struct Area(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
    public bool Overlaps(Area other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    public Area Union(Area other)
    {
        int x = Math.Min(X, other.X), y = Math.Min(Y, other.Y);
        return new(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }

    /// <summary>What both have in common. They have to overlap.</summary>
    public Area Intersect(Area other)
    {
        int x = Math.Max(X, other.X), y = Math.Max(Y, other.Y);
        return new(x, y, Math.Min(Right, other.Right) - x, Math.Min(Bottom, other.Bottom) - y);
    }
}

/// <param name="Id">Names the device and not just a number, because Windows renumbers the screens.</param>
/// <param name="Work">Without the taskbar.</param>
/// <param name="Scale">1.25 for 125 %.</param>
public sealed record ScreenInfo(string Id, Area Area, Area Work, double Scale, int RefreshRate, bool Main);

/// <summary>In pixels of a screen with 100 %, so that it looks equally big on every screen.</summary>
public readonly record struct FrameSize(double Width, double Height);

/// <summary>
/// Where the user has put the picture. X and Y are shares of the free space beside and above it: 0 is left or top, 1 is right or bottom.
/// So whatever touches an edge keeps touching it when the resolution or the size changes.
/// </summary>
public sealed record Spot(string Screen, double X, double Y);

/// <summary>Where the picture and the menu belong. The picture is always completely on one screen and never on the taskbar.</summary>
public static class Placement
{
    private const double Gap = 12, NarrowestWidth = 120, LowestHeight = 40;

    /// <summary>The remembered screen, or the main screen while it is missing; null if there is no screen at all.</summary>
    public static ScreenInfo? ScreenFor(IReadOnlyList<ScreenInfo> screens, string? id)
    {
        if (screens.FirstOrDefault(s => Same(s.Id, id)) is { } exact) return exact;
        // plugged in elsewhere it has another id, but is still the same model
        if (Model(id) is { } model && screens.Where(s => Same(Model(s.Id), model)).ToList() is [var moved]) return moved;
        return screens.FirstOrDefault(s => s.Main) ?? screens.FirstOrDefault();
    }

    /// <param name="spot">Null for the usual place, the bottom right corner.</param>
    public static Area Place(ScreenInfo screen, FrameSize size, Spot? spot)
    {
        var work = screen.Work;
        int width = Length(size.Width, NarrowestWidth, screen.Scale, work.Width), height = Length(size.Height, LowestHeight, screen.Scale, work.Height);
        int freeX = work.Width - width, freeY = work.Height - height, gap = Pixels(Gap * screen.Scale);
        return spot is null
            ? new(work.X + Math.Max(0, freeX - gap), work.Y + Math.Max(0, freeY - gap), width, height)
            : new(work.X + Pixels(Share(spot.X) * freeX), work.Y + Pixels(Share(spot.Y) * freeY), width, height);

        static double Share(double x) => double.IsNaN(x) ? 1 : Math.Clamp(x, 0, 1);
    }

    /// <summary>The opposite of <see cref="Place"/>, exact to the pixel.</summary>
    public static Spot SpotOf(Area picture, ScreenInfo screen)
    {
        var work = screen.Work;
        return new(screen.Id, Share(picture.X - work.X, work.Width - picture.Width), Share(picture.Y - work.Y, work.Height - picture.Height));

        // without free space the middle, so that a smaller style appears there
        static double Share(int before, int free) => free <= 0 ? 0.5 : (double)before / free;
    }

    public static FrameSize SizeOf(Area picture, ScreenInfo screen) => new(picture.Width / screen.Scale, picture.Height / screen.Scale);

    /// <summary>The picture with some room around it, as far as its screen has any there.</summary>
    /// <param name="margin">In pixels of a screen with 100 %.</param>
    public static Area WithMargin(Area picture, ScreenInfo screen, double margin)
    {
        var around = Pixels(margin * screen.Scale);
        var wide = new Area(picture.X - around, picture.Y - around, picture.Width + 2 * around, picture.Height + 2 * around);
        return wide.Overlaps(screen.Work) ? wide.Intersect(screen.Work).Union(picture) : picture;
    }

    /// <summary>
    /// The place of the menu: beside the clock, but above the picture if it would cover it, or to the left of it if there is no room above.
    /// </summary>
    /// <param name="other">The picture in another style. If possible it stays free as well, so that the menu does not jump while trying styles.</param>
    public static Area BesideClock(Area work, int width, int height, Area? picture = null, Area? other = null)
    {
        var usual = At(work.Right - width, work.Bottom - height);
        if (picture is not { } shown) return usual;
        return (other is { } o ? Beside(shown.Union(o)) : null) ?? Beside(shown) ?? usual;

        Area? Beside(Area avoid)
        {
            if (!usual.Overlaps(avoid)) return usual;
            if (avoid.Y - height >= work.Y) return At(usual.X, avoid.Y - height);
            if (avoid.X - width >= work.X) return At(avoid.X - width, usual.Y);
            return null;
        }

        Area At(int x, int y) => new(Math.Max(work.X, x), Math.Max(work.Y, y), width, height);
    }

    internal static int Shortest(ScreenInfo screen, bool vertical) => Pixels((vertical ? LowestHeight : NarrowestWidth) * screen.Scale);

    internal static int Pixels(double length) => (int)Math.Round(length, MidpointRounding.AwayFromZero);

    private static int Length(double wanted, double shortest, double scale, int available) =>
        (int)Math.Min(available, Math.Max(Pixels(shortest * scale), double.IsNaN(wanted) ? 0 : Math.Min(available, Math.Round(wanted * scale, MidpointRounding.AwayFromZero))));

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The model in an id such as <c>\\?\DISPLAY#DELA28A#5&amp;d9f&amp;0&amp;UID17#{…}</c>.</summary>
    private static string? Model(string? id) => id?.Split('#') is [_, { Length: > 0 } model, _, ..] ? model : null;
}

/// <summary>Where the mouse holds the picture.</summary>
public enum Grip { Inside, TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>One pull with the mouse, from pressing the button to letting it go.</summary>
/// <param name="size">The size the user has chosen. The picture can be smaller at the start, if its screen has no room for more.</param>
public sealed class Drag(Area start, FrameSize size, ScreenInfo screen, Grip grip, int x, int y)
{
    private readonly double _shareX = (double)(x - start.X) / start.Width, _shareY = (double)(y - start.Y) / start.Height;
    private ScreenInfo _screen = screen;

    public (Area Picture, ScreenInfo Screen) To(int toX, int toY, IReadOnlyList<ScreenInfo> screens) =>
        (grip == Grip.Inside ? Move(toX, toY, screens) : Resize(toX - x, toY - y), _screen);

    private Area Move(int toX, int toY, IReadOnlyList<ScreenInfo> screens)
    {
        _screen = screens.FirstOrDefault(s => s.Area.Contains(toX, toY)) ?? _screen;
        var work = _screen.Work;
        var there = Placement.Place(_screen, size, null);
        // the mouse keeps holding the same point of the picture, also when the size in pixels changes with the screen
        int left = Placement.Pixels(toX - _shareX * there.Width), top = Placement.Pixels(toY - _shareY * there.Height);
        return there with { X = Math.Clamp(left, work.X, work.Right - there.Width), Y = Math.Clamp(top, work.Y, work.Bottom - there.Height) };
    }

    private Area Resize(int dx, int dy)
    {
        var work = _screen.Work;
        bool left = grip is Grip.TopLeft or Grip.BottomLeft, top = grip is Grip.TopLeft or Grip.TopRight;
        var width = Side(start.Width + (left ? -dx : dx), left ? start.Right - work.X : work.Right - start.X, vertical: false);
        var height = Side(start.Height + (top ? -dy : dy), top ? start.Bottom - work.Y : work.Bottom - start.Y, vertical: true);
        return new(left ? start.Right - width : start.X, top ? start.Bottom - height : start.Y, width, height);

        int Side(int wanted, int available, bool vertical) => Math.Min(available, Math.Max(Placement.Shortest(_screen, vertical), wanted));
    }
}
