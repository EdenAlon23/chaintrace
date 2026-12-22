using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.ChainData;

/// <summary>
/// A directed edge of the fund-flow graph: one movement of one asset from one address to another.
/// Money moves along transfers, not transactions, so this is the table the tracer walks.
/// </summary>
public sealed class Transfer
{
    private Transfer()
    {
        Position = TransferPosition.Native;
    }

    public long Id { get; private set; }
    public long TransactionId { get; private set; }
    public TransferKind Kind { get; private set; }

    /// <summary>Position inside the transaction; see <see cref="TransferPosition"/>.</summary>
    public string Position { get; private set; }

    public long FromAddressId { get; private set; }
    public long ToAddressId { get; private set; }
    public int AssetId { get; private set; }

    /// <summary>Amount in the asset's smallest unit (wei for ETH, 10^-6 USDT for USDT).</summary>
    public Uint256 AmountRaw { get; private set; }

    /// <summary>Copied from the transaction: immutable, and lets time-window queries skip a join.</summary>
    public DateTimeOffset BlockTime { get; private set; }

    public static Transfer Create(
        long transactionId,
        TransferKind kind,
        string position,
        long fromAddressId,
        long toAddressId,
        int assetId,
        Uint256 amountRaw,
        DateTimeOffset blockTime)
    {
        if (!TransferPosition.IsValid(position))
        {
            throw new ArgumentException("Invalid transfer position.", nameof(position));
        }

        return new Transfer
        {
            TransactionId = transactionId,
            Kind = kind,
            Position = position,
            FromAddressId = fromAddressId,
            ToAddressId = toAddressId,
            AssetId = assetId,
            AmountRaw = amountRaw,
            BlockTime = blockTime.ToUniversalTime(),
        };
    }
}
