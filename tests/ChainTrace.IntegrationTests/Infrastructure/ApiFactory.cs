using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.IntegrationTests.Infrastructure;

/// <summary>Boots the real API against a real, throwaway PostgreSQL, migrated on startup, with a bootstrap admin.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@chaintrace.test";
    public const string AdminPassword = "correct horse battery staple";

    private readonly PostgresDatabase _database = new();

    /// <summary>Test-only signing key: 32 bytes of a fixed pattern. Real keys come from the environment.</summary>
    private static readonly string TestSigningKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());

    public async Task InitializeAsync() => await _database.InitializeAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    /// <summary>HTTPS base address so Secure cookies behave as in a browser.</summary>
    public HttpClient CreateHttpsClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

    protected virtual int AuthPermitsPerMinute => 10_000;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", _database.ConnectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
        builder.UseSetting("Bootstrap:AdminEmail", AdminEmail);
        builder.UseSetting("Bootstrap:AdminPassword", AdminPassword);
        builder.UseSetting("RateLimiting:AuthPermitsPerMinute", AuthPermitsPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // Tests drive the trace processor themselves, step by step, instead of a background loop.
        builder.UseSetting("Tracing:WorkerEnabled", "false");
        builder.UseSetting("Analytics:BaseUrl", "http://analytics.invalid");
        builder.UseSetting("Analytics:InternalToken", "integration-test-internal-token");
        builder.ConfigureTestServices(ConfigureTestServices);
    }

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }
}

/// <summary>Same API with the production-like login limit, to prove the limiter works.</summary>
public sealed class StrictRateLimitApiFactory : ApiFactory
{
    protected override int AuthPermitsPerMinute => 3;
}
