using System.Numerics;
using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

/// <summary>What holds for every style.</summary>
public class StyleTests
{
    private static readonly (float Width, float Height)[] Sizes = [(120, 40), (480, 90), (220, 220), (860, 100), (90, 700), (3440, 348), (3440, 1392)];

    public static TheoryData<StyleName> All => new(Enum.GetValues<StyleName>());

    [Theory, MemberData(nameof(All))]
    public void Stays_inside_at_any_size_and_volume(StyleName name)
    {
        foreach (var (width, height) in Sizes)
            foreach (var level in new[] { 0f, 0.5f, 1f })
            {
                var canvas = Draw(name, level, width, height);
                Assert.NotEmpty(canvas.Extents);
                Assert.All(canvas.Extents, e => Assert.True(e.Left >= -0.01 && e.Top >= -0.01 && e.Right <= width + 0.01 && e.Bottom <= height + 0.01, $"{e} at {width} x {height}, level {level}"));
                Assert.All(canvas.Colours, c => Assert.InRange(c, 0, 1));
                Assert.All(canvas.Opacities, o => Assert.InRange(o, 0.01, 1));
            }
    }

    [Theory, MemberData(nameof(All))]
    public void Louder_fills_more(StyleName name)
    {
        foreach (var (width, height) in Sizes)
        {
            double quiet = Draw(name, 0, width, height).Filled, middle = Draw(name, 0.5f, width, height).Filled, loud = Draw(name, 1, width, height).Filled;
            Assert.True(quiet < middle * 0.8 && middle < loud * 0.8, $"{quiet:F0} {middle:F0} {loud:F0} at {width} x {height}");
        }
    }

    [Theory, MemberData(nameof(All))]
    public void Even_the_largest_picture_needs_few_calls(StyleName name) =>
        Assert.All(Sizes, s =>
        {
            var canvas = Draw(name, 1, s.Width, s.Height);
            Assert.InRange(canvas.Calls, 1, 150); // each one costs time, many dots in one call hardly do
            Assert.InRange(canvas.Extents.Count, 1, 5200);
        });

    [Theory, MemberData(nameof(All))]
    public void Bass_and_treble_look_different(StyleName name)
    {
        float[] bass = new float[Bars.Count], treble = new float[Bars.Count];
        bass.AsSpan(3, 8).Fill(1);
        treble.AsSpan(60, 8).Fill(1);
        Recorder low = Draw(name, bass, 480, 90), high = Draw(name, treble, 480, 90);
        Assert.False(low.Extents.SequenceEqual(high.Extents) && low.Opacities.SequenceEqual(high.Opacities)); // dots only light up
    }

    [Theory]
    [InlineData(StyleName.Bars, 0.5, 0)]
    [InlineData(StyleName.Wave, 0.5, 0)]
    [InlineData(StyleName.Dots, 0.5, 0)]
    [InlineData(StyleName.Mirror, 0, 0)]
    [InlineData(StyleName.Ring, 0, 0.5)]
    public void Bass_is_on_the_left_in_the_middle_or_at_the_bottom(StyleName name, double left, double bottom)
    {
        float[] none = new float[Bars.Count], bass = new float[Bars.Count], treble = new float[Bars.Count];
        bass.AsSpan(0, 12).Fill(1);
        treble.AsSpan(60, 12).Fill(1);
        var silence = Draw(name, none, 300, 300);
        var (low, high) = (Middle(bass), Middle(treble));
        if (name == StyleName.Mirror) Assert.True(low.Spread < 0.12 && high.Spread > 0.38, $"{low} {high}");
        else Assert.True((high.X - low.X) * Math.Sign(left) + (low.Y - high.Y) * Math.Sign(bottom) > 0.3, $"{low} {high}");

        // the middle of everything that is painted in addition to silence, as shares of the picture, and how far that is from the centre line
        (double X, double Y, double Spread) Middle(float[] levels)
        {
            var canvas = Draw(name, levels, 300, 300);
            double sum = 0, x = 0, y = 0, spread = 0;
            foreach (var (part, sign) in canvas.Parts.Select(p => (p, 1)).Concat(silence.Parts.Select(p => (p, -1))))
            {
                var weight = sign * part.Area;
                (sum, x, y) = (sum + weight, x + weight * part.X / 300, y + weight * part.Y / 300);
                spread += weight * Math.Abs(part.X / 300 - 0.5);
            }
            return (x / sum, y / sum, spread / sum);
        }
    }

    [Theory]
    [InlineData(StyleName.Bars)]
    [InlineData(StyleName.Wave)]
    [InlineData(StyleName.Dots)]
    public void Grows_from_the_bottom(StyleName name)
    {
        var half = Draw(name, 0.5f, 300, 300);
        Assert.True(half.Parts.Sum(p => p.Area * p.Y) / half.Parts.Sum(p => p.Area) > 190);
    }

    [Fact]
    public void Only_dots_that_light_up_are_coloured()
    {
        var levels = Enumerable.Repeat(0.5f, Bars.Count).ToArray();
        var canvas = Draw(StyleName.Dots, levels, 480, 90);
        Assert.Equal(canvas.Opacities.Count(o => o == 1), canvas.Colours.Count);
        Assert.InRange(canvas.Colours.Count, canvas.Extents.Count * 0.4, canvas.Extents.Count * 0.6);
    }

    [Fact]
    public void Ring_is_round_and_in_the_middle()
    {
        var canvas = Draw(StyleName.Ring, 0.7f, 480, 200);
        Assert.Equal(240, (canvas.Extents.Min(e => e.Left) + canvas.Extents.Max(e => e.Right)) / 2, 1.0);
        Assert.Equal(100, (canvas.Extents.Min(e => e.Top) + canvas.Extents.Max(e => e.Bottom)) / 2, 1.0);
        Assert.InRange(canvas.Extents.Max(e => e.Right) - canvas.Extents.Min(e => e.Left), 150, 200);
    }

    [Fact]
    public void Mirror_is_symmetrical()
    {
        var levels = Enumerable.Range(0, Bars.Count).Select(i => i / 71f).ToArray();
        var extents = Draw(StyleName.Mirror, levels, 480, 90).Extents;
        for (var i = 0; i < extents.Count; i++)
        {
            Assert.Equal(480, extents[i].Left + extents[^(i + 1)].Right, 0.01);
            Assert.Equal(90, extents[i].Top + extents[i].Bottom, 0.01);
        }
    }

    [Fact]
    public void Invented_levels_move_and_stay_in_range()
    {
        float[] first = new float[Bars.Count], second = new float[Bars.Count];
        for (var time = 0.0; time < 20; time += 0.037)
        {
            SampleLevels.Fill(first, time);
            SampleLevels.Fill(second, time + 0.12);
            Assert.All(first, x => Assert.InRange(x, 0, 1));
            Assert.InRange(first.Max(), 0.35, 1);
            Assert.True(first.Zip(second, (a, b) => Math.Abs(a - b)).Max() > 0.02);
        }
    }

    private static Recorder Draw(StyleName name, float level, float width, float height) => Draw(name, [.. Enumerable.Repeat(level, Bars.Count)], width, height);

    private static Recorder Draw(StyleName name, float[] levels, float width, float height)
    {
        var canvas = new Recorder();
        Styles.Create(name).Draw(canvas, levels, width, height, 0.016);
        return canvas;
    }

    internal sealed class Recorder : ICanvas
    {
        public List<(float Left, float Top, float Right, float Bottom)> Extents { get; } = [];
        public List<float> Colours { get; } = [];
        public List<float> Opacities { get; } = [];

        /// <summary>Everything painted in small pieces: the middle and the area, weighted with the opacity.</summary>
        public List<(float X, float Y, float Area)> Parts { get; } = [];

        /// <summary>How often the style has asked for something to be drawn.</summary>
        public int Calls { get; private set; }

        /// <summary>Painted area weighted with its opacity.</summary>
        public double Filled { get; private set; }

        public void FillRoundedRectangle(float x, float y, float width, float height, float radius, float colour, float opacity)
        {
            Calls++;
            Assert.InRange(radius, 0, Math.Min(width, height) / 2 + 0.01);
            Add(x, y, x + width, y + height, width * height, colour, opacity);
            Parts.Add((x + width / 2, y + height / 2, width * height * opacity));
        }

        public void FillDots(ReadOnlySpan<Dot> dots, float radius)
        {
            Calls++;
            foreach (var dot in dots)
            {
                Add(dot.Middle.X - radius, dot.Middle.Y - radius, dot.Middle.X + radius, dot.Middle.Y + radius, 4 * radius * radius, dot.Colour, dot.Opacity);
                Parts.Add((dot.Middle.X, dot.Middle.Y, 4 * radius * radius * dot.Opacity));
            }
        }

        public void DrawLine(Vector2 from, Vector2 to, float width, float colour, float opacity)
        {
            Calls++;
            Vector2 low = Vector2.Min(from, to), high = Vector2.Max(from, to);
            Add(low.X - width / 2, low.Y - width / 2, high.X + width / 2, high.Y + width / 2, Vector2.Distance(from, to) * width, colour, opacity);
            Parts.Add(((from.X + to.X) / 2, (from.Y + to.Y) / 2, Vector2.Distance(from, to) * width * opacity));
        }

        public void FillBelow(ReadOnlySpan<Vector2> curve, float bottom, float firstColour, float opacity)
        {
            Calls++;
            var area = 0f;
            float top = bottom, left = curve[0].X, right = curve[^1].X;
            for (var i = 0; i < curve.Length; i++)
            {
                top = Math.Min(top, curve[i].Y);
                if (i == 0) continue;
                var (middle, slice) = ((curve[i] + curve[i - 1]) / 2, (curve[i].X - curve[i - 1].X) * (bottom - (curve[i].Y + curve[i - 1].Y) / 2));
                area += slice;
                Parts.Add((middle.X, (middle.Y + bottom) / 2, slice * opacity));
            }
            Add(left, top, right, bottom, area, firstColour, opacity);
        }

        private void Add(float left, float top, float right, float bottom, float area, float? colour, float opacity)
        {
            Assert.True(right >= left && bottom >= top && float.IsFinite(area)); // also false for NaN
            Extents.Add((left, top, right, bottom));
            if (colour is { } position) Colours.Add(position);
            Opacities.Add(opacity);
            Filled += area * opacity;
        }
    }
}
