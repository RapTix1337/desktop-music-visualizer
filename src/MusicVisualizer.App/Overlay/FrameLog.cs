using System.Diagnostics;
using System.Text;

namespace MusicVisualizer.App.Overlay;

/// <summary>
/// Measures smoothness and load: <c>MusicVisualizer.exe --measure seconds file</c>.
/// Counts drawn pictures. As every drawing waits until the screen has taken the previous picture, these are the shown ones;
/// watching the pixels on the screen gave the same numbers. The frame statistics of DXGI lag behind and are of no use here.
/// </summary>
internal sealed class FrameLog(double seconds, string file, Action finished)
{
    private const double WarmUp = 2;
    private readonly List<double> _gaps = [];
    private readonly StringBuilder _notes = new();
    private long _first, _start, _last;
    private TimeSpan _processorTime;
    private bool _done;

    public void Note(string text)
    {
        lock (_notes) _notes.AppendLine($"{DateTime.Now:HH:mm:ss.fff} {text}");
    }

    public void Frame(Surface surface)
    {
        if (_done) return;
        var now = Stopwatch.GetTimestamp();
        if (_first == 0) _first = now;
        if (Stopwatch.GetElapsedTime(_first, now).TotalSeconds < WarmUp) return;
        if (_start == 0)
        {
            (_start, _processorTime) = (now, Environment.CpuUsage.TotalTime);
        }
        else
        {
            _gaps.Add(Stopwatch.GetElapsedTime(_last, now).TotalMilliseconds);
            var elapsed = Stopwatch.GetElapsedTime(_start, now).TotalSeconds;
            if (elapsed >= seconds) Finish(elapsed, surface);
        }
        _last = now;
    }

    private void Finish(double elapsed, Surface surface)
    {
        _done = true;
        var load = (Environment.CpuUsage.TotalTime - _processorTime).TotalSeconds / elapsed * 100;
        _gaps.Sort();
        using (var process = Process.GetCurrentProcess())
            Note(FormattableString.Invariant($"size={surface.Width}x{surface.Height} scale={surface.Scale * 100:F0}% seconds={elapsed:F1} pictures={_gaps.Count / elapsed:F1}/s gap99={_gaps[(int)(_gaps.Count * 0.99)]:F1}ms longest={_gaps[^1]:F1}ms cpu={load:F1}% memory={process.PrivateMemorySize64 >> 20}MB"));
        lock (_notes) File.WriteAllText(file, _notes.ToString());
        finished();
    }
}
