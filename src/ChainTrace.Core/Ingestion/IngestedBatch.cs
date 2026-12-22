namespace ChainTrace.Core.Ingestion;

/// <summary>Database ids of what a batch stored; TransferIds is parallel to the batch's Transfers.</summary>
public sealed record IngestedBatch(IReadOnlyDictionary<string, long> AddressIds, IReadOnlyList<long> TransferIds);
