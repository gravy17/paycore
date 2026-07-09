using System.Security.Cryptography;
using System.Text;

namespace PayCore.Api.Infrastructure.Security;

public interface IHmacSignatureService
{
    /// <summary>
    /// Computes HMAC-SHA256(secret, payload) and returns "sha256={hex}".
    /// This is the value sent in the X-PayCore-Signature header.
    /// </summary>
    string Sign(string secret, string payload);

    /// <summary>
    /// Verifies a signature using timing-safe comparison to prevent
    /// timing attacks.
    /// </summary>
    bool Verify(string secret, string payload, string signature);
}

public class HmacSignatureService : IHmacSignatureService
{
    public string Sign(string secret, string payload)
    {
        var keyBytes     = Encoding.UTF8.GetBytes(secret);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);

        var hash = HMACSHA256.HashData(keyBytes, payloadBytes);
        return $"sha256={Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    public bool Verify(string secret, string payload, string signature)
    {
        var expected = Sign(secret, payload);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes   = Encoding.UTF8.GetBytes(signature);

        // Timing-safe comparison — prevents timing attacks
        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
