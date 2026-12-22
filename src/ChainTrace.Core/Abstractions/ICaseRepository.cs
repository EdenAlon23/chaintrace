using ChainTrace.Core.Cases;

namespace ChainTrace.Core.Abstractions;

public sealed record CasePageQuery(Guid? CreatedBy, CaseStatus? Status, Guid? Before, int Limit);

public interface ICaseRepository
{
    /// <summary>Next value of the case-number sequence. Gaps are possible (rolled-back inserts); duplicates are not.</summary>
    Task<long> NextNumberAsync(CancellationToken cancellationToken);

    void Add(CaseFile item);

    void AddNote(CaseNote note);

    void AddEvidence(CaseEvidence evidence);

    Task<CaseFile?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Newest first; Before is the last id of the previous page (ids are time-ordered UUIDv7).</summary>
    Task<IReadOnlyList<CaseFile>> ListAsync(CasePageQuery query, CancellationToken cancellationToken);

    Task<CaseNote?> FindNoteAsync(Guid caseId, Guid noteId, CancellationToken cancellationToken);

    /// <summary>Oldest first, as a case file reads; After is the last id of the previous page.</summary>
    Task<IReadOnlyList<CaseNote>> ListNotesAsync(Guid caseId, Guid? after, int limit, CancellationToken cancellationToken);

    /// <summary>Evidence of a case without its content bytes, oldest first.</summary>
    Task<IReadOnlyList<EvidenceSummary>> ListEvidenceAsync(Guid caseId, CancellationToken cancellationToken);

    Task<CaseEvidence?> FindEvidenceAsync(Guid caseId, Guid evidenceId, CancellationToken cancellationToken);
}

public sealed record EvidenceSummary(
    Guid Id,
    EvidenceKind Kind,
    string Reference,
    string Label,
    byte[] ContentSha256,
    Guid AddedBy,
    DateTimeOffset AddedAt);
