using System.Diagnostics;
using System.Windows;
using Cinder.App.Resources;

namespace Cinder.App.Licensing;

public partial class LicenseWindow : Window
{
    private readonly ILicenseService _service;
    private readonly LicensePageViewModel _page;
    private readonly bool _required;
    private bool _refreshing;

    internal LicenseWindow(ILicenseService service, bool required)
    {
        _service = service;
        _required = required;
        _page = new(service, TimeProvider.System);
        InitializeComponent();
        DataContext = _page;
        if (required) CloseButton.Content = Strings.License_GateExit;
        _service.Changed += OnStandingChanged;
    }

    internal static bool IsLicensed(ILicenseService service) =>
        service.Current.State is LicenseState.Valid or LicenseState.Trial;

    private void OnStandingChanged(object? sender, LicenseStatus status)
    {
        _page.Refresh();
        if (_required && IsLicensed(_service))
            Dispatcher.BeginInvoke(() => { if (IsLoaded) DialogResult = true; });
    }

    private async void OnRetry(object sender, RoutedEventArgs e)
    {
        if (_refreshing || _page.IsActivating) return;
        _refreshing = true;
        Actions.IsEnabled = false;
        try { await _service.RefreshAsync(); _page.Refresh(); }
        finally { _refreshing = false; Actions.IsEnabled = true; }
    }

    private void OnAccount(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(LicensePolicy.AccountUrl) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    protected override void OnClosed(EventArgs e)
    {
        _service.Changed -= OnStandingChanged;
        base.OnClosed(e);
    }
}
