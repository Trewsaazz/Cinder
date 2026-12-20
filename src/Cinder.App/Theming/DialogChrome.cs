using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;

namespace Cinder.App.Theming;

// What a dialog's own title bar (Window.Dialog) needs from code. A style cannot add command
// bindings, so Window.Dialog sets DialogChrome.IsEnabled and this makes the title bar's close button
// work, the way MainWindow handles its window buttons: the same SystemCommands, so Close behaves
// like the X of a standard title bar (Alt+F4, Esc, dragging and the system menu stay with Windows).
//
// It also corrects a WPF quirk: a window that sizes itself to its content (SizeToContent) is measured
// with the standard title bar's height before WindowChrome removes it, so it opens that much too tall,
// with an empty strip below the dialog. Measuring again once the window handle exists gives the size
// the content needs.
public static class DialogChrome
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(DialogChrome), new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly ConditionalWeakTable<Window, CommandBinding> Bindings = new();

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not Window window)
            return;

        if ((bool)e.NewValue)
        {
            if (Bindings.TryGetValue(window, out _))
                return;
            var binding = new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(window));
            Bindings.Add(window, binding);
            window.CommandBindings.Add(binding);
            window.SourceInitialized += OnSourceInitialized;
        }
        else if (Bindings.TryGetValue(window, out var binding))
        {
            window.CommandBindings.Remove(binding);
            Bindings.Remove(window);
            window.SourceInitialized -= OnSourceInitialized;
        }
    }

    private static void OnSourceInitialized(object? sender, EventArgs e) => ((Window)sender!).InvalidateMeasure();
}
