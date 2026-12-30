using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using MusicVisualizer.App.Menu;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using Velopack;

namespace MusicVisualizer.App;

internal static class Program
{
    /// <summary>
    /// Without arguments: the visualizer. For checks: <c>--settings file</c> uses other settings,
    /// <c>--measure seconds file</c> writes smoothness and load to a file and quits,
    /// <c>--updates place seconds</c> looks for updates in a folder or at an address, and that often.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        var restarted = false;
        VelopackApp.Build() // must come first, because the installer also starts this program, and then this ends it
            .SetAutoApplyOnStartup(false) // the user may have switched it off, see below
            .OnRestarted(_ => restarted = true)
            .OnBeforeUninstallFastCallback(_ => new Autostart(Environment.ProcessPath!).Forget())
            .Run();

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MusicVisualizer");
        var settings = Path.GetFullPath(Option(args, "--settings", 1)?[0] ?? Path.Combine(folder, "settings.json"));
        AppDomain.CurrentDomain.UnhandledException += (_, e) => WriteError(folder, e.ExceptionObject);

        using var single = new Mutex(true, "MusicVisualizer-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(settings.ToUpperInvariant()))), out var first);
        if (!first) return 0; // already running

        using var updates = Option(args, "--updates", 2) is [var place, var pause]
            ? Updates.Find(place, TimeSpan.FromSeconds(double.Parse(pause, CultureInfo.InvariantCulture)))
            : Updates.Find();
        // Not right after an attempt: if that has failed, it would go round in circles.
        if (!restarted && Settings.Load(settings).AutomaticUpdates && updates.Install()) return 0;

        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var log = Option(args, "--measure", 2) is [var seconds, var file]
            ? new FrameLog(double.Parse(seconds, CultureInfo.InvariantCulture), file, () => application.Dispatcher.BeginInvoke(() => application.Shutdown()))
            : null;

        using var visualizer = new Visualizer(settings, log);
        IAutostart autostart = StoreAutostart.Packaged ? new StoreAutostart(new StartTask()) : new Autostart(Environment.ProcessPath!);
        var menu = new MenuWindow(visualizer, new MoveFrame(visualizer), autostart, updates);
        updates.Automatic = visualizer.Settings.AutomaticUpdates;
        using var tray = new TrayIcon(menu.Toggle);
        if (visualizer.FirstStart && log is null) application.Dispatcher.BeginInvoke(menu.Toggle); // shows where to choose the program
        return application.Run();
    }

    private static string[]? Option(string[] args, string name, int values)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + values < args.Length ? args[(at + 1)..(at + 1 + values)] : null;
    }

    private static void WriteError(string folder, object error)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "error.txt"), $"{DateTime.Now:s}\n{error}\n");
        }
        catch (IOException) { }
    }
}
