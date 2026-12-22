using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Identity;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Tracing;

namespace ChainTrace.Services.Tracing;

public sealed record TraceRequest(string Seed, int MaxDepth, int FanoutCap, long? FromBlock, long? ToBlock);

/// <summary>The caller, as the API layer knows them from the access token.</summary>
public sealed record Caller(Guid UserId, UserRole Role);

public sealed class TraceService(ITraceRepository traces, IUnitOfWork unitOfWork, TimeProvider time)
{
    /// <summary>Validates the seed (address or transaction hash) and queues the job.</summary>
    public async Task<TraceJob> CreateAsync(Caller caller, TraceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(request);
        var (type, value) = ParseSeed(request.Seed);
        var job = TraceJob.Create(
            caller.UserId, type, value, request.MaxDepth, request.FanoutCap, request.FromBlock, request.ToBlock, time.GetUtcNow());
        traces.Add(job);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return job;
    }

    /// <summary>
    /// Null both when the job does not exist and when the caller may not see it: answering 403 would
    /// confirm to an outsider that a trace with that id exists.
    /// </summary>
    public async Task<TraceJob?> FindVisibleAsync(Caller caller, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var job = await traces.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return job is not null && (job.RequestedBy == caller.UserId || caller.Role == UserRole.Admin) ? job : null;
    }

    public async Task<TraceGraph?> GetGraphAsync(Caller caller, Guid id, CancellationToken cancellationToken)
    {
        var job = await FindVisibleAsync(caller, id, cancellationToken).ConfigureAwait(false);
        return job is null ? null : await traces.GetGraphAsync(job.Id, cancellationToken).ConfigureAwait(false);
    }

    public static (TraceSeedType Type, string Value) ParseSeed(string? seed)
    {
        if (EthAddress.TryParse(seed, out var address))
        {
            return (TraceSeedType.Address, address.Value);
        }

        if (TxHash.TryParse(seed, out var hash))
        {
            return (TraceSeedType.Transaction, hash.Value);
        }

        throw new ArgumentException("Seed must be an Ethereum address (0x + 40 hex) or a transaction hash (0x + 64 hex).", nameof(seed));
    }
}
