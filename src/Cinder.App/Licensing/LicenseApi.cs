using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cinder.App.Licensing;

// The licensing server failed: NetworkError (cannot be reached) or BackendUnavailable (it answered
// with an error, rate limit or something unreadable).
public sealed class LicenseApiException(LicenseState state, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public LicenseState State { get; } = state;
}

// Answer of POST /api/v1/trials: Status is "trial" (with a Lease) or "trial_ended".
public sealed record TrialAnswer(string Status, string? Lease, DateTimeOffset? EndsAt);

// Answer of POST /api/v1/licenses/activate: Status is valid, expired, revoked, invalid or seat_limit.
public sealed record ActivationAnswer(string Status, string? Lease, DateTimeOffset? ExpiresAt);

public interface ILicenseApi
{
    Task<TrialAnswer> StartTrialAsync(string machineId, string appVersion, CancellationToken cancellationToken);

    Task<ActivationAnswer> ActivateAsync(string key, string machineId, string appVersion, CancellationToken cancellationToken);
}

public sealed class HttpLicenseApi(HttpClient http, Uri baseAddress) : ILicenseApi
{
    public async Task<TrialAnswer> StartTrialAsync(string machineId, string appVersion, CancellationToken cancellationToken)
    {
        var json = await PostAsync("api/v1/trials", new { product = "cinder", machineId, appVersion }, cancellationToken);
        return new TrialAnswer(Text(json, "status"), Text(json, "lease"), Date(json, "endsAt"));
    }

    public async Task<ActivationAnswer> ActivateAsync(string key, string machineId, string appVersion, CancellationToken cancellationToken)
    {
        var json = await PostAsync("api/v1/licenses/activate", new { product = "cinder", key, machineId, appVersion }, cancellationToken);
        var license = json["license"] as JsonObject;
        return new ActivationAnswer(Text(json, "status"), Text(json, "lease"), Date(license, "expiresAt"));
    }

    private async Task<JsonObject> PostAsync(string path, object body, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(new Uri(baseAddress, path), body, cancellationToken);
            if (path == "api/v1/licenses/activate" && response.StatusCode == System.Net.HttpStatusCode.UnprocessableEntity)
                return new JsonObject { ["status"] = "invalid" };
            if (!response.IsSuccessStatusCode)
                throw new LicenseApiException(LicenseState.BackendUnavailable, $"The licensing server answered {(int)response.StatusCode}.");
            return await response.Content.ReadFromJsonAsync<JsonObject>(cancellationToken)
                ?? throw new LicenseApiException(LicenseState.BackendUnavailable, "The licensing server sent an empty answer.");
        }
        catch (HttpRequestException ex)
        {
            throw new LicenseApiException(LicenseState.NetworkError, ex.Message, ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new LicenseApiException(LicenseState.NetworkError, "The licensing server did not answer in time.", ex);
        }
        catch (JsonException ex)
        {
            throw new LicenseApiException(LicenseState.BackendUnavailable, "The licensing server sent an unreadable answer.", ex);
        }
    }

    private static string Text(JsonObject? json, string name) =>
        json?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;

    private static DateTimeOffset? Date(JsonObject? json, string name) =>
        DateTimeOffset.TryParse(Text(json, name), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var date) ? date : null;
}
