using System.Runtime.InteropServices;
using System.Windows.Forms;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Overlay;

/// <summary>
/// The transparent window above everything else. Clicks pass through it, it never takes the focus
/// and does not show up in the taskbar or in Alt+Tab. Only the graphics card draws into it.
/// </summary>
internal sealed class OverlayWindow : NativeWindow, IDisposable
{
    private const int Popup = unchecked((int)0x80000000);
    private const int Transparent = 0x20, Layered = 0x80000, ToolWindow = 0x80, NoActivate = 0x08000000, Topmost = 0x8, NoRedirectionBitmap = 0x200000;
    private const int DisplayChanged = 0x7E, SettingChanged = 0x1A, ScalingChanged = 0x2E0;

    public OverlayWindow()
    {
        CreateHandle(new CreateParams
        {
            Caption = "Pocket Visualizer",
            Style = Popup,
            ExStyle = Transparent | Layered | ToolWindow | NoActivate | Topmost | NoRedirectionBitmap,
        });
        Opacity = 1;
    }

    /// <summary>Raised when the screens, their scaling or the taskbar may have changed.</summary>
    public event Action? ScreensChanged;

    public Area Area { get; private set; }

    /// <summary>Of everything in the window as a whole. Windows mixes it with what is below anyway, so this costs nothing.</summary>
    public float Opacity
    {
        get;
        set
        {
            field = value;
            SetLayeredWindowAttributes(Handle, 0, (byte)MathF.Round(255 * value), 2);
        }
    }

    /// <param name="raise">Also puts it above other windows that want to be on top.</param>
    public void MoveTo(Area area, bool raise)
    {
        if (area == Area && !raise) return;
        Area = area;
        SetWindowPos(Handle, -1, area.X, area.Y, area.Width, area.Height, raise ? 0x10u : 0x14u); // without activating
    }

    public void Dispose() => DestroyHandle();

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is DisplayChanged or SettingChanged or ScalingChanged) ScreensChanged?.Invoke();
        base.WndProc(ref m);
    }

    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
