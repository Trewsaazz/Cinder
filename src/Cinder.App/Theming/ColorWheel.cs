using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cinder.DesignTokens;

namespace Cinder.App.Theming;

// Hue is the angle, saturation the distance from the centre. Brightness is edited separately.
public sealed class ColorWheel : FrameworkElement
{
    private static readonly Lazy<BitmapSource> Wheel = new(CreateWheel);
    private bool _dragging;
    public double Hue { get; private set; }
    public double Saturation { get; private set; }

    public event EventHandler? Changed;
    public event EventHandler? EditStarted;
    public event EventHandler? EditEnded;

    public ColorWheel() => Focusable = true;

    public void SetPosition(double hue, double saturation)
    {
        Hue = (hue % 360 + 360) % 360;
        Saturation = Math.Clamp(saturation, 0, 1);
        InvalidateVisual();
    }

    private double Radius => Math.Max(0, Math.Min(ActualWidth, ActualHeight) / 2 - 7);
    private Point Centre => new(ActualWidth / 2, ActualHeight / 2);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var r = Radius;
        var centre = Centre;
        if (r <= 0)
            return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.DrawImage(Wheel.Value, new Rect(centre.X - r, centre.Y - r, r * 2, r * 2));
        var angle = Hue * Math.PI / 180;
        var mark = new Point(centre.X + Math.Cos(angle) * r * Saturation, centre.Y - Math.Sin(angle) * r * Saturation);
        dc.DrawEllipse(null, new Pen(Brushes.Black, 4), mark, 6, 6);
        dc.DrawEllipse(null, new Pen(Brushes.White, 2), mark, 6, 6);
        if (IsKeyboardFocused && TryFindResource("Brush.Border.Focus") is Brush focus)
            dc.DrawEllipse(null, new Pen(focus, 1.5), centre, r + 4, r + 4);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        _dragging = CaptureMouse();
        EditStarted?.Invoke(this, EventArgs.Empty);
        Pick(e.GetPosition(this));
        if (!_dragging)
            EditEnded?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging && e.LeftButton == MouseButtonState.Pressed)
            Pick(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragging)
        {
            Pick(e.GetPosition(this));
            ReleaseMouseCapture();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragging)
            return;
        _dragging = false;
        EditEnded?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusedChanged(e);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var (hue, saturation) = e.Key switch
        {
            Key.Left => (Hue - 2, Saturation), Key.Right => (Hue + 2, Saturation),
            Key.Up => (Hue, Saturation + 0.02), Key.Down => (Hue, Saturation - 0.02),
            _ => (Hue, Saturation),
        };
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down))
            return;
        SetPosition(hue, saturation);
        Changed?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void Pick(Point point)
    {
        var delta = point - Centre;
        if (Radius <= 0)
            return;
        var saturation = Math.Min(1, delta.Length / Radius);
        var hue = saturation == 0 ? Hue : Math.Atan2(-delta.Y, delta.X) * 180 / Math.PI;
        SetPosition(hue, saturation);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal static Rgba FromHsv(double hue, double saturation, double value)
    {
        hue = (hue % 360 + 360) % 360 / 60;
        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs(hue % 2 - 1));
        var (r, g, b) = (int)hue switch
        {
            0 => (chroma, x, 0d), 1 => (x, chroma, 0d), 2 => (0d, chroma, x),
            3 => (0d, x, chroma), 4 => (x, 0d, chroma), _ => (chroma, 0d, x),
        };
        byte Channel(double c) => (byte)Math.Round(Math.Clamp(c + value - chroma, 0, 1) * 255);
        return new Rgba(Channel(r), Channel(g), Channel(b));
    }

    internal static (double Hue, double Saturation, double Value) ToHsv(Rgba color)
    {
        var r = color.R / 255d;
        var g = color.G / 255d;
        var b = color.B / 255d;
        var max = Math.Max(r, Math.Max(g, b));
        var delta = max - Math.Min(r, Math.Min(g, b));
        var hue = delta == 0 ? 0 : max == r ? (g - b) / delta : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        return ((hue * 60 + 360) % 360, max == 0 ? 0 : delta / max, max);
    }

    internal static Brush Ramp(params Rgba[] colors)
    {
        var stops = new GradientStopCollection();
        for (var i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            stops.Add(new GradientStop(Color.FromRgb(color.R, color.G, color.B), (double)i / (colors.Length - 1)));
        }
        var brush = new LinearGradientBrush(stops, new Point(0, 0.5), new Point(1, 0.5));
        brush.Freeze();
        return brush;
    }

    private static BitmapSource CreateWheel()
    {
        const int size = 320;
        const double radius = size / 2d;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var dx = x + 0.5 - radius;
            var dy = radius - y - 0.5;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance > radius)
                continue;
            var color = FromHsv(Math.Atan2(dy, dx) * 180 / Math.PI, distance / radius, 1);
            var offset = (y * size + x) * 4;
            pixels[offset] = color.B;
            pixels[offset + 1] = color.G;
            pixels[offset + 2] = color.R;
            pixels[offset + 3] = (byte)Math.Round(Math.Clamp(radius - distance, 0, 1) * 255);
        }
        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
