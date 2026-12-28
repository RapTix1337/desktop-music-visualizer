using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class SpectrumAnalyzerTests
{
    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    [InlineData(8000)]
    public void Tone_peaks_in_its_own_bar(double hz)
    {
        var levels = Run(new SpectrumAnalyzer(), Signal.Tone(hz, 1)).Last();

        Assert.InRange(Array.IndexOf(levels, levels.Max()), Bars.IndexOf(hz) - 1, Bars.IndexOf(hz) + 1);
        Assert.True(levels.Max() > 0.8);
    }

    [Fact]
    public void Tone_leaves_distant_bars_empty()
    {
        var levels = Run(new SpectrumAnalyzer(), Signal.Tone(1000, 1)).Last();

        Assert.All(levels.Where((_, i) => Math.Abs(i - Bars.IndexOf(1000)) > 8), x => Assert.True(x < 0.05));
    }

    [Theory]
    [InlineData(-54)]
    [InlineData(-85)] // volume controls almost at zero
    public void Same_piece_looks_the_same_when_quiet(double decibels)
    {
        var loud = Run(new SpectrumAnalyzer(), Signal.Music(8, -12));
        var quiet = Run(new SpectrumAnalyzer(), Signal.Music(8, decibels));

        var (a, b) = (Mean(loud), Mean(quiet));
        Assert.True(a > 0.1, $"mean {a:F3} is nearly invisible");
        Assert.InRange(b / a, 0.85, 1.15);
    }

    [Fact]
    public void Silence_after_music_falls_to_exactly_zero()
    {
        var analyzer = new SpectrumAnalyzer();
        Run(analyzer, Signal.Music(2, -20));

        Assert.All(Run(analyzer, Signal.Silence(2)).Last(), x => Assert.Equal(0, x));
    }

    [Fact]
    public void Background_hiss_is_not_pulled_up()
    {
        Assert.All(Run(new SpectrumAnalyzer(), Signal.Noise(3, -100)).SelectMany(x => x), x => Assert.Equal(0, x));
    }

    [Fact]
    public void Music_is_visible_again_soon_after_a_much_louder_moment()
    {
        var analyzer = new SpectrumAnalyzer();
        Run(analyzer, Signal.Music(2, -12));

        Assert.True(Mean(Run(analyzer, Signal.Music(8, -40)).TakeLast(60)) > 0.1);
    }

    [Fact]
    public void A_note_is_visible_within_a_tenth_of_a_second()
    {
        var analyzer = new SpectrumAnalyzer();
        Run(analyzer, Signal.Music(1, -20));
        Run(analyzer, Signal.Silence(1));

        Assert.True(Run(analyzer, Signal.Tone(440, 0.1)).Last()[Bars.IndexOf(440)] > 0.5);
    }

    [Fact]
    public void First_moment_of_a_piece_is_not_a_wall_of_full_bars()
    {
        var frames = Run(new SpectrumAnalyzer(), Signal.Music(8, -20));
        Assert.True(frames.Take(30).Max(f => f.Average()) < 0.65, $"{frames.Take(30).Max(f => f.Average()):F2}");
    }

    [Theory]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    public void Broken_samples_do_no_lasting_harm(float broken)
    {
        var analyzer = new SpectrumAnalyzer();
        Run(analyzer, Signal.Music(1, -20));
        Run(analyzer, [.. Signal.Music(0.1, -20), broken, .. Signal.Music(0.1, -20)]);
        var levels = Run(analyzer, Signal.Music(1, -20)).Last();
        Assert.All(levels, x => Assert.InRange(x, 0, 1));
        Assert.True(levels.Max() > 0.3);
    }

    [Fact]
    public void Bars_fall_equally_fast_at_any_frame_rate()
    {
        var (at60, at120) = (AfterToneEnds(60), AfterToneEnds(120));

        Assert.InRange(at60, 0.05, 0.6);
        Assert.InRange(at120 / at60, 0.85, 1.15);

        static float AfterToneEnds(int framesPerSecond)
        {
            var analyzer = new SpectrumAnalyzer();
            Run(analyzer, Signal.Tone(440, 1), framesPerSecond);
            return Run(analyzer, Signal.Silence(0.25), framesPerSecond).Last()[Bars.IndexOf(440)];
        }
    }

    [Fact]
    public void Levels_stay_between_zero_and_one()
    {
        Assert.All(Run(new SpectrumAnalyzer(), Signal.Music(3, -6)).SelectMany(x => x), x => Assert.InRange(x, 0, 1));
    }

    [Fact]
    public void Fixed_sensitivity_follows_the_real_volume()
    {
        // hiss, because music leaves bars empty in between, and an empty bar cannot get any lower
        var loud = Run(new() { Sensitivity = 50 }, Signal.Noise(3, -10)).Skip(60);
        var quiet = Run(new() { Sensitivity = 50 }, Signal.Noise(3, -30)).Skip(60);
        // 20 of the 44 dB between an empty and a full bar
        var differences = loud.Zip(quiet).SelectMany(f => f.First.Zip(f.Second)).Where(x => x.First < 0.98 && x.Second > 0.02).Select(x => (double)x.First - x.Second).ToList();
        Assert.True(differences.Count > 500, $"only {differences.Count} levels to compare");
        Assert.InRange(differences.Average(), 20 / 44.0 - 0.02, 20 / 44.0 + 0.02);
    }

    [Fact]
    public void One_step_of_the_sensitivity_is_one_decibel()
    {
        var usual = Run(new() { Sensitivity = 45 }, Signal.Music(3, -25));
        var quieter = Run(new() { Sensitivity = 55 }, Signal.Music(3, -35));
        Assert.All(usual.Zip(quieter).SelectMany(f => f.First.Zip(f.Second)), x => Assert.Equal(x.First, x.Second, 0.002));
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(-30)]
    [InlineData(-50)]
    [InlineData(-68)]
    public void Fixing_what_has_been_learned_changes_nothing(double decibels)
    {
        var analyzer = new SpectrumAnalyzer();
        var (before, music) = (Mean(Run(analyzer, Signal.Music(8, decibels)).TakeLast(240)), Signal.Music(4, decibels));
        analyzer.Sensitivity = analyzer.UsedSensitivity;
        Assert.InRange(Mean(Run(analyzer, music)) / before, 0.95, 1.05);
        Assert.InRange(analyzer.UsedSensitivity, 1, 99);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Learns_anew_as_soon_as_it_may_adapt_again(int wrong)
    {
        var analyzer = new SpectrumAnalyzer();
        var usual = Mean(Run(analyzer, Signal.Music(8, -30)).TakeLast(240));
        analyzer.Sensitivity = wrong;
        Run(analyzer, Signal.Music(4, -30));
        analyzer.Sensitivity = null;
        Run(analyzer, Signal.Music(1, -30));
        Assert.InRange(Mean(Run(analyzer, Signal.Music(2, -30))) / usual, 0.85, 1.15);
    }

    [Fact]
    public void Tells_what_it_has_learned_even_in_silence()
    {
        var analyzer = new SpectrumAnalyzer();
        Assert.Equal(50, analyzer.UsedSensitivity); // nothing heard yet
        Run(analyzer, Signal.Music(6, -20));
        var loud = analyzer.UsedSensitivity;
        Run(analyzer, Signal.Silence(3));
        Assert.InRange(analyzer.UsedSensitivity, loud - 1, loud + 1);
        Run(analyzer, Signal.Music(6, -50));
        Assert.InRange(analyzer.UsedSensitivity - loud, 28, 32);
        analyzer.Sensitivity = 12;
        Assert.Equal(12, analyzer.UsedSensitivity);
        Run(analyzer, Signal.Music(1, -50));
        Assert.Equal(12, analyzer.UsedSensitivity);
    }

    [Fact]
    public void Fixed_sensitivity_leaves_silence_empty() =>
        Assert.All(Run(new() { Sensitivity = 100 }, Signal.Noise(2, -100)).SelectMany(x => x), x => Assert.Equal(0, x));

    private static List<float[]> Run(SpectrumAnalyzer analyzer, float[] samples, int framesPerSecond = 60)
    {
        var step = Signal.Rate / framesPerSecond;
        var frames = new List<float[]>();
        for (var i = 0; i + step <= samples.Length; i += step)
        {
            analyzer.Add(samples.AsSpan(i, step));
            frames.Add(analyzer.Update(1.0 / framesPerSecond).ToArray());
        }
        return frames;
    }

    private static double Mean(IEnumerable<float[]> frames) => frames.SelectMany(x => x).Average();
}
