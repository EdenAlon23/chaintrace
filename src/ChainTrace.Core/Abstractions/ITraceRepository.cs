using ChainTrace.Core.Tracing;

namespace ChainTrace.Core.Abstractions;

public interface ITraceRepository
{
    void Add(TraceJob job);

    Task<TraceJob?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Atomically claims the oldest claimable job (FOR UPDATE SKIP LOCKED) and starts it, so two
    /// workers never run the same job and neither waits for the other.
    /// </summary>
    Task<TraceJob?> ClaimNextAsync(DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>Adds nodes and edges; ones already in the trace are ignored, so a retried job is safe.</summary>
    Task AddGraphAsync(IReadOnlyCollection<TraceNode> nodes, IReadOnlyCollection<TraceEdge> edges, CancellationToken cancellationToken);

    Task<TraceGraph> GetGraphAsync(Guid traceJobId, CancellationToken cancellationToken);
}
