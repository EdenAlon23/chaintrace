using ChainTrace.Core.ChainData;
using ChainTrace.Core.Tracing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ChainTrace.Data.Configurations;

internal sealed class TraceNodeConfiguration : IEntityTypeConfiguration<TraceNode>
{
    public void Configure(EntityTypeBuilder<TraceNode> builder)
    {
        builder.ToTable("trace_nodes", table => table.HasCheckConstraint("ck_trace_nodes_depth", "depth >= 0"));
        builder.HasKey(node => new { node.TraceJobId, node.AddressId });
        builder.HasOne<TraceJob>().WithMany().HasForeignKey(node => node.TraceJobId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Address>().WithMany().HasForeignKey(node => node.AddressId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TraceEdgeConfiguration : IEntityTypeConfiguration<TraceEdge>
{
    public void Configure(EntityTypeBuilder<TraceEdge> builder)
    {
        builder.ToTable("trace_edges");
        builder.HasKey(edge => new { edge.TraceJobId, edge.TransferId });
        builder.HasOne<TraceJob>().WithMany().HasForeignKey(edge => edge.TraceJobId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Transfer>().WithMany().HasForeignKey(edge => edge.TransferId).OnDelete(DeleteBehavior.Restrict);
    }
}
