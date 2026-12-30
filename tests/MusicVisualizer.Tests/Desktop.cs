using System.Diagnostics;
using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Point = System.Windows.Point;
using MusicVisualizer.App;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using Velopack.Locators;
using Velopack.Sources;

namespace MusicVisualizer.Tests;

/// <summary>What the tests that show windows have in common. They run one after the other, because they share the screen.</summary>
internal static class Desktop
{
    /// <summary>For menus in tests that are not about this switch. It never finds or changes what really starts with Windows.</summary>
    public static readonly Autostart NoAutostart = new("NotInstalled.exe", @"Software\MusicVisualizer-Test-None");

    /// <summary>For menus in tests that are not about updates. Nothing is installed here, so it never goes online.</summary>
    public static readonly Updates NoUpdates = new(_ => new SimpleWebSource("https://localhost/none"), VelopackLocator.CreateDefaultForPlatform(), TimeSpan.MaxValue, TimeSpan.MaxValue);

    public static ScreenInfo MainScreen() => Screens.All().Single(s => s.Main);

    /// <summary>The bottom quarter of the main screen, above the taskbar.</summary>
    public static Area FullWidth()
    {
        var work = MainScreen().Work;
        return new(work.X, work.Bottom - work.Height / 4, work.Width, work.Height / 4);
    }

    /// <summary>Runs a test on a thread that can show windows.</summary>
    public static void Run(Action test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            SetThreadDpiAwarenessContext(-4);
            try { test(); }
            catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    public static void Pump(double seconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    public static double SecondsUntil(Func<bool> condition, double step = 0.05)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed.TotalSeconds > 10) return double.PositiveInfinity;
            Pump(step);
        }
        return watch.Elapsed.TotalSeconds;
    }

    public static IntPtr Handle(Window window) => new System.Windows.Interop.WindowInteropHelper(window).Handle;

    public static Area Bounds(Window window) => Bounds(Handle(window));

    public static Area Bounds(IntPtr window)
    {
        GetWindowRect(window, out var r);
        return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    /// <summary>What there is to see of the menu, with the margin for its shadow. The rest of its window is transparent.</summary>
    public static Area Sheets(MenuWindow menu)
    {
        var panels = new[] { menu.MenuPanel, menu.EditorPanel, menu.SettingsPanel }.Where(p => p.IsVisible).Select(p => On(p, margin: 12)).ToList();
        return panels.Aggregate((a, b) => a.Union(b));
    }

    /// <summary>Where a part of a window is on the screen.</summary>
    public static Area On(FrameworkElement part, double margin = 0)
    {
        Point from = part.PointToScreen(new(-margin, -margin)), to = part.PointToScreen(new(part.ActualWidth + margin, part.ActualHeight + margin));
        int x = (int)Math.Round(from.X), y = (int)Math.Round(from.Y);
        return new(x, y, (int)Math.Round(to.X) - x, (int)Math.Round(to.Y) - y);
    }

    /// <summary>The surroundings of a picture, for a backdrop.</summary>
    public static Area Around(Area area, int distance) => new(area.X - distance, area.Y - distance, area.Width + 2 * distance, area.Height + 2 * distance);

    /// <summary>
    /// The place closest to the middle of the screen that has so much room in every direction. Programs that are always in front,
    /// such as a task manager, would otherwise be in the way of the mouse.
    /// </summary>
    public static (int X, int Y) FreePlace(ScreenInfo screen, int distance)
    {
        const int step = 20, wholeWindow = 2, styles = -20, alwaysInFront = 0x8;
        var (work, middle, y) = (screen.Work, screen.Work.X + screen.Work.Width / 2, screen.Work.Y + screen.Work.Height / 2);
        var taken = new List<int>();
        for (var x = work.X; x < work.Right; x += step)
            for (var down = -distance; down < distance; down += step)
                if ((GetWindowLong(GetAncestor(WindowFromPoint(new(x, y + down)), wholeWindow), styles) & alwaysInFront) != 0) taken.Add(x);
        var free = Enumerable.Range(work.X + distance, work.Width - 2 * distance).Where(x => taken.All(t => Math.Abs(t - x) > distance + step)).ToList();
        if (free.Count == 0) throw new InvalidOperationException($"Programs that are always in front leave no room on the screen at {screen.Area}. Please move them aside and start the test again.");
        return (free.MinBy(x => Math.Abs(x - middle)), y);
    }

    public static bool Contains(this Area outer, Area inner) => inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;

    /// <summary>The windows of all visualizers of a process, or of this one.</summary>
    public static List<IntPtr> Overlays(int? process = null)
    {
        var found = new List<IntPtr>();
        for (var w = FindWindowExW(0, 0, null, "Pocket Visualizer"); w != 0; w = FindWindowExW(0, w, null, "Pocket Visualizer"))
            if (GetWindowThreadProcessId(w, out var id) != 0 && id == (process ?? Environment.ProcessId) && (GetWindowLong(w, -20) & 0x20) != 0) found.Add(w);
        return found;
    }

    /// <summary>All windows, the one in front of the others first.</summary>
    public static List<IntPtr> TopToBottom()
    {
        var found = new List<IntPtr>();
        EnumWindows((window, _) => { found.Add(window); return true; }, 0);
        return found;
    }

    public static Bitmap Screenshot(Area area)
    {
        var picture = new Bitmap(area.Width, area.Height);
        using var g = System.Drawing.Graphics.FromImage(picture);
        g.CopyFromScreen(area.X, area.Y, 0, 0, picture.Size);
        return picture;
    }

    public static void Save(Window window, string file)
    {
        var target = new RenderTargetBitmap((int)window.ActualWidth * 2, (int)window.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
        target.Render((Visual)window.Content);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(target) } };
        using var stream = File.Create(Path.Combine(Pictures(), file));
        png.Save(stream);
    }

    /// <summary>The first part of that kind inside a window or control.</summary>
    public static T? Find<T>(DependencyObject parent, Func<T, bool>? wanted = null) where T : DependencyObject
    {
        if (parent is T hit && wanted?.Invoke(hit) != false) return hit;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            if (Find(VisualTreeHelper.GetChild(parent, i), wanted) is { } found) return found;
        return null;
    }

    /// <summary>Presses a button or tile without the mouse.</summary>
    public static void Click(System.Windows.Controls.Primitives.ButtonBase button) =>
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>The folder for pictures for the eye.</summary>
    public static string Pictures()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "MusicVisualizer.slnx"))) folder = folder.Parent!;
        return folder.CreateSubdirectory("measurements").FullName;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    private delegate bool WindowFound(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowFound found, IntPtr data);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string? type, string title);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr w, IntPtr l);
}

/// <summary>
/// A plain window under the picture, so that no test picture shows anything of the user. It has its own thread,
/// because within one thread clicks fall through more easily than to other programs.
/// </summary>
internal sealed class Backdrop : IDisposable
{
    public static readonly System.Drawing.Color Colour = System.Drawing.Color.FromArgb(24, 28, 40);

    private readonly Plain _form;
    private readonly Thread _thread;
    private volatile int _clicks;

    /// <summary>Shows it below the picture, but above everything else.</summary>
    public static Backdrop Show(Area area, System.Drawing.Color? colour = null)
    {
        var backdrop = new Backdrop(area, colour ?? Colour);
        foreach (var overlay in Desktop.Overlays()) Desktop.SetWindowPos(overlay, -1, 0, 0, 0, 0, 0x13);
        return backdrop;
    }

    private Backdrop(Area area, System.Drawing.Color colour)
    {
        using var shown = new ManualResetEvent(false);
        Plain? form = null;
        _thread = new Thread(() =>
        {
            SetThreadDpiAwarenessContext(-4);
            form = new Plain(area, colour);
            form.Shown += (_, _) => shown.Set();
            form.MouseDown += (_, _) => _clicks++;
            System.Windows.Forms.Application.Run(form);
        });
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        shown.WaitOne();
        _form = form!;
        Handle = form!.Invoke(() => form.Handle);
    }

    public IntPtr Handle { get; }

    /// <summary>How often a mouse button was pressed on it.</summary>
    public int Clicks => _clicks;

    public void Dispose()
    {
        _form.Invoke(_form.Close);
        _thread.Join();
    }

    private sealed class Plain : Form
    {
        public Plain(Area area, System.Drawing.Color colour)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = new(area.X, area.Y, area.Width, area.Height);
            (BackColor, ShowInTaskbar) = (colour, false);
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x8 | 0x80; return p; } }
    }

    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
}
