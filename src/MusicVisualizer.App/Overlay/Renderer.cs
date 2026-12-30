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
    private const double PaletteFade = 0.6, SongFade = 0.25, SecondsWithoutCard = 60;
    private const int TriesBeforeSoftware = 10;
    private const float BackdropCorners = 14, BackdropOpacity = 0.66f;
    private static readonly Rgb Backdrop = new(0x1a, 0x10, 0x1f), Shade = new(0x12, 0x08, 0x1a), White = new(255, 255, 255);
    private const int Hide = 0, ShowWithoutFocus = 4;

    private readonly IntPtr _window;
    private readonly SpectrumAnalyzer _analyzer;
    private readonly FrameLog? _log;
    private readonly SongStage _stage = new();
    private readonly FramePace _pace;
    private readonly Thread _thread;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Lock _gate = new();
    private readonly float[] _shownLevels = new float[Bars.Count], _sample = new float[Bars.Count];
    private Surface _surface;
    private StyleName _style;
    private Palette _palette = Palette.Ember;
    private bool _atOnce;
    private SongPicture? _song, _drawnSong;
    private SongPosition? _position;
    private (float Opacity, bool WithSong) _look = (1, true);
    private int _failures;
    private volatile bool _enabled, _pinned, _stopping, _showing;
    private volatile Song? _shownSong;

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

    /// <summary>The song whose infos are on screen right now, even if they are still fading.</summary>
    public Song? ShownSong => _showing ? _shownSong : null;

    public void SoundArrived()
    {
        if (_enabled && !_showing) _wake.Set();
    }

    public void Resize(Surface surface) { lock (_gate) _surface = surface; }

    public void Show(StyleName style) { lock (_gate) _style = style; }

    /// <summary>Fades over to other colours.</summary>
    /// <param name="atOnce">Without fading, for colours that follow the mouse. A fade that starts anew with every change would never get anywhere.</param>
    public void Show(Palette palette, bool atOnce = false) { lock (_gate) (_palette, _atOnce) = (palette, atOnce); }

    /// <summary>Makes the picture transparent.</summary>
    /// <param name="withSong">Everything as a whole, which costs nothing. Otherwise the style alone, without the infos about the song.</param>
    public void Show(float opacity, bool withSong) { lock (_gate) _look = (opacity, withSong); }

    /// <param name="song">What to write about the song, or null for nothing.</param>
    public void Show(SongPicture? song) { lock (_gate) _song = song; }

    /// <summary>Where the song is. Only used if there is a line for it.</summary>
    public void Show(SongPosition? position) { lock (_gate) _position = position; }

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
        double styleAlone = double.NaN; // 0: the window is transparent, 1: only the style; not known yet
        var windowOpacity = float.NaN;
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
                (faded, brushesValid, styleAlone) = (1, false, double.NaN);
                _stage.ComeBack();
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
            SongPicture? song;
            SongPosition? position;
            (float Opacity, bool WithSong) look;
            lock (_gate)
            {
                (surface, wantedStyle, wanted, atOnce, song, position, look) = (_surface, _style, _palette, _atOnce, _song, _position, _look);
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

            // Windows changes the window at once, but shows what is drawn one or two pictures later. If one took over
            // from the other in one go, the picture would flash up in between, so they do it bit by bit.
            var wantedAlone = look.WithSong ? 0 : 1;
            styleAlone = double.IsNaN(styleAlone) ? wantedAlone : Math.Clamp(wantedAlone, styleAlone - seconds / SongFade, styleAlone + seconds / SongFade);
            float ofStyle = (float)Math.Pow(look.Opacity, styleAlone), ofWindow = (float)Math.Pow(look.Opacity, 1 - styleAlone); // together always the same

            graphics.Begin(opacity);
            var picture = surface.Picture;
            float width = (float)(picture.Width / surface.Scale), height = (float)(picture.Height / surface.Scale);
            float left = (float)(picture.X / surface.Scale), top = (float)(picture.Y / surface.Scale);
            var full = new Box(0, 0, width, height);
            var space = song?.SpaceIn(width, height);
            if (_stage.Update(space is null ? null : song!.Cue, song?.Info.OnlyOnChange == true, full, space?.Bars ?? full, seconds)) _drawnSong = space is null ? null : song;
            // after a change of style there is still the text for the old one for a moment
            var infos = _drawnSong?.Request.Ring == (styleName == StyleName.Ring) ? _drawnSong.SpaceIn(width, height) : null;
            if (_stage.Opacity == 0) infos = null;
            if (infos is not null && _drawnSong!.Info.Backdrop)
            {
                graphics.StartAt(0, 0);
                graphics.FillRoundedRectangle(new Box(0, 0, (float)(surface.Width / surface.Scale), (float)(surface.Height / surface.Scale)), BackdropCorners, Backdrop, BackdropOpacity * _stage.Opacity);
            }
            graphics.StartAt(left + _stage.Bars.X, top + _stage.Bars.Y);
            if (ofStyle < 1) graphics.BeginGroup(ofStyle);
            style.Draw(graphics, levels, _stage.Bars.Width, _stage.Bars.Height, seconds);
            if (ofStyle < 1) graphics.EndGroup();
            graphics.StartAt(left, top);
            if (infos is not null) Draw(graphics, _drawnSong!, infos, position, levels, _stage.Opacity);
            graphics.End(_pace.Interval);
            if (ofWindow != windowOpacity) OverlayWindow.SetOpacity(_window, windowOpacity = ofWindow);
            _shownSong = infos is null ? null : _drawnSong!.Cue.Song;
            if (!_showing) ShowWindowAsync(_window, ShowWithoutFocus);
            _showing = true;
            if (!graphics.Software) _failures = 0;
            _log?.Frame(surface);
        }
    }

    /// <summary>Draws the infos, everything but the backdrop.</summary>
    internal static void Draw(Graphics graphics, SongPicture song, SongSpace space, SongPosition? position, ReadOnlySpan<float> levels, float opacity)
    {
        if (song.Cover is { } cover && space.Cover is not null) // somebody may be making the picture smaller
        {
            var place = space.CoverAt(levels);
            if (space.Ring) graphics.Draw(cover, place, opacity);
            else graphics.Draw(cover, place.X, place.Y, opacity);
        }
        graphics.Draw(song.Text, space.Text.X - SongPicture.Margin, space.Text.Y - SongPicture.Margin, opacity);
        if (space.Progress is not { } line || position is not { } at) return;
        graphics.FillRoundedRectangle(new Box(line.X - 1, line.Y - 1, line.Width + 2, line.Height + 2), line.Height / 2 + 1, Shade, 0.55f * opacity);
        graphics.FillRoundedRectangle(line, line.Height / 2, White, 0.35f * opacity);
        var done = line with { Width = Math.Max(line.Height, line.Width * (float)at.ShareAt(DateTimeOffset.Now)) };
        graphics.FillRoundedRectangle(done, line.Height / 2, song.Request.Colour, opacity);
    }

    private void KeepPace(double seconds)
    {
        var before = _pace.Interval;
        _pace.Shown(seconds);
        if (_pace.Interval != before) _log?.Note($"every {_pace.Interval}. picture instead of every {before}.");
    }

    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
}
