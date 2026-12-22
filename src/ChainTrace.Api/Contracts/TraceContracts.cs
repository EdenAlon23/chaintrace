using System.ComponentModel.DataAnnotations;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Api.Contracts;

public sealed record CreateTraceRequest(
    [Required, MaxLength(80)] string Seed,
    [Range(1, TraceJob.MaxDepthLimit)] int MaxDepth = 2,
    [Range(1, TraceJob.MaxFanoutCap)] int FanoutCap = TraceJob.MaxFanoutCap,
    [Range(0, long.MaxValue)] long? FromBlock = null,
    [Range(0, long.MaxValue)] long? ToBlock = null);

public sealed record TraceJobDto(
    Guid Id,
    TraceSeedType SeedType,
    string Seed,
    int MaxDepth,
    int FanoutCap,
    long? FromBlock,
    long? ToBlock,
    TraceJobStatus Status,
    int Attempts,
    int AddressesExpanded,
    bool IsPartial,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt)
{
    public static TraceJobDto From(TraceJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return new TraceJobDto(
            job.Id, job.SeedType, job.SeedValue, job.MaxDepth, job.FanoutCap, job.FromBlock, job.ToBlock, job.Status,
            job.Attempts, job.AddressesExpanded, job.IsPartial, job.Error, job.CreatedAt, job.StartedAt, job.CompletedAt);
    }
}

public sealed record GraphNodeDto(string Address, int Depth, bool? IsContract)
{
    public static GraphNodeDto From(TraceGraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new GraphNodeDto(node.Address, node.Depth, node.IsContract);
    }
}

/// <summary>Amounts are decimal strings: uint256 does not fit in a JSON (JavaScript) number.</summary>
public sealed record GraphEdgeDto(
    long Id,
    string From,
    string To,
    TransferKind Kind,
    string Position,
    string TxHash,
    long BlockNumber,
    DateTimeOffset BlockTime,
    string? TokenContract,
    string? Symbol,
    byte? Decimals,
    string AmountRaw,
    IReadOnlyList<Guid> Evidence)
{
    public static GraphEdgeDto FromEdge(TraceGraphEdge e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new GraphEdgeDto(
            e.TransferId, e.From, e.To, e.Kind, e.Position, e.TxHash, e.BlockNumber, e.BlockTime, e.TokenContract, e.Symbol,
            e.Decimals, e.Amount.ToString(), e.EvidenceSnapshotIds);
    }
}

public sealed record TraceGraphDto(Guid TraceId, TraceJobStatus Status, bool IsPartial, IReadOnlyList<GraphNodeDto> Nodes, IReadOnlyList<GraphEdgeDto> Edges)
{
    public static TraceGraphDto From(TraceJob job, TraceGraph graph)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(graph);
        return new TraceGraphDto(
            job.Id,
            job.Status,
            job.IsPartial,
            graph.Nodes.Select(GraphNodeDto.From).ToList(),
            graph.Edges.Select(GraphEdgeDto.FromEdge).ToList());
    }
}
