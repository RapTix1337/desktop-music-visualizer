using System.Drawing;
using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.Win32.SafeHandles;
using MusicVisualizer.Core;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DXGI.AlphaMode;
using BitmapInterpolationMode = Vortice.Direct2D1.BitmapInterpolationMode;
using Box = MusicVisualizer.Core.Box;

namespace MusicVisualizer.App.Overlay;

/// <summary>What is drawn on, in pixels, and the scaling of its screen (1.25 for 125 %).</summary>
/// <param name="Inside">Where on it the picture is, if there is a margin around it for a backdrop.</param>
internal readonly record struct Surface(int Width, int Height, double Scale, Area? Inside = null)
{
    public Area Picture => Inside ?? new(0, 0, Width, Height);
}

/// <summary>A finished drawing: blue, green, red and opacity for each pixel, already multiplied. Compared by identity.</summary>
internal sealed class Pixels(int width, int height, byte[] data)
{
    public int Width => width;
    public int Height => height;
    public byte[] Data => data;
}

/// <summary>Draws on the graphics card straight into the transparent window. Belongs to one thread.</summary>
internal sealed class Graphics : ICanvas, IDisposable
{
    private const int Shades = 72, WaveStops = 5;
    private const SwapChainFlags Flags = SwapChainFlags.FrameLatencyWaitableObject;
    private static readonly Color4 Unlit = Colour(Palette.Unlit);
    private static readonly PixelFormat Premultiplied = new(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied);

    private readonly Stack<IDisposable> _resources = new();
    private readonly IDXGISwapChain2 _swapChain;
    private readonly ID2D1Factory _shapes;
    private readonly ID2D1DeviceContext3 _context;
    private readonly ID2D1StrokeStyle _roundEnds;
    private readonly ID2D1SpriteBatch _dots;
    private readonly ID2D1SolidColorBrush[] _brushes = new ID2D1SolidColorBrush[Shades];
    private readonly Color4[] _shades = new Color4[Shades];
    private readonly Dictionary<float, ID2D1LinearGradientBrush> _waves = [];
    private readonly Dictionary<Pixels, ID2D1Bitmap1> _drawings = [];
    private readonly HashSet<Pixels> _drawn = []; // in this picture
    private readonly ID2D1SolidColorBrush _any;
    private readonly AutoResetEvent _frameWanted;
    private ID2D1Bitmap1? _target, _dot;
    private float _dotRadius;
    private RawRectF[] _places = [];
    private Color4[] _tints = [];
    private Palette _palette = Palette.Ember;
    private float _opacity = 1;

    /// <param name="allowSoftware">Draw without the graphics card if it does not answer. Slow, so only a last resort.</param>
    public Graphics(IntPtr window, Surface surface, bool allowSoftware)
    {
        Surface = surface;
        try
        {
            var device = Keep(CreateDevice(allowSoftware));
            var dxgi = Keep(device.QueryInterface<IDXGIDevice>());
            var factory = Keep(DXGI.CreateDXGIFactory2<IDXGIFactory2>(false));
            var description = new SwapChainDescription1((uint)surface.Width, (uint)surface.Height, swapEffect: SwapEffect.FlipSequential,
                alphaMode: AlphaMode.Premultiplied, flags: Flags) { SampleDescription = new(1, 0) };
            var chain = Keep(factory.CreateSwapChainForComposition(device, description, null));
            _swapChain = Keep(chain.QueryInterface<IDXGISwapChain2>());
            _swapChain.MaximumFrameLatency = 1; // react to the music without a queue of old pictures
            _frameWanted = Keep(new AutoResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(_swapChain.FrameLatencyWaitableObject, true) });

            var composition = Keep(DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgi));
            composition.CreateTargetForHwnd(window, true, out var target).CheckError();
            Keep(target);
            var visual = Keep(composition.CreateVisual());
            visual.SetContent(chain).CheckError();
            target.SetRoot(visual).CheckError();
            composition.Commit().CheckError();

            _context = Keep(Keep(Keep(D2D1.D2D1CreateDevice(dxgi, null)).CreateDeviceContext()).QueryInterface<ID2D1DeviceContext3>());
            _shapes = Keep(_context.Factory);
            _roundEnds = Keep(_shapes.CreateStrokeStyle(new StrokeStyleProperties { StartCap = CapStyle.Round, EndCap = CapStyle.Round }));
            _dots = Keep(_context.CreateSpriteBatch());
            _any = Keep(_context.CreateSolidColorBrush(new Color4(1, 1, 1, 1), null));
            for (var i = 0; i < Shades; i++) _brushes[i] = Keep(_context.CreateSolidColorBrush(new Color4(1, 1, 1, 1), null));
            Attach();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Surface Surface { get; private set; }
    public bool Software { get; private set; }

    /// <summary>Keeps everything but the picture itself, so it is quick enough to follow the mouse.</summary>
    public void Resize(Surface surface)
    {
        Detach();
        _swapChain.ResizeBuffers(0, (uint)surface.Width, (uint)surface.Height, Format.Unknown, Flags).CheckError();
        Surface = surface;
        Attach();
    }

    public void Use(Palette palette)
    {
        _palette = palette;
        ForgetWaves();
        for (var i = 0; i < Shades; i++) _brushes[i].Color = _shades[i] = Colour(_palette.At(i / (Shades - 1.0)));
    }

    /// <summary>Waits until the screen needs the next picture; gives up when it is switched off.</summary>
    public void WaitForFrame() => _frameWanted.WaitOne(100);

    public void Begin(float opacity)
    {
        _opacity = opacity;
        _context.BeginDraw();
        _context.Clear(new Color4(0, 0, 0, 0));
        _drawn.Clear();
    }

    /// <summary>From now on everything is measured from this point.</summary>
    public void StartAt(float x, float y) => _context.Transform = Matrix3x2.CreateTranslation(x, y);

    /// <summary>
    /// What is drawn from now on until <see cref="EndGroup"/> becomes transparent as a whole. Shape by shape,
    /// those on top would let the ones below them shine through.
    /// </summary>
    public void BeginGroup(float opacity) => _context.PushLayer(new LayerParameters1
    {
        ContentBounds = new RawRectF(float.MinValue, float.MinValue, float.MaxValue, float.MaxValue), // no bounds
        MaskTransform = Matrix3x2.Identity,
        Opacity = opacity,
    }, null!);

    public void EndGroup() => _context.PopLayer();

    /// <summary>For what has the same colour in every palette.</summary>
    public void FillRoundedRectangle(Box box, float radius, Rgb colour, float opacity)
    {
        _any.Color = Colour(colour);
        _any.Opacity = opacity * _opacity;
        _context.FillRoundedRectangle(new RoundedRectangle(new RectangleF(box.X, box.Y, box.Width, box.Height), radius, radius), _any);
    }

    /// <summary>Draws it pixel by pixel, so that text stays sharp.</summary>
    public void Draw(Pixels drawing, float x, float y, float opacity)
    {
        var (from, scale) = (_context.Transform.Translation, (float)Surface.Scale);
        float left = MathF.Round((x + from.X) * scale) / scale - from.X, top = MathF.Round((y + from.Y) * scale) / scale - from.Y;
        Draw(drawing, new Box(left, top, drawing.Width / scale, drawing.Height / scale), opacity);
    }

    public void Draw(Pixels drawing, Box box, float opacity)
    {
        if (!_drawings.TryGetValue(drawing, out var bitmap))
        {
            using var data = drawing.Data.AsMemory().Pin();
            unsafe { bitmap = _context.CreateBitmap(new(drawing.Width, drawing.Height), (IntPtr)data.Pointer, (uint)drawing.Width * 4, new BitmapProperties1(Premultiplied, 96, 96)); }
            _drawings[drawing] = bitmap;
        }
        _drawn.Add(drawing);
        _context.DrawBitmap(bitmap, new RawRectF(box.X, box.Y, box.Right, box.Bottom), opacity * _opacity, BitmapInterpolationMode.Linear, null);
    }

    public void FillRoundedRectangle(float x, float y, float width, float height, float radius, float colour, float opacity) =>
        _context.FillRoundedRectangle(new RoundedRectangle(new RectangleF(x, y, width, height), radius, radius), Brush(colour, opacity));

    public void FillDots(ReadOnlySpan<Dot> dots, float radius)
    {
        if (_dot is null || radius != _dotRadius) PrepareDot(radius);
        if (_places.Length != dots.Length) (_places, _tints) = (new RawRectF[dots.Length], new Color4[dots.Length]);
        var half = _dot!.Size.Width / 2;
        for (var i = 0; i < dots.Length; i++)
        {
            var (middle, colour, opacity) = dots[i];
            var shade = colour is { } position ? _shades[Shade(position)] : Unlit;
            _places[i] = new(middle.X - half, middle.Y - half, middle.X + half, middle.Y + half);
            _tints[i] = new(shade.R, shade.G, shade.B, opacity * _opacity);
        }
        _dots.Clear();
        _dots.AddSprites((uint)dots.Length, _places, null, _tints, null, (uint)Unsafe.SizeOf<RawRectF>(), 0, (uint)Unsafe.SizeOf<Color4>(), 0);
        _context.AntialiasMode = AntialiasMode.Aliased; // this call wants it; the prepared dot is smooth already
        _context.DrawSpriteBatch(_dots, 0, (uint)dots.Length, _dot, BitmapInterpolationMode.Linear, SpriteOptions.None);
        _context.AntialiasMode = AntialiasMode.PerPrimitive;
    }

    public void DrawLine(Vector2 from, Vector2 to, float width, float colour, float opacity) =>
        _context.DrawLine(from, to, Brush(colour, opacity), width, _roundEnds);

    public void FillBelow(ReadOnlySpan<Vector2> curve, float bottom, float firstColour, float opacity)
    {
        using var shape = _shapes.CreatePathGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(new(curve[0].X, bottom), FigureBegin.Filled);
            path.AddLine(curve[0]);
            for (var i = 1; i < curve.Length - 1; i++)
                path.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = curve[i], Point2 = (curve[i] + curve[i + 1]) / 2 });
            path.AddLine(curve[^1]);
            path.AddLine(new(curve[^1].X, bottom));
            path.EndFigure(FigureEnd.Closed);
            path.Close();
        }
        var brush = Wave(firstColour);
        brush.Opacity = opacity * _opacity;
        brush.EndPoint = new(curve[^1].X, 0);
        _context.FillGeometry(shape, brush);
    }

    /// <summary>Throws if the graphics card was lost, for example after a driver update.</summary>
    /// <param name="interval">Shows the picture after so many ticks of the screens.</param>
    public void End(int interval)
    {
        _context.EndDraw().CheckError();
        _swapChain.Present((uint)interval).CheckError();
        if (_drawings.Count > _drawn.Count) ForgetDrawings(_drawn);
    }

    public void Dispose()
    {
        ForgetWaves();
        ForgetDrawings([]);
        _dot?.Dispose();
        _target?.Dispose();
        while (_resources.TryPop(out var resource)) resource.Dispose();
    }

    private void Attach()
    {
        using var buffer = _swapChain.GetBuffer<IDXGISurface>(0);
        _target = _context.CreateBitmapFromDxgiSurface(buffer,
            new BitmapProperties1(Premultiplied, 96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw));
        _context.Target = _target;
        var dpi = (float)(96 * Surface.Scale); // one unit is one pixel at 100 %
        _context.SetDpi(dpi, dpi);
    }

    private void Detach()
    {
        ForgetWaves();
        _context.Target = null;
        _target?.Dispose();
        _dot?.Dispose();
        (_target, _dot) = (null, null);
    }

    /// <summary>Draws a white circle into a picture of its own, with a little space around it for soft edges.</summary>
    private void PrepareDot(float radius)
    {
        _dot?.Dispose();
        _dotRadius = radius;
        float scale = (float)Surface.Scale, dpi = 96 * scale;
        var side = (int)MathF.Ceiling(2 * radius * scale) + 2;
        _dot = _context.CreateBitmap(new(side, side), IntPtr.Zero, 0, new BitmapProperties1(Premultiplied, dpi, dpi, BitmapOptions.Target));
        using var white = _context.CreateSolidColorBrush(new Color4(1, 1, 1, 1), null);
        var before = _context.Transform;
        _context.Transform = Matrix3x2.Identity;
        _context.Target = _dot;
        _context.Clear(new Color4(0, 0, 0, 0));
        _context.FillEllipse(new Ellipse(new(side / scale / 2, side / scale / 2), radius, radius), white);
        _context.Target = _target;
        _context.Transform = before;
    }

    private static Color4 Colour(Rgb c) => new(c.R / 255f, c.G / 255f, c.B / 255f, 1);

    private static int Shade(float colour) => Math.Clamp((int)MathF.Round(colour * (Shades - 1)), 0, Shades - 1);

    private ID2D1SolidColorBrush Brush(float colour, float opacity)
    {
        var brush = _brushes[Shade(colour)];
        brush.Opacity = opacity * _opacity;
        return brush;
    }

    private ID2D1LinearGradientBrush Wave(float firstColour)
    {
        if (_waves.TryGetValue(firstColour, out var known)) return known;
        var stops = Enumerable.Range(0, WaveStops).Select(i => i / (WaveStops - 1f)).Select(x => new GradientStop(x, Colour(_palette.At((firstColour + x) % 1)))).ToArray();
        using var colours = _context.CreateGradientStopCollection(stops);
        return _waves[firstColour] = _context.CreateLinearGradientBrush(new LinearGradientBrushProperties(new(0, 0), new(1, 0)), colours); // its end comes with the curve
    }

    private void ForgetDrawings(HashSet<Pixels> but)
    {
        foreach (var (old, bitmap) in _drawings.Where(d => !but.Contains(d.Key)).ToList())
        {
            bitmap.Dispose();
            _drawings.Remove(old);
        }
    }

    private void ForgetWaves()
    {
        foreach (var brush in _waves.Values) brush.Dispose();
        _waves.Clear();
    }

    private ID3D11Device CreateDevice(bool allowSoftware)
    {
        var result = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, DeviceCreationFlags.BgraSupport, null!, out ID3D11Device? device);
        Software = result.Failure && allowSoftware;
        if (Software) result = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, DeviceCreationFlags.BgraSupport, null!, out device);
        result.CheckError();
        return device!;
    }

    private T Keep<T>(T resource) where T : IDisposable
    {
        _resources.Push(resource);
        return resource;
    }
}
