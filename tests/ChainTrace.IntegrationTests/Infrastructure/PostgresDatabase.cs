using Npgsql;
using Testcontainers.PostgreSql;

namespace ChainTrace.IntegrationTests.Infrastructure;

/// <summary>
/// A real, empty PostgreSQL database per test class.
/// By default it starts a throwaway postgres:18-alpine container (Testcontainers).
/// If CHAINTRACE_TEST_POSTGRES is set to a server connection string, it creates a uniquely named
/// database on that server instead, which lets you run the suite where Docker is unavailable.
/// Never an in-memory provider: it ignores constraints, SQL dialect and transactions.
/// </summary>
public class PostgresDatabase : IAsyncLifetime
{
    private const string ServerOverrideVariable = "CHAINTRACE_TEST_POSTGRES";

    private PostgreSqlContainer? _container;
    private string? _serverConnectionString;
    private string? _databaseName;

    public string ConnectionString { get; private set; } = string.Empty;

    public virtual async Task InitializeAsync()
    {
        var server = Environment.GetEnvironmentVariable(ServerOverrideVariable);
        if (string.IsNullOrWhiteSpace(server))
        {
            _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
            await _container.StartAsync();
            ConnectionString = _container.GetConnectionString();
            return;
        }

        _serverConnectionString = server;
        _databaseName = $"chaintrace_test_{Guid.NewGuid():N}";
        await ExecuteOnServerAsync($"CREATE DATABASE \"{_databaseName}\"");
        ConnectionString = new NpgsqlConnectionStringBuilder(server) { Database = _databaseName }.ConnectionString;
    }

    public virtual async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }

        if (_databaseName is not null)
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteOnServerAsync($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)");
        }
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_serverConnectionString);
        await connection.OpenAsync();
#pragma warning disable CA2100 // The only interpolated value is a GUID-based name generated above, never user input.
        await using var command = new NpgsqlCommand(sql, connection);
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync();
    }
}
