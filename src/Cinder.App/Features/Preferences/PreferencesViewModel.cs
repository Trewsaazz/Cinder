using Cinder.App.Resources;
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
    }
}
