namespace MusicVisualizer.Core;

/// <param name="File">File name of the main process, such as "Spotify.exe".</param>
/// <param name="ProcessId">A running main process, or null if the program is not running.</param>
/// <param name="Level">Current loudness from 0 to 1.</param>
public sealed record AudibleProgram(string File, int? ProcessId, float Level);

public static class AudiblePrograms
{
    /// <summary>The program chosen at first, then every other one that has made sound since the list was opened.</summary>
    /// <param name="seen">Remembers the entries and their order between calls, so that nothing moves or vanishes under the mouse.</param>
    public static IReadOnlyList<AudibleProgram> List(IReadOnlyCollection<ProcessEntry> all, IEnumerable<(int ProcessId, float Peak)> sessions,
        string chosen, IList<string> seen, int ownId)
    {
        if (!seen.Contains(chosen, StringComparer.OrdinalIgnoreCase)) seen.Insert(0, chosen);
        var files = all.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().File);
        var levels = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (var (processId, peak) in sessions)
        {
            var root = ProcessTree.RootOf(all, processId);
            if (root == ownId || !files.TryGetValue(root, out var file)) continue;
            levels[file] = Math.Max(peak, levels.GetValueOrDefault(file));
            if (!seen.Contains(file, StringComparer.OrdinalIgnoreCase)) seen.Add(file);
        }
        return [.. seen.Select(file => new AudibleProgram(file, ProcessTree.Roots(all, file) is [var id, ..] ? id : null, levels.GetValueOrDefault(file)))];
    }
}
