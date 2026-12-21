using ChainTrace.Core.Evidence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class FetchSnapshotConfiguration : IEntityTypeConfiguration<FetchSnapshot>
{
    public void Configure(EntityTypeBuilder<FetchSnapshot> builder)
    {
        builder.ToTable("fetch_snapshots", table =>
        {
            table.HasCheckConstraint("ck_fetch_snapshots_raw_sha256", "octet_length(raw_sha256) = 32");
            table.HasCheckConstraint("ck_fetch_snapshots_canonical_sha256", "octet_length(canonical_sha256) = 32");
        });

        builder.HasKey(snapshot => snapshot.Id);
        builder.Property(snapshot => snapshot.Id).ValueGeneratedNever();
        builder.Property(snapshot => snapshot.Source).HasMaxLength(32);
        builder.Property(snapshot => snapshot.Endpoint).HasMaxLength(256);
        builder.Property(snapshot => snapshot.CollectorVersion).HasMaxLength(64);

        builder.HasIndex(snapshot => snapshot.CanonicalSha256);
        builder.HasIndex(snapshot => snapshot.FetchedAt);
    }
}
