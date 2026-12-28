namespace MusicVisualizer.Core;

/// <summary>
/// Turns 48 kHz mono sound into one level from 0 to 1 per bar.
/// <see cref="Add"/> and <see cref="Update"/> may be called from different threads.
/// </summary>
public sealed class SpectrumAnalyzer
{
    public const int SampleRate = 48000, HighestSensitivity = 100;

    private const int Window = 4096;            // 85 ms: still separates bass notes, still follows a beat
    private const int Transform = 2 * Window;   // zero padding places a tone between two bins more exactly
    private const float Range = 44;             // dB between an empty and a full bar
    private const float Headroom = 3;           // dB between the usual peak and a full bar
    private const float TiltPerOctave = 4;      // music gets quieter towards the treble; this evens it out
    private const float QuietestReference = -95;
    private const float LeastSensitive = 10;    // dB of the usual peak that belongs to a sensitivity of 0
    private const int Automatic = -1;
    // -100 dB. The sound arrives already turned down by the volume controls, so real music can be very quiet.
    private const double SilenceRms = 1e-5;
    private const double ReferenceMemory = 2;   // seconds of silence before the loudness is learned anew

    private readonly Lock _gate = new();
    private readonly float[] _ring = new float[Window];
    private int _next;

    private readonly RealFft _fft = new(Transform);
    private readonly float[] _hann = new float[Window], _input = new float[Transform], _bins = new float[Window];
    private readonly float[] _tilt = new float[Bars.Count], _decibels = new float[Bars.Count], _levels = new float[Bars.Count];
    private float _reference;
    private bool _learned;                      // whether the reference comes from the music
    private double _silentFor, _heardFor;
    private volatile int _wanted = Automatic, _adaptedTo = HighestSensitivity / 2;

    public SpectrumAnalyzer()
    {
        for (var i = 0; i < Window; i++) _hann[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Window));
        for (var i = 0; i < Bars.Count; i++) _tilt[i] = (float)(TiltPerOctave * Math.Log2(Bars.Edge(i + 0.5) / 1000));
    }

    public void Add(ReadOnlySpan<float> mono)
    {
        if (mono.Length > Window) mono = mono[^Window..];
        lock (_gate)
        {
            var first = Math.Min(mono.Length, Window - _next);
            mono[..first].CopyTo(_ring.AsSpan(_next));
            mono[first..].CopyTo(_ring);
            _next = (_next + mono.Length) % Window;
        }
    }

    /// <summary>
    /// How easily the bars rise, from 0 to <see cref="HighestSensitivity"/>, one step for each dB. Then louder music makes higher bars.
    /// Null adapts to any volume, so that music always looks the same.
    /// </summary>
    public int? Sensitivity
    {
        get => _wanted is var wanted and not Automatic ? wanted : null;
        set => _wanted = value is { } wanted ? Math.Clamp(wanted, 0, HighestSensitivity) : Automatic;
    }

    /// <summary>The sensitivity in use, also the one it has adapted to. Fixing it to this value changes nothing in the picture.</summary>
    public int UsedSensitivity => Sensitivity ?? _adaptedTo;

    /// <summary>Whether there was anything but silence at the last <see cref="Update"/>.</summary>
    public bool Audible { get; private set; }

    /// <summary>Advances by the time since the last call. The result is valid until the next call.</summary>
    public ReadOnlySpan<float> Update(double seconds)
    {
        Audible = ReadWindow();
        if (Audible)
        {
            Measure();
            if (Sensitivity is { } wanted) (_reference, _learned) = (LeastSensitive - wanted, false);
            else
            {
                LearnLoudness(seconds);
                _adaptedTo = (int)Math.Clamp(MathF.Round(LeastSensitive - _reference), 0, HighestSensitivity);
            }
            _silentFor = 0;
        }
        else if ((_silentFor += seconds) > ReferenceMemory) _learned = false;

        float rise = Share(seconds, 0.016), fall = Share(seconds, 0.12);
        for (var i = 0; i < Bars.Count; i++)
        {
            var target = Audible ? Math.Clamp(1 + (_decibels[i] - _reference - Headroom) / Range, 0, 1) : 0;
            _levels[i] += (target - _levels[i]) * (target > _levels[i] ? rise : fall);
            if (target == 0 && _levels[i] < 0.002f) _levels[i] = 0;
        }
        return _levels;
    }

    private bool ReadWindow()
    {
        lock (_gate)
        {
            _ring.AsSpan(_next).CopyTo(_input);
            _ring.AsSpan(0, _next).CopyTo(_input.AsSpan(Window - _next));
        }
        double energy = 0;
        for (var i = 0; i < Window; i++)
        {
            energy += (double)_input[i] * _input[i];
            _input[i] *= _hann[i];
        }
        return double.IsFinite(energy) && Math.Sqrt(energy / Window) > SilenceRms; // a broken sample counts as silence
    }

    private void Measure()
    {
        _fft.Magnitudes(_input, _bins);
        for (var bar = 0; bar < Bars.Count; bar++)
        {
            const double binsPerHz = (double)Transform / SampleRate;
            double low = Bars.Edge(bar) * binsPerHz, high = Bars.Edge(bar + 1) * binsPerHz;
            var peak = Math.Max(Between(low), Between((low + high) / 2));
            for (var bin = (int)Math.Ceiling(low); bin < high; bin++) peak = Math.Max(peak, _bins[bin]);
            // a full-scale sine reads 0 dB: the Hann window halves the sum, the mirrored half takes the other factor
            _decibels[bar] = 20 * MathF.Log10(peak * 4 / Window + 1e-9f) + _tilt[bar];
        }
    }

    private float Between(double position)
    {
        var bin = (int)position;
        var share = (float)(position - bin);
        return _bins[bin] * (1 - share) + _bins[bin + 1] * share;
    }

    /// <summary>Follows the usual peak, quickly upwards and slowly downwards, so any volume fills the bars.</summary>
    private void LearnLoudness(double seconds)
    {
        var peak = Math.Max(_decibels.Max(), QuietestReference);
        _heardFor = _learned ? _heardFor + seconds : seconds;
        // at the start the peak still grows with every frame; lagging behind would fill all bars
        if (!_learned || (_heardFor < 0.3 && peak > _reference)) _reference = peak;
        else _reference += (peak - _reference) * Share(seconds, peak > _reference ? 0.3 : 6);
        _learned = true;
    }

    /// <summary>Share of the remaining distance covered in a time step; makes movement independent of the frame rate.</summary>
    private static float Share(double seconds, double timeConstant) => (float)(1 - Math.Exp(-seconds / timeConstant));
}
