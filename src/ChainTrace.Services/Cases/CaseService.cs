using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Cases;
using ChainTrace.Core.Identity;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Tracing;
using ChainTrace.Services.Evidence;
using ChainTrace.Services.Tracing;

namespace ChainTrace.Services.Cases;

public sealed record CaseChanges(string? Title, string? Description, CaseStatus? Status);

public sealed record CaseDetails(CaseFile Case, IReadOnlyList<EvidenceSummary> Evidence);

/// <summary>
/// Cases belong to whoever opened them; admins see all. Phase 3 adds case membership. Every method
/// returns null for a case the caller may not see, so the API answers 404 and never confirms that
/// an id exists.
/// </summary>
public sealed class CaseService(
    ICaseRepository cases,
    ITraceRepository traces,
    IChainQueryRepository chain,
    IUnitOfWork unitOfWork,
    TimeProvider time)
{
    public async Task<CaseFile> OpenAsync(Caller caller, string title, string? description, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var sequence = await cases.NextNumberAsync(cancellationToken).ConfigureAwait(false);
        var item = CaseFile.Open(caller.UserId, sequence, title, description, time.GetUtcNow());
        cases.Add(item);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return item;
    }

    public Task<IReadOnlyList<CaseFile>> ListAsync(Caller caller, CaseStatus? status, Guid? before, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var owner = caller.Role == UserRole.Admin ? (Guid?)null : caller.UserId;
        return cases.ListAsync(new CasePageQuery(owner, status, before, limit), cancellationToken);
    }

    public async Task<CaseFile?> FindVisibleAsync(Caller caller, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var item = await cases.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return item is not null && (item.CreatedBy == caller.UserId || caller.Role == UserRole.Admin) ? item : null;
    }

    public async Task<CaseDetails?> GetAsync(Caller caller, Guid id, CancellationToken cancellationToken)
    {
        var item = await FindVisibleAsync(caller, id, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return null;
        }

        return new CaseDetails(item, await cases.ListEvidenceAsync(item.Id, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Optimistic concurrency: the caller states the version it read (If-Match). A stale version, or
    /// a write that lands between our read and our save, throws <see cref="ConcurrencyConflictException"/>.
    /// </summary>
    public async Task<CaseFile?> UpdateAsync(Caller caller, Guid id, uint expectedVersion, CaseChanges changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var item = await FindVisibleAsync(caller, id, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return null;
        }

        if (item.Version != expectedVersion)
        {
            throw new ConcurrencyConflictException("The case was changed since you read it.");
        }

        item.Update(changes.Title, changes.Description, changes.Status, time.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return item;
    }

    public async Task<CaseNote?> AddNoteAsync(Caller caller, Guid caseId, string body, Guid? correctsNoteId, CancellationToken cancellationToken)
    {
        var item = await FindVisibleAsync(caller, caseId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return null;
        }

        CaseNote? corrected = null;
        if (correctsNoteId is { } noteId)
        {
            corrected = await cases.FindNoteAsync(item.Id, noteId, cancellationToken).ConfigureAwait(false)
                ?? throw new ArgumentException("correctsNoteId is not a note of this case.", nameof(correctsNoteId));
        }

        var note = CaseNote.Write(item, caller.UserId, body, corrected, time.GetUtcNow());
        cases.AddNote(note);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return note;
    }

    public async Task<IReadOnlyList<CaseNote>?> ListNotesAsync(Caller caller, Guid caseId, Guid? after, int limit, CancellationToken cancellationToken)
    {
        var item = await FindVisibleAsync(caller, caseId, cancellationToken).ConfigureAwait(false);
        return item is null ? null : await cases.ListNotesAsync(item.Id, after, limit, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Freezes the item as it is now: canonical JSON plus its SHA-256. Only finished traces can be
    /// pinned, since a running trace is still changing.
    /// </summary>
    public async Task<CaseEvidence?> PinAsync(
        Caller caller, Guid caseId, EvidenceKind kind, string reference, string label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var item = await FindVisibleAsync(caller, caseId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return null;
        }

        item.EnsureOpen();
        var now = time.GetUtcNow();
        CaseEvidence evidence;
        switch (kind)
        {
            case EvidenceKind.Trace:
                if (!Guid.TryParse(reference, out var traceId))
                {
                    throw new ArgumentException("A trace reference is the trace id.", nameof(reference));
                }

                var job = await traces.FindAsync(traceId, cancellationToken).ConfigureAwait(false);
                if (job is null || (job.RequestedBy != caller.UserId && caller.Role != UserRole.Admin))
                {
                    throw new ArgumentException("No such trace.", nameof(reference));
                }

                if (job.Status != TraceJobStatus.Completed)
                {
                    throw new CaseRuleException("Only a completed trace can be pinned: a running one is still changing.");
                }

                var graph = await traces.GetGraphAsync(job.Id, cancellationToken).ConfigureAwait(false);
                evidence = CaseEvidence.PinTrace(item, job.Id, label, EvidenceContent.ForTrace(job, graph), caller.UserId, now);
                break;

            case EvidenceKind.Address:
                if (!EthAddress.TryParse(reference, out var address))
                {
                    throw new ArgumentException("An address reference is 0x followed by 40 hex characters.", nameof(reference));
                }

                var summary = await chain.FindAddressAsync(address, cancellationToken).ConfigureAwait(false)
                    ?? throw new ArgumentException("No data is stored for this address yet. Trace it first.", nameof(reference));
                evidence = CaseEvidence.PinAddress(item, summary.Id, label, EvidenceContent.ForAddress(summary), caller.UserId, now);
                break;

            case EvidenceKind.Transaction:
                if (!TxHash.TryParse(reference, out var hash))
                {
                    throw new ArgumentException("A transaction reference is 0x followed by 64 hex characters.", nameof(reference));
                }

                var tx = await chain.FindTransactionAsync(hash, cancellationToken).ConfigureAwait(false)
                    ?? throw new ArgumentException("No data is stored for this transaction yet. Trace it first.", nameof(reference));
                evidence = CaseEvidence.PinTransaction(item, tx.Id, label, EvidenceContent.ForTransaction(tx), caller.UserId, now);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }

        cases.AddEvidence(evidence);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return evidence;
    }

    public async Task<CaseEvidence?> GetEvidenceAsync(Caller caller, Guid caseId, Guid evidenceId, CancellationToken cancellationToken)
    {
        var item = await FindVisibleAsync(caller, caseId, cancellationToken).ConfigureAwait(false);
        return item is null ? null : await cases.FindEvidenceAsync(item.Id, evidenceId, cancellationToken).ConfigureAwait(false);
    }
}
