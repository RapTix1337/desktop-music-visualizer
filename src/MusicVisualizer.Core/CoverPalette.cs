namespace MusicVisualizer.Core;

/// <summary>Finds the striking colours of an album cover and makes them bright enough for any desktop.</summary>
public static class CoverPalette
{
    private const double Darkest = 0.68, Brightest = 0.88, Greyish = 0.03;

    /// <param name="rgba">Pixels with four bytes each; a small picture such as 48 x 48 is enough.</param>
    public static Palette? From(ReadOnlySpan<byte> rgba)
    {
        var pixels = rgba.Length / 4;
        if (pixels == 0) return null;

        var groups = new Dictionary<int, (int Count, long R, long G, long B)>();
        for (var i = 0; i < pixels; i++)
        {
            byte r = rgba[4 * i], g = rgba[4 * i + 1], b = rgba[4 * i + 2];
            var key = (r >> 5) << 6 | (g >> 5) << 3 | b >> 5;
            var sum = groups.GetValueOrDefault(key);
            groups[key] = (sum.Count + 1, sum.R + r, sum.G + g, sum.B + b);
        }

        var candidates = groups.OrderBy(x => x.Key).Select(x => x.Value).Where(x => x.Count >= pixels * 0.01)
            .Select(x => (Colour: Lab.From(new((byte)(x.R / x.Count), (byte)(x.G / x.Count), (byte)(x.B / x.Count))), Share: (double)x.Count / pixels))
            .Where(x => x.Colour.Chroma >= Greyish)
            .Select(x => (Colour: Brighten(x.Colour), Score: Math.Sqrt(x.Share) * Math.Min(x.Colour.Chroma, 0.2)))
            .OrderByDescending(x => x.Score).ToList();
        if (candidates.Count == 0) return new([new(0xff, 0xff, 0xff), new(0xb4, 0xb4, 0xb4)]);

        var chosen = new List<Lab>();
        foreach (var (colour, score) in candidates)
            if (chosen.Count < 4 && score > candidates[0].Score * 0.12 && chosen.All(c => c.Distance(colour) > 0.09)) chosen.Add(colour);
        if (chosen.Count == 1) chosen = [Shade(chosen[0], Brightest), chosen[0], Shade(chosen[0], Darkest)];

        return new(Chain(chosen).Select(c => c.ToRgb()));
    }

    private static Lab Brighten(Lab c)
    {
        var chroma = Math.Clamp(c.Chroma, 0.1, 0.2) / c.Chroma;
        return new(Math.Clamp(c.L, Darkest, Brightest), c.A * chroma, c.B * chroma);
    }

    private static Lab Shade(Lab c, double lightness) => c with { L = lightness };

    /// <summary>Starts with the lightest colour and always continues with the most similar one.</summary>
    private static IEnumerable<Lab> Chain(List<Lab> colours)
    {
        var current = colours.MaxBy(c => c.L);
        while (true)
        {
            yield return current;
            colours.Remove(current);
            if (colours.Count == 0) yield break;
            var last = current;
            current = colours.MinBy(c => c.Distance(last));
        }
    }
}
