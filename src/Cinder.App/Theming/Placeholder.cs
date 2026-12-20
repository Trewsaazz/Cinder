using System.Windows;
using System.Windows.Controls;

namespace Cinder.App.Theming;

// Attached placeholder text for TextBox and PasswordBox (InputTemplate in Theming/Controls/Inputs.xaml).
// Tracks whether the control has content so the template shows the placeholder without binding
// directly to Text (which PasswordBox lacks).
public static class Placeholder
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Placeholder),
        new FrameworkPropertyMetadata(null, OnTextChanged));

    public static readonly DependencyProperty IsVisibleProperty = DependencyProperty.RegisterAttached(
        "IsVisible", typeof(bool), typeof(Placeholder),
        new FrameworkPropertyMetadata(false));

    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);

    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    public static bool GetIsVisible(DependencyObject element) => (bool)element.GetValue(IsVisibleProperty);

    private static void SetIsVisible(DependencyObject element, bool value) => element.SetValue(IsVisibleProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TextBox textBox)
        {
            textBox.TextChanged -= OnTextBoxTextChanged;
            if (!string.IsNullOrEmpty(e.NewValue as string))
                textBox.TextChanged += OnTextBoxTextChanged;
            UpdateVisibility(textBox, textBox.Text.Length > 0);
        }
        else if (d is PasswordBox passwordBox)
        {
            passwordBox.PasswordChanged -= OnPasswordBoxChanged;
            if (!string.IsNullOrEmpty(e.NewValue as string))
                passwordBox.PasswordChanged += OnPasswordBoxChanged;
            UpdateVisibility(passwordBox, passwordBox.Password.Length > 0);
        }
    }

    private static void OnTextBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox textBox)
            UpdateVisibility(textBox, textBox.Text.Length > 0);
    }

    private static void OnPasswordBoxChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox passwordBox)
            UpdateVisibility(passwordBox, passwordBox.Password.Length > 0);
    }

    private static void UpdateVisibility(DependencyObject element, bool hasContent) =>
        SetIsVisible(element, !hasContent && !string.IsNullOrEmpty(GetText(element)));
}
