using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.Services;

public static class DependencyInjection
{
    /// <summary>Registers business services. Filled feature by feature.</summary>
    public static IServiceCollection AddServicesLayer(this IServiceCollection services) => services;
}
