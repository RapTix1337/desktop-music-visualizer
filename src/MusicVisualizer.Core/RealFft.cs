namespace MusicVisualizer.Core;

/// <summary>Magnitudes of a real signal. Packs it into a complex transform of half the length.</summary>
internal sealed class RealFft
{
    private readonly int _half;
    private readonly float[] _cos, _sin, _re, _im;

    public RealFft(int size)
    {
        if (size < 4 || (size & (size - 1)) != 0) throw new ArgumentException("Size must be a power of two.", nameof(size));
        _half = size / 2;
        (_re, _im) = (new float[_half], new float[_half]);
        (_cos, _sin) = (new float[_half], new float[_half]);
        for (var k = 0; k < _half; k++) (_sin[k], _cos[k]) = ((float, float))Math.SinCos(-2 * Math.PI * k / size);
    }

    /// <param name="input">The whole signal; its length is the transform size.</param>
    /// <param name="magnitudes">Bins from 0 up to, but not including, the Nyquist frequency.</param>
    public void Magnitudes(ReadOnlySpan<float> input, Span<float> magnitudes)
    {
        for (var i = 0; i < _half; i++) (_re[i], _im[i]) = (input[2 * i], input[2 * i + 1]);
        Transform();
        magnitudes[0] = MathF.Abs(_re[0] + _im[0]);
        for (var k = 1; k < _half; k++)
        {
            var m = _half - k;
            float evenRe = (_re[k] + _re[m]) / 2, evenIm = (_im[k] - _im[m]) / 2;
            float oddRe = (_im[k] + _im[m]) / 2, oddIm = (_re[m] - _re[k]) / 2;
            var re = evenRe + oddRe * _cos[k] - oddIm * _sin[k];
            var im = evenIm + oddRe * _sin[k] + oddIm * _cos[k];
            magnitudes[k] = MathF.Sqrt(re * re + im * im);
        }
    }

    private void Transform()
    {
        float[] re = _re, im = _im;
        for (int i = 1, j = 0; i < _half; i++)
        {
            var bit = _half >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (re[i], re[j], im[i], im[j]) = (re[j], re[i], im[j], im[i]);
        }
        for (var length = 2; length <= _half; length <<= 1)
        {
            int half = length / 2, step = 2 * _half / length;
            for (var start = 0; start < _half; start += length)
                for (var k = 0; k < half; k++)
                {
                    int a = start + k, b = a + half;
                    float c = _cos[k * step], s = _sin[k * step];
                    float x = re[b] * c - im[b] * s, y = re[b] * s + im[b] * c;
                    (re[b], im[b]) = (re[a] - x, im[a] - y);
                    (re[a], im[a]) = (re[a] + x, im[a] + y);
                }
        }
    }
}
