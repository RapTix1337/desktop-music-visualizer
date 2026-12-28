using System.Diagnostics;
using System.Runtime.InteropServices;
using MusicVisualizer.Core;
using SharpGen.Runtime;

namespace MusicVisualizer.App.Overlay;

/// <summary>
/// Draws on its own thread as long as there is something to see. In silence it hides the window
/// and sleeps until <see cref="SoundArrived"/>; the listening itself goes on elsewhere.
/// </summary>
internal sealed class Renderer : IDisposable
{
    private const double PaletteFade = 0.6, SecondsWithoutCard = 60;
    private const int TriesBeforeSoftware = 10;
    private const int Hide = 0, ShowWithoutFocus = 4;

    private readonly IntPtr _window;
    private readonly SpectrumAnalyzer _analyzer;
    private readonly FrameLog? _log;
    private readonly FramePace _pace;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Lock _gate = new();
    private readonly float[] _shownLevels = new float[Bars.Count], _sample = new float[Bars.Count];
    private Surface _surface;
    private StyleName _style;
    private Palette _palette = Palette.Ember;
    private bool _atOnce;
    private int _failures;
    private volatile bool _enabled, _pinned, _stopping, _showing;

    /// <param name="refreshRate">Of the fastest screen; only a first guess, see <see cref="FramePace"/>.</param>
    public Renderer(IntPtr window, Surface surface, SpectrumAnalyzer analyzer, bool enabled, StyleName style = default, double refreshRate = 60, FrameLog? log = null)
    {
        (_window, _surface, _analyzer, _enabled, _style, _pace, _log) = (window, surface, analyzer, enabled, style, new(refreshRate), log);
        _thread = new Thread(Run) { IsBackground = true, Name = "Drawing", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>Whether the picture may be shown at all.</summary>
    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; _wake.Set(); }
    }

    /// <summary>Shows the picture even if it is not enabled, and lets it move even in silence.</summary>
    public bool Pinned
    {
        get => _pinned;
        set { _pinned = value; _wake.Set(); }
    }

    /// <summary>Whether something is on screen right now.</summary>
    public bool Showing => _showing;

    public void SoundArrived()
    {
        if (_enabled && !_showing) _wake.Set();
    }

    public void Resize(Surface surface) { lock (_gate) _surface = surface; }

    public void Show(StyleName style) { lock (_gate) _style = style; }

    /// <summary>Fades over to other colours.</summary>
    /// <param name="atOnce">Without fading, for colours that follow the mouse. A fade that starts anew with every change would never get anywhere.</param>
    public void Show(Palette palette, bool atOnce = false) { lock (_gate) (_palette, _atOnce) = (palette, atOnce); }

    /// <summary>The levels in the picture right now, or false if nothing is on screen.</summary>
    public bool CopyLevels(Span<float> levels)
    {
        if (!_showing) return false;
        lock (_gate) _shownLevels.CopyTo(levels);
        return true;
    }

    public void Dispose()
    {
        _stopping = true;
        _wake.Set();
        _thread.Join();
        _wake.Dispose();
    }

    private void Run()
    {
        Graphics? graphics = null;
        while (!_stopping)
        {
            try { Draw(ref graphics); }
            catch (SharpGenException e)
            {
                // the graphics card was reset, its driver updated or the screen reconnected: start afresh
                Debug.WriteLine(e);
                graphics?.Dispose();
                graphics = null;
                _failures++;
                Thread.Sleep(300);
            }
        }
        graphics?.Dispose();
    }

    private void Draw(ref Graphics? graphics)
    {
        StyleName styleName;
        Palette from, to, current;
        lock (_gate)
        {
            styleName = _style;
            from = to = current = _palette;
        }
        var style = Styles.Create(styleName);
        var presence = new Presence();
        double faded = 1;
        var brushesValid = false;
        long start = Stopwatch.GetTimestamp(), last = start, created = start;

        while (!_stopping)
        {
            var waited = _showing && graphics is not null;
            if (waited) graphics!.WaitForFrame();
            var now = Stopwatch.GetTimestamp();
            var seconds = Stopwatch.GetElapsedTime(last, now).TotalSeconds;
            last = now;
            if (waited) KeepPace(seconds);

            var levels = _analyzer.Update(seconds);
            var pinned = _pinned;
            if (_enabled) presence.Update(_analyzer.Audible, seconds);
            else presence = new();
            var opacity = pinned ? 1 : presence.Opacity;
            if (opacity == 0)
            {
                if (_showing) ShowWindowAsync(_window, Hide);
                _showing = false;
                _wake.WaitOne();
                last = Stopwatch.GetTimestamp(); // the pause does not count, otherwise the picture would jump in
                lock (_gate) from = to = current = _palette; // nobody has seen the old colours for a while, so there is nothing to fade from
                (faded, brushesValid) = (1, false);
                continue;
            }
            if (pinned && !_analyzer.Audible)
            {
                SampleLevels.Fill(_sample, Stopwatch.GetElapsedTime(start, now).TotalSeconds);
                levels = _sample;
            }

            Surface surface;
            StyleName wantedStyle;
            Palette wanted;
            bool atOnce;
            lock (_gate)
            {
                (surface, wantedStyle, wanted, atOnce) = (_surface, _style, _palette, _atOnce);
                levels.CopyTo(_shownLevels);
            }
            if (graphics is { Software: true } && Stopwatch.GetElapsedTime(created, now).TotalSeconds > SecondsWithoutCard)
            {
                graphics.Dispose();
                graphics = null;
            }
            if (graphics is null)
            {
                graphics = new(_window, surface, _failures >= TriesBeforeSoftware);
                created = now;
                brushesValid = false;
            }
            else if (graphics.Surface != surface) graphics.Resize(surface);
            if (wantedStyle != styleName)
            {
                (styleName, style) = (wantedStyle, Styles.Create(wantedStyle));
                _log?.Note($"style {styleName}");
            }
            if (wanted != to)
            {
                (from, to, faded) = (current, wanted, atOnce ? 1 : 0);
                brushesValid = false;
                _log?.Note($"palette {to.At(0)} {to.At(0.5)} {to.At(1)}");
            }
            if (faded < 1 || !brushesValid)
            {
                faded = Math.Min(1, faded + seconds / PaletteFade);
                current = Palette.Blend(from, to, faded);
                graphics.Use(current);
                brushesValid = true;
            }

            graphics.Begin(opacity);
            style.Draw(graphics, levels, (float)(surface.Width / surface.Scale), (float)(surface.Height / surface.Scale), seconds);
            graphics.End(_pace.Interval);
            if (!_showing) ShowWindowAsync(_window, ShowWithoutFocus);
            _showing = true;
            if (!graphics.Software) _failures = 0;
            _log?.Frame(surface);
        }
    }

    private void KeepPace(double seconds)
    {
        var before = _pace.Interval;
        _pace.Shown(seconds);
        if (_pace.Interval != before) _log?.Note($"every {_pace.Interval}. picture instead of every {before}.");
    }

    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
}
