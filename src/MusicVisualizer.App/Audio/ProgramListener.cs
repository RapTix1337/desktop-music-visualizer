using System.Diagnostics;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Audio;

/// <summary>
/// Listens to one program by name. Looks every second which run of it is current and reconnects by itself,
/// so the program may start later or restart at any time. While nothing comes in, it passes on silence.
/// </summary>
internal sealed class ProgramListener : IDisposable
{
    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(1), Patience = TimeSpan.FromMilliseconds(20);
    private const double GapBeforeSilence = 0.1, DeadAfter = 2, RetryAfter = 10;
    private const float Audible = 1e-3f;

    private readonly SampleSink _sink;
    private readonly Func<int, ISoundCapture> _open;
    private readonly Thread _looking, _listening;
    private readonly ManualResetEvent _stop = new(false);
    private readonly AutoResetEvent _lookNow = new(false);
    private volatile string _program;
    private volatile Instance? _wanted;
    private volatile Finding _found;
    private volatile bool _reopen;
    private long _heard, _reopened;

    public ProgramListener(string program, SampleSink sink, Func<int, ISoundCapture>? open = null)
    {
        (_program, _found, _sink, _open) = (program, new(program, null), sink, open ?? (id => new ProcessLoopbackCapture(id)));
        _looking = Run(Look, "Program lookup");
        _listening = Run(Listen, "Sound capture");
    }

    /// <summary>File name such as "Spotify.exe". May change at any time.</summary>
    public string Program
    {
        get => _program;
        set { _program = value; _lookNow.Set(); }
    }

    /// <summary>The run being listened to, or null while the program is not running.</summary>
    public Instance? Current => _wanted;

    /// <summary>The same together with its program. Right after another one was chosen, both are still those of the old one.</summary>
    public (string File, Instance? Run) Found => (_found.File, _found.Run);

    public void Dispose()
    {
        _stop.Set();
        _looking.Join();
        _listening.Join();
        _stop.Dispose();
        _lookNow.Dispose();
    }

    private void Look()
    {
        do
        {
            try { LookOnce(); }
            catch (Exception e) { Debug.WriteLine(e); } // an odd moment in Windows must not end the program; the next look is a second away
        }
        while (WaitHandle.WaitAny([_stop, _lookNow], LookInterval) != 0);
    }

    private void LookOnce()
    {
        var file = _program;
        var all = Processes.All();
        var running = ProcessTree.Roots(all, file).Select(Processes.Find).OfType<Instance>().ToList();
        // which run has sound only matters if there are several; the levels only if nothing has been heard for a while
        var quiet = Seconds(ref _heard) > DeadAfter;
        var sessions = running.Count > 1 || (quiet && running.Count > 0)
            ? AudioSessions.Active().Select(s => (Root: ProcessTree.RootOf(all, s.ProcessId), s.Peak)).ToList() : [];
        _wanted = TargetChoice.Pick(running, _wanted, sessions.Select(s => s.Root).ToHashSet());
        _found = new(file, _wanted);

        // Windows says the program is audible but nothing arrives: the capture has died, for example in standby
        if (!quiet || Seconds(ref _reopened) < RetryAfter || !sessions.Any(s => s.Root == _wanted?.Id && s.Peak > Audible)) return;
        Volatile.Write(ref _reopened, Stopwatch.GetTimestamp());
        _reopen = true;
    }

    private void Listen()
    {
        ISoundCapture? capture = null;
        Instance? connected = null;
        var silence = new float[SpectrumAnalyzer.SampleRate / 10];
        long lastSound = Stopwatch.GetTimestamp(), lastPass = lastSound;
        while (!_stop.WaitOne(capture is null ? Patience : TimeSpan.Zero))
        {
            try
            {
                if (_wanted != connected || _reopen)
                {
                    _reopen = false;
                    capture?.Dispose();
                    capture = null;
                    connected = _wanted;
                    if (connected is not null) capture = _open(connected.Id);
                }
                if (capture?.Read(Patience, Hear) > 0) lastSound = Stopwatch.GetTimestamp();
            }
            catch (Exception e)
            {
                // the program ended just now or the audio service restarted: try again shortly
                Debug.WriteLine(e);
                capture?.Dispose();
                (capture, connected) = (null, null);
                if (_stop.WaitOne(200)) break;
            }
            var now = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(lastSound, now).TotalSeconds > GapBeforeSilence)
                _sink(silence.AsSpan(0, Math.Min(silence.Length, (int)(Stopwatch.GetElapsedTime(lastPass, now).TotalSeconds * SpectrumAnalyzer.SampleRate))));
            lastPass = now;
        }
        capture?.Dispose();
    }

    private void Hear(ReadOnlySpan<float> mono)
    {
        if (mono.ContainsAnyExcept(0)) Volatile.Write(ref _heard, Stopwatch.GetTimestamp());
        _sink(mono);
    }

    private static double Seconds(ref long since) => Volatile.Read(ref since) is var at and > 0 ? Stopwatch.GetElapsedTime(at).TotalSeconds : double.PositiveInfinity;

    private static Thread Run(ThreadStart work, string name)
    {
        var thread = new Thread(work) { IsBackground = true, Name = name };
        thread.Start();
        return thread;
    }

    private sealed record Finding(string File, Instance? Run);
}
