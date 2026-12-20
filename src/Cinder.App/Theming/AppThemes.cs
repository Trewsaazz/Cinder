namespace Cinder.App.Theming;

// What the app knows about each theme without loading its palette (the picker groups by it; a test checks
// it against the palette files and design-tokens.json).
public static class AppThemes
{
    public static bool IsDark(AppTheme theme) => theme switch
    {
        AppTheme.Forge or AppTheme.Merlot or AppTheme.Obsidian or AppTheme.Nocturne or AppTheme.Evergreen
            or AppTheme.Graphite or AppTheme.Abyss or AppTheme.Nord or AppTheme.Ember or AppTheme.Amethyst
            or AppTheme.Sovereign or AppTheme.Sakura or AppTheme.Carbon or AppTheme.Onyx
            or AppTheme.Crimson or AppTheme.Espresso or AppTheme.Solstice => true,
        AppTheme.Ignition or AppTheme.Linen or AppTheme.Champagne or AppTheme.Porcelain or AppTheme.Sandstone
            or AppTheme.Sage or AppTheme.Rosewater or AppTheme.Paper or AppTheme.Lilac
            or AppTheme.Aqua or AppTheme.Glacier or AppTheme.Olive => false,
        _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "Say whether the new theme is dark in AppThemes.IsDark."),
    };
}
