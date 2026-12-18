using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MediaXViewer.Core;
using MediaXViewer.Imaging;

namespace MediaXViewer.Controls;

/// <summary>
/// Image surface with fit / 100 % / mouse-wheel zoom around the cursor, drag-to-pan, rotation and
/// animated GIF/WebP playback.
/// </summary>
public sealed class ZoomImageView : Border
{
    public const double MinZoom = 0.01;
    public const double MaxZoom = 40;

    private readonly Canvas _canvas = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private readonly Image _image = new() { Stretch = Stretch.Fill, SnapsToDevicePixels = false };
    private readonly MatrixTransform _transform = new();
    private readonly DispatcherTimer _animTimer = new(DispatcherPriority.Render);

    private DecodedImage? _decoded;
    private int _frameIndex;
    private double _scale = 1;
    private Vector _pan;
    private int _rotation; // 0, 90, 180, 270
    private bool _fitMode = true;
    private ZoomBehavior _fitBehavior = ZoomBehavior.ShrinkToFit;
    private Point? _dragStart;
    private Vector _panAtDragStart;

    public ZoomImageView()
    {
        ClipToBounds = true;
        Focusable = false;
        _image.RenderTransform = _transform;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _canvas.Children.Add(_image);
        Child = _canvas;
        _animTimer.Tick += OnAnimationTick;
        SizeChanged += (_, _) => { if (_fitMode) FitInternal(); else UpdateTransform(); };
        Cursor = Cursors.Arrow;
    }

    public event EventHandler? ZoomChanged;

    public double Zoom => _scale * DpiScale;
    public bool HasImage => _decoded is not null;
    public int Rotation => _rotation;
    public DecodedImage? Image => _decoded;

    private double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    public void SetImage(DecodedImage? image, ZoomBehavior behavior)
    {
        _animTimer.Stop();
        _decoded = image;
        _frameIndex = 0;
        _rotation = 0;
        _fitBehavior = behavior;
        _image.Source = image?.First;
        if (image is null) return;

        var bmp = image.First;
        // Lay the bitmap out in device pixels; the transform does the rest.
        _image.Width = bmp.PixelWidth;
        _image.Height = bmp.PixelHeight;

        if (behavior == ZoomBehavior.OriginalSize) ActualSize();
        else Fit();

        if (image.IsAnimated)
        {
            _animTimer.Interval = image.Delays[0];
            _animTimer.Start();
        }

        _image.Opacity = 0;
        _image.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
    }

    public void Clear()
    {
        _animTimer.Stop();
        _decoded = null;
        _image.Source = null;
    }

    private void OnAnimationTick(object? sender, EventArgs e)
    {
        if (_decoded is null || !_decoded.IsAnimated) { _animTimer.Stop(); return; }
        _frameIndex = (_frameIndex + 1) % _decoded.Frames.Count;
        _image.Source = _decoded.Frames[_frameIndex];
        _animTimer.Interval = _decoded.Delays[_frameIndex];
    }

    // ---------------------------------------------------------------- zoom API

    /// <summary>Bitmap size in pixels after rotation.</summary>
    private Size RotatedPixelSize()
    {
        if (_decoded is null) return new Size(1, 1);
        var b = _decoded.First;
        return _rotation % 180 == 0 ? new Size(b.PixelWidth, b.PixelHeight) : new Size(b.PixelHeight, b.PixelWidth);
    }

    /// <summary>Scale (DIPs per bitmap pixel) that shows the image at its real size on screen.</summary>
    private double OneToOneScale()
    {
        if (_decoded is null) return 1;
        // A downscaled bitmap stands for a larger original (the bitmap is already EXIF-oriented).
        var factor = Math.Max(1.0, _decoded.OriginalWidth / (double)Math.Max(1, _decoded.First.PixelWidth));
        return factor / DpiScale;
    }

    public void Fit()
    {
        _fitMode = true;
        FitInternal();
    }

    /// <summary>Fit to window, enlarging small images too.</summary>
    public void FitFill()
    {
        _fitBehavior = ZoomBehavior.FitToWindow;
        Fit();
    }

    private void FitInternal()
    {
        if (_decoded is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var s = RotatedPixelSize();
        var fit = Math.Min(ActualWidth / s.Width, ActualHeight / s.Height);
        if (_fitBehavior != ZoomBehavior.FitToWindow)
        {
            fit = Math.Min(fit, OneToOneScale());
        }
        _scale = fit;
        _pan = new Vector();
        UpdateTransform();
    }

    public void ActualSize()
    {
        _fitMode = false;
        _scale = OneToOneScale();
        _pan = new Vector();
        UpdateTransform();
    }

    public void ZoomBy(double factor) => ZoomAt(new Point(ActualWidth / 2, ActualHeight / 2), factor);

    public void ZoomAt(Point viewPoint, double factor)
    {
        if (_decoded is null) return;
        var newScale = Math.Clamp(_scale * factor, MinZoom / DpiScale, MaxZoom / DpiScale);
        var center = new Vector(ActualWidth / 2, ActualHeight / 2);
        var p = (Vector)viewPoint - center;
        _pan = p - (newScale / _scale) * (p - _pan);
        _scale = newScale;
        _fitMode = false;
        UpdateTransform();
    }

    public void Rotate(int degrees)
    {
        if (_decoded is null) return;
        _rotation = ((_rotation + degrees) % 360 + 360) % 360;
        if (_fitMode) FitInternal(); else { _pan = new Vector(); UpdateTransform(); }
    }

    private void UpdateTransform()
    {
        if (_decoded is null) return;
        var b = _decoded.First;
        var m = Matrix.Identity;
        m.Translate(-b.PixelWidth / 2.0, -b.PixelHeight / 2.0);
        m.Rotate(_rotation);
        m.Scale(_scale, _scale);

        // Keep a zoomed image from being dragged out of view.
        var size = RotatedPixelSize();
        double w = size.Width * _scale, h = size.Height * _scale;
        double maxX = Math.Max(0, (w - ActualWidth) / 2), maxY = Math.Max(0, (h - ActualHeight) / 2);
        _pan = new Vector(Math.Clamp(_pan.X, -maxX, maxX), Math.Clamp(_pan.Y, -maxY, maxY));

        m.Translate(ActualWidth / 2 + _pan.X, ActualHeight / 2 + _pan.Y);
        _transform.Matrix = m;
        RenderOptions.SetBitmapScalingMode(_image, _scale * DpiScale >= 2 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        Cursor = CanPan ? Cursors.SizeAll : Cursors.Arrow;
        ZoomChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool CanPan
    {
        get
        {
            var size = RotatedPixelSize();
            return size.Width * _scale > ActualWidth + 0.5 || size.Height * _scale > ActualHeight + 0.5;
        }
    }

    // ---------------------------------------------------------------- input

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_decoded is null) return;
        var factor = e.Delta > 0 ? 1.2 : 1 / 1.2;
        ZoomAt(e.GetPosition(this), factor);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2)
        {
            // Double-click toggles between fit and 100 %.
            if (_fitMode) ZoomAtActual(e.GetPosition(this)); else Fit();
            e.Handled = true;
            return;
        }
        if (_decoded is null || !CanPan) return;
        _dragStart = e.GetPosition(this);
        _panAtDragStart = _pan;
        CaptureMouse();
        e.Handled = true;
    }

    private void ZoomAtActual(Point p)
    {
        var target = OneToOneScale();
        if (Math.Abs(target - _scale) < 0.001) target = _scale * 2;
        ZoomAt(p, target / _scale);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragStart is { } start && IsMouseCaptured)
        {
            _pan = _panAtDragStart + (e.GetPosition(this) - start);
            UpdateTransform();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
        _dragStart = null;
    }
}
