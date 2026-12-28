namespace MusicVisualizer.Core;

/// <summary>What Windows has noted about a program that starts when the user signs in.</summary>
/// <param name="Command">What is started, or null if there is no entry.</param>
/// <param name="Mark">Made by the task manager and the settings of Windows. Null if nobody has switched anything there yet; an odd first byte means switched off.</param>
public sealed record StartEntry(string? Command, byte[]? Mark)
{
    /// <summary>In quotes, because the path may contain spaces.</summary>
    public static string CommandFor(string program) => $"\"{program}\"";

    /// <summary>Whether Windows really starts exactly this program file.</summary>
    public bool Starts(string program) => BelongsTo(program) && (Mark is null or [] || Mark[0] % 2 == 0);

    /// <summary>Whether the entry is for exactly this program file, switched on or off.</summary>
    public bool BelongsTo(string program) => CommandFor(program).Equals(Command, StringComparison.OrdinalIgnoreCase);
}
