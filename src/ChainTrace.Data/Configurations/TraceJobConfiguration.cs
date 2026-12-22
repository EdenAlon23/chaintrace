using ChainTrace.Core.Chains;
using ChainTrace.Core.Identity;
using ChainTrace.Core.Tracing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class TraceJobConfiguration : IEntityTypeConfiguration<TraceJob>
{
    public void Configure(EntityTypeBuilder<TraceJob> builder)
    {
        builder.ToTable("trace_jobs", table =>
        {
            table.HasCheckConstraint("ck_trace_jobs_max_depth", $"max_depth BETWEEN 1 AND {TraceJob.MaxDepthLimit}");
            table.HasCheckConstraint("ck_trace_jobs_fanout_cap", $"fanout_cap BETWEEN 1 AND {TraceJob.MaxFanoutCap}");
            table.HasCheckConstraint("ck_trace_jobs_block_range", "from_block IS NULL OR to_block IS NULL OR from_block <= to_block");
        });

        builder.HasKey(job => job.Id);
        builder.Property(job => job.Id).ValueGeneratedNever();
        builder.Property(job => job.SeedType).HasConversion<string>().HasMaxLength(16);
        builder.Property(job => job.SeedValue).HasMaxLength(128);
        builder.Property(job => job.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(job => job.Error).HasMaxLength(TraceJob.MaxErrorLength);

        // Optimistic concurrency: a worker whose lease expired cannot overwrite the job another worker took over.
        builder.Property<uint>("xmin").IsRowVersion();

        // The worker's claim query only scans jobs that can still run.
        builder.HasIndex(job => job.CreatedAt).HasFilter("status IN ('Pending', 'Running')").HasDatabaseName("ix_trace_jobs_claimable");
        builder.HasIndex(job => new { job.RequestedBy, job.CreatedAt });

        builder.HasOne<User>().WithMany().HasForeignKey(job => job.RequestedBy).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Chain>().WithMany().HasForeignKey(job => job.ChainId).OnDelete(DeleteBehavior.Restrict);
    }
}
