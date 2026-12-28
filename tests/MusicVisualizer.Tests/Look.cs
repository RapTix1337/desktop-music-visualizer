using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MusicVisualizer.App.Menu;
using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

/// <summary>
/// Recognizes what a picture of the screen shows, by comparing it with what each style and each palette should look like.
/// WPF draws the comparison, so mistakes in drawing with the graphics card are noticed as well.
/// </summary>
internal static class Look
{
    public static StyleName Style(Bitmap shown, double scale, float[] levels, Palette palette) =>
        Enum.GetValues<StyleName>().MinBy(style => Difference(shown, scale, style, levels, palette));

    public static ColourName Colours(Bitmap shown, double scale, float[] levels, StyleName style, Palette cover) =>
        Enum.GetValues<ColourName>().MinBy(colours => Difference(shown, scale, style, levels, Palette.Fixed(colours) ?? cover));

    /// <summary>The mean difference per pixel and colour channel, 0 to 255. The picture has to be above a <see cref="Backdrop"/>.</summary>
    public static double Difference(Bitmap shown, double scale, StyleName style, float[] levels, Palette palette)
    {
        var (real, wanted) = (Pixels(shown), Wanted(shown.Size, scale, style, levels, palette, 1));
        return real.Zip(wanted, (a, b) => Math.Abs(a - b)).Sum() / (real.Length * 0.75);
    }

    /// <summary>
    /// The biggest difference between the mean colours of small squares. Edges may be smoothed in another way,
    /// but no part of the picture may be brighter, darker or of another colour.
    /// </summary>
    public static double WorstSquare(Bitmap shown, double scale, StyleName style, float[] levels, Palette palette, double opacity)
    {
        const int side = 16;
        var (real, wanted) = (Pixels(shown), Wanted(shown.Size, scale, style, levels, palette, opacity));
        var worst = 0.0;
        for (var top = 0; top + side <= shown.Height; top += side)
            for (var left = 0; left + side <= shown.Width; left += side)
                for (var channel = 0; channel < 3; channel++)
                {
                    var sum = 0.0;
                    for (var y = top; y < top + side; y++)
                        for (var x = left; x < left + side; x++)
                            sum += real[(y * shown.Width + x) * 4 + channel] - wanted[(y * shown.Width + x) * 4 + channel];
                    worst = Math.Max(worst, Math.Abs(sum) / (side * side));
                }
        return worst;
    }

    /// <summary>Blue, green, red and an unused byte for each pixel.</summary>
    private static double[] Wanted(System.Drawing.Size pixels, double scale, StyleName style, float[] levels, Palette palette, double opacity)
    {
        var preview = new StylePreview(style);
        preview.Update(levels, palette, 0);
        var size = new System.Windows.Size(pixels.Width / scale, pixels.Height / scale);
        preview.Measure(size);
        preview.Arrange(new(size));
        var target = new RenderTargetBitmap(pixels.Width, pixels.Height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        target.Render(preview);
        var drawn = new byte[pixels.Width * pixels.Height * 4];
        target.CopyPixels(drawn, pixels.Width * 4, 0);
        double[] ground = [Backdrop.Colour.B, Backdrop.Colour.G, Backdrop.Colour.R, 0];
        return [.. drawn.Select((value, i) => i % 4 == 3 ? 0 : value * opacity + ground[i % 4] * (1 - drawn[i - i % 4 + 3] * opacity / 255))];
    }

    private static double[] Pixels(Bitmap shown)
    {
        var data = shown.LockBits(new(0, 0, shown.Width, shown.Height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var bytes = new byte[shown.Width * shown.Height * 4];
        Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        shown.UnlockBits(data);
        return [.. bytes.Select((value, i) => i % 4 == 3 ? 0.0 : value)];
    }
}
