using System.Numerics;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Data.Repositories;

/// <summary>
/// One SELECT for "a transfer as a graph edge, with the snapshots that prove it", shared by traces,
/// address history, neighbourhoods and transactions so every view shows the same fields.
/// Callers append fixed WHERE/ORDER fragments; values always go in as parameters.
/// </summary>
internal static class EdgeQueries
{
    public const string Select =
        """
        SELECT t.id AS transfer_id, f.address AS from_address, d.address AS to_address, t.kind, t.position,
               x.tx_hash, x.block_number, t.block_time, c.address AS token_contract, s.symbol, s.decimals,
               t.amount_raw,
               ARRAY(SELECT ts.snapshot_id FROM transfer_sources ts WHERE ts.transfer_id = t.id ORDER BY ts.snapshot_id) AS evidence
        FROM transfers t
        JOIN transactions x ON x.id = t.transaction_id
        JOIN addresses f ON f.id = t.from_address_id
        JOIN addresses d ON d.id = t.to_address_id
        JOIN assets s ON s.id = t.asset_id
        LEFT JOIN addresses c ON c.id = s.contract_address_id

        """;

    public const string ChronologicalOrder = " ORDER BY t.block_time, x.tx_hash, t.kind, t.position";

    public static TraceGraphEdge ToEdge(this EdgeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new TraceGraphEdge(
            row.TransferId, row.FromAddress, row.ToAddress, Enum.Parse<TransferKind>(row.Kind), row.Position, row.TxHash,
            row.BlockNumber, row.BlockTime, row.TokenContract, row.Symbol, row.Decimals is { } d ? (byte)d : null,
            Uint256.From(row.AmountRaw), row.Evidence);
    }
}

internal sealed record EdgeRow(
    long TransferId,
    string FromAddress,
    string ToAddress,
    string Kind,
    string Position,
    string TxHash,
    long BlockNumber,
    DateTimeOffset BlockTime,
    string? TokenContract,
    string? Symbol,
    short? Decimals,
    BigInteger AmountRaw,
    Guid[] Evidence);
