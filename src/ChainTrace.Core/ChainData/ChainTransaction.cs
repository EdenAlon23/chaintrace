using ChainTrace.Core.Chains;
using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.ChainData;

/// <summary>
/// An on-chain transaction. Named ChainTransaction to avoid confusion with database transactions.
/// One transaction can emit many transfers (ETH value, internal calls, token events).
/// </summary>
public sealed class ChainTransaction
{
    private ChainTransaction()
    {
        Hash = string.Empty;
    }

    public long Id { get; private set; }
    public short ChainId { get; private set; }
    public string Hash { get; private set; }
    public long BlockNumber { get; private set; }
    public DateTimeOffset BlockTime { get; private set; }
    public long FromAddressId { get; private set; }

    /// <summary>Null when the transaction created a contract.</summary>
    public long? ToAddressId { get; private set; }

    public Uint256 ValueWei { get; private set; }
    public Uint256 FeeWei { get; private set; }
    public TransactionStatus Status { get; private set; }

    public static ChainTransaction ForEthereum(
        TxHash hash,
        long blockNumber,
        DateTimeOffset blockTime,
        long fromAddressId,
        long? toAddressId,
        Uint256 valueWei,
        Uint256 feeWei,
        TransactionStatus status)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(blockNumber);
        return new ChainTransaction
        {
            ChainId = KnownChains.EthereumId,
            Hash = hash.Value,
            BlockNumber = blockNumber,
            BlockTime = blockTime.ToUniversalTime(),
            FromAddressId = fromAddressId,
            ToAddressId = toAddressId,
            ValueWei = valueWei,
            FeeWei = feeWei,
            Status = status,
        };
    }
}
