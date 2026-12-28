using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MusicVisualizer.Tests;

/// <summary>A stand-in for a music player. Tests that run at the same time need different file names.</summary>
internal sealed class Tone : IDisposable
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "tone");
    private readonly Process _process;

    public Tone(string file, double hertz, string more = "", int seconds = 20)
    {
        var path = Path.Combine(Folder, file);
        var original = Path.Combine(Folder, "ToneProbe.exe");
        if (path != original) File.Copy(original, path, overwrite: true);
        _process = Process.Start(new ProcessStartInfo(path, $"{hertz} {seconds} {more}") { UseShellExecute = false })!;
    }

    public void Freeze() => NtSuspendProcess(_process.Handle);

    public void Dispose()
    {
        _process.Kill();
        _process.WaitForExit();
        _process.Dispose();
    }

    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr process);
}
