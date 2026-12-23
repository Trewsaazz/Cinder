using System.IO;
using System.Text.Json.Nodes;
using Cinder.App.Licensing;
using Cinder.App.Resources;

namespace Cinder.App.Tests.Licensing;

// The server-backed standing: one trial per machine from the server, a signed lease for a license,
// everything verified offline, and the first launch needs the internet.
public sealed class ServerLicenseServiceTests : IDisposable
{
    private const string Machine = "machine-0123456789";
    private static readonly DateTimeOffset Start = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cinder-tests-" + Guid.NewGuid().ToString("N"));
    private readonly TestSigner _server = new();
    private readonly MovableClock _clock = new(Start);
    private readonly FakeLicenseApi _api = new();

    private string File_ => Path.Combine(_directory, "license.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private ServerLicenseService Service(FakeLicenseApi? api = null, string machine = Machine) =>
        new(File_, _clock, machine, _server.PublicKey, api ?? _api, "0.9.0");

    private string TrialLease(int days = 14) => _server.Lease("trial", Machine, Start.AddDays(days), Start.AddDays(days));

    private string LicenseLease(int leaseDays = 30, int licenseDays = 365, string machine = Machine) =>
        _server.Lease("commercial", machine, Start.AddDays(licenseDays), Start.AddDays(Math.Min(leaseDays, licenseDays)));

    private void ServerStartsTrials() => _api.OnTrial = () => new TrialAnswer("trial", TrialLease(), Start.AddDays(14));

    private void ServerAcceptsKeys() =>
        _api.OnActivate = _ => new ActivationAnswer("valid", LicenseLease(), Start.AddDays(365));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // ---- the trial ------------------------------------------------------------

    [Fact]
    public void NothingStored_IsUnverified_UntilTheServerIsAsked()
    {
        var service = Service();

        Assert.Equal(LicenseState.Unverified, service.Current.State);
    }

    [Fact]
    public async Task FirstLaunchOnline_StartsTheTrialOnTheServer_AndKeepsItOffline()
    {
        ServerStartsTrials();
        var service = Service();
        var raised = new List<LicenseStatus>();
        service.Changed += (_, status) => raised.Add(status);

        await service.RefreshAsync(Token);

        Assert.Equal(LicenseState.Trial, service.Current.State);
        Assert.Equal(new DateOnly(2026, 12, 31), service.Current.TrialEndsOn);
        Assert.Single(raised);
        Assert.Equal(2, JsonNode.Parse(File.ReadAllText(File_))!["version"]!.GetValue<int>());

        // A later start without a connection still has the signed trial.
        var offline = Service(new FakeLicenseApi());
        await offline.RefreshAsync(Token);
        Assert.Equal(LicenseState.Trial, offline.Current.State);
    }

    [Fact]
    public async Task FirstLaunchOffline_NeedsTheInternet_ToStartTheTrial()
    {
        var service = Service();

        await service.RefreshAsync(Token);

        Assert.Equal(LicenseState.Unverified, service.Current.State);
        Assert.Equal(1, _api.TrialCalls);
    }

    [Fact]
    public async Task ASignedTrial_ChecksInWithServerOnRefresh()
    {
        ServerStartsTrials();
        await Service().RefreshAsync(Token);

        await Service().RefreshAsync(Token);
        Assert.Equal(2, _api.TrialCalls);

        _api.OnTrial = () => new TrialAnswer("trial_ended", null, Start.AddDays(14));
        var service = Service();
        await service.RefreshAsync(Token);
        Assert.Equal(LicenseState.TrialEnded, service.Current.State);
        Assert.Equal(3, _api.TrialCalls);

        await Service().RefreshAsync(Token);
        Assert.Equal(3, _api.TrialCalls);
    }

    [Fact]
    public async Task ClockRolledBack_MoreThanADayBeforeLastSeen_IsUnverified_AndAsksServer()
    {
        ServerStartsTrials();
        await Service().RefreshAsync(Token);
        Assert.Equal(1, _api.TrialCalls);

        // Ten days later: advances lastSeenAt in license.json.
        _clock.Now = Start.AddDays(10);
        Assert.Equal(LicenseState.Trial, Service(new FakeLicenseApi()).Current.State);

        // Roll the clock back to Start (10 days before lastSeenAt).
        _clock.Now = Start;
        var service = Service();
        Assert.Equal(LicenseState.Unverified, service.Current.State);
        Assert.True(!LicenseWindow.IsLicensed(service));

        await service.RefreshAsync(Token);
        Assert.Equal(2, _api.TrialCalls);
    }

    [Fact]
    public async Task Trial_EndsWhenItsLeaseRunsOut_EvenOffline()
    {
        ServerStartsTrials();
        await Service().RefreshAsync(Token);

        _clock.Now = Start.AddDays(13);
        Assert.Equal(LicenseState.Trial, Service(new FakeLicenseApi()).Current.State);
        _clock.Now = Start.AddDays(14);
        Assert.Equal(LicenseState.TrialEnded, Service(new FakeLicenseApi()).Current.State);
    }

    [Fact]
    public async Task ReinstallingAfterTheTrial_IsTold_ItEnded_AndRemembersIt()
    {
        _clock.Now = Start.AddDays(20);
        _api.OnTrial = () => new TrialAnswer("trial_ended", null, Start.AddDays(14));
        var service = Service();

        await service.RefreshAsync(Token);

        Assert.Equal(LicenseState.TrialEnded, service.Current.State);
        Assert.Equal(new DateOnly(2026, 12, 31), service.Current.TrialEndsOn);
        Assert.Equal(LicenseState.TrialEnded, Service(new FakeLicenseApi()).Current.State);
    }

    [Fact]
    public async Task ATrialAnswerWithAForgedLease_IsIgnored()
    {
        _api.OnTrial = () => new TrialAnswer("trial", new TestSigner(9).Lease("trial", Machine, Start.AddDays(14), Start.AddDays(14)), Start.AddDays(14));
        var service = Service();

        await service.RefreshAsync(Token);

        Assert.Equal(LicenseState.Unverified, service.Current.State);
    }

    // ---- a license ------------------------------------------------------------

    [Fact]
    public async Task Activate_ValidKey_BecomesTheStanding_AndWorksOffline()
    {
        ServerAcceptsKeys();
        var service = Service();
        var raised = new List<LicenseStatus>();
        service.Changed += (_, status) => raised.Add(status);

        var result = await service.ActivateAsync("  EAS-AAAAA-AAAAA-AAAAA-AAAAA-AAAAA ", Token);

        Assert.Equal(LicenseState.Valid, result.State);
        Assert.Equal("Ana Test", result.Holder);
        Assert.Equal(new DateOnly(2027, 12, 17), result.ExpiresOn);
        Assert.Same(result, service.Current);
        Assert.Single(raised);

        var offline = Service(new FakeLicenseApi());
        Assert.Equal(LicenseState.Valid, offline.Current.State);
        Assert.Equal("Ana Test", offline.Current.Holder);
    }

    [Fact]
    public async Task Activate_ExpiredKey_BecomesTheStanding()
    {
        _api.OnActivate = _ => new ActivationAnswer("expired", null, Start.AddDays(-3));

        var service = Service();
        var result = await service.ActivateAsync("EAS-AAAAA", Token);

        Assert.Equal(LicenseState.Expired, result.State);
        Assert.Equal(new DateOnly(2026, 12, 14), service.Current.ExpiresOn);
        Assert.Equal(LicenseState.Expired, Service(new FakeLicenseApi()).Current.State);
    }

    [Theory]
    [InlineData("invalid", null)]
    [InlineData("revoked", null)]
    [InlineData("seat_limit", "License_SeatLimitDetail")]
    public async Task Activate_RefusedKey_AnswersThisAttemptOnly(string status, string? detailKey)
    {
        ServerStartsTrials();
        var service = Service();
        await service.RefreshAsync(Token);
        var before = service.Current;
        _api.OnActivate = _ => new ActivationAnswer(status, null, null);

        var result = await service.ActivateAsync("EAS-AAAAA", Token);

        Assert.Equal(LicenseState.Invalid, result.State);
        Assert.Equal(detailKey is null ? null : Strings.ResourceManager.GetString(detailKey), result.Detail);
        Assert.Same(before, service.Current);
    }

    [Fact]
    public async Task Activate_WithoutAConnection_IsANetworkError_AndLeavesTheStanding()
    {
        ServerStartsTrials();
        var service = Service();
        await service.RefreshAsync(Token);
        var before = service.Current;

        var result = await service.ActivateAsync("EAS-AAAAA", Token);

        Assert.Equal(LicenseState.NetworkError, result.State);
        Assert.Same(before, service.Current);
    }

    [Fact]
    public async Task Activate_ServerError_IsBackendUnavailable()
    {
        _api.OnActivate = _ => throw new LicenseApiException(LicenseState.BackendUnavailable, "503");

        var result = await Service().ActivateAsync("EAS-AAAAA", Token);

        Assert.Equal(LicenseState.BackendUnavailable, result.State);
        Assert.Equal(Strings.License_ServerUnavailable, result.Detail);
    }

    [Fact]
    public async Task Activate_EmptyKey_IsInvalid_WithoutAskingTheServer()
    {
        var result = await Service().ActivateAsync("   ", Token);

        Assert.Equal(LicenseState.Invalid, result.State);
        Assert.Equal(Strings.License_EmptyKey, result.Detail);
        Assert.Equal(0, _api.ActivateCalls);
    }

    [Fact]
    public async Task Activate_LeaseForAnotherMachine_FailsVerification()
    {
        _api.OnActivate = _ => new ActivationAnswer("valid", LicenseLease(machine: "someone-elses-pc"), Start.AddDays(365));
        var service = Service();

        var result = await service.ActivateAsync("EAS-AAAAA", Token);

        Assert.Equal(LicenseState.Invalid, result.State);
        Assert.Equal(Strings.License_VerifyFailed, result.Detail);
        Assert.Equal(LicenseState.Unverified, service.Current.State);
    }

    [Fact]
    public async Task ATrialLease_CannotBePassedOffAsALicense()
    {
        _api.OnActivate = _ => new ActivationAnswer("valid", TrialLease(), Start.AddDays(14));

        var result = await Service().ActivateAsync("EAS-AAAAA", Token);

        Assert.Equal(LicenseState.Invalid, result.State);
    }

    [Fact]
    public async Task AFireStudioLeaseCannotActivateCinder()
    {
        _api.OnActivate = _ => new ActivationAnswer("valid",
            _server.Lease("commercial", Machine, Start.AddDays(365), Start.AddDays(30), product: "firestudio"),
            Start.AddDays(365));
        var result = await Service().ActivateAsync("EAS-AAAAA", Token);
        Assert.Equal(LicenseState.Invalid, result.State);
    }

    // ---- check-ins and offline limits ------------------------------------------

    [Fact]
    public async Task LeaseRunsOutOffline_NeedsTheServer_ThenRenews()
    {
        ServerAcceptsKeys();
        await Service().ActivateAsync("EAS-AAAAA", Token);

        _clock.Now = Start.AddDays(31);
        var service = Service(new FakeLicenseApi());
        Assert.Equal(LicenseState.Unverified, service.Current.State);

        // Back online: the check-in brings a fresh lease.
        var renewed = new FakeLicenseApi
        {
            OnActivate = _ => new ActivationAnswer("valid", _server.Lease("commercial", Machine, Start.AddDays(365), Start.AddDays(61)), Start.AddDays(365)),
        };
        service = Service(renewed);
        await service.RefreshAsync(Token);
        Assert.Equal(LicenseState.Valid, service.Current.State);
    }

    [Fact]
    public async Task LicenseThatRanOut_IsExpired()
    {
        ServerAcceptsKeys();
        await Service().ActivateAsync("EAS-AAAAA", Token);

        _clock.Now = Start.AddDays(366);

        Assert.Equal(LicenseState.Expired, Service(new FakeLicenseApi()).Current.State);
    }

    [Fact]
    public async Task CheckIn_WithoutAConnection_KeepsTheStoredLease()
    {
        ServerAcceptsKeys();
        await Service().ActivateAsync("EAS-AAAAA", Token);
        var service = Service(new FakeLicenseApi());

        await service.RefreshAsync(Token);

        Assert.Equal(LicenseState.Valid, service.Current.State);
    }

    [Fact]
    public async Task CheckIn_RevokedLicense_FallsBackToTheTrial()
    {
        ServerStartsTrials();
        await Service().RefreshAsync(Token);
        ServerAcceptsKeys();
        var service = Service();
        await service.ActivateAsync("EAS-AAAAA", Token);
        Assert.Equal(LicenseState.Valid, service.Current.State);

        _api.OnActivate = _ => new ActivationAnswer("revoked", null, null);
        await service.RefreshAsync(Token);

        Assert.Equal(LicenseState.Trial, service.Current.State);
        Assert.Null(JsonNode.Parse(File.ReadAllText(File_))!["licenseKey"]);
    }

    // ---- what is stored ------------------------------------------------------

    [Fact]
    public async Task StandingCopiedFromAnotherPC_DoesNotCount()
    {
        ServerAcceptsKeys();
        await Service().ActivateAsync("EAS-AAAAA", Token);

        Assert.Equal(LicenseState.Unverified, Service(new FakeLicenseApi(), machine: "another-pc-0123456").Current.State);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "version": 1, "trialStartedOn": "2026-12-01" }""")]   // the old local trial: the server decides now
    [InlineData("""{ "version": 2, "trialLease": "garbage", "licenseLease": 42 }""")]
    public void DamagedOrOldFile_StoresNothing(string content)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(File_, content);

        Assert.Equal(LicenseState.Unverified, Service().Current.State);
    }

    [Fact]
    public async Task EditedExpiryDate_CannotExtendALicense()
    {
        ServerAcceptsKeys();
        await Service().ActivateAsync("EAS-AAAAA", Token);
        var file = JsonNode.Parse(File.ReadAllText(File_))!.AsObject();
        file["licenseExpiresAt"] = "2099-01-01T00:00:00+00:00";
        File.WriteAllText(File_, file.ToJsonString());

        _clock.Now = Start.AddDays(31);

        Assert.Equal(LicenseState.Unverified, Service(new FakeLicenseApi()).Current.State);
    }
}
