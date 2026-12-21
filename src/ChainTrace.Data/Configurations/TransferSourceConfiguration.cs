using ChainTrace.Core.ChainData;
using ChainTrace.Core.Evidence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class TransferSourceConfiguration : IEntityTypeConfiguration<TransferSource>
{
    public void Configure(EntityTypeBuilder<TransferSource> builder)
    {
        builder.ToTable("transfer_sources");
        builder.HasKey(link => new { link.TransferId, link.SnapshotId });
        builder.HasIndex(link => link.SnapshotId);

        builder.HasOne<Transfer>().WithMany().HasForeignKey(link => link.TransferId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FetchSnapshot>().WithMany().HasForeignKey(link => link.SnapshotId).OnDelete(DeleteBehavior.Restrict);
    }
}
