using System.Security.Claims;
using ChainTrace.Core.Identity;
using ChainTrace.Services.Tracing;

namespace ChainTrace.Api.Auth;

internal static class CallerExtensions
{
    /// <summary>Reads the caller from the validated access token (sub and role claims).</summary>
    public static Caller ToCaller(this ClaimsPrincipal user)
    {
        var id = user.FindFirst("sub")?.Value;
        var role = user.FindFirst("role")?.Value;
        if (!Guid.TryParse(id, out var userId) || !Enum.TryParse<UserRole>(role, out var userRole))
        {
            throw new InvalidOperationException("Access token is missing sub or role.");
        }

        return new Caller(userId, userRole);
    }
}
