using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cinder.App.Tests.Support;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Theming;

public class ThemeServiceTests
{
    private static ResourceDictionary LinenPalette() =>
        new() { Source = new Uri("/Cinder;component/Theming/Palettes/Linen.xaml", UriKind.Relative) };

    private static Color ColorOf(object? brush) => Assert.IsType<SolidColorBrush>(brush).Color;

    [Theory]
    [InlineData("Forge", AppTheme.Forge)]
    [InlineData(" linen ", AppTheme.Linen)]
    [InlineData("FORGE", AppTheme.Forge)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("Dark", null)]
    [InlineData("1", null)]
    public void Parse_ReadsThemeNames(string? text, AppTheme? expected) =>
        Assert.Equal(expected, ThemeService.Parse(text));

    [Fact]
    public void Constructor_TakesOverTheMergedPalette() => Sta.Run(() =>
    {
        var resources = new ResourceDictionary();
        resources.MergedDictionaries.Add(LinenPalette());

        var themes = new ThemeService(resources);

        Assert.Equal(AppTheme.Linen, themes.Current);
        Assert.Single(resources.MergedDictionaries);
    });

    [Fact]
    public void Constructor_AddsTheDefaultPaletteWhenThereIsNone() => Sta.Run(() =>
    {
        var resources = new ResourceDictionary();

        var themes = new ThemeService(resources);

        Assert.Equal(AppTheme.Forge, ThemeService.Default);
        Assert.Equal(AppTheme.Forge, themes.Current);
        Assert.Equal(Color.FromRgb(0x10, 0x10, 0x12), ColorOf(resources["Brush.Surface.Window"]));
        Assert.IsType<LinearGradientBrush>(resources["Brush.Flame"]);
    });

    [Fact]
    public void Apply_SwapsThePaletteInPlace() => Sta.Run(() =>
    {
        var resources = new ResourceDictionary();
        var themes = new ThemeService(resources);
        var changes = 0;
        themes.Changed += (_, _) => changes++;

        themes.Apply(AppTheme.Linen);

        Assert.Equal(AppTheme.Linen, themes.Current);
        Assert.Equal(1, changes);
        Assert.Single(resources.MergedDictionaries);
        Assert.Equal(Color.FromRgb(0xEC, 0xE8, 0xE5), ColorOf(resources["Brush.Surface.Window"]));
    });

    [Fact]
    public void Apply_SameTheme_DoesNothing() => Sta.Run(() =>
    {
        var themes = new ThemeService(new ResourceDictionary());
        var changes = 0;
        themes.Changed += (_, _) => changes++;

        themes.Apply(ThemeService.Default);

        Assert.Equal(0, changes);
    });

    [Fact]
    public void Apply_UpdatesDynamicResourcesAlreadyInUse() => Sta.Run(() =>
    {
        var resources = new ResourceDictionary();
        var themes = new ThemeService(resources);
        var border = new Border { Resources = resources };
        border.SetResourceReference(Border.BackgroundProperty, "Brush.Surface.Window");
        var before = ColorOf(border.Background);

        themes.Apply(AppTheme.Linen);

        Assert.NotEqual(before, ColorOf(border.Background));
        Assert.Equal(ColorOf(resources["Brush.Surface.Window"]), ColorOf(border.Background));
    });
}
