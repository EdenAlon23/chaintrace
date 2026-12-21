using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ChainTrace.Data;

/// <summary>
/// Used only by `dotnet ef` to build the model for migrations. Creating a migration never connects
/// to a database, so a placeholder connection string is enough and no real secret is needed.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ChainTraceDbContext>
{
    public ChainTraceDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
            ?? "Host=localhost;Database=chaintrace_design;Username=design";
        var options = new DbContextOptionsBuilder<ChainTraceDbContext>();
        DependencyInjection.ConfigureDbContext(options, connectionString);
        return new ChainTraceDbContext(options.Options);
    }
}
