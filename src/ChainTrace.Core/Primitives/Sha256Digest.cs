using System.Security.Cryptography;

namespace ChainTrace.Core.Primitives;

/// <summary>SHA-256 helpers for evidence integrity. Digests are always 32 bytes.</summary>
public static class Sha256Digest
{
    public const int Length = 32;

    public static byte[] Compute(ReadOnlySpan<byte> data) => SHA256.HashData(data);

    public static bool IsValid(ReadOnlySpan<byte> digest) => digest.Length == Length;

    /// <summary>
    /// Constant-time comparison. Not strictly needed for public data, but it is the right
    /// default whenever hashes are compared, and avoids timing leaks if reused for secrets.
    /// </summary>
    public static bool Matches(ReadOnlySpan<byte> data, ReadOnlySpan<byte> expectedDigest) =>
        IsValid(expectedDigest) && CryptographicOperations.FixedTimeEquals(Compute(data), expectedDigest);

    public static string ToHex(ReadOnlySpan<byte> digest) => Convert.ToHexStringLower(digest);
}
