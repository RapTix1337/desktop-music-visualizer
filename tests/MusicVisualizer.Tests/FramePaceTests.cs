using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class FramePaceTests
{
    [Theory]
    [InlineData(59.94, 1)]
    [InlineData(60, 1)]
    [InlineData(75, 1)]
    [InlineData(100, 1)] // every second picture would be only 50 per second
    [InlineData(120, 2)]
    [InlineData(144, 2)]
    [InlineData(165, 2)]
    [InlineData(170, 2)] // every third would be 57
    [InlineData(175, 3)]
    [InlineData(240, 4)]
    [InlineData(360, 4)] // Windows cannot wait longer than four times
    public void Settles_near_sixty_pictures_but_not_below_58(double clock, int expected)
    {
        foreach (var expectedClock in new[] { 60.0, 144, 240 })
        {
            var pace = new FramePace(expectedClock);
            Run(pace, clock, 60);
            Assert.Equal(expected, pace.Interval);
        }
    }

    [Theory]
    [InlineData(60)]
    [InlineData(240)]
    public void Uneven_gaps_and_dropped_pictures_change_nothing(double clock)
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var random = new Random(seed);
            var pace = new FramePace(clock);
            var start = pace.Interval;
            for (var i = 0; i < 5000; i++)
            {
                pace.Shown(pace.Interval / clock * (i % 11 == 0 ? 2 : 1) + (random.NextDouble() - 0.5) * 0.003);
                Assert.Equal(start, pace.Interval);
            }
        }
    }

    [Fact]
    public void Follows_when_the_fast_screen_is_switched_off_and_on()
    {
        var pace = new FramePace(240);
        Run(pace, 60, 18);
        Assert.Equal(1, pace.Interval);
        Run(pace, 240, 18);
        Assert.Equal(4, pace.Interval);
    }

    [Fact]
    public void One_odd_measurement_is_not_enough()
    {
        var pace = new FramePace(240);
        Run(pace, 60, 9);
        Assert.Equal(4, pace.Interval);
        Run(pace, 240, 90);
        Assert.Equal(4, pace.Interval);
    }

    private static void Run(FramePace pace, double clock, int pictures)
    {
        for (var i = 0; i < pictures; i++) pace.Shown(pace.Interval / clock);
    }
}
