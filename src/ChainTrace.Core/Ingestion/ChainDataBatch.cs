using ChainTrace.Core.ChainData;
using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.Ingestion;

/// <summary>One response from a data source, exactly as received, with its hashes.</summary>
public sealed record SnapshotData(
    string Source,
    string Endpoint,
    string RequestCanonical,
    byte[] ResponseRaw,
    byte[] RawSha256,
    byte[] CanonicalSha256,
    int HttpStatus,
    DateTimeOffset FetchedAt,
    string CollectorVersion);

/// <summary>A transaction with full details. Evidence values index into the batch's snapshots.</summary>
public sealed record TransactionData(
    TxHash Hash,
    long BlockNumber,
    DateTimeOffset BlockTime,
    EthAddress From,
    EthAddress? To,
    EthAddress? CreatedContract,
    Uint256 ValueWei,
    Uint256 FeeWei,
    TransactionStatus Status,
    IReadOnlyList<int> Evidence);

public sealed record TransferData(
    TxHash TxHash,
    TransferKind Kind,
    string Position,
    long BlockNumber,
    DateTimeOffset BlockTime,
    EthAddress From,
    EthAddress To,
    EthAddress? TokenContract,
    Uint256 Amount,
    IReadOnlyList<int> Evidence);

public sealed record AssetData(EthAddress Contract, string? Symbol, byte? Decimals, IReadOnlyList<int> Evidence);

/// <summary>
/// Everything one collection call returned: normalized records plus the snapshots that prove them.
/// Validated as a whole before anything is stored, so a bad batch never half-lands in the database.
/// </summary>
public sealed record ChainDataBatch(
    IReadOnlyList<SnapshotData> Snapshots,
    IReadOnlyList<TransactionData> Transactions,
    IReadOnlyList<TransferData> Transfers,
    IReadOnlyList<AssetData> Assets,
    bool Truncated)
{
    public void Validate()
    {
        var evidence = Transactions.SelectMany(t => t.Evidence)
            .Concat(Transfers.SelectMany(t => t.Evidence))
            .Concat(Assets.SelectMany(a => a.Evidence));
        if (evidence.Any(index => index < 0 || index >= Snapshots.Count))
        {
            throw new InvalidDataException("A record points at a snapshot that is not in the batch.");
        }

        if (Transfers.Any(t => t.Evidence.Count == 0) || Transactions.Any(t => t.Evidence.Count == 0))
        {
            throw new InvalidDataException("Every record needs at least one snapshot as evidence.");
        }

        foreach (var transfer in Transfers)
        {
            if (!TransferPosition.IsValid(transfer.Position))
            {
                throw new InvalidDataException($"Invalid transfer position '{transfer.Position}'.");
            }

            if ((transfer.Kind == TransferKind.Erc20) != (transfer.TokenContract is not null))
            {
                throw new InvalidDataException("Only ERC-20 transfers carry a token contract.");
            }
        }

        foreach (var snapshot in Snapshots)
        {
            if (!Sha256Digest.Matches(snapshot.ResponseRaw, snapshot.RawSha256))
            {
                throw new InvalidDataException("A snapshot's raw hash does not match its bytes.");
            }
        }
    }
}
