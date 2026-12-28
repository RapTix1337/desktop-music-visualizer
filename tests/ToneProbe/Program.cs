using System.Drawing.Imaging;
using System.Globalization;
using System.Media;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

// Stands in for a music player in the tests.
// ToneProbe <hertz> <seconds>                               plays a hardly audible sine (-54 dB); 0 hertz: one per bar, a full spectrum
// ToneProbe <hertz> <seconds> <colour> [<after> <colour>]   also shows Windows a cover, and a second one later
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
    ShowCover(args[2]);
    if (args.Length > 4) _ = Task.Delay(TimeSpan.FromSeconds(Number(3))).ContinueWith(_ => ShowCover(args[4]));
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

void ShowCover(string colour)
{
    using var bitmap = new Bitmap(64, 64);
    using (var g = Graphics.FromImage(bitmap)) g.Clear(ColorTranslator.FromHtml(colour));
    var stream = new InMemoryRandomAccessStream();
    using (var png = new MemoryStream()) { bitmap.Save(png, ImageFormat.Png); stream.AsStreamForWrite().Write(png.ToArray()); }
    stream.AsStreamForWrite().Flush();
    stream.Seek(0);

    var controls = media!.SystemMediaTransportControls;
    controls.IsEnabled = controls.IsPlayEnabled = controls.IsPauseEnabled = true;
    controls.DisplayUpdater.Type = MediaPlaybackType.Music;
    controls.DisplayUpdater.MusicProperties.Title = "Test " + colour;
    controls.DisplayUpdater.Thumbnail = RandomAccessStreamReference.CreateFromStream(stream);
    controls.DisplayUpdater.Update();
    controls.PlaybackStatus = MediaPlaybackStatus.Playing;
}
