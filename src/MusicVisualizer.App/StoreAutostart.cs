using System.Diagnostics;
using System.Runtime.InteropServices;
using MusicVisualizer.Core;
using Windows.ApplicationModel;

namespace MusicVisualizer.App;

/// <summary>
/// The start with Windows for the version from the Microsoft Store. There, what <see cref="Autostart"/> writes would only
/// be seen by the program itself, so Windows has to be asked. Its answers take a moment, and nobody waits for them.
/// </summary>
internal sealed class StoreAutostart : IAutostart
{
    private const int NoPackage = 15700;

    private readonly IStartTask _windows;
    private volatile StoreStart _state;
    private volatile bool _on;
    private volatile int _asked;

    public StoreAutostart(IStartTask windows)
    {
        _windows = windows;
        Ask(null);
    }

    /// <summary>Whether this program runs from a package, as the version from the Microsoft Store does.</summary>
    public static bool Packaged
    {
        get
        {
            var length = 0;
            return GetCurrentPackageFullName(ref length, null) != NoPackage;
        }
    }

    /// <summary>What was true the last time. Looks again in the background, so that the next answer is a new one.</summary>
    public bool On
    {
        get
        {
            if (Work.IsCompleted) Ask(null);
            return _on;
        }
    }

    /// <summary>For tests: finished as soon as Windows has answered everything.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    public void Set(bool on)
    {
        if (_state.StepTo(on) is not StartStep.OpenSettings) _on = on;
        Ask(on);
    }

    private void Ask(bool? wanted)
    {
        var (before, number) = (Work, ++_asked);
        Work = Task.Run(async () =>
        {
            await before;
            var state = StoreStart.Off;
            try
            {
                state = await _windows.Look();
                var step = wanted is { } on ? state.StepTo(on) : StartStep.None;
                if (step is StartStep.SwitchOn) await _windows.SwitchOn();
                if (step is StartStep.SwitchOff) await _windows.SwitchOff();
                if (step is StartStep.OpenSettings) _windows.OpenSettings();
                if (step is not StartStep.None) state = await _windows.Look(); // it may have refused
            }
            catch (Exception e) { Debug.WriteLine(e); }
            if (number != _asked) return; // the user has clicked again
            (_state, _on) = (state, state.Starts());
        });
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetCurrentPackageFullName(ref int length, char[]? name);
}

/// <summary>What Windows offers for that. Tests have one of their own.</summary>
internal interface IStartTask
{
    Task<StoreStart> Look();
    Task SwitchOn();
    Task SwitchOff();
    void OpenSettings();
}

internal sealed class StartTask : IStartTask
{
    private const string Id = "Start"; // the same as in build/store/AppxManifest.xml

    public async Task<StoreStart> Look() => (StoreStart)(await StartupTask.GetAsync(Id)).State;

    public async Task SwitchOn() => await (await StartupTask.GetAsync(Id)).RequestEnableAsync();

    public async Task SwitchOff() => (await StartupTask.GetAsync(Id)).Disable();

    public void OpenSettings() => Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();
}
