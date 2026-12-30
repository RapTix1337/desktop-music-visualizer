using MusicVisualizer.App;
using MusicVisualizer.Core;
using static MusicVisualizer.Core.StoreStart;

namespace MusicVisualizer.Tests;

/// <summary>The start with Windows in the version from the Microsoft Store. Windows itself is played here.</summary>
public class StoreStartTests
{
    [Theory]
    [InlineData(Off, false)]
    [InlineData(OffByUser, false)]
    [InlineData(On, true)]
    [InlineData(OffByPolicy, false)]
    [InlineData(OnByPolicy, true)]
    public void It_starts_only_if_windows_says_so(StoreStart state, bool starts) => Assert.Equal(starts, state.Starts());

    [Theory]
    [InlineData(Off, true, StartStep.SwitchOn)]
    [InlineData(OffByUser, true, StartStep.OpenSettings)] // Windows does not let the program undo what the user has done there
    [InlineData(OffByPolicy, true, StartStep.OpenSettings)]
    [InlineData(On, false, StartStep.SwitchOff)]
    [InlineData(OnByPolicy, false, StartStep.OpenSettings)]
    [InlineData(On, true, StartStep.None)]
    [InlineData(OnByPolicy, true, StartStep.None)]
    [InlineData(Off, false, StartStep.None)]
    [InlineData(OffByUser, false, StartStep.None)]
    [InlineData(OffByPolicy, false, StartStep.None)]
    public void A_click_does_what_windows_allows(StoreStart state, bool on, StartStep step) => Assert.Equal(step, state.StepTo(on));

    [Fact]
    public void It_is_off_at_first_and_the_user_can_switch_it_on_and_off()
    {
        var windows = new FakeStart(Off);
        var start = new StoreAutostart(windows);
        Settle(start);
        Assert.False(start.On);

        start.Set(true);
        Assert.True(start.On); // at once, or the switch would jump back for a moment
        Settle(start);
        Assert.True(start.On);
        Assert.Equal(On, windows.Now);

        start.Set(false);
        Assert.False(start.On);
        Settle(start);
        Assert.Equal(Off, windows.Now);
        Assert.Equal(0, windows.Opened);
    }

    [Fact]
    public void Switched_off_in_windows_it_stays_off_and_a_click_opens_the_settings_of_windows()
    {
        var windows = new FakeStart(OffByUser);
        var start = new StoreAutostart(windows);
        Settle(start);
        start.Set(true);
        Assert.False(start.On);
        Settle(start);
        Assert.False(start.On);
        Assert.Equal((OffByUser, 1), (windows.Now, windows.Opened));
    }

    [Fact]
    public void It_notices_what_the_user_changes_in_windows()
    {
        var windows = new FakeStart(On);
        var start = new StoreAutostart(windows);
        Settle(start);
        Assert.True(start.On);
        windows.Now = OffByUser;
        _ = start.On; // looks again, without waiting for Windows
        Settle(start);
        Assert.False(start.On);
    }

    [Fact]
    public void It_goes_back_if_windows_refuses()
    {
        var windows = new FakeStart(Off) { Refuses = true };
        var start = new StoreAutostart(windows);
        Settle(start);
        start.Set(true);
        Settle(start);
        Assert.False(start.On);
    }

    [Fact]
    public void It_never_waits_for_windows()
    {
        var windows = new FakeStart(Off) { Slow = true };
        var start = new StoreAutostart(windows);
        var took = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(start.On);
        start.Set(true);
        Assert.True(start.On);
        Assert.InRange(took.ElapsedMilliseconds, 0, 500);

        windows.Answer(); // to the question from before the click
        Assert.True(SpinWait.SpinUntil(() => windows.Looks == 2, 10_000)); // now it is asked because of the click
        Assert.True(start.On); // the old answer has not undone it
        windows.Answer();
        windows.Answer();
        Settle(start);
        Assert.True(start.On);
        Assert.Equal(On, windows.Now);
    }

    [Fact]
    public void An_error_of_windows_counts_as_off()
    {
        var start = new StoreAutostart(new FakeStart(On) { Fails = true });
        Settle(start);
        start.Set(true);
        Settle(start);
        Assert.False(start.On);
    }

    [Fact]
    public void These_tests_do_not_run_in_a_package() => Assert.False(StoreAutostart.Packaged);

    private static void Settle(StoreAutostart start) => Assert.True(start.Work.Wait(TimeSpan.FromSeconds(10)));

    private sealed class FakeStart(StoreStart now) : IStartTask
    {
        public StoreStart Now { get; set; } = now;
        public int Opened { get; private set; }
        public bool Refuses { get; init; }
        public bool Fails { get; init; }
        /// <summary>Every look then waits for one <see cref="Answer"/>.</summary>
        public bool Slow { get; init; }
        public int Looks => _looks;

        private readonly SemaphoreSlim _answers = new(0);
        private volatile int _looks;

        public void Answer() => _answers.Release();

        public async Task<StoreStart> Look()
        {
            _looks++; // one at a time
            if (Slow) await _answers.WaitAsync();
            return Fails ? throw new InvalidOperationException("Windows does not know the task.") : Now;
        }

        public Task SwitchOn()
        {
            if (!Refuses) Now = On;
            return Task.CompletedTask;
        }

        public Task SwitchOff()
        {
            Now = Off;
            return Task.CompletedTask;
        }

        public void OpenSettings() => Opened++;
    }
}
