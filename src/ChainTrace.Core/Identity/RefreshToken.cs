namespace ChainTrace.Core.Identity;

/// <summary>
/// A long-lived credential used only to get new access tokens. Only its SHA-256 hash is stored:
/// a database leak does not hand out usable tokens.
/// Each use rotates it: the old token is retired and a new one in the same family is issued.
/// If a retired token is ever presented again, someone has a stolen copy, so the whole family is revoked.
/// </summary>
public sealed class RefreshToken
{
    private RefreshToken()
    {
        TokenHash = [];
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public byte[] TokenHash { get; private set; }

    /// <summary>All tokens descended from one login share a family, so reuse detection can revoke them together.</summary>
    public Guid FamilyId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? RevokedReason { get; private set; }
    public Guid? ReplacedById { get; private set; }

    public static RefreshToken Issue(Guid userId, Guid familyId, byte[] tokenHash, DateTimeOffset now, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);
        return new RefreshToken
        {
            Id = Guid.CreateVersion7(now),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = tokenHash.ToArray(),
            CreatedAt = now.ToUniversalTime(),
            ExpiresAt = (now + lifetime).ToUniversalTime(),
        };
    }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool IsRetired => RevokedAt is not null;

    public void Rotate(Guid replacementId, DateTimeOffset now)
    {
        ReplacedById = replacementId;
        Revoke(now, "rotated");
    }

    public void Revoke(DateTimeOffset now, string reason)
    {
        if (RevokedAt is not null)
        {
            return;
        }

        RevokedAt = now.ToUniversalTime();
        RevokedReason = reason;
    }
}
