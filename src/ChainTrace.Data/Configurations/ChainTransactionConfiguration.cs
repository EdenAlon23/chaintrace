using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class ChainTransactionConfiguration : IEntityTypeConfiguration<ChainTransaction>
{
    public void Configure(EntityTypeBuilder<ChainTransaction> builder)
    {
        builder.ToTable("transactions", table =>
        {
            table.HasCheckConstraint(
                "ck_transactions_eth_hash_format",
                $"chain_id <> {KnownChains.EthereumId} OR tx_hash ~ '^0x[0-9a-f]{{64}}$'");
            table.HasCheckConstraint("ck_transactions_value_wei", Conversions.Uint256Check("value_wei"));
            table.HasCheckConstraint("ck_transactions_fee_wei", Conversions.Uint256Check("fee_wei"));
            table.HasCheckConstraint("ck_transactions_block_number", "block_number >= 0");
            // Details are all known or all unknown: a half-filled transaction would be misleading evidence.
            table.HasCheckConstraint(
                "ck_transactions_details_all_or_none",
                "(from_address_id IS NULL AND value_wei IS NULL AND fee_wei IS NULL AND status IS NULL) OR " +
                "(from_address_id IS NOT NULL AND value_wei IS NOT NULL AND fee_wei IS NOT NULL AND status IS NOT NULL)");
        });

        builder.HasKey(tx => tx.Id);
        builder.Ignore(tx => tx.HasDetails);
        builder.Property(tx => tx.Id).UseIdentityAlwaysColumn();
        builder.Property(tx => tx.Hash).HasColumnName("tx_hash").HasMaxLength(128);
        builder.Property(tx => tx.ValueWei).AsNullableUint256();
        builder.Property(tx => tx.FeeWei).AsNullableUint256();
        builder.Property(tx => tx.Status).HasConversion<string>().HasMaxLength(16);

        builder.HasIndex(tx => new { tx.ChainId, tx.Hash }).IsUnique();
        builder.HasIndex(tx => tx.BlockTime);

        builder.HasOne<Chain>().WithMany().HasForeignKey(tx => tx.ChainId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Address>().WithMany().HasForeignKey(tx => tx.FromAddressId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Address>().WithMany().HasForeignKey(tx => tx.ToAddressId).OnDelete(DeleteBehavior.Restrict);
    }
}
