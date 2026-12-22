using System.Numerics;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Tracing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ChainTrace.Data.Repositories;

internal sealed class TraceRepository(ChainTraceDbContext context) : ITraceRepository
{
    public void Add(TraceJob job) => context.TraceJobs.Add(job);

    public Task<TraceJob?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.TraceJobs.SingleOrDefaultAsync(job => job.Id == id, cancellationToken);

    public async Task<TraceJob?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        var strategy = context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            (now, lease),
            async (_, state, token) =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
                // SKIP LOCKED: a row another worker is claiming right now is skipped, not waited for.
                // The row lock lasts only for this short transaction; after that the lease
                // (locked_until) is what keeps other workers away while the job runs.
                var ids = await context.Database
                    .SqlQuery<Guid>(
                        $"""
                         SELECT id AS "Value" FROM trace_jobs
                         WHERE attempts < {TraceJob.MaxAttempts}
                           AND (status = 'Pending' OR (status = 'Running' AND locked_until <= {state.now}))
                         ORDER BY created_at
                         LIMIT 1
                         FOR UPDATE SKIP LOCKED
                         """)
                    .ToListAsync(token)
                    .ConfigureAwait(false);
                if (ids.Count == 0)
                {
                    return null;
                }

                var job = await context.TraceJobs.SingleAsync(j => j.Id == ids[0], token).ConfigureAwait(false);
                job.Start(state.now, state.lease);
                await context.SaveChangesAsync(token).ConfigureAwait(false);
                await transaction.CommitAsync(token).ConfigureAwait(false);
                return job;
            },
            verifySucceeded: null,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task AddGraphAsync(IReadOnlyCollection<TraceNode> nodes, IReadOnlyCollection<TraceEdge> edges, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);
        if (nodes.Count > 0)
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO trace_nodes (trace_job_id, address_id, depth)
                SELECT * FROM unnest(@job, @address, @depth)
                ON CONFLICT (trace_job_id, address_id) DO NOTHING
                """,
                [
                    new NpgsqlParameter("job", nodes.Select(n => n.TraceJobId).ToArray()),
                    new NpgsqlParameter("address", nodes.Select(n => n.AddressId).ToArray()),
                    new NpgsqlParameter("depth", nodes.Select(n => n.Depth).ToArray()),
                ],
                cancellationToken).ConfigureAwait(false);
        }

        if (edges.Count > 0)
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO trace_edges (trace_job_id, transfer_id)
                SELECT * FROM unnest(@job, @transfer)
                ON CONFLICT (trace_job_id, transfer_id) DO NOTHING
                """,
                [
                    new NpgsqlParameter("job", edges.Select(e => e.TraceJobId).ToArray()),
                    new NpgsqlParameter("transfer", edges.Select(e => e.TransferId).ToArray()),
                ],
                cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<TraceGraph> GetGraphAsync(Guid traceJobId, CancellationToken cancellationToken)
    {
        var nodes = await (
                from node in context.TraceNodes
                join address in context.Addresses on node.AddressId equals address.Id
                where node.TraceJobId == traceJobId
                orderby node.Depth, address.Value
                select new TraceGraphNode(address.Value, node.Depth, address.IsContract))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var rows = await context.Database
            .SqlQuery<EdgeRow>(
                $"""
                 SELECT t.id AS transfer_id, f.address AS from_address, d.address AS to_address, t.kind, t.position,
                        x.tx_hash, x.block_number, t.block_time, c.address AS token_contract, s.symbol, s.decimals,
                        t.amount_raw,
                        ARRAY(SELECT ts.snapshot_id FROM transfer_sources ts WHERE ts.transfer_id = t.id ORDER BY ts.snapshot_id) AS evidence
                 FROM trace_edges e
                 JOIN transfers t ON t.id = e.transfer_id
                 JOIN transactions x ON x.id = t.transaction_id
                 JOIN addresses f ON f.id = t.from_address_id
                 JOIN addresses d ON d.id = t.to_address_id
                 JOIN assets s ON s.id = t.asset_id
                 LEFT JOIN addresses c ON c.id = s.contract_address_id
                 WHERE e.trace_job_id = {traceJobId}
                 ORDER BY t.block_time, x.tx_hash, t.kind, t.position
                 """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var edges = rows.Select(r => new TraceGraphEdge(
                r.TransferId, r.FromAddress, r.ToAddress, Enum.Parse<TransferKind>(r.Kind), r.Position, r.TxHash, r.BlockNumber,
                r.BlockTime, r.TokenContract, r.Symbol, r.Decimals is { } d ? (byte)d : null, Uint256.From(r.AmountRaw), r.Evidence))
            .ToList();
        return new TraceGraph(nodes, edges);
    }

    private sealed record EdgeRow(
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
}
