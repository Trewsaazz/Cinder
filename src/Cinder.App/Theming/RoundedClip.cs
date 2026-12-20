using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cinder.App.Theming;

// Clips a Border's child to the Border's rounded inner edge (the corner radius minus the frame), so a
// data grid's square header or a scrollbar inside a rounded pane does not poke out at the corners.
// WPF's ClipToBounds clips square, and Border does not clip to its own corners. Used by Border.Pane
// (Theming/Controls/Base.xaml, docs/theme.md section 9).
public static class RoundedClip
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(RoundedClip),
        new FrameworkPropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    // The clip's corner radius for a border: the outer radius less the frame's thickness, never below 0.
    public static double InnerRadius(Border border) =>
        Math.Max(0, border.CornerRadius.TopLeft - Math.Max(border.BorderThickness.Left, border.BorderThickness.Top));

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border border)
            return;

        border.SizeChanged -= OnBorderSizeChanged;
        if ((bool)e.NewValue)
        {
            border.SizeChanged += OnBorderSizeChanged;
            Update(border);
        }
        else if (border.Child is { } child)
        {
            child.ClearValue(UIElement.ClipProperty);
        }
    }

    private static void OnBorderSizeChanged(object sender, SizeChangedEventArgs e) => Update((Border)sender);

    private static void Update(Border border)
    {
        if (border.Child is not { } child)
            return;

        var thickness = border.BorderThickness;
        var width = border.ActualWidth - thickness.Left - thickness.Right;
        var height = border.ActualHeight - thickness.Top - thickness.Bottom;
        if (width <= 0 || height <= 0)
        {
            child.ClearValue(UIElement.ClipProperty);
            return;
        }

        var radius = InnerRadius(border);
        var clip = new RectangleGeometry(
            new Rect(-border.Padding.Left, -border.Padding.Top, width, height),
            radius, radius);
        clip.Freeze();
        child.Clip = clip;
    }
}
