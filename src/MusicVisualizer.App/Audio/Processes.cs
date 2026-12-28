using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Audio;

/// <summary>Cheap questions about running programs; none needs administrator rights.</summary>
internal static unsafe class Processes
{
    public static IReadOnlyList<ProcessEntry> All()
    {
        using var snapshot = new SafeFileHandle(CreateToolhelp32Snapshot(2, 0), true);
        var all = new List<ProcessEntry>(400);
        if (snapshot.IsInvalid) return all;
        var entry = new Entry { Size = (uint)sizeof(Entry) };
        for (var more = Process32FirstW(snapshot, &entry); more; more = Process32NextW(snapshot, &entry))
            all.Add(new((int)entry.Id, (int)entry.ParentId, new string(entry.File)));
        return all;
    }

    /// <summary>The run with this number, or null if it has just ended.</summary>
    public static Instance? Find(int id)
    {
        using var process = Open(id);
        return !process.IsInvalid && GetProcessTimes(process, out var started, out _, out _, out _) ? new(id, started) : null;
    }

    public static string? Path(int id)
    {
        using var process = Open(id);
        var text = new StringBuilder(1024);
        var length = text.Capacity;
        return !process.IsInvalid && QueryFullProcessImageNameW(process, 0, text, ref length) ? text.ToString() : null;
    }

    /// <summary>The id of a store app, or null for an ordinary program.</summary>
    public static string? AppId(int id)
    {
        using var process = Open(id);
        var text = new StringBuilder(256);
        var length = text.Capacity;
        return !process.IsInvalid && GetApplicationUserModelId(process, ref length, text) == 0 ? text.ToString() : null;
    }

    private static SafeProcessHandle Open(int id) => new(OpenProcess(0x1000, false, id), true); // limited information only

    [StructLayout(LayoutKind.Sequential)]
    private struct Entry
    {
        public uint Size, Usage, Id;
        public nuint Heap;
        public uint Module, Threads, ParentId;
        public int Priority;
        public uint Flags;
        public fixed char File[260];
    }

    [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll")] private static extern bool Process32FirstW(SafeFileHandle snapshot, Entry* entry);
    [DllImport("kernel32.dll")] private static extern bool Process32NextW(SafeFileHandle snapshot, Entry* entry);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(SafeProcessHandle process, out long started, out long ended, out long kernel, out long user);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags, StringBuilder text, ref int length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(SafeProcessHandle process, ref int length, StringBuilder text);
}
