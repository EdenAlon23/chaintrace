using ChainTrace.Core.Chains;

namespace ChainTrace.Core.Tracing;

/// <summary>
/// A request to follow funds from one address or transaction, run in the background.
/// The parameters are frozen at creation: a trace is reproducible only if we know exactly what was asked.
/// </summary>
public sealed class TraceJob
{
    public const int MaxDepthLimit = 2;
    public const int MaxFanoutCap = 25;
    public const int MaxAttempts = 3;
    public const int MaxErrorLength = 500;

    private TraceJob()
    {
        SeedValue = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid RequestedBy { get; private set; }
    public short ChainId { get; private set; }
    public TraceSeedType SeedType { get; private set; }

    /// <summary>Lowercase address or transaction hash, already validated.</summary>
    public string SeedValue { get; private set; }

    public int MaxDepth { get; private set; }
    public int FanoutCap { get; private set; }
    public long? FromBlock { get; private set; }
    public long? ToBlock { get; private set; }
    public TraceJobStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public string? Error { get; private set; }

    /// <summary>
    /// True when the graph is known to be incomplete: the fan-out cap dropped counterparties or a
    /// data source hit its record limit. Reports must say so.
    /// </summary>
    public bool IsPartial { get; private set; }

    public int AddressesExpanded { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public static TraceJob Create(
        Guid requestedBy,
        TraceSeedType seedType,
        string seedValue,
        int maxDepth,
        int fanoutCap,
        long? fromBlock,
        long? toBlock,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(seedValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDepth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxDepth, MaxDepthLimit);
        ArgumentOutOfRangeException.ThrowIfLessThan(fanoutCap, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fanoutCap, MaxFanoutCap);
        if (fromBlock < 0 || toBlock < 0 || fromBlock > toBlock)
        {
            throw new ArgumentException("Block range must be non-negative and ordered.");
        }

        return new TraceJob
        {
            Id = Guid.CreateVersion7(now),
            RequestedBy = requestedBy,
            ChainId = KnownChains.EthereumId,
            SeedType = seedType,
            SeedValue = seedValue,
            MaxDepth = maxDepth,
            FanoutCap = fanoutCap,
            FromBlock = fromBlock,
            ToBlock = toBlock,
            Status = TraceJobStatus.Pending,
            CreatedAt = now.ToUniversalTime(),
        };
    }

    /// <summary>A Running job whose lease expired belongs to a worker that died; another may take it over.</summary>
    public bool IsClaimable(DateTimeOffset now) =>
        Attempts < MaxAttempts &&
        (Status == TraceJobStatus.Pending || (Status == TraceJobStatus.Running && LockedUntil <= now));

    public void Start(DateTimeOffset now, TimeSpan lease)
    {
        if (!IsClaimable(now))
        {
            throw new InvalidOperationException("Job is not claimable.");
        }

        Status = TraceJobStatus.Running;
        Attempts++;
        LockedUntil = now.ToUniversalTime() + lease;
        StartedAt ??= now.ToUniversalTime();
        Error = null;
    }

    /// <summary>Extends the lease while work progresses, so a long trace is not taken over by another worker.</summary>
    public void RenewLease(DateTimeOffset now, TimeSpan lease)
    {
        EnsureRunning();
        LockedUntil = now.ToUniversalTime() + lease;
    }

    public void RecordProgress(int addressesExpanded, bool partial)
    {
        AddressesExpanded = addressesExpanded;
        IsPartial |= partial;
    }

    public void Complete(DateTimeOffset now)
    {
        EnsureRunning();
        Status = TraceJobStatus.Completed;
        LockedUntil = null;
        CompletedAt = now.ToUniversalTime();
    }

    /// <summary>
    /// A failed attempt goes back to Pending while attempts remain (a re-run is safe: ingestion is
    /// idempotent), and becomes Failed for good after the last one. The message must not contain secrets.
    /// </summary>
    public void Fail(string error, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        EnsureRunning();
        Error = error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
        LockedUntil = null;
        if (Attempts < MaxAttempts)
        {
            Status = TraceJobStatus.Pending;
            return;
        }

        Status = TraceJobStatus.Failed;
        CompletedAt = now.ToUniversalTime();
    }

    /// <summary>Fails for good, without retries: for errors a retry cannot fix, such as an unknown seed.</summary>
    public void Abandon(string error, DateTimeOffset now)
    {
        Fail(error, now);
        if (Status == TraceJobStatus.Pending)
        {
            Status = TraceJobStatus.Failed;
            CompletedAt = now.ToUniversalTime();
        }
    }

    private void EnsureRunning()
    {
        if (Status != TraceJobStatus.Running)
        {
            throw new InvalidOperationException("Job is not running.");
        }
    }
}
