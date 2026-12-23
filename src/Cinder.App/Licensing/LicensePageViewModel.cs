using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cinder.App.Licensing;
using Cinder.App.Resources;

namespace Cinder.App.Licensing;

// Preferences › License: where the user stands, and a place to enter a key before the trial ends.
// shortcut: the standing line is read when the window opens and after an activation; it does not
// follow a background check-in that finishes while the window is open (close and reopen it).
public sealed partial class LicensePageViewModel(ILicenseService license, TimeProvider clock) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial LicenseStatus Standing { get; private set; } = license.Current;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ActivateCommand))]
    public partial string LicenseKey { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ActivateCommand))]
    public partial bool IsActivating { get; private set; }

    [ObservableProperty]
    public partial string? Detail { get; private set; }

    public string Summary
    {
        get
        {
            var holder = Standing.Holder ?? string.Empty;
            var daysLeft = Standing.TrialEndsOn is { } ends ? Math.Max(0, ends.DayNumber - Today.DayNumber) : 0;
            return Standing.State switch
            {
                LicenseState.Valid when Standing.ExpiresOn is { } expiry =>
                    Format(Strings.License_ValidWithExpiry, holder, expiry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                LicenseState.Valid => Format(Strings.License_ValidSummary, holder),
                LicenseState.Trial when daysLeft <= 1 => Strings.License_TrialLastDaySummary,
                LicenseState.Trial when daysLeft > 1 => Format(Strings.License_TrialSummary, daysLeft),
                LicenseState.Unverified => Strings.License_UnverifiedSummary,
                LicenseState.Expired => Strings.License_ExpiredSummary,
                _ => Strings.License_TrialEndedSummary,
            };
        }
    }

    // Reads the standing again, for a window that stays open while a check-in finishes.
    public void Refresh() => Standing = license.Current;

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    private bool CanActivate() => !IsActivating && !string.IsNullOrWhiteSpace(LicenseKey);

    [RelayCommand(CanExecute = nameof(CanActivate))]
    private async Task ActivateAsync()
    {
        IsActivating = true;
        Detail = Strings.License_Activating;
        try
        {
            var result = await license.ActivateAsync(LicenseKey);
            Standing = license.Current;
            Detail = DetailFor(result);
            if (result.State == LicenseState.Valid)
                LicenseKey = string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Detail = ex.Message;
        }
        finally
        {
            IsActivating = false;
        }
    }

    // What the server (or the service) said, in words for this attempt.
    private static string DetailFor(LicenseStatus result) => result switch
    {
        { Detail: { Length: > 0 } detail } => detail,
        { State: LicenseState.Valid } => Format(Strings.License_ValidSummary, result.Holder ?? string.Empty),
        { State: LicenseState.Expired, ExpiresOn: { } expiry } =>
            Format(Strings.License_ExpiredDetail, expiry.ToString("D", CultureInfo.CurrentCulture)),
        { State: LicenseState.Invalid } => Strings.License_InvalidDetail,
        { State: LicenseState.NetworkError } => Strings.License_NetworkDetail,
        _ => Strings.License_ServerUnavailable,
    };

    private static string Format(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);
}
