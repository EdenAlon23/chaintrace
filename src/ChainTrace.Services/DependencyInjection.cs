using ChainTrace.Core.Abstractions;
using ChainTrace.Services.Auth;
using ChainTrace.Services.Cases;
using ChainTrace.Services.ChainQueries;
using ChainTrace.Services.Reports;
using ChainTrace.Services.Reports.Pdf;
using ChainTrace.Services.Security;
using ChainTrace.Services.ChainData;
using ChainTrace.Services.Tracing;
using ChainTrace.Services.Users;
using Microsoft.Extensions.Options;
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

        services.AddOptions<TracingOptions>().BindConfiguration(TracingOptions.SectionName);
        services.AddScoped<TraceService>();
        services.AddScoped<TraceRunner>();
        services.AddScoped<TraceJobProcessor>();
        services.AddScoped<CaseService>();
        services.AddScoped<ChainQueryService>();
        services.AddScoped<ReportService>();
        services.AddSingleton<IReportRenderer, QuestPdfReportRenderer>();

        services.AddOptions<AnalyticsOptions>().BindConfiguration(AnalyticsOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddHttpClient<IChainDataClient, AnalyticsChainDataClient>((provider, client) =>
        {
            var analytics = provider.GetRequiredService<IOptions<AnalyticsOptions>>().Value;
            client.BaseAddress = analytics.BaseUrl;
            client.Timeout = analytics.Timeout;
        });
        return services;
    }
}
