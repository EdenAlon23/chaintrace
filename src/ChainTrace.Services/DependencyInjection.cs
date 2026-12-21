using ChainTrace.Core.Abstractions;
using ChainTrace.Services.Auth;
using ChainTrace.Services.Security;
using ChainTrace.Services.Users;
using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.Services;

public static class DependencyInjection
{
    public static IServiceCollection AddServicesLayer(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddOptions<AuthOptions>().BindConfiguration(AuthOptions.SectionName);
        services.AddScoped<AuthService>();
        services.AddScoped<UserService>();
        return services;
    }
}
