namespace ChainTrace.Core.Tracing;

/// <summary>A stored transfer that belongs to a trace's graph.</summary>
public sealed class TraceEdge
{
    public TraceEdge(Guid traceJobId, long transferId)
    {
        TraceJobId = traceJobId;
        TransferId = transferId;
    }

    public Guid TraceJobId { get; private set; }
    public long TransferId { get; private set; }
}
