using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MusicVisualizer.App.Audio;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Menu;

/// <summary>One program in the menu.</summary>
internal sealed class ProgramRow(string file) : INotifyPropertyChanged
{
    private bool _described;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string File { get; } = file;
    public string Name { get; private set; } = Path.GetFileNameWithoutExtension(file);
    public string Hint { get; private set; } = "";
    public string Label => Hint.Length == 0 ? Name : $"{Name}, {Hint}";
    public ImageSource? Icon { get; private set; }
    public double Level { get; private set; }
    public bool Chosen { get; private set; }

    public void Update(AudibleProgram program, string chosen)
    {
        if (!_described && program.ProcessId is { } id && Processes.Path(id) is { } path) Describe(path);
        // the ear hears loudness in steps, so the bar does too; -50 dB is empty
        var level = program.Level <= 0 ? 0 : Math.Clamp(1 + Math.Log10(program.Level) * 20 / 50, 0, 1);
        Level = Math.Max(level, Level - 0.06);
        Hint = program.ProcessId is null ? "not running" : "";
        Chosen = File.Equals(chosen, StringComparison.OrdinalIgnoreCase);
        PropertyChanged?.Invoke(this, new(null));
    }

    private void Describe(string path)
    {
        _described = true;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            Name = new[] { info.FileDescription, info.ProductName, Name }.First(n => !string.IsNullOrWhiteSpace(n))!.Trim();
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon is null) return;
            Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            Icon.Freeze();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { } // name and place are enough
    }
}
