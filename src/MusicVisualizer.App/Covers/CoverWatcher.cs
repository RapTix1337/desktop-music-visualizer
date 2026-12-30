using System.Diagnostics;
using System.Security.Cryptography;
using MusicVisualizer.App.Audio;
using MusicVisualizer.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace MusicVisualizer.App.Covers;

/// <summary>What the chosen program plays right now, or nothing.</summary>
/// <param name="Program">The file name of the program that was asked.</param>
/// <param name="Cover">The picture as the program sent it. The same one stays the same object.</param>
internal sealed record Playing(string Program, Song? Song, byte[]? Cover, SongPosition? Position);

/// <summary>
/// Reads what the chosen program plays from the media controls of Windows: reports the colours of the cover, and everything there is to read.
/// Asks once a second: covers often arrive later than the title, and events for them are not reliable.
/// The cover itself is only read when it is due, see <see cref="CoverSchedule"/>.
/// Keeps only the last song and its cover, and only in memory.
/// </summary>
internal sealed class CoverWatcher : IDisposable
{
    private const int Side = 48;
    private const ulong LargestCover = 20_000_000;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly Func<(string File, Instance? Run)> _program;
    private readonly Action<Palette?> _report;
    private readonly Action<Playing>? _tell;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _work;
    private readonly CoverSchedule _schedule = new();
    private Playing? _told;
    private int _misses, _withoutLength;
    private byte[]? _cover;
    private string _checksum = "";

    /// <param name="report">Receives the colours on every change, or null if there is no cover that surely belongs to the program.</param>
    /// <param name="tell">Receives every second what is playing.</param>
    public CoverWatcher(Func<(string File, Instance? Run)> program, Action<Palette?> report, Action<Playing>? tell = null)
    {
        (_program, _report, _tell) = (program, report, tell);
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
                var (file, run) = ("", (Instance?)null);
                Song? song = null;
                SongPosition? position = null;
                byte[]? cover = null;
                try
                {
                    (file, run) = _program();
                    manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                    if (FindSession(manager, file, run) is { } session && await session.TryGetMediaPropertiesAsync() is { } media)
                    {
                        song = Song.From(media.Title, media.Artist, media.AlbumTitle);
                        position = ReadPosition(session);
                        cover = await CoverOf(media, file, run, song);
                    }
                    if (cover is null && MayBeAMoment(file, run, song)) continue;
                    cover = Remember(cover);
                    if (_checksum == last) continue;
                    var palette = cover is null ? null : CoverPalette.From(await Decode(cover));
                    last = _checksum;
                    _report(palette);
                }
                catch (Exception e) when (!_stop.IsCancellationRequested)
                {
                    // the player closed in this moment or sent a broken picture: keep the colours and ask again
                    Debug.WriteLine(e);
                    manager = null;
                }
                finally
                {
                    Tell(file, run, song, cover, position);
                }
            }
            while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (Exception) when (_stop.IsCancellationRequested) { }
    }

    /// <summary>Between two songs there may be nothing for a moment. That must not flicker, so only the second miss counts.</summary>
    private bool MayBeAMoment(string file, Instance? run, Song? song) => song is null && _misses == 0 && run is not null && file == _told?.Program;

    private void Tell(string file, Instance? run, Song? song, byte[]? cover, SongPosition? position)
    {
        if (_tell is null || _stop.IsCancellationRequested) return;
        var moment = MayBeAMoment(file, run, song);
        _misses = song is null ? _misses + 1 : 0;
        if (moment) return;
        if (song is not null && file == _told?.Program && song == _told.Song)
        {
            cover ??= _told.Cover;
            _withoutLength = position is null ? _withoutLength + 1 : 0;
            if (_withoutLength == 1) position = _told.Position;
        }
        else _withoutLength = 0;
        _tell(_told = song is null ? new(file, null, null, null) : new(file, song, cover, position));
    }

    /// <summary>The cover from the last time, unless it is due to be read again.</summary>
    private async Task<byte[]?> CoverOf(GlobalSystemMediaTransportControlsSessionMediaProperties media, string file, Instance? run, Song? song)
    {
        var offered = media.Thumbnail;
        if (!_schedule.Due(file, run, song, offered is not null, _cover is not null)) return offered is null ? null : _cover;
        var cover = await ReadCover(offered!);
        _schedule.Done();
        return cover;
    }

    /// <summary>Gives back the same object as last time if it is the same cover.</summary>
    private byte[]? Remember(byte[]? cover)
    {
        if (cover is not null && cover == _cover) return cover; // not read again
        var checksum = cover is null ? "" : Convert.ToHexString(SHA256.HashData(cover));
        if (checksum != _checksum) (_cover, _checksum) = (cover, checksum);
        return _cover;
    }

    private static GlobalSystemMediaTransportControlsSession? FindSession(GlobalSystemMediaTransportControlsSessionManager manager, string file, Instance? run)
    {
        if (run is null) return null;
        var appId = Processes.AppId(run.Id);
        var own = manager.GetSessions().Where(s => MediaSessionMatch.Belongs(s.SourceAppUserModelId, file, appId)).ToList();
        if (own.Count > 1) own = [.. own.Where(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)];
        return own is [var session] ? session : null;
    }

    private static SongPosition? ReadPosition(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            if (session.GetTimelineProperties() is not { } time) return null;
            var playback = session.GetPlaybackInfo();
            return SongPosition.From(time.StartTime, time.EndTime, time.Position, playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                playback?.PlaybackRate, time.LastUpdatedTime);
        }
        catch (Exception e) // the title and the cover are worth more than the line
        {
            Debug.WriteLine(e);
            return null;
        }
    }

    private static async Task<byte[]?> ReadCover(IRandomAccessStreamReference thumbnail)
    {
        using var stream = await thumbnail.OpenReadAsync();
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
