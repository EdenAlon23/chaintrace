using System.Numerics;
using System.Text;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Queries;
using ChainTrace.Core.Tracing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace ChainTrace.Data.Repositories;

/// <summary>
/// Read side over stored chain data. SQL is assembled only from the fixed fragments below; every
/// value the caller supplies is a parameter, so there is no injection path.
/// </summary>
internal sealed class ChainQueryRepository(ChainTraceDbContext context) : IChainQueryRepository
{
    public async Task<AddressSummary?> FindAddressAsync(EthAddress address, CancellationToken cancellationToken)
    {
        var row = await context.Addresses.AsNoTracking()
            .SingleOrDefaultAsync(a => a.ChainId == KnownChains.EthereumId && a.Value == address.Value, cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var totals = await context.Database
            .SqlQuery<TotalRow>(
                $"""
                 SELECT c.address AS token_contract, s.symbol, s.decimals,
                        count(*) FILTER (WHERE t.to_address_id = {row.Id})::int AS transfers_in,
                        count(*) FILTER (WHERE t.from_address_id = {row.Id})::int AS transfers_out,
                        COALESCE(sum(t.amount_raw) FILTER (WHERE t.to_address_id = {row.Id}), 0) AS received_raw,
                        COALESCE(sum(t.amount_raw) FILTER (WHERE t.from_address_id = {row.Id}), 0) AS sent_raw
                 FROM transfers t
                 JOIN assets s ON s.id = t.asset_id
                 LEFT JOIN addresses c ON c.id = s.contract_address_id
                 WHERE t.from_address_id = {row.Id} OR t.to_address_id = {row.Id}
                 GROUP BY s.id, c.address, s.symbol, s.decimals
                 ORDER BY c.address NULLS FIRST
                 """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AddressSummary(
            row.Id, row.Value, row.IsContract, row.FirstSeenAt, row.LastSeenAt,
            totals.Select(t => new AssetTotal(
                t.TokenContract, t.Symbol, t.Decimals is { } d ? (byte)d : null, t.TransfersIn, t.TransfersOut,
                t.ReceivedRaw.ToString(System.Globalization.CultureInfo.InvariantCulture),
                t.SentRaw.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList());
    }

    public async Task<IReadOnlyList<TraceGraphEdge>> GetTransfersAsync(TransferQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var sql = new StringBuilder(EdgeQueries.Select);
        var parameters = new List<NpgsqlParameter> { new("address", query.AddressId), new("limit", query.Limit) };
        sql.Append(query.Direction switch
        {
            TransferDirection.In => "WHERE t.to_address_id = @address",
            TransferDirection.Out => "WHERE t.from_address_id = @address",
            _ => "WHERE (t.from_address_id = @address OR t.to_address_id = @address)",
        });

        if (query.Asset == "native")
        {
            sql.Append(" AND s.contract_address_id IS NULL");
        }
        else if (query.Asset is { } contract)
        {
            sql.Append(" AND c.address = @asset");
            parameters.Add(new("asset", contract));
        }

        AppendTimeWindow(sql, parameters, query.From, query.To);
        if (query.After is { } after)
        {
            // Keyset paging: stable under inserts and as fast on page 1000 as on page 1.
            sql.Append(" AND (t.block_time, t.id) < (@after_time, @after_id)");
            parameters.Add(Timestamp("after_time", after.BlockTime));
            parameters.Add(new("after_id", after.Id));
        }

        sql.Append(" ORDER BY t.block_time DESC, t.id DESC LIMIT @limit");
        var rows = await context.Database.SqlQueryRaw<EdgeRow>(sql.ToString(), [.. parameters])
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => r.ToEdge()).ToList();
    }

    public async Task<NeighborhoodGraph> GetNeighborhoodAsync(NeighborhoodQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var window = new StringBuilder();
        var parameters = new List<NpgsqlParameter>
        {
            new("seed", query.AddressId), new("depth", query.Depth), new("node_limit", query.MaxNodes + 1),
        };
        AppendTimeWindow(window, parameters, query.From, query.To);

        // UNION (not UNION ALL) drops a (address, depth) row already found, so the walk does work per
        // distinct address per hop, not per path. Cycles (A -> B -> A, common in wash trading) end
        // because depth only grows and stops at the limit.
        // Only fixed fragments are concatenated (the time window is " AND t.block_time >= @from_time" etc.).
        var walkSql = $"""
                 WITH RECURSIVE walk(address_id, depth) AS (
                     SELECT @seed::bigint, 0
                     UNION
                     SELECT CASE WHEN t.from_address_id = w.address_id THEN t.to_address_id ELSE t.from_address_id END, w.depth + 1
                     FROM walk w
                     JOIN transfers t ON (t.from_address_id = w.address_id OR t.to_address_id = w.address_id)
                     WHERE w.depth < @depth{window}
                 )
                 SELECT a.id, a.address, min(w.depth) AS depth, a.is_contract
                 FROM walk w
                 JOIN addresses a ON a.id = w.address_id
                 GROUP BY a.id, a.address, a.is_contract
                 ORDER BY depth, a.address
                 LIMIT @node_limit
                 """;
        var nodes = await context.Database
            .SqlQueryRaw<NodeRow>(
                walkSql,
                [.. parameters])
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var truncated = nodes.Count > query.MaxNodes;
        nodes = nodes.Take(query.MaxNodes).ToList();
        var ids = nodes.Select(n => n.Id).ToArray();

        // Edges among the found nodes, except those between two nodes on the outer ring: they lie
        // one hop beyond the requested depth.
        var outer = nodes.Where(n => n.Depth == query.Depth).Select(n => n.Id).ToArray();
        var edgeParameters = new List<NpgsqlParameter> { new("ids", ids), new("outer", outer), new("edge_limit", query.MaxEdges + 1) };
        var edgeWindow = new StringBuilder();
        AppendTimeWindow(edgeWindow, edgeParameters, query.From, query.To);
        var edgeSql = EdgeQueries.Select +
            "WHERE t.from_address_id = ANY(@ids) AND t.to_address_id = ANY(@ids)" +
            " AND NOT (t.from_address_id = ANY(@outer) AND t.to_address_id = ANY(@outer))" +
            edgeWindow +
            " ORDER BY t.block_time DESC, t.id DESC LIMIT @edge_limit";
        var edgeRows = await context.Database
            .SqlQueryRaw<EdgeRow>(edgeSql, [.. edgeParameters])
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        truncated |= edgeRows.Count > query.MaxEdges;
        var edges = edgeRows.Take(query.MaxEdges).Select(r => r.ToEdge()).OrderBy(e => e.BlockTime).ThenBy(e => e.TransferId).ToList();
        return new NeighborhoodGraph(nodes.Select(n => new TraceGraphNode(n.Address, n.Depth, n.IsContract)).ToList(), edges, truncated);
    }

    public async Task<TransactionDetail?> FindTransactionAsync(TxHash hash, CancellationToken cancellationToken)
    {
        var rows = await context.Database
            .SqlQuery<TransactionRow>(
                $"""
                 SELECT x.id, x.tx_hash, x.block_number, x.block_time, f.address AS from_address, d.address AS to_address,
                        x.value_wei, x.fee_wei, x.status
                 FROM transactions x
                 LEFT JOIN addresses f ON f.id = x.from_address_id
                 LEFT JOIN addresses d ON d.id = x.to_address_id
                 WHERE x.chain_id = {KnownChains.EthereumId} AND x.tx_hash = {hash.Value}
                 """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return null;
        }

        var tx = rows[0];
        var transfers = await context.Database
            .SqlQueryRaw<EdgeRow>(EdgeQueries.Select + "WHERE t.transaction_id = @tx" + EdgeQueries.ChronologicalOrder, new NpgsqlParameter("tx", tx.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new TransactionDetail(
            tx.Id, tx.TxHash, tx.BlockNumber, tx.BlockTime, tx.FromAddress, tx.ToAddress,
            tx.ValueWei is { } value ? Uint256.From(value) : null,
            tx.FeeWei is { } fee ? Uint256.From(fee) : null,
            tx.Status is { } status ? Enum.Parse<TransactionStatus>(status) : null,
            transfers.Select(r => r.ToEdge()).ToList());
    }

    private static void AppendTimeWindow(StringBuilder sql, List<NpgsqlParameter> parameters, DateTimeOffset? from, DateTimeOffset? to)
    {
        if (from is { } start)
        {
            sql.Append(" AND t.block_time >= @from_time");
            parameters.Add(Timestamp("from_time", start));
        }

        if (to is { } end)
        {
            sql.Append(" AND t.block_time < @to_time");
            parameters.Add(Timestamp("to_time", end));
        }
    }

    private static NpgsqlParameter Timestamp(string name, DateTimeOffset value) =>
        new(name, NpgsqlDbType.TimestampTz) { Value = value.ToUniversalTime() };

    private sealed record TotalRow(string? TokenContract, string? Symbol, short? Decimals, int TransfersIn, int TransfersOut, BigInteger ReceivedRaw, BigInteger SentRaw);

    private sealed record NodeRow(long Id, string Address, int Depth, bool? IsContract);

    private sealed record TransactionRow(
        long Id, string TxHash, long BlockNumber, DateTimeOffset BlockTime, string? FromAddress, string? ToAddress,
        BigInteger? ValueWei, BigInteger? FeeWei, string? Status);
}
