using System.Runtime.InteropServices;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Audio;

internal delegate void SampleSink(ReadOnlySpan<float> mono);

internal interface ISoundCapture : IDisposable
{
    /// <summary>Waits briefly for sound and passes on everything there is. Returns the number of samples.</summary>
    int Read(TimeSpan patience, SampleSink sink);
}

/// <summary>
/// Reads the sound of one program including its helper processes, and of nothing else.
/// Windows reports no error when the program ends; the capture then only delivers silence.
/// </summary>
internal sealed unsafe class ProcessLoopbackCapture : ISoundCapture
{
    private const int Shared = 0, BlobVariant = 65;
    private const uint Loopback = 0x00020000, EventDriven = 0x00040000, SilentPacket = 2;
    private const long BufferDuration = 2_000_000; // 200 ms in units of 100 ns

    private readonly AutoResetEvent _ready = new(false);
    private readonly IAudioClient _client;
    private readonly IAudioCaptureClient _capture;
    private float[] _mono = new float[4800];

    public ProcessLoopbackCapture(int processId)
    {
        _client = Activate(processId);
        _client.Initialize(Shared, Loopback | EventDriven, BufferDuration, 0, WaveFormat.StereoFloat(SpectrumAnalyzer.SampleRate), IntPtr.Zero);
        _client.SetEventHandle(_ready.SafeWaitHandle.DangerousGetHandle());
        _client.GetService(typeof(IAudioCaptureClient).GUID, out var capture);
        _capture = (IAudioCaptureClient)capture;
        _client.Start();
    }

    public int Read(TimeSpan patience, SampleSink sink)
    {
        _ready.WaitOne(patience);
        var total = 0;
        while (true)
        {
            _capture.GetNextPacketSize(out var expected);
            if (expected == 0) return total;
            _capture.GetBuffer(out var data, out var frames, out var flags, out _, out _);
            if (_mono.Length < frames) _mono = new float[frames];
            var mono = _mono.AsSpan(0, frames);
            if ((flags & SilentPacket) != 0) mono.Clear();
            else
            {
                var stereo = new ReadOnlySpan<float>((void*)data, frames * 2);
                for (var i = 0; i < frames; i++) mono[i] = (stereo[2 * i] + stereo[2 * i + 1]) / 2;
            }
            _capture.ReleaseBuffer(frames);
            sink(mono);
            total += frames;
        }
    }

    public void Dispose()
    {
        try { _client.Stop(); } catch (COMException) { } // the audio service may be gone already
        Marshal.ReleaseComObject(_capture);
        Marshal.ReleaseComObject(_client);
        _ready.Dispose();
    }

    private static IAudioClient Activate(int processId)
    {
        var target = new ActivationParameters { Type = 1, ProcessId = processId, Mode = 0 }; // this process and its children
        var variant = new BlobPropVariant { Type = BlobVariant, Size = sizeof(ActivationParameters), Data = (IntPtr)(&target) };
        var completion = new Completion();
        Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", typeof(IAudioClient).GUID, &variant, completion, out var operation));
        // the parameters live on this stack frame, so leaving early is not an option
        completion.Done.WaitOne();
        operation.GetActivateResult(out var result, out var client);
        Marshal.ThrowExceptionForHR(result);
        return (IAudioClient)client!;
    }

    private sealed class Completion : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public ManualResetEvent Done { get; } = new(false);
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation) => Done.Set();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationParameters { public int Type, ProcessId, Mode; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlobPropVariant { public ushort Type, R1, R2, R3; public int Size; public IntPtr Data; }

    [DllImport("Mmdevapi.dll", ExactSpelling = true)]
    private static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string device, in Guid id, BlobPropVariant* parameters,
        IActivateAudioInterfaceCompletionHandler handler, out IActivateAudioInterfaceAsyncOperation operation);
}
