using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Cases;
using ChainTrace.Data.Configurations;
using Microsoft.EntityFrameworkCore;

namespace ChainTrace.Data.Repositories;

internal sealed class CaseRepository(ChainTraceDbContext context) : ICaseRepository
{
    public Task<long> NextNumberAsync(CancellationToken cancellationToken) =>
        context.Database
            .SqlQueryRaw<long>($"SELECT nextval('{CaseFileConfiguration.NumberSequence}') AS \"Value\"")
            .SingleAsync(cancellationToken);

    public void Add(CaseFile item) => context.Cases.Add(item);

    public void AddNote(CaseNote note) => context.CaseNotes.Add(note);

    public void AddEvidence(CaseEvidence evidence) => context.CaseEvidence.Add(evidence);

    public Task<CaseFile?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Cases.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CaseFile>> ListAsync(CasePageQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var cases = context.Cases.AsNoTracking();
        if (query.CreatedBy is { } owner)
        {
            cases = cases.Where(item => item.CreatedBy == owner);
        }

        if (query.Status is { } status)
        {
            cases = cases.Where(item => item.Status == status);
        }

        if (query.Before is { } before)
        {
            // UUIDv7 ids sort by creation time, and PostgreSQL compares uuid bytewise, so this is keyset paging.
            cases = cases.Where(item => item.Id.CompareTo(before) < 0);
        }

        return await cases.OrderByDescending(item => item.Id).Take(query.Limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<CaseNote?> FindNoteAsync(Guid caseId, Guid noteId, CancellationToken cancellationToken) =>
        context.CaseNotes.AsNoTracking().SingleOrDefaultAsync(note => note.CaseId == caseId && note.Id == noteId, cancellationToken);

    public async Task<IReadOnlyList<CaseNote>> ListNotesAsync(Guid caseId, Guid? after, int limit, CancellationToken cancellationToken)
    {
        var notes = context.CaseNotes.AsNoTracking().Where(note => note.CaseId == caseId);
        if (after is { } cursor)
        {
            notes = notes.Where(note => note.Id.CompareTo(cursor) > 0);
        }

        return await notes.OrderBy(note => note.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<EvidenceSummary>> ListEvidenceAsync(Guid caseId, CancellationToken cancellationToken)
    {
        var rows = await context.Database
            .SqlQuery<EvidenceRow>(
                $"""
                 SELECT e.id, e.kind, COALESCE(e.trace_job_id::text, a.address, x.tx_hash) AS reference, e.label,
                        e.content_sha256, e.added_by, e.added_at
                 FROM case_evidence e
                 LEFT JOIN addresses a ON a.id = e.address_id
                 LEFT JOIN transactions x ON x.id = e.transaction_id
                 WHERE e.case_id = {caseId}
                 ORDER BY e.id
                 """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows
            .Select(r => new EvidenceSummary(r.Id, Enum.Parse<EvidenceKind>(r.Kind), r.Reference, r.Label, r.ContentSha256, r.AddedBy, r.AddedAt))
            .ToList();
    }

    public Task<CaseEvidence?> FindEvidenceAsync(Guid caseId, Guid evidenceId, CancellationToken cancellationToken) =>
        context.CaseEvidence.AsNoTracking().SingleOrDefaultAsync(e => e.CaseId == caseId && e.Id == evidenceId, cancellationToken);

    private sealed record EvidenceRow(Guid Id, string Kind, string Reference, string Label, byte[] ContentSha256, Guid AddedBy, DateTimeOffset AddedAt);
}
