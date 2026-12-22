using Cinder.App.Resources;
using Cinder.App.Theming;

namespace Cinder.App.Features.Preferences;

// A theme in the Preferences picker: its name and the group (Dark or Light) it is listed under. Each is
// drawn as a swatch of its own palette by the ThemeSwatch control.
public sealed record ThemeChoice(AppTheme Value, string Label, string Group)
{
    public static ThemeChoice Create(AppTheme theme) => new(
        theme,
        Strings.ResourceManager.GetString($"Preferences_Theme{theme}") ?? theme.ToString(),
        theme is AppTheme.Forge or AppTheme.Ignition
            ? Strings.Preferences_ThemesDefault
            : AppThemes.IsDark(theme)
                ? Strings.Preferences_ThemesDark
                : Strings.Preferences_ThemesLight);

    // Default themes (Forge, Ignition) lead, followed by Dark, then Light.
    public static IReadOnlyList<ThemeChoice> All { get; } =
        Enum.GetValues<AppTheme>()
            .OrderByDescending(theme => theme is AppTheme.Forge or AppTheme.Ignition)
            .ThenByDescending(theme => theme == AppTheme.Forge)
            .ThenByDescending(AppThemes.IsDark)
            .Select(Create)
            .ToList();

    public override string ToString() => Label;
}
