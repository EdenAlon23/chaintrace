using ChainTrace.Core.Cases;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using ChainTrace.Core.Evidence;
using ChainTrace.Core.Identity;
using ChainTrace.Core.Reports;
using ChainTrace.Core.Tracing;
using Microsoft.EntityFrameworkCore;

namespace ChainTrace.Data;

/// <summary>
/// Single EF Core context and the only owner of the database schema (code-first migrations).
/// Table and column names are snake_case, the PostgreSQL convention, so raw SQL stays readable.
/// </summary>
public sealed class ChainTraceDbContext(DbContextOptions<ChainTraceDbContext> options) : DbContext(options)
{
    public DbSet<Chain> Chains => Set<Chain>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<ChainTransaction> Transactions => Set<ChainTransaction>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<FetchSnapshot> FetchSnapshots => Set<FetchSnapshot>();
    public DbSet<TransferSource> TransferSources => Set<TransferSource>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TraceJob> TraceJobs => Set<TraceJob>();
    public DbSet<TraceNode> TraceNodes => Set<TraceNode>();
    public DbSet<TraceEdge> TraceEdges => Set<TraceEdge>();
    public DbSet<CaseFile> Cases => Set<CaseFile>();
    public DbSet<CaseNote> CaseNotes => Set<CaseNote>();
    public DbSet<CaseEvidence> CaseEvidence => Set<CaseEvidence>();
    public DbSet<CaseReport> Reports => Set<CaseReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasSequence<long>(Configurations.CaseFileConfiguration.NumberSequence);
        modelBuilder.ApplyConfigurationsFromAssembly(AssemblyReference.Assembly);
    }
}
