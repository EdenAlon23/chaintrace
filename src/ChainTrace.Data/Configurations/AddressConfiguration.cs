using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class AddressConfiguration : IEntityTypeConfiguration<Address>
{
    public void Configure(EntityTypeBuilder<Address> builder)
    {
        builder.ToTable("addresses", table =>
            // Defence in depth: even raw SQL cannot insert a malformed or mixed-case Ethereum address.
            table.HasCheckConstraint(
                "ck_addresses_eth_format",
                $"chain_id <> {KnownChains.EthereumId} OR address ~ '^0x[0-9a-f]{{40}}$'"));

        builder.HasKey(address => address.Id);
        builder.Property(address => address.Id).UseIdentityAlwaysColumn();
        builder.Property(address => address.Value).HasColumnName("address").HasMaxLength(128);

        // Natural key: one row per address per chain.
        builder.HasIndex(address => new { address.ChainId, address.Value }).IsUnique();

        builder.HasOne<Chain>().WithMany().HasForeignKey(address => address.ChainId).OnDelete(DeleteBehavior.Restrict);
    }
}
