using System.Numerics;
using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class BarsStyleTests
{
    [Fact]
    public void Draws_a_bar_and_a_cap_for_every_level_inside_the_window()
    {
        var canvas = Draw(new BarsStyle(), Enumerable.Repeat(1f, Bars.Count).ToArray(), 3440, 350);

        Assert.Equal(Bars.Count * 2, canvas.Rects.Count);
        Assert.All(canvas.Rects, r => Assert.True(r.X >= 0 && r.Y >= 0 && r.X + r.Width <= 3440.01 && r.Y + r.Height <= 350.01, r.ToString()));
    }

    [Fact]
    public void Louder_is_taller()
    {
        var levels = new float[Bars.Count];
        (levels[10], levels[20]) = (0.4f, 0.8f);
        var bars = Draw(new BarsStyle(), levels, 3440, 350).Rects.Where((_, i) => i % 2 == 0).ToList();

        Assert.Equal(2, bars[20].Height / bars[10].Height, 2);
        Assert.True(bars[0].Height < 5);
    }

    [Fact]
    public void Narrow_window_uses_fewer_bars()
    {
        Assert.InRange(Draw(new BarsStyle(), new float[Bars.Count], 200, 100).Rects.Count / 2, 10, 25);
    }

    [Fact]
    public void Cap_falls_slowly_after_a_peak()
    {
        var style = new BarsStyle();
        Draw(style, Enumerable.Repeat(1f, Bars.Count).ToArray(), 3440, 350);
        var cap = Draw(style, new float[Bars.Count], 3440, 350, 0.5).Rects[1];

        Assert.InRange(cap.Y, 40, 300);
    }

    private static Recorder Draw(BarsStyle style, float[] levels, float width, float height, double seconds = 0.016)
    {
        var canvas = new Recorder();
        style.Draw(canvas, levels, width, height, seconds);
        return canvas;
    }

    private sealed class Recorder : ICanvas
    {
        public List<(float X, float Y, float Width, float Height)> Rects { get; } = [];

        public void FillRoundedRectangle(float x, float y, float width, float height, float radius, float colour, float opacity) =>
            Rects.Add((x, y, width, height));

        public void FillDots(ReadOnlySpan<Dot> dots, float radius) => throw new NotSupportedException();
        public void DrawLine(Vector2 from, Vector2 to, float width, float colour, float opacity) => throw new NotSupportedException();
        public void FillBelow(ReadOnlySpan<Vector2> curve, float bottom, float firstColour, float opacity) => throw new NotSupportedException();
    }
}
