namespace MusicVisualizer.Core;

/// <summary>Fades the picture in with the first sound and out after a few seconds of silence.</summary>
public sealed class Presence
{
    private const double Patience = 5, FadeIn = 0.15, FadeOut = 0.6;
    private double _silentFor, _opacity;

    public float Opacity => (float)_opacity;

    public void Update(bool audible, double seconds)
    {
        _silentFor = audible ? 0 : _silentFor + seconds;
        if (audible) _opacity = Math.Min(1, _opacity + seconds / FadeIn);
        else if (_silentFor > Patience) _opacity = Math.Max(0, _opacity - seconds / FadeOut);
    }
}
