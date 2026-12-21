using ChainTrace.Core.Abstractions;

namespace ChainTrace.Data.Repositories;

internal sealed class UnitOfWork(ChainTraceDbContext context) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => context.SaveChangesAsync(cancellationToken);
}
