using ChainTrace.Core.Chains;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class ChainConfiguration : IEntityTypeConfiguration<Chain>
{
    public void Configure(EntityTypeBuilder<Chain> builder)
    {
        builder.ToTable("chains");
        builder.HasKey(chain => chain.Id);
        builder.Property(chain => chain.Id).ValueGeneratedNever();
        builder.Property(chain => chain.Code).HasMaxLength(16);
        builder.Property(chain => chain.Name).HasMaxLength(64);
        builder.Property(chain => chain.LedgerModel).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(chain => chain.Code).IsUnique();

        // Reference data lives in migrations so every environment has identical ids.
        builder.HasData(new Chain(KnownChains.EthereumId, "eth", "Ethereum", LedgerModel.Account));
    }
}
