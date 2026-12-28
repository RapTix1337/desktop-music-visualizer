using System.Numerics;
using System.Windows;
using System.Windows.Media;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Menu;

/// <summary>Shows a style in small, drawn by the same code as the picture on the desktop.</summary>
internal sealed class StylePreview(StyleName name) : FrameworkElement
{
    private readonly IStyle _style = Styles.Create(name);
    private readonly float[] _levels = new float[Bars.Count];
    private Palette _palette = Palette.Ember;
    private double _seconds;

    public void Update(ReadOnlySpan<float> levels, Palette palette, double seconds)
    {
        levels.CopyTo(_levels);
        _palette = palette;
        _seconds += seconds;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        _style.Draw(new Canvas(drawing, _palette, ActualWidth), _levels, (float)ActualWidth, (float)ActualHeight, _seconds);
        _seconds = 0;
    }

    private static Color Colour(Rgb colour, double opacity) => Color.FromArgb((byte)Math.Round(255 * opacity), colour.R, colour.G, colour.B);

    /// <summary>The whole palette from left to right.</summary>
    public static LinearGradientBrush Run(Palette palette, double firstColour = 0, double opacity = 1, int stops = 5)
    {
        var colours = Enumerable.Range(0, stops).Select(i => (double)i / (stops - 1))
            .Select(x => new GradientStop(Colour(palette.At(firstColour == 0 ? x : (firstColour + x) % 1), opacity), x));
        var brush = new LinearGradientBrush(new GradientStopCollection(colours), 0);
        brush.Freeze();
        return brush;
    }

    private sealed class Canvas(DrawingContext drawing, Palette palette, double width) : ICanvas
    {
        public void FillRoundedRectangle(float x, float y, float w, float h, float radius, float colour, float opacity) =>
            drawing.DrawRoundedRectangle(Brush(palette.At(colour), opacity), null, new Rect(x, y, w, h), radius, radius);

        public void FillDots(ReadOnlySpan<Dot> dots, float radius)
        {
            foreach (var dot in dots) drawing.DrawEllipse(Brush(dot.Colour is { } colour ? palette.At(colour) : Palette.Unlit, dot.Opacity), null, Point(dot.Middle), radius, radius);
        }

        public void DrawLine(Vector2 from, Vector2 to, float thickness, float colour, float opacity)
        {
            var pen = new Pen(Brush(palette.At(colour), opacity), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            drawing.DrawLine(pen, Point(from), Point(to));
        }

        public void FillBelow(ReadOnlySpan<Vector2> curve, float bottom, float firstColour, float opacity)
        {
            var shape = new StreamGeometry();
            using (var path = shape.Open())
            {
                path.BeginFigure(new(0, bottom), true, true);
                path.LineTo(Point(curve[0]), false, false);
                for (var i = 1; i < curve.Length - 1; i++) path.QuadraticBezierTo(Point(curve[i]), Point((curve[i] + curve[i + 1]) / 2), false, false);
                path.LineTo(Point(curve[^1]), false, false);
                path.LineTo(new(width, bottom), false, false);
            }
            shape.Freeze();
            drawing.DrawGeometry(Run(palette, firstColour, opacity), null, shape);
        }

        private static SolidColorBrush Brush(Rgb colour, float opacity)
        {
            var brush = new SolidColorBrush(Colour(colour, opacity));
            brush.Freeze();
            return brush;
        }

        private static Point Point(Vector2 p) => new(p.X, p.Y);
    }
}
