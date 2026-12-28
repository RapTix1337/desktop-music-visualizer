using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace MusicVisualizer.App.Menu;

/// <summary>A slider that can be pulled from any point, not only by its handle.</summary>
internal sealed class PullSlider : Slider
{
    /// <summary>Whether the mouse holds the handle.</summary>
    public bool Pulling { get; private set; }

    /// <summary>The mouse has let go of the handle.</summary>
    public event Action? Released;

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Pulling = true; // the first step already belongs to the pull
        base.OnPreviewMouseLeftButtonDown(e); // brings the handle there
        if (!e.Handled) // the handle itself is pressed and says so next
        {
            Pulling = false;
            return;
        }
        if (GetTemplateChild("PART_Track") is Track { Thumb: { } handle })
        {
            Focus();
            UpdateLayout();
            handle.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left) { RoutedEvent = MouseLeftButtonDownEvent });
            if (handle.IsDragging) return;
        }
        LetGo();
    }

    protected override void OnThumbDragStarted(DragStartedEventArgs e)
    {
        Pulling = true;
        base.OnThumbDragStarted(e);
    }

    protected override void OnThumbDragCompleted(DragCompletedEventArgs e)
    {
        base.OnThumbDragCompleted(e);
        LetGo();
    }

    private void LetGo()
    {
        Pulling = false;
        Released?.Invoke();
    }
}
