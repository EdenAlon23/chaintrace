using Microsoft.EntityFrameworkCore;

namespace ChainTrace.Data;

/// <summary>
/// Single EF Core context and the only owner of the database schema.
/// Entity configurations are added per feature (day 2 onwards) via ApplyConfigurationsFromAssembly.
/// </summary>
public sealed class ChainTraceDbContext(DbContextOptions<ChainTraceDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(AssemblyReference.Assembly);
    }
}
