using Cinder.App.Resources;
using Cinder.App.Theming;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Cinder.App.Features.Preferences;

internal sealed partial class PreferencesViewModel(SettingsStore store) : ObservableObject
{
    [ObservableProperty]
    public partial string? Error { get; private set; }

    public bool FollowWindowsTheme
    {
        get => store.Current.FollowWindowsTheme;
        set
        {
            if (value != FollowWindowsTheme)
                Save(store.Current with { FollowWindowsTheme = value });
        }
    }

    public sealed record Choice<T>(T Value, string Label);
    public IReadOnlyList<Choice<AppDensity>> Densities { get; } =
        [new(AppDensity.Comfortable, Strings.Preferences_Comfortable), new(AppDensity.Compact, Strings.Preferences_Compact)];
    public IReadOnlyList<Choice<AppLanguage>> Languages { get; } =
        [new(AppLanguage.English, Strings.Preferences_English), new(AppLanguage.Spanish, Strings.Preferences_Spanish)];
    public IReadOnlyList<Choice<AppInterfaceFont>> InterfaceFonts { get; } = new Choice<AppInterfaceFont>[]
    {
        new(AppInterfaceFont.GoogleSansFlex, "Google Sans Flex"), new(AppInterfaceFont.SegoeUi, "Segoe UI"),
        new(AppInterfaceFont.SegoeUiVariable, "Segoe UI Variable"),
    }.Where(choice => AppearanceSettings.IsAvailable(choice.Value)).ToArray();
    public IReadOnlyList<Choice<AppCodeFont>> CodeFonts { get; } = new Choice<AppCodeFont>[]
    {
        new(AppCodeFont.JetBrainsMono, "JetBrains Mono"), new(AppCodeFont.CascadiaCode, "Cascadia Code"),
        new(AppCodeFont.CascadiaMono, "Cascadia Mono"), new(AppCodeFont.Consolas, "Consolas"),
    }.Where(choice => AppearanceSettings.IsAvailable(choice.Value)).ToArray();
    public IReadOnlyList<int> CodeFontSizes { get; } = Enumerable.Range(10, 15).ToArray();

    public AppDensity Density
    {
        get => store.Current.Density;
        set { if (value != Density) Save(store.Current with { Density = value }); }
    }
    public AppInterfaceFont InterfaceFont
    {
        get => store.Current.InterfaceFont;
        set { if (value != InterfaceFont) Save(store.Current with { InterfaceFont = value }); }
    }
    public AppCodeFont CodeFont
    {
        get => store.Current.CodeFont;
        set { if (value != CodeFont) Save(store.Current with { CodeFont = value }); }
    }
    public int CodeFontSize
    {
        get => store.Current.CodeFontSize;
        set { if (value != CodeFontSize) Save(store.Current with { CodeFontSize = value }); }
    }
    public bool CodeLigatures
    {
        get => store.Current.CodeLigatures;
        set { if (value != CodeLigatures) Save(store.Current with { CodeLigatures = value }); }
    }
    public AppLanguage Language
    {
        get => store.Current.Language;
        set { if (value != Language) Save(store.Current with { Language = value }); }
    }
    private readonly AppLanguage _startupLanguage = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? AppLanguage.Spanish : AppLanguage.English;
    public bool LanguageRestartRequired => Language != _startupLanguage;

    public bool UseManualTheme => !FollowWindowsTheme;

    public ThemeChoice? Theme
    {
        get => UseManualTheme && !store.Current.UseCustomTheme
            ? ThemeChoice.All.Single(choice => choice.Value == store.Current.Theme) : null;
        set
        {
            if (UseManualTheme && value is not null && value != Theme)
                Save(store.Current with { Theme = value.Value, UseCustomTheme = false });
        }
    }

    public bool CustomActive => UseManualTheme && store.Current.UseCustomTheme;

    internal CustomThemeViewModel CreateEditor() => new(store);

    [RelayCommand]
    private void UseBuiltInTheme() => Save(store.Current with { UseCustomTheme = false });

    private void Save(AppSettings settings) => Refresh(store.TrySave(settings) ? null : Strings.Preferences_SaveError);

    internal void Refresh(string? error = null)
    {
        Error = error;
        OnPropertyChanged(nameof(CustomActive));
        OnPropertyChanged(nameof(FollowWindowsTheme));
        OnPropertyChanged(nameof(UseManualTheme));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(Density));
        OnPropertyChanged(nameof(InterfaceFont));
        OnPropertyChanged(nameof(CodeFont));
        OnPropertyChanged(nameof(CodeFontSize));
        OnPropertyChanged(nameof(CodeLigatures));
        OnPropertyChanged(nameof(Language));
        OnPropertyChanged(nameof(LanguageRestartRequired));
    }
}
