using System.Diagnostics;
using System.Security.Cryptography;
using MusicVisualizer.App.Audio;
using MusicVisualizer.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace MusicVisualizer.App.Covers;

/// <summary>
/// Reads the cover of whatever the chosen program plays from the media controls of Windows and reports its colours.
/// Asks once a second: covers often arrive later than the title, and events for them are not reliable.
/// Keeps nothing but a checksum of the last cover.
/// </summary>
internal sealed class CoverWatcher : IDisposable
{
    private const int Side = 48;
    private const ulong LargestCover = 20_000_000;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly Func<(string File, Instance? Run)> _program;
    private readonly Action<Palette?> _report;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _work;

    /// <param name="report">Receives the colours on every change, or null if there is no cover that surely belongs to the program.</param>
    public CoverWatcher(Func<(string File, Instance? Run)> program, Action<Palette?> report)
    {
        (_program, _report) = (program, report);
        _work = Task.Run(Watch);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _work.Wait(500); // a frozen player can block the question to it for seconds
    }

    private async Task Watch()
    {
        GlobalSystemMediaTransportControlsSessionManager? manager = null;
        var last = "unknown";
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                try
                {
                    manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    var cover = await ReadCover(manager);
                    var checksum = cover is null ? "" : Convert.ToHexString(SHA256.HashData(cover));
                    if (checksum == last) continue;
                    var palette = cover is null ? null : CoverPalette.From(await Decode(cover));
                    last = checksum;
                    _report(palette);
                }
                catch (Exception e) when (!_stop.IsCancellationRequested)
                {
                    // the player closed in this moment or sent a broken picture: keep the colours and ask again
                    Debug.WriteLine(e);
                    manager = null;
                }
            }
            while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (Exception) when (_stop.IsCancellationRequested) { }
    }

    private async Task<byte[]?> ReadCover(GlobalSystemMediaTransportControlsSessionManager manager)
    {
        var (file, run) = _program();
        if (run is null) return null;
        var appId = Processes.AppId(run.Id);
        var own = manager.GetSessions().Where(s => MediaSessionMatch.Belongs(s.SourceAppUserModelId, file, appId)).ToList();
        if (own.Count > 1) own = [.. own.Where(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)];
        if (own is not [var session]) return null;

        var media = await session.TryGetMediaPropertiesAsync();
        if (media?.Thumbnail is null) return null;
        using var stream = await media.Thumbnail.OpenReadAsync();
        if (stream.Size is 0 or > LargestCover) return null;
        var bytes = new byte[stream.Size];
        using var reader = new DataReader(stream);
        await reader.LoadAsync((uint)stream.Size);
        reader.ReadBytes(bytes);
        return bytes;
    }

    private static async Task<byte[]> Decode(byte[] cover)
    {
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream))
        {
            writer.WriteBytes(cover);
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var small = new BitmapTransform { ScaledWidth = Side, ScaledHeight = Side, InterpolationMode = BitmapInterpolationMode.Fant };
        var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Ignore, small, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        return pixels.DetachPixelData();
    }
}
