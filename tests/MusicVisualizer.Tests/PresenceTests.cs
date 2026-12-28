using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class PresenceTests
{
    [Fact]
    public void Starts_invisible() => Assert.Equal(0, new Presence().Opacity);

    [Fact]
    public void Appears_quickly_with_sound()
    {
        var presence = new Presence();
        Run(presence, true, 0.3);
        Assert.Equal(1, presence.Opacity);
    }

    [Fact]
    public void Stays_during_a_short_pause()
    {
        var presence = new Presence();
        Run(presence, true, 1);
        Run(presence, false, 4.8);
        Assert.Equal(1, presence.Opacity);
    }

    [Fact]
    public void Fades_out_after_five_seconds_and_comes_back_after_six()
    {
        var presence = new Presence();
        Run(presence, true, 1);
        Run(presence, false, 6.1);
        Assert.Equal(0, presence.Opacity);
        Run(presence, true, 0.3);
        Assert.Equal(1, presence.Opacity);
    }

    private static void Run(Presence presence, bool audible, double seconds)
    {
        for (var i = 0; i < seconds * 100; i++) presence.Update(audible, 0.01);
    }
}
