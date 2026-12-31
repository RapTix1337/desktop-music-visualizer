using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MusicVisualizer.Core;

namespace MusicVisualizer.App;

/// <summary>
/// Says when the hotkey is pressed, whatever program is in front. Windows does the watching:
/// this program is told about these keys and never sees any others. Belongs to the thread of the user interface.
/// </summary>
internal sealed class GlobalHotkey : NativeWindow, IDisposable
{
    private const int Pressing = 0x312, OnlyForMessages = -3;
    private const uint WithAlt = 1, WithCtrl = 2, WithShift = 4, OnlyOnce = 0x4000;
    private int _number; // of the one in use; alternates, so that the next one can be tried while it still works

    public GlobalHotkey() => CreateHandle(new CreateParams { Parent = OnlyForMessages });

    /// <summary>Raised once each time, however long the keys are held.</summary>
    public event Action? Pressed;

    /// <summary>The one that works right now, or null.</summary>
    public Hotkey? Current { get; private set; }

    /// <summary>Takes another hotkey, or none.</summary>
    /// <returns>False if Windows or another program already has it; then the one before goes on working.</returns>
    public bool Use(Hotkey? hotkey)
    {
        if (hotkey == Current) return true;
        var next = 1 - _number;
        if (hotkey is not null)
        {
            var with = OnlyOnce | (hotkey.Ctrl ? WithCtrl : 0) | (hotkey.Alt ? WithAlt : 0) | (hotkey.Shift ? WithShift : 0);
            if (!RegisterHotKey(Handle, next, with, hotkey.Key)) return false;
        }
        if (Current is not null) UnregisterHotKey(Handle, _number);
        (_number, Current) = (next, hotkey);
        return true;
    }

    /// <summary>
    /// What these keys type on the current keyboard, or null. Ctrl and Alt together are the same as AltGr,
    /// so on a German keyboard Ctrl+Alt+E as a hotkey would take away the euro sign.
    /// </summary>
    public static string? TypedBy(Hotkey hotkey)
    {
        const int shift = 0x10, ctrl = 0x11, alt = 0x12, withoutTraces = 4;
        if (!hotkey.Ctrl || !hotkey.Alt || hotkey.Key is not ((>= '0' and <= '9') or (>= 'A' and <= 'Z'))) return null;
        var keys = new byte[256];
        keys[ctrl] = keys[alt] = 0x80;
        if (hotkey.Shift) keys[shift] = 0x80;
        var (typed, keyboard) = (new StringBuilder(8), GetKeyboardLayout(0));
        var length = ToUnicodeEx(hotkey.Key, MapVirtualKeyEx(hotkey.Key, 0, keyboard), keys, typed, typed.Capacity, withoutTraces, keyboard);
        if (length == 0 || typed.Length == 0 || char.IsControl(typed[0])) return null;
        return typed.ToString(0, Math.Clamp(length, 1, typed.Length)); // less than 0 for an accent that waits for its letter
    }

    public void Dispose()
    {
        Use(null);
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Pressing && Current is not null && m.WParam == _number) Pressed?.Invoke(); // else it was still on its way from the one before
        base.WndProc(ref m);
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int number, uint with, int key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr window, int number);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(int thread);
    [DllImport("user32.dll")] private static extern int MapVirtualKeyEx(int key, int kind, IntPtr keyboard);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ToUnicodeEx(int key, int scanCode, byte[] keys, StringBuilder typed, int size, int flags, IntPtr keyboard);
}
