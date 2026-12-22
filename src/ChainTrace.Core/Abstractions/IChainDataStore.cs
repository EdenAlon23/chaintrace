using ChainTrace.Core.Ingestion;

namespace ChainTrace.Core.Abstractions;

/// <summary>Stores collected chain data idempotently: storing the same batch twice changes nothing but adds its snapshots.</summary>
public interface IChainDataStore
{
    Task<IngestedBatch> IngestAsync(ChainDataBatch batch, CancellationToken cancellationToken);

    /// <summary>Ids of the given addresses, creating rows for any not seen yet (e.g. a seed with no activity).</summary>
    Task<IReadOnlyDictionary<string, long>> EnsureAddressesAsync(IReadOnlyCollection<string> addresses, CancellationToken cancellationToken);

    /// <summary>Token contracts whose metadata is already stored, so collectors can skip looking them up.</summary>
    Task<IReadOnlyCollection<string>> GetKnownTokenContractsAsync(IReadOnlyCollection<string> contracts, CancellationToken cancellationToken);
}
