using ChainTrace.Api.Auth;
using ChainTrace.Api.Contracts;
using ChainTrace.Core.Primitives;
using ChainTrace.Services.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ChainTrace.Api.Controllers;

/// <summary>
/// Court-style case reports. A report is issued once and never changes: the PDF and the canonical
/// data it was drawn from are stored with their SHA-256s, and verify re-checks both. A report whose
/// case the caller may not see answers 404.
/// </summary>
[ApiController]
[Route("api/v1")]
[Authorize(Policy = AuthConstants.InvestigatorPolicy)]
public sealed class ReportsController(ReportService reports) : ControllerBase
{
    [HttpPost("cases/{id:guid}/reports")]
    [EnableRateLimiting(AuthConstants.ReportRateLimitPolicy)]
    public async Task<ActionResult<ReportDto>> Generate(Guid id, CreateReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var report = await reports.GenerateAsync(User.ToCaller(), id, request.Language, cancellationToken);
        return report is null ? NotFound() : CreatedAtAction(nameof(Pdf), new { id = report.Id }, ReportDto.From(report));
    }

    /// <summary>Newest first.</summary>
    [HttpGet("cases/{id:guid}/reports")]
    public async Task<ActionResult<IReadOnlyList<ReportDto>>> List(Guid id, CancellationToken cancellationToken)
    {
        var items = await reports.ListAsync(User.ToCaller(), id, cancellationToken);
        return items is null ? NotFound() : items.Select(ReportDto.From).ToList();
    }

    /// <summary>The PDF exactly as issued. sha256sum of the file equals X-Content-SHA256 and the ETag.</summary>
    [HttpGet("reports/{id:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Pdf(Guid id, CancellationToken cancellationToken)
    {
        var report = await reports.FindVisibleAsync(User.ToCaller(), id, cancellationToken);
        if (report is null)
        {
            return NotFound();
        }

        SetHashHeaders(report.PdfSha256);
        return File(report.Pdf, "application/pdf", $"chaintrace-report-{report.Id}.pdf");
    }

    /// <summary>The canonical JSON the PDF was drawn from. sha256sum of the body equals the report's dataSha256.</summary>
    [HttpGet("reports/{id:guid}/data")]
    [Produces("application/json")]
    public async Task<IActionResult> Data(Guid id, CancellationToken cancellationToken)
    {
        var report = await reports.FindVisibleAsync(User.ToCaller(), id, cancellationToken);
        if (report is null)
        {
            return NotFound();
        }

        SetHashHeaders(report.DataSha256);
        return File(report.Data, "application/json");
    }

    /// <summary>Re-checks the stored hashes, re-renders the PDF and rebuilds the data from today's records.</summary>
    [HttpPost("reports/{id:guid}/verify")]
    public async Task<ActionResult<ReportVerificationDto>> Verify(Guid id, CancellationToken cancellationToken)
    {
        var result = await reports.VerifyAsync(User.ToCaller(), id, cancellationToken);
        return result is null ? NotFound() : ReportVerificationDto.From(result);
    }

    /// <summary>"Did we issue this PDF?" Hash the file locally and send only the hash; the file never leaves the client.</summary>
    [HttpGet("reports/by-pdf-hash/{sha256}")]
    public async Task<ActionResult<ReportDto>> FindByPdfHash(string sha256, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sha256);
        if (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "A SHA-256 is 64 hex characters.");
        }

        var report = await reports.FindByPdfHashAsync(User.ToCaller(), Convert.FromHexString(sha256), cancellationToken);
        return report is null ? NotFound() : ReportDto.From(report);
    }

    private void SetHashHeaders(byte[] digest)
    {
        var hash = Sha256Digest.ToHex(digest);
        Response.Headers["X-Content-SHA256"] = hash;
        Response.Headers.ETag = $"\"{hash}\"";
    }
}
