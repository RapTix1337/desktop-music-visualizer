using System.Diagnostics;

namespace MusicVisualizer.App.Audio;

/// <param name="Peak">Current level from 0 to 1.</param>
internal readonly record struct AudioSession(int ProcessId, float Peak);

internal static class AudioSessions
{
    private const int Render = 0, ActiveDevice = 1, AllContexts = 23, ActiveSession = 1;

    /// <summary>Everything that has a sound stream running, on every output device.</summary>
    public static IReadOnlyList<AudioSession> Active()
    {
        var found = new List<AudioSession>();
        try
        {
            ((IMMDeviceEnumerator)new MMDeviceEnumerator()).EnumAudioEndpoints(Render, ActiveDevice, out var devices);
            devices.GetCount(out var count);
            for (var i = 0; i < count; i++)
            {
                devices.Item(i, out var device);
                try { Collect(device, found); }
                catch (Exception e) { Debug.WriteLine(e); } // the device was unplugged in this moment
            }
        }
        catch (Exception e) { Debug.WriteLine(e); } // no audio service: nothing plays
        return found;
    }

    private static void Collect(IMMDevice device, List<AudioSession> found)
    {
        device.Activate(typeof(IAudioSessionManager2).GUID, AllContexts, IntPtr.Zero, out var manager);
        ((IAudioSessionManager2)manager).GetSessionEnumerator(out var sessions);
        sessions.GetCount(out var count);
        for (var i = 0; i < count; i++)
        {
            sessions.GetSession(i, out var session);
            var control = (IAudioSessionControl2)session;
            control.GetState(out var state);
            if (state != ActiveSession || control.GetProcessId(out var processId) < 0 || processId == 0) continue;
            ((IAudioMeterInformation)session).GetPeakValue(out var peak);
            found.Add(new(processId, peak));
        }
    }
}
