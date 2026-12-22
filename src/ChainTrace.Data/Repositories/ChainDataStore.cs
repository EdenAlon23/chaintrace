using System.Data.Common;
using System.Numerics;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Chains;
using ChainTrace.Core.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;

namespace ChainTrace.Data.Repositories;

/// <summary>
/// Stores a collected batch with set-based upserts in one database transaction.
///
/// Why raw SQL here and not EF change tracking: ingestion must be idempotent and safe when two workers
/// store overlapping data at the same moment. INSERT ... ON CONFLICT does that in the database, in a
/// handful of round trips per batch, where EF would need a read-then-write per row and could still race.
/// Every value is a bound parameter (arrays expanded with unnest), never concatenated into the SQL.
/// Inputs are sorted so concurrent transactions lock rows in the same order and cannot deadlock.
/// </summary>
internal sealed class ChainDataStore(ChainTraceDbContext context) : IChainDataStore
{
    private const short ChainId = KnownChains.EthereumId;

    public async Task<IngestedBatch> IngestAsync(ChainDataBatch batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        batch.Validate();
        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            batch,
            async (_, state, token) =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
                var result = await IngestInTransactionAsync(state, transaction, token).ConfigureAwait(false);
                await transaction.CommitAsync(token).ConfigureAwait(false);
                return result;
            },
            verifySucceeded: null,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, long>> EnsureAddressesAsync(
        IReadOnlyCollection<string> addresses, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        var all = addresses.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using (var insert = new NpgsqlCommand(
                """
                INSERT INTO addresses (chain_id, address) SELECT @chain, a FROM unnest(@all) AS a
                ON CONFLICT (chain_id, address) DO NOTHING
                """,
                connection))
            {
                insert.Parameters.AddWithValue("chain", ChainId);
                insert.Parameters.AddWithValue("all", all);
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await using var command = new NpgsqlCommand(
                "SELECT address, id FROM addresses WHERE chain_id = @chain AND address = ANY(@all)", connection);
            command.Parameters.AddWithValue("chain", ChainId);
            command.Parameters.AddWithValue("all", all);
            return await ReadMapAsync<string, long>(command, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await context.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyCollection<string>> GetKnownTokenContractsAsync(
        IReadOnlyCollection<string> contracts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contracts);
        var wanted = contracts.ToArray();
        return await (
                from asset in context.Assets
                join address in context.Addresses on asset.ContractAddressId equals address.Id
                where asset.ChainId == ChainId && wanted.Contains(address.Value) && asset.Symbol != null && asset.Decimals != null
                select address.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<IngestedBatch> IngestInTransactionAsync(
        ChainDataBatch batch, IDbContextTransaction transaction, CancellationToken token)
    {
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        var npgsqlTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();
        NpgsqlCommand Command(string sql) => new(sql, connection, npgsqlTransaction);

        var snapshotIds = await InsertSnapshotsAsync(batch.Snapshots, Command, token).ConfigureAwait(false);
        var addressIds = await UpsertAddressesAsync(batch, Command, token).ConfigureAwait(false);
        var assetIds = await UpsertAssetsAsync(batch, addressIds, Command, token).ConfigureAwait(false);
        var transactionIds = await UpsertTransactionsAsync(batch, addressIds, Command, token).ConfigureAwait(false);
        var transferIds = await UpsertTransfersAsync(batch, addressIds, assetIds, transactionIds, Command, token).ConfigureAwait(false);
        await LinkEvidenceAsync(batch, transferIds, snapshotIds, Command, token).ConfigureAwait(false);
        return new IngestedBatch(addressIds, transferIds);
    }

    private static async Task<Guid[]> InsertSnapshotsAsync(
        IReadOnlyList<SnapshotData> snapshots, Func<string, NpgsqlCommand> command, CancellationToken token)
    {
        // Snapshots are never deduplicated or updated: each one records a separate act of collection.
        var ids = snapshots.Select(_ => Guid.CreateVersion7()).ToArray();
        if (ids.Length == 0)
        {
            return ids;
        }

        await using var insert = command(
            """
            INSERT INTO fetch_snapshots (id, source, endpoint, request_canonical, response_raw, raw_sha256,
                                         canonical_sha256, http_status, fetched_at, collector_version)
            SELECT * FROM unnest(@id, @source, @endpoint, @request, @raw, @raw_sha, @canonical_sha, @status, @fetched_at, @version)
            """);
        insert.Parameters.AddWithValue("id", ids);
        insert.Parameters.AddWithValue("source", snapshots.Select(s => s.Source).ToArray());
        insert.Parameters.AddWithValue("endpoint", snapshots.Select(s => s.Endpoint).ToArray());
        insert.Parameters.AddWithValue("request", snapshots.Select(s => s.RequestCanonical).ToArray());
        insert.Parameters.Add(new NpgsqlParameter("raw", NpgsqlDbType.Array | NpgsqlDbType.Bytea) { Value = snapshots.Select(s => s.ResponseRaw).ToArray() });
        insert.Parameters.Add(new NpgsqlParameter("raw_sha", NpgsqlDbType.Array | NpgsqlDbType.Bytea) { Value = snapshots.Select(s => s.RawSha256).ToArray() });
        insert.Parameters.Add(new NpgsqlParameter("canonical_sha", NpgsqlDbType.Array | NpgsqlDbType.Bytea) { Value = snapshots.Select(s => s.CanonicalSha256).ToArray() });
        insert.Parameters.AddWithValue("status", snapshots.Select(s => s.HttpStatus).ToArray());
        insert.Parameters.AddWithValue("fetched_at", snapshots.Select(s => s.FetchedAt.UtcDateTime).ToArray());
        insert.Parameters.AddWithValue("version", snapshots.Select(s => s.CollectorVersion).ToArray());
        await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        return ids;
    }

    private static async Task<Dictionary<string, long>> UpsertAddressesAsync(
        ChainDataBatch batch, Func<string, NpgsqlCommand> command, CancellationToken token)
    {
        // Activity window per address, from every record it appears in.
        var seen = new Dictionary<string, (DateTimeOffset First, DateTimeOffset Last)>(StringComparer.Ordinal);
        void See(string? address, DateTimeOffset at)
        {
            if (address is null)
            {
                return;
            }

            seen[address] = seen.TryGetValue(address, out var window)
                ? (at < window.First ? at : window.First, at > window.Last ? at : window.Last)
                : (at, at);
        }

        foreach (var tx in batch.Transactions)
        {
            See(tx.From.Value, tx.BlockTime);
            See(tx.To?.Value, tx.BlockTime);
            See(tx.CreatedContract?.Value, tx.BlockTime);
        }

        foreach (var transfer in batch.Transfers)
        {
            See(transfer.From.Value, transfer.BlockTime);
            See(transfer.To.Value, transfer.BlockTime);
        }

        var contracts = batch.Assets.Select(a => a.Contract.Value).Concat(batch.Transfers.Select(t => t.TokenContract?.Value))
            .OfType<string>().Distinct(StringComparer.Ordinal).Where(c => !seen.ContainsKey(c)).ToArray();
        var all = seen.Keys.Concat(contracts).Order(StringComparer.Ordinal).ToArray();
        if (all.Length == 0)
        {
            return new Dictionary<string, long>(StringComparer.Ordinal);
        }

        var active = seen.Keys.Order(StringComparer.Ordinal).ToArray();
        await using (var upsert = command(
            """
            INSERT INTO addresses (chain_id, address)
            SELECT @chain, a FROM unnest(@all) AS a
            ON CONFLICT (chain_id, address) DO NOTHING;

            UPDATE addresses AS target
            SET first_seen_at = LEAST(COALESCE(target.first_seen_at, v.first_seen), v.first_seen),
                last_seen_at = GREATEST(COALESCE(target.last_seen_at, v.last_seen), v.last_seen)
            FROM unnest(@active, @first, @last) AS v(address, first_seen, last_seen)
            WHERE target.chain_id = @chain AND target.address = v.address;
            """))
        {
            upsert.Parameters.AddWithValue("chain", ChainId);
            upsert.Parameters.AddWithValue("all", all);
            upsert.Parameters.AddWithValue("active", active);
            upsert.Parameters.AddWithValue("first", active.Select(a => seen[a].First.UtcDateTime).ToArray());
            upsert.Parameters.AddWithValue("last", active.Select(a => seen[a].Last.UtcDateTime).ToArray());
            await upsert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }

        await using var select = command("SELECT address, id FROM addresses WHERE chain_id = @chain AND address = ANY(@all)");
        select.Parameters.AddWithValue("chain", ChainId);
        select.Parameters.AddWithValue("all", all);
        return await ReadMapAsync<string, long>(select, StringComparer.Ordinal, token).ConfigureAwait(false);
    }

    private static async Task<Dictionary<long, int>> UpsertAssetsAsync(
        ChainDataBatch batch, Dictionary<string, long> addressIds, Func<string, NpgsqlCommand> command, CancellationToken token)
    {
        var metadata = batch.Assets.GroupBy(a => a.Contract.Value, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var contracts = metadata.Keys.Concat(batch.Transfers.Select(t => t.TokenContract?.Value).OfType<string>())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (contracts.Length == 0)
        {
            return [];
        }

        var contractIds = contracts.Select(c => addressIds[c]).ToArray();
        await using (var upsert = command(
            """
            INSERT INTO assets (chain_id, contract_address_id, symbol, decimals, is_native)
            SELECT @chain, v.contract_id, v.symbol, v.decimals, false
            FROM unnest(@contract_ids, @symbols, @decimals) AS v(contract_id, symbol, decimals)
            ON CONFLICT (chain_id, contract_address_id) DO UPDATE
            SET symbol = COALESCE(assets.symbol, EXCLUDED.symbol),
                decimals = COALESCE(assets.decimals, EXCLUDED.decimals)
            """))
        {
            upsert.Parameters.AddWithValue("chain", ChainId);
            upsert.Parameters.AddWithValue("contract_ids", contractIds);
            upsert.Parameters.Add(new NpgsqlParameter("symbols", NpgsqlDbType.Array | NpgsqlDbType.Text)
            {
                Value = contracts.Select(c => (object?)Asset.NormalizeSymbol(metadata.GetValueOrDefault(c)?.Symbol) ?? DBNull.Value).ToArray(),
            });
            upsert.Parameters.Add(new NpgsqlParameter("decimals", NpgsqlDbType.Array | NpgsqlDbType.Smallint)
            {
                Value = contracts.Select(c => metadata.GetValueOrDefault(c)?.Decimals is { } d && d <= Asset.MaxDecimals ? (object)(short)d : DBNull.Value).ToArray(),
            });
            await upsert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }

        await using var select = command("SELECT contract_address_id, id FROM assets WHERE chain_id = @chain AND contract_address_id = ANY(@contract_ids)");
        select.Parameters.AddWithValue("chain", ChainId);
        select.Parameters.AddWithValue("contract_ids", contractIds);
        return await ReadMapAsync<long, int>(select, EqualityComparer<long>.Default, token).ConfigureAwait(false);
    }

    private static async Task<Dictionary<string, long>> UpsertTransactionsAsync(
        ChainDataBatch batch, Dictionary<string, long> addressIds, Func<string, NpgsqlCommand> command, CancellationToken token)
    {
        var full = batch.Transactions.GroupBy(t => t.Hash.Value, StringComparer.Ordinal).Select(g => g.First())
            .OrderBy(t => t.Hash.Value, StringComparer.Ordinal).ToArray();
        var fullHashes = full.Select(t => t.Hash.Value).ToHashSet(StringComparer.Ordinal);
        // Transactions known only through one of their transfers: position in the chain, no details yet.
        var partial = batch.Transfers.Where(t => !fullHashes.Contains(t.TxHash.Value))
            .GroupBy(t => t.TxHash.Value, StringComparer.Ordinal).Select(g => g.First())
            .OrderBy(t => t.TxHash.Value, StringComparer.Ordinal).ToArray();

        if (full.Length > 0)
        {
            await using var upsertFull = command(
                """
                INSERT INTO transactions (chain_id, tx_hash, block_number, block_time, from_address_id, to_address_id, value_wei, fee_wei, status)
                SELECT @chain, * FROM unnest(@hash, @block, @time, @from, @to, @value, @fee, @status)
                ON CONFLICT (chain_id, tx_hash) DO UPDATE
                SET from_address_id = EXCLUDED.from_address_id, to_address_id = EXCLUDED.to_address_id,
                    value_wei = EXCLUDED.value_wei, fee_wei = EXCLUDED.fee_wei, status = EXCLUDED.status
                WHERE transactions.from_address_id IS NULL
                """);
            upsertFull.Parameters.AddWithValue("chain", ChainId);
            upsertFull.Parameters.AddWithValue("hash", full.Select(t => t.Hash.Value).ToArray());
            upsertFull.Parameters.AddWithValue("block", full.Select(t => t.BlockNumber).ToArray());
            upsertFull.Parameters.AddWithValue("time", full.Select(t => t.BlockTime.UtcDateTime).ToArray());
            upsertFull.Parameters.AddWithValue("from", full.Select(t => addressIds[t.From.Value]).ToArray());
            upsertFull.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.Array | NpgsqlDbType.Bigint)
            {
                Value = full.Select(t => t.To is { } to ? (object)addressIds[to.Value] : DBNull.Value).ToArray(),
            });
            upsertFull.Parameters.Add(Numeric("value", full.Select(t => t.ValueWei.Value)));
            upsertFull.Parameters.Add(Numeric("fee", full.Select(t => t.FeeWei.Value)));
            upsertFull.Parameters.AddWithValue("status", full.Select(t => t.Status.ToString()).ToArray());
            await upsertFull.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }

        if (partial.Length > 0)
        {
            await using var insertPartial = command(
                """
                INSERT INTO transactions (chain_id, tx_hash, block_number, block_time)
                SELECT @chain, * FROM unnest(@hash, @block, @time)
                ON CONFLICT (chain_id, tx_hash) DO NOTHING
                """);
            insertPartial.Parameters.AddWithValue("chain", ChainId);
            insertPartial.Parameters.AddWithValue("hash", partial.Select(t => t.TxHash.Value).ToArray());
            insertPartial.Parameters.AddWithValue("block", partial.Select(t => t.BlockNumber).ToArray());
            insertPartial.Parameters.AddWithValue("time", partial.Select(t => t.BlockTime.UtcDateTime).ToArray());
            await insertPartial.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }

        var hashes = full.Select(t => t.Hash.Value).Concat(partial.Select(t => t.TxHash.Value)).ToArray();
        if (hashes.Length == 0)
        {
            return new Dictionary<string, long>(StringComparer.Ordinal);
        }

        await using var select = command("SELECT tx_hash, id FROM transactions WHERE chain_id = @chain AND tx_hash = ANY(@hash)");
        select.Parameters.AddWithValue("chain", ChainId);
        select.Parameters.AddWithValue("hash", hashes);
        return await ReadMapAsync<string, long>(select, StringComparer.Ordinal, token).ConfigureAwait(false);
    }

    private static async Task<long[]> UpsertTransfersAsync(
        ChainDataBatch batch,
        Dictionary<string, long> addressIds,
        Dictionary<long, int> assetIds,
        Dictionary<string, long> transactionIds,
        Func<string, NpgsqlCommand> command,
        CancellationToken token)
    {
        var transfers = batch.Transfers;
        if (transfers.Count == 0)
        {
            return [];
        }

        var rows = transfers.Select((t, index) => (
                Index: index,
                TransactionId: transactionIds[t.TxHash.Value],
                Kind: t.Kind.ToString(),
                t.Position,
                From: addressIds[t.From.Value],
                To: addressIds[t.To.Value],
                Asset: t.TokenContract is { } token ? assetIds[addressIds[token.Value]] : KnownChains.EtherAssetId,
                Amount: t.Amount.Value,
                Time: t.BlockTime.UtcDateTime))
            .OrderBy(r => r.TransactionId).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Position, StringComparer.Ordinal)
            .ToArray();

        await using (var insert = command(
            """
            INSERT INTO transfers (transaction_id, kind, position, from_address_id, to_address_id, asset_id, amount_raw, block_time)
            SELECT * FROM unnest(@tx, @kind, @position, @from, @to, @asset, @amount, @time)
            ON CONFLICT (transaction_id, kind, position) DO NOTHING
            """))
        {
            insert.Parameters.AddWithValue("tx", rows.Select(r => r.TransactionId).ToArray());
            insert.Parameters.AddWithValue("kind", rows.Select(r => r.Kind).ToArray());
            insert.Parameters.AddWithValue("position", rows.Select(r => r.Position).ToArray());
            insert.Parameters.AddWithValue("from", rows.Select(r => r.From).ToArray());
            insert.Parameters.AddWithValue("to", rows.Select(r => r.To).ToArray());
            insert.Parameters.AddWithValue("asset", rows.Select(r => r.Asset).ToArray());
            insert.Parameters.Add(Numeric("amount", rows.Select(r => r.Amount)));
            insert.Parameters.AddWithValue("time", rows.Select(r => r.Time).ToArray());
            await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }

        await using var select = command(
            """
            SELECT t.transaction_id, t.kind, t.position, t.id, t.from_address_id, t.to_address_id, t.asset_id, t.amount_raw
            FROM transfers AS t
            JOIN unnest(@tx, @kind, @position) AS k(transaction_id, kind, position)
              ON t.transaction_id = k.transaction_id AND t.kind = k.kind AND t.position = k.position
            """);
        select.Parameters.AddWithValue("tx", rows.Select(r => r.TransactionId).ToArray());
        select.Parameters.AddWithValue("kind", rows.Select(r => r.Kind).ToArray());
        select.Parameters.AddWithValue("position", rows.Select(r => r.Position).ToArray());

        var stored = new Dictionary<(long, string, string), (long Id, long From, long To, int Asset, BigInteger Amount)>();
        await using (var reader = await select.ExecuteReaderAsync(token).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                stored[(reader.GetInt64(0), reader.GetString(1), reader.GetString(2))] =
                    (reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5), reader.GetInt32(6), reader.GetFieldValue<BigInteger>(7));
            }
        }

        var ids = new long[transfers.Count];
        foreach (var row in rows)
        {
            var existing = stored[(row.TransactionId, row.Kind, row.Position)];
            // The same position in the same transaction must always describe the same movement.
            // A mismatch means one of the two sources is wrong: refuse rather than keep either silently.
            if (existing.From != row.From || existing.To != row.To || existing.Asset != row.Asset || existing.Amount != row.Amount)
            {
                throw new InvalidDataException(
                    $"Conflicting data for transfer {row.Kind} {row.Position} of transaction {transfers[row.Index].TxHash}.");
            }

            ids[row.Index] = existing.Id;
        }

        return ids;
    }

    private static async Task LinkEvidenceAsync(
        ChainDataBatch batch, long[] transferIds, Guid[] snapshotIds, Func<string, NpgsqlCommand> command, CancellationToken token)
    {
        var links = batch.Transfers
            .SelectMany((t, i) => t.Evidence.Select(e => (Transfer: transferIds[i], Snapshot: snapshotIds[e])))
            .Distinct().OrderBy(l => l.Transfer).ThenBy(l => l.Snapshot).ToArray();
        if (links.Length == 0)
        {
            return;
        }

        await using var insert = command(
            """
            INSERT INTO transfer_sources (transfer_id, snapshot_id)
            SELECT * FROM unnest(@transfer, @snapshot)
            ON CONFLICT DO NOTHING
            """);
        insert.Parameters.AddWithValue("transfer", links.Select(l => l.Transfer).ToArray());
        insert.Parameters.AddWithValue("snapshot", links.Select(l => l.Snapshot).ToArray());
        await insert.ExecuteNonQueryAsync(token).ConfigureAwait(false);
    }

    private static NpgsqlParameter Numeric(string name, IEnumerable<BigInteger> values) =>
        new(name, NpgsqlDbType.Array | NpgsqlDbType.Numeric) { Value = values.ToArray() };

    private static async Task<Dictionary<TKey, TValue>> ReadMapAsync<TKey, TValue>(
        DbCommand select, IEqualityComparer<TKey> comparer, CancellationToken token)
        where TKey : notnull
    {
        var map = new Dictionary<TKey, TValue>(comparer);
        await using var reader = await select.ExecuteReaderAsync(token).ConfigureAwait(false);
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            map[reader.GetFieldValue<TKey>(0)] = reader.GetFieldValue<TValue>(1);
        }

        return map;
    }
}
