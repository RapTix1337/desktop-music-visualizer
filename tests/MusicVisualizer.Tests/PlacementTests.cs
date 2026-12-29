using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

/// <summary>Three screens like on a real desk: a fast one, one above it, and one to the right that is shifted and scaled.</summary>
public class PlacementTests
{
    [Fact]
    public void The_margin_for_the_backdrop_ends_at_the_edge_of_the_screen()
    {
        var screen = new ScreenInfo("one", new(1000, 0, 2000, 1000), new(1000, 0, 2000, 960), 1.5, 60, true);
        Assert.Equal(new Area(1485, 485, 330, 130), Placement.WithMargin(new(1500, 500, 300, 100), screen, 10));
        Assert.Equal(new Area(1000, 845, 315, 115), Placement.WithMargin(new(1000, 860, 300, 100), screen, 10)); // neither on the next screen nor on the taskbar
        Assert.Equal(screen.Work, Placement.WithMargin(screen.Work, screen, 10));
    }

    [Fact]
    public void Two_areas_have_the_smaller_one_or_their_overlap_in_common()
    {
        Assert.Equal(new Area(10, 20, 30, 40), new Area(0, 0, 100, 100).Intersect(new(10, 20, 30, 40)));
        Assert.Equal(new Area(50, 0, 50, 60), new Area(0, 0, 100, 100).Intersect(new(50, -40, 100, 100)));
    }

    private const string Id = @"\\?\DISPLAY#{0}#5&1234&0&UID{1}#{{guid}}";
    private static readonly ScreenInfo Main = Screen("AAA0001", 1, new(0, 0, 3440, 1440), 48, 1, 240, true);
    private static readonly ScreenInfo Right = Screen("BBB0002", 2, new(3440, -435, 2560, 1440), 60, 1.25, 60, false);
    private static readonly ScreenInfo Top = Screen("CCC0003", 3, new(0, -1440, 3440, 1440), 48, 1, 60, false);
    private static readonly ScreenInfo[] All = [Main, Right, Top];
    private static readonly FrameSize Wide = new(480, 90);

    [Fact]
    public void Starts_small_in_the_corner_above_the_taskbar()
    {
        Assert.Equal(new Area(2948, 1290, 480, 90), Placement.Place(Main, new Settings().SizeOf(StyleName.Bars), null));
        Assert.Equal(new Area(3208, 1160, 220, 220), Placement.Place(Main, new Settings().SizeOf(StyleName.Ring), null));
    }

    [Fact]
    public void Looks_equally_big_on_a_scaled_screen()
    {
        var there = Placement.Place(Right, Wide, new(Right.Id, 0, 1));
        Assert.Equal(new Area(3440, 945 - 113, 600, 113), there);
    }

    [Fact]
    public void Remembered_place_comes_back_to_the_pixel()
    {
        var random = new Random(3);
        for (var i = 0; i < 3000; i++)
        {
            var screen = All[i % 3];
            int width = random.Next(150, screen.Work.Width + 1), height = random.Next(50, screen.Work.Height + 1);
            var bounds = new Area(screen.Work.X + random.Next(screen.Work.Width - width + 1), screen.Work.Y + random.Next(screen.Work.Height - height + 1), width, height);
            Assert.Equal(bounds, Placement.Place(screen, Placement.SizeOf(bounds, screen), Placement.SpotOf(bounds, screen)));
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(0.5, 1)]
    public void What_touches_an_edge_keeps_touching_it(double x, double y)
    {
        var small = Main with { Area = new(0, 0, 1280, 720), Work = new(0, 0, 1280, 672) };
        foreach (var size in new[] { Wide, new FrameSize(220, 220), new FrameSize(5000, 90) })
        {
            var bounds = Placement.Place(small, size, new(Main.Id, x, y));
            Assert.Equal(x * small.Work.Width, bounds.X + x * bounds.Width, 0.51);
            Assert.Equal(y * small.Work.Height, bounds.Y + y * bounds.Height, 0.51);
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-7)]
    [InlineData(1e300)]
    public void Damaged_numbers_still_give_a_place_on_the_screen(double broken)
    {
        foreach (var screen in All)
        {
            Inside(screen, Placement.Place(screen, new(broken, broken), new(screen.Id, broken, broken)));
            Inside(screen, Placement.Place(screen, new(broken, 90), null));
        }
    }

    [Fact]
    public void Screen_is_found_by_its_device()
    {
        Assert.Same(Right, Placement.ScreenFor(All, Right.Id));
        Assert.Same(Right, Placement.ScreenFor(All, Right.Id.ToLowerInvariant()));
        Assert.Same(Right, Placement.ScreenFor(All, string.Format(Id, "BBB0002", 77))); // plugged in elsewhere
        ScreenInfo[] mainLast = [Right, Top, Main]; // it can be anywhere in the list
        Assert.Same(Main, Placement.ScreenFor(mainLast, string.Format(Id, "DDD0004", 2)));
        Assert.Same(Main, Placement.ScreenFor(mainLast, null));
        Assert.Same(Main, Placement.ScreenFor(mainLast, "nonsense"));
        Assert.Null(Placement.ScreenFor([], Right.Id));
    }

    [Fact]
    public void Two_equal_screens_are_not_mistaken_for_each_other()
    {
        ScreenInfo[] twins = [Main, Screen("BBB0002", 8, new(3440, 0, 1920, 1080), 48, 1, 60, false), Screen("BBB0002", 9, new(5360, 0, 1920, 1080), 48, 1, 60, false)];
        Assert.Same(twins[2], Placement.ScreenFor(twins, twins[2].Id));
        Assert.Same(Main, Placement.ScreenFor(twins, string.Format(Id, "BBB0002", 10)));
    }

    [Fact]
    public void Follows_the_mouse()
    {
        var start = new Area(1000, 500, 480, 90);
        var drag = new Drag(start, new(480, 90), Main, Grip.Inside, 1100, 520);
        Assert.Equal((start with { X = 1250, Y = 300 }, Main), drag.To(1350, 320, All));
        Assert.Equal((start, Main), drag.To(1100, 520, All));
    }

    [Fact]
    public void Changes_to_the_screen_under_the_mouse()
    {
        var drag = new Drag(new(2948, 1290, 480, 90), new(480, 90), Main, Grip.Inside, 3068, 1335); // a quarter from the left, half way down

        var (right, onRight) = drag.To(4000, 200, All);
        Assert.Equal((new Area(3850, 144, 600, 113), Right), (right, onRight));

        var (top, onTop) = drag.To(1000, -700, All);
        Assert.Equal((new Area(880, -745, 480, 90), Top), (top, onTop));

        var (nowhere, still) = drag.To(5000, -1200, All); // above the right screen there is nothing
        Assert.Same(Top, still);
        Inside(Top, nowhere);
    }

    [Fact]
    public void Has_its_size_back_after_a_visit_to_a_smaller_screen()
    {
        var size = new FrameSize(3440, 348);
        var (cut, right) = new Drag(new(0, 1044, 3440, 348), size, Main, Grip.Inside, 1720, 1200).To(4700, 200, All);
        Assert.Equal((Right, 2560, 435), (right, cut.Width, cut.Height));
        var (back, _) = new Drag(cut, size, Right, Grip.Inside, 4700, 200).To(1720, 1200, All);
        Assert.Equal((3440, 348), (back.Width, back.Height));
    }

    [Fact]
    public void Never_leaves_the_screen_or_covers_the_taskbar()
    {
        var random = new Random(4);
        foreach (var grip in Enum.GetValues<Grip>())
            for (var i = 0; i < 2000; i++)
            {
                var drag = new Drag(new(4000, 300, 600, 113), new(480, 90), Right, grip, 4010, 310);
                var (bounds, screen) = drag.To(random.Next(-500, 6500), random.Next(-1900, 1900), All);
                Inside(screen, bounds);
                Assert.True(bounds.Width >= 150 || screen.Scale == 1 && bounds.Width >= 120, bounds.ToString());
                Assert.True(bounds.Height >= 50 || screen.Scale == 1 && bounds.Height >= 40, bounds.ToString());
            }
    }

    [Theory]
    [InlineData(Grip.TopLeft, -40, -30, 960, 470, 520, 120)]
    [InlineData(Grip.TopRight, 40, -30, 1000, 470, 520, 120)]
    [InlineData(Grip.BottomLeft, -40, 30, 960, 500, 520, 120)]
    [InlineData(Grip.BottomRight, 40, 30, 1000, 500, 520, 120)]
    [InlineData(Grip.TopLeft, 470, 85, 1360, 550, 120, 40)] // no smaller than 120 x 40, the opposite corner stays
    [InlineData(Grip.BottomRight, -900, -900, 1000, 500, 120, 40)]
    [InlineData(Grip.BottomRight, 9000, 9000, 1000, 500, 2440, 892)] // up to the edge and the taskbar
    public void Corners_change_the_size_and_leave_the_opposite_corner(Grip grip, int dx, int dy, int x, int y, int width, int height)
    {
        var drag = new Drag(new(1000, 500, 480, 90), new(480, 90), Main, grip, 1480, 590);
        Assert.Equal((new Area(x, y, width, height), Main), drag.To(1480 + dx, 590 + dy, All));
    }

    [Theory]
    [InlineData(2948, 1290, 480, 90)]  // the usual corner
    [InlineData(2900, 600, 540, 792)]  // high, but there is room above
    [InlineData(3000, 100, 440, 1292)] // no room above, so to the left
    [InlineData(0, 1300, 3440, 92)]    // the whole width
    [InlineData(100, 100, 480, 90)]    // far away
    [InlineData(2948, 0, 480, 90)]     // at the top
    public void Menu_does_not_cover_the_picture(int x, int y, int width, int height)
    {
        var picture = new Area(x, y, width, height);
        var menu = Placement.BesideClock(Main.Work, 344, 590, picture);
        Assert.False(menu.Overlaps(picture), menu.ToString());
        Inside(Main, menu);
        Assert.Equal((344, 590), (menu.Width, menu.Height));
    }

    [Fact]
    public void Menu_goes_above_the_picture_and_only_without_room_there_beside_it()
    {
        Assert.Equal(new Area(3096, 700, 344, 590), Placement.BesideClock(Main.Work, 344, 590, new(2948, 1290, 480, 90)));
        Assert.Equal(new Area(2656, 802, 344, 590), Placement.BesideClock(Main.Work, 344, 590, new(3000, 100, 440, 1292)));
    }

    [Fact]
    public void Menu_stays_beside_the_clock_if_nothing_is_in_the_way_or_nothing_helps()
    {
        var usual = new Area(3096, 802, 344, 590);
        Assert.Equal(usual, Placement.BesideClock(Main.Work, 344, 590));
        Assert.Equal(usual, Placement.BesideClock(Main.Work, 344, 590, new(100, 100, 480, 90)));
        Assert.Equal(usual, Placement.BesideClock(Main.Work, 344, 590, new(0, 0, 3440, 1392)));
        Assert.Equal(usual, Placement.BesideClock(Main.Work, 344, 590, new(3500, 900, 480, 90))); // on another screen
    }

    [Fact]
    public void Menu_keeps_its_place_whichever_style_is_tried()
    {
        Area bars = new(2948, 1290, 480, 90), ring = new(3208, 1160, 220, 220);
        var menu = Placement.BesideClock(Main.Work, 344, 590, bars, ring);
        Assert.False(menu.Overlaps(bars) || menu.Overlaps(ring));
        Assert.Equal(menu, Placement.BesideClock(Main.Work, 344, 590, ring, bars));
    }

    [Fact]
    public void Menu_avoids_at_least_the_picture_that_is_shown()
    {
        Area ring = new(3208, 1160, 220, 220), allOfIt = new(0, 0, 3440, 1392);
        Assert.False(Placement.BesideClock(Main.Work, 344, 590, ring, allOfIt).Overlaps(ring));
    }

    [Fact]
    public void Menu_higher_than_the_screen_shows_its_top() =>
        Assert.Equal(new Area(936, 0, 344, 900), Placement.BesideClock(new(0, 0, 1280, 672), 344, 900));

    private static void Inside(ScreenInfo screen, Area area) =>
        Assert.True(area.X >= screen.Work.X && area.Y >= screen.Work.Y && area.Right <= screen.Work.Right && area.Bottom <= screen.Work.Bottom, $"{area} is not inside {screen.Work}");

    private static ScreenInfo Screen(string model, int port, Area area, int taskbar, double scale, int rate, bool main) =>
        new(string.Format(Id, model, port), area, area with { Height = area.Height - taskbar }, scale, rate, main);
}
