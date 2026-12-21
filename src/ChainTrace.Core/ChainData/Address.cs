using ChainTrace.Core.Chains;
using ChainTrace.Core.Primitives;

namespace ChainTrace.Core.ChainData;

/// <summary>
/// A node in the fund-flow graph. Shared across all cases: one row per (chain, address),
/// so investigators on different cases see the same entity.
/// </summary>
public sealed class Address
{
    private Address()
    {
        Value = string.Empty;
    }

    public long Id { get; private set; }
    public short ChainId { get; private set; }
    public string Value { get; private set; }
    public bool? IsContract { get; private set; }
    public DateTimeOffset? FirstSeenAt { get; private set; }
    public DateTimeOffset? LastSeenAt { get; private set; }

    public static Address ForEthereum(EthAddress address) =>
        new() { ChainId = KnownChains.EthereumId, Value = address.Value };

    public void MarkContract(bool isContract) => IsContract = isContract;

    /// <summary>Widens the observed activity window. Never narrows it, so re-ingesting old data is harmless.</summary>
    public void RecordActivity(DateTimeOffset seenAt)
    {
        var utc = seenAt.ToUniversalTime();
        if (FirstSeenAt is null || utc < FirstSeenAt)
        {
            FirstSeenAt = utc;
        }

        if (LastSeenAt is null || utc > LastSeenAt)
        {
            LastSeenAt = utc;
        }
    }
}
