using ChainTrace.Core.Ingestion;
using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.Abstractions;

/// <summary>Collects public chain data (implemented by the analytics service client).</summary>
public interface IChainDataClient
{
    Task<ChainDataBatch> GetAddressActivityAsync(
        EthAddress address,
        long? fromBlock,
        long? toBlock,
        IReadOnlyCollection<EthAddress> knownTokenContracts,
        CancellationToken cancellationToken);

    /// <summary>Null when the chain does not know the transaction (or it is not mined yet).</summary>
    Task<ChainDataBatch?> GetTransactionAsync(TxHash hash, CancellationToken cancellationToken);
}
