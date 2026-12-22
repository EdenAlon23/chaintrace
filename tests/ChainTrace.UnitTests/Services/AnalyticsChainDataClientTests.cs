using System.Net;
using System.Security.Cryptography;
using System.Text;
using ChainTrace.Core.ChainData;
using ChainTrace.Core.Primitives;
using ChainTrace.Services.ChainData;
using Microsoft.Extensions.Options;

namespace ChainTrace.UnitTests.Services;

/// <summary>The trust boundary with the analytics service. SYNTHETIC responses in its wire format.</summary>
public class AnalyticsChainDataClientTests
{
    private static readonly byte[] Raw = Encoding.UTF8.GetBytes("""{"synthetic":true}""");
    private static readonly string RawHash = Convert.ToHexStringLower(SHA256.HashData(Raw));

    private static string Response(string transfers, string rawHash = "") => $$"""
        {"chainId":1,"subject":"x","truncated":false,"collectorVersion":"t","assets":[],"transactions":[],
         "snapshots":[{"source":"etherscan","endpoint":"v2/account/txlist","requestCanonical":"{}",
           "responseRawB64":"{{Convert.ToBase64String(Raw)}}","rawSha256":"{{(rawHash.Length > 0 ? rawHash : RawHash)}}",
           "canonicalSha256":"{{RawHash}}","httpStatus":200,"fetchedAt":"2026-12-22T00:00:00Z","collectorVersion":"t"}],
         "transfers":[{{transfers}}]}
        """;

    private static string Transfer(string kind, string position) => $$"""
        {"txHash":"0x{{new string('1', 64)}}","kind":"{{kind}}",{{position}}"blockNumber":5,"blockTime":"2026-01-01T00:00:00Z",
         "fromAddress":"0x{{new string('a', 40)}}","toAddress":"0x{{new string('b', 40)}}",
         "tokenContract":{{(kind == "Erc20" ? $"\"0x{new string('c', 40)}\"" : "null")}},"amountRaw":"{{Uint256.MaxValue}}","evidence":[0]}
        """;

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Last = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static (AnalyticsChainDataClient Client, StubHandler Handler) Create(HttpStatusCode status, string body)
    {
        var handler = new StubHandler(status, body);
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://analytics.test/") };
        var options = Options.Create(new AnalyticsOptions { BaseUrl = http.BaseAddress, InternalToken = "unit-test-internal-token" });
        return (new AnalyticsChainDataClient(http, options), handler);
    }

    private static Task<ChainTrace.Core.Ingestion.ChainDataBatch> Activity(AnalyticsChainDataClient client) =>
        client.GetAddressActivityAsync(EthAddress.Parse("0x" + new string('a', 40)), null, null, [], CancellationToken.None);

    [Fact]
    public async Task Maps_positions_and_keeps_amounts_exact()
    {
        var (client, handler) = Create(HttpStatusCode.OK, Response(
            string.Join(",", Transfer("Native", ""), Transfer("Erc20", "\"logIndex\":7,"), Transfer("Internal", "\"traceId\":\"0_2\","))));
        var batch = await Activity(client);

        Assert.Equal(["native", "log:7", "trace:0_2"], batch.Transfers.Select(t => t.Position));
        Assert.All(batch.Transfers, t => Assert.Equal(Uint256.MaxValue, t.Amount.Value));
        Assert.Equal(TransferKind.Erc20, batch.Transfers[1].Kind);
        Assert.Equal("unit-test-internal-token", handler.Last!.Headers.GetValues("X-Internal-Token").Single());
    }

    [Fact]
    public async Task Snapshot_whose_hash_does_not_match_is_rejected_at_the_boundary()
    {
        var (client, _) = Create(HttpStatusCode.OK, Response(Transfer("Native", ""), rawHash: new string('0', 64)));
        await Assert.ThrowsAsync<InvalidDataException>(() => Activity(client));
    }

    [Fact]
    public async Task Erc20_without_a_log_index_is_rejected()
    {
        var (client, _) = Create(HttpStatusCode.OK, Response(Transfer("Erc20", "")));
        await Assert.ThrowsAsync<InvalidDataException>(() => Activity(client));
    }

    [Fact]
    public async Task Malformed_address_is_rejected()
    {
        var (client, _) = Create(HttpStatusCode.OK, Response(Transfer("Native", "").Replace(new string('b', 40), "zz", StringComparison.Ordinal)));
        await Assert.ThrowsAsync<FormatException>(() => Activity(client));
    }

    [Fact]
    public async Task Upstream_error_becomes_a_safe_message_with_the_detail()
    {
        var (client, _) = Create(HttpStatusCode.ServiceUnavailable, """{"detail":"Etherscan txlist failed after 5 attempts: rate limited"}""");
        var error = await Assert.ThrowsAsync<ChainDataUnavailableException>(() => Activity(client));
        Assert.Equal("Analytics service answered 503: Etherscan txlist failed after 5 attempts: rate limited", error.Message);
    }

    [Fact]
    public async Task Unknown_transaction_is_null()
    {
        var (client, _) = Create(HttpStatusCode.NotFound, """{"detail":"Transaction not found or not yet mined"}""");
        Assert.Null(await client.GetTransactionAsync(TxHash.Parse("0x" + new string('2', 64)), CancellationToken.None));
    }
}
