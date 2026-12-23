using System.Windows;
using System.Net.Http;
using System.Windows.Threading;
using Cinder.App.Licensing;
using Cinder.App.Features.Preferences;
using Cinder.App.Interop;
using Cinder.App.Resources;
using Cinder.App.Theming;

namespace Cinder.App;

public partial class App : Application
{
    private WindowsThemeMonitor? _monitor;
    private readonly HttpClient _licenseHttp = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly CancellationTokenSource _licenseLifetime = new();
    private DispatcherTimer? _licenseTimer;
    internal ILicenseService? License { get; private set; }
    private bool _licenseDialogOpen;
    private DateTimeOffset _lastCheck;
    internal SettingsStore Settings { get; } = new();
    internal IThemeService Themes { get; private set; } = null!;

    protected override void OnExit(ExitEventArgs e)
    {
        _monitor?.Dispose();
        _licenseTimer?.Stop();
        _licenseLifetime.Cancel();
        _licenseHttp.Dispose();
        _licenseLifetime.Dispose();
        base.OnExit(e);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppLocalization.Apply(Settings.Current.Language);

        // A stale or wrong cinder_core.dll would fail later in a confusing way; refuse to start instead.
        if (NativeCore.AbiVersion() != NativeCore.ExpectedAbiVersion)
        {
            MessageBox.Show(string.Format(Strings.Log_AbiMismatch, NativeCore.AbiVersion(), NativeCore.ExpectedAbiVersion),
                Strings.App_Name, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        Themes = new ThemeService(Resources);
        var applied = Settings.Current;
        AppearanceSettings.Apply(applied, null, Themes, Resources);
        Settings.Changed += (_, _) =>
        {
            var current = Settings.Current;
            AppearanceSettings.Apply(current, applied, Themes, Resources);
            applied = current;
        };
        _monitor = new WindowsThemeMonitor(Dispatcher, () => Settings.Current, Themes);
        if (ThemeService.Parse(Environment.GetEnvironmentVariable(ThemeService.PreviewVariable)) is { } preview)
            Themes.Apply(preview);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        License = CreateLicenseService();
        if (License is { } license)
        {
            await license.RefreshAsync(_licenseLifetime.Token);
            _lastCheck = DateTimeOffset.UtcNow;
            if (!LicenseWindow.IsLicensed(license) && !ShowLicenseDialog(required: true))
            {
                Shutdown();
                return;
            }
            _licenseTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _licenseTimer.Tick += OnLicenseTick;
            _licenseTimer.Start();
        }

        var window = new MainWindow();
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();
        if (e.Args.Length > 0)
            await window.OpenPathsAsync(e.Args);
    }

    private ILicenseService? CreateLicenseService()
    {
#if CINDER_LICENSED_RELEASE
        try
        {
            return new ServerLicenseService(ServerLicenseService.DefaultPath, TimeProvider.System,
                MachineIdentity.Compute(), Convert.FromBase64String(LicensePolicy.PublicKey),
                new HttpLicenseApi(_licenseHttp, new Uri(LicensePolicy.ServerUrl)),
                typeof(App).Assembly.GetName().Version!.ToString());
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return new UnverifiedLicenseService(Strings.License_MachineIdMissing);
        }
#else
        return null;
#endif
    }

    internal bool ShowLicenseDialog(bool required = false)
    {
        if (License is null)
        {
            MessageBox.Show(Strings.License_Development, Strings.License_SectionTitle);
            return true;
        }
        _licenseDialogOpen = true;
        try
        {
            var dialog = new LicenseWindow(License, required);
            if (MainWindow is { IsVisible: true } owner) dialog.Owner = owner;
            return dialog.ShowDialog() == true || LicenseWindow.IsLicensed(License);
        }
        finally { _licenseDialogOpen = false; }
    }

    private async void OnLicenseTick(object? sender, EventArgs e)
    {
        if (_licenseDialogOpen || License is not ServerLicenseService service) return;
        _licenseTimer!.Stop();
        try
        {
            service.Update();
            if (DateTimeOffset.UtcNow - _lastCheck >= TimeSpan.FromHours(1) || !LicenseWindow.IsLicensed(service))
            {
                await service.RefreshAsync(_licenseLifetime.Token);
                _lastCheck = DateTimeOffset.UtcNow;
            }
            if (!LicenseWindow.IsLicensed(service) && !ShowLicenseDialog(required: true))
                Shutdown();
        }
        catch (OperationCanceledException) { }
        finally { if (!Dispatcher.HasShutdownStarted) _licenseTimer.Start(); }
    }
}
