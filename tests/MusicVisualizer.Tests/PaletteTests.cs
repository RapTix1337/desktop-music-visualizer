using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class PaletteTests
{
    [Fact]
    public void Ends_match_the_first_and_last_colour()
    {
        Assert.Equal(new Rgb(0xff, 0xe2, 0x7a), Palette.Ember.At(0));
        Assert.Equal(new Rgb(0xf0, 0x43, 0x2f), Palette.Ember.At(1));
    }

    [Fact]
    public void Blend_moves_from_one_palette_to_the_other()
    {
        var other = new Palette([new Rgb(0, 0, 255), new Rgb(0, 0, 255)]);
        Assert.Equal(Palette.Ember.At(0.3), Palette.Blend(Palette.Ember, other, 0).At(0.3));
        Assert.Equal(other.At(0.3), Palette.Blend(Palette.Ember, other, 1).At(0.3));
    }

    [Theory]
    [InlineData(ColourName.Ice)]
    [InlineData(ColourName.Ember)]
    [InlineData(ColourName.White)]
    public void Fixed_colours_are_bright_and_differ(ColourName name)
    {
        var palette = Palette.Fixed(name)!;
        Assert.All(Steps(palette), c => Assert.True(c.Lightness >= 0.6, $"{c} is too dark"));
        Assert.All(Enum.GetValues<ColourName>().Where(o => o != name).Select(Palette.Fixed).OfType<Palette>(), o => Assert.NotEqual(Steps(o), Steps(palette)));
    }

    [Fact]
    public void Colours_of_the_cover_are_not_fixed() => Assert.Null(Palette.Fixed(ColourName.AlbumCover));

    [Fact]
    public void Shows_every_chosen_colour_exactly()
    {
        foreach (var colour in Grid())
        {
            Rgb[] stops = [new(9, 200, 77), colour, new(255, 0, 255)];
            var palette = new Palette(stops);
            Assert.Equal(stops, palette.Stops);
            Assert.Equal(stops, new[] { 0, 0.5, 1 }.Select(palette.At));
            Assert.Equal(colour, new Palette([colour]).At(0.7));
        }
    }

    [Fact]
    public void Colours_survive_the_colour_picker_and_the_file()
    {
        Assert.All(Grid(), c =>
        {
            Assert.Equal(c, Hsv.From(c).ToRgb());
            Assert.True(Rgb.TryParse(c.Hex, out var read));
            Assert.Equal(c, read);
        });
        Assert.Equal((0, 1, 1), Rounded(Hsv.From(new(255, 0, 0))));
        Assert.Equal((120, 1, 1), Rounded(Hsv.From(new(0, 255, 0))));
        Assert.Equal((240, 1, 0.5), Rounded(Hsv.From(new(0, 0, 128))));
        Assert.Equal((0, 0, 1), Rounded(Hsv.From(new(255, 255, 255))));
        Assert.Equal(new Rgb(255, 0, 0), new Hsv(360, 1, 1).ToRgb());

        static (double, double, double) Rounded(Hsv c) => (Math.Round(c.Hue), Math.Round(c.Saturation, 1), Math.Round(c.Value, 1));
    }

    [Theory]
    [InlineData("#7DF9d0", true)]
    [InlineData(" 7df9d0 ", true)]
    [InlineData("#7df9d", false)]
    [InlineData("#7df9d00", false)]
    [InlineData("#7df9dg", false)]
    [InlineData("+7df9d", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_whole_colours_are_read(string? text, bool good)
    {
        Assert.Equal(good, Rgb.TryParse(text, out var colour));
        if (good) Assert.Equal(new Rgb(0x7d, 0xf9, 0xd0), colour);
    }

    private static IEnumerable<Rgb> Grid() => from r in Steps() from g in Steps() from b in Steps() select new Rgb(r, g, b);

    private static IEnumerable<byte> Steps() => Enumerable.Range(0, 18).Select(i => (byte)(i * 15));

    [Fact]
    public void Almost_black_cover_still_gives_bright_colours()
    {
        var palette = CoverPalette.From(Cover((900, 0x10, 0x10, 0x12), (124, 0x30, 0x08, 0x08)))!;
        Assert.All(Steps(palette), c => Assert.True(c.Lightness >= 0.6, $"{c} is too dark"));
        Assert.True(palette.At(0.5).R > palette.At(0.5).B + 40, "the red of the cover is lost");
    }

    [Fact]
    public void A_small_vivid_area_beats_a_large_grey_one()
    {
        var palette = CoverPalette.From(Cover((800, 0x80, 0x80, 0x80), (224, 0x10, 0x50, 0xe0)))!;
        Assert.Contains(Steps(palette), c => c.B > c.R + 60);
    }

    [Fact]
    public void Two_colour_cover_shows_both()
    {
        var palette = CoverPalette.From(Cover((512, 0xe0, 0x20, 0x20), (512, 0x20, 0x40, 0xe0)))!;
        Assert.Contains(Steps(palette), c => c.R > c.B + 60);
        Assert.Contains(Steps(palette), c => c.B > c.R + 60);
    }

    [Fact]
    public void Grey_cover_stays_neutral_and_bright()
    {
        var palette = CoverPalette.From(Cover((512, 0x20, 0x20, 0x20), (512, 0xa0, 0xa0, 0xa0)))!;
        Assert.All(Steps(palette), c =>
        {
            Assert.InRange(Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)), 0, 12);
            Assert.True(c.Lightness >= 0.6);
        });
    }

    [Fact]
    public void Same_cover_gives_the_same_colours()
    {
        var cover = Cover((300, 0xe0, 0x90, 0x20), (400, 0x20, 0x90, 0x60), (324, 0x60, 0x20, 0x90));
        Assert.Equal(Steps(CoverPalette.From(cover)!), Steps(CoverPalette.From(cover)!));
    }

    [Fact]
    public void Empty_cover_gives_nothing() => Assert.Null(CoverPalette.From([]));

    private static List<Rgb> Steps(Palette palette) => [.. Enumerable.Range(0, 21).Select(i => palette.At(i / 20.0))];

    private static byte[] Cover(params (int Count, byte R, byte G, byte B)[] areas) =>
        [.. areas.SelectMany(a => Enumerable.Repeat(new[] { a.R, a.G, a.B, (byte)255 }, a.Count)).SelectMany(x => x)];
}
