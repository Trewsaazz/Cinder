using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Cinder.App.Theming;

// Draws one of the Lucide geometries in Icons.xaml (docs/theme.md, section 7): a 24 x 24 stroke
// drawing scaled to Size, always with a 1.5 px round-capped stroke. The colour is Foreground,
// inherited like text colour, so an icon next to text matches it; set it to a palette brush to tint.
public sealed class Icon : FrameworkElement
{
    // Lucide draws on a 24 x 24 grid.
    private const double DesignSize = 24;
    private const double StrokeWidth = 1.5;

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(Geometry), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(Icon),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(Icon),
        new FrameworkPropertyMetadata(SystemColors.ControlTextBrush,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public Geometry? Glyph
    {
        get => (Geometry?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    // Width and height in device-independent pixels: 16 in trees, menus, tabs and buttons, 20 in the
    // activity bar, 32 in empty states.
    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public Brush? Foreground
    {
        get => (Brush?)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override System.Windows.Size MeasureOverride(System.Windows.Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Glyph is null || Foreground is null || Size <= 0)
            return;

        // The pen is scaled with the drawing, so divide to keep the stroke at 1.5 px on screen.
        var scale = Size / DesignSize;
        var pen = new Pen(Foreground, StrokeWidth / scale)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };

        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        drawingContext.DrawGeometry(null, pen, Glyph);
        drawingContext.Pop();
    }
}
