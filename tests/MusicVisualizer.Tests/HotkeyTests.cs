using MusicVisualizer.Core;

namespace MusicVisualizer.Tests;

public class HotkeyTests
{
    private const int Pause = 0x13, PageUp = 0x21, Left = 0x25, Delete = 0x2E, D7 = 0x37, E = 0x45, Windows = 0x5B, Num5 = 0x65, F1 = 0x70, F9 = 0x78, F12 = 0x7B, F24 = 0x87, ScrollLock = 0x91, Comma = 0xBC;

    [Theory]
    [InlineData(false, false, false, F9, "F9")]
    [InlineData(true, false, true, F9, "Ctrl+Shift+F9")]
    [InlineData(false, true, false, F24, "Alt+F24")]
    [InlineData(false, false, false, Pause, "Pause")]
    [InlineData(false, false, true, ScrollLock, "Shift+Scroll Lock")]
    [InlineData(true, true, false, E, "Ctrl+Alt+E")]
    [InlineData(true, true, true, D7, "Ctrl+Alt+Shift+7")]
    [InlineData(true, true, false, Num5, "Ctrl+Alt+Num 5")]
    [InlineData(true, true, false, PageUp, "Ctrl+Alt+Page Up")]
    [InlineData(true, true, false, Left, "Ctrl+Alt+Left")]
    public void Name_can_be_read_and_written(bool ctrl, bool alt, bool shift, int key, string name)
    {
        var hotkey = new Hotkey(ctrl, alt, shift, key);
        Assert.Null(hotkey.Fault);
        Assert.Equal(name, hotkey.ToString());
        Assert.Equal(hotkey, Hotkey.Parse(name));
        Assert.Equal(hotkey, Hotkey.Parse(name.ToLowerInvariant().Replace("+", " + ")));
    }

    /// <summary>It counts in all of Windows, so it must not take away what is needed everywhere.</summary>
    [Theory]
    [InlineData(true, false, false, 'C', HotkeyFault.NeedsCtrlAlt)] // copying
    [InlineData(true, false, true, Left, HotkeyFault.NeedsCtrlAlt)] // selecting a word
    [InlineData(false, true, true, 'V', HotkeyFault.NeedsCtrlAlt)]
    [InlineData(false, false, false, E, HotkeyFault.NeedsCtrlAlt)]
    [InlineData(false, false, false, Num5, HotkeyFault.NeedsCtrlAlt)]
    [InlineData(false, false, false, F12, HotkeyFault.Reserved)]
    [InlineData(true, true, true, F12, HotkeyFault.Reserved)]
    [InlineData(true, true, false, Delete, HotkeyFault.UnusableKey)]
    [InlineData(true, true, false, Windows, HotkeyFault.UnusableKey)]
    [InlineData(true, true, false, Comma, HotkeyFault.UnusableKey)]
    [InlineData(true, true, false, 0, HotkeyFault.UnusableKey)]
    public void What_is_needed_elsewhere_is_refused(bool ctrl, bool alt, bool shift, int key, HotkeyFault fault) =>
        Assert.Equal(fault, new Hotkey(ctrl, alt, shift, key).Fault);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("+")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+Alt+")]
    [InlineData("Ctrl+Alt+Delete")]
    [InlineData("Ctrl+C")]
    [InlineData("F12")]
    [InlineData("Win+F9")]
    [InlineData("Ctrl+Ctrl+F9")]
    [InlineData("F9+Ctrl")]
    [InlineData("F9 F10")]
    public void Unusable_names_are_no_hotkey(string? name) => Assert.Null(Hotkey.Parse(name));

    [Fact]
    public void Every_key_has_a_name_of_its_own()
    {
        var usable = Enumerable.Range(0, 256).Select(key => new Hotkey(true, true, false, key)).Where(h => h.Fault is null).ToList();
        Assert.Equal(26 + 10 + 23 + 10 + 11, usable.Count); // letters, digits, F1 to F24 without F12, digits on the right, the others
        Assert.All(usable, h => Assert.Equal(h, Hotkey.Parse(h.ToString())));
        Assert.Contains(usable, h => h.Key == F1);
    }
}
