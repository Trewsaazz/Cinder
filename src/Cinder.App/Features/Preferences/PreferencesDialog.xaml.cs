using System.Windows;
using Cinder.App.Theming;

namespace Cinder.App.Features.Preferences;

public partial class PreferencesDialog : Window
{
    private readonly IThemeService _themes;

    internal PreferencesDialog(PreferencesViewModel model, IThemeService themes)
    {
        _themes = themes;
        InitializeComponent();
        Width = Math.Min(Width, Math.Max(MinWidth, SystemParameters.WorkArea.Width - 24));
        Height = Math.Min(Height, Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24));
        DataContext = model;
    }

    private void OnOpenCustomTheme(object sender, RoutedEventArgs e)
    {
        var model = (PreferencesViewModel)DataContext;
        new CustomThemeDialog(model.CreateEditor(), _themes) { Owner = this }.ShowDialog();
        model.Refresh();
    }
}
