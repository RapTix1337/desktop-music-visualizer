using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MusicVisualizer.Core;
using Theme = MusicVisualizer.Core.Theme;

namespace MusicVisualizer.App.Menu;

/// <summary>The colour picker beside the menu: mixes the colours of one theme. What happens with them is decided elsewhere.</summary>
internal sealed partial class ThemeEditor : UserControl
{
    private const double KeyStep = 0.02;
    private const double ReadingTime = 0.5; // seconds; a faster second click belongs to a double click and is no answer

    private readonly List<Rgb> _colours = [];
    private int _at;
    private Hsv _mixed; // of the current colour; grey and black have no hue of their own, but should not lose the chosen one
    private bool _showing;
    private long _asked;

    public ThemeEditor()
    {
        InitializeComponent();
        NameBox.MaxLength = Theme.LongestName;
        Field.MouseLeftButtonDown += (_, e) =>
        {
            Field.Focus();
            Field.CaptureMouse();
            Pick(e.GetPosition(Field));
            e.Handled = true;
        };
        Field.MouseMove += (_, e) => { if (Field.IsMouseCaptured) Pick(e.GetPosition(Field)); };
        Field.MouseLeftButtonUp += (_, _) => Field.ReleaseMouseCapture();
        Field.KeyDown += FieldKey;
        Field.SizeChanged += (_, e) =>
        {
            Layers.Clip = new RectangleGeometry(new(e.NewSize), 8, 8); // all at once, otherwise the lower ones shine through at the corners
            PlaceMark();
        };
        HueSlider.ValueChanged += (_, _) => { if (!_showing) Mix(_mixed with { Hue = HueSlider.Value }); };
        HexBox.TextChanged += (_, _) => { if (!_showing && Rgb.TryParse(HexBox.Text, out var colour)) Put(colour, KeepHue(colour), typing: true); };
        HexBox.LostKeyboardFocus += (_, _) => Show(typing: false); // tidies up what was half typed
        DeleteButton.LostKeyboardFocus += (_, _) => AskToDelete(false);
        DeleteButton.MouseLeave += (_, _) => AskToDelete(false);
        DeleteButton.PreviewKeyDown += (_, e) => e.Handled |= e.IsRepeat; // a key that is held down is no answer
    }

    /// <summary>Raised with every change of the colours.</summary>
    public event Action? Mixed;

    public event Action? Saved, Cancelled, Deleted;

    /// <summary>What has been mixed so far.</summary>
    public Theme Draft => new(NameBox.Text, _colours);

    /// <param name="existing">Whether it is changed and not a new one, so that it can also be deleted.</param>
    public void Open(string name, IReadOnlyList<Rgb> colours, bool existing)
    {
        Heading.Text = existing ? "Edit theme" : "New theme";
        NameBox.Text = name;
        NameBox.SelectAll();
        DeleteButton.Visibility = existing ? Visibility.Visible : Visibility.Collapsed;
        AskToDelete(false);
        _colours.Clear();
        _colours.AddRange(colours.Take(Theme.MostColours));
        Choose(0);
    }

    private void Choose(int index)
    {
        _at = index;
        _mixed = Hsv.From(_colours[index]);
        Show(typing: false);
    }

    private void Pick(Point point) =>
        Mix(_mixed with { Saturation = Math.Clamp(point.X / Field.ActualWidth, 0, 1), Value = 1 - Math.Clamp(point.Y / Field.ActualHeight, 0, 1) });

    private void FieldKey(object sender, KeyEventArgs e)
    {
        var (right, up) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, 1), Key.Down => (0, -1), _ => (0, 0) };
        if ((right, up) == (0, 0)) return;
        e.Handled = true;
        Mix(_mixed with { Saturation = Math.Clamp(_mixed.Saturation + right * KeyStep, 0, 1), Value = Math.Clamp(_mixed.Value + up * KeyStep, 0, 1) });
    }

    private void Mix(Hsv colour) => Put(colour.ToRgb(), colour, typing: false);

    private Hsv KeepHue(Rgb colour)
    {
        var typed = Hsv.From(colour);
        return typed.Saturation > 0 ? typed : typed with { Hue = _mixed.Hue };
    }

    private void Put(Rgb colour, Hsv mixed, bool typing)
    {
        (_colours[_at], _mixed) = (colour, mixed);
        Show(typing);
        Mixed?.Invoke();
    }

    /// <param name="typing">Leaves the text alone, because the user is writing in it.</param>
    private void Show(bool typing)
    {
        if (_colours.Count == 0) return;
        _showing = true;
        Run.Background = StylePreview.Run(new(_colours), stops: 17);
        ShowColours();
        (LeftButton.IsEnabled, RightButton.IsEnabled, RemoveButton.IsEnabled) = (_at > 0, _at < _colours.Count - 1, _colours.Count > 1);
        Hue.Background = Brush(new Hsv(_mixed.Hue, 1, 1).ToRgb());
        HueSlider.Value = _mixed.Hue;
        Swatch.Background = MarkFill.Fill = Brush(_colours[_at]);
        PlaceMark();
        if (!typing) HexBox.Text = _colours[_at].Hex;
        _showing = false;
    }

    private void ShowColours()
    {
        var tiles = _colours.Count < Theme.MostColours ? _colours.Count + 1 : _colours.Count; // the last one adds a colour
        while (Colours.Children.Count > tiles) Colours.Children.RemoveAt(tiles);
        while (Colours.Children.Count < tiles) Colours.Children.Add(NewTile(Colours.Children.Count));
        for (var i = 0; i < tiles; i++)
        {
            var tile = (ToggleButton)Colours.Children[i];
            var adds = i == _colours.Count;
            tile.Background = adds ? (Brush)FindResource("Panel") : Brush(_colours[i]);
            tile.Content = adds ? "+" : null;
            tile.IsChecked = i == _at;
            AutomationProperties.SetName(tile, adds ? "Add a colour" : $"Colour {i + 1}");
        }
    }

    private ToggleButton NewTile(int index)
    {
        var tile = new ToggleButton { Style = (Style)FindResource("Chip") };
        tile.Click += (_, _) =>
        {
            var adds = index == _colours.Count;
            if (adds) _colours.Add(_colours[^1]);
            Choose(index);
            if (adds) Mixed?.Invoke();
        };
        return tile;
    }

    private void PlaceMark()
    {
        Canvas.SetLeft(Mark, _mixed.Saturation * Field.ActualWidth);
        Canvas.SetTop(Mark, (1 - _mixed.Value) * Field.ActualHeight);
    }

    private void Move(int by)
    {
        (_colours[_at], _colours[_at + by]) = (_colours[_at + by], _colours[_at]);
        Choose(_at + by);
        Mixed?.Invoke();
    }

    private void LeftClicked(object sender, RoutedEventArgs e) => Move(-1);

    private void RightClicked(object sender, RoutedEventArgs e) => Move(1);

    private void RemoveClicked(object sender, RoutedEventArgs e)
    {
        _colours.RemoveAt(_at);
        Choose(Math.Min(_at, _colours.Count - 1));
        Mixed?.Invoke();
    }

    private void SaveClicked(object sender, RoutedEventArgs e) => Saved?.Invoke();

    private void CancelClicked(object sender, RoutedEventArgs e) => Cancelled?.Invoke();

    private void DeleteClicked(object sender, RoutedEventArgs e)
    {
        if (DeleteButton.Tag is not true) AskToDelete(true);
        else if (Stopwatch.GetElapsedTime(_asked).TotalSeconds > ReadingTime) Deleted?.Invoke();
    }

    /// <summary>The first click only asks, because a deleted theme cannot be brought back.</summary>
    private void AskToDelete(bool ask)
    {
        (DeleteButton.Tag, DeleteButton.Content) = (ask, ask ? "Really delete?" : "Delete");
        _asked = Stopwatch.GetTimestamp();
    }

    private static SolidColorBrush Brush(Rgb colour)
    {
        var brush = new SolidColorBrush(Color.FromRgb(colour.R, colour.G, colour.B));
        brush.Freeze();
        return brush;
    }
}
