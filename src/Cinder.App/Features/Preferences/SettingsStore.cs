using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cinder.App.Theming;
using Cinder.DesignTokens;

namespace Cinder.App.Features.Preferences;

internal sealed record AppSettings(AppTheme Theme = ThemeService.Default, bool FollowWindowsTheme = false,
    bool UseCustomTheme = false, CustomThemeColors? CustomTheme = null)
{
    internal void Apply(IThemeService themes, Func<bool> isWindowsLight)
    {
        if (FollowWindowsTheme)
            themes.Apply(isWindowsLight() ? AppTheme.Ignition : AppTheme.Forge);
        else
            themes.Apply(Theme, UseCustomTheme ? CustomTheme : null);
    }
}

internal sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter<AppTheme>(allowIntegerValues: false) },
        WriteIndented = true,
    };

    public SettingsStore() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cinder", "settings.json")) { }

    public AppSettings Current { get; private set; } = Load(path);
    public event EventHandler? Changed;

    private static AppSettings Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 256 * 1024) return new();
            var settings = JsonSerializer.Deserialize<AppSettings>(stream, Options) ?? new();
            if (!Enum.IsDefined(settings.Theme)) settings = settings with { Theme = ThemeService.Default };
            if (settings.CustomTheme?.Derive() is not { } palette || ContrastRules.Check("Custom", palette).Any())
                return settings with { UseCustomTheme = false, CustomTheme = null };
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public bool TrySave(AppSettings settings)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temporary); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return false;
        }
        Current = settings;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
