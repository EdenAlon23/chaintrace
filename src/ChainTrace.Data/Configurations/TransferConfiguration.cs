using ChainTrace.Core.ChainData;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class TransferConfiguration : IEntityTypeConfiguration<Transfer>
{
    public void Configure(EntityTypeBuilder<Transfer> builder)
    {
        builder.ToTable("transfers", table =>
        {
            table.HasCheckConstraint("ck_transfers_amount_raw", Conversions.Uint256Check("amount_raw"));
            table.HasCheckConstraint("ck_transfers_position", $"position ~ '{TransferPosition.SqlPattern}'");
        });

        builder.HasKey(transfer => transfer.Id);
        builder.Property(transfer => transfer.Id).UseIdentityAlwaysColumn();
        builder.Property(transfer => transfer.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(transfer => transfer.AmountRaw).AsUint256();
        builder.Property(transfer => transfer.Position).HasMaxLength(TransferPosition.MaxLength);

        // Idempotent ingestion: re-fetching the same transaction cannot create a duplicate edge.
        builder.HasIndex(transfer => new { transfer.TransactionId, transfer.Kind, transfer.Position }).IsUnique();

        // The two graph-walk indexes: "money out of X in a window" and "money into X in a window".
        builder.HasIndex(transfer => new { transfer.FromAddressId, transfer.BlockTime });
        builder.HasIndex(transfer => new { transfer.ToAddressId, transfer.BlockTime });

        builder.HasOne<ChainTransaction>().WithMany().HasForeignKey(transfer => transfer.TransactionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Address>().WithMany().HasForeignKey(transfer => transfer.FromAddressId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Address>().WithMany().HasForeignKey(transfer => transfer.ToAddressId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Asset>().WithMany().HasForeignKey(transfer => transfer.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}
