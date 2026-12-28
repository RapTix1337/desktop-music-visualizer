using System.Text.Json;
using System.Text.Json.Serialization;

namespace MusicVisualizer.Core;

/// <summary>Colours the user has mixed.</summary>
public sealed class Theme(string name, IEnumerable<Rgb> colours)
{
    public const int MostColours = 5, LongestName = 24;
    private const string Nameless = "Theme";

    public string Name { get; } = name;

    /// <summary>One to <see cref="MostColours"/>, from left to right.</summary>
    public IReadOnlyList<Rgb> Colours { get; } = [.. colours];

    public Palette Palette => new(Colours);

    public static bool SameName(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>The wanted name, short enough and with a number behind it if it is taken.</summary>
    public static string FreeName(string wanted, IEnumerable<Theme> others)
    {
        wanted = wanted.Trim();
        if (wanted.Length == 0) wanted = Nameless;
        var taken = others.Select(t => t.Name).Concat(Enum.GetValues<ColourName>().Select(Palette.NameOf)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = Shorten(wanted, LongestName);
        for (var number = 2; taken.Contains(name); number++) name = Shorten(wanted, LongestName - $" {number}".Length) + $" {number}";
        return name;
    }

    private static string Shorten(string text, int length)
    {
        if (text.Length <= length) return text;
        if (char.IsHighSurrogate(text[length - 1])) length--; // not half an emoji
        return text[..length].TrimEnd();
    }
}

/// <summary>Reads what is usable and leaves out the rest, so that one damaged theme does not cost the other settings.</summary>
internal sealed class ThemesConverter : JsonConverter<IReadOnlyList<Theme>>
{
    public override bool HandleNull => true;

    public override IReadOnlyList<Theme> Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return [];
        var themes = new List<Theme>();
        foreach (var entry in document.RootElement.EnumerateArray())
            if (TryRead(entry) is { } theme) themes.Add(new(Theme.FreeName(theme.Name, themes), theme.Colours));
        if (themes.Count > 0) return themes;
        return []; // the same empty list as the default, so that settings can be compared
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<Theme> themes, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var theme in themes)
        {
            writer.WriteStartObject();
            writer.WriteString(nameof(Theme.Name), theme.Name);
            writer.WriteStartArray(nameof(Theme.Colours));
            foreach (var colour in theme.Colours) writer.WriteStringValue(colour.Hex);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static Theme? TryRead(JsonElement entry)
    {
        try { return ReadOne(entry); }
        catch (InvalidOperationException) { return null; } // text with half a character
    }

    private static Theme? ReadOne(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty(nameof(Theme.Name), out var name) || name.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(name.GetString()) || !entry.TryGetProperty(nameof(Theme.Colours), out var list) || list.ValueKind != JsonValueKind.Array
            || list.GetArrayLength() is 0 or > Theme.MostColours) return null;
        var colours = new List<Rgb>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || !Rgb.TryParse(item.GetString(), out var colour)) return null;
            colours.Add(colour);
        }
        return new(name.GetString()!, colours);
    }
}
