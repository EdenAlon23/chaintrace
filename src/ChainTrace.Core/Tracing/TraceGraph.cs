using ChainTrace.Core.ChainData;
using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.Tracing;

public sealed record TraceGraphNode(string Address, int Depth, bool? IsContract);

public sealed record TraceGraphEdge(
    long TransferId,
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
    Uint256 Amount,
    IReadOnlyList<Guid> EvidenceSnapshotIds);

public sealed record TraceGraph(IReadOnlyList<TraceGraphNode> Nodes, IReadOnlyList<TraceGraphEdge> Edges);
