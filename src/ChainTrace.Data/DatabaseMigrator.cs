using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.Data;

public static class DatabaseMigrator
{
    /// <summary>
    /// Applies pending migrations. Used for local Compose and tests. Production applies migrations as a
    /// separate, reviewed deployment step instead, so several API replicas never race to migrate.
    /// </summary>
    public static async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ChainTraceDbContext>();
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
