using System.Net;
using ChainTrace.IntegrationTests.Infrastructure;

namespace ChainTrace.IntegrationTests;

public class RateLimitTests(StrictRateLimitApiFactory factory) : IClassFixture<StrictRateLimitApiFactory>
{
    [Fact]
    public async Task Login_is_rate_limited_per_client()
    {
        using var client = factory.CreateHttpsClient();
        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var response = await AuthClient.LoginAsync(client, "nobody@chaintrace.test", "irrelevant-password");
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }
}
