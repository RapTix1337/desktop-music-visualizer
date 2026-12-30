using System.Text.Json;
using System.Text.Json.Serialization;

namespace MusicVisualizer.Core;

/// <summary>What the user has chosen. A missing or damaged file means the defaults.</summary>
public sealed record Settings
{
    /// <summary>In percent. With more, the picture could no longer be found.</summary>
    public const int MostTransparency = 90;

    private static readonly FrameSize Usual = new(480, 90), UsualRing = new(220, 220);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter(allowIntegerValues: false) } };

    /// <summary>File name of the program to listen to.</summary>
    public string Program { get; init; } = "Spotify.exe";
    public bool Visible { get; init; } = true;
    public StyleName Style { get; init; }
    public ColourName Colours { get; init; }

    /// <summary>The user's own colours, each with a name of its own.</summary>
    [JsonConverter(typeof(ThemesConverter))]
    public IReadOnlyList<Theme> Themes { get; init; } = [];

    /// <summary>The name of the own theme in use, which goes before <see cref="Colours"/>; null for none.</summary>
    public string? ChosenTheme { get; init; }

    /// <summary>See <see cref="SpectrumAnalyzer.Sensitivity"/>.</summary>
    public int? Sensitivity { get; init; }

    /// <summary>Null as long as the user has not moved the picture.</summary>
    public Spot? Spot { get; init; }

    /// <summary>Null as long as the user has not changed the size.</summary>
    public FrameSize? Size { get; init; }

    /// <summary>The ring is as high as wide, so it has a size of its own.</summary>
    public FrameSize? RingSize { get; init; }

    public SongInfo Song { get; init; } = new();

    /// <summary>How far the desktop shines through the picture, from 0 to <see cref="MostTransparency"/> percent.</summary>
    public int Transparency { get; init; }

    /// <summary>Whether that also goes for the infos about the song.</summary>
    public bool TransparentSong { get; init; } = true;

    /// <summary>Hides the picture and shows it again, whatever program is in front. Null for none.</summary>
    public Hotkey? Hotkey { get; init; }

    /// <summary>Whether it may go online to look for a newer version, and installs what it has fetched when it starts.</summary>
    public bool AutomaticUpdates { get; init; } = true;

    public FrameSize SizeOf(StyleName style) => style == StyleName.Ring ? RingSize ?? UsualRing : Size ?? Usual;

    public Settings WithSize(StyleName style, FrameSize size) => style == StyleName.Ring ? this with { RingSize = size } : this with { Size = size };

    public Theme? Theme(string? name) => Themes.FirstOrDefault(t => Core.Theme.SameName(t.Name, name));

    /// <param name="cover">The colours of the album cover.</param>
    public Palette PaletteWith(Palette cover) => Theme(ChosenTheme)?.Palette ?? Palette.Fixed(Colours) ?? cover;

    /// <summary>Adds a theme, or puts it in the place of another one, and chooses it. Its name may get a number.</summary>
    public Settings WithTheme(Theme theme, string? instead = null)
    {
        var old = Theme(instead);
        var added = new Theme(Core.Theme.FreeName(theme.Name, Themes.Where(t => t != old)), theme.Colours);
        return this with { Themes = old is null ? [.. Themes, added] : [.. Themes.Select(t => t == old ? added : t)], ChosenTheme = added.Name };
    }

    /// <summary>Removes a theme and returns to the colours of the album cover.</summary>
    public Settings WithoutTheme(string name) =>
        this with { Themes = [.. Themes.Where(t => !Core.Theme.SameName(t.Name, name))], ChosenTheme = null, Colours = ColourName.AlbumCover };

    public static Settings Load(string path)
    {
        for (var tries = 1; ; tries++)
        {
            try
            {
                var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json);
                return string.IsNullOrWhiteSpace(settings?.Program) ? new() : settings with
                {
                    ChosenTheme = settings.Theme(settings.ChosenTheme)?.Name,
                    Song = settings.Song ?? new(),
                    Transparency = Math.Clamp(settings.Transparency, 0, MostTransparency),
                    Sensitivity = settings.Sensitivity is { } s ? Math.Clamp(s, 0, SpectrumAnalyzer.HighestSensitivity) : null,
                };
            }
            catch (IOException) when (tries < 20 && File.Exists(path))
            {
                Thread.Sleep(50); // in use, for example by a virus scanner; the next change would replace everything with the defaults
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return new();
            }
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var draft = path + ".tmp";
        File.WriteAllText(draft, JsonSerializer.Serialize(this, Json));
        File.Move(draft, path, overwrite: true);
    }
}
