using ChainTrace.Core.Cases;
using ChainTrace.Core.Reports;

namespace ChainTrace.Core.Abstractions;

/// <summary>A report without its two byte payloads, for lists.</summary>
public sealed record ReportSummary(
    Guid Id,
    Guid CaseId,
    Guid GeneratedBy,
    DateTimeOffset GeneratedAt,
    string Language,
    string TemplateVersion,
    byte[] DataSha256,
    byte[] PdfSha256);

/// <summary>A raw source response a report cites; RawSha256 is computed from the bytes held now.</summary>
public sealed record SnapshotReference(
    Guid Id,
    string Source,
    string Endpoint,
    string RequestCanonical,
    int HttpStatus,
    DateTimeOffset FetchedAt,
    string CollectorVersion,
    byte[] RawSha256);

public interface IReportRepository
{
    void Add(CaseReport report);

    Task<CaseReport?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReportSummary>> ListAsync(Guid caseId, CancellationToken cancellationToken);

    Task<ReportSummary?> FindByPdfSha256Async(byte[] pdfSha256, CancellationToken cancellationToken);

    /// <summary>Every note and evidence item (with content) of a case, oldest first: what a report is built from.</summary>
    Task<(IReadOnlyList<CaseNote> Notes, IReadOnlyList<CaseEvidence> Evidence)> LoadCaseContentAsync(Guid caseId, CancellationToken cancellationToken);

    /// <summary>The source responses behind the given snapshot ids; unknown ids are left out.</summary>
    Task<IReadOnlyList<SnapshotReference>> SnapshotsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Display names for the given users; unknown ids are left out.</summary>
    Task<IReadOnlyDictionary<Guid, string>> DisplayNamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>Turns a report's canonical data into PDF bytes. Same data and template, same bytes.</summary>
public interface IReportRenderer
{
    string TemplateVersion { get; }

    byte[] Render(ReadOnlySpan<byte> reportData);
}
