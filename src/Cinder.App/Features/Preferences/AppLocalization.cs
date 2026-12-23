using System.Globalization;
using Cinder.App.Resources;

namespace Cinder.App.Features.Preferences;

public enum AppLanguage { English, Spanish }

internal static class AppLocalization
{
    internal static void Apply(AppLanguage language)
    {
        var ui = CultureInfo.GetCultureInfo(language == AppLanguage.Spanish ? "es" : "en");
        var format = CultureInfo.CreateSpecificCulture(ui.Name);
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = format;
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture = ui;
        Strings.Culture = ui;
    }
}
