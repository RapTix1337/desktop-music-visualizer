using System.Diagnostics;
using MusicVisualizer.App.Audio;
using MusicVisualizer.App.Covers;
using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

[Trait("Category", "Windows")]
public class CoverWatcherTests
{
    [Fact]
    public void Follows_the_covers_of_the_chosen_program_only()
    {
        using var other = new Tone("CoverOther.exe", 3000, "#2040e0");
        using var chosen = new Tone("CoverChosen.exe", 440, "#e02020 5 #20c040");
        var started = Stopwatch.StartNew();
        using var listener = new ProgramListener("CoverChosen.exe", _ => { });
        var reports = new List<(double At, Palette? Colours)>();
        using var watcher = new CoverWatcher(() => (listener.Program, listener.Current), p => { lock (reports) reports.Add((started.Elapsed.TotalSeconds, p)); });
        Thread.Sleep(8000);

        List<(double At, Rgb Colour)> seen;
        lock (reports)
        {
            Assert.DoesNotContain(reports.SkipWhile(r => r.Colours is null), r => r.Colours is null); // no flash of the default colours
            seen = [.. reports.Where(r => r.Colours is not null).Select(r => (r.At, r.Colours!.At(0.5)))];
        }
        Assert.Equal(2, seen.Count);
        Assert.True(seen[0].Colour.R > seen[0].Colour.B + 60, $"expected red, got {seen[0].Colour}");
        Assert.True(seen[1].Colour.G > seen[1].Colour.R + 60, $"expected green, got {seen[1].Colour}");
        // at most two seconds after the second cover, which comes five seconds after the program has started up
        Assert.InRange(seen[1].At, 5, 7);
    }

    [Fact]
    public void Follows_a_cover_that_changes_while_the_title_stays()
    {
        // the right cover comes three seconds late, as it often does, and another one when nobody expects it any more
        using var chosen = new Tone("CoverLate.exe", 440, "--song #e02020 Same 3 #20c040 Same 9.5 #2040e0 Same", 40);
        var started = Stopwatch.StartNew();
        using var listener = new ProgramListener("CoverLate.exe", _ => { });
        var seen = new List<(double At, Rgb Colour)>();
        using var last = new ManualResetEvent(false);
        using var watcher = new CoverWatcher(() => (listener.Program, listener.Current), p =>
        {
            if (p is null) return;
            seen.Add((started.Elapsed.TotalSeconds, p.At(0.5)));
            if (seen.Count == 3) last.Set();
        });
        Assert.True(last.WaitOne(26000));

        Assert.True(seen[0].Colour.R > seen[0].Colour.B + 60, $"expected red, got {seen[0].Colour}");
        Assert.True(seen[1].Colour.G > seen[1].Colour.R + 60, $"expected green, got {seen[1].Colour}");
        Assert.True(seen[2].Colour.B > seen[2].Colour.R + 60, $"expected blue, got {seen[2].Colour}");
        Assert.InRange(seen[1].At, 3, 5);
        Assert.InRange(seen[2].At, 12.5, 24.5); // ten seconds later at most, and two as always
    }

    [Theory]
    [InlineData(typeof(TaskCanceledException))]
    [InlineData(typeof(TimeoutException))]
    public void Carries_on_after_an_odd_error(Type error)
    {
        var file = $"Cover{error.Name}.exe";
        using var chosen = new Tone(file, 440, "#e02020");
        using var listener = new ProgramListener(file, _ => { });
        using var arrived = new ManualResetEvent(false);
        var failures = 0;
        using var watcher = new CoverWatcher(
            () => failures++ < 2 ? throw (Exception)Activator.CreateInstance(error)! : (listener.Program, listener.Current),
            p => { if (p is not null) arrived.Set(); });
        Assert.True(arrived.WaitOne(6000));
    }

    [Fact]
    public void Quits_at_once_while_the_player_is_frozen()
    {
        using var chosen = new Tone("CoverFrozen.exe", 440, "#e02020");
        using var listener = new ProgramListener("CoverFrozen.exe", _ => { });
        using var arrived = new ManualResetEvent(false);
        var watcher = new CoverWatcher(() => (listener.Program, listener.Current), p => { if (p is not null) arrived.Set(); });
        Assert.True(arrived.WaitOne(6000));
        chosen.Freeze();
        Thread.Sleep(1500); // the watcher is now waiting for an answer
        var quitting = Stopwatch.StartNew();
        watcher.Dispose();
        Assert.InRange(quitting.Elapsed.TotalSeconds, 0, 1);
    }

    [Fact]
    public void Program_without_a_cover_reports_nothing()
    {
        using var other = new Tone("CoverForeign.exe", 3000, "#2040e0");
        using var chosen = new Tone("CoverMissing.exe", 440);
        using var listener = new ProgramListener("CoverMissing.exe", _ => { });
        var reports = new List<Palette?>();
        using var watcher = new CoverWatcher(() => (listener.Program, listener.Current), p => { lock (reports) reports.Add(p); });
        Thread.Sleep(3000);

        lock (reports) Assert.Equal([null], reports);
    }
}
