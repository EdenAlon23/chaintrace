namespace ChainTrace.Core.Evidence;

/// <summary>Links a graph edge to a snapshot that proves it. Many-to-many: one edge can be seen in several fetches.</summary>
public sealed class TransferSource
{
    public TransferSource(long transferId, Guid snapshotId)
    {
        TransferId = transferId;
        SnapshotId = snapshotId;
    }

    public long TransferId { get; private set; }
    public Guid SnapshotId { get; private set; }
}
