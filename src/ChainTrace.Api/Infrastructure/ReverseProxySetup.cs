using Microsoft.AspNetCore.HttpOverrides;

namespace ChainTrace.Api.Infrastructure;

public static class ReverseProxySetup
{
    /// <summary>
    /// Trusts X-Forwarded-For only from the configured proxy networks (nginx in Compose). Without this the
    /// rate limiter would see every request as coming from the proxy; with "trust everyone" any client
    /// could spoof its IP and bypass the limiter.
    /// </summary>
    public static IServiceCollection AddTrustedReverseProxy(this IServiceCollection services, IConfiguration configuration)
    {
        var networks = configuration.GetSection("ReverseProxy:TrustedNetworks").Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            foreach (var network in networks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });
        return services;
    }
}
