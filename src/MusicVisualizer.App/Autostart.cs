using System.Security;
using Microsoft.Win32;
using MusicVisualizer.Core;

namespace MusicVisualizer.App;

/// <summary>Whether this program starts when the user signs in to Windows.</summary>
internal interface IAutostart
{
    bool On { get; }

    /// <summary>Windows may refuse; <see cref="On"/> tells what is true afterwards.</summary>
    void Set(bool on);
}

/// <summary>
/// Whether a program starts when the user signs in to Windows. Only Windows remembers it, never the settings,
/// because the user can also change it in the task manager.
/// </summary>
/// <param name="program">Full path of the program file.</param>
/// <param name="place">Where Windows looks, below the current user. Tests use a place of their own.</param>
internal sealed class Autostart(string program, string place = @"Software\Microsoft\Windows\CurrentVersion") : IAutostart
{
    private const string Name = "MusicVisualizer";

    private readonly string _commands = place + @"\Run", _marks = place + @"\Explorer\StartupApproved\Run";

    public bool On
    {
        get
        {
            try { return Entry.Starts(program); }
            catch (Exception e) when (Refused(e)) { return false; }
        }
    }

    /// <summary>Changes nothing at all if Windows does not allow all of it; <see cref="On"/> tells what is true afterwards.</summary>
    public void Set(bool on)
    {
        try
        {
            // The mark first: with a new command and an old mark it would look switched off, but could come to life much later.
            var mark = Read(_marks);
            if (mark is not null) Write(_marks, null);
            try { Write(_commands, on ? StartEntry.CommandFor(program) : null); }
            catch (Exception e) when (Refused(e))
            {
                if (mark is not null) Write(_marks, mark);
            }
        }
        catch (Exception e) when (Refused(e)) { }
    }

    /// <summary>For when the program is about to be removed. An entry of another copy stays as it is.</summary>
    public void Forget()
    {
        try { if (Entry.BelongsTo(program)) Set(false); }
        catch (Exception e) when (Refused(e)) { }
    }

    private StartEntry Entry => new(Read(_commands) as string, Read(_marks) as byte[]);

    private static bool Refused(Exception e) => e is UnauthorizedAccessException or SecurityException or IOException;

    private static object? Read(string place)
    {
        using var key = Registry.CurrentUser.OpenSubKey(place);
        return key?.GetValue(Name);
    }

    private static void Write(string place, object? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(place);
        if (value is not null) key.SetValue(Name, value);
        else
        {
            key.DeleteValue(Name, throwOnMissingValue: false);
            if (key.GetValue(Name) is not null) throw new IOException("Windows has not removed the value."); // .NET does not tell
        }
    }
}
