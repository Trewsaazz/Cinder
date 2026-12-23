namespace Cinder.App.Licensing;

public static class LicensePolicy
{
    public const int TrialDays = 14;
    public const string ServerUrl = "https://www.easystems.pro";
    public const string PublicKey = "rt/bDgoovw/IT9GQfetlAZJpJ/Q00kG6Wzb6oDwFCt0=";
    public const string AccountUrl = "https://www.easystems.pro/software/cinder";
}

public enum LicenseState
{
    // Where the user stands (ILicenseService.Current).
    Trial,
    TrialEnded,
    Valid,
    Expired,

    // Answers to an activation attempt that leave the standing as it was.
    Invalid,
    NetworkError,
    BackendUnavailable,

    // Where the user stands (ILicenseService.Current) when there is no valid signed lease yet:
    // the first launch without a connection, or a lease that ran out while offline.
    Unverified,
}

public sealed record LicenseStatus(
    LicenseState State,
    string? Holder = null,
    DateOnly? ExpiresOn = null,
    string? Detail = null,
    // The first day the trial no longer covers (Trial and TrialEnded).
    DateOnly? TrialEndsOn = null);

// The boundary between the UI and the licensing backend, so the welcome page does not depend on
// its transport, storage or verification.
public interface ILicenseService
{
    // The standing: Trial or TrialEnded (with TrialEndsOn), Valid or Expired.
    LicenseStatus Current { get; }

    // Raised when Current changes.
    event EventHandler<LicenseStatus>? Changed;

    // Whether an ended trial or license locks the app (LicenseLock). Only the server-backed service says yes.
    bool EnforcesLicense => false;

    // Tries a key. A Valid or Expired answer becomes the standing; Invalid, NetworkError and
    // BackendUnavailable answer this attempt only.
    Task<LicenseStatus> ActivateAsync(string licenseKey, CancellationToken cancellationToken = default);

    // Checks in with the server at startup: starts the trial on the first launch, and renews or
    // revokes the stored license. A network failure keeps the standing as it was.
    Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
