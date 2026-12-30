using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class CoverScheduleTests
{
    private const string Program = "Player.exe";
    private static readonly Instance Run = new(1, 100);
    private static readonly Song Lanterns = new("Paper Lanterns", "The Low Tide Club", ""), Umbrella = new("Umbrella Weather", "Nora Fieldgate", "");

    private readonly CoverSchedule _schedule = new();
    private bool _have;

    [Fact]
    public void Reads_often_after_another_song_and_rarely_later()
    {
        Assert.Equal(11, Reads(11)); // the first time and ten times more
        Assert.Equal([10, 20, 30], ReadsAt(30));
        Assert.Equal(11, Reads(11, Umbrella));
        Assert.Equal([10, 20, 30], ReadsAt(30, Umbrella));
    }

    [Fact]
    public void Another_program_or_another_run_of_it_counts_like_another_song()
    {
        Reads(20);
        Assert.Equal(11, Reads(11, program: "Other.exe"));
        Reads(9, program: "Other.exe");
        Assert.Equal(11, Reads(11, program: "Other.exe", run: new(1, 200))); // the same number, but started later
    }

    [Fact]
    public void A_moment_without_a_title_counts_like_another_song()
    {
        Reads(20);
        Assert.True(Ask(null));
        Assert.Equal(11, Reads(11));
    }

    [Fact]
    public void The_first_cover_is_read_at_once_however_late_it_comes()
    {
        Assert.Equal(0, Reads(100, offered: false));
        Assert.True(Ask(Lanterns));
        Assert.Equal([10, 20], ReadsAt(25));
    }

    [Fact]
    public void A_cover_that_comes_back_is_read_at_once()
    {
        Reads(20);
        Assert.False(Ask(Lanterns, offered: false));
        Assert.True(Ask(Lanterns));
    }

    [Fact]
    public void A_failed_attempt_is_repeated_every_time_until_it_works()
    {
        Reads(10);
        // from the last time after the change on it never says that it has worked
        for (var i = 0; i < 5; i++) Assert.True(_schedule.Due(Program, Run, Lanterns, offered: true, have: true));
        Assert.True(Ask(Lanterns));
        Assert.Equal([10], ReadsAt(15));
    }

    [Fact]
    public void An_empty_cover_is_not_kept()
    {
        Reads(15);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(_schedule.Due(Program, Run, Lanterns, offered: true, have: false));
            _schedule.Done();
        }
        Assert.False(_schedule.Due(Program, Run, Lanterns, offered: true, have: true));
    }

    private int Reads(int times, Song? song = null, string program = Program, Instance? run = null, bool offered = true) => ReadsAt(times, song, program, run, offered).Count;

    /// <summary>Asks that often and reads whenever it is due. Gives back at which of the times, starting with 1.</summary>
    private List<int> ReadsAt(int times, Song? song = null, string program = Program, Instance? run = null, bool offered = true) =>
        [.. Enumerable.Range(1, times).Where(_ => Ask(song ?? Lanterns, program, run, offered))];

    private bool Ask(Song? song, string program = Program, Instance? run = null, bool offered = true)
    {
        var due = _schedule.Due(program, run ?? Run, song, offered, _have);
        if (due) _schedule.Done();
        _have = offered; // what CoverWatcher does: it keeps the cover as long as there is one
        return due;
    }
}
