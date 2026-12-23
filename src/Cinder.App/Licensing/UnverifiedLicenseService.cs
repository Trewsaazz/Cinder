namespace Cinder.App.Licensing;

// A locked, non-bypassable standing used when this installation cannot be identified (for example,
// when Windows MachineGuid is missing).
public sealed class UnverifiedLicenseService(string detail) : ILicenseService
{
    public LicenseStatus Current { get; } = new(LicenseState.Unverified, Detail: detail);

    public bool EnforcesLicense => true;

    public event EventHandler<LicenseStatus>? Changed
    {
        add { }
        remove { }
    }

    public Task<LicenseStatus> ActivateAsync(string licenseKey, CancellationToken cancellationToken = default) =>
        Task.FromResult(Current);
}
