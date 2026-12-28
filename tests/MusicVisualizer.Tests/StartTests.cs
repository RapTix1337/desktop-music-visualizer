using System.Diagnostics;
using System.Runtime.InteropServices;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>
/// What the program does at its start with a newer version that waits. The real program runs, in a folder that looks like an installation,
/// with a stand-in for the updater. There is nothing to be seen of it but its icon next to the clock.
/// </summary>
[Trait("Category", "Windows")]
public class StartTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mv-").FullName;

    public void Dispose()
    {
        for (var tries = 1; ; tries++)
        {
            try { Directory.Delete(_folder, true); return; }
            catch (Exception e) when (tries < 20 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); } // still ending
        }
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)] // the user has switched it off
    [InlineData(true, true, true, false)] // the updater has just tried, so it would go round in circles
    [InlineData(true, false, false, false)]
    public void What_waits_is_installed_first(bool automatic, bool waits, bool restarted, bool installs)
    {
        var program = Directory.CreateDirectory(Path.Combine(_folder, "current")).FullName;
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory).Where(f => Path.GetExtension(f) == ".dll" || Path.GetFileName(f).StartsWith("MusicVisualizer.")))
            File.Copy(file, Path.Combine(program, Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(program, "sq.version"), FakeGithub.Manifest("1.0.0"));
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), Path.Combine(_folder, "Update.exe")); // does nothing with what it is told
        var packages = Directory.CreateDirectory(Path.Combine(_folder, "packages")).FullName;
        if (waits) File.WriteAllBytes(Path.Combine(packages, FakeGithub.FileName("1.1.0")), FakeGithub.Package("1.1.0"));
        var settings = Path.Combine(_folder, "settings.json");
        new Settings { Program = "NotRunning.exe", Visible = false, AutomaticUpdates = automatic }.Save(settings);

        var start = new ProcessStartInfo(Path.Combine(program, "MusicVisualizer.exe"), ["--settings", settings, "--updates", _folder, "3600"]) { UseShellExecute = false };
        if (restarted) start.Environment["VELOPACK_RESTART"] = "true";
        using var process = Process.Start(start)!;
        try
        {
            var watch = Stopwatch.StartNew();
            while (!process.HasExited && Overlays(process.Id).Count == 0 && watch.Elapsed.TotalSeconds < 20) Thread.Sleep(50);
            Assert.Equal(installs, process.HasExited);
            if (installs) Assert.Equal(0, process.ExitCode);
            else Assert.Single(Overlays(process.Id));
        }
        finally
        {
            foreach (var window in Overlays(process.Id)) PostThreadMessageW(GetWindowThreadProcessId(window, out _), 0x12, 0, 0); // so that its icon goes as well
            if (!process.WaitForExit(5000)) process.Kill();
        }
    }

    [DllImport("user32.dll")] private static extern bool PostThreadMessageW(int thread, uint message, IntPtr w, IntPtr l);
}
