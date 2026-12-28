using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;
using MusicVisualizer.App;
using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

/// <summary>When a program counts as one that starts with Windows.</summary>
public class StartEntryTests
{
    private const string Program = @"D:\My Programs\MusicVisualizer.exe";
    private static readonly byte[] Allowed = [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], SwitchedOff = [3, 0, 0, 0, 0xC0, 0x1C, 0xE4, 0xF1, 0x2B, 0xBC, 0xDB, 1];

    [Fact]
    public void The_path_is_in_quotes_because_it_may_contain_spaces() =>
        Assert.Equal("\"D:\\My Programs\\MusicVisualizer.exe\"", StartEntry.CommandFor(Program));

    [Fact]
    public void Without_an_entry_it_does_not_start()
    {
        Assert.False(new StartEntry(null, null).Starts(Program));
        Assert.False(new StartEntry(null, Allowed).Starts(Program)); // what is left of an entry that has been removed
    }

    [Fact]
    public void With_an_entry_it_starts()
    {
        Assert.True(new StartEntry(StartEntry.CommandFor(Program), null).Starts(Program));
        Assert.True(new StartEntry(StartEntry.CommandFor(Program), Allowed).Starts(Program));
        Assert.True(new StartEntry(StartEntry.CommandFor(Program), []).Starts(Program));
        Assert.True(new StartEntry(StartEntry.CommandFor(Program.ToUpperInvariant()), null).Starts(Program));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(7)]
    public void Switched_off_in_the_task_manager_it_does_not_start(byte mark)
    {
        Assert.False(new StartEntry(StartEntry.CommandFor(Program), SwitchedOff).Starts(Program));
        Assert.False(new StartEntry(StartEntry.CommandFor(Program), [mark]).Starts(Program));
    }

    [Theory]
    [InlineData(@"""D:\Elsewhere\MusicVisualizer.exe""")]
    [InlineData(@"""D:\My Programs\MusicVisualizer.exe"" --settings other.json")]
    [InlineData(@"D:\My Programs\MusicVisualizer.exe")] // Windows might run D:\My.exe
    [InlineData("")]
    public void An_entry_for_something_else_does_not_count(string command)
    {
        Assert.False(new StartEntry(command, null).Starts(Program));
        Assert.False(new StartEntry(command, null).BelongsTo(Program));
    }

    [Fact]
    public void An_entry_belongs_to_its_program_even_if_it_is_switched_off()
    {
        Assert.True(new StartEntry(StartEntry.CommandFor(Program), null).BelongsTo(Program));
        Assert.True(new StartEntry(StartEntry.CommandFor(Program), SwitchedOff).BelongsTo(Program));
        Assert.False(new StartEntry(null, SwitchedOff).BelongsTo(Program));
    }
}

/// <summary>Reading and writing the entry, in a place of its own: these tests never touch what really starts with Windows.</summary>
public class AutostartTests : IDisposable
{
    private const string Program = @"D:\My Programs\MusicVisualizer.exe", Name = "MusicVisualizer";
    private static readonly byte[] SwitchedOff = [3, 0, 0, 0, 0xC0, 0x1C, 0xE4, 0xF1, 0x2B, 0xBC, 0xDB, 1];

    private readonly TestStart _place = new();

    public void Dispose() => _place.Dispose();

    [Fact]
    public void Looking_does_not_write_anything()
    {
        Assert.False(_place.For(Program).On);
        Assert.Null(Registry.CurrentUser.OpenSubKey(_place.Path));
    }

    [Fact]
    public void Switching_on_adds_one_entry_and_switching_off_removes_it()
    {
        _place.Commands.SetValue("Other", "other.exe /quiet");
        _place.Marks.SetValue("Other", SwitchedOff);
        var start = _place.For(Program);

        start.Set(true);
        Assert.True(start.On);
        Assert.Equal([Name, "Other"], _place.Commands.GetValueNames().Order());
        Assert.Equal("\"D:\\My Programs\\MusicVisualizer.exe\"", _place.Commands.GetValue(Name));
        Assert.Equal(RegistryValueKind.String, _place.Commands.GetValueKind(Name));

        start.Set(false);
        Assert.False(start.On);
        Assert.Equal(["Other"], _place.Commands.GetValueNames());
        Assert.Equal("other.exe /quiet", _place.Commands.GetValue("Other"));
        Assert.Equal(["Other"], _place.Marks.GetValueNames());
        Assert.Equal(SwitchedOff, _place.Marks.GetValue("Other"));

        start.Set(false); // nothing left to remove
        Assert.False(start.On);
    }

    [Fact]
    public void Switched_off_in_the_task_manager_it_can_be_switched_on_again()
    {
        var start = _place.For(Program);
        start.Set(true);
        _place.Marks.SetValue(Name, SwitchedOff);
        Assert.False(start.On);

        start.Set(true);
        Assert.True(start.On);
        Assert.Null(_place.Marks.GetValue(Name));

        _place.Marks.SetValue(Name, SwitchedOff);
        start.Set(false);
        Assert.Empty(_place.Marks.GetValueNames());
        Assert.Empty(_place.Commands.GetValueNames());
    }

    [Fact]
    public void Another_copy_of_the_program_takes_over_the_entry()
    {
        var old = _place.For(@"C:\Downloads\MusicVisualizer.exe");
        old.Set(true);
        var start = _place.For(Program);
        Assert.False(start.On);

        start.Set(true);
        Assert.True(start.On);
        Assert.False(old.On);
        Assert.Equal([Name], _place.Commands.GetValueNames());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Removing_the_program_removes_its_entry(bool switchedOff)
    {
        _place.Commands.SetValue("Other", "other.exe /quiet");
        var start = _place.For(Program);
        start.Set(true);
        if (switchedOff) _place.Marks.SetValue(Name, SwitchedOff);
        start.Forget();
        Assert.Equal(["Other"], _place.Commands.GetValueNames());
        Assert.Empty(_place.Marks.GetValueNames());
    }

    [Fact]
    public void Removing_the_program_leaves_the_entry_of_another_copy_alone()
    {
        const string other = "\"C:\\Downloads\\MusicVisualizer.exe\"";
        _place.Commands.SetValue(Name, other);
        _place.Marks.SetValue(Name, SwitchedOff);
        _place.For(Program).Forget();
        Assert.Equal(other, _place.Commands.GetValue(Name));
        Assert.Equal(SwitchedOff, _place.Marks.GetValue(Name));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void If_windows_refuses_a_part_nothing_changes(bool refuseCommands, bool refuseMarks)
    {
        const string old = "\"C:\\Downloads\\MusicVisualizer.exe\"";
        _place.Commands.SetValue(Name, old);
        _place.Marks.SetValue(Name, SwitchedOff);
        var start = _place.For(Program);
        foreach (var on in new[] { true, false })
        {
            using (refuseCommands ? Refuse(_place.Commands) : null)
            using (refuseMarks ? Refuse(_place.Marks) : null)
                start.Set(on);
            Assert.False(start.On);
            Assert.Equal(old, _place.Commands.GetValue(Name));
            Assert.Equal(SwitchedOff, _place.Marks.GetValue(Name));
        }
    }

    [Fact]
    public void If_windows_refuses_to_remove_the_entry_it_stays_on()
    {
        var start = _place.For(Program);
        start.Set(true);
        using (Refuse(_place.Commands)) start.Set(false);
        Assert.True(start.On);
    }

    /// <summary>Forbids to write there until it is disposed.</summary>
    public static IDisposable Refuse(RegistryKey key)
    {
        var rule = new RegistryAccessRule(WindowsIdentity.GetCurrent().User!, RegistryRights.SetValue, AccessControlType.Deny);
        var rights = key.GetAccessControl();
        rights.AddAccessRule(rule);
        key.SetAccessControl(rights);
        return new Allowed(() =>
        {
            rights.RemoveAccessRule(rule);
            key.SetAccessControl(rights);
        });
    }

    private sealed class Allowed(Action again) : IDisposable
    {
        public void Dispose() => again();
    }
}

/// <summary>Stands in for the place where Windows looks up what to start. Gone after the test.</summary>
internal sealed class TestStart : IDisposable
{
    public string Path { get; } = $@"Software\MusicVisualizer-Test-{Guid.NewGuid():N}";

    /// <summary>What Windows would start.</summary>
    public RegistryKey Commands => Registry.CurrentUser.CreateSubKey(Path + @"\Run");

    /// <summary>What the task manager would have noted about it.</summary>
    public RegistryKey Marks => Registry.CurrentUser.CreateSubKey(Path + @"\Explorer\StartupApproved\Run");

    public Autostart For(string program) => new(program, Path);

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);
}
