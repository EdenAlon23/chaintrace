namespace ChainTrace.Services.ChainData;

// Wire format of the analytics service (camelCase JSON). Kept separate from Core records: the
// mapper validates every field with Core primitives before anything reaches the domain.

internal sealed record AddressActivityRequestDto(
    string Address,
    long? FromBlock,
    long? ToBlock,
    int MaxRecords,
    IReadOnlyList<string> KnownTokenContracts);

internal sealed record TransactionRequestDto(string TxHash);

internal sealed record ChainDataResponseDto(
    int ChainId,
    string Subject,
    IReadOnlyList<TransactionDto> Transactions,
    IReadOnlyList<TransferDto> Transfers,
    IReadOnlyList<AssetDto> Assets,
    IReadOnlyList<SnapshotDto> Snapshots,
    bool Truncated,
    string CollectorVersion);

internal sealed record TransactionDto(
    string Hash,
    long BlockNumber,
    DateTimeOffset BlockTime,
    string FromAddress,
    string? ToAddress,
    string? CreatedContract,
    string ValueWei,
    string FeeWei,
    string Status,
    IReadOnlyList<int> Evidence);

internal sealed record TransferDto(
    string TxHash,
    string Kind,
    int? LogIndex,
    string? TraceId,
    long BlockNumber,
    DateTimeOffset BlockTime,
    string FromAddress,
    string ToAddress,
    string? TokenContract,
    string AmountRaw,
    IReadOnlyList<int> Evidence);

internal sealed record AssetDto(string Contract, string? Symbol, string? Name, int? Decimals, IReadOnlyList<int> Evidence);

internal sealed record SnapshotDto(
    string Source,
    string Endpoint,
    string RequestCanonical,
    string ResponseRawB64,
    string RawSha256,
    string CanonicalSha256,
    int HttpStatus,
    DateTimeOffset FetchedAt,
    string CollectorVersion);
