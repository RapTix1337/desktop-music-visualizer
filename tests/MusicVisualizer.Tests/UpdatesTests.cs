using System.Diagnostics;
using MusicVisualizer.App;
using Velopack.Locators;

namespace MusicVisualizer.Tests;

/// <summary>An installed copy with a GitHub of its own.</summary>
public abstract class UpdatesTest : IDisposable
{
    private protected static readonly TimeSpan Soon = TimeSpan.FromMilliseconds(100);

    private protected readonly string _packages = Directory.CreateTempSubdirectory("mv-").FullName;
    private protected readonly FakeGithub _github = new();

    public void Dispose()
    {
        _github.Dispose();
        Directory.Delete(_packages, true);
    }

    private protected Updates Installed(string version, TimeSpan? first = null, TimeSpan? interval = null) =>
        new(_github.Source, new TestVelopackLocator(FakeGithub.App, version, _packages), first ?? Soon, interval ?? Soon);

    private protected static bool Within(double seconds, Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed.TotalSeconds > seconds) return false;
            Thread.Sleep(20);
        }
        return true;
    }
}

/// <summary>Looking for new versions and fetching them.</summary>
public class UpdatesFetchTests : UpdatesTest
{
    [Fact]
    public void A_newer_version_is_fetched_and_waits()
    {
        _github.Publish("1.0.0");
        _github.Publish("1.1.0");
        using var updates = Installed("1.0.0");
        Assert.True(updates.Possible);
        Assert.Null(updates.Waiting);
        updates.Automatic = true;
        Assert.True(Within(5, () => updates.Waiting == "1.1.0"), $"waiting: {updates.Waiting}");
        Assert.True(Within(5, () => _github.Asked.Count(a => a == "releases") >= 3)); // it goes on asking
        Assert.Single(_github.Asked, FakeGithub.FileName("1.1.0")); // but fetches it only once
    }

    [Theory]
    [InlineData("1.2.0", false)] // the same
    [InlineData("1.1.9", false)]
    [InlineData("0.9.0", false)]
    [InlineData("2.0.0", true)] // published as unfinished
    public void Anything_else_is_left_alone(string version, bool unfinished)
    {
        _github.Publish(version, unfinished);
        using var updates = Installed("1.2.0");
        updates.Automatic = true;
        Assert.True(Within(5, () => _github.Asked.Count(a => a == "releases") >= 2));
        Assert.Null(updates.Waiting);
        Assert.DoesNotContain(_github.Asked, a => a.EndsWith(".nupkg"));
    }

    [Fact]
    public void An_even_newer_version_takes_the_place_of_the_one_that_waits()
    {
        _github.Publish("1.1.0");
        using var updates = Installed("1.0.0");
        updates.Automatic = true;
        Assert.True(Within(5, () => updates.Waiting == "1.1.0"));
        _github.Publish("1.2.0");
        Assert.True(Within(5, () => updates.Waiting == "1.2.0"));
    }

    [Fact]
    public void What_was_fetched_before_the_start_still_waits()
    {
        File.WriteAllBytes(Path.Combine(_packages, FakeGithub.FileName("1.1.0")), FakeGithub.Package("1.1.0"));
        using var old = Installed("1.0.0");
        Assert.Equal("1.1.0", old.Waiting);
        using var updated = Installed("1.1.0");
        Assert.Null(updated.Waiting);
        Assert.Empty(_github.Asked);
    }
}

/// <summary>When it asks, and when it must not.</summary>
public class UpdatesSwitchTests : UpdatesTest
{
    [Fact]
    public void Switched_off_it_never_asks()
    {
        _github.Publish("1.1.0");
        using var updates = Installed("1.0.0");
        updates.Automatic = false;
        Thread.Sleep(1500);
        Assert.Empty(_github.Asked);

        updates.Automatic = true;
        Assert.True(Within(5, () => updates.Waiting is not null));
        updates.Automatic = false;
        Thread.Sleep(300); // a question may have been on its way
        var before = _github.Asked.Count;
        Thread.Sleep(1500);
        Assert.Equal(before, _github.Asked.Count);
    }

    [Fact]
    public void Switching_off_ends_a_search_at_once()
    {
        for (var i = 0; i < 9; i++) _github.Publish($"0.{i}.0"); // it asks about each of them
        _github.Trouble = Trouble.Hesitates;
        using var updates = Installed("1.0.0");
        updates.Automatic = true;
        Assert.True(Within(5, () => _github.Asked.Count >= 2));
        updates.Automatic = false;
        var before = _github.Asked.Count;
        Thread.Sleep(1500);
        Assert.InRange(_github.Asked.Count - before, 0, 1); // one may have been on its way
    }

    [Fact]
    public void Switching_off_stops_a_download()
    {
        _github.Publish("1.1.0");
        _github.Trouble = Trouble.IsSlow; // takes three seconds
        using var updates = Installed("1.0.0");
        updates.Automatic = true;
        Assert.True(Within(5, () => _github.Asked.Any(a => a.EndsWith(".nupkg"))));
        updates.Automatic = false;
        Thread.Sleep(4000);
        Assert.Null(updates.Waiting);
        Assert.Empty(Directory.GetFiles(_packages, "*.nupkg"));
    }

    [Fact]
    public void It_asks_only_after_the_first_wait_and_then_at_intervals()
    {
        using var updates = Installed("1.0.0", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.5));
        var start = Stopwatch.GetTimestamp();
        updates.Automatic = true;
        updates.Automatic = true; // again changes nothing
        Assert.True(Within(20, () => _github.Asked.Count >= 4));
        var times = _github.Times;
        Assert.True(Stopwatch.GetElapsedTime(start, times[0]).TotalSeconds > 0.95);
        for (var i = 1; i < times.Count; i++) Assert.True(Stopwatch.GetElapsedTime(times[i - 1], times[i]).TotalSeconds > 0.45);
    }
}

/// <summary>What can go wrong.</summary>
public class UpdatesTroubleTests : UpdatesTest
{
    [Theory]
    [InlineData(Trouble.Refuses)]
    [InlineData(Trouble.HangsUp)]
    [InlineData(Trouble.SendsSomethingElse)]
    public void After_trouble_nothing_waits_and_it_tries_again(Trouble trouble)
    {
        _github.Publish("1.1.0");
        _github.Trouble = trouble;
        using var updates = Installed("1.0.0");
        updates.Automatic = true;
        Assert.True(Within(10, () => _github.Asked.Count(a => a == "releases") >= 3));
        Assert.Null(updates.Waiting);
        _github.Trouble = Trouble.None;
        Assert.True(Within(10, () => updates.Waiting == "1.1.0"));
    }

    [Theory]
    [InlineData(Trouble.HangsUp)]
    [InlineData(Trouble.SendsSomethingElse)]
    [InlineData(Trouble.IsSlow)] // and is switched off meanwhile
    public void What_waited_is_offered_only_as_long_as_it_is_there(Trouble trouble)
    {
        _github.Publish("1.1.0");
        using var updates = Installed("1.0.0");
        updates.Automatic = true;
        Assert.True(Within(5, () => updates.Waiting == "1.1.0"));
        _github.Trouble = trouble;
        _github.Publish("1.2.0"); // the updater removes the older one, even if it does not get this one
        Assert.True(Within(5, () => _github.Asked.Contains(FakeGithub.FileName("1.2.0"))));
        if (trouble == Trouble.IsSlow) updates.Automatic = false;
        Assert.True(Within(10, () => Directory.GetFiles(_packages, "*.nupkg").Length == 0));
        Assert.True(Within(2, () => updates.Waiting is null), $"{updates.Waiting} is offered, but it is gone");
    }

    [Fact]
    public void Without_an_installation_nothing_happens()
    {
        _github.Publish("1.1.0");
        using var updates = new Updates(_github.Source, VelopackLocator.CreateDefaultForPlatform(), Soon, Soon); // the tests themselves are not installed
        Assert.False(updates.Possible);
        updates.Automatic = true;
        Thread.Sleep(1000);
        Assert.Null(updates.Waiting);
        Assert.Empty(_github.Asked);
        Assert.False(updates.Install());
    }

    [Fact]
    public void Installing_fails_quietly_if_the_updater_is_missing()
    {
        File.WriteAllBytes(Path.Combine(_packages, FakeGithub.FileName("1.1.0")), FakeGithub.Package("1.1.0"));
        var missing = new TestVelopackLocator(FakeGithub.App, "1.0.0", _packages, _packages, _packages, Path.Combine(_packages, "Update.exe"));
        using var updates = new Updates(_github.Source, missing, Soon, Soon);
        Assert.Equal("1.1.0", updates.Waiting);
        Assert.False(updates.Install());
    }
}
