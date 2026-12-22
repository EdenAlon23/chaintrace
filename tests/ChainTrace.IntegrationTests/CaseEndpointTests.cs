using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ChainTrace.Core.ChainData;
using ChainTrace.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static ChainTrace.IntegrationTests.Infrastructure.AuthClient;
using static ChainTrace.IntegrationTests.Infrastructure.FakeChainDataClient;
using static ChainTrace.IntegrationTests.Infrastructure.TestApi;

namespace ChainTrace.IntegrationTests;

/// <summary>Cases, notes and evidence end to end on real PostgreSQL. SYNTHETIC chain data.</summary>
public partial class CaseEndpointTests(TraceApiFactory factory) : IClassFixture<TraceApiFactory>
{
    private static int nextBlock = 9000;

    private sealed record EvidenceJson(Guid Id, string Kind, string Reference, string Label, string ContentSha256);

    private sealed record CaseJson(Guid Id, string Number, string Title, string Description, string Status, string Version, List<EvidenceJson> Evidence);

    private sealed record NoteJson(Guid Id, string Body, Guid? CorrectsNoteId);

    private sealed record NotesPage(List<NoteJson> Items, string? NextCursor);

    private sealed record CasesPage(List<CaseJson> Items, string? NextCursor);

    private static int Block() => Interlocked.Add(ref nextBlock, 100);

    [Fact]
    public async Task Opening_a_case_gives_a_case_number_and_an_etag()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/cases", token, new { title = "Ransomware payout", description = "Victim paid 2 ETH" }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var item = (await response.Content.ReadFromJsonAsync<CaseJson>(Json))!;
        Assert.Matches(CaseNumber(), item.Number);
        Assert.Equal("Open", item.Status);
        Assert.Equal($"\"{item.Version}\"", response.Headers.ETag?.Tag);
    }

    [Fact]
    public async Task Edits_need_the_current_etag()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var item = await OpenCaseAsync(client, token);

        using (var missing = await client.SendAsync(Authorized(HttpMethod.Patch, $"/api/v1/cases/{item.Id}", token, new { title = "x" })))
        {
            Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        }

        CaseJson updated;
        using (var first = await PatchAsync(client, token, item.Id, item.Version, new { title = "Renamed" }))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            updated = (await first.Content.ReadFromJsonAsync<CaseJson>(Json))!;
        }

        Assert.Equal("Renamed", updated.Title);
        Assert.NotEqual(item.Version, updated.Version);

        // A second investigator still holding the old ETag must not overwrite the rename.
        using (var stale = await PatchAsync(client, token, item.Id, item.Version, new { title = "Lost update" }))
        {
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        }

        var current = await GetAsync<CaseJson>(client, token, $"/api/v1/cases/{item.Id}");
        Assert.Equal("Renamed", current.Title);
    }

    [Fact]
    public async Task Notes_are_append_only_and_corrections_point_at_what_they_correct()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var item = await OpenCaseAsync(client, token);
        var other = await OpenCaseAsync(client, token);

        var original = await AddNoteAsync(client, token, item.Id, new { body = "Victim sent 5 ETH" });
        var correction = await AddNoteAsync(client, token, item.Id, new { body = "Correction: 0.5 ETH", correctsNoteId = original.Id });
        Assert.Equal(original.Id, correction.CorrectsNoteId);

        var notes = await GetAsync<NotesPage>(client, token, $"/api/v1/cases/{item.Id}/notes");
        Assert.Equal(["Victim sent 5 ETH", "Correction: 0.5 ETH"], notes.Items.Select(n => n.Body));

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{other.Id}/notes", token,
            new { body = "wrong case", correctsNoteId = original.Id }));

        // The database refuses edits and deletes, whatever code path tries them.
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChainTrace.Data.ChainTraceDbContext>();
        var update = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE case_notes SET body = 'rewritten' WHERE id = {original.Id}"));
        Assert.Contains("append-only", update.MessageText, StringComparison.Ordinal);
        await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM case_notes WHERE id = {original.Id}"));
    }

    [Fact]
    public async Task A_closed_case_takes_no_notes_until_reopened()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var item = await OpenCaseAsync(client, token);
        using (var close = await PatchAsync(client, token, item.Id, item.Version, new { status = "Closed" }))
        {
            Assert.Equal(HttpStatusCode.OK, close.StatusCode);
        }

        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{item.Id}/notes", token, new { body = "late" }));
    }

    [Fact]
    public async Task Pinned_evidence_is_frozen_and_its_hash_can_be_checked_by_anyone()
    {
        var b = Block();
        string seed = Address(b), next = Address(b + 1);
        var txIndex = factory.Chain.Edges.Count;
        factory.Chain.Edges.Add(new(seed, next, TransferKind.Native, 42));

        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var traceId = await TraceAsync(factory, client, token, seed, maxDepth: 1);
        var item = await OpenCaseAsync(client, token);

        var trace = await PinAsync(client, token, item.Id, new { kind = "Trace", reference = traceId.ToString(), label = "1-hop trace" });
        var again = await PinAsync(client, token, item.Id, new { kind = "Trace", reference = traceId.ToString(), label = "same trace" });
        var address = await PinAsync(client, token, item.Id, new { kind = "Address", reference = seed, label = "Suspect wallet" });
        var tx = await PinAsync(client, token, item.Id, new { kind = "Transaction", reference = TxOf(txIndex), label = "Payout" });

        // The same unchanged data gives the same hash; a later difference would prove a change.
        Assert.Equal(trace.ContentSha256, again.ContentSha256);
        Assert.NotEqual(trace.ContentSha256, address.ContentSha256);

        foreach (var pinned in new[] { trace, address, tx })
        {
            using var content = await client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/cases/{item.Id}/evidence/{pinned.Id}/content", token));
            Assert.Equal(HttpStatusCode.OK, content.StatusCode);
            var bytes = await content.Content.ReadAsByteArrayAsync();
            Assert.Equal(pinned.ContentSha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
            Assert.Equal(pinned.ContentSha256, content.Headers.GetValues("X-Content-SHA256").Single());
        }

        var detail = await GetAsync<CaseJson>(client, token, $"/api/v1/cases/{item.Id}");
        Assert.Equal([traceId.ToString(), traceId.ToString(), seed, TxOf(txIndex)], detail.Evidence.Select(e => e.Reference));
    }

    [Fact]
    public async Task Only_completed_and_visible_items_can_be_pinned()
    {
        using var client = factory.CreateHttpsClient();
        var admin = await AdminTokenAsync(client);
        var investigator = await NewInvestigatorAsync(client, admin);
        var item = await OpenCaseAsync(client, investigator);

        // Queued but not run: still changing, so not evidence yet.
        using var queued = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/traces", investigator, new { seed = Address(Block()), maxDepth = 1 }));
        var pendingId = (await queued.Content.ReadFromJsonAsync<EvidenceJson>(Json))!.Id;
        Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{item.Id}/evidence", investigator,
            new { kind = "Trace", reference = pendingId.ToString(), label = "x" }));

        // Someone else's trace cannot be pulled into my case.
        var adminTrace = await TraceAsync(factory, client, admin, Address(Block()), maxDepth: 1);
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{item.Id}/evidence", investigator,
            new { kind = "Trace", reference = adminTrace.ToString(), label = "x" }));

        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{item.Id}/evidence", investigator,
            new { kind = "Address", reference = Address(Block() + 77), label = "never collected" }));
    }

    [Fact]
    public async Task Cases_are_private_to_their_owner_and_admins()
    {
        using var client = factory.CreateHttpsClient();
        var admin = await AdminTokenAsync(client);
        var owner = await NewInvestigatorAsync(client, admin);
        var stranger = await NewInvestigatorAsync(client, admin);
        var item = await OpenCaseAsync(client, owner);

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Get, $"/api/v1/cases/{item.Id}", stranger));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Post, $"/api/v1/cases/{item.Id}/notes", stranger, new { body = "hi" }));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Get, $"/api/v1/cases/{item.Id}/notes", stranger));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(client, HttpMethod.Get, $"/api/v1/cases/{item.Id}", admin));

        var strangersList = await GetAsync<CasesPage>(client, stranger, "/api/v1/cases");
        Assert.DoesNotContain(strangersList.Items, c => c.Id == item.Id);
        var ownersList = await GetAsync<CasesPage>(client, owner, "/api/v1/cases");
        Assert.Equal(item.Id, Assert.Single(ownersList.Items).Id);
    }

    [Fact]
    public async Task Case_list_pages_newest_first()
    {
        using var client = factory.CreateHttpsClient();
        var admin = await AdminTokenAsync(client);
        var owner = await NewInvestigatorAsync(client, admin);
        var opened = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            opened.Add((await OpenCaseAsync(client, owner)).Id);
        }

        var first = await GetAsync<CasesPage>(client, owner, "/api/v1/cases?limit=2");
        var second = await GetAsync<CasesPage>(client, owner, $"/api/v1/cases?limit=2&cursor={first.NextCursor}");
        Assert.Equal(Enumerable.Reverse(opened), first.Items.Concat(second.Items).Select(c => c.Id));
        Assert.Null(second.NextCursor);
    }

    [Theory]
    [InlineData("""{"title":""}""")]
    [InlineData("""{"description":"no title"}""")]
    public async Task Invalid_cases_are_rejected(string body)
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        using var request = Authorized(HttpMethod.Post, "/api/v1/cases", token);
        request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [GeneratedRegex(@"^CT-\d{4}-\d{4,}$")]
    private static partial Regex CaseNumber();

    private static async Task<CaseJson> OpenCaseAsync(HttpClient client, string token)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/cases", token, new { title = "Case " + Guid.NewGuid().ToString("N")[..6] }));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CaseJson>(Json))!;
    }

    private static Task<HttpResponseMessage> PatchAsync(HttpClient client, string token, Guid id, string version, object body)
    {
        var request = Authorized(HttpMethod.Patch, $"/api/v1/cases/{id}", token, body);
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return client.SendAsync(request);
    }

    private static async Task<NoteJson> AddNoteAsync(HttpClient client, string token, Guid caseId, object body)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, $"/api/v1/cases/{caseId}/notes", token, body));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<NoteJson>(Json))!;
    }

    private static async Task<EvidenceJson> PinAsync(HttpClient client, string token, Guid caseId, object body)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, $"/api/v1/cases/{caseId}/evidence", token, body));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EvidenceJson>(Json))!;
    }
}
