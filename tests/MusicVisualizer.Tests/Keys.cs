using System.Runtime.InteropServices;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>
/// The real keyboard, as Windows only knows hotkeys from there. Keys that mean something are only pressed while a window
/// of the test has the keyboard; the others are F13 to F24, which no usual keyboard has, so no program does anything with them.
/// </summary>
internal static class Keys
{
    public const int Escape = 0x1B, Windows = 0x5B, Shift = 0x10, Ctrl = 0x11, Alt = 0x12, F12 = 0x7B, F13 = 0x7C, F24 = 0x87;

    /// <summary>Presses them one after the other and lets go, the last one first.</summary>
    /// <param name="window">The one that has to have the keyboard, or 0 if it does not matter.</param>
    /// <param name="repeats">How often Windows repeats the last key while it is held.</param>
    /// <param name="firstOneFirst">Lets go in the order in which they were pressed.</param>
    public static void Press(IntPtr window, int[] keys, int repeats = 0, Action? whileHeld = null, bool firstOneFirst = false)
    {
        if (window == 0 && keys.Any(k => k is not (Shift or Ctrl or Alt or (>= F13 and <= F24)))) throw new ArgumentException("These keys mean something in other programs.");
        var held = new List<int>();
        try
        {
            foreach (var key in keys)
            {
                if (window != 0 && GetForegroundWindow() != window) throw new InvalidOperationException("The keyboard belongs to another window, so nothing was pressed. Please leave the computer alone and start the test again.");
                Send(key, up: false);
                held.Add(key);
                Pump(0.03);
            }
            for (var i = 0; i < repeats; i++)
            {
                Send(keys[^1], up: false);
                Pump(0.03);
            }
            whileHeld?.Invoke();
        }
        finally
        {
            if (!firstOneFirst) held.Reverse();
            foreach (var key in held)
            {
                Send(key, up: true);
                Pump(0.03);
            }
        }
    }

    private static void Send(int key, bool up)
    {
        const uint extended = 1, letGo = 2; // without the first one these are the same keys among the digits on the right, which do not go with Shift
        keybd_event((byte)key, 0, (key is >= 0x21 and <= 0x28 or 0x2D ? extended : 0) | (up ? letGo : 0), 0);
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scanCode, uint flags, nuint more);
}
