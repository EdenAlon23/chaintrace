using ChainTrace.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.IntegrationTests;

/// <summary>
/// Guards the "secure by default" rule: the fallback policy requires authentication, so the only way to make
/// an endpoint public is [AllowAnonymous]. This test pins the exact public surface; adding a public endpoint
/// fails it until someone consciously updates the list.
/// </summary>
public class SecureByDefaultTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] ExpectedPublicRoutes =
    [
        "api/v1/auth/login",
        "api/v1/auth/logout",
        "api/v1/auth/refresh",
        "health/live",
        "health/ready",
        // Mapped only in Development and Testing (Program.cs); production does not serve the contract.
        "openapi/{documentName}.json",
    ];

    [Fact]
    public void Only_the_expected_endpoints_allow_anonymous_access()
    {
        using var client = factory.CreateClient(); // forces host start
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        var anonymous = endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(endpoint => endpoint.RoutePattern.RawText!.Trim('/'))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedPublicRoutes, anonymous);
    }
}
