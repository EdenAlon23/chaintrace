namespace ChainTrace.Core.ChainData;

/// <summary>Something that moves along an edge: the chain's native coin (ETH) or a token contract (e.g. USDT).</summary>
public sealed class Asset
{
    public const int MaxSymbolLength = 32;
    public const byte MaxDecimals = 36;

    private Asset()
    {
    }

    public int Id { get; private set; }
    public short ChainId { get; private set; }

    /// <summary>Token contract address; null for the native coin.</summary>
    public long? ContractAddressId { get; private set; }

    /// <summary>
    /// Chosen by whoever deployed the token, so it proves nothing ("USDT" can be anyone's contract).
    /// Null when the token reported none. Identify tokens by contract address.
    /// </summary>
    public string? Symbol { get; private set; }

    /// <summary>Divide raw amounts by 10^Decimals for display. ETH and most ERC-20s use 18; USDT uses 6. Null if unknown.</summary>
    public byte? Decimals { get; private set; }

    public bool IsNative { get; private set; }

    public static Asset Token(short chainId, long contractAddressId, string? symbol, byte? decimals)
    {
        if (decimals > MaxDecimals)
        {
            throw new ArgumentOutOfRangeException(nameof(decimals), $"Decimals above {MaxDecimals} are not supported.");
        }

        return new Asset
        {
            ChainId = chainId,
            ContractAddressId = contractAddressId,
            Symbol = NormalizeSymbol(symbol),
            Decimals = decimals,
            IsNative = false,
        };
    }

    /// <summary>Blank becomes null; longer than the column allows is cut, never rejected.</summary>
    public static string? NormalizeSymbol(string? symbol)
    {
        var trimmed = symbol?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return trimmed.Length <= MaxSymbolLength ? trimmed : trimmed[..MaxSymbolLength];
    }
}
