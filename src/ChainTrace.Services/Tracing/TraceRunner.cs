using ChainTrace.Core.Abstractions;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Ingestion;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Tracing;
using Microsoft.Extensions.Options;

namespace ChainTrace.Services.Tracing;

/// <summary>The seed of a trace does not exist on chain. Retrying cannot help.</summary>
public sealed class TraceSeedNotFoundException(string message) : Exception(message);

/// <summary>
/// Breadth-first expansion from the seed, one hop at a time, up to the job's depth.
///
/// Each expanded address costs about four Etherscan calls, so the number of counterparties followed
/// per address is capped (fan-out cap). Counterparties are ranked deterministically (most transfers
/// first, then most recent, then address) so the same data always gives the same graph. Anything
/// the cap drops marks the trace as partial, which the report must state.
///
/// Every step is idempotent (upserts and ON CONFLICT DO NOTHING), so a job that dies half way can
/// simply be run again from the start.
/// </summary>
public sealed class TraceRunner(
    IChainDataClient chain,
    IChainDataStore store,
    ITraceRepository traces,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    IOptions<TracingOptions> options)
{
    public async Task RunAsync(TraceJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        var depthOf = new Dictionary<string, int>(StringComparer.Ordinal);
        var knownTokens = new HashSet<string>(StringComparer.Ordinal);
        var expanded = 0;
        var partial = false;
        List<string> frontier;

        if (job.SeedType == TraceSeedType.Address)
        {
            var ids = await store.EnsureAddressesAsync([job.SeedValue], cancellationToken).ConfigureAwait(false);
            depthOf[job.SeedValue] = 0;
            await traces.AddGraphAsync([new TraceNode(job.Id, ids[job.SeedValue], 0)], [], cancellationToken).ConfigureAwait(false);
            frontier = [job.SeedValue];
        }
        else
        {
            var batch = await chain.GetTransactionAsync(TxHash.Parse(job.SeedValue), cancellationToken).ConfigureAwait(false)
                ?? throw new TraceSeedNotFoundException("Transaction not found on chain.");
            var ingested = await store.IngestAsync(batch, cancellationToken).ConfigureAwait(false);
            Remember(batch, knownTokens);
            var participants = batch.Transfers.SelectMany(t => new[] { t.From.Value, t.To.Value })
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            if (participants.Count == 0)
            {
                // A transaction that moved nothing (failed, or zero value): its sender and recipient are the graph.
                participants = batch.Transactions.SelectMany(t => new[] { t.From.Value, t.To?.Value })
                    .OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            }

            if (participants.Count > job.FanoutCap)
            {
                partial = true;
                participants = participants.Take(job.FanoutCap).ToList();
            }

            var ids = await store.EnsureAddressesAsync(participants, cancellationToken).ConfigureAwait(false);
            foreach (var participant in participants)
            {
                depthOf[participant] = 0;
            }

            var edges = batch.Transfers.Select((t, i) => (t, i))
                .Where(x => depthOf.ContainsKey(x.t.From.Value) && depthOf.ContainsKey(x.t.To.Value))
                .Select(x => new TraceEdge(job.Id, ingested.TransferIds[x.i])).ToList();
            await traces.AddGraphAsync(participants.Select(p => new TraceNode(job.Id, ids[p], 0)).ToList(), edges, cancellationToken)
                .ConfigureAwait(false);
            partial |= batch.Truncated;
            await SaveProgressAsync(job, expanded, partial, cancellationToken).ConfigureAwait(false);
            frontier = participants;
        }

        for (var depth = 0; depth < job.MaxDepth; depth++)
        {
            var next = new List<string>();
            foreach (var address in frontier)
            {
                var batch = await chain.GetAddressActivityAsync(
                    EthAddress.Parse(address), job.FromBlock, job.ToBlock,
                    knownTokens.Select(EthAddress.Parse).ToList(), cancellationToken).ConfigureAwait(false);
                var ingested = await store.IngestAsync(batch, cancellationToken).ConfigureAwait(false);
                Remember(batch, knownTokens);

                var (chosen, dropped) = SelectCounterparties(address, batch.Transfers, job.FanoutCap);
                partial |= dropped || batch.Truncated;

                var newNodes = new List<TraceNode>();
                foreach (var counterparty in chosen.Where(c => !depthOf.ContainsKey(c)))
                {
                    depthOf[counterparty] = depth + 1;
                    next.Add(counterparty);
                    newNodes.Add(new TraceNode(job.Id, ingested.AddressIds[counterparty], depth + 1));
                }

                var followed = chosen.Append(address).ToHashSet(StringComparer.Ordinal);
                var edges = batch.Transfers.Select((t, i) => (t, i))
                    .Where(x => Touches(x.t, address) && followed.Contains(x.t.From.Value) && followed.Contains(x.t.To.Value))
                    .Select(x => new TraceEdge(job.Id, ingested.TransferIds[x.i]))
                    .ToList();

                await traces.AddGraphAsync(newNodes, edges, cancellationToken).ConfigureAwait(false);
                expanded++;
                await SaveProgressAsync(job, expanded, partial, cancellationToken).ConfigureAwait(false);
            }

            frontier = next;
        }

        job.Complete(time.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Counterparties of one address, best first, cut at the fan-out cap.</summary>
    public static (IReadOnlyList<string> Chosen, bool Dropped) SelectCounterparties(
        string address, IReadOnlyList<TransferData> transfers, int fanoutCap)
    {
        ArgumentNullException.ThrowIfNull(transfers);
        var ranked = transfers
            .Where(t => Touches(t, address))
            .Select(t => (Other: t.From.Value == address ? t.To.Value : t.From.Value, t.BlockTime))
            .Where(x => x.Other != address)
            .GroupBy(x => x.Other, StringComparer.Ordinal)
            .Select(g => (Address: g.Key, Count: g.Count(), Latest: g.Max(x => x.BlockTime)))
            .OrderByDescending(x => x.Count)
            .ThenByDescending(x => x.Latest)
            .ThenBy(x => x.Address, StringComparer.Ordinal)
            .Select(x => x.Address)
            .ToList();
        return (ranked.Take(fanoutCap).ToList(), ranked.Count > fanoutCap);
    }

    private static bool Touches(TransferData transfer, string address) =>
        transfer.From.Value == address || transfer.To.Value == address;

    private static void Remember(ChainDataBatch batch, HashSet<string> knownTokens)
    {
        foreach (var contract in batch.Transfers.Select(t => t.TokenContract?.Value).OfType<string>())
        {
            knownTokens.Add(contract);
        }
    }

    private async Task SaveProgressAsync(TraceJob job, int expanded, bool partial, CancellationToken cancellationToken)
    {
        job.RecordProgress(expanded, partial);
        job.RenewLease(time.GetUtcNow(), options.Value.Lease);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
