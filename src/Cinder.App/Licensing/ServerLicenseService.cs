using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cinder.App.Resources;
using System.Diagnostics;

namespace Cinder.App.Licensing;

// The license service once the Software Solutions server exists. The server is the authority: it starts
// one trial per machine and signs every standing as a lease that this class verifies offline with the
// embedded public key. license.json keeps what the server last signed:
// { "version": 2, "trialLease": "...", "trialEndedAt": "...", "licenseKey": "EAS-...",
//   "licenseLease": "...", "licenseExpiresAt": "..." }
// Only a verified lease can make the standing Valid or Trial; the unsigned dates only ever say "ended".
// A version 1 file (the local trial date of LocalLicenseService) is ignored: the server decides now.
public sealed class ServerLicenseService : ILicenseService
{
    private const int FormatVersion = 2;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly TimeProvider _clock;
    private readonly string _machineId;
    private readonly byte[] _publicKey;
    private readonly ILicenseApi _api;
    private readonly string _appVersion;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _requests = new(1, 1);

    private string? _trialLease;
    private DateTimeOffset? _trialEndedAt;
    private string? _licenseKey;
    private string? _licenseLease;
    private DateTimeOffset? _licenseExpiresAt;
    private DateTimeOffset? _lastSeenAt;

    public ServerLicenseService(
        string filePath, TimeProvider clock, string machineId, byte[] publicKey, ILicenseApi api, string appVersion)
    {
        _filePath = filePath;
        _clock = clock;
        _machineId = machineId;
        _publicKey = publicKey;
        _api = api;
        _appVersion = appVersion;

        var loaded = Load();
        var now = _clock.GetUtcNow();
        if (_lastSeenAt is null || now > _lastSeenAt.Value)
        {
            _lastSeenAt = now;
            if (loaded)
                Save();
        }
        Current = Evaluate();
    }

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cinder", "license.json");

    public bool EnforcesLicense => true;

    public LicenseStatus Current { get; private set; }

    public event EventHandler<LicenseStatus>? Changed;

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _requests.WaitAsync(cancellationToken);
        try { await RefreshCoreAsync(cancellationToken); }
        finally { _requests.Release(); }
    }

    private async Task RefreshCoreAsync(CancellationToken cancellationToken)
    {
        Update();
        if (_trialLease is not null || _licenseLease is not null) Save();
        if (_licenseKey is { } key)
        {
            try
            {
                Apply(await _api.ActivateAsync(key, _machineId, _appVersion, cancellationToken), key);
            }
            catch (LicenseApiException ex)
            {
                Trace.TraceWarning("Could not renew the license; using the stored lease: {0}", ex.GetType().Name);
            }
        }

        if (_licenseKey is not null || Current.State is LicenseState.Valid or LicenseState.Expired
            || _trialEndedAt is not null)
            return;

        try
        {
            var answer = await _api.StartTrialAsync(_machineId, _appVersion, cancellationToken);
            lock (_gate)
            {
                if (answer.Status == "trial" && LeaseVerifier.Verify(answer.Lease, _publicKey, _machineId) is { IsTrial: true })
                    _trialLease = answer.Lease;
                else if (answer.Status == "trial_ended" && answer.EndsAt is { } ended)
                {
                    _trialEndedAt = ended;
                    _trialLease = null;
                }
                else
                    return;
                Save();
                Update();
            }
        }
        catch (LicenseApiException ex)
        {
            Trace.TraceWarning("Could not start the trial; connect to the internet once to start it: {0}", ex.GetType().Name);
        }
    }

    public async Task<LicenseStatus> ActivateAsync(string licenseKey, CancellationToken cancellationToken = default)
    {
        var key = licenseKey.Trim();
        if (key.Length == 0)
            return new LicenseStatus(LicenseState.Invalid, Detail: Strings.License_EmptyKey);

        await _requests.WaitAsync(cancellationToken);
        try
        {
            return Apply(await _api.ActivateAsync(key, _machineId, _appVersion, cancellationToken), key);
        }
        catch (LicenseApiException ex)
        {
            Trace.TraceWarning("License activation failed: {0}", ex.GetType().Name);
            return new LicenseStatus(ex.State, Detail: ex.State == LicenseState.NetworkError ? null : Strings.License_ServerUnavailable);
        }
        finally { _requests.Release(); }
    }

    // Turns the server's answer into the standing (valid, expired) or an answer to this attempt only.
    private LicenseStatus Apply(ActivationAnswer answer, string key)
    {
        lock (_gate)
        {
            switch (answer.Status)
            {
                case "valid":
                    if (LeaseVerifier.Verify(answer.Lease, _publicKey, _machineId) is not { IsTrial: false } lease)
                        return new LicenseStatus(LicenseState.Invalid, Detail: Strings.License_VerifyFailed);
                    _licenseKey = key;
                    _licenseLease = answer.Lease;
                    _licenseExpiresAt = lease.LicenseExpiresAt;
                    break;
                case "expired" when answer.ExpiresAt is { } expiresAt:
                    _licenseKey = key;
                    _licenseLease = null;
                    _licenseExpiresAt = expiresAt;
                    break;
                case "revoked" or "invalid" or "seat_limit":
                    // A stored license that the server no longer accepts stops counting; a mistyped key changes nothing.
                    if (_licenseKey == key)
                        ClearLicense();
                    var detail = answer.Status == "seat_limit" ? Strings.License_SeatLimitDetail : null;
                    Save();
                    Update();
                    return new LicenseStatus(LicenseState.Invalid, Detail: detail);
                default:
                    return new LicenseStatus(LicenseState.BackendUnavailable, Detail: Strings.License_ServerUnavailable);
            }

            Save();
            Update();
            return Current;
        }
    }

    private void ClearLicense()
    {
        _licenseKey = null;
        _licenseLease = null;
        _licenseExpiresAt = null;
    }

    internal void Update()
    {
        var next = Evaluate();
        if (next == Current)
            return;
        Current = next;
        Changed?.Invoke(this, next);
    }

    // The standing from what is stored, with the lease dates compared against the clock (UTC).
    private LicenseStatus Evaluate()
    {
        var now = _clock.GetUtcNow();
        if (_lastSeenAt is { } lastSeen && now < lastSeen - TimeSpan.FromDays(1))
            return new LicenseStatus(LicenseState.Unverified, Detail: Strings.License_UnverifiedReminder);

        if (LeaseVerifier.Verify(_licenseLease, _publicKey, _machineId) is { IsTrial: false } license)
        {
            if (now >= license.LicenseExpiresAt)
                return new LicenseStatus(LicenseState.Expired, license.Holder, LocalDate(license.LicenseExpiresAt));
            if (now >= license.IssuedAt - TimeSpan.FromMinutes(5) && now < license.LeaseExpiresAt)
                return new LicenseStatus(LicenseState.Valid, license.Holder, LocalDate(license.LicenseExpiresAt));
            // The lease ran out while offline: the license may still be good, but only the server can say.
            return new LicenseStatus(LicenseState.Unverified, license.Holder, LocalDate(license.LicenseExpiresAt), Strings.License_UnverifiedReminder);
        }

        if (_licenseKey is not null && _licenseExpiresAt is { } expiresAt && now >= expiresAt)
            return new LicenseStatus(LicenseState.Expired, ExpiresOn: LocalDate(expiresAt));

        if (LeaseVerifier.Verify(_trialLease, _publicKey, _machineId) is { IsTrial: true } trial)
            return new LicenseStatus(now >= trial.IssuedAt - TimeSpan.FromMinutes(5) && now < trial.LeaseExpiresAt ? LicenseState.Trial : LicenseState.TrialEnded, TrialEndsOn: LocalDate(trial.LeaseExpiresAt));

        if (_trialEndedAt is { } ended)
            return new LicenseStatus(LicenseState.TrialEnded, TrialEndsOn: LocalDate(ended));

        return new LicenseStatus(LicenseState.Unverified, Detail: Strings.License_UnverifiedReminder);
    }

    private DateOnly LocalDate(DateTimeOffset moment) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, _clock.LocalTimeZone).DateTime);

    private bool Load()
    {
        if (!File.Exists(_filePath))
            return false;

        try
        {
            if (new FileInfo(_filePath).Length > 256 * 1024) return false;
            if (JsonNode.Parse(File.ReadAllText(_filePath)) is not JsonObject root || root["version"]?.GetValue<int>() != FormatVersion)
                return false;
            _trialLease = Text(root, "trialLease");
            _trialEndedAt = Date(root, "trialEndedAt");
            _licenseKey = Text(root, "licenseKey");
            _licenseLease = Text(root, "licenseLease");
            _licenseExpiresAt = Date(root, "licenseExpiresAt");
            _lastSeenAt = Date(root, "lastSeenAt");
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or IOException or UnauthorizedAccessException)
        {
            // Nothing stored counts; the next check-in asks the server again.
            _trialLease = null;
            _trialEndedAt = null;
            _licenseKey = null;
            _licenseLease = null;
            _licenseExpiresAt = null;
            _lastSeenAt = null;
            Trace.TraceWarning("License file is damaged; ignoring it: {0}", ex.GetType().Name);
            return false;
        }
    }

    private void Save()
    {
        try
        {
            var now = _clock.GetUtcNow();
            if (_lastSeenAt is null || now > _lastSeenAt.Value)
                _lastSeenAt = now;
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            var root = new JsonObject { ["version"] = FormatVersion };
            Put(root, "trialLease", _trialLease);
            Put(root, "trialEndedAt", _trialEndedAt?.ToString("o", CultureInfo.InvariantCulture));
            Put(root, "licenseKey", _licenseKey);
            Put(root, "licenseLease", _licenseLease);
            Put(root, "licenseExpiresAt", _licenseExpiresAt?.ToString("o", CultureInfo.InvariantCulture));
            Put(root, "lastSeenAt", _lastSeenAt?.ToString("o", CultureInfo.InvariantCulture));
            var temporary = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, root.ToJsonString(JsonOptions));
                File.Move(temporary, _filePath, overwrite: true);
            }
            finally { File.Delete(temporary); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The standing holds for this session; the next check-in saves it again.
            Trace.TraceWarning("Could not save the license file: {0}", ex.GetType().Name);
        }
    }

    private static void Put(JsonObject root, string name, string? value)
    {
        if (value is not null)
            root[name] = value;
    }

    private static string? Text(JsonObject root, string name) => root[name]?.GetValue<string>();

    private static DateTimeOffset? Date(JsonObject root, string name) =>
        Text(root, name) is { } text ? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) : null;
}
