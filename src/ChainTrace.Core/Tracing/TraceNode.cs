namespace ChainTrace.Core.Tracing;

/// <summary>An address that belongs to a trace's graph, at its hop distance from the seed.</summary>
public sealed class TraceNode
{
    public TraceNode(Guid traceJobId, long addressId, int depth)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        TraceJobId = traceJobId;
        AddressId = addressId;
        Depth = depth;
    }

    public Guid TraceJobId { get; private set; }
    public long AddressId { get; private set; }
    public int Depth { get; private set; }
}
