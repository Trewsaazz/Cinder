using System.Windows;
using System.Windows.Media;
using Cinder.DesignTokens;

namespace Cinder.App.Theming;

// The colour themes the app can show (docs/theme.md, section 3). Each is a palette file in Theming/Palettes,
// generated from design-tokens.json, whose name is the enum value's; the values are saved by name in
// settings.json, so they are never renamed.
public enum AppTheme
{
    // Warm light theme.
    Linen,

    // Dark theme, wine-tinted.
    Merlot,

    // Dark theme: charcoal and steel with an electric blue accent.
    Obsidian,

    // Dark theme: night blue and indigo with a soft violet accent.
    Nocturne,

    // Dark theme: forest green with an emerald accent.
    Evergreen,

    // Light theme: ivory with a soft gold accent.
    Champagne,

    // Dark theme: industrial grey with a muted lime accent.
    Graphite,

    // Dark theme: ocean blue with a cyan accent.
    Abyss,

    // Dark theme: blue-grey with an ice-green accent.
    Nord,

    // Dark theme: charcoal and brown with a copper accent.
    Ember,

    // Dark theme: violet black with a lavender accent.
    Amethyst,

    // Dark theme: warm black and bronze with a champagne-gold accent.
    Sovereign,

    // Dark theme: cherry black with a pastel pink accent.
    Sakura,

    // Light theme: cool porcelain with a steel-blue accent.
    Porcelain,

    // Light theme: warm sandstone with a terracotta accent.
    Sandstone,

    // Light theme: natural white with a sage-green accent.
    Sage,

    // Light theme: rose-tinted white with a muted rose accent.
    Rosewater,

    // Dark theme: neutral charcoal and cool slate with a crisp silver accent.
    Carbon,

    // Dark theme: near-OLED pitch black with an electric orchid-magenta accent.
    Onyx,

    // Dark theme: volcanic charcoal with a bold crimson-red accent.
    Crimson,

    // Dark theme: warm dark roast brown with a sea-glass teal accent.
    Espresso,

    // Dark theme: midnight blue-slate with a warm sunset tangerine accent.
    Solstice,

    // Light theme: crisp neutral paper with a deep charcoal ink accent.
    Paper,

    // Light theme: soft lavender-white with a deep royal violet accent.
    Lilac,

    // Light theme: pale mineral sea-glass with a deep ocean-teal accent.
    Aqua,

    // Light theme: frost-white and ice-grey with a deep sapphire-cobalt accent.
    Glacier,

    // Light theme: warm cream-stone with a deep botanical olive accent.
    Olive,

    // Flagship dark theme: neutral graphite islands with white pill buttons and fire activity colours.
    Forge,

    // Flagship light theme: cool light canvas with white islands, black pill buttons and fire activity colours.
    Ignition,
}

public interface IThemeService
{
    AppTheme Current { get; }
    CustomThemeColors? CurrentCustom { get; }

    // Raised after a different theme is applied.
    event EventHandler? Changed;

    void Apply(AppTheme theme, CustomThemeColors? custom = null);
}

// Swaps the palette dictionary in the application resources. Everything that uses a palette key
// through DynamicResource updates immediately, without reopening windows.
public sealed class ThemeService : IThemeService
{
    private readonly ResourceDictionary _resources;
    private ResourceDictionary _palette;
    private CustomThemeColors? _custom;

    // The theme the app starts in (docs/theme.md, section 3). App.xaml merges its palette.
    public const AppTheme Default = AppTheme.Forge;

    // Takes over the palette already merged into the resources (App.xaml merges the default one),
    // or adds the default palette if there is none.
    public ThemeService(ResourceDictionary resources)
    {
        _resources = resources;

        var existing = resources.MergedDictionaries.FirstOrDefault(ThemePalettes.IsPalette);
        if (existing is null)
        {
            existing = ThemePalettes.Load(Default);
            resources.MergedDictionaries.Insert(0, existing);
        }

        _palette = existing;
        Current = ThemePalettes.ThemeOf(existing) ?? Default;
        UpdateFlameBrush(_palette);
    }

    public AppTheme Current { get; private set; }
    public CustomThemeColors? CurrentCustom => _custom;

    public event EventHandler? Changed;

    // Environment variable that picks the theme at startup without changing saved preferences.
    public const string PreviewVariable = "CINDER_THEME";

    // The theme named by text such as "merlot" (any case), or null if it names none.
    public static AppTheme? Parse(string? name) =>
        Enum.GetValues<AppTheme>().Cast<AppTheme?>()
            .FirstOrDefault(theme => string.Equals(theme.ToString(), name?.Trim(), StringComparison.OrdinalIgnoreCase));

    public void Apply(AppTheme theme, CustomThemeColors? custom = null)
    {
        if (theme == Current && custom == _custom)
            return;

        ResourceDictionary? palette = null;
        if (custom?.Derive() is { } derived && !ContrastRules.Check("Custom", derived).Any())
            palette = PaletteResources.Create(derived);
        else
            custom = null;

        if (theme == Current && custom == _custom)
            return;

        palette ??= ThemePalettes.Load(theme);
        _resources.MergedDictionaries[_resources.MergedDictionaries.IndexOf(_palette)] = palette;
        _palette = palette;
        _custom = custom;
        Current = theme;
        UpdateFlameBrush(palette);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateFlameBrush(ResourceDictionary palette)
    {
        if (palette["Color.Flame.Start"] is Color start
            && palette["Color.Flame.Mid"] is Color mid
            && palette["Color.Flame.End"] is Color end)
        {
            _resources["Brush.Flame"] = PaletteResources.FlameBrush(start, mid, end);
        }
    }
}
