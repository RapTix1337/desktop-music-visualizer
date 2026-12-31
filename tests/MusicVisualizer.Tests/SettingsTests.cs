using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "mv-" + Guid.NewGuid().ToString("N"));
    private string File => Path.Combine(_folder, "settings.json");

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    [Fact]
    public void First_start_listens_to_Spotify()
    {
        Assert.Equal(new Settings { Program = "Spotify.exe", Visible = true }, Settings.Load(File));
    }

    [Fact]
    public void Saved_settings_come_back()
    {
        new Settings { Program = "brave.exe", Visible = false }.Save(File);
        Assert.Equal(new Settings { Program = "brave.exe", Visible = false }, Settings.Load(File));
    }

    [Fact]
    public void Look_and_place_come_back_exactly()
    {
        var settings = new Settings
        {
            Style = StyleName.Ring, Colours = ColourName.Ice, Spot = new(@"\\?\DISPLAY#AAA0001#5&1&0&UID1#{guid}", 1 / 3.0, 0.1),
            Size = new(601 / 1.25, 113 / 1.25), RingSize = new(300, 301),
        };
        settings.Save(File);
        Assert.Equal(settings, Settings.Load(File));
        Assert.Contains("\"Style\": \"Ring\"", System.IO.File.ReadAllText(File)); // readable, and safe against a changed order
    }

    [Fact]
    public void File_of_the_first_version_gets_the_new_defaults()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, "{ \"Program\": \"brave.exe\", \"Visible\": true }");
        var settings = Settings.Load(File);
        Assert.Equal(new Settings { Program = "brave.exe" }, settings);
        Assert.Equal((StyleName.Bars, ColourName.AlbumCover, null), (settings.Style, settings.Colours, settings.Spot));
        Assert.Equal((new FrameSize(480, 90), new FrameSize(220, 220)), (settings.SizeOf(StyleName.Wave), settings.SizeOf(StyleName.Ring)));
    }

    [Fact]
    public void Updates_come_automatically_until_the_user_switches_it_off()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, "{ \"Program\": \"brave.exe\", \"Visible\": true }"); // written before there were updates
        Assert.True(Settings.Load(File).AutomaticUpdates);
        (Settings.Load(File) with { AutomaticUpdates = false }).Save(File);
        Assert.Equal(new Settings { Program = "brave.exe", AutomaticUpdates = false }, Settings.Load(File));
    }

    [Fact]
    public void Song_infos_are_off_until_the_user_switches_them_on()
    {
        Directory.CreateDirectory(_folder);
        // written by version 1.0.1
        System.IO.File.WriteAllText(File, """
            { "Program": "brave.exe", "Visible": true, "Style": "Dots", "Colours": "Ice", "Themes": [], "ChosenTheme": null, "Sensitivity": 40,
              "Spot": { "Screen": "main", "X": 0.5, "Y": 1 }, "Size": { "Width": 600, "Height": 120 }, "RingSize": null, "AutomaticUpdates": false }
            """);
        var settings = Settings.Load(File);
        Assert.Equal(new SongInfo { Layout = SongLayout.Off, Album = false, Progress = false, Backdrop = false, OnlyOnChange = false }, settings.Song);
        Assert.Equal(new Settings { Program = "brave.exe", Style = StyleName.Dots, Colours = ColourName.Ice, Sensitivity = 40, Spot = new("main", 0.5, 1), Size = new(600, 120), AutomaticUpdates = false, Themes = settings.Themes }, settings);

        var chosen = settings with { Song = new() { Layout = SongLayout.Beside, Album = true, Progress = true, Backdrop = true, OnlyOnChange = true } };
        chosen.Save(File);
        Assert.Equal(chosen.Song, Settings.Load(File).Song);
        System.IO.File.WriteAllText(File, """{ "Program": "brave.exe", "Song": null }""");
        Assert.Equal(new SongInfo(), Settings.Load(File).Song);
    }

    [Fact]
    public void Nothing_is_transparent_and_there_is_no_hotkey_until_the_user_wants_it()
    {
        Directory.CreateDirectory(_folder);
        // written by version 1.1.0
        System.IO.File.WriteAllText(File, """
            { "Program": "brave.exe", "Visible": false, "Style": "Ring", "Colours": "White", "Themes": [], "ChosenTheme": null, "Sensitivity": null,
              "Spot": { "Screen": "main", "X": 0.9, "Y": 0.8 }, "Size": null, "RingSize": { "Width": 423, "Height": 379 },
              "Song": { "Layout": "Card", "Album": true, "Progress": true, "Backdrop": false, "OnlyOnChange": false }, "AutomaticUpdates": true }
            """);
        var settings = Settings.Load(File);
        Assert.Equal(new Settings
        {
            Program = "brave.exe", Visible = false, Style = StyleName.Ring, Colours = ColourName.White, Spot = new("main", 0.9, 0.8), RingSize = new(423, 379),
            Song = new() { Layout = SongLayout.Card, Album = true, Progress = true }, Transparency = 0, TransparentSong = true, Hotkey = null,
        }, settings);

        var chosen = settings with { Transparency = 60, TransparentSong = false, Hotkey = Hotkey.Parse("Ctrl+Shift+F9") };
        chosen.Save(File);
        Assert.Equal(chosen, Settings.Load(File));
        Assert.Contains("+F9\"", System.IO.File.ReadAllText(File)); // readable
        (chosen with { Hotkey = null }).Save(File);
        Assert.Null(Settings.Load(File).Hotkey);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(90, 90)]
    [InlineData(100, 90)] // the picture must never vanish completely
    public void Transparency_stays_within_its_limits(int written, int used)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, $"{{ \"Program\": \"brave.exe\", \"Transparency\": {written} }}");
        Assert.Equal(new Settings { Program = "brave.exe", Transparency = used }, Settings.Load(File));
    }

    [Theory]
    [InlineData("\"Ctrl+Nothing\"")]
    [InlineData("\"Ctrl+C\"")] // would lock it for all programs
    [InlineData("\"\\uD800\"")]
    [InlineData("\"\"")]
    [InlineData("7")]
    [InlineData("{ \"Key\": [1, 2] }")]
    public void Unusable_hotkey_is_the_only_thing_lost(string hotkey)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, $"{{ \"Program\": \"brave.exe\", \"Hotkey\": {hotkey}, \"Style\": \"Wave\" }}");
        Assert.Equal(new Settings { Program = "brave.exe", Style = StyleName.Wave }, Settings.Load(File));
    }

    [Fact]
    public void Ring_has_a_size_of_its_own()
    {
        var settings = new Settings().WithSize(StyleName.Ring, new(300, 300)).WithSize(StyleName.Dots, new(700, 120));
        Assert.Equal(new FrameSize(300, 300), settings.SizeOf(StyleName.Ring));
        Assert.Equal(new FrameSize(700, 120), settings.SizeOf(StyleName.Bars));
    }

    [Fact]
    public void File_in_use_for_a_moment_is_not_mistaken_for_a_damaged_one()
    {
        var settings = new Settings { Program = "brave.exe" };
        settings.Save(File);
        var busy = new FileStream(File, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        _ = Task.Delay(200).ContinueWith(_ => busy.Dispose());
        Assert.Equal(settings, Settings.Load(File));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("null")]
    [InlineData("{ \"Program\": null }")]
    [InlineData("{ \"Program\": \"brave.exe\", \"Style\": \"Fireworks\" }")]
    [InlineData("{ \"Program\": \"brave.exe\", \"Style\": 17 }")]
    [InlineData("{ \"Program\": \"  \" }")]
    public void Unusable_file_means_defaults(string content)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, content);
        Assert.Equal(new Settings(), Settings.Load(File));
    }

    [Fact]
    public void Own_themes_and_the_sensitivity_come_back_exactly()
    {
        var settings = new Settings { Colours = ColourName.Ice, Sensitivity = 63 }
            .WithTheme(new("Lagoon", [new(0x7d, 0xf9, 0xd0), new(0x2b, 0xb7, 0xff)])).WithTheme(new("Café \"7\" <b>", [new(1, 2, 3)]));
        settings.Save(File);
        var again = Settings.Load(File);
        Assert.Equal(63, again.Sensitivity);
        Assert.Equal("Café \"7\" <b>", again.ChosenTheme);
        Assert.Equal(settings.Themes.Select(Text), again.Themes.Select(Text));
        Assert.Contains("\"#7df9d0\"", System.IO.File.ReadAllText(File)); // readable
        Assert.Equal([new Rgb(1, 2, 3)], again.PaletteWith(Palette.Ember).Stops);
    }

    [Fact]
    public void File_without_own_themes_keeps_its_colours_and_adapts_to_the_volume()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, """{ "Program": "Spotify.exe", "Visible": true, "Style": "Dots", "Colours": "Ice", "Spot": null, "Size": null, "RingSize": null }""");
        var settings = Settings.Load(File);
        Assert.Equal(new Settings { Style = StyleName.Dots, Colours = ColourName.Ice }, settings);
        Assert.Equal((0, null, null), (settings.Themes.Count, settings.ChosenTheme, settings.Sensitivity));
        Assert.Same(Palette.Fixed(ColourName.Ice), settings.PaletteWith(Palette.Ember));
    }

    [Fact]
    public void Damaged_theme_is_the_only_thing_lost()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, """
            { "Program": "brave.exe", "Style": "Ring", "Colours": "White", "ChosenTheme": "Broken", "Sensitivity": 400, "Themes": [
              { "Name": "Good", "Colours": ["#102030"] }, { "Name": "Broken", "Colours": ["#10203"] }, { "Name": "No colours", "Colours": [] }, { "Name": "Nothing" },
              { "Name": "Too many", "Colours": ["#000000","#000000","#000000","#000000","#000000","#000000"] }, { "Colours": ["#102030"] }, { "Name": " ", "Colours": ["#102030"] },
              { "Name": 5, "Colours": 6 }, { "Name": "Number", "Colours": [7] }, 8, null,
              { "Name": "Half \uD800", "Colours": ["#102030"] }, { "Name": "Half a colour", "Colours": ["\uD800"] }, { "Name": "good", "Colours": ["#AABBCC", "#000000"] } ] }
            """);
        var settings = Settings.Load(File);
        Assert.Equal(["Good #102030", "good 2 #aabbcc #000000"], settings.Themes.Select(Text));
        Assert.Equal(("brave.exe", StyleName.Ring, ColourName.White, null, 100), (settings.Program, settings.Style, settings.Colours, settings.ChosenTheme, settings.Sensitivity));
        Assert.Same(Palette.Fixed(ColourName.White), settings.PaletteWith(Palette.Ember));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("{ \"Name\": \"x\" }")]
    public void Themes_that_are_no_list_are_no_themes(string themes)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File, $"{{ \"Program\": \"brave.exe\", \"Themes\": {themes}, \"Style\": \"Wave\" }}");
        Assert.Equal(new Settings { Program = "brave.exe", Style = StyleName.Wave }, Settings.Load(File));
    }

    [Fact]
    public void Themes_are_added_changed_and_removed()
    {
        var one = new Settings { Colours = ColourName.Ice }.WithTheme(new("A", [new(1, 1, 1)])).WithTheme(new("B", [new(2, 2, 2)]));
        Assert.Equal(["A #010101", "B #020202"], one.Themes.Select(Text));
        Assert.Equal("B", one.ChosenTheme);

        var changed = one.WithTheme(new("C", [new(3, 3, 3), new(4, 4, 4)]), instead: "A");
        Assert.Equal(["C #030303 #040404", "B #020202"], changed.Themes.Select(Text)); // keeps its place
        Assert.Equal("C", changed.ChosenTheme);

        var removed = changed.WithoutTheme("C");
        Assert.Equal(["B #020202"], removed.Themes.Select(Text));
        Assert.Equal((null, ColourName.AlbumCover), (removed.ChosenTheme, removed.Colours));
    }

    [Theory]
    [InlineData("Sunset", "Sunset 3")]   // there are two already
    [InlineData("SUNSET", "SUNSET 3")]
    [InlineData("  Dawn ", "Dawn")]
    [InlineData("   ", "Theme")]
    [InlineData("ice", "ice 2")]         // also not mistaken for the fixed ones
    [InlineData("Album cover", "Album cover 2")]
    [InlineData("A name with too many letters", "A name with too many let")]
    [InlineData("Exactly twenty-four long", "Exactly twenty-four lo 2")]
    public void Names_are_short_and_never_the_same(string wanted, string given)
    {
        var settings = new Settings();
        foreach (var name in new[] { "Sunset", "Sunset", "Exactly twenty-four long" }) settings = settings.WithTheme(new(name, [new(1, 1, 1)]));
        Assert.Equal(given, settings.WithTheme(new(wanted, [new(1, 1, 1)])).ChosenTheme);
    }

    [Fact]
    public void Theme_may_keep_its_name_when_it_is_changed()
    {
        var settings = new Settings().WithTheme(new("Sunset", [new(1, 1, 1)])).WithTheme(new("sunset", [new(2, 2, 2)]), instead: "Sunset");
        Assert.Equal(["sunset #020202"], settings.Themes.Select(Text));
    }

    private static string Text(Theme theme) => $"{theme.Name} {string.Join(' ', theme.Colours.Select(c => c.Hex))}";
}
