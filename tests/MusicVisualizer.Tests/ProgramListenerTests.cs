using System.Diagnostics;
using MusicVisualizer.App.Audio;

namespace MusicVisualizer.Tests;

/// <summary>Real sound through Windows, hardly audible. Needs an output device.</summary>
[Trait("Category", "Windows")]
public class ProgramListenerTests
{
    [Fact]
    public void Hears_only_the_chosen_program()
    {
        using var chosen = new Tone("ToneProbe.exe", 440);
        using var other = new Tone("ToneOther.exe", 3000);
        Ear ear = new(), otherEar = new();
        using var listener = new ProgramListener("ToneProbe.exe", ear.Hear);
        using var otherListener = new ProgramListener("ToneOther.exe", otherEar.Hear);
        ear.WaitForSound(3);
        otherEar.WaitForSound(3);
        ear.Clear();
        Thread.Sleep(1000);

        double own = ear.Decibels(440), foreign = ear.Decibels(3000);
        Assert.True(otherEar.Decibels(3000) > -90, "the other program was not playing");
        Assert.True(own > -90, $"own {own:F1} dB"); // depends on the volume of this PC
        Assert.True(own - foreign >= 60, $"own {own:F1} dB, foreign {foreign:F1} dB");
    }

    [Fact]
    public void Connects_when_the_program_starts_later_and_after_a_quick_restart()
    {
        var ear = new Ear();
        using var listener = new ProgramListener("ToneProbe.exe", ear.Hear);
        Thread.Sleep(500);
        Assert.Null(listener.Current);

        var first = new Tone("ToneProbe.exe", 440);
        Assert.InRange(ear.WaitForSound(5), 0, 2);
        var before = listener.Current;

        first.Dispose();
        using var second = new Tone("ToneProbe.exe", 440);
        Thread.Sleep(150); // what was still in the buffer
        ear.Clear();
        Assert.InRange(ear.WaitForSound(5), 0, 2);
        Assert.NotEqual(before, listener.Current);
    }

    [Fact]
    public void Reconnects_when_the_capture_has_gone_dead_while_the_program_plays()
    {
        using var tone = new Tone("ToneProbe.exe", 440);
        var ear = new Ear();
        var opened = 0;
        using var listener = new ProgramListener("ToneProbe.exe", ear.Hear, id => opened++ == 0 ? new DeadCapture() : new ProcessLoopbackCapture(id));

        Assert.InRange(ear.WaitForSound(8), 1, 6);
        Assert.Equal(2, opened);
    }

    [Fact]
    public void Survives_a_capture_that_cannot_be_opened()
    {
        using var tone = new Tone("ToneProbe.exe", 440);
        var ear = new Ear();
        var opened = 0;
        using var listener = new ProgramListener("ToneProbe.exe", ear.Hear, id => opened++ < 2 ? throw new FileNotFoundException() : new ProcessLoopbackCapture(id));

        Assert.InRange(ear.WaitForSound(8), 0, 3);
    }

    private sealed class DeadCapture : ISoundCapture
    {
        public int Read(TimeSpan patience, SampleSink sink)
        {
            Thread.Sleep(patience);
            return 0;
        }

        public void Dispose() { }
    }

    [Fact]
    public void Passes_on_silence_while_the_program_is_not_running()
    {
        var ear = new Ear();
        using var listener = new ProgramListener("not-there.exe", ear.Hear);
        Thread.Sleep(1200);

        Assert.InRange(ear.Count, 40000, 60000);
        Assert.Equal(0, ear.Loudest);
    }

    [Fact]
    public void Switches_to_another_program()
    {
        using var a = new Tone("ToneProbe.exe", 440);
        using var b = new Tone("ToneOther.exe", 3000);
        var ear = new Ear();
        using var listener = new ProgramListener("ToneProbe.exe", ear.Hear);
        ear.WaitForSound(3);
        listener.Program = "ToneOther.exe";
        Thread.Sleep(700);
        ear.Clear();
        Thread.Sleep(500);

        Assert.True(ear.Decibels(3000) - ear.Decibels(440) >= 60);
    }

    private sealed class Ear
    {
        private readonly List<float> _heard = [];

        public void Hear(ReadOnlySpan<float> mono) { lock (_heard) _heard.AddRange(mono); }
        public void Clear() { lock (_heard) _heard.Clear(); }
        public int Count { get { lock (_heard) return _heard.Count; } }
        public float Loudest { get { lock (_heard) return _heard.Count == 0 ? 0 : _heard.Max(Math.Abs); } }

        /// <summary>Seconds until there was sound.</summary>
        public double WaitForSound(double limit)
        {
            var watch = Stopwatch.StartNew();
            while (Loudest < 1e-4)
            {
                if (watch.Elapsed.TotalSeconds > limit) return double.PositiveInfinity;
                Thread.Sleep(5);
            }
            return watch.Elapsed.TotalSeconds;
        }

        public double Decibels(double hertz)
        {
            float[] x;
            lock (_heard) x = [.. _heard];
            double re = 0, im = 0;
            for (var i = 0; i < x.Length; i++)
            {
                var hann = 1 - Math.Cos(2 * Math.PI * i / x.Length);
                var (sin, cos) = Math.SinCos(2 * Math.PI * hertz * i / 48000);
                (re, im) = (re + x[i] * hann * cos, im + x[i] * hann * sin);
            }
            return 20 * Math.Log10(2 * Math.Sqrt(re * re + im * im) / x.Length + 1e-9);
        }
    }
}

public class ProcessesTests
{
    [Fact]
    public void Finds_this_test_run_with_name_path_and_start()
    {
        using var self = Process.GetCurrentProcess();
        var entry = Assert.Single(Processes.All(), p => p.Id == self.Id);

        Assert.Equal(Path.GetFileName(Environment.ProcessPath), entry.File, ignoreCase: true);
        Assert.Equal(Environment.ProcessPath, Processes.Path(self.Id), ignoreCase: true);
        Assert.Equal(self.StartTime.ToFileTime(), Processes.Find(self.Id)!.StartTime);
        Assert.Null(Processes.AppId(self.Id));
    }

    [Fact]
    public void Ended_program_is_not_found() => Assert.Null(Processes.Find(int.MaxValue - 3));
}
