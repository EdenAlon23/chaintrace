using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Identity;

namespace ChainTrace.Services.Auth;

/// <summary>
/// Outcome of login or refresh. A failure carries no reason on purpose: "unknown user", "wrong password"
/// and "locked" look identical to the caller, so the endpoint cannot be used to discover accounts.
/// </summary>
public sealed record AuthResult(User? User, AccessToken? AccessToken, string? RefreshToken, DateTimeOffset? RefreshTokenExpiresAt)
{
    public static readonly AuthResult Failed = new(null, null, null, null);

    public bool Succeeded => User is not null && AccessToken is not null && RefreshToken is not null;
}
