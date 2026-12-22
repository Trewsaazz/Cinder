using System.Security;
using System.Windows.Threading;
using Cinder.App.Features.Preferences;
using Microsoft.Win32;

namespace Cinder.App.Theming;

// Windows publishes a preference change when its app light/dark mode changes. The notification
// can arrive on another thread, so palette changes are dispatched to the application's UI thread.
internal sealed class WindowsThemeMonitor : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Func<AppSettings> _settings;
    private readonly IThemeService _themes;
    private readonly Func<bool> _readLightMode;
    private volatile bool _disposed;

    public WindowsThemeMonitor(Dispatcher dispatcher, Func<AppSettings> settings, IThemeService themes,
        Func<bool>? readLightMode = null)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _themes = themes;
        _readLightMode = readLightMode ?? ReadLightMode;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    internal static bool ReadLightMode()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is not int value || value != 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or System.IO.IOException)
        {
            return true;
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (!_disposed && !_dispatcher.HasShutdownStarted)
            _dispatcher.BeginInvoke(DispatcherPriority.Background, Refresh);
    }

    internal void Refresh()
    {
        if (!_disposed && _settings() is { FollowWindowsTheme: true } settings)
            settings.Apply(_themes, _readLightMode);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }
}
