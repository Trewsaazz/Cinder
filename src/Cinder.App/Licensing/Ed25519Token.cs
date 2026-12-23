using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Cinder.App.Licensing;

// Verifies "<payload>.<signature>" tokens where both parts are unpadded base64url and the
// signature is Ed25519 over the ASCII bytes of <payload> (UTF-8 JSON).
internal static class Ed25519Token
{
    public static JsonObject? Verify(string? token, byte[]? publicKey)
    {
        if (string.IsNullOrEmpty(token) || publicKey is not { Length: 32 })
            return null;
        var parts = token.Split('.');
        if (parts.Length != 2)
            return null;

        try
        {
            var signer = new Ed25519Signer();
            signer.Init(false, new Ed25519PublicKeyParameters(publicKey, 0));
            var signed = Encoding.ASCII.GetBytes(parts[0]);
            signer.BlockUpdate(signed, 0, signed.Length);
            if (!signer.VerifySignature(Base64Url.DecodeFromChars(parts[1])))
                return null;

            return JsonNode.Parse(Base64Url.DecodeFromChars(parts[0])) as JsonObject;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }
}
