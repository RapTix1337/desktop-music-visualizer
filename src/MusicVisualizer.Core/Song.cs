using System.Text;

namespace MusicVisualizer.Core;

public enum SongLayout { Off, Line, Card, Beside }

/// <summary>What the user wants to read about the current song.</summary>
public sealed record SongInfo
{
    public SongLayout Layout { get; init; }
    public bool Album { get; init; }
    public bool Progress { get; init; }

    /// <summary>A dark plate behind everything, for restless wallpapers.</summary>
    public bool Backdrop { get; init; }

    /// <summary>For a few seconds whenever another song begins, instead of all the time.</summary>
    public bool OnlyOnChange { get; init; }
}

/// <summary>What the chosen program plays, as it tells Windows. Artist and album may be empty.</summary>
public sealed record Song(string Title, string Artist, string Album)
{
    private const int Longest = 300; // much more than fits; a web page can send anything

    /// <summary>What stands in while nothing plays, so that the user sees what the settings do.</summary>
    public static Song Sample { get; } = new("Song title", "Artist", "Album");

    /// <summary>Null without a title, because then there is nothing to show.</summary>
    public static Song? From(string? title, string? artist, string? album) =>
        Row(title) is { Length: > 0 } row ? new(row, Row(artist), Row(album)) : null;

    public string SecondRow(bool withAlbum) => string.Join(" · ", new[] { Artist, withAlbum ? Album : "" }.Where(t => t.Length > 0));

    private static string Row(string? text)
    {
        var row = new StringBuilder();
        foreach (var rune in (text ?? "").EnumerateRunes())
        {
            if (row.Length >= Longest) break;
            if (!Rune.IsControl(rune) && !Rune.IsWhiteSpace(rune)) row.Append(rune);
            else if (row.Length > 0 && row[^1] != ' ') row.Append(' ');
        }
        return row.ToString().TrimEnd();
    }
}

/// <summary>Where a song is. Windows only says so now and then; in between, the clock carries it on.</summary>
/// <param name="Position">In seconds, at the time it was told.</param>
/// <param name="Length">In seconds, more than 0.</param>
/// <param name="Speed">1 for normal speed.</param>
public readonly record struct SongPosition(double Position, double Length, bool Running, double Speed, DateTimeOffset Told)
{
    /// <summary>Null if a program does not tell the length, or none that means anything, as for a live broadcast.</summary>
    public static SongPosition? From(TimeSpan start, TimeSpan end, TimeSpan position, bool running, double? speed, DateTimeOffset told)
    {
        // without a time of its own it was never really told
        if (end <= start || start < TimeSpan.Zero || end > TimeSpan.FromDays(1) || told.Year < 2000) return null;
        return new((position - start).TotalSeconds, (end - start).TotalSeconds, running, speed is > 0 and < 100 ? speed.Value : 1, told);
    }

    /// <summary>From 0 at the beginning to 1 at the end.</summary>
    public double ShareAt(DateTimeOffset now)
    {
        var position = Position + (Running ? Math.Max(0, (now - Told).TotalSeconds) * Speed : 0);
        return double.IsNaN(position) ? 0 : Math.Clamp(position / Length, 0, 1);
    }
}
