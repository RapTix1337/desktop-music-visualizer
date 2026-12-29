using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class SongTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    public void Without_a_title_there_is_no_song(string? title) => Assert.Null(Song.From(title, "Somebody", "Something"));

    [Fact]
    public void Missing_parts_are_empty_and_every_text_is_one_short_line()
    {
        Assert.Equal(new("Paper Lanterns", "", ""), Song.From("Paper Lanterns", null, " "));
        Assert.Equal(new("Paper Lanterns", "The Low Tide Club", "Harbour Lights"), Song.From("  Paper\r\n Lanterns ", "The\tLow Tide  Club", "Harbour Lights\0"));
        var long_ = Song.From(new string('a', 1_000_000), new string('b', 1_000_000), null)!;
        Assert.InRange(long_.Title.Length, 200, 400);
        Assert.InRange(long_.Artist.Length, 200, 400);
        var cut = Song.From(string.Concat(Enumerable.Repeat("🎵", 1000)), null, null)!.Title;
        Assert.False(char.IsHighSurrogate(cut[^1])); // not in the middle of a character
    }

    [Theory]
    [InlineData(false, "The Low Tide Club")]
    [InlineData(true, "The Low Tide Club · Harbour Lights")]
    public void The_album_stands_behind_the_artist(bool album, string expected) =>
        Assert.Equal(expected, new Song("Paper Lanterns", "The Low Tide Club", "Harbour Lights").SecondRow(album));

    [Fact]
    public void Of_artist_and_album_one_may_be_missing()
    {
        Assert.Equal("The Low Tide Club", new Song("Title", "The Low Tide Club", "").SecondRow(true));
        Assert.Equal("Harbour Lights", new Song("Title", "", "Harbour Lights").SecondRow(true));
        Assert.Equal("", new Song("Title", "", "Harbour Lights").SecondRow(false));
    }

    [Fact]
    public void Progress_goes_on_with_the_clock_only_while_it_plays()
    {
        var told = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var playing = new SongPosition(60, 240, true, 1, told);
        Assert.Equal(0.25, playing.ShareAt(told));
        Assert.Equal(0.5, playing.ShareAt(told.AddSeconds(60)), 6);
        Assert.Equal(1, playing.ShareAt(told.AddSeconds(1000)));
        Assert.Equal(0.25, playing.ShareAt(told.AddSeconds(-5)), 6); // the clocks differ a little
        Assert.Equal(0.25, (playing with { Running = false }).ShareAt(told.AddSeconds(60)));
        Assert.Equal(0.75, (playing with { Speed = 2 }).ShareAt(told.AddSeconds(60)), 6);
        Assert.Equal(0.1, new SongPosition(24, 240, true, 1, told.AddSeconds(60)).ShareAt(told.AddSeconds(60)), 6); // wound back
    }

    [Fact]
    public void Only_a_length_that_means_something_counts()
    {
        var (told, zero, minute) = (new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero), TimeSpan.Zero, TimeSpan.FromMinutes(1));
        Assert.Equal(new SongPosition(30, 240, true, 1, told), SongPosition.From(zero, 4 * minute, 0.5 * minute, true, null, told));
        Assert.Equal(new SongPosition(30, 180, false, 1.5, told), SongPosition.From(minute, 4 * minute, 1.5 * minute, false, 1.5, told));
        Assert.Equal(1, SongPosition.From(zero, minute, zero, true, 0, told)!.Value.Speed);
        Assert.Null(SongPosition.From(zero, zero, zero, true, 1, told)); // unknown
        Assert.Null(SongPosition.From(zero, TimeSpan.MaxValue, zero, true, 1, told)); // a live broadcast
        Assert.Null(SongPosition.From(zero, minute, zero, true, 1, new(1601, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(500, 1)]
    [InlineData(double.NaN, 0)]
    public void Odd_positions_stay_on_the_line(double position, double share) =>
        Assert.Equal(share, new SongPosition(position, 240, false, 1, default).ShareAt(default));
}

public class SongSpaceTests
{
    private static readonly Box Usual = new(0, 0, 480, 90), UsualRing = new(0, 0, 220, 220);

    public static TheoryData<SongLayout, bool, bool, bool, bool> Everything()
    {
        var all = new TheoryData<SongLayout, bool, bool, bool, bool>();
        foreach (var layout in new[] { SongLayout.Line, SongLayout.Card, SongLayout.Beside })
            for (var i = 0; i < 16; i++) all.Add(layout, (i & 1) > 0, (i & 2) > 0, (i & 4) > 0, (i & 8) > 0);
        return all;
    }

    [Theory]
    [MemberData(nameof(Everything))]
    public void Nothing_overlaps_or_leaves_the_picture_in_any_size(SongLayout layout, bool ring, bool cover, bool second, bool progress)
    {
        foreach (var width in new[] { 120f, 161, 230, 277, 480, 900, 3400 })
            foreach (var height in new[] { 40f, 48, 66, 90, 130, 199, 200, 220, 600, 1350 })
            {
                if (SongSpace.Arrange(layout, ring, width, height, cover, second, progress) is not { } space) continue;
                var parts = new List<Box> { space.Bars, space.Text };
                if (space.Progress is { } line) parts.Add(line);
                if (!ring && space.Cover is { } picture) parts.Add(picture); // in the ring it lies on purpose
                foreach (var (part, i) in parts.Select((p, i) => (p, i)))
                {
                    var where = $"{layout} {width} x {height}, part {i} {part}";
                    Assert.True(part.X >= 0 && part.Y >= 0 && part.Right <= width + 0.01 && part.Bottom <= height + 0.01, where);
                    Assert.True(part.Width > 0 && part.Height > 0, where);
                    foreach (var other in parts.Skip(i + 1))
                        Assert.True(part.Right <= other.X + 2.01 || other.Right <= part.X + 2.01 || part.Bottom <= other.Y + 3.01 || other.Bottom <= part.Y + 3.01, $"{where} lies on {other}");
                }
                Assert.True(space.Bars.Height >= 15 && space.Bars.Width >= 60, $"{layout} {width} x {height}: {space.Bars}");
                Assert.True(space.Text.Width >= 110 && space.TitleBaseline - (space.TitleRows - 1) * SongSpace.RowHeight - space.TitleSize >= 0);
                Assert.True((second ? space.SecondBaseline : space.TitleBaseline) + 4 <= space.Text.Height);
                if (!progress || width >= 160 && height >= (ring ? 130 : 48)) Assert.Equal(progress, space.Progress is not null); // the first to go when it gets tight
            }
    }

    [Fact]
    public void In_the_usual_size_everything_is_where_the_draft_has_it()
    {
        var line = Arrange(SongLayout.Line, Usual);
        Assert.Equal((new Box(0, 25, 480, 65), new Box(0, 0, 480, 25), null), (line.Bars, line.Text, line.Cover));
        Assert.Equal(33, Arrange(SongLayout.Line, Usual, progress: true).Bars.Y);

        var card = Arrange(SongLayout.Card, Usual);
        Assert.Equal((new Box(104, 45, 376, 45), new Box(0, 0, 90, 90)), (card.Bars, card.Cover!.Value));
        Assert.Equal(new Box(104, 53, 376, 37), Arrange(SongLayout.Card, Usual, progress: true).Bars);

        var beside = Arrange(SongLayout.Beside, Usual);
        Assert.Equal((90, 0, 2, null), (beside.Bars.Height, beside.Bars.Y, beside.TitleRows, beside.Cover));
        Assert.Equal(480 * 0.48f + 14, beside.Bars.X, 3);
        Assert.False(SongSpace.Arrange(SongLayout.Beside, false, 480, 90, false, second: false, false)!.OneRow);
        Assert.Equal(480, beside.Bars.Right, 3);

        foreach (var layout in new[] { SongLayout.Line, SongLayout.Card, SongLayout.Beside })
        {
            var ring = Arrange(layout, UsualRing, ring: true);
            Assert.Equal(new Box(0, 0, 220, 178), ring.Bars);
            Assert.Equal(layout != SongLayout.Line, ring.Cover is not null);
            Assert.Equal(170, Arrange(layout, UsualRing, ring: true, progress: true).Bars.Height);
        }
    }

    [Fact]
    public void Without_a_cover_the_text_of_the_card_moves_to_the_left()
    {
        var card = SongSpace.Arrange(SongLayout.Card, false, 480, 90, cover: false, second: true, progress: false)!;
        Assert.Equal((new Box(0, 45, 480, 45), new Box(0, 0, 480, 45), null), (card.Bars, card.Text, card.Cover));
    }

    [Theory]
    [InlineData(SongLayout.Card, 480, 60)]
    [InlineData(SongLayout.Card, 170, 90)]
    [InlineData(SongLayout.Beside, 220, 90)]
    [InlineData(SongLayout.Beside, 480, 42)]
    public void With_little_room_it_becomes_a_line(SongLayout layout, float width, float height) =>
        Assert.Equal(SongSpace.Arrange(SongLayout.Line, false, width, height, true, true, false), SongSpace.Arrange(layout, false, width, height, true, true, false));

    [Theory]
    [InlineData(SongLayout.Line, false, 120, 40)]
    [InlineData(SongLayout.Card, false, 120, 40)]
    [InlineData(SongLayout.Beside, false, 480, 39)]
    [InlineData(SongLayout.Card, true, 120, 90)]
    [InlineData(SongLayout.Off, false, 480, 90)]
    [InlineData(SongLayout.Off, true, 220, 220)]
    public void With_even_less_there_are_no_infos(SongLayout layout, bool ring, float width, float height) =>
        Assert.Null(SongSpace.Arrange(layout, ring, width, height, true, true, false));

    [Theory]
    [InlineData(SongLayout.Line, false, 480, 42)]
    [InlineData(SongLayout.Card, false, 480, 47)]
    [InlineData(SongLayout.Card, true, 120, 105)]
    public void The_progress_line_never_costs_the_text(SongLayout layout, bool ring, float width, float height)
    {
        var without = SongSpace.Arrange(layout, ring, width, height, true, true, false);
        Assert.NotNull(without);
        Assert.Equal(without, SongSpace.Arrange(layout, ring, width, height, true, true, true));
    }

    [Fact]
    public void In_a_high_picture_the_cover_stays_small_and_the_bars_get_the_whole_width()
    {
        var card = SongSpace.Arrange(SongLayout.Card, false, 400, 300, true, true, true)!;
        Assert.Equal((new Box(0, 0, 90, 90), new Box(0, 104, 400, 196)), (card.Cover!.Value, card.Bars));
    }

    [Fact]
    public void In_the_ring_the_cover_beats_with_the_bass_and_never_reaches_the_rays()
    {
        var space = Arrange(SongLayout.Card, UsualRing, ring: true);
        float[] quiet = new float[Bars.Count], loud = [.. Enumerable.Repeat(1f, Bars.Count)];
        Box small = space.CoverAt(quiet), big = space.CoverAt(loud);
        Assert.True(small.Width > 60 && big.Width > small.Width * 1.1f, $"{small} {big}");
        Assert.Equal(space.Cover, big);
        foreach (var box in new[] { small, big })
        {
            Assert.Equal((110f, 89f), (MathF.Round(box.X + box.Width / 2, 3), MathF.Round(box.Y + box.Height / 2, 3)));
            Assert.Equal(box.Width, box.Height, 3);
        }
        Assert.Equal(0.86f * RingStyle.InnerRadius(quiet, 89) * 2, small.Width, 3);
    }

    [Theory]
    [InlineData(100, 476 - 100 - SongSpace.Between)] // a short artist leaves the rest to the title
    [InlineData(400, 476 * 0.62f)]
    public void On_the_line_the_title_gets_most_of_the_room(float second, float expected) =>
        Assert.Equal(expected, SongSpace.TitleRoom(476, second), 3);

    private static SongSpace Arrange(SongLayout layout, Box picture, bool ring = false, bool progress = false) =>
        SongSpace.Arrange(layout, ring, picture.Width, picture.Height, true, true, progress)!;
}

public class SongStageTests
{
    private const double Frame = 1 / 60.0;
    private static readonly Box Full = new(0, 0, 480, 90), Aside = new(0, 25, 480, 65);
    private static readonly Song First = new("Paper Lanterns", "The Low Tide Club", ""), Second = new("Night Drive", "Slow Radio Channel", "");
    private readonly SongStage _stage = new();
    private bool _current;

    [Fact]
    public void Without_a_song_the_style_has_everything()
    {
        Play(null, 1);
        Assert.Equal((Full, 0f), (_stage.Bars, _stage.Opacity));
    }

    [Fact]
    public void The_style_moves_aside_softly_before_the_text_appears()
    {
        Play(null, 0.1);
        Play(First, Frame);
        Assert.InRange(_stage.Bars.Y, 0, 1);
        Play(First, 0.1);
        Assert.InRange(_stage.Bars.Y, 0.5f, 12);
        Assert.Equal(0, _stage.Opacity);
        Play(First, 0.4);
        Assert.Equal((Aside, 1f), (_stage.Bars, _stage.Opacity));
        Play(null, 0.25);
        Assert.Equal(0, _stage.Opacity);
        Play(null, 0.25);
        Assert.Equal(Full, _stage.Bars);
    }

    [Fact]
    public void Another_song_fades_in_where_the_old_one_was()
    {
        Play(First, 1);
        Play(Second, 0.1);
        Assert.False(_current); // still the old one, on its way out
        Assert.InRange(_stage.Opacity, 0.1, 0.9);
        Assert.Equal(Aside, _stage.Bars);
        Play(Second, 0.2);
        Assert.True(_current);
        Play(Second, 0.3);
        Assert.Equal((Aside, 1f), (_stage.Bars, _stage.Opacity));
    }

    [Fact]
    public void The_same_song_does_not_fade_again()
    {
        Play(First, 1);
        Play(First, Frame);
        Assert.True(_current);
        Assert.Equal(1, _stage.Opacity);
    }

    [Fact]
    public void On_change_only_it_is_seen_for_five_seconds()
    {
        Assert.InRange(SecondsSeen(First, 20), 4.9, 5.6);
        Assert.Equal(Full, _stage.Bars);
        Assert.Equal(0, SecondsSeen(null, 1));
        Assert.Equal(0, SecondsSeen(First, 3)); // only lost for a moment
        Assert.InRange(SecondsSeen(Second, 20), 4.9, 5.6);
        Assert.InRange(SecondsSeen(First, 20), 4.9, 5.6);
        Assert.InRange(SecondsSeen(First, 20, round: 1), 4.9, 5.6); // asked for once more
    }

    [Fact]
    public void A_pause_does_not_count()
    {
        var before = SecondsSeen(First, 2);
        // while the picture is hidden nobody calls it
        Assert.InRange(before + SecondsSeen(First, 20), 4.9, 5.6);
    }

    [Fact]
    public void After_the_picture_was_hidden_nothing_of_the_old_song_is_seen()
    {
        Play(First, 1);
        _stage.ComeBack();
        Play(null, Frame);
        Assert.Equal((true, Full, 0f), (_current, _stage.Bars, _stage.Opacity));
        Play(First, 1);
        _stage.ComeBack();
        Play(Second, Frame);
        Assert.Equal((true, Aside, 1f), (_current, _stage.Bars, _stage.Opacity));
        Play(First, Frame);
        Assert.False(_current); // from then on it fades as ever
    }

    [Fact]
    public void What_has_been_seen_long_enough_does_not_come_back_with_the_picture()
    {
        var before = SecondsSeen(First, 2);
        _stage.ComeBack();
        Assert.InRange(before + SecondsSeen(First, 20), 4.7, 5.6);
        _stage.ComeBack();
        Assert.Equal(0, SecondsSeen(First, 3));
        Assert.Equal(Full, _stage.Bars);
    }

    [Fact]
    public void Pulling_at_the_frame_is_followed_at_once()
    {
        Play(First, 1);
        for (var width = 480; width < 600; width += 10)
        {
            Box full = new(0, 0, width, 90), aside = new(0, 25, width, 65);
            _stage.Update(new(First, SongLayout.Line, 0), false, full, aside, Frame);
            Assert.Equal(aside, _stage.Bars);
        }
    }

    [Fact]
    public void Another_layout_fades_as_well()
    {
        Play(First, 1);
        _current = _stage.Update(new(First, SongLayout.Card, 0), false, Full, new(104, 45, 376, 45), Frame);
        Assert.False(_current);
        Assert.InRange(_stage.Opacity, 0.5, 0.99);
    }

    private void Play(Song? song, double seconds, bool briefly = false, int round = 0)
    {
        for (var i = 0; i < Math.Round(seconds / Frame); i++) Step(song, briefly, round);
    }

    private void Step(Song? song, bool briefly, int round) =>
        _current = _stage.Update(song is null ? null : new(song, SongLayout.Line, round), briefly, Full, song is null ? Full : Aside, Frame);

    private double SecondsSeen(Song? song, double seconds, int round = 0)
    {
        var seen = 0;
        for (var i = 0; i < seconds / Frame; i++)
        {
            Step(song, true, round);
            if (_stage.Opacity > 0) seen++;
        }
        return seen * Frame;
    }
}
