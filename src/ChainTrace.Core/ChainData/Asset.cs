namespace ChainTrace.Core.ChainData;

/// <summary>Something that moves along an edge: the chain's native coin (ETH) or a token contract (e.g. USDT).</summary>
public sealed class Asset
{
    private Asset()
    {
        Symbol = string.Empty;
    }

    public int Id { get; private set; }
    public short ChainId { get; private set; }

    /// <summary>Token contract address; null for the native coin.</summary>
    public long? ContractAddressId { get; private set; }

    public string Symbol { get; private set; }

    /// <summary>Divide raw amounts by 10^Decimals for display. ETH and most ERC-20s use 18; USDT uses 6.</summary>
    public byte Decimals { get; private set; }

    public bool IsNative { get; private set; }

    public static Asset Token(short chainId, long contractAddressId, string symbol, byte decimals)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        return new Asset
        {
            ChainId = chainId,
            ContractAddressId = contractAddressId,
            Symbol = symbol,
            Decimals = decimals,
            IsNative = false,
        };
    }
}
