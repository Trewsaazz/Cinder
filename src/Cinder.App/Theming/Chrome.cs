using System.Windows;

namespace Cinder.App.Theming;

// Window chrome helpers for the custom title bar.
public static class Chrome
{
    // Hover state set from code for the maximise button. Windows 11 shows Snap Layouts only when
    // the window reports that button as non-client area, so WPF never sees the mouse over it and
    // MainWindow sets this instead (Button.Caption shows it like IsMouseOver).
    public static readonly DependencyProperty IsHotProperty = DependencyProperty.RegisterAttached(
        "IsHot", typeof(bool), typeof(Chrome), new FrameworkPropertyMetadata(false));

    public static bool GetIsHot(DependencyObject element) => (bool)element.GetValue(IsHotProperty);

    public static void SetIsHot(DependencyObject element, bool value) => element.SetValue(IsHotProperty, value);
}
