using ChainTrace.Data;
using Microsoft.EntityFrameworkCore;

namespace ChainTrace.IntegrationTests.Infrastructure;

/// <summary>A real database with all EF Core migrations applied, plus a factory for fresh contexts.</summary>
public sealed class MigratedDatabase : PostgresDatabase
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    /// <summary>A new context each call, so reads go to the database instead of the change tracker.</summary>
    public ChainTraceDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ChainTraceDbContext>()
            .UseNpgsql(ConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options);
}
