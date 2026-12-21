using ChainTrace.Services.Security;

namespace ChainTrace.Services.Users;

/// <summary>
/// NIST SP 800-63B style: length matters, composition rules ("one symbol, one digit") do not.
/// Long passphrases are both stronger and easier to remember.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 12;
    public const int MaxLength = Argon2idPasswordHasher.MaxPasswordLength;

    public static bool IsAcceptable(string? password) =>
        password is not null && password.Length is >= MinLength and <= MaxLength && !string.IsNullOrWhiteSpace(password);
}
