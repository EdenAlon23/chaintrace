using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChainTrace.Data.Repositories;

internal sealed class RefreshTokenRepository(ChainTraceDbContext context) : IRefreshTokenRepository
{
    public Task<RefreshToken?> FindByHashAsync(byte[] tokenHash, CancellationToken cancellationToken = default) =>
        context.RefreshTokens.SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<RefreshToken>> GetActiveInFamilyAsync(Guid familyId, CancellationToken cancellationToken = default) =>
        await context.RefreshTokens
            .Where(token => token.FamilyId == familyId && token.RevokedAt == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public void Add(RefreshToken token) => context.RefreshTokens.Add(token);
}
