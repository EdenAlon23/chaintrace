using ChainTrace.Core.Primitives;
using ChainTrace.Core.Queries;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Core.Abstractions;

/// <summary>Read-only queries over chain data already stored. Nothing here calls out to a chain.</summary>
public interface IChainQueryRepository
{
    Task<AddressSummary?> FindAddressAsync(EthAddress address, CancellationToken cancellationToken);

    Task<IReadOnlyList<TraceGraphEdge>> GetTransfersAsync(TransferQuery query, CancellationToken cancellationToken);

    /// <summary>Everything within Depth hops of the address, walking transfers in both directions.</summary>
    Task<NeighborhoodGraph> GetNeighborhoodAsync(NeighborhoodQuery query, CancellationToken cancellationToken);

    Task<TransactionDetail?> FindTransactionAsync(TxHash hash, CancellationToken cancellationToken);
}
