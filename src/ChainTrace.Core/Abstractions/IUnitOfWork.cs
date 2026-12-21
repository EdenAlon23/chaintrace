namespace ChainTrace.Core.Abstractions;

/// <summary>Commits all changes made through repositories in one database transaction.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
