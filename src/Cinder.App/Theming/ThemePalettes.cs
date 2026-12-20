using System.Windows;

namespace Cinder.App.Theming;

// Where a theme's palette lives and what it says about itself (Theming/Palettes/<Name>.xaml, generated from
// design-tokens.json). Shared by ThemeService and the Preferences picker, which draws a swatch from each.
public static class ThemePalettes
{
    public const string Folder = "Theming/Palettes/";

    // The palette key that says whether a theme is dark.
    public const string IsDarkKey = "Theme.IsDark";

    public static ResourceDictionary Load(AppTheme theme) =>
        new() { Source = new Uri($"/Cinder;component/{Folder}{theme}.xaml", UriKind.Relative) };

    public static bool IsPalette(ResourceDictionary dictionary) =>
        dictionary.Source?.OriginalString.Contains(Folder, StringComparison.OrdinalIgnoreCase) == true;

    // The theme a palette dictionary is the file of, from its source (".../Palettes/Merlot.xaml").
    public static AppTheme? ThemeOf(ResourceDictionary palette) =>
        Enum.GetValues<AppTheme>().Cast<AppTheme?>().FirstOrDefault(theme =>
            palette.Source?.OriginalString.EndsWith($"/{theme}.xaml", StringComparison.OrdinalIgnoreCase) == true);

    public static bool IsDark(ResourceDictionary palette) => (bool)palette[IsDarkKey];
}
