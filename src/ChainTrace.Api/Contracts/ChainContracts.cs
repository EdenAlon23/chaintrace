using ChainTrace.Core.ChainData;
using ChainTrace.Core.Queries;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Api.Contracts;

public sealed record AssetTotalDto(string? TokenContract, string? Symbol, byte? Decimals, int TransfersIn, int TransfersOut, string ReceivedRaw, string SentRaw);

/// <summary>Totals cover only the data ChainTrace has collected so far, not the address's full history.</summary>
public sealed record AddressDto(string Address, bool? IsContract, DateTimeOffset? FirstSeenAt, DateTimeOffset? LastSeenAt, IReadOnlyList<AssetTotalDto> Totals)
{
    public static AddressDto From(AddressSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return new AddressDto(
            summary.Address, summary.IsContract, summary.FirstSeenAt, summary.LastSeenAt,
            summary.Totals.Select(t => new AssetTotalDto(t.TokenContract, t.Symbol, t.Decimals, t.TransfersIn, t.TransfersOut, t.ReceivedRaw, t.SentRaw)).ToList());
    }
}

/// <summary>HasDetails is false while only the transaction's position is known (from a token event); the other details are then null.</summary>
public sealed record TransactionDto(
    string Hash,
    long BlockNumber,
    DateTimeOffset BlockTime,
    bool HasDetails,
    string? From,
    string? To,
    string? ValueWei,
    string? FeeWei,
    TransactionStatus? Status,
    IReadOnlyList<GraphEdgeDto> Transfers)
{
    public static TransactionDto FromDetail(TransactionDetail tx)
    {
        ArgumentNullException.ThrowIfNull(tx);
        return new TransactionDto(
            tx.Hash, tx.BlockNumber, tx.BlockTime, tx.Status is not null, tx.From, tx.To, tx.ValueWei?.ToString(), tx.FeeWei?.ToString(),
            tx.Status, tx.Transfers.Select(GraphEdgeDto.FromEdge).ToList());
    }
}

public sealed record LookupDto(string Type, AddressDto? Address, TransactionDto? Transaction);

/// <summary>Truncated: the node or edge limit was reached, so the view is incomplete.</summary>
public sealed record NeighborhoodDto(string Address, int Depth, bool Truncated, IReadOnlyList<GraphNodeDto> Nodes, IReadOnlyList<GraphEdgeDto> Edges)
{
    public static NeighborhoodDto From(string address, int depth, NeighborhoodGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return new NeighborhoodDto(
            address, depth, graph.Truncated, graph.Nodes.Select(GraphNodeDto.From).ToList(), graph.Edges.Select(GraphEdgeDto.FromEdge).ToList());
    }
}
