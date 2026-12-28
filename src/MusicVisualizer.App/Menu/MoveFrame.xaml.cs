using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Menu;

/// <summary>
/// The frame around the picture for moving it and changing its size. It lies above the picture and takes the mouse and the keyboard,
/// the picture itself never does. So as soon as the frame is closed, clicks go through again.
/// </summary>
internal sealed partial class MoveFrame : Window
{
    private const double Margins = 64, Corner = 28, Square = 12, ToolsDistance = 18, ToolsHeight = 36;

    private readonly Visualizer _visualizer;
    private readonly (Border Corner, Grip Grip)[] _corners;
    private Drag? _drag;
    private Area _before;
    private bool _resizing;
    private IReadOnlyList<ScreenInfo> _screens = [];
    private Pixel _mouse;

    public MoveFrame(Visualizer visualizer)
    {
        InitializeComponent();
        _visualizer = visualizer;
        _corners = [(TopLeft, Grip.TopLeft), (TopRight, Grip.TopRight), (BottomLeft, Grip.BottomLeft), (BottomRight, Grip.BottomRight)];
        Inside.MouseLeftButtonDown += (_, _) => Take(Grip.Inside);
        foreach (var (corner, grip) in _corners) corner.MouseLeftButtonDown += (_, _) => Take(grip);
        MouseMove += (_, _) => Pull();
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        LostMouseCapture += (_, _) => LetGo();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Stop(); };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(() => Follow(raise: false)); // Windows has just suggested a size of its own
        Closing += (_, e) => { e.Cancel = true; Stop(); }; // Alt+F4; a window that has really been closed cannot be shown again
        visualizer.Placed += otherScreens =>
        {
            if (!IsVisible) return;
            if (otherScreens)
            {
                _drag = null; // the place it was pulled to may be gone, and the one it has now must not be remembered
                ReleaseMouseCapture();
            }
            Follow(raise: otherScreens);
        };
    }

    public void Start()
    {
        _visualizer.Pin(true);
        Follow(raise: true); // first the place, so that the frame does not flash up elsewhere
        Show();
        Follow(raise: true);
        Activate();
        Focus();
    }

    public void Stop()
    {
        if (!IsVisible) return;
        ReleaseMouseCapture();
        Hide();
        _visualizer.Pin(false);
    }

    private void Take(Grip grip)
    {
        if (!CaptureMouse()) return;
        GetCursorPos(out _mouse);
        _screens = _visualizer.FindScreens();
        _before = _visualizer.Picture;
        _resizing = grip != Grip.Inside;
        var settings = _visualizer.Settings;
        _drag = new(_before, settings.SizeOf(settings.Style), _visualizer.Screen, grip, _mouse.X, _mouse.Y);
    }

    private void Pull()
    {
        // the frame moves below the mouse, which causes further messages without any movement
        if (_drag is null || !GetCursorPos(out var mouse) || mouse == _mouse) return;
        _mouse = mouse;
        var (picture, screen) = _drag.To(mouse.X, mouse.Y, _screens);
        _visualizer.MoveTo(picture, screen);
    }

    private void LetGo()
    {
        if (_drag is null) return;
        Pull();
        _drag = null;
        if (_visualizer.Picture != _before) _visualizer.KeepPlace(_resizing);
    }

    /// <summary>Lays the frame around the picture.</summary>
    /// <param name="raise">Also in front of the picture, but then in front of the menu as well.</param>
    private void Follow(bool raise)
    {
        var (picture, screen) = (_visualizer.Picture, _visualizer.Screen);
        var work = screen.Work;
        var margin = (int)Math.Ceiling(Margins * screen.Scale);
        // not beyond the screen, because Windows cuts off windows that are bigger than all screens together
        var window = new Area(picture.X - margin, picture.Y - margin, picture.Width + 2 * margin, picture.Height + 2 * margin).Intersect(screen.Area);
        SetWindowPos(new WindowInteropHelper(this).EnsureHandle(), -1, window.X, window.Y, window.Width, window.Height, raise ? 0x10u : 0x14u);

        // from here on in units of WPF, measured from the corner of this window
        double X(double pixels) => (pixels - window.X) / screen.Scale;
        double Y(double pixels) => (pixels - window.Y) / screen.Scale;
        Put(Inside, X(picture.X), Y(picture.Y));
        (Inside.Width, Inside.Height) = (picture.Width / screen.Scale, picture.Height / screen.Scale);
        foreach (var (corner, grip) in _corners)
        {
            // beside the corner of the picture, but never beyond the screen or on the taskbar
            var x = grip is Grip.TopLeft or Grip.BottomLeft ? Math.Max(X(picture.X) - Square, X(work.X)) : Math.Min(X(picture.Right), X(work.Right) - Square);
            var y = grip is Grip.TopLeft or Grip.TopRight ? Math.Max(Y(picture.Y) - Square, Y(work.Y)) : Math.Min(Y(picture.Bottom), Y(work.Bottom) - Square);
            Put(corner, x - (Corner - Square) / 2, y - (Corner - Square) / 2);
        }

        Tools.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        const double needed = ToolsDistance + ToolsHeight;
        var above = Y(picture.Y) - Y(work.Y) >= needed;
        var below = Y(work.Bottom) - Y(picture.Bottom) >= needed;
        var right = X(picture.Right) - Tools.DesiredSize.Width - (above || below ? 0 : ToolsDistance); // inside with some distance on both sides
        Put(Tools, right >= X(work.X) ? right : X(picture.X), above ? Y(picture.Y) - needed : below ? Y(picture.Bottom) + ToolsDistance : Y(picture.Y) + ToolsDistance);

        static void Put(UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
        }
    }

    private void DoneClicked(object sender, RoutedEventArgs e) => Stop();

    private void ResetClicked(object sender, RoutedEventArgs e)
    {
        _visualizer.ResetPlace();
        Focus(); // so that Esc still works
    }

    [StructLayout(LayoutKind.Sequential)] private record struct Pixel(int X, int Y);

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pixel position);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
