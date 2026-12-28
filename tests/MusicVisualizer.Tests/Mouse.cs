using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using MusicVisualizer.App.Overlay;
using MusicVisualizer.Core;
using static MusicVisualizer.Tests.Desktop;

namespace MusicVisualizer.Tests;

/// <summary>
/// The real mouse. It only ever presses its button above windows of this test and gives up as soon as somebody else moves it.
/// Afterwards it is back where it was.
/// </summary>
internal sealed class Mouse : IDisposable
{
    private const uint Move = 0x1, LeftDown = 0x2, LeftUp = 0x4, WholeDesktop = 0x4000, Absolute = 0x8000;
    private readonly IReadOnlyList<ScreenInfo> _screens = Screens.All();
    private readonly Pixel _before;
    private Pixel _at;
    private bool _pressed;

    public Mouse()
    {
        GetCursorPos(out _before);
        _at = _before;
    }

    public void Glide(int x, int y, double seconds = 0.4)
    {
        var from = _at;
        var watch = Stopwatch.StartNew();
        for (double share = 0; share < 1;)
        {
            share = Math.Min(1, watch.Elapsed.TotalSeconds / seconds);
            Put(new((int)Math.Round(from.X + (x - from.X) * share), (int)Math.Round(from.Y + (y - from.Y) * share)));
        }
    }

    public void Press()
    {
        var window = WindowFromPoint(new(_at.X, _at.Y));
        _ = GetWindowThreadProcessId(window, out var process);
        if (process != Environment.ProcessId) throw new InvalidOperationException($"Another program is in the way at {_at}, so the button was not pressed.");
        Send(LeftDown);
        _pressed = true;
        Pump(0.05);
    }

    public void Release()
    {
        Send(LeftUp);
        _pressed = false;
        Pump(0.05);
    }

    public void Click(int x, int y)
    {
        Glide(x, y, 0.15);
        Press();
        Release();
    }

    public void Click(FrameworkElement element)
    {
        var middle = element.PointToScreen(new(element.ActualWidth / 2, element.ActualHeight / 2));
        Click((int)middle.X, (int)middle.Y);
    }

    public void Drag(int fromX, int fromY, int toX, int toY, double seconds = 0.4)
    {
        Glide(fromX, fromY, 0.1);
        Press();
        Glide(toX, toY, seconds);
        Release();
    }

    /// <summary>Presses Esc, but only if the keyboard belongs to that window.</summary>
    public static void Escape(IntPtr window)
    {
        if (GetForegroundWindow() != window) throw new InvalidOperationException("The keyboard belongs to another window, so Esc was not pressed.");
        Input[] keys = [new() { Type = 1, Key = 0x1B }, new() { Type = 1, Key = 0x1B, KeyFlags = 2 }];
        SendInput(2, keys, Marshal.SizeOf<Input>());
        Pump(0.05);
    }

    public void Dispose()
    {
        if (_pressed) Send(LeftUp);
        SetCursorPos(_before.X, _before.Y);
    }

    private void Put(Pixel to)
    {
        if (!_screens.Any(s => s.Area.Contains(to.X, to.Y))) // a gap beside the screens, where the mouse cannot go
        {
            Pump(0.004);
            return;
        }
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77), width = GetSystemMetrics(78), height = GetSystemMetrics(79);
        Send(Move | Absolute | WholeDesktop, (int)((to.X - left + 0.5) * 65536 / width), (int)((to.Y - top + 0.5) * 65536 / height));
        _at = to;
        Pump(0.004);
        GetCursorPos(out var real);
        if (Math.Abs(real.X - to.X) > 1 || Math.Abs(real.Y - to.Y) > 1)
            throw new InvalidOperationException($"Somebody else moved the mouse to {real} instead of {to}. Please leave it alone and start the test again.");
    }

    private static void Send(uint flags, int x = 0, int y = 0) => SendInput(1, [new() { Flags = flags, X = x, Y = y }], Marshal.SizeOf<Input>());

    [StructLayout(LayoutKind.Sequential)] private record struct Pixel(int X, int Y);

    // the native structure is a union of mouse and keyboard
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public int Type;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
        [FieldOffset(20)] public uint Flags;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint KeyFlags;
    }

    [DllImport("user32.dll")] private static extern uint SendInput(int count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pixel position);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
}
