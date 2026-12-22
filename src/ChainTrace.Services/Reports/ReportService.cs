using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Primitives;
using ChainTrace.Core.Reports;
using ChainTrace.Services.Cases;
using ChainTrace.Services.Tracing;

namespace ChainTrace.Services.Reports;

/// <summary>What verify found. Each check answers one question a court might ask.</summary>
public sealed record ReportVerification(
    Guid ReportId,
    // The stored data still hashes to the recorded data_sha256.
    bool DataHashMatches,
    // The stored PDF still hashes to the recorded pdf_sha256.
    bool PdfHashMatches,
    // Rendering the stored data again gives the very same PDF bytes.
    bool PdfReproducible,
    // The data rebuilt from today's notes, evidence and source responses.
    string RecomputedDataSha256,
    // The case records the report cites are unchanged since it was issued.
    bool RecordsUnchanged,
    // Ids of notes, evidence or source responses that differ or are gone.
    IReadOnlyList<Guid> ChangedRecords)
{
    public bool Valid => DataHashMatches && PdfHashMatches && PdfReproducible && RecordsUnchanged;
}

/// <summary>
/// Issues and checks case reports. A report is drawn from the same repositories the screens use,
/// so the PDF cannot say something the case page does not. Visibility follows the case.
/// </summary>
public sealed class ReportService(
    CaseService cases,
    ICaseRepository caseRecords,
    IReportRepository reports,
    IReportRenderer renderer,
    IUnitOfWork unitOfWork,
    TimeProvider time)
{
    public async Task<ReportSummary?> GenerateAsync(Caller caller, Guid caseId, string language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!CaseReport.IsSupportedLanguage(language))
        {
            throw new ArgumentException("Language must be \"en\" or \"he\".", nameof(language));
        }

        var item = await cases.FindVisibleAsync(caller, caseId, cancellationToken).ConfigureAwait(false);
        if (item is null)
        {
            return null;
        }

        // Postgres keeps microseconds; trimming here makes the stored time equal the printed one.
        var now = TruncateToMicroseconds(time.GetUtcNow());
        var inputs = await LoadInputsAsync(item.Id, null, cancellationToken).ConfigureAwait(false);
        var people = inputs.Notes.Select(n => n.AuthorId)
            .Concat(inputs.Evidence.Select(e => e.AddedBy))
            .Append(item.CreatedBy)
            .Append(caller.UserId);
        var names = await reports.DisplayNamesAsync(people, cancellationToken).ConfigureAwait(false);

        var id = CaseReport.NewId(now);
        var data = ReportData.Build(
            id, language, renderer.TemplateVersion, now, caller.UserId, inputs, user => names.TryGetValue(user, out var name) ? name : string.Empty);
        var pdf = renderer.Render(data);
        var report = CaseReport.Issue(id, item, caller.UserId, now, language, renderer.TemplateVersion, data, pdf);
        reports.Add(report);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Summary(report);
    }

    public async Task<IReadOnlyList<ReportSummary>?> ListAsync(Caller caller, Guid caseId, CancellationToken cancellationToken)
    {
        var item = await cases.FindVisibleAsync(caller, caseId, cancellationToken).ConfigureAwait(false);
        return item is null ? null : await reports.ListAsync(item.Id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The report with its bytes, or null if it does not exist or the caller cannot see its case.</summary>
    public async Task<CaseReport?> FindVisibleAsync(Caller caller, Guid reportId, CancellationToken cancellationToken)
    {
        var report = await reports.FindAsync(reportId, cancellationToken).ConfigureAwait(false);
        if (report is null)
        {
            return null;
        }

        return await cases.FindVisibleAsync(caller, report.CaseId, cancellationToken).ConfigureAwait(false) is null ? null : report;
    }

    /// <summary>"Someone handed me this PDF: did we issue it?" Looked up by the file's SHA-256.</summary>
    public async Task<ReportSummary?> FindByPdfHashAsync(Caller caller, byte[] pdfSha256, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdfSha256);
        if (!Sha256Digest.IsValid(pdfSha256))
        {
            throw new ArgumentException("A SHA-256 is 64 hex characters.", nameof(pdfSha256));
        }

        var summary = await reports.FindByPdfSha256Async(pdfSha256, cancellationToken).ConfigureAwait(false);
        if (summary is null)
        {
            return null;
        }

        return await cases.FindVisibleAsync(caller, summary.CaseId, cancellationToken).ConfigureAwait(false) is null ? null : summary;
    }

    public async Task<ReportVerification?> VerifyAsync(Caller caller, Guid reportId, CancellationToken cancellationToken)
    {
        var report = await FindVisibleAsync(caller, reportId, cancellationToken).ConfigureAwait(false);
        if (report is null)
        {
            return null;
        }

        var dataMatches = Sha256Digest.Matches(report.Data, report.DataSha256);
        var pdfMatches = Sha256Digest.Matches(report.Pdf, report.PdfSha256);
        // Re-rendering only means something with the template that drew the original.
        var reproducible = report.TemplateVersion == renderer.TemplateVersion
            && Sha256Digest.Matches(renderer.Render(report.Data), report.PdfSha256);

        var covered = ReportData.CoveredIds(report.Data);
        var current = await LoadInputsAsync(report.CaseId, covered, cancellationToken).ConfigureAwait(false);
        var rebuilt = ReportData.Rebuild(report.Data, current);
        var recomputed = Sha256Digest.Compute(rebuilt);
        var unchanged = Sha256Digest.Matches(rebuilt, report.DataSha256);

        return new ReportVerification(
            report.Id,
            dataMatches,
            pdfMatches,
            reproducible,
            Sha256Digest.ToHex(recomputed),
            unchanged,
            unchanged ? [] : ReportDiff.ChangedRecords(report.Data, rebuilt));
    }

    /// <summary>
    /// Loads notes, evidence and their source responses. With <paramref name="only"/>, keeps just
    /// the records an issued report covered, so later additions to the case do not count as changes.
    /// </summary>
    private async Task<ReportInputs> LoadInputsAsync(
        Guid caseId, (HashSet<Guid> Notes, HashSet<Guid> Evidence)? only, CancellationToken cancellationToken)
    {
        var item = await caseRecords.FindAsync(caseId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The case of a report is missing.");
        var (notes, evidence) = await reports.LoadCaseContentAsync(caseId, cancellationToken).ConfigureAwait(false);
        if (only is { } covered)
        {
            notes = notes.Where(n => covered.Notes.Contains(n.Id)).ToList();
            evidence = evidence.Where(e => covered.Evidence.Contains(e.Id)).ToList();
        }

        var references = (await caseRecords.ListEvidenceAsync(caseId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(e => e.Id, e => e.Reference);
        var sources = await reports.SnapshotsAsync(ReportData.CitedSnapshots(evidence), cancellationToken).ConfigureAwait(false);
        return new ReportInputs(item, notes, evidence, references, sources);
    }

    private static DateTimeOffset TruncateToMicroseconds(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);

    private static ReportSummary Summary(CaseReport r) =>
        new(r.Id, r.CaseId, r.GeneratedBy, r.GeneratedAt, r.Language, r.TemplateVersion, r.DataSha256, r.PdfSha256);
}
