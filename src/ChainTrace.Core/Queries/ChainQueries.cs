using ChainTrace.Core.ChainData;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Core.Queries;

/// <summary>Totals of one asset moved by an address, over the stored data only.</summary>
public sealed record AssetTotal(
    string? TokenContract,
    string? Symbol,
    byte? Decimals,
    int TransfersIn,
    int TransfersOut,
    string ReceivedRaw,
    string SentRaw);

public sealed record AddressSummary(
    long Id,
    string Address,
    bool? IsContract,
    DateTimeOffset? FirstSeenAt,
    DateTimeOffset? LastSeenAt,
    IReadOnlyList<AssetTotal> Totals);

public enum TransferDirection
{
    Both = 0,
    In = 1,
    Out = 2,
}

/// <summary>Keyset position: the (block time, id) of the last row of the previous page.</summary>
public sealed record TransferCursor(DateTimeOffset BlockTime, long Id);

/// <summary>
/// Asset: null for all assets, "native" for ETH, or a token contract address.
/// From/To bound the block time (inclusive start, exclusive end).
/// </summary>
public sealed record TransferQuery(
    long AddressId,
    TransferDirection Direction,
    string? Asset,
    DateTimeOffset? From,
    DateTimeOffset? To,
    TransferCursor? After,
    int Limit);

public sealed record NeighborhoodQuery(long AddressId, int Depth, DateTimeOffset? From, DateTimeOffset? To, int MaxNodes, int MaxEdges);

public sealed record NeighborhoodGraph(IReadOnlyList<TraceGraphNode> Nodes, IReadOnlyList<TraceGraphEdge> Edges, bool Truncated);

public sealed record TransactionDetail(
    long Id,
    string Hash,
    long BlockNumber,
    DateTimeOffset BlockTime,
    string? From,
    string? To,
    Uint256? ValueWei,
    Uint256? FeeWei,
    TransactionStatus? Status,
    IReadOnlyList<TraceGraphEdge> Transfers);
