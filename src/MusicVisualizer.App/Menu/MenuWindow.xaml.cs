using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MusicVisualizer.App.Audio;
using MusicVisualizer.Core;
using Theme = MusicVisualizer.Core.Theme;

namespace MusicVisualizer.App.Menu;

/// <summary>
/// The menu next to the clock. Shows what makes sound right now and closes when the user clicks elsewhere,
/// but not while colours are being mixed. To its left there is room for one more panel: the settings or the colour picker.
/// </summary>
internal sealed partial class MenuWindow : Window
{
    private static readonly TimeSpan LevelInterval = TimeSpan.FromMilliseconds(60);
    private const int LookupEvery = 15; // what others change, slowly: the list of processes, and in the task manager what starts with Windows
    private const double LongestList = 360, ShortestList = 100;
    private const string TileGroup = "Colours";

    private readonly Visualizer _visualizer;
    private readonly MoveFrame _frame;
    private readonly IAutostart _autostart;
    private readonly Updates _updates;
    private readonly Dictionary<StyleName, (RadioButton Tile, StylePreview Preview)> _styles = [];
    private readonly Dictionary<ColourName, RadioButton> _colours = [];
    private readonly Dictionary<SongLayout, RadioButton> _layouts = [];
    private readonly float[] _levels = new float[Bars.Count];
    private readonly ObservableCollection<ProgramRow> _rows = [];
    private readonly List<string> _seen = [];
    private readonly HashSet<Key> _arrived = []; // the held keys that were pressed here
    private readonly DispatcherTimer _timer;
    private IReadOnlyList<ProcessEntry> _processes = [];
    private IReadOnlyList<Theme>? _themes; // those there are tiles for
    private Palette? _cover;
    private Theme? _edited; // null for a new one
    private bool _editing, _showing, _choosing; // the last one: waits for the keys of a new hotkey
    private Hotkey? _pressed; // what the held keys would be
    private string? _refusal;
    private int _ticks;
    private long _closed, _updated;

    public MenuWindow(Visualizer visualizer, MoveFrame frame, IAutostart autostart, Updates updates)
    {
        InitializeComponent();
        (_visualizer, _frame, _autostart, _updates) = (visualizer, frame, autostart, updates);
        VersionText.Text = $"Version {typeof(MenuWindow).Assembly.GetName().Version!.ToString(3)}";
        if (!updates.Possible) UpdatesSwitch.Visibility = Visibility.Collapsed;
        Programs.ItemsSource = _rows;
        foreach (var style in Enum.GetValues<StyleName>())
        {
            var preview = new StylePreview(style);
            _styles[style] = (AddTile(StyleTiles, "Style", style.ToString(), preview, 42, new(4, 5, 4, style is StyleName.Mirror or StyleName.Ring ? 5 : 0), () => visualizer.Use(style)), preview);
        }
        foreach (var colours in Enum.GetValues<ColourName>())
        {
            _colours[colours] = AddTile(ColourTiles, TileGroup, Palette.NameOf(colours), Fill(Palette.Fixed(colours)), 26, default, () => visualizer.Use(colours));
        }
        foreach (var layout in Enum.GetValues<SongLayout>())
        {
            _layouts[layout] = AddTile(LayoutTiles, "Song info", layout.ToString(), new LayoutPreview(layout), 42, default, () => Choose(visualizer.Settings.Song with { Layout = layout }));
        }
        Editor.Mixed += Try;
        Editor.Saved += () => StopEditing(() => _visualizer.Keep(Editor.Draft, _edited?.Name));
        Editor.Deleted += () => StopEditing(() => _visualizer.Forget(_edited!));
        Editor.Cancelled += () => StopEditing();
        SensitivitySlider.Maximum = SpectrumAnalyzer.HighestSensitivity;
        SensitivitySlider.Released += () => { if (_visualizer.Settings.Sensitivity is { } chosen) _visualizer.Adjust(chosen); };
        TransparencySlider.Maximum = Settings.MostTransparency;
        TransparencySlider.Released += () => _visualizer.Fade(_visualizer.Settings.Transparency);
        _timer = new DispatcherTimer(LevelInterval, DispatcherPriority.Background, (_, _) => Update(), Dispatcher) { IsEnabled = false };
        Deactivated += (_, _) => { if (!_editing) Dismiss(); }; // for example to play another song; what has been mixed must not be lost
        SizeChanged += (_, _) => Place(); // grows when another program starts to play
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        PreviewKeyDown += (_, e) =>
        {
            if (_choosing) PressForHotkey(e);
            if (e.Handled || e.Key != Key.Escape || e.IsRepeat) return; // holding it must not close one thing after the other
            if (_editing) StopEditing();
            else if (SettingsPanel.IsVisible) ShowSettings(false);
            else Dismiss();
        };
        PreviewKeyUp += (_, e) => { if (_choosing) ReleaseForHotkey(e); };
        PreviewMouseDown += (_, _) => { if (!HotkeyButton.IsMouseOver) StopChoosing(); };
        visualizer.HotkeyPressed += () =>
        {
            if (_choosing) StopChoosing(); // the user wants the one there is
            else
            {
                visualizer.Toggle();
                _frame.Stop();
            }
        };
        visualizer.Placed += otherScreens => { if (otherScreens && IsVisible) Dispatcher.BeginInvoke(Place); };
        Closing += (_, e) => { e.Cancel = true; Dismiss(); }; // Alt+F4; a window that has really been closed cannot be shown again
    }

    /// <summary>The licences of everything that is shipped, next to the program file.</summary>
    internal static string Notices { get; } = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");

    /// <summary>Opens above the clock, or closes if it is open.</summary>
    public void Toggle()
    {
        if (_editing)
        {
            Activate();
            return;
        }
        if (IsVisible)
        {
            Dismiss();
            return;
        }
        // the click on the tray icon has already closed the open menu
        if (Stopwatch.GetElapsedTime(_closed).TotalMilliseconds < 250) return;
        _seen.Clear();
        _ticks = 0;
        _visualizer.TryHotkey();
        Update();
        Show();
        UpdateLayout();
        Place();
        ChosenColours?.BringIntoView(); // the user's own ones may be further down in their list
        Activate();
        _timer.Start();
    }

    internal void Update()
    {
        if (_ticks++ % LookupEvery == 0)
        {
            _processes = Processes.All();
            AutostartSwitch.IsChecked = _autostart.On;
        }
        var chosen = _visualizer.Settings.Program;
        var programs = AudiblePrograms.List(_processes, AudioSessions.Active().Select(s => (s.ProcessId, s.Peak)), chosen, _seen, Environment.ProcessId);
        VisibleButton.Content = _visualizer.Settings.Visible ? "Hide" : "Show";
        MoveButton.IsChecked = _frame.IsVisible;
        UpdatesSwitch.IsChecked = _visualizer.Settings.AutomaticUpdates;
        UpdateVersion.Text = _updates.Waiting;
        UpdateButton.Visibility = _updates.Waiting is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateTiles();
        UpdateSong();
        UpdateSensitivity();
        UpdateTransparency();
        UpdateHotkey();
        for (var i = 0; i < programs.Count; i++)
        {
            var at = _rows.Select((row, index) => (row, index)).FirstOrDefault(x => x.row.File.Equals(programs[i].File, StringComparison.OrdinalIgnoreCase), (null!, -1)).index;
            if (at < 0) _rows.Insert(i, new ProgramRow(programs[i].File));
            else if (at != i) _rows.Move(at, i);
            _rows[i].Update(programs[i], chosen);
        }
        while (_rows.Count > programs.Count) _rows.RemoveAt(programs.Count);
    }

    private static RadioButton AddTile(Panel tiles, string group, string name, UIElement picture, double height, Thickness padding, Action chosen)
    {
        var tile = new RadioButton { GroupName = group, Content = picture, MinHeight = height, Padding = padding };
        tile.SetResourceReference(StyleProperty, "Tile");
        AutomationProperties.SetName(tile, name);
        Grid.SetColumn(tile, tiles.Children.Count);
        tile.Click += (_, _) => chosen();
        tiles.Children.Add(tile);
        return tile;
    }

    private void UpdateTiles()
    {
        var settings = _visualizer.Settings;
        foreach (var (style, (tile, _)) in _styles) tile.IsChecked = style == settings.Style;
        if (_themes != settings.Themes) ShowThemes(settings.Themes);
        var theme = _editing ? _edited : settings.Theme(settings.ChosenTheme);
        for (var i = 0; i < settings.Themes.Count; i++) ((RadioButton)ThemeTiles.Children[i]).IsChecked = settings.Themes[i] == theme;
        NewTile.IsChecked = _editing && theme is null;
        foreach (var (colours, tile) in _colours) tile.IsChecked = !_editing && theme is null && colours == settings.Colours;
        EditButton.Visibility = !_editing && theme is not null ? Visibility.Visible : Visibility.Hidden;

        var cover = _visualizer.Cover;
        if (cover != _cover) ((Border)_colours[ColourName.AlbumCover].Content).Background = StylePreview.Run(_cover = cover);

        var now = Stopwatch.GetTimestamp();
        var seconds = _updated == 0 ? 0 : Math.Min(0.25, Stopwatch.GetElapsedTime(_updated, now).TotalSeconds);
        _updated = now;
        // without music the styles would all look like a flat line
        if (!_visualizer.CopyLevels(_levels) || _levels.Max() < 0.02f) SampleLevels.Fill(_levels, now / (double)Stopwatch.Frequency % 3600);
        var shown = _visualizer.Colours;
        foreach (var (_, preview) in _styles.Values) preview.Update(_levels, shown, seconds);
    }

    private RadioButton NewTile => (RadioButton)ThemeTiles.Children[^1];

    private RadioButton? ChosenColours => _colours.Values.Concat(ThemeTiles.Children.Cast<RadioButton>()).FirstOrDefault(t => t.IsChecked == true);

    private static Border Fill(Palette? palette) => new() { CornerRadius = new(6), Background = palette is null ? null : StylePreview.Run(palette) };

    private void ShowThemes(IReadOnlyList<Theme> themes)
    {
        _themes = themes;
        ThemeTiles.Children.Clear();
        foreach (var theme in themes) AddTile(ThemeTiles, TileGroup, theme.Name, Fill(theme.Palette), 26, default, () => _visualizer.Use(theme)).ToolTip = theme.Name;
        var plus = new TextBlock { Text = "+", FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, -3, 0, 0) };
        AddTile(ThemeTiles, TileGroup, "New", plus, 26, default, () => Edit(null));
    }

    private void UpdateSong()
    {
        var info = _visualizer.Settings.Song;
        foreach (var (layout, tile) in _layouts) tile.IsChecked = layout == info.Layout;
        (AlbumSwitch.IsChecked, ProgressSwitch.IsChecked, BackdropSwitch.IsChecked, ChangeSwitch.IsChecked) = (info.Album, info.Progress, info.Backdrop, info.OnlyOnChange);
        SongSwitches.IsEnabled = info.Layout != SongLayout.Off;
    }

    private void Choose(SongInfo info)
    {
        _visualizer.Use(info);
        UpdateSong();
        UpdateTransparency();
    }

    private void UpdateSensitivity()
    {
        var automatic = _visualizer.Settings.Sensitivity is null;
        _showing = true;
        if (!SensitivitySlider.Pulling) SensitivitySlider.Value = _visualizer.Sensitivity;
        _showing = false;
        AutomaticSwitch.IsChecked = automatic;
        SensitivityRow.Opacity = automatic ? 0.6 : 1;
        SensitivityValue.Text = $"{SensitivitySlider.Value:0}";
    }

    private void UpdateTransparency()
    {
        var settings = _visualizer.Settings;
        _showing = true;
        if (!TransparencySlider.Pulling) TransparencySlider.Value = settings.Transparency;
        _showing = false;
        TransparencyValue.Text = $"{settings.Transparency} %";
        FadeSongSwitch.IsChecked = settings.TransparentSong;
        FadeSongSwitch.IsEnabled = settings.Song.Layout != SongLayout.Off;
    }

    private void UpdateHotkey()
    {
        var hotkey = _visualizer.Settings.Hotkey;
        HotkeyButton.Content = _choosing ? _pressed?.ToString() ?? "Press keys…" : hotkey?.ToString() ?? "Set hotkey";
        ForgetHotkeyButton.Visibility = hotkey is null || _choosing ? Visibility.Collapsed : Visibility.Visible;
        var problem = _choosing ? _refusal : _visualizer.HotkeyWorks ? null : TakenHint($"{hotkey}");
        HotkeyHint.SetResourceReference(TextBlock.ForegroundProperty, problem is null ? "Dim" : "Ink");
        HotkeyHint.Text = problem ?? (_choosing ? "F1 to F24 work alone, letters and digits with Ctrl+Alt. Esc cancels."
            : "Works in every program, so the others no longer get these keys.");
    }

    private static string TakenHint(string hotkey) => $"{hotkey} is already used by Windows or another program.";

    private void StopChoosing()
    {
        if (!_choosing) return;
        (_choosing, _pressed, _refusal) = (false, null, null);
        _arrived.Clear();
        UpdateHotkey();
    }

    /// <summary>Shows the keys. They are only taken when they are let go, or holding them would already count as pressing the hotkey.</summary>
    private void PressForHotkey(KeyEventArgs e)
    {
        e.Handled = true;
        if (e.IsRepeat) return;
        var key = KeyOf(e);
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift) return;
        if (key == Key.Escape)
        {
            StopChoosing();
            return;
        }
        _arrived.Add(key);
        var hotkey = HotkeyWith(key);
        _refusal = hotkey.Fault switch
        {
            _ when Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin) => "The Windows key belongs to Windows.",
            HotkeyFault.UnusableKey => "This key cannot be a hotkey.",
            HotkeyFault.Reserved => "F12 belongs to Windows.",
            HotkeyFault.NeedsCtrlAlt => $"{hotkey} is needed in other programs. Try it with Ctrl+Alt.",
            _ => GlobalHotkey.TypedBy(hotkey) is { } typed ? $"{hotkey} types {typed} on this keyboard." : null,
        };
        _pressed = _refusal is null ? hotkey : null;
        UpdateHotkey();
    }

    private void ReleaseForHotkey(KeyEventArgs e)
    {
        e.Handled = true; // Alt alone would open a menu that is not there
        var key = KeyOf(e);
        var number = KeyInterop.VirtualKeyFromKey(key);
        if (!_arrived.Remove(key))
        {
            // Let go here but not pressed here: Windows has given the press to the program that has these keys as its hotkey.
            // Which others were held with it is not known, because they may have been let go first.
            if (new Hotkey(true, true, false, number).Fault is not null) return;
            (_pressed, _refusal) = (null, TakenHint("This hotkey"));
        }
        else if (_pressed?.Key != number) return;
        else if (_visualizer.SetHotkey(_pressed))
        {
            StopChoosing();
            return;
        }
        else (_pressed, _refusal) = (null, TakenHint($"{_pressed}"));
        UpdateHotkey();
    }

    private static Hotkey HotkeyWith(Key key)
    {
        var held = Keyboard.Modifiers;
        return new(held.HasFlag(ModifierKeys.Control), held.HasFlag(ModifierKeys.Alt), held.HasFlag(ModifierKeys.Shift), KeyInterop.VirtualKeyFromKey(key));
    }

    /// <summary>The key itself, whatever Windows would like to do with it.</summary>
    private static Key KeyOf(KeyEventArgs e) => e.Key switch
    {
        Key.System => e.SystemKey,
        Key.ImeProcessed => e.ImeProcessedKey,
        Key.DeadCharProcessed => e.DeadCharProcessedKey,
        _ => e.Key,
    };

    /// <summary>Opens the colour picker for a theme, or for a new one that begins with the colours of the picture.</summary>
    private void Edit(Theme? theme)
    {
        if (_editing) return;
        ShowSettings(false);
        _frame.Stop();
        var themes = _visualizer.Settings.Themes;
        var name = theme?.Name ?? Enumerable.Range(1, themes.Count + 1).Select(i => $"Theme {i}").First(n => themes.All(t => !Theme.SameName(t.Name, n)));
        Editor.Open(name, theme?.Colours ?? _visualizer.Colours.Stops, existing: theme is not null);
        (_editing, _edited) = (true, theme);
        Try();
        _visualizer.Pin(true); // there is something to see even without music
        ShowEditor();
        Editor.NameBox.Focus();
    }

    private void Try()
    {
        if (!_editing) return;
        var draft = Editor.Draft.Palette;
        _visualizer.Try(draft);
        if (_edited is not null) ((Border)((RadioButton)ThemeTiles.Children[_themes!.ToList().IndexOf(_edited)]).Content).Background = StylePreview.Run(draft);
    }

    /// <param name="decide">What becomes of the mixed colours. Without it they are gone.</param>
    private void StopEditing(Action? decide = null)
    {
        if (!_editing) return;
        decide?.Invoke();
        (_editing, _edited, _themes) = (false, null, null); // the tile may still show what was mixed
        if (Editor.IsMouseCaptureWithin) Mouse.Capture(null); // Esc in the middle of a pull
        _visualizer.Try(null);
        _visualizer.Pin(false);
        ShowEditor();
        ChosenColours?.Focus(); // so that Esc still works
    }

    private void ShowEditor()
    {
        EditorPanel.Visibility = _editing ? Visibility.Visible : Visibility.Collapsed;
        ColourTiles.IsEnabled = ThemeTiles.IsEnabled = MoveButton.IsEnabled = VisibleButton.IsEnabled = SettingsButton.IsEnabled = UpdateButton.IsEnabled = !_editing;
        Update();
        UpdateLayout();
        Place();
    }

    private void ShowSettings(bool open)
    {
        SettingsButton.IsChecked = open;
        if (open == SettingsPanel.IsVisible) return;
        if (open) _frame.Stop();
        else if (SettingsPanel.IsKeyboardFocusWithin) SettingsButton.Focus(); // so that Esc still works
        StopChoosing();
        SettingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _visualizer.Preview(open);
        UpdateLayout();
        Place();
    }

    /// <summary>What is open to the left of the menu.</summary>
    private Border? SidePanel => _editing ? EditorPanel : SettingsPanel.IsVisible ? SettingsPanel : null;

    private void Place()
    {
        // in pixels, because the units of WPF change with the scaling of the screen
        if (PresentationSource.FromVisual(this) is not HwndSource source || Placement.ScreenFor(_visualizer.FindScreens(), null) is not { } screen) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        // the list of programs gets shorter first; if that is not enough, everything scrolls
        var room = screen.Work.Height / dpi.DpiScaleY - (MenuPanel.ActualHeight - MenuScroll.ActualHeight) - MenuPanel.Margin.Top - MenuPanel.Margin.Bottom;
        MenuScroll.MaxHeight = EditorScroll.MaxHeight = SettingsScroll.MaxHeight = room;
        ProgramList.MaxHeight = Math.Clamp(room - (Everything.ActualHeight - ProgramList.ActualHeight), ShortestList, LongestList);
        var shown = MenuPanel.ActualWidth + MenuPanel.Margin.Left + MenuPanel.Margin.Right + (SidePanel is { } side ? side.ActualWidth + side.Margin.Left : 0);
        int width = (int)Math.Ceiling(shown * dpi.DpiScaleX), height = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        var area = _visualizer.Settings.Visible || _frame.IsVisible || SidePanel is not null
            ? Placement.BesideClock(screen.Work, width, height, _visualizer.Picture, _visualizer.OtherPicture)
            : Placement.BesideClock(screen.Work, width, height);
        // the free part of the window, on the left, does not count
        SetWindowPos(source.Handle, 0, area.Right - (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), area.Y, 0, 0, 0x15); // keep size and order, do not activate
    }

    private void Dismiss()
    {
        if (!IsVisible) return;
        StopEditing();
        ShowSettings(false);
        _timer.Stop();
        _closed = Stopwatch.GetTimestamp();
        Hide();
    }

    private void ProgramClicked(object sender, RoutedEventArgs e)
    {
        _visualizer.Listen(((ProgramRow)((FrameworkElement)sender).DataContext).File);
        Update();
    }

    private void EditClicked(object sender, RoutedEventArgs e) => Edit(_visualizer.Settings.Theme(_visualizer.Settings.ChosenTheme));

    private void AutomaticClicked(object sender, RoutedEventArgs e)
    {
        _visualizer.Adjust(AutomaticSwitch.IsChecked == true ? null : _visualizer.Sensitivity);
        UpdateSensitivity();
    }

    private void SensitivityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_showing || _visualizer is null) return; // the latter while the window is being built
        _visualizer.Adjust((int)Math.Round(e.NewValue), save: !SensitivitySlider.Pulling);
        UpdateSensitivity();
    }

    private void MoveClicked(object sender, RoutedEventArgs e)
    {
        ShowSettings(false); // before the frame, because both keep the picture on the screen
        // the frame first: it may only take the keyboard while this program has it
        if (_frame.IsVisible) _frame.Stop();
        else _frame.Start();
        Dismiss();
    }

    private void VisibleClicked(object sender, RoutedEventArgs e)
    {
        _frame.Stop();
        _visualizer.Show(!_visualizer.Settings.Visible);
        Dismiss();
    }

    private void SettingsClicked(object sender, RoutedEventArgs e) => ShowSettings(!SettingsPanel.IsVisible);

    private void CloseClicked(object sender, RoutedEventArgs e) => ShowSettings(false);

    private void SongClicked(object sender, RoutedEventArgs e) => Choose(_visualizer.Settings.Song with
    {
        Album = AlbumSwitch.IsChecked == true,
        Progress = ProgressSwitch.IsChecked == true,
        Backdrop = BackdropSwitch.IsChecked == true,
        OnlyOnChange = ChangeSwitch.IsChecked == true,
    });

    private void TransparencyChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_showing || _visualizer is null) return; // the latter while the window is being built
        _visualizer.Fade((int)Math.Round(e.NewValue), save: !TransparencySlider.Pulling);
        UpdateTransparency();
    }

    private void FadeSongClicked(object sender, RoutedEventArgs e) => _visualizer.FadeSong(FadeSongSwitch.IsChecked == true);

    private void HotkeyClicked(object sender, RoutedEventArgs e)
    {
        if (_choosing)
        {
            StopChoosing();
            return;
        }
        HotkeyButton.Focus(); // the keys have to arrive here
        _choosing = true;
        UpdateHotkey();
    }

    private void HotkeyLostFocus(object sender, KeyboardFocusChangedEventArgs e) => StopChoosing();

    private void ForgetHotkeyClicked(object sender, RoutedEventArgs e)
    {
        _visualizer.SetHotkey(null);
        HotkeyButton.Focus(); // so that Esc still works
        UpdateHotkey();
    }

    private void AutostartClicked(object sender, RoutedEventArgs e)
    {
        _autostart.Set(AutostartSwitch.IsChecked == true);
        AutostartSwitch.IsChecked = _autostart.On; // Windows may have refused
    }

    private void UpdatesClicked(object sender, RoutedEventArgs e)
    {
        _visualizer.UpdateAutomatically(UpdatesSwitch.IsChecked == true);
        _updates.Automatic = _visualizer.Settings.AutomaticUpdates;
    }

    private void UpdateClicked(object sender, RoutedEventArgs e)
    {
        if (_updates.Install()) System.Windows.Application.Current.Shutdown();
    }

    private void ExitClicked(object sender, RoutedEventArgs e) => System.Windows.Application.Current.Shutdown();

    private void LicencesClicked(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(Notices) { UseShellExecute = true }); }
        catch (Win32Exception) { } // the file is gone, or no program is set for text files
    }

    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
