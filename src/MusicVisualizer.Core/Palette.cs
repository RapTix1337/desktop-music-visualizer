namespace MusicVisualizer.Core;

public enum ColourName { AlbumCover, Ice, Ember, White }

/// <summary>A smooth run of colours from the left (0) to the right (1) of the picture.</summary>
public sealed class Palette
{
    private const int BlendSteps = 24;
    private readonly Lab[] _stops;

    public Palette(IEnumerable<Rgb> stops)
    {
        Stops = [.. stops];
        _stops = [.. Stops.Select(Lab.From)];
        if (_stops.Length == 0) throw new ArgumentException("A palette needs a colour.", nameof(stops));
    }

    /// <summary>The colours it runs through, evenly spread.</summary>
    public IReadOnlyList<Rgb> Stops { get; }

    public static Palette Ember { get; } = new([new(0xff, 0xe2, 0x7a), new(0xff, 0x93, 0x40), new(0xf0, 0x43, 0x2f)]);
    private static Palette Ice { get; } = new([new(0xff, 0xff, 0xff), new(0xa9, 0xe6, 0xf2), new(0x4f, 0xb3, 0xd9)]);
    private static Palette White { get; } = new([new(0xff, 0xff, 0xff), new(0xe9, 0xdf, 0xe2)]);

    /// <summary>A neutral white for what is hardly visible, the same in every palette.</summary>
    public static Rgb Unlit { get; } = new(0xf8, 0xee, 0xe8);

    /// <summary>What the user reads.</summary>
    public static string NameOf(ColourName name) => name == ColourName.AlbumCover ? "Album cover" : name.ToString();

    /// <summary>Colours that do not depend on the music; null for those of the album cover.</summary>
    public static Palette? Fixed(ColourName name) => name switch
    {
        ColourName.Ice => Ice,
        ColourName.Ember => Ember,
        ColourName.White => White,
        _ => null,
    };

    public Rgb At(double x)
    {
        var position = Math.Clamp(x, 0, 1) * (_stops.Length - 1);
        var left = Math.Min((int)position, _stops.Length - 1);
        return Lab.Mix(_stops[left], _stops[Math.Min(left + 1, _stops.Length - 1)], position - left).ToRgb();
    }

    /// <summary>A light colour out of the middle, for text on dark ground.</summary>
    public Rgb Text
    {
        get
        {
            var colour = At(0.45);
            return new(Lighter(colour.R), Lighter(colour.G), Lighter(colour.B));

            static byte Lighter(byte part) => (byte)Math.Round(part + (255 - part) * 0.55);
        }
    }

    public static Palette Blend(Palette from, Palette to, double share)
    {
        if (share <= 0) return from;
        if (share >= 1) return to;
        return new(Enumerable.Range(0, BlendSteps + 1).Select(i =>
        {
            var x = (double)i / BlendSteps;
            return Lab.Mix(Lab.From(from.At(x)), Lab.From(to.At(x)), share).ToRgb();
        }));
    }
}
