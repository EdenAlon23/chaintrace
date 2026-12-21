namespace ChainTrace.Core.ChainData;

/// <summary>How value moved inside a transaction.</summary>
public enum TransferKind
{
    /// <summary>The transaction's own ETH value field.</summary>
    Native = 1,

    /// <summary>ETH moved by a contract call (a "trace" or internal transaction); invisible in the tx value field.</summary>
    Internal = 2,

    /// <summary>An ERC-20 Transfer event log, e.g. USDT. Also invisible in the tx value field.</summary>
    Erc20 = 3,
}
