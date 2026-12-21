namespace ChainTrace.Api.Auth;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "chaintrace-api";
    public string Audience { get; set; } = "chaintrace-web";

    /// <summary>Base64 of at least 32 random bytes (HMAC-SHA256). Supplied by environment / Key Vault only.</summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Short on purpose: a stolen access token is useful for minutes, and it cannot be revoked.</summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

    public byte[] GetSigningKeyBytes()
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(SigningKey);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be base64. Generate with: openssl rand -base64 32", ex);
        }

        return key.Length >= 32
            ? key
            : throw new InvalidOperationException("Jwt:SigningKey must decode to at least 32 bytes (256 bits).");
    }
}
