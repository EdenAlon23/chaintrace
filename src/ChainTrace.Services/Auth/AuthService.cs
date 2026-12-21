using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Identity;
using Microsoft.Extensions.Options;

namespace ChainTrace.Services.Auth;

public sealed class AuthService(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IAccessTokenIssuer accessTokenIssuer,
    TimeProvider timeProvider,
    IOptions<AuthOptions> options)
{
    // Verified against when the user does not exist, so that path costs the same time as a real check.
    private static readonly Lazy<string> DummyHash = new(() => new Security.Argon2idPasswordHasher().Hash("timing-equaliser"));

    private readonly AuthOptions _options = options.Value;

    public async Task<AuthResult> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var user = await users.FindByEmailAsync(User.NormalizeEmail(email), cancellationToken).ConfigureAwait(false);

        if (user is null)
        {
            passwordHasher.Verify(password, DummyHash.Value);
            return AuthResult.Failed;
        }

        var passwordMatches = passwordHasher.Verify(password, user.PasswordHash);

        if (!user.CanSignIn(now))
        {
            return AuthResult.Failed;
        }

        if (!passwordMatches)
        {
            user.RegisterFailedLogin(now, _options.MaxFailedLogins, _options.LockoutDuration);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return AuthResult.Failed;
        }

        user.RegisterSuccessfulLogin(now);
        if (passwordHasher.NeedsRehash(user.PasswordHash))
        {
            user.ReplacePasswordHash(passwordHasher.Hash(password));
        }

        var result = IssueTokens(user, familyId: Guid.CreateVersion7(now), now);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<AuthResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken = default)
    {
        if (!RefreshTokenCodec.TryHash(rawRefreshToken, out var hash))
        {
            return AuthResult.Failed;
        }

        var now = timeProvider.GetUtcNow();
        var current = await refreshTokens.FindByHashAsync(hash, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return AuthResult.Failed;
        }

        if (current.IsRetired)
        {
            // A token that was already rotated or revoked is being replayed: assume theft and kill the family.
            await RevokeFamilyAsync(current.FamilyId, now, "reuse-detected", cancellationToken).ConfigureAwait(false);
            return AuthResult.Failed;
        }

        if (current.IsExpired(now))
        {
            return AuthResult.Failed;
        }

        var user = await users.FindByIdAsync(current.UserId, cancellationToken).ConfigureAwait(false);
        if (user is null || !user.CanSignIn(now))
        {
            current.Revoke(now, "user-disabled");
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return AuthResult.Failed;
        }

        var result = IssueTokens(user, current.FamilyId, now, out var replacement);
        current.Rotate(replacement.Id, now);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task LogoutAsync(string? rawRefreshToken, CancellationToken cancellationToken = default)
    {
        if (!RefreshTokenCodec.TryHash(rawRefreshToken, out var hash))
        {
            return;
        }

        var token = await refreshTokens.FindByHashAsync(hash, cancellationToken).ConfigureAwait(false);
        if (token is not null)
        {
            await RevokeFamilyAsync(token.FamilyId, timeProvider.GetUtcNow(), "logout", cancellationToken).ConfigureAwait(false);
        }
    }

    private AuthResult IssueTokens(User user, Guid familyId, DateTimeOffset now) => IssueTokens(user, familyId, now, out _);

    private AuthResult IssueTokens(User user, Guid familyId, DateTimeOffset now, out RefreshToken refreshToken)
    {
        var (raw, hash) = RefreshTokenCodec.Create();
        refreshToken = RefreshToken.Issue(user.Id, familyId, hash, now, _options.RefreshTokenLifetime);
        refreshTokens.Add(refreshToken);
        return new AuthResult(user, accessTokenIssuer.Issue(user), raw, refreshToken.ExpiresAt);
    }

    private async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, string reason, CancellationToken cancellationToken)
    {
        foreach (var token in await refreshTokens.GetActiveInFamilyAsync(familyId, cancellationToken).ConfigureAwait(false))
        {
            token.Revoke(now, reason);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
