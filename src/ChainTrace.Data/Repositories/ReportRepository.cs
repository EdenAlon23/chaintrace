using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Cases;
using ChainTrace.Core.Reports;
using Microsoft.EntityFrameworkCore;

namespace ChainTrace.Data.Repositories;

internal sealed class ReportRepository(ChainTraceDbContext context) : IReportRepository
{
    public void Add(CaseReport report) => context.Reports.Add(report);

    public Task<CaseReport?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.Reports.AsNoTracking().SingleOrDefaultAsync(report => report.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ReportSummary>> ListAsync(Guid caseId, CancellationToken cancellationToken) =>
        await Summaries(context.Reports.Where(report => report.CaseId == caseId).OrderByDescending(report => report.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<ReportSummary?> FindByPdfSha256Async(byte[] pdfSha256, CancellationToken cancellationToken) =>
        Summaries(context.Reports.Where(report => report.PdfSha256 == pdfSha256)).SingleOrDefaultAsync(cancellationToken);

    public async Task<(IReadOnlyList<CaseNote> Notes, IReadOnlyList<CaseEvidence> Evidence)> LoadCaseContentAsync(
        Guid caseId, CancellationToken cancellationToken)
    {
        var notes = await context.CaseNotes.AsNoTracking()
            .Where(note => note.CaseId == caseId)
            .OrderBy(note => note.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var evidence = await context.CaseEvidence.AsNoTracking()
            .Where(item => item.CaseId == caseId)
            .OrderBy(item => item.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return (notes, evidence);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> DisplayNamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        return await context.Users.AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SnapshotReference>> SnapshotsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var array = ids.ToArray();
        // sha256() of the stored bytes, not the recorded raw_sha256: the report states what is held now.
        return await context.Database
            .SqlQuery<SnapshotReference>(
                $"""
                 SELECT id, source, endpoint, request_canonical, http_status, fetched_at, collector_version,
                        sha256(response_raw) AS raw_sha256
                 FROM fetch_snapshots
                 WHERE id = ANY({array})
                 ORDER BY id
                 """)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Leaves out the data and PDF bytes, which can be megabytes per report.
    private static IQueryable<ReportSummary> Summaries(IQueryable<CaseReport> reports) =>
        reports.AsNoTracking().Select(report => new ReportSummary(
            report.Id, report.CaseId, report.GeneratedBy, report.GeneratedAt, report.Language, report.TemplateVersion,
            report.DataSha256, report.PdfSha256));
}
