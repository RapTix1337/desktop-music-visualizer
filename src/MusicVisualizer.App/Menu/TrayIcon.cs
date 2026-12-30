using System.Windows.Forms;

namespace MusicVisualizer.App.Menu;

/// <summary>The icon next to the clock. Left and right click both open the menu.</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;

    public TrayIcon(Action clicked)
    {
        using var image = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/MusicVisualizer;component/icon.ico")).Stream;
        _icon = new NotifyIcon { Icon = new System.Drawing.Icon(image, SystemInformation.SmallIconSize), Text = "Pocket Visualizer", Visible = true };
        _icon.MouseUp += (_, e) => { if (e.Button is MouseButtons.Left or MouseButtons.Right) clicked(); };
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
