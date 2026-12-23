using System.Windows;
using System.Windows.Media;
using Cinder.App.Features.Preferences;

namespace Cinder.App.Theming;

public enum AppDensity { Comfortable, Compact }
public enum AppInterfaceFont { GoogleSansFlex, SegoeUi, SegoeUiVariable }
public enum AppCodeFont { JetBrainsMono, CascadiaCode, CascadiaMono, Consolas }

internal static class AppearanceSettings
{
    private const string CompactFile = "Metrics.Compact.xaml";

    internal static bool IsAvailable(AppInterfaceFont font) => font != AppInterfaceFont.SegoeUiVariable || HasFont("Segoe UI Variable Text");
    internal static bool IsAvailable(AppCodeFont font) => font switch
    {
        AppCodeFont.CascadiaCode => HasFont("Cascadia Code"),
        AppCodeFont.CascadiaMono => HasFont("Cascadia Mono"),
        _ => true,
    };
    private static bool HasFont(string name) => Fonts.SystemFontFamilies.Any(font => string.Equals(font.Source, name, StringComparison.OrdinalIgnoreCase));

    internal static void Apply(AppSettings settings, AppSettings? previous, IThemeService themes, ResourceDictionary resources)
    {
        if (previous is null || previous.Theme != settings.Theme || previous.FollowWindowsTheme != settings.FollowWindowsTheme ||
            previous.UseCustomTheme != settings.UseCustomTheme || settings.UseCustomTheme && previous.CustomTheme != settings.CustomTheme)
            settings.Apply(themes, WindowsThemeMonitor.ReadLightMode);

        if (previous is null || previous.Density != settings.Density)
        {
            for (var index = resources.MergedDictionaries.Count - 1; index >= 0; index--)
                if (resources.MergedDictionaries[index].Source?.ToString().EndsWith(CompactFile, StringComparison.OrdinalIgnoreCase) == true)
                    resources.MergedDictionaries.RemoveAt(index);
            if (settings.Density == AppDensity.Compact)
                resources.MergedDictionaries.Add(new ResourceDictionary
                { Source = new Uri("/Cinder;component/Theming/" + CompactFile, UriKind.Relative) });
        }

        if (previous is null || previous.InterfaceFont != settings.InterfaceFont)
        {
            var family = settings.InterfaceFont switch
            {
                AppInterfaceFont.SegoeUi => "Segoe UI",
                AppInterfaceFont.SegoeUiVariable when IsAvailable(settings.InterfaceFont) => "Segoe UI Variable Text, Segoe UI",
                _ => null,
            };
            SetFont(resources, "Font.UI", family);
            SetFont(resources, "Font.Display", settings.InterfaceFont == AppInterfaceFont.SegoeUiVariable && family is not null
                ? "Segoe UI Variable Display, Segoe UI" : family);
        }
        if (previous is null || previous.CodeFont != settings.CodeFont)
        {
            var family = settings.CodeFont switch
            {
                AppCodeFont.CascadiaCode when IsAvailable(settings.CodeFont) => "Cascadia Code, Consolas",
                AppCodeFont.CascadiaMono when IsAvailable(settings.CodeFont) => "Cascadia Mono, Consolas",
                AppCodeFont.Consolas => "Consolas",
                _ => null,
            };
            SetFont(resources, "Font.Code", family);
        }
        resources["FontSize.Code"] = (double)settings.CodeFontSize;
        resources["LineHeight.Code"] = settings.CodeFontSize * 1.4;
        resources["Editor.CodeLigatures"] = settings.CodeLigatures;
    }

    private static void SetFont(ResourceDictionary resources, string key, string? family)
    {
        if (family is null) resources.Remove(key);
        else resources[key] = new FontFamily(family);
    }
}
