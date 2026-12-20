using System.Windows;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Theming;

// Puts a theme and the shared styles into a detached resource dictionary, so a view built in a test looks
// as it does in the app.
internal static class ThemeHost
{
    private static ResourceDictionary? _sharedTheme;

    internal static void Apply(ResourceDictionary resources, AppTheme theme)
    {
        new ThemeService(resources).Apply(theme);
        _sharedTheme ??= new ResourceDictionary
        {
            Source = new Uri("/Cinder;component/Theming/Theme.xaml", UriKind.Relative),
        };
        resources.MergedDictionaries.Add(_sharedTheme);
    }
}
