using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ChainTrace.Core.ChainData;
using ChainTrace.IntegrationTests.Infrastructure;
using ChainTrace.Services.ChainData;
using ChainTrace.Services.Tracing;
using Microsoft.Extensions.DependencyInjection;
using static ChainTrace.IntegrationTests.Infrastructure.AuthClient;
using static ChainTrace.IntegrationTests.Infrastructure.FakeChainDataClient;

namespace ChainTrace.IntegrationTests;

/// <summary>Trace API and pipeline end to end on real PostgreSQL, with a synthetic in-memory chain.</summary>
public class TraceEndpointTests(TraceApiFactory factory) : IClassFixture<TraceApiFactory>
{
    private static int nextSeed = 1000;

    private sealed record TraceJson(Guid Id, string Status, int Attempts, int AddressesExpanded, bool IsPartial, string? Error, string Seed);

    private sealed record NodeJson(string Address, int Depth);

    private sealed record EdgeJson(long Id, string From, string To, string Kind, string Position, string TxHash, string AmountRaw, string? Symbol, List<Guid> Evidence);

    private sealed record GraphJson(Guid TraceId, string Status, bool IsPartial, List<NodeJson> Nodes, List<EdgeJson> Edges);

    /// <summary>Each test gets its own addresses, so tests sharing one database cannot see each other's graph.</summary>
    private static int Block() => Interlocked.Add(ref nextSeed, 100);

    [Fact]
    public async Task Two_hop_trace_builds_the_expected_graph_with_evidence()
    {
        var b = Block();
        string a = Address(b), x = Address(b + 1), y = Address(b + 2), z = Address(b + 3), token = Address(b + 50);
        factory.Chain.Edges.AddRange([
            new(a, x, TransferKind.Native, 5_000),
            new(y, a, TransferKind.Erc20, 7, token),
            new(x, z, TransferKind.Native, 4_000),
            new(z, Address(b + 4), TransferKind.Native, 1), // three hops away: must not appear
        ]);

        using var client = factory.CreateHttpsClient();
        var token1 = await AdminTokenAsync(client);
        var created = await CreateTraceAsync(client, token1, a, maxDepth: 2);
        Assert.Equal("Pending", created.Status);

        await RunAllJobsAsync();
        var job = await GetAsync<TraceJson>(client, token1, $"/api/v1/traces/{created.Id}");
        Assert.Equal("Completed", job.Status);
        Assert.False(job.IsPartial);
        Assert.Equal(3, job.AddressesExpanded); // a, then x and y

        var graph = await GetAsync<GraphJson>(client, token1, $"/api/v1/traces/{created.Id}/graph");
        Assert.Equal(
            [(a, 0), (x, 1), (y, 1), (z, 2)],
            graph.Nodes.Select(n => (n.Address, n.Depth)).OrderBy(n => n.Depth).ThenBy(n => n.Address, StringComparer.Ordinal).ToList());
        Assert.Equal(3, graph.Edges.Count);
        Assert.All(graph.Edges, edge => Assert.NotEmpty(edge.Evidence));
        var tokenEdge = Assert.Single(graph.Edges, e => e.Kind == "Erc20");
        Assert.Equal(("7", "TST", "log:0"), (tokenEdge.AmountRaw, tokenEdge.Symbol, tokenEdge.Position));
    }

    [Fact]
    public async Task Fan_out_cap_keeps_the_busiest_counterparties_and_marks_the_trace_partial()
    {
        var b = Block();
        var seed = Address(b);
        for (var i = 1; i <= 5; i++)
        {
            for (var repeat = 0; repeat < i; repeat++) // counterparty i has i transfers
            {
                factory.Chain.Edges.Add(new(seed, Address(b + i), TransferKind.Native, 10 + repeat));
            }
        }

        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var created = await CreateTraceAsync(client, token, seed, maxDepth: 1, fanoutCap: 2);
        await RunAllJobsAsync();

        var graph = await GetAsync<GraphJson>(client, token, $"/api/v1/traces/{created.Id}/graph");
        Assert.True(graph.IsPartial);
        Assert.Equal([Address(b + 4), Address(b + 5)], graph.Nodes.Where(n => n.Depth == 1).Select(n => n.Address).Order(StringComparer.Ordinal));
        Assert.Equal(9, graph.Edges.Count); // 4 + 5 transfers to the two kept counterparties
    }

    [Fact]
    public async Task Transaction_seed_starts_from_its_participants()
    {
        var b = Block();
        factory.Chain.Edges.Add(new(Address(b), Address(b + 1), TransferKind.Native, 99));
        var seedTx = TxOf(factory.Chain.Edges.Count - 1);

        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var created = await CreateTraceAsync(client, token, seedTx, maxDepth: 1);
        await RunAllJobsAsync();

        var graph = await GetAsync<GraphJson>(client, token, $"/api/v1/traces/{created.Id}/graph");
        Assert.Equal("Completed", graph.Status);
        Assert.Equal([Address(b), Address(b + 1)], graph.Nodes.Where(n => n.Depth == 0).Select(n => n.Address).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Unknown_transaction_seed_fails_without_retrying()
    {
        var missing = "0x" + new string('e', 63) + "1";
        factory.Chain.MissingTransactions.Add(missing);
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        var created = await CreateTraceAsync(client, token, missing, maxDepth: 1);
        await RunAllJobsAsync();

        var job = await GetAsync<TraceJson>(client, token, $"/api/v1/traces/{created.Id}");
        Assert.Equal(("Failed", 1), (job.Status, job.Attempts));
        Assert.Contains("not found", job.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Upstream_failure_is_retried_then_fails_with_a_safe_message()
    {
        var b = Block();
        var seed = Address(b);
        factory.Chain.FailFor = address => address == seed ? new ChainDataUnavailableException("Analytics service answered 503: Etherscan busy") : null;
        try
        {
            using var client = factory.CreateHttpsClient();
            var token = await AdminTokenAsync(client);
            var created = await CreateTraceAsync(client, token, seed, maxDepth: 1);
            await RunAllJobsAsync();

            var job = await GetAsync<TraceJson>(client, token, $"/api/v1/traces/{created.Id}");
            Assert.Equal(("Failed", 3), (job.Status, job.Attempts));
            Assert.Equal("Analytics service answered 503: Etherscan busy", job.Error);
        }
        finally
        {
            factory.Chain.FailFor = _ => null;
        }
    }

    [Fact]
    public async Task Running_the_same_trace_twice_reuses_the_stored_transfers()
    {
        var b = Block();
        factory.Chain.Edges.Add(new(Address(b), Address(b + 1), TransferKind.Native, 1));
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);

        var first = await CreateTraceAsync(client, token, Address(b), maxDepth: 1);
        var second = await CreateTraceAsync(client, token, Address(b), maxDepth: 1);
        await RunAllJobsAsync();

        var one = await GetAsync<GraphJson>(client, token, $"/api/v1/traces/{first.Id}/graph");
        var two = await GetAsync<GraphJson>(client, token, $"/api/v1/traces/{second.Id}/graph");
        Assert.Equal(one.Edges.Single().Id, two.Edges.Single().Id);
        // Each collection is its own piece of evidence: the transfer is proven by both fetches.
        Assert.True(two.Edges.Single().Evidence.Count >= 2);
    }

    [Theory]
    [InlineData("""{"seed":"not-an-address"}""")]
    [InlineData("""{"seed":"0x0000000000000000000000000000000000000001","maxDepth":3}""")]
    [InlineData("""{"seed":"0x0000000000000000000000000000000000000001","fanoutCap":26}""")]
    [InlineData("""{"seed":"0x0000000000000000000000000000000000000001","fromBlock":10,"toBlock":5}""")]
    public async Task Invalid_trace_requests_are_rejected(string body)
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        using var request = Authorized(HttpMethod.Post, "/api/v1/traces", token);
        request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Traces_are_private_to_their_requester_and_admins()
    {
        using var client = factory.CreateHttpsClient();
        var admin = await AdminTokenAsync(client);
        var owner = await NewInvestigatorAsync(client, admin);
        var other = await NewInvestigatorAsync(client, admin);
        var created = await CreateTraceAsync(client, owner, Address(Block()), maxDepth: 1);

        using var anonymous = await client.GetAsync(new Uri($"/api/v1/traces/{created.Id}", UriKind.Relative));
        using var stranger = await client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/traces/{created.Id}", other));
        using var strangerGraph = await client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/traces/{created.Id}/graph", other));
        using var byAdmin = await client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/traces/{created.Id}", admin));

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode); // 404, not 403: existence is not revealed
        Assert.Equal(HttpStatusCode.NotFound, strangerGraph.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byAdmin.StatusCode);
    }

    [Fact]
    public async Task Concurrent_workers_never_claim_the_same_job()
    {
        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        await RunAllJobsAsync(); // drain jobs from other tests
        await CreateTraceAsync(client, token, Address(Block()), maxDepth: 1);

        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<ChainTrace.Core.Abstractions.ITraceRepository>();
            return await repository.ClaimNextAsync(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5), CancellationToken.None);
        }));

        Assert.Single(claims, job => job is not null);
    }

    private async Task RunAllJobsAsync()
    {
        for (var i = 0; i < 100; i++)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            if (!await scope.ServiceProvider.GetRequiredService<TraceJobProcessor>().ProcessNextAsync(CancellationToken.None))
            {
                return;
            }
        }

        Assert.Fail("Jobs did not drain.");
    }

    private static async Task<string> AdminTokenAsync(HttpClient client) =>
        (await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword)).Token.AccessToken;

    private static async Task<string> NewInvestigatorAsync(HttpClient client, string adminToken)
    {
        var email = $"inv-{Guid.NewGuid():N}@chaintrace.test";
        using var created = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/users", adminToken,
            new { email, displayName = "Investigator", role = "Investigator", password = "investigator-password" }));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await LoginOkAsync(client, email, "investigator-password")).Token.AccessToken;
    }

    private static async Task<TraceJson> CreateTraceAsync(HttpClient client, string token, string seed, int maxDepth, int fanoutCap = 25)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/traces", token, new { seed, maxDepth, fanoutCap }));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        return (await response.Content.ReadFromJsonAsync<TraceJson>(Json))!;
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string token, string url)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Get, url, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }
}
