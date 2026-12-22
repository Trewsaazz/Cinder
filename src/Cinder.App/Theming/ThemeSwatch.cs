using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Cinder.App.Theming;

// A miniature window drawn from one theme's own palette (not the current one): the canvas, a side island and
// a document island, text lines in Primary and Muted, and a button in the accent with its foreground. The
// Preferences picker shows one per theme, so a theme can be judged before it is chosen.
public sealed class ThemeSwatch : FrameworkElement
{
    public static readonly DependencyProperty ThemeProperty = DependencyProperty.Register(
        nameof(Theme), typeof(AppTheme), typeof(ThemeSwatch),
        new FrameworkPropertyMetadata(default(AppTheme), FrameworkPropertyMetadataOptions.AffectsRender));

    // Palettes are dispatcher objects, so each UI thread keeps its own.
    private static readonly ConditionalWeakTable<Dispatcher, Dictionary<AppTheme, ResourceDictionary>> Palettes = [];

    public AppTheme Theme
    {
        get => (AppTheme)GetValue(ThemeProperty);
        set => SetValue(ThemeProperty, value);
    }

    private ResourceDictionary Palette()
    {
        var cache = Palettes.GetValue(Dispatcher, _ => []);
        if (!cache.TryGetValue(Theme, out var palette))
            cache[Theme] = palette = ThemePalettes.Load(Theme);
        return palette;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 40 || height < 24)
            return;

        var palette = Palette();
        Brush Get(string key) => (Brush)palette[key];

        var outline = new Pen(Get("Brush.Border.Default"), 1);
        dc.DrawRoundedRectangle(Get("Brush.Surface.Window"), outline, new Rect(0.5, 0.5, width - 1, height - 1), 8, 8);

        const double gap = 5;
        var side = new Rect(gap + 0.5, gap + 0.5, Math.Round(width * 0.24), height - 2 * gap - 1);
        var document = new Rect(side.Right + gap, side.Top, width - side.Right - 2 * gap - 0.5, side.Height);
        dc.DrawRoundedRectangle(Get("Brush.Surface.Panel"), null, side, 5, 5);
        dc.DrawRoundedRectangle(Get("Brush.Surface.Panel"), null, document, 5, 5);

        // The side island: three entries, the first of them selected.
        dc.DrawRoundedRectangle(Get("Brush.Surface.Selection"), null, new Rect(side.Left + 4, side.Top + 6, side.Width - 8, 8), 3, 3);
        for (var i = 1; i < 4; i++)
            dc.DrawRoundedRectangle(Get("Brush.Text.Muted"), null, new Rect(side.Left + 7, side.Top + 8 + i * 12, side.Width * 0.5 + (i % 2) * 4, 3), 1.5, 1.5);

        // The document island: a title, two lines of code, and the primary button.
        dc.DrawRoundedRectangle(Get("Brush.Text.Primary"), null, new Rect(document.Left + 8, document.Top + 8, document.Width * 0.42, 4), 2, 2);
        dc.DrawRoundedRectangle(Get("Brush.Text.Muted"), null, new Rect(document.Left + 8, document.Top + 19, document.Width * 0.7, 3), 1.5, 1.5);
        dc.DrawRoundedRectangle(Get("Brush.Syntax.Keyword"), null, new Rect(document.Left + 8, document.Top + 27, document.Width * 0.18, 3), 1.5, 1.5);
        dc.DrawRoundedRectangle(Get("Brush.Text.Secondary"), null, new Rect(document.Left + 8 + document.Width * 0.22, document.Top + 27, document.Width * 0.3, 3), 1.5, 1.5);

        var button = new Rect(document.Right - 38, document.Bottom - 20, 30, 12);
        dc.DrawRoundedRectangle(Get("Brush.Text.Primary"), null, button, 6, 6);
        dc.DrawRoundedRectangle(Get("Brush.Surface.Window"), null, new Rect(button.Left + 8, button.Top + 4.5, 14, 3), 1.5, 1.5);
    }
}
