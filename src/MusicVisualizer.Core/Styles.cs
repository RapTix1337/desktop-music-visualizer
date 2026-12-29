using System.Numerics;

namespace MusicVisualizer.Core;

public enum StyleName { Bars, Wave, Mirror, Dots, Ring }

/// <summary>One of many equal circles. Without a colour it is <see cref="Palette.Unlit"/>.</summary>
public readonly record struct Dot(Vector2 Middle, float? Colour, float Opacity);

/// <summary>
/// What a style can draw with. Lengths are in pixels of a screen with 100 %. Colours are positions in the current palette, from 0 to 1.
/// </summary>
public interface ICanvas
{
    void FillRoundedRectangle(float x, float y, float width, float height, float radius, float colour, float opacity);

    /// <summary>Equal circles, drawn all at once. One by one, hundreds of them would keep the processor busy.</summary>
    void FillDots(ReadOnlySpan<Dot> dots, float radius);

    /// <summary>A line with round ends.</summary>
    void DrawLine(Vector2 from, Vector2 to, float width, float colour, float opacity);

    /// <summary>
    /// Fills the space between a smooth curve and the bottom. The colours run through the whole palette from left to right,
    /// beginning with <paramref name="firstColour"/> and starting over at its end.
    /// </summary>
    void FillBelow(ReadOnlySpan<Vector2> curve, float bottom, float firstColour, float opacity);
}

/// <summary>Turns levels from 0 to 1, bass first, into shapes. May remember things from picture to picture.</summary>
public interface IStyle
{
    /// <param name="seconds">Time since the last picture.</param>
    void Draw(ICanvas canvas, ReadOnlySpan<float> levels, float width, float height, double seconds);
}

public static class Styles
{
    public static IStyle Create(StyleName name) => name switch
    {
        StyleName.Wave => new WaveStyle(),
        StyleName.Mirror => new MirrorStyle(),
        StyleName.Dots => new DotsStyle(),
        StyleName.Ring => new RingStyle(),
        _ => new BarsStyle(),
    };

    /// <summary>The level at a position from 0 (bass) to 1 (treble), also between two bars.</summary>
    internal static float At(this ReadOnlySpan<float> levels, float position)
    {
        var x = Math.Clamp(position, 0, 1) * (levels.Length - 1);
        var left = Math.Min((int)x, levels.Length - 2);
        return levels[left] + (levels[left + 1] - levels[left]) * (x - left);
    }
}

/// <summary>Three soft waves on top of each other that flatten towards both ends.</summary>
public sealed class WaveStyle : IStyle
{
    private const int Points = 41;
    private static readonly (float Height, float Opacity, float FirstColour)[] Layers = [(0.95f, 0.35f, 0.9f), (0.75f, 0.5f, 0.55f), (0.52f, 0.95f, 0.2f)];
    private readonly Vector2[] _curve = new Vector2[Points];
    private double _time;

    public void Draw(ICanvas canvas, ReadOnlySpan<float> levels, float width, float height, double seconds)
    {
        _time = (_time + seconds) % (Math.Tau / 1.6); // one round of the slow drift below
        for (var layer = 0; layer < Layers.Length; layer++)
        {
            for (var i = 0; i < Points; i++)
            {
                var x = i / (Points - 1f);
                var level = 0f;
                for (var step = -2; step <= 2; step++) level += levels.At(x + step * 0.02f) / 5;
                var drift = 0.025f + 0.018f * MathF.Sin(x * 9 + (float)_time * 1.6f + layer * 2);
                var share = level * Layers[layer].Height * MathF.Sqrt(MathF.Max(0, MathF.Sin(MathF.PI * x))) + drift;
                _curve[i] = new(x * width, height * (1 - share));
            }
            canvas.FillBelow(_curve, height, Layers[layer].FirstColour, Layers[layer].Opacity);
        }
    }
}

/// <summary>Thin bars that grow up and down from the middle line, bass in the centre.</summary>
public sealed class MirrorStyle : IStyle
{
    public void Draw(ICanvas canvas, ReadOnlySpan<float> levels, float width, float height, double seconds)
    {
        var count = Math.Max(2, (int)(Math.Min(120, width / 6) / 2) * 2);
        float slot = width / count, bar = slot * 0.56f;
        for (var i = 0; i < count; i++)
        {
            var distance = Math.Abs(i - (count - 1) / 2f) / (count / 2f);
            var barHeight = Math.Max(3, levels.At(distance) * height * 0.92f);
            canvas.FillRoundedRectangle(i * slot + slot * 0.22f, (height - barHeight) / 2, bar, barHeight, Math.Min(bar, barHeight) / 2, distance, 1);
        }
    }
}

/// <summary>A grid of dots that light up from the bottom.</summary>
public sealed class DotsStyle : IStyle
{
    private const float MostDots = 5000; // more would only cost time
    private Dot[] _dots = [];

    public void Draw(ICanvas canvas, ReadOnlySpan<float> levels, float width, float height, double seconds)
    {
        var pitch = Math.Max(Math.Clamp(height / 11, 7, 17), MathF.Sqrt(width * height / MostDots));
        int columns = Math.Max(2, (int)(width / pitch)), rows = Math.Max(1, (int)(height / pitch));
        if (_dots.Length != columns * rows) _dots = new Dot[columns * rows];
        for (var column = 0; column < columns; column++)
        {
            var lit = Math.Max(1, MathF.Round(levels.At(column / (columns - 1f)) * rows));
            for (var row = 0; row < rows; row++)
            {
                var middle = new Vector2((column + 0.5f) * width / columns, height - (row + 0.5f) * pitch);
                _dots[column * rows + row] = row < lit ? new(middle, (float)row / rows, 1) : new(middle, null, 0.13f);
            }
        }
        canvas.FillDots(_dots, pitch * 0.34f);
    }
}

/// <summary>Rays around a disc that beats with the bass; bass at the bottom, treble at the top, both halves alike.</summary>
public sealed class RingStyle : IStyle
{
    private const float Inner = 0.46f, InnerWithBass = 0.1f;

    /// <summary>Where the rays begin, measured from the middle.</summary>
    /// <param name="outer">Where they end at most.</param>
    public static float InnerRadius(ReadOnlySpan<float> levels, float outer) => outer * (Inner + InnerWithBass * Bass(levels));

    public static float LargestInnerRadius(float outer) => outer * (Inner + InnerWithBass);

    private static float Bass(ReadOnlySpan<float> levels)
    {
        var bass = 0f;
        for (var i = 2; i < 14; i++) bass += levels[i] / 12;
        return bass;
    }

    public void Draw(ICanvas canvas, ReadOnlySpan<float> levels, float width, float height, double seconds)
    {
        var bass = Bass(levels);
        var middle = new Vector2(width / 2, height / 2);
        var outer = Math.Min(width, height) / 2;
        var inner = InnerRadius(levels, outer);
        var rays = outer > 90 ? 132 : 64;
        var thickness = MathF.Tau * inner / rays * 0.55f;
        for (var i = 0; i < rays; i++)
        {
            var treble = 1 - Math.Abs(2f * i / rays - 1); // 0 at the bottom, 1 at the top
            var (sine, cosine) = MathF.SinCos(MathF.Tau * i / rays + MathF.PI / 2);
            var direction = new Vector2(cosine, sine);
            var length = outer * (0.03f + 0.38f * levels.At(treble));
            canvas.DrawLine(middle + direction * inner, middle + direction * (inner + length), thickness, treble, 1);
        }
        var disc = inner * (0.6f + 0.22f * bass);
        canvas.FillRoundedRectangle(middle.X - disc, middle.Y - disc, 2 * disc, 2 * disc, disc, 0.15f, 0.28f + 0.5f * bass);
    }
}

/// <summary>Invented levels that move like music, to show a style while nothing plays.</summary>
public static class SampleLevels
{
    public static void Fill(Span<float> levels, double time)
    {
        var beat = Math.Exp(-(time % 0.5) * 5);
        for (var i = 0; i < levels.Length; i++)
        {
            var x = (double)i / (levels.Length - 1);
            var bass = 0.75 * beat * Math.Exp(-x * 6);
            var melody = 0.6 * Math.Pow(Math.Sin(x * 13 - time * 1.7) * Math.Sin(x * 5 + time * 0.9), 2) * (1 - 0.4 * x);
            levels[i] = (float)Math.Clamp(0.1 + bass + melody + 0.12 * Math.Sin(x * 40 + time * 6) * (0.3 + melody), 0, 1);
        }
    }
}
