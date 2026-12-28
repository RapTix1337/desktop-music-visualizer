namespace MusicVisualizer.Core;

/// <summary>
/// Shows only every n-th picture Windows would take, so that there are about 60 per second, but not fewer than 58.
/// The refresh rate of a screen does not tell n: with several screens, Windows takes pictures for all of them
/// as often as the fastest one needs. So the time between shown pictures is measured.
/// </summary>
public sealed class FramePace(double expectedRate)
{
    private const double Fewest = 58;
    private const double Tolerated = 56.5; // with the present n, because measuring varies
    private const int Longest = 4;         // more is not possible with Present
    private readonly double[] _ticks = new double[9];
    private int _count, _last;

    /// <summary>The n above.</summary>
    public int Interval { get; private set; } = IntervalFor(expectedRate);

    /// <summary>Takes the time between two pictures shown directly one after the other.</summary>
    public void Shown(double seconds)
    {
        _ticks[_count++] = seconds / Interval;
        if (_count < _ticks.Length) return;
        _count = 0;
        Array.Sort(_ticks);
        var middle = _ticks[_ticks.Length / 2];
        var rate = 1 / _ticks.Where(t => t > middle / 2 && t < middle * 1.5).DefaultIfEmpty(middle).Average(); // without dropped pictures
        var wanted = IntervalFor(rate);
        if (wanted == Interval - 1 && rate / Interval > Tolerated) wanted = Interval;
        if (wanted == _last) Interval = wanted; // only when measured twice in a row
        _last = wanted;
    }

    private static int IntervalFor(double rate) => (int)Math.Clamp(rate / Fewest, 1, Longest);
}
