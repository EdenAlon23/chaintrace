using System.Net;
using System.Net.Http.Json;
using ChainTrace.Services.Tracing;
using Microsoft.Extensions.DependencyInjection;
using static ChainTrace.IntegrationTests.Infrastructure.AuthClient;

namespace ChainTrace.IntegrationTests.Infrastructure;

/// <summary>Shared steps for API tests: sign in, make users, run the trace worker, read JSON.</summary>
public static class TestApi
{
    public static async Task<string> AdminTokenAsync(HttpClient client) =>
        (await LoginOkAsync(client, ApiFactory.AdminEmail, ApiFactory.AdminPassword)).Token.AccessToken;

    public static async Task<string> NewInvestigatorAsync(HttpClient client, string adminToken)
    {
        var email = $"inv-{Guid.NewGuid():N}@chaintrace.test";
        using var created = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/users", adminToken,
            new { email, displayName = "Investigator", role = "Investigator", password = "investigator-password" }));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await LoginOkAsync(client, email, "investigator-password")).Token.AccessToken;
    }

    /// <summary>Runs queued trace jobs in this process, as the background worker would.</summary>
    public static async Task RunAllJobsAsync(ApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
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

    public static async Task<T> GetAsync<T>(HttpClient client, string token, string url)
    {
        using var response = await client.SendAsync(Authorized(HttpMethod.Get, url, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public static async Task<HttpStatusCode> StatusAsync(HttpClient client, HttpMethod method, string url, string token, object? body = null)
    {
        using var response = await client.SendAsync(Authorized(method, url, token, body));
        return response.StatusCode;
    }

    /// <summary>Queues a trace and runs it to completion; returns its id.</summary>
    public static async Task<Guid> TraceAsync(ApiFactory factory, HttpClient client, string token, string seed, int maxDepth)
    {
        ArgumentNullException.ThrowIfNull(factory);
        using var response = await client.SendAsync(Authorized(HttpMethod.Post, "/api/v1/traces", token, new { seed, maxDepth }));
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<IdOnly>(Json))!.Id;
        await RunAllJobsAsync(factory);
        return id;
    }

    private sealed record IdOnly(Guid Id);
}
