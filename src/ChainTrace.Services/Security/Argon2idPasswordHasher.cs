using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ChainTrace.Core.Abstractions;
using Konscious.Security.Cryptography;

namespace ChainTrace.Services.Security;

/// <summary>
/// Argon2id password hashing, stored as a standard PHC string:
/// $argon2id$v=19$m=65536,t=3,p=1$&lt;salt&gt;$&lt;hash&gt;
/// Argon2id is memory-hard: each guess costs 64 MiB of RAM, which makes GPU and ASIC cracking expensive.
/// The parameters live inside the string, so they can be raised later without breaking old hashes.
/// </summary>
public sealed class Argon2idPasswordHasher : IPasswordHasher
{
    // OWASP minimum is m=19 MiB, t=2, p=1. These are deliberately above it.
    public const int MemoryKib = 64 * 1024;
    public const int Iterations = 3;
    public const int Parallelism = 1;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int Version = 19;

    /// <summary>Upper bound on input: hashing cost grows with length, so unbounded input is a DoS vector.</summary>
    public const int MaxPasswordLength = 128;

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        EnsureLength(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Compute(password, salt, MemoryKib, Iterations, Parallelism, HashBytes);
        return string.Create(CultureInfo.InvariantCulture,
            $"$argon2id$v={Version}$m={MemoryKib},t={Iterations},p={Parallelism}${Encode(salt)}${Encode(hash)}");
    }

    public bool Verify(string password, string encodedHash)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length > MaxPasswordLength || !TryParse(encodedHash, out var parsed))
        {
            return false;
        }

        var actual = Compute(password, parsed.Salt, parsed.MemoryKib, parsed.Iterations, parsed.Parallelism, parsed.Hash.Length);
        // Constant-time comparison: timing must not reveal how many bytes matched.
        return CryptographicOperations.FixedTimeEquals(actual, parsed.Hash);
    }

    public bool NeedsRehash(string encodedHash) =>
        !TryParse(encodedHash, out var parsed)
        || parsed.MemoryKib < MemoryKib
        || parsed.Iterations < Iterations
        || parsed.Hash.Length < HashBytes;

    private static byte[] Compute(string password, byte[] salt, int memoryKib, int iterations, int parallelism, int length)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memoryKib,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon2.GetBytes(length);
    }

    private static void EnsureLength(string password)
    {
        if (password.Length > MaxPasswordLength)
        {
            throw new ArgumentException($"Password must be at most {MaxPasswordLength} characters.", nameof(password));
        }
    }

    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=');

    private static byte[] Decode(string text) =>
        Convert.FromBase64String(text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '='));

    private static bool TryParse(string? encoded, out ParsedHash parsed)
    {
        parsed = default;
        // ["", "argon2id", "v=19", "m=..,t=..,p=..", salt, hash]
        var parts = encoded?.Split('$');
        if (parts is not { Length: 6 } || parts[1] != "argon2id" || parts[2] != $"v={Version}")
        {
            return false;
        }

        var settings = parts[3].Split(',');
        if (settings.Length != 3
            || !TryReadSetting(settings[0], "m=", out var memory)
            || !TryReadSetting(settings[1], "t=", out var iterations)
            || !TryReadSetting(settings[2], "p=", out var parallelism))
        {
            return false;
        }

        try
        {
            parsed = new ParsedHash(memory, iterations, parallelism, Decode(parts[4]), Decode(parts[5]));
            return parsed.Salt.Length >= 8 && parsed.Hash.Length >= 16;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool TryReadSetting(string text, string prefix, out int value)
    {
        value = 0;
        return text.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(text.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value > 0;
    }

    private readonly record struct ParsedHash(int MemoryKib, int Iterations, int Parallelism, byte[] Salt, byte[] Hash);
}
