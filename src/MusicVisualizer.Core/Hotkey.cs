using System.Text.Json;
using System.Text.Json.Serialization;

namespace MusicVisualizer.Core;

/// <summary>Why keys cannot be a hotkey.</summary>
public enum HotkeyFault { UnusableKey, Reserved, NeedsCtrlAlt }

/// <summary>Keys that work in all of Windows, so no other program gets them any more.</summary>
/// <param name="Key">The number Windows has for it.</param>
[JsonConverter(typeof(HotkeyConverter))]
public sealed record Hotkey(bool Ctrl, bool Alt, bool Shift, int Key)
{
    private const int F1 = 0x70, F12 = 0x7B, F24 = 0x87, Pause = 0x13, ScrollLock = 0x91;
    private static readonly Dictionary<int, string> Names = AllNames();

    /// <summary>Null if it can be used. Whether it is still free only Windows knows.</summary>
    public HotkeyFault? Fault =>
        Key == F12 ? HotkeyFault.Reserved // for debuggers
        : !Names.ContainsKey(Key) ? HotkeyFault.UnusableKey
        // the others are needed for typing, and with fewer keys for what every program knows, such as Ctrl+C
        : Key is >= F1 and <= F24 or Pause or ScrollLock || (Ctrl && Alt) ? null
        : HotkeyFault.NeedsCtrlAlt;

    public override string ToString() =>
        (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Names.GetValueOrDefault(Key, "?");

    /// <summary>The opposite of <see cref="ToString"/>. Null if it is not a hotkey that can be used.</summary>
    public static Hotkey? Parse(string? name)
    {
        var parts = (name ?? "").Split('+', StringSplitOptions.TrimEntries);
        var before = parts[..^1].ToHashSet(StringComparer.OrdinalIgnoreCase);
        var key = Names.FirstOrDefault(n => n.Value.Equals(parts[^1], StringComparison.OrdinalIgnoreCase)).Key;
        var hotkey = new Hotkey(before.Remove("Ctrl"), before.Remove("Alt"), before.Remove("Shift"), key);
        return before.Count == 0 && hotkey.Fault is null && hotkey.ToString().Count(c => c == '+') == parts.Length - 1 ? hotkey : null;
    }

    /// <summary>Short ones, as they are written on the keys, because together with the others they have to fit on a button.</summary>
    private static Dictionary<int, string> AllNames()
    {
        var names = new Dictionary<int, string>
        {
            [Pause] = "Pause", [0x21] = "PgUp", [0x22] = "PgDn", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2D] = "Insert", [ScrollLock] = "ScrLk",
        };
        for (var c = '0'; c <= '9'; c++) (names[c], names[0x60 + c - '0']) = (c.ToString(), $"Num {c}");
        for (var c = 'A'; c <= 'Z'; c++) names[c] = c.ToString();
        for (var key = F1; key <= F24; key++) if (key != F12) names[key] = $"F{key - F1 + 1}";
        return names;
    }
}

/// <summary>Writes the name. Whatever cannot be read is no hotkey, so that it does not cost the other settings.</summary>
internal sealed class HotkeyConverter : JsonConverter<Hotkey>
{
    public override Hotkey? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.String) return null;
        try { return Hotkey.Parse(document.RootElement.GetString()); }
        catch (InvalidOperationException) { return null; } // text with half a character
    }

    public override void Write(Utf8JsonWriter writer, Hotkey hotkey, JsonSerializerOptions options) =>
        writer.WriteRawValue($"\"{hotkey}\""); // the usual way would write the plus as a number
}
