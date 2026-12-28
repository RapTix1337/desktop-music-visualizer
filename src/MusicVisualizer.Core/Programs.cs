namespace MusicVisualizer.Core;

public readonly record struct ProcessEntry(int Id, int ParentId, string File);

/// <summary>One run of a program. Windows reuses process numbers, the start time tells runs apart.</summary>
public sealed record Instance(int Id, long StartTime);

/// <summary>A program often plays through helper processes; its main process stands for all of them.</summary>
public static class ProcessTree
{
    public static IReadOnlyList<int> Roots(IReadOnlyCollection<ProcessEntry> all, string file)
    {
        var own = all.Where(p => Same(p.File, file)).ToList();
        var ids = own.Select(p => p.Id).ToHashSet();
        var roots = own.Where(p => !ids.Contains(p.ParentId)).Select(p => p.Id).Order().ToList();
        return roots.Count > 0 || own.Count == 0 ? roots : [ids.Min()];
    }

    public static int RootOf(IReadOnlyCollection<ProcessEntry> all, int id)
    {
        var byId = new Dictionary<int, ProcessEntry>();
        foreach (var p in all) byId[p.Id] = p;
        var seen = new HashSet<int>();
        while (seen.Add(id) && byId.TryGetValue(id, out var own) && byId.TryGetValue(own.ParentId, out var parent) && Same(own.File, parent.File)) id = parent.Id;
        return id;
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}

public static class TargetChoice
{
    /// <summary>Which run of the chosen program to listen to: the one with sound, otherwise the current, otherwise the oldest.</summary>
    public static Instance? Pick(IReadOnlyList<Instance> running, Instance? current, IReadOnlySet<int> withSound)
    {
        var kept = running.FirstOrDefault(r => r == current);
        if (kept is not null && withSound.Contains(kept.Id)) return kept;
        return running.FirstOrDefault(r => withSound.Contains(r.Id)) ?? kept ?? running.MinBy(r => r.StartTime);
    }
}

public static class MediaSessionMatch
{
    /// <summary>Whether a Windows media session, and so its cover, belongs to a program. In doubt it does not.</summary>
    /// <param name="sessionId">What the session reports, for example "Brave", "Spotify.exe" or a store app id.</param>
    /// <param name="appId">The store app id of the program, or null for an ordinary program.</param>
    public static bool Belongs(string sessionId, string file, string? appId)
    {
        if (appId is not null) return sessionId.Equals(appId, StringComparison.OrdinalIgnoreCase);
        var name = Path.GetFileNameWithoutExtension(file);
        return name.Length > 0 && sessionId.Split('.', '!', '_').Contains(name, StringComparer.OrdinalIgnoreCase);
    }
}
