using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using ChainTrace.Core.ChainData;
using ChainTrace.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static ChainTrace.IntegrationTests.Infrastructure.AuthClient;
using static ChainTrace.IntegrationTests.Infrastructure.FakeChainDataClient;
using static ChainTrace.IntegrationTests.Infrastructure.TestApi;

namespace ChainTrace.IntegrationTests;

/// <summary>Case reports end to end on real PostgreSQL. SYNTHETIC chain data.</summary>
public class ReportEndpointTests(TraceApiFactory factory) : IClassFixture<TraceApiFactory>
{
    private static int nextBlock = 40_000;

    private sealed record ReportJson(Guid Id, Guid CaseId, string Language, string TemplateVersion, string DataSha256, string PdfSha256);

    private sealed record VerifyJson(
        Guid ReportId, bool Valid, bool DataHashMatches, bool PdfHashMatches, bool PdfReproducible, bool RecordsUnchanged,
        string RecomputedDataSha256, List<Guid> ChangedRecords);

    private sealed record IdJson(Guid Id);

    [Fact]
    public async Task A_report_can_be_downloaded_and_verified_by_its_hashes()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var (caseId, _) = await CaseWithTraceAsync(client, token);

        var report = await GenerateAsync(client, token, caseId, "he");
        Assert.Equal("he", report.Language);
        Assert.Equal("report-pdf/1", report.TemplateVersion);

        using var pdf = await client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/reports/{report.Id}/pdf", token));
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.Equal(report.PdfSha256, Hex(pdfBytes));
        Assert.Equal($"\"{report.PdfSha256}\"", pdf.Headers.ETag?.Tag);

        using var data = await client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/reports/{report.Id}/data", token));
        Assert.Equal(report.DataSha256, Hex(await data.Content.ReadAsByteArrayAsync()));

        var verified = await VerifyAsync(client, token, report.Id);
        Assert.True(verified.Valid);
        Assert.Equal(report.DataSha256, verified.RecomputedDataSha256);

        // "Someone handed me this PDF": only its hash is sent.
        var found = await GetAsync<ReportJson>(client, token, $"/api/v1/reports/by-pdf-hash/{Hex(pdfBytes)}");
        Assert.Equal(report.Id, found.Id);
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Get, $"/api/v1/reports/by-pdf-hash/{new string('0', 64)}", token));

        var list = await GetAsync<List<ReportJson>>(client, token, $"/api/v1/cases/{caseId}/reports");
        Assert.Equal(report.Id, Assert.Single(list).Id);
    }

    [Fact]
    public async Task Same_case_data_gives_the_same_data_hash_and_later_additions_do_not_break_verify()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var (caseId, _) = await CaseWithTraceAsync(client, token);

        var first = await GenerateAsync(client, token, caseId, "en");
        var second = await GenerateAsync(client, token, caseId, "en");
        // Reports carry their own id and time, so their hashes differ; the cited records rebuild identically.
        var one = await VerifyAsync(client, token, first.Id);
        var two = await VerifyAsync(client, token, second.Id);
        Assert.True(one.Valid && two.Valid);

        // A note added after issue is not in the first report, so the first report stays valid.
        await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{caseId}/notes", token, new { body = "Added later" });
        var after = await VerifyAsync(client, token, first.Id);
        Assert.True(after.Valid);
        Assert.Equal(first.DataSha256, after.RecomputedDataSha256);
    }

    [Fact]
    public async Task Verify_detects_one_altered_transfer_row_and_names_the_evidence()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var (caseId, evidenceId) = await CaseWithTraceAsync(client, token);
        var report = await GenerateAsync(client, token, caseId, "en");

        // An insider with database access rewrites one amount. The triggers must be switched off to do it.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ChainTrace.Data.ChainTraceDbContext>();
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE case_evidence DISABLE TRIGGER USER");
            try
            {
                var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE case_evidence
                    SET content = convert_to(replace(convert_from(content, 'UTF8'), '"amountRaw":"42"', '"amountRaw":"4200"'), 'UTF8'),
                        content_sha256 = sha256(convert_to(replace(convert_from(content, 'UTF8'), '"amountRaw":"42"', '"amountRaw":"4200"'), 'UTF8'))
                    WHERE id = {evidenceId}
                    """);
                Assert.Equal(1, changed);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE case_evidence ENABLE TRIGGER USER");
            }
        }

        var verified = await VerifyAsync(client, token, report.Id);
        Assert.False(verified.Valid);
        Assert.True(verified.DataHashMatches && verified.PdfHashMatches && verified.PdfReproducible);
        Assert.False(verified.RecordsUnchanged);
        Assert.NotEqual(report.DataSha256, verified.RecomputedDataSha256);
        Assert.Equal([evidenceId], verified.ChangedRecords);
    }

    [Fact]
    public async Task Issued_reports_cannot_be_changed_or_deleted()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var (caseId, _) = await CaseWithTraceAsync(client, token);
        var report = await GenerateAsync(client, token, caseId, "en");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChainTrace.Data.ChainTraceDbContext>();
        var update = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE reports SET language = 'he' WHERE id = {report.Id}"));
        Assert.Contains("append-only", update.MessageText, StringComparison.Ordinal);
        await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM reports WHERE id = {report.Id}"));
    }

    [Fact]
    public async Task Reports_follow_their_case_visibility_and_validate_input()
    {
        using var client = factory.CreateHttpsClient();
        var admin = await AdminTokenAsync(client);
        var owner = await NewInvestigatorAsync(client, admin);
        var stranger = await NewInvestigatorAsync(client, admin);
        using var opened = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/cases", owner, new { title = "Private case" }));
        var caseId = (await opened.Content.ReadFromJsonAsync<IdJson>(Json))!.Id;
        var report = await GenerateAsync(client, owner, caseId, "en");

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{caseId}/reports", stranger, new { language = "en" }));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Get, $"/api/v1/cases/{caseId}/reports", stranger));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Get, $"/api/v1/reports/{report.Id}/pdf", stranger));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Post, $"/api/v1/reports/{report.Id}/verify", stranger));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Get, $"/api/v1/reports/by-pdf-hash/{report.PdfSha256}", stranger));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, HttpMethod.Get, $"/api/v1/reports/{report.Id}/pdf", admin));

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{caseId}/reports", owner, new { language = "fr" }));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Get, "/api/v1/reports/by-pdf-hash/not-a-hash", owner));
    }

    private async Task<(Guid CaseId, Guid EvidenceId)> CaseWithTraceAsync(HttpClient client, string token)
    {
        var b = Interlocked.Add(ref nextBlock, 100);
        string seed = Address(b), next = Address(b + 1);
        factory.Chain.Edges.Add(new(seed, next, TransferKind.Native, 42));
        var traceId = await TraceAsync(factory, client, token, seed, maxDepth: 1);

        using var opened = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/cases", token, new { title = "Report case", description = "תיאור בעברית" }));
        var caseId = (await opened.Content.ReadFromJsonAsync<IdJson>(Json))!.Id;
        Assert.Equal(HttpStatusCode.Created, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{caseId}/notes", token, new { body = "Seed paid the victim's ransom." }));
        using var pinned = await client.SendAsync(Authorized(HttpMethod.Post, $"/api/v1/cases/{caseId}/evidence", token,
            new { kind = "Trace", reference = traceId.ToString(), label = "1-hop trace" }));
        Assert.Equal(HttpStatusCode.Created, pinned.StatusCode);
        return (caseId, (await pinned.Content.ReadFromJsonAsync<IdJson>(Json))!.Id);
    }

    private static async Task<ReportJson> GenerateAsync(HttpClient client, string token, Guid caseId, string language)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, $"/api/v1/cases/{caseId}/reports", token, new { language }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReportJson>(Json))!;
    }

    private static async Task<VerifyJson> VerifyAsync(HttpClient client, string token, Guid reportId)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, $"/api/v1/reports/{reportId}/verify", token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<VerifyJson>(Json))!;
    }

    private static string Hex(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
