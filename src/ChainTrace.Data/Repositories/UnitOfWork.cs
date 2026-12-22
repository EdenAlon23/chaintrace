using ChainTrace.Core.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ChainTrace.Data.Repositories;

internal sealed class UnitOfWork(ChainTraceDbContext context) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException error)
        {
            // Services must not depend on EF Core, so the conflict crosses the boundary as a Core type.
            throw new ConcurrencyConflictException("The record was changed by someone else.", error);
        }
    }
}
