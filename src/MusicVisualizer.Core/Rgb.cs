using System.Globalization;

namespace MusicVisualizer.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Perceived lightness from 0 (black) to 1 (white).</summary>
    public double Lightness => Lab.From(this).L;

    /// <summary>Such as "#ff7d5c".</summary>
    public string Hex => $"#{R:x2}{G:x2}{B:x2}";

    /// <summary>Reads six digits, with or without the "#".</summary>
    public static bool TryParse(string? text, out Rgb colour)
    {
        var digits = (text ?? "").Trim();
        if (digits.StartsWith('#')) digits = digits[1..];
        var good = uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value) && digits.Length == 6;
        colour = good ? new((byte)(value >> 16), (byte)(value >> 8), (byte)value) : default;
        return good;
    }
}

/// <summary>How a colour picker arranges colours. Hue from 0 to 360, the others from 0 to 1.</summary>
public readonly record struct Hsv(double Hue, double Saturation, double Value)
{
    public static Hsv From(Rgb c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var highest = Math.Max(r, Math.Max(g, b));
        var range = highest - Math.Min(r, Math.Min(g, b));
        if (range == 0) return new(0, 0, highest);
        var sector = highest == r ? (g - b) / range + 6 : highest == g ? (b - r) / range + 2 : (r - g) / range + 4;
        return new(sector * 60 % 360, range / highest, highest);
    }

    public Rgb ToRgb()
    {
        var (hue, saturation, value) = this;
        return new(Channel(5), Channel(3), Channel(1));

        byte Channel(int offset)
        {
            var k = (offset + hue / 60) % 6;
            return (byte)Math.Round(255 * (value - value * saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
        }
    }
}

/// <summary>OKLab: equal distances look equally different, so mixing and brightening stay natural.</summary>
internal readonly record struct Lab(double L, double A, double B)
{
    public double Chroma => Math.Sqrt(A * A + B * B);

    public static Lab From(Rgb c)
    {
        double r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return new(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                   1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                   0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    /// <summary>Converts back; a colour no screen can show loses saturation, not lightness.</summary>
    public Rgb ToRgb()
    {
        for (var share = 1.0; share > 0; share -= 0.05)
            if (new Lab(L, A * share, B * share).TryRgb(0.002, out var rgb)) return rgb;
        new Lab(L, 0, 0).TryRgb(double.MaxValue, out var grey);
        return grey;
    }

    public double Distance(Lab o) => Math.Sqrt((L - o.L) * (L - o.L) + (A - o.A) * (A - o.A) + (B - o.B) * (B - o.B));

    public static Lab Mix(Lab a, Lab b, double x) => new(a.L + (b.L - a.L) * x, a.A + (b.A - a.A) * x, a.B + (b.B - a.B) * x);

    private bool TryRgb(double tolerance, out Rgb rgb)
    {
        var l = Math.Pow(L + 0.3963377774 * A + 0.2158037573 * B, 3);
        var m = Math.Pow(L - 0.1055613458 * A - 0.0638541728 * B, 3);
        var s = Math.Pow(L - 0.0894841775 * A - 1.2914855480 * B, 3);
        var r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
        var g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
        var b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
        rgb = new(Encode(r), Encode(g), Encode(b));
        return Math.Min(r, Math.Min(g, b)) >= -tolerance && Math.Max(r, Math.Max(g, b)) <= 1 + tolerance;
    }

    private static double Linear(byte value)
    {
        var x = value / 255.0;
        return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
    }

    private static byte Encode(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return (byte)Math.Round(255 * (x <= 0.0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055));
    }
}
