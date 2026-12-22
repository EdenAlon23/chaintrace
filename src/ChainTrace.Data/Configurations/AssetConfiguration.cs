using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder.ToTable("assets", table =>
        {
            // A native coin has no contract; a token always has one.
            table.HasCheckConstraint("ck_assets_native_has_no_contract", "is_native = (contract_address_id IS NULL)");
            table.HasCheckConstraint("ck_assets_decimals", $"decimals <= {Asset.MaxDecimals}");
            // Tokens may not report metadata; the native coin always has it.
            table.HasCheckConstraint("ck_assets_native_has_metadata", "NOT is_native OR (symbol IS NOT NULL AND decimals IS NOT NULL)");
        });

        builder.HasKey(asset => asset.Id);
        builder.Property(asset => asset.Id).UseIdentityByDefaultColumn();
        builder.Property(asset => asset.Symbol).HasMaxLength(Asset.MaxSymbolLength);

        builder.HasIndex(asset => new { asset.ChainId, asset.ContractAddressId }).IsUnique();
        // Exactly one native asset per chain.
        builder.HasIndex(asset => asset.ChainId).IsUnique().HasFilter("is_native").HasDatabaseName("ux_assets_one_native_per_chain");

        builder.HasOne<Chain>().WithMany().HasForeignKey(asset => asset.ChainId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Address>().WithMany().HasForeignKey(asset => asset.ContractAddressId).OnDelete(DeleteBehavior.Restrict);

        builder.HasData(new
        {
            Id = KnownChains.EtherAssetId,
            ChainId = KnownChains.EthereumId,
            ContractAddressId = (long?)null,
            Symbol = "ETH",
            Decimals = (byte)18,
            IsNative = true,
        });
    }
}
