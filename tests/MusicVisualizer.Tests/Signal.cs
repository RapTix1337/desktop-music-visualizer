namespace MusicVisualizer.Tests;

/// <summary>Synthetic test signals at 48 kHz.</summary>
internal static class Signal
{
    public const int Rate = 48000;

    public static float[] Silence(double seconds) => new float[(int)(Rate * seconds)];

    public static float[] Tone(double hz, double seconds, double decibels = -20)
    {
        var amplitude = Math.Pow(10, decibels / 20);
        return Build(seconds, t => amplitude * Math.Sin(2 * Math.PI * hz * t));
    }

    public static float[] Noise(double seconds, double decibels)
    {
        var random = new Random(1);
        var amplitude = Math.Pow(10, decibels / 20);
        return Build(seconds, _ => amplitude * (random.NextDouble() * 2 - 1));
    }

    /// <summary>Kick, bass line, chords and hi-hat at 120 bpm, scaled to an overall level.</summary>
    public static float[] Music(double seconds, double rmsDecibels)
    {
        var random = new Random(2);
        double[] bass = [55, 43.65, 65.41, 49];
        var samples = Build(seconds, t =>
        {
            var beat = t % 0.5;
            var root = bass[(int)(t / 2) % 4];
            return 0.8 * Math.Exp(-beat * 11) * Math.Sin(2 * Math.PI * 50 * beat)
                 + 0.3 * Math.Exp(-(t % 0.25) * 8) * Math.Sin(2 * Math.PI * root * 2 * t)
                 + 0.06 * (Math.Sin(2 * Math.PI * root * 8 * t) + Math.Sin(2 * Math.PI * root * 12 * t) + Math.Sin(2 * Math.PI * root * 24 * t))
                 + 0.12 * Math.Exp(-(t % 0.25) * 50) * (random.NextDouble() * 2 - 1);
        });
        var rms = Math.Sqrt(samples.Average(x => (double)x * x));
        var gain = Math.Pow(10, rmsDecibels / 20) / rms;
        return [.. samples.Select(x => (float)(x * gain))];
    }

    private static float[] Build(double seconds, Func<double, double> f)
    {
        var samples = new float[(int)(Rate * seconds)];
        for (var i = 0; i < samples.Length; i++) samples[i] = (float)f(i / (double)Rate);
        return samples;
    }
}
