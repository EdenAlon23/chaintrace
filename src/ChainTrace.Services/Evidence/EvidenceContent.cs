using System.Globalization;
using System.Text.Json.Nodes;
using ChainTrace.Core.Queries;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Services.Evidence;

/// <summary>
/// The frozen form of a pinned item. It holds data only, no pin time or user, so pinning the same
/// unchanged data twice gives the same hash, and a different hash later proves the data changed.
/// Field names are part of the evidence format: change them only with a new Schema version.
/// </summary>
public static class EvidenceContent
{
    public const string Schema = "chaintrace.evidence/1";

    public static byte[] ForTrace(TraceJob job, TraceGraph graph)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(graph);
        var trace = new JsonObject
        {
            ["id"] = job.Id.ToString(),
            ["seedType"] = job.SeedType.ToString(),
            ["seed"] = job.SeedValue,
            ["maxDepth"] = job.MaxDepth,
            ["fanoutCap"] = job.FanoutCap,
            ["fromBlock"] = job.FromBlock,
            ["toBlock"] = job.ToBlock,
            ["status"] = job.Status.ToString(),
            ["isPartial"] = job.IsPartial,
            ["completedAt"] = job.CompletedAt is { } done ? Time(done) : null,
        };
        var nodes = new JsonArray(graph.Nodes
            .Select(n => (JsonNode)new JsonObject { ["address"] = n.Address, ["depth"] = n.Depth, ["isContract"] = n.IsContract })
            .ToArray());
        return CanonicalJson.Serialize(new JsonObject
        {
            ["schema"] = Schema,
            ["kind"] = "trace",
            ["trace"] = trace,
            ["nodes"] = nodes,
            ["edges"] = Edges(graph.Edges),
        });
    }

    public static byte[] ForAddress(AddressSummary address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return CanonicalJson.Serialize(new JsonObject
        {
            ["schema"] = Schema,
            ["kind"] = "address",
            ["address"] = new JsonObject
            {
                ["address"] = address.Address,
                ["isContract"] = address.IsContract,
                ["firstSeenAt"] = address.FirstSeenAt is { } first ? Time(first) : null,
                ["lastSeenAt"] = address.LastSeenAt is { } last ? Time(last) : null,
            },
            ["totals"] = new JsonArray(address.Totals.Select(t => (JsonNode)new JsonObject
            {
                ["tokenContract"] = t.TokenContract,
                ["symbol"] = t.Symbol,
                ["decimals"] = t.Decimals is { } d ? (int)d : null,
                ["transfersIn"] = t.TransfersIn,
                ["transfersOut"] = t.TransfersOut,
                ["receivedRaw"] = t.ReceivedRaw,
                ["sentRaw"] = t.SentRaw,
            }).ToArray()),
        });
    }

    public static byte[] ForTransaction(TransactionDetail tx)
    {
        ArgumentNullException.ThrowIfNull(tx);
        return CanonicalJson.Serialize(new JsonObject
        {
            ["schema"] = Schema,
            ["kind"] = "transaction",
            ["transaction"] = new JsonObject
            {
                ["hash"] = tx.Hash,
                ["blockNumber"] = tx.BlockNumber,
                ["blockTime"] = Time(tx.BlockTime),
                ["from"] = tx.From,
                ["to"] = tx.To,
                ["valueWei"] = tx.ValueWei?.ToString(),
                ["feeWei"] = tx.FeeWei?.ToString(),
                ["status"] = tx.Status?.ToString(),
            },
            ["transfers"] = Edges(tx.Transfers),
        });
    }

    /// <summary>ISO 8601 UTC with only as many fraction digits as needed, so equal instants give equal text.</summary>
    public static string Time(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture);

    private static JsonArray Edges(IEnumerable<TraceGraphEdge> edges) =>
        new(edges.Select(e => (JsonNode)new JsonObject
        {
            ["transferId"] = e.TransferId,
            ["from"] = e.From,
            ["to"] = e.To,
            ["kind"] = e.Kind.ToString(),
            ["position"] = e.Position,
            ["txHash"] = e.TxHash,
            ["blockNumber"] = e.BlockNumber,
            ["blockTime"] = Time(e.BlockTime),
            ["tokenContract"] = e.TokenContract,
            ["symbol"] = e.Symbol,
            ["decimals"] = e.Decimals is { } d ? (int)d : null,
            ["amountRaw"] = e.Amount.ToString(),
            ["evidence"] = new JsonArray(e.EvidenceSnapshotIds.Select(id => (JsonNode)id.ToString()).ToArray()),
        }).ToArray());
}
