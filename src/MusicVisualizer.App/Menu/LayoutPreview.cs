using System.Windows;
using System.Windows.Media;
using MusicVisualizer.Core;

namespace MusicVisualizer.App.Menu;

/// <summary>A small drawing of where the infos about the song go. Always the same, because the picture itself shows the rest.</summary>
internal sealed class LayoutPreview(SongLayout layout) : FrameworkElement
{
    private const double Wide = 64, High = 42;
    private static readonly double[] Heights = [0.5, 0.8, 1, 0.6, 0.9, 0.45, 0.7];
    private static readonly Brush Title = Fill(0xf8, 0xee, 0xe8), Artist = Fill(0xcd, 0xb9, 0xc4), Cover = Fill(0xff, 0x7d, 0x98), Bar = Fill(0xff, 0x93, 0x40);

    protected override void OnRender(DrawingContext drawing)
    {
        var scale = Math.Min(ActualWidth / Wide, ActualHeight / High);
        if (scale <= 0) return;
        drawing.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - Wide * scale) / 2, (ActualHeight - High * scale) / 2));
        switch (layout)
        {
            case SongLayout.Line:
                Row(Title, 9, 9, 26);
                Row(Artist, 38, 9, 14);
                Bars(9, 17, 46, 17);
                break;
            case SongLayout.Card:
                drawing.DrawRoundedRectangle(Cover, null, new(7, 10, 22, 22), 3, 3);
                Row(Title, 33, 10, 24);
                Row(Artist, 33, 15, 16);
                Bars(33, 21, 25, 11);
                break;
            case SongLayout.Beside:
                Row(Title, 9, 22, 21);
                Row(Artist, 15, 28, 15);
                Bars(35, 10, 22, 22);
                break;
            default:
                Bars(9, 12, 46, 22);
                break;
        }

        void Row(Brush brush, double x, double y, double width) => drawing.DrawRoundedRectangle(brush, null, new(x, y, width, 3), 1.5, 1.5);

        void Bars(double x, double y, double width, double height)
        {
            var slot = width / Heights.Length;
            for (var i = 0; i < Heights.Length; i++)
                drawing.DrawRoundedRectangle(Bar, null, new(x + i * slot, y + height * (1 - Heights[i]), slot * 0.62, height * Heights[i]), 1, 1);
        }
    }

    private static SolidColorBrush Fill(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
