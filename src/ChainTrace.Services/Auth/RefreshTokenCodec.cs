using System.Buffers.Text;
using System.Security.Cryptography;

namespace ChainTrace.Services.Auth;

/// <summary>
/// Refresh tokens are 256 random bits, base64url-encoded for the cookie. The server stores only SHA-256 of
/// the bytes. A fast hash is fine here (unlike passwords): the input already has 256 bits of entropy,
/// so there is nothing to brute-force.
/// </summary>
internal static class RefreshTokenCodec
{
    private const int TokenBytes = 32;

    public static (string RawToken, byte[] Hash) Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenBytes);
        return (Base64Url.EncodeToString(bytes), SHA256.HashData(bytes));
    }

    public static bool TryHash(string? rawToken, out byte[] hash)
    {
        hash = [];
        if (string.IsNullOrEmpty(rawToken) || rawToken.Length > 64)
        {
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = Base64Url.DecodeFromChars(rawToken);
        }
        catch (FormatException)
        {
            return false;
        }

        if (bytes.Length != TokenBytes)
        {
            return false;
        }

        hash = SHA256.HashData(bytes);
        return true;
    }
}
