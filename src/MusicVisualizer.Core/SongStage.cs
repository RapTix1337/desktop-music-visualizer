namespace MusicVisualizer.Core;

/// <summary>What is to be shown. Another <paramref name="Round"/> shows the same once more.</summary>
public sealed record SongCue(Song Song, SongLayout Layout, int Round);

/// <summary>Brings the infos in and out from picture to picture, and moves the style aside for them.</summary>
public sealed class SongStage
{
    private const double Moving = 0.4, TextFrom = 0.45, Brief = 5; // seconds, but the text only appears when so much of the way is done
    private SongCue? _shown;
    private Song? _last;
    private int _round;
    private double _amount, _way = 1, _seen;
    private bool _back;
    private Box _full, _from, _to;

    /// <summary>The part of the picture that the style gets.</summary>
    public Box Bars { get; private set; }

    /// <summary>Of the infos.</summary>
    public float Opacity => (float)Math.Max(0, (_amount - TextFrom) / (1 - TextFrom));

    /// <summary>The picture was hidden: whatever is wanted when it comes back is there at once, and nothing of what was seen before.</summary>
    public void ComeBack() => _back = true;

    /// <param name="briefly">Shows each song for a few seconds only. They count while this is called, so not while the picture is hidden.</param>
    /// <param name="full">The whole picture.</param>
    /// <param name="aside">What is left of it for the style beside the infos.</param>
    /// <returns>Whether the wanted infos are to be drawn. If not, the previous ones still are, on their way out.</returns>
    public bool Update(SongCue? wanted, bool briefly, Box full, Box aside, double seconds)
    {
        if (wanted is not null && (wanted.Song != _last || wanted.Round != _round)) (_last, _round, _seen) = (wanted.Song, wanted.Round, 0);
        var visible = wanted is not null && !(briefly && _seen >= Brief);
        // a cover that arrives later belongs to the same song and does not have to fade
        var current = _back || wanted?.Song == _shown?.Song && wanted?.Layout == _shown?.Layout || Opacity == 0;
        if (current) _shown = wanted;
        if (_back) _amount = visible ? 1 : 0;
        _amount = visible && current ? Math.Min(1, _amount + seconds / Moving) : Math.Max(visible ? TextFrom : 0, _amount - seconds / Moving);
        if (visible && current) _seen += seconds;

        var to = visible ? aside : full;
        if (full != _full || _back) (_full, _from, _to, _way) = (full, to, to, 1); // somebody pulls at the frame
        else if (to != _to) (_from, _to, _way) = (Bars, to, 0);
        _back = false;
        _way = Math.Min(1, _way + seconds / Moving);
        Bars = Box.Mix(_from, _to, (float)(_way * _way * (3 - 2 * _way)));
        return current;
    }
}
