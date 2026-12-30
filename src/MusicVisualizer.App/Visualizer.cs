using MusicVisualizer.App.Audio;
using MusicVisualizer.App.Covers;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;

namespace MusicVisualizer.App;

/// <summary>Connects sound, colours and picture, and keeps the settings. Belongs to the thread of the user interface.</summary>
internal sealed class Visualizer : IDisposable
{
    private const float Quietest = 3e-5f; // about -90 dB: worth waking up for
    private const double BackdropMargin = 10;

    private readonly string _settingsFile;
    private readonly Func<IReadOnlyList<ScreenInfo>> _findScreens;
    private readonly SpectrumAnalyzer _analyzer = new();
    private readonly OverlayWindow _window = new();
    private readonly Renderer _renderer;
    private readonly ProgramListener _listener;
    private readonly CoverWatcher _covers;
    private readonly SongPainter _painter;
    private readonly GlobalHotkey _hotkey = new();
    private readonly Lock _colours = new(); // covers and songs arrive on another thread
    private Palette _cover = Palette.Ember;
    private Palette? _draft;
    private Playing? _playing;
    private bool _sample, _pinned;
    private int _round;
    private IReadOnlyList<ScreenInfo> _screens = [];
    private ScreenInfo _screen = new("", new(0, 0, 1920, 1080), new(0, 0, 1920, 1080), 1, 60, true); // until there is a real one

    public Visualizer(string settingsFile, FrameLog? log = null, Func<IReadOnlyList<ScreenInfo>>? findScreens = null)
    {
        _settingsFile = settingsFile;
        _findScreens = findScreens ?? Screens.All;
        FirstStart = !File.Exists(settingsFile);
        Settings = Settings.Load(settingsFile);
        _analyzer.Sensitivity = Settings.Sensitivity;
        if (FirstStart) Save();
        Place();
        _renderer = new(_window.Handle, Surface, _analyzer, Settings.Visible, Settings.Style, _screens.Select(s => s.RefreshRate).DefaultIfEmpty(60).Max(), log);
        _painter = new(_renderer.Show);
        ShowTransparency();
        ShowColours();
        // Windows also says so while the picture is on its way to a screen with another scaling
        _window.ScreensChanged += () => { if (!_findScreens().SequenceEqual(_screens)) Place(raise: true); };
        _listener = new(Settings.Program, Hear);
        _covers = new(() => _listener.Found, CoverChanged, SongChanged);
        _hotkey.Pressed += () => HotkeyPressed?.Invoke();
        TryHotkey();
    }

    public Settings Settings { get; private set; }

    /// <summary>Whether there were no settings yet.</summary>
    public bool FirstStart { get; }

    /// <summary>Whether something is on screen right now.</summary>
    public bool Showing => _renderer.Showing;

    /// <summary>The song whose infos are on screen right now.</summary>
    public Song? ShownSong => _renderer.ShownSong;

    /// <summary>Where the picture is, in pixels.</summary>
    public Area Picture { get; private set; }

    /// <summary>Where the picture would be with the other of the two sizes: as a ring, or in any other style if it is a ring.</summary>
    public Area OtherPicture =>
        Placement.Place(_screen, Settings.SizeOf(Settings.Style == StyleName.Ring ? StyleName.Bars : StyleName.Ring), Settings.Spot);

    /// <summary>The screen the picture is on.</summary>
    public ScreenInfo Screen => _screen;

    /// <summary>The colours of the cover, or what stands in for them.</summary>
    public Palette Cover { get { lock (_colours) return _cover; } }

    /// <summary>The colours of the picture.</summary>
    public Palette Colours { get { lock (_colours) return _draft ?? Settings.PaletteWith(_cover); } }

    /// <summary>See <see cref="SpectrumAnalyzer.UsedSensitivity"/>.</summary>
    public int Sensitivity => _analyzer.UsedSensitivity;

    /// <summary>
    /// Raised whenever the picture may have changed its place or size. True if it had to, because there are other screens now;
    /// then it is also in front of all other windows again.
    /// </summary>
    public event Action<bool>? Placed;

    /// <summary>Raised when the user presses the hotkey, whatever program is in front.</summary>
    public event Action? HotkeyPressed;

    /// <summary>False if there is a hotkey but another program had it first.</summary>
    public bool HotkeyWorks => _hotkey.Current == Settings.Hotkey;

    public IReadOnlyList<ScreenInfo> FindScreens() => _findScreens();

    /// <summary>The levels in the picture right now, or false if nothing is on screen.</summary>
    public bool CopyLevels(Span<float> levels) => _renderer.CopyLevels(levels);

    public void Listen(string program)
    {
        if (program == Settings.Program) return;
        _listener.Program = program;
        Change(Settings with { Program = program });
        lock (_colours)
        {
            _playing = null;
            ShowSong();
        }
    }

    public void Show(bool visible)
    {
        _renderer.Enabled = visible;
        Change(Settings with { Visible = visible });
    }

    /// <summary>Hides what is to be seen right now or shows it again, even if it is only there because of <see cref="Pin"/>.</summary>
    public void Toggle()
    {
        var show = !Settings.Visible && !_renderer.Pinned;
        _renderer.Pinned = show && _pinned;
        Show(show);
    }

    /// <summary>Takes another hotkey, or none.</summary>
    /// <returns>False if another program already has it; then nothing changes.</returns>
    public bool SetHotkey(Hotkey? hotkey)
    {
        if (!_hotkey.Use(hotkey)) return false;
        Change(Settings with { Hotkey = hotkey });
        return true;
    }

    /// <summary>Tries again to get the hotkey, because the program that had it may be gone.</summary>
    public void TryHotkey() => _hotkey.Use(Settings.Hotkey);

    /// <summary>Only remembers it, see <see cref="Updates"/>.</summary>
    public void UpdateAutomatically(bool automatic) => Change(Settings with { AutomaticUpdates = automatic });

    public void Use(StyleName style)
    {
        Change(Settings with { Style = style });
        if (_sample) _round++; // whoever tries styles in the settings wants to see the infos in each
        Place();
        _renderer.Show(style);
    }

    /// <summary>What to show about the song. Shows it at once, even if it has been seen long enough.</summary>
    public void Use(SongInfo info)
    {
        Change(Settings with { Song = info });
        _round++;
        ShowTransparency();
        Put(Picture, _screen, raise: false); // the backdrop needs a margin
    }

    /// <summary>Shows the picture as long as the settings are open, with an invented song if there is none.</summary>
    public void Preview(bool on)
    {
        _sample = on;
        if (on) _round++; // to see what it is like, even if the song has been seen long enough
        Pin(on);
        ShowSong();
    }

    public void Use(ColourName colours)
    {
        Change(Settings with { Colours = colours, ChosenTheme = null });
        ShowColours();
    }

    public void Use(Theme theme)
    {
        Change(Settings with { ChosenTheme = theme.Name });
        ShowColours();
    }

    /// <summary>Adds a theme, or puts it in the place of another one, and uses it.</summary>
    public void Keep(Theme theme, string? instead)
    {
        Change(Settings.WithTheme(theme, instead));
        ShowColours();
    }

    public void Forget(Theme theme)
    {
        Change(Settings.WithoutTheme(theme.Name));
        ShowColours();
    }

    /// <summary>Shows colours that are still being mixed and remembers nothing of them. Null returns to the chosen ones.</summary>
    public void Try(Palette? draft)
    {
        lock (_colours) _draft = draft;
        ShowColours();
    }

    /// <param name="sensitivity">Null to adapt to any volume.</param>
    /// <param name="save">False while the user is still pulling, because the file would be written dozens of times.</param>
    public void Adjust(int? sensitivity, bool save = true)
    {
        _analyzer.Sensitivity = sensitivity;
        Settings = Settings with { Sensitivity = sensitivity };
        if (save) Save();
    }

    /// <param name="percent">See <see cref="Settings.Transparency"/>.</param>
    /// <param name="save">False while the user is still pulling, as with <see cref="Adjust"/>.</param>
    public void Fade(int percent, bool save = true)
    {
        Settings = Settings with { Transparency = percent };
        ShowTransparency();
        if (save) Save();
    }

    /// <param name="too">Whether the infos about the song become transparent together with the rest.</param>
    public void FadeSong(bool too)
    {
        Change(Settings with { TransparentSong = too });
        ShowTransparency();
    }

    /// <summary>Shows the picture even while it is hidden or nothing plays, so that it can be moved.</summary>
    public void Pin(bool pinned) => _renderer.Pinned = _pinned = pinned;

    /// <summary>Puts the picture there for the moment; <see cref="KeepPlace"/> remembers it.</summary>
    public void MoveTo(Area picture, ScreenInfo screen) => Put(picture, screen, raise: false);

    public void KeepPlace(bool withSize)
    {
        var settings = Settings with { Spot = Placement.SpotOf(Picture, _screen) };
        Change(withSize ? settings.WithSize(settings.Style, Placement.SizeOf(Picture, _screen)) : settings);
    }

    public void ResetPlace()
    {
        Change(Settings with { Spot = null, Size = null, RingSize = null });
        Place();
    }

    public void Dispose()
    {
        _hotkey.Dispose();
        _covers.Dispose();
        _listener.Dispose();
        _painter.Dispose();
        _renderer.Dispose();
        _window.Dispose();
    }

    private Surface Surface
    {
        get
        {
            var area = _window.Area;
            return new(area.Width, area.Height, _screen.Scale, Picture with { X = Picture.X - area.X, Y = Picture.Y - area.Y });
        }
    }

    /// <summary>
    /// Puts the picture where the settings want it. While its screen is missing that is a place on the main screen,
    /// but the settings keep the wanted one, so it returns together with the screen.
    /// </summary>
    /// <param name="raise">In front of all other windows again, because a program that fills the screen may just have started.</param>
    private void Place(bool raise = false)
    {
        _screens = _findScreens();
        // for a moment there may be no screen at all, for example while the graphics driver is updated
        var screen = Placement.ScreenFor(_screens, Settings.Spot?.Screen) ?? _screen;
        Put(Placement.Place(screen, Settings.SizeOf(Settings.Style), Settings.Spot), screen, raise);
    }

    private void Put(Area picture, ScreenInfo screen, bool raise)
    {
        lock (_colours) (_screen, Picture) = (screen, picture);
        var margin = Settings.Song is { Backdrop: true, Layout: not SongLayout.Off };
        _window.MoveTo(margin ? Placement.WithMargin(picture, screen, BackdropMargin) : picture, raise);
        _renderer?.Resize(Surface); // not there yet at the start
        ShowSong();
        Placed?.Invoke(raise);
    }

    private void ShowTransparency()
    {
        var opacity = 1 - Settings.Transparency / 100f;
        var whole = Settings.TransparentSong || Settings.Song.Layout == SongLayout.Off;
        (_window.Opacity, _renderer.StyleOpacity) = whole ? (opacity, 1f) : (1f, opacity);
    }

    private void CoverChanged(Palette? cover)
    {
        lock (_colours)
        {
            _cover = cover ?? Palette.Ember;
            ShowColours();
        }
    }

    private void SongChanged(Playing playing)
    {
        lock (_colours)
        {
            if (playing.Program != Settings.Program) return; // still about the program before
            _playing = playing;
            ShowSong();
        }
    }

    private void ShowColours()
    {
        lock (_colours)
        {
            _renderer.Show(Colours, atOnce: _draft is not null);
            ShowSong();
        }
    }

    /// <summary>Has to be called whenever something changes that the infos depend on.</summary>
    private void ShowSong()
    {
        if (_painter is null) return; // not there yet at the start
        lock (_colours)
        {
            var info = Settings.Song;
            var song = _playing?.Song ?? (_sample ? Song.Sample : null);
            var position = song == Song.Sample ? new SongPosition(70, 200, false, 1, default) : _playing?.Position;
            _renderer.Show(position);
            _painter.Paint(song is null || info.Layout == SongLayout.Off ? null : new(new(song, info.Layout, _round), info, _playing?.Cover, position is not null,
                Colours.Text, Settings.Style == StyleName.Ring, (float)(Picture.Width / _screen.Scale), (float)(Picture.Height / _screen.Scale), _screen.Scale));
        }
    }

    private void Hear(ReadOnlySpan<float> mono)
    {
        _analyzer.Add(mono);
        if (mono.ContainsAnyExceptInRange(-Quietest, Quietest)) _renderer.SoundArrived();
    }

    private void Change(Settings settings)
    {
        Settings = settings;
        Save();
    }

    private void Save()
    {
        try { Settings.Save(_settingsFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // works on, just forgets it at the next start
    }
}
