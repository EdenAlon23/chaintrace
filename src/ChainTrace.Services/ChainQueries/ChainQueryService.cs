using System.Buffers.Text;
using System.Globalization;
using System.Text;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Queries;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Services.ChainQueries;

public sealed record LookupResult(AddressSummary? Address, TransactionDetail? Transaction);

public sealed record TransferPage(IReadOnlyList<TraceGraphEdge> Items, string? NextCursor);

/// <summary>
/// Investigation views over chain data already collected. Public chain data is shared by all
/// investigators; who looked at what becomes an audited event in phase 3.
/// </summary>
public sealed class ChainQueryService(IChainQueryRepository chain)
{
    public const int MaxNeighborhoodNodes = 500;
    public const int MaxNeighborhoodEdges = 2000;

    /// <summary>Null when nothing is stored for it; ArgumentException when it is neither an address nor a hash.</summary>
    public async Task<LookupResult?> LookupAsync(string query, CancellationToken cancellationToken)
    {
        var trimmed = query?.Trim();
        if (EthAddress.TryParse(trimmed, out var address))
        {
            var summary = await chain.FindAddressAsync(address, cancellationToken).ConfigureAwait(false);
            return summary is null ? null : new LookupResult(summary, null);
        }

        if (TxHash.TryParse(trimmed, out var hash))
        {
            var tx = await chain.FindTransactionAsync(hash, cancellationToken).ConfigureAwait(false);
            return tx is null ? null : new LookupResult(null, tx);
        }

        throw new ArgumentException("Enter an Ethereum address (0x + 40 hex) or a transaction hash (0x + 64 hex).", nameof(query));
    }

    public Task<AddressSummary?> FindAddressAsync(string address, CancellationToken cancellationToken) =>
        chain.FindAddressAsync(ParseAddress(address), cancellationToken);

    public async Task<TransferPage?> GetTransfersAsync(
        string address,
        TransferDirection direction,
        string? asset,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var summary = await chain.FindAddressAsync(ParseAddress(address), cancellationToken).ConfigureAwait(false);
        if (summary is null)
        {
            return null;
        }

        var items = await chain.GetTransfersAsync(
            new TransferQuery(summary.Id, direction, NormalizeAsset(asset), from, to, DecodeCursor(cursor), limit),
            cancellationToken).ConfigureAwait(false);
        var next = items.Count == limit ? EncodeCursor(new TransferCursor(items[^1].BlockTime, items[^1].TransferId)) : null;
        return new TransferPage(items, next);
    }

    public async Task<NeighborhoodGraph?> GetNeighborhoodAsync(
        string address, int depth, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(depth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(depth, TraceJob.MaxDepthLimit);
        var summary = await chain.FindAddressAsync(ParseAddress(address), cancellationToken).ConfigureAwait(false);
        return summary is null
            ? null
            : await chain.GetNeighborhoodAsync(
                new NeighborhoodQuery(summary.Id, depth, from, to, MaxNeighborhoodNodes, MaxNeighborhoodEdges), cancellationToken).ConfigureAwait(false);
    }

    public Task<TransactionDetail?> FindTransactionAsync(string hash, CancellationToken cancellationToken) =>
        TxHash.TryParse(hash, out var parsed)
            ? chain.FindTransactionAsync(parsed, cancellationToken)
            : throw new ArgumentException("A transaction hash is 0x followed by 64 hex characters.", nameof(hash));

    /// <summary>Opaque to clients: base64url of "unix-microseconds.transfer-id".</summary>
    public static string EncodeCursor(TransferCursor cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        var micros = (cursor.BlockTime.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) / 10;
        return Base64Url.EncodeToString(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{micros}.{cursor.Id}")));
    }

    public static TransferCursor? DecodeCursor(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return null;
        }

        try
        {
            var parts = Encoding.ASCII.GetString(Base64Url.DecodeFromChars(cursor)).Split('.');
            if (parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var micros)
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                return new TransferCursor(DateTimeOffset.UnixEpoch.AddTicks(checked(micros * 10)), id);
            }
        }
        catch (Exception error) when (error is FormatException or OverflowException or ArgumentOutOfRangeException)
        {
            // fall through to the single error below
        }

        throw new ArgumentException("Invalid cursor.", nameof(cursor));
    }

    private static string? NormalizeAsset(string? asset)
    {
        if (string.IsNullOrWhiteSpace(asset))
        {
            return null;
        }

        if (asset.Equals("native", StringComparison.OrdinalIgnoreCase) || asset.Equals("eth", StringComparison.OrdinalIgnoreCase))
        {
            return "native";
        }

        return EthAddress.TryParse(asset, out var contract)
            ? contract.Value
            : throw new ArgumentException("Asset is \"native\" or a token contract address.", nameof(asset));
    }

    private static EthAddress ParseAddress(string address) =>
        EthAddress.TryParse(address?.Trim(), out var parsed)
            ? parsed
            : throw new ArgumentException("An address is 0x followed by 40 hex characters.", nameof(address));
}
