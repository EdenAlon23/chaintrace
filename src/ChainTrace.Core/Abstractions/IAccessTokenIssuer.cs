using ChainTrace.Core.Identity;

namespace ChainTrace.Core.Abstractions;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

/// <summary>Creates short-lived access tokens. Implemented in the API layer, which owns the token format (JWT).</summary>
public interface IAccessTokenIssuer
{
    AccessToken Issue(User user);
}
