using ChainTrace.Core.Abstractions;
using ChainTrace.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ChainTrace.Data;

public static class DependencyInjection
{
    public const string ConnectionStringName = "Postgres";

    /// <summary>Registers the Data layer. The API calls this once from its composition root.</summary>
    public static IServiceCollection AddDataLayer(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is missing. Set ConnectionStrings__{ConnectionStringName}.");

        services.AddDbContext<ChainTraceDbContext>(options => ConfigureDbContext(options, connectionString));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IChainDataStore, ChainDataStore>();
        services.AddScoped<ITraceRepository, TraceRepository>();
        services.AddScoped<ICaseRepository, CaseRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IChainQueryRepository, ChainQueryRepository>();
        return services;
    }

    /// <summary>Shared by runtime DI and the design-time factory so migrations see exactly the runtime model.</summary>
    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention();
}
