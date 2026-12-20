using System.Windows;
using System.Windows.Media;

namespace Cinder.App.Theming;

// Puts an icon before a button's text: <Button theming:ButtonIcon.Glyph="{DynamicResource Icon.Plus}" />.
// The button template (Theming/Controls/Buttons.xaml) draws it in the button's text colour.
public static class ButtonIcon
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached(
        "Glyph", typeof(Geometry), typeof(ButtonIcon), new FrameworkPropertyMetadata(null));

    public static Geometry? GetGlyph(DependencyObject element) => (Geometry?)element.GetValue(GlyphProperty);

    public static void SetGlyph(DependencyObject element, Geometry? value) => element.SetValue(GlyphProperty, value);
}
