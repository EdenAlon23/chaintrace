using System.Net;
using ChainTrace.Core.ChainData;
using ChainTrace.IntegrationTests.Infrastructure;
using static ChainTrace.IntegrationTests.Infrastructure.FakeChainDataClient;
using static ChainTrace.IntegrationTests.Infrastructure.TestApi;

namespace ChainTrace.IntegrationTests;

/// <summary>Lookup, address, transaction and neighbourhood views on real PostgreSQL. SYNTHETIC chain data.</summary>
public class ChainQueryEndpointTests(TraceApiFactory factory) : IClassFixture<TraceApiFactory>
{
    private static int nextBlock = 5000;

    private sealed record NodeJson(string Address, int Depth);

    private sealed record EdgeJson(long Id, string From, string To, string Kind, string TxHash, string AmountRaw, List<Guid> Evidence);

    private sealed record NeighborhoodJson(string Address, int Depth, bool Truncated, List<NodeJson> Nodes, List<EdgeJson> Edges);

    private sealed record PageJson(List<EdgeJson> Items, string? NextCursor);

    private sealed record TotalJson(string? TokenContract, string? Symbol, int TransfersIn, int TransfersOut, string ReceivedRaw, string SentRaw);

    private sealed record AddressJson(string Address, DateTimeOffset? FirstSeenAt, DateTimeOffset? LastSeenAt, List<TotalJson> Totals);

    private sealed record TransactionJson(string Hash, bool HasDetails, string? From, string? ValueWei, string? Status, List<EdgeJson> Transfers);

    private sealed record LookupJson(string Type, AddressJson? Address, TransactionJson? Transaction);

    private static int Block() => Interlocked.Add(ref nextBlock, 100);

    [Fact]
    public async Task Neighbourhood_walks_both_directions_and_survives_a_cycle()
    {
        var b = Block();
        string a = Address(b), x = Address(b + 1), y = Address(b + 2), d = Address(b + 3);
        factory.Chain.Edges.AddRange([
            new(a, x, TransferKind.Native, 10),
            new(x, y, TransferKind.Native, 9),
            new(y, a, TransferKind.Native, 8), // closes the cycle a -> x -> y -> a
            new(y, d, TransferKind.Native, 7),
        ]);

        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        await TraceAsync(factory, client, token, a, maxDepth: 2);

        var one = await GetAsync<NeighborhoodJson>(client, token, $"/api/v1/addresses/{a}/neighborhood?depth=1");
        Assert.Equal([(a, 0), (x, 1), (y, 1)], Sorted(one.Nodes));
        // x -> y joins two nodes on the outer ring, one hop beyond depth 1, so it is left out.
        Assert.Equal(["10", "8"], one.Edges.Select(e => e.AmountRaw));
        Assert.False(one.Truncated);

        var two = await GetAsync<NeighborhoodJson>(client, token, $"/api/v1/addresses/{a}/neighborhood?depth=2");
        Assert.Equal([(a, 0), (x, 1), (y, 1), (d, 2)], Sorted(two.Nodes));
        Assert.Equal(["10", "9", "8", "7"], two.Edges.Select(e => e.AmountRaw));
        Assert.All(two.Edges, edge => Assert.NotEmpty(edge.Evidence));
    }

    [Fact]
    public async Task Neighbourhood_time_window_filters_transfers()
    {
        var b = Block();
        string a = Address(b), early = Address(b + 1), late = Address(b + 2);
        factory.Chain.Edges.Add(new(a, early, TransferKind.Native, 1));
        var lateIndex = factory.Chain.Edges.Count;
        factory.Chain.Edges.Add(new(a, late, TransferKind.Native, 2));

        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        await TraceAsync(factory, client, token, a, maxDepth: 1);

        // The fake chain stamps edge i at 2026-01-01 00:00 + i minutes.
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(lateIndex).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        var graph = await GetAsync<NeighborhoodJson>(client, token, $"/api/v1/addresses/{a}/neighborhood?depth=1&from={Uri.EscapeDataString(from)}");
        Assert.Equal([(a, 0), (late, 1)], Sorted(graph.Nodes));
    }

    [Fact]
    public async Task Transfers_page_newest_first_without_gaps_or_repeats()
    {
        var b = Block();
        var seed = Address(b);
        for (var i = 1; i <= 5; i++)
        {
            factory.Chain.Edges.Add(i % 2 == 0 ? new(Address(b + i), seed, TransferKind.Native, i) : new(seed, Address(b + i), TransferKind.Native, i));
        }

        using var client = factory.CreateHttpsClient();
        var token = await AdminTokenAsync(client);
        await TraceAsync(factory, client, token, seed, maxDepth: 1);

        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var page = await GetAsync<PageJson>(client, token,
                $"/api/v1/addresses/{seed}/transfers?limit=2" + (cursor is null ? string.Empty : $"&cursor={cursor}"));
            seen.AddRange(page.Items.Select(e => e.AmountRaw));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(["5", "4", "3", "2", "1"], seen);

        var incoming = await GetAsync<PageJson>(client, token, $"/api/v1/addresses/{seed}/transfers?direction=In");
        Assert.Equal(["4", "2"], incoming.Items.Select(e => e.AmountRaw));
        Assert.All(incoming.Items, e => Assert.Equal(seed, e.To));
    }

    [Fact]
    public async Task Address_summary_totals_per_asset_from_stored_data()
    {
        var b = Block();
        string seed = Address(b), other = Address(b + 1), token = Address(b + 50);
        factory.Chain.Edges.AddRange([
            new(seed, other, TransferKind.Native, 100),
            new(other, seed, TransferKind.Native, 30),
            new(other, seed, TransferKind.Erc20, 7, token),
        ]);

        using var client = factory.CreateHttpsClient();
        var jwt = await AdminTokenAsync(client);
        await TraceAsync(factory, client, jwt, seed, maxDepth: 1);

        var summary = await GetAsync<AddressJson>(client, jwt, $"/api/v1/addresses/{seed.ToUpperInvariant().Replace("0X", "0x", StringComparison.Ordinal)}");
        Assert.Equal(seed, summary.Address);
        var eth = Assert.Single(summary.Totals, t => t.TokenContract is null);
        Assert.Equal((1, 1, "30", "100"), (eth.TransfersIn, eth.TransfersOut, eth.ReceivedRaw, eth.SentRaw));
        var tst = Assert.Single(summary.Totals, t => t.TokenContract == token);
        Assert.Equal(("TST", "7"), (tst.Symbol, tst.ReceivedRaw));
    }

    [Fact]
    public async Task Lookup_finds_stored_items_and_says_404_for_unknown_and_400_for_garbage()
    {
        var b = Block();
        string seed = Address(b), token = Address(b + 50);
        var nativeIndex = factory.Chain.Edges.Count;
        factory.Chain.Edges.Add(new(seed, Address(b + 1), TransferKind.Native, 5));
        var tokenIndex = factory.Chain.Edges.Count;
        factory.Chain.Edges.Add(new(seed, Address(b + 2), TransferKind.Erc20, 6, token));

        using var client = factory.CreateHttpsClient();
        var jwt = await AdminTokenAsync(client);
        await TraceAsync(factory, client, jwt, seed, maxDepth: 1);

        var address = await GetAsync<LookupJson>(client, jwt, $"/api/v1/lookup/{seed}");
        Assert.Equal(("address", seed), (address.Type, address.Address!.Address));

        var full = await GetAsync<LookupJson>(client, jwt, $"/api/v1/lookup/{TxOf(nativeIndex)}");
        Assert.Equal(("transaction", true, seed, "5", "Success"), (full.Type, full.Transaction!.HasDetails, full.Transaction.From, full.Transaction.ValueWei, full.Transaction.Status));

        // Known only from a token event: position is known, sender/value/fee are not, and say so.
        var partial = await GetAsync<TransactionJson>(client, jwt, $"/api/v1/transactions/{TxOf(tokenIndex)}");
        Assert.Equal((false, (string?)null, (string?)null), (partial.HasDetails, partial.From, partial.ValueWei));
        Assert.Equal("Erc20", Assert.Single(partial.Transfers).Kind);

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(client, HttpMethod.Get, $"/api/v1/lookup/{Address(b + 99)}", jwt));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Get, "/api/v1/lookup/vitalik.eth", jwt));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Get, $"/api/v1/addresses/{seed}/transfers?cursor=bogus", jwt));
        Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(client, HttpMethod.Get, $"/api/v1/addresses/{seed}/neighborhood?depth=3", jwt));
    }

    [Fact]
    public async Task Chain_views_require_sign_in()
    {
        using var client = factory.CreateHttpsClient();
        using var response = await client.GetAsync(new Uri($"/api/v1/lookup/{Address(1)}", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static List<(string, int)> Sorted(List<NodeJson> nodes) =>
        nodes.Select(n => (n.Address, n.Depth)).OrderBy(n => n.Depth).ThenBy(n => n.Address, StringComparer.Ordinal).ToList();
}
