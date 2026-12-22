using System.ComponentModel.DataAnnotations;
using ChainTrace.Core.Abstractions;
using ChainTrace.Core.Primitives;
using ChainTrace.Services.Reports;

namespace ChainTrace.Api.Contracts;

/// <summary>Language of the PDF: "en" or "he". The data hashed is the same shape in both.</summary>
public sealed record CreateReportRequest([Required, RegularExpression("^(en|he)$")] string Language);

public sealed record ReportDto(
    Guid Id,
    Guid CaseId,
    Guid GeneratedBy,
    DateTimeOffset GeneratedAt,
    string Language,
    string TemplateVersion,
    string DataSha256,
    string PdfSha256)
{
    public static ReportDto From(ReportSummary report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new ReportDto(
            report.Id, report.CaseId, report.GeneratedBy, report.GeneratedAt, report.Language, report.TemplateVersion,
            Sha256Digest.ToHex(report.DataSha256), Sha256Digest.ToHex(report.PdfSha256));
    }
}

/// <summary>Valid is true only when every check passed. ChangedRecords names what differs.</summary>
public sealed record ReportVerificationDto(
    Guid ReportId,
    bool Valid,
    bool DataHashMatches,
    bool PdfHashMatches,
    bool PdfReproducible,
    bool RecordsUnchanged,
    string RecomputedDataSha256,
    IReadOnlyList<Guid> ChangedRecords)
{
    public static ReportVerificationDto From(ReportVerification result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return new ReportVerificationDto(
            result.ReportId, result.Valid, result.DataHashMatches, result.PdfHashMatches, result.PdfReproducible,
            result.RecordsUnchanged, result.RecomputedDataSha256, result.ChangedRecords);
    }
}
