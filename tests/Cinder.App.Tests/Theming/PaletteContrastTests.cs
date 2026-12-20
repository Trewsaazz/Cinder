using Cinder.App.Theming;
using Cinder.DesignTokens;

namespace Cinder.App.Tests.Theming;

// Every palette is held to the same WCAG AA rules (Cinder.DesignTokens.ContrastRules, listed in docs/theme.md,
// section 4): text 4.5:1, marks and outlines 3:1, a floor for disabled text, and the colours that must tell
// things apart (syntax roles; the accent against error, warning and the rest), and the tone separation that keeps
// islands, hover rows, separators, inputs and menus visible (known-bugs #11). A failure names the theme, the
// pair and the ratio. The palettes are read from the committed XAML, so this tests what WPF will load.
public class PaletteContrastTests
{
    public static readonly TheoryData<AppTheme> Themes = [.. Enum.GetValues<AppTheme>()];

    [Theory]
    [MemberData(nameof(Themes))]
    public void Palette_MeetsTheContrastRules(AppTheme theme)
    {
        var failures = ContrastRules.Check(theme.ToString(), XamlPaletteReader.Read(ThemingFiles.Palette(theme))).ToList();

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    // The accent is the theme's identity: it is used as written in design-tokens.json, never adjusted to pass a
    // rule (the foreground on it, the text and mark shades beside it, are what adapt).
    [Theory]
    [MemberData(nameof(Themes))]
    public void Accent_IsTheOneInTheTokenFile(AppTheme theme)
    {
        var definition = TokenFile.Load(ThemingFiles.TokenFile)
            .Themes.Single(t => t.Name == theme.ToString());

        Assert.Equal(definition.Seeds.Accent, XamlPaletteReader.Read(ThemingFiles.Palette(theme)).Colour("Brush.Accent"));
    }

    // Known bug #11: the light collection themes drew their islands as dark as the canvas (or darker), and Sage
    // drew inputs and menus in the same white as its panel. Each tone rule must catch its own case: start from a
    // palette that passes (Linen), break one surface, and expect that rule, and only it, to fail.
    [Theory]
    [InlineData("Brush.Surface.Panel", "#ECE8E5", "islands lighter than the canvas")]
    [InlineData("Brush.Surface.Hover", "#F4F2F0", "hover visible on a panel")]
    [InlineData("Brush.Border.Subtle", "#F2F0EE", "separators visible on a panel")]
    [InlineData("Brush.Surface.Sunken", "#F7F5F3", "inputs visible on a panel")]
    [InlineData("Brush.Surface.Input", "#F7F5F3", "filled inputs visible on a panel")]
    [InlineData("Brush.Surface.Overlay", "#F7F5F3", "menus visible on a panel")]
    public void ToneRule_CatchesASurfaceThatBlendsIntoItsNeighbour(string key, string colour, string rule)
    {
        var palette = XamlPaletteReader.Read(ThemingFiles.Palette(AppTheme.Linen));
        Assert.Empty(ContrastRules.Check("Linen", palette));

        palette[key] = TokenValue.Brush(Rgba.Parse(colour));

        var failures = ContrastRules.Check("Linen", palette).Where(f => f.Rule.StartsWith(rule, StringComparison.Ordinal)).ToList();
        Assert.True(failures.Count > 0, $"No '{rule}' failure when {key} is {colour}.");
    }
}
