namespace MusicVisualizer.Core;

/// <summary>
/// Decides when to read the cover, because that costs several times as much as everything else there is to ask about a song.
/// Covers often arrive later than the title, so after a change it is read every time for a while, and now and then later on.
/// </summary>
public sealed class CoverSchedule
{
    private const int Follow = 10, Rarely = 10; // times it is asked, so seconds
    private (string Program, Instance? Run, Song? Song)? _about;
    private int _sinceChange, _sinceRead;
    private bool _open;

    /// <summary>To be asked once for each look at the program. If it is true, <see cref="Done"/> has to follow once the cover has been read.</summary>
    /// <param name="offered">Whether the program has a cover at all.</param>
    /// <param name="have">Whether there is one from the last time that can be kept.</param>
    public bool Due(string program, Instance? run, Song? song, bool offered, bool have)
    {
        _sinceChange = _about == (program, run, song) ? _sinceChange + 1 : 0;
        _about = (program, run, song);
        _sinceRead++;
        if (!offered || have && !_open && _sinceChange > Follow && _sinceRead < Rarely) return false;
        return _open = true;
    }

    /// <summary>The cover has been read. Without this it is due again the next time.</summary>
    public void Done() => (_open, _sinceRead) = (false, 0);
}
