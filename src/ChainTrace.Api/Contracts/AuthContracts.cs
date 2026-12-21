using System.ComponentModel.DataAnnotations;
using ChainTrace.Core.Identity;

namespace ChainTrace.Api.Contracts;

// Request DTOs are validated by [ApiController] before the action runs; invalid input returns a
// 400 ProblemDetails. The same rules are mirrored on the client for fast feedback.

public sealed record LoginRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, MaxLength(128)] string Password);

public sealed record CreateUserRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, MinLength(1), MaxLength(100)] string DisplayName,
    [Required, EnumDataType(typeof(UserRole))] UserRole Role,
    [Required, MinLength(12), MaxLength(128)] string Password);

public sealed record UserDto(Guid Id, string Email, string DisplayName, UserRole Role)
{
    public static UserDto From(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new UserDto(user.Id, user.Email, user.DisplayName, user.Role);
    }
}

public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);
