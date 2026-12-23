using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cinder.App.Licensing;

// What the server signed for this machine: a license ("commercial" / "noncommercial") or the trial ("trial").
public sealed record LicenseLease(
    string Tier,
    string? Holder,
    string? Organization,
    string MachineId,
    DateTimeOffset IssuedAt,
    DateTimeOffset LicenseExpiresAt,
    DateTimeOffset LeaseExpiresAt)
{
    public bool IsTrial => Tier == "trial";
}

// Lease token: "<payload>.<signature>", both unpadded base64url; the signature is Ed25519 over the
// ASCII bytes of <payload>, which is UTF-8 JSON (server/README.md in the website repo, section 8).
public static class LeaseVerifier
{
    // Null when the token is not signed by the server's key, is damaged, or was issued to another machine.
    // The caller compares the dates with its clock.
    public static LicenseLease? Verify(string? token, byte[] publicKey, string machineId)
    {
        if (Ed25519Token.Verify(token, publicKey) is not { } payload)
            return null;

        try
        {
            if (payload["tier"]?.GetValue<string>() is not ("trial" or "commercial" or "noncommercial")
                || payload["product"]?.GetValue<string>() != "cinder"
                || payload["v"]?.GetValue<int>() != 1
                || payload["machineId"]?.GetValue<string>() != machineId)
                return null;

            var tier = payload["tier"]!.GetValue<string>();
            var issued = Date(payload["issuedAt"]);
            var expires = Date(payload["licenseExpiresAt"]);
            var leaseEnd = Date(payload["leaseExpiresAt"]);
            if (leaseEnd <= issued || leaseEnd > expires || leaseEnd - issued > TimeSpan.FromDays(tier == "trial" ? 14 : 30))
                return null;
            return new LicenseLease(
                tier,
                payload["holder"]?.GetValue<string>(),
                payload["organization"]?.GetValue<string>(),
                machineId,
                issued, expires, leaseEnd);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static DateTimeOffset Date(JsonNode? node) =>
        DateTimeOffset.Parse(node?.GetValue<string>() ?? throw new FormatException("Missing lease date."), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
