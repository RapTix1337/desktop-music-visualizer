namespace MusicVisualizer.Core;

/// <summary>Upright bars, bass on the left, each with a cap that falls slowly.</summary>
public sealed class BarsStyle : IStyle
{
    private const float NarrowestBar = 9, Fill = 0.94f, CapFallPerSecond = 0.42f;
    private readonly float[] _caps = new float[Bars.Count];

    public void Draw(ICanvas canvas, ReadOnlySpan<float> levels, float width, float height, double seconds)
    {
        var count = Math.Clamp((int)(width / NarrowestBar), 1, levels.Length);
        float slot = width / count, bar = slot * 0.66f, capHeight = Math.Max(2.5f, slot * 0.07f);
        for (var i = 0; i < count; i++)
        {
            var level = 0f;
            for (var j = i * levels.Length / count; j < (i + 1) * levels.Length / count; j++) level = Math.Max(level, levels[j]);
            _caps[i] = Math.Max(level, _caps[i] - CapFallPerSecond * (float)seconds);

            float x = i * slot + slot * 0.17f, colour = count == 1 ? 0 : i / (count - 1f);
            var barHeight = Math.Max(3, level * height * Fill);
            canvas.FillRoundedRectangle(x, height - barHeight, bar, barHeight, Math.Min(bar, barHeight) / 2, colour, 1);
            var capTop = height - Math.Max(6, _caps[i] * height * Fill) - capHeight * 2;
            canvas.FillRoundedRectangle(x, Math.Max(0, capTop), bar, capHeight, capHeight / 2, colour, 0.8f);
        }
    }
}
