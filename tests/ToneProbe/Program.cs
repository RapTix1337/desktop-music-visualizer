using System.Drawing.Imaging;
using System.Globalization;
using System.Media;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

// Stands in for a music player in the tests.
// ToneProbe <hertz> <seconds>                               plays a hardly audible sine (-54 dB); 0 hertz: one per bar, a full spectrum
// ToneProbe <hertz> <seconds> <colour> [<after> <colour>]   also shows Windows a cover, and a second one later
// ToneProbe <hertz> <seconds> --song <colour or -> <title|artist|album|length|position[|paused]> [<after> <colour or -> <title|…>]...
//                                                           tells Windows a song, and others later; -: without a cover
double hertz = Number(0), seconds = Number(1);
const int rate = 48000;
var frames = (int)(rate * seconds);
using var wave = new MemoryStream();
using var writer = new BinaryWriter(wave);
writer.Write("RIFF"u8); writer.Write(36 + frames * 2); writer.Write("WAVEfmt "u8);
writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
writer.Write("data"u8); writer.Write(frames * 2);
var second = hertz > 0 ? [] : Enumerable.Range(0, rate).Select(i => Spectrum((double)i / rate)).ToArray();
for (var i = 0; i < frames; i++) writer.Write((short)Math.Round(hertz > 0 ? 65 * Math.Sin(2 * Math.PI * hertz * i / rate) : second[i % rate]));
wave.Position = 0;

using var media = args.Length > 2 ? new MediaPlayer() : null;
if (media is not null)
{
    media.CommandManager.IsEnabled = false;
    if (args[2] == "--song")
    {
        Show(args[3], args[4]);
        _ = Task.Run(async () =>
        {
            for (var next = 5; next + 2 < args.Length; next += 3)
            {
                await Task.Delay(TimeSpan.FromSeconds(Number(next)));
                Show(args[next + 1], args[next + 2]);
            }
        });
    }
    else
    {
        Show(args[2]);
        if (args.Length > 4) _ = Task.Delay(TimeSpan.FromSeconds(Number(3))).ContinueWith(_ => Show(args[4]));
    }
}
new SoundPlayer(wave).PlaySync();

// one sine per bar with hills and valleys, much quieter towards the treble, so that bass and treble can be told apart in a picture;
// whole numbers of hertz, so every second is the same
double Spectrum(double time)
{
    var sum = 0.0;
    for (var bar = 0; bar < 72; bar++) sum += 20 * Math.Exp(-bar * 0.085) * (0.15 + Math.Pow(Math.Cos(bar * 0.22), 2)) * Math.Sin(2 * Math.PI * Math.Round(40 * Math.Pow(400, (bar + 0.5) / 72)) * time + bar * bar);
    return sum;
}

double Number(int index) => double.Parse(args[index], CultureInfo.InvariantCulture);

void Show(string colour, string? song = null)
{
    var parts = song?.Split('|') ?? ["Test " + colour];
    var controls = media!.SystemMediaTransportControls;
    controls.IsEnabled = controls.IsPlayEnabled = controls.IsPauseEnabled = true;
    controls.DisplayUpdater.Type = MediaPlaybackType.Music;
    var music = controls.DisplayUpdater.MusicProperties;
    (music.Title, music.Artist, music.AlbumTitle) = (parts[0], parts.ElementAtOrDefault(1) ?? "", parts.ElementAtOrDefault(2) ?? "");
    controls.DisplayUpdater.Thumbnail = colour == "-" ? null : RandomAccessStreamReference.CreateFromStream(Cover(colour));
    controls.DisplayUpdater.Update();
    controls.PlaybackStatus = parts.Length > 5 ? MediaPlaybackStatus.Paused : MediaPlaybackStatus.Playing;
    if (parts.Length > 4)
    {
        TimeSpan length = TimeSpan.FromSeconds(double.Parse(parts[3], CultureInfo.InvariantCulture)), position = TimeSpan.FromSeconds(double.Parse(parts[4], CultureInfo.InvariantCulture));
        controls.UpdateTimelineProperties(new() { EndTime = length, MaxSeekTime = length, Position = position });
    }
}

// plain, with a white square in one corner, so that it can be seen whether it is cut or turned
IRandomAccessStream Cover(string colour)
{
    using var bitmap = new Bitmap(64, 64);
    using (var g = Graphics.FromImage(bitmap))
    {
        g.Clear(ColorTranslator.FromHtml(colour));
        if (args[2] == "--song") g.FillRectangle(Brushes.White, 12, 12, 16, 16);
    }
    var stream = new InMemoryRandomAccessStream();
    using (var png = new MemoryStream()) { bitmap.Save(png, ImageFormat.Png); stream.AsStreamForWrite().Write(png.ToArray()); }
    stream.AsStreamForWrite().Flush();
    stream.Seek(0);
    return stream;
}
