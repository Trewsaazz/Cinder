using System.Globalization;
using System.IO;
using System.Resources;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Cinder.App.Features.Preferences;
using Cinder.App.Resources;
using Cinder.App.Tests.Support;
using Cinder.App.Tests.Theming;
using Cinder.App.Theming;

namespace Cinder.App.Tests.Features.Preferences;

public sealed class AppearanceTests
{
    [Fact]
    public void SettingsPersistAndApplyDensityFontsAndLigatures() => Sta.Run(() =>
    {
        var folder = Directory.CreateTempSubdirectory("cinder-appearance-test-");
        try
        {
            var path = Path.Combine(folder.FullName, "settings.json");
            var store = new SettingsStore(path);
            var resources = new ResourceDictionary();
            ThemeHost.Apply(resources, AppTheme.Forge);
            var themes = new ThemeService(resources);
            var original = store.Current;
            var model = new PreferencesViewModel(store);
            model.Density = AppDensity.Compact;
            model.InterfaceFont = AppInterfaceFont.SegoeUi;
            model.CodeFont = AppCodeFont.Consolas;
            model.CodeFontSize = 20;
            model.CodeLigatures = true;
            model.Language = AppLanguage.Spanish;
            Assert.Equal(store.Current, new SettingsStore(path).Current);
            AppearanceSettings.Apply(store.Current, original, themes, resources);
            Assert.Equal(28d, resources["Height.Control"]);
            Assert.Equal("Segoe UI", Assert.IsType<FontFamily>(resources["Font.UI"]).Source);
            Assert.Equal("Consolas", Assert.IsType<FontFamily>(resources["Font.Code"]).Source);
            Assert.Equal(20d, resources["FontSize.Code"]);
            Assert.Equal(28d, resources["LineHeight.Code"]);
            Assert.Equal(true, resources["Editor.CodeLigatures"]);
            AppearanceSettings.Apply(original, store.Current, themes, resources);
            Assert.Equal(32d, resources["Height.Control"]);
            Assert.Contains("Google Sans Flex", Assert.IsType<FontFamily>(resources["Font.UI"]).Source);
            Assert.Equal(false, resources["Editor.CodeLigatures"]);
        }
        finally { folder.Delete(recursive: true); }
    });

    [Fact]
    public void SpanishSatelliteHasEveryKeyAndMatchingFormatArguments()
    {
        var english = Strings.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo("en"), true, true)!;
        var spanish = Strings.ResourceManager.GetResourceSet(CultureInfo.GetCultureInfo("es"), true, false)!;
        Assert.NotNull(spanish);
        foreach (System.Collections.DictionaryEntry entry in english)
        {
            var key = Assert.IsType<string>(entry.Key);
            var translated = spanish.GetString(key);
            Assert.False(string.IsNullOrEmpty(translated), key);
            Assert.Equal(Regex.Matches((string)entry.Value!, @"\{\d+(?::[^}]+)?\}").Select(m => m.Value).Order(),
                Regex.Matches(translated!, @"\{\d+(?::[^}]+)?\}").Select(m => m.Value).Order());
        }
        Assert.Equal("Abrir archivo…", spanish.GetString(nameof(Strings.Log_Open)));
    }
}
