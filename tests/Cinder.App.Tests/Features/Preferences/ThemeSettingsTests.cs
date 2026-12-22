using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Cinder.App.Features.Preferences;
using Cinder.App.Tests.Support;
using Cinder.App.Theming;
using Cinder.DesignTokens;

namespace Cinder.App.Tests.Features.Preferences;

public sealed class ThemeSettingsTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cinder-themes-");
    private string SettingsPath => Path.Combine(_directory.FullName, "settings.json");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void EveryStarterPreservesTheShippedPalette() => Sta.Run(() =>
    {
        foreach (var theme in Enum.GetValues<AppTheme>())
        {
            var palette = Assert.IsType<Palette>(CustomThemeColors.Starter(theme).Derive());
            Assert.Empty(ContrastRules.Check(theme.ToString(), palette));
            var actual = PaletteResources.Create(palette);
            var expected = ThemePalettes.Load(theme);
            foreach (var entry in PaletteLayout.Entries)
            {
                var key = entry.Key;
                Assert.True(actual.Contains(key), key);
                if (expected[key] is SolidColorBrush brush)
                    Assert.Equal(brush.Color, Assert.IsType<SolidColorBrush>(actual[key]).Color);
                else if (expected[key] is GradientBrush gradient)
                    Assert.Equal(gradient.GradientStops.Select(g => g.Color),
                        Assert.IsAssignableFrom<GradientBrush>(actual[key]).GradientStops.Select(g => g.Color));
                else
                    Assert.Equal(expected[key], actual[key]);
            }
        }
    });

    [Fact]
    public void WindowsChangesPreserveBothChoicesAndStopAfterDisposal() => Sta.Run(() =>
    {
        var store = new SettingsStore(SettingsPath);
        var custom = CustomThemeColors.Starter(AppTheme.Paper) with { Flame = "#33AAFF" };
        var settings = new AppSettings(AppTheme.Nord, true, true, custom);
        Assert.True(store.TrySave(settings));
        Assert.Equal(settings, new SettingsStore(SettingsPath).Current);
        Assert.Contains("Nord", File.ReadAllText(SettingsPath));
        var themes = new ThemeService(new ResourceDictionary());
        var light = true;
        using var monitor = new WindowsThemeMonitor(Dispatcher.CurrentDispatcher, () => store.Current, themes, () => light);
        monitor.Refresh();
        Assert.Equal(AppTheme.Ignition, themes.Current);
        light = false;
        monitor.Refresh();
        Assert.Equal(AppTheme.Forge, themes.Current);
        Assert.Null(themes.CurrentCustom);
        Assert.True(store.TrySave(settings with { FollowWindowsTheme = false }));
        store.Current.Apply(themes, () => light);
        monitor.Refresh();
        Assert.Equal(custom, themes.CurrentCustom);
        Assert.Equal(AppTheme.Nord, themes.Current);
        monitor.Dispose();
        Assert.True(store.TrySave(settings));
        monitor.Refresh();
        Assert.Equal(custom, themes.CurrentCustom);
    });

    [Fact]
    public void InvalidSavedValuesAndFailedWritesAreSafe() => Sta.Run(() =>
    {
        File.WriteAllText(SettingsPath, "{");
        var store = new SettingsStore(SettingsPath);
        Assert.Equal(new AppSettings(), store.Current);
        var draft = CustomThemeColors.Starter(AppTheme.Forge);
        var invalid = draft with { Status = new CustomStatusColors(Info: draft.Panel) };
        var themes = new ThemeService(new ResourceDictionary());
        themes.Apply(AppTheme.Linen, draft);
        Assert.NotNull(themes.CurrentCustom);
        themes.Apply(AppTheme.Linen, invalid);
        Assert.Null(themes.CurrentCustom);
        Assert.Equal(AppTheme.Linen, themes.Current);
        Assert.True(store.TrySave(new AppSettings(AppTheme.Linen, false, true, invalid)));
        Assert.Equal(new AppSettings(AppTheme.Linen), new SettingsStore(SettingsPath).Current);
        Assert.Null((draft with { Accent = "##123456" }).Derive());
        var blocked = new SettingsStore(Path.Combine(SettingsPath, "blocked"));
        Assert.False(blocked.TrySave(new AppSettings(AppTheme.Linen)));
        Assert.Equal(new AppSettings(), blocked.Current);
    });
}
