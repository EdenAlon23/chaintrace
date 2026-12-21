using ChainTrace.Api.Auth;
using ChainTrace.Api.Contracts;
using ChainTrace.Services.Auth;
using ChainTrace.Services.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ChainTrace.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(AuthService authService, UserService userService) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthConstants.AuthRateLimitPolicy)]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await authService.LoginAsync(request.Email, request.Password, cancellationToken);
        return result.Succeeded ? Issue(result) : InvalidCredentials();
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(AuthConstants.AuthRateLimitPolicy)]
    public async Task<ActionResult<TokenResponse>> Refresh(CancellationToken cancellationToken)
    {
        if (!HasCsrfHeader())
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Missing anti-forgery header.");
        }

        var result = await authService.RefreshAsync(Request.Cookies[AuthConstants.RefreshCookieName], cancellationToken);
        if (!result.Succeeded)
        {
            ClearRefreshCookie();
            return InvalidCredentials();
        }

        return Issue(result);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (!HasCsrfHeader())
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Missing anti-forgery header.");
        }

        await authService.LogoutAsync(Request.Cookies[AuthConstants.RefreshCookieName], cancellationToken);
        ClearRefreshCookie();
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.Identity?.Name, out var userId))
        {
            return Unauthorized();
        }

        var user = await userService.FindAsync(userId, cancellationToken);
        return user is null ? Unauthorized() : UserDto.From(user);
    }

    private TokenResponse Issue(AuthResult result)
    {
        Response.Cookies.Append(AuthConstants.RefreshCookieName, result.RefreshToken!, new CookieOptions
        {
            HttpOnly = true,                // JavaScript (and so XSS) cannot read it
            Secure = true,                  // HTTPS only
            SameSite = SameSiteMode.Strict, // never sent on cross-site requests
            Path = AuthConstants.RefreshCookiePath,
            Expires = result.RefreshTokenExpiresAt,
            IsEssential = true,
        });

        // The access token goes in the body: the SPA keeps it in memory only, never in localStorage.
        return new TokenResponse(result.AccessToken!.Value, result.AccessToken.ExpiresAt, UserDto.From(result.User!));
    }

    private void ClearRefreshCookie() =>
        Response.Cookies.Delete(AuthConstants.RefreshCookieName, new CookieOptions
        {
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = AuthConstants.RefreshCookiePath,
        });

    private bool HasCsrfHeader() =>
        Request.Headers.TryGetValue(AuthConstants.CsrfHeaderName, out var value) && value == AuthConstants.CsrfHeaderValue;

    private ObjectResult InvalidCredentials() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid credentials.");
}
