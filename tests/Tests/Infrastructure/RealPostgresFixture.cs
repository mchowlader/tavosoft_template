using Microsoft.EntityFrameworkCore;
using Npgsql;
using TavoSoft.App.Data;
using Testcontainers.PostgreSql;
using Xunit;

namespace TavoSoft.Tests.Infrastructure;

/// <summary>
/// Real PostgreSQL integration test fixture (ZERO SQLite / InMemory fakes).
/// Uses TEST_PG_CONNECTION (non-superuser CREATEDB role -> unique tavosoft_test_<guid> DB -> DROP WITH FORCE)
/// when configured, otherwise falls back to Testcontainers PostgreSQL.
/// </summary>
public sealed class RealPostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _adminConnectionString;
    private string? _isolatedDatabaseName;

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        try
        {
            string? configuredAdmin =
                Environment.GetEnvironmentVariable("TEST_PG_CONNECTION")
                ?? Environment.GetEnvironmentVariable("TEST_PG_CONNECTION", EnvironmentVariableTarget.User);

            if (!string.IsNullOrWhiteSpace(configuredAdmin))
            {
                await InitializeOnConfiguredServerAsync(configuredAdmin);
            }
            else
            {
                await InitializeOnTestcontainersAsync();
            }

            await ApplyMigrationsAsync();
        }
        catch
        {
            // Best-effort cleanup so a secondary cleanup failure never masks the original startup error.
            try
            {
                await DisposeAsync();
            }
            catch
            {
                // Intentionally suppressed so the original exception propagates cleanly.
            }

            throw;
        }
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
            _container = null;
            return;
        }

        if (!string.IsNullOrWhiteSpace(_adminConnectionString)
            && !string.IsNullOrWhiteSpace(_isolatedDatabaseName))
        {
            string dbName = _isolatedDatabaseName;
            _isolatedDatabaseName = null;

            for (int attempt = 0; attempt < 5; attempt++)
            {
                NpgsqlConnection.ClearAllPools();

                await using NpgsqlConnection adminConn = new(_adminConnectionString);
                await adminConn.OpenAsync();

                // Database name is strictly controlled alphanumeric "tavosoft_test_<32hex>".
                try
                {
                    await using NpgsqlCommand dropCmd = adminConn.CreateCommand();
                    dropCmd.CommandText = $"DROP DATABASE IF EXISTS \"{dbName}\" WITH (FORCE);";
                    await dropCmd.ExecuteNonQueryAsync();
                    break;
                }
                catch (PostgresException ex) when (attempt < 4 && (ex.SqlState == "42501" || ex.SqlState == "55006"))
                {
                    // Brief transient lock (e.g., PostgreSQL autovacuum or closing socket); retry before failing cleanup.
                    await Task.Delay(150);
                }
            }
        }
    }

    private async Task InitializeOnConfiguredServerAsync(string configuredAdmin)
    {
        NpgsqlConnectionStringBuilder adminBuilder = new(configuredAdmin);
        _adminConnectionString = adminBuilder.ConnectionString;
        string candidateDbName = $"tavosoft_test_{Guid.NewGuid():N}";

        await using NpgsqlConnection adminConn = new(_adminConnectionString);
        await adminConn.OpenAsync();

        await using NpgsqlCommand createCmd = adminConn.CreateCommand();
        createCmd.CommandText = $"CREATE DATABASE \"{candidateDbName}\";";
        await createCmd.ExecuteNonQueryAsync();

        // Only record the DB name after CREATE DATABASE succeeds.
        _isolatedDatabaseName = candidateDbName;

        NpgsqlConnectionStringBuilder testDbBuilder = new(_adminConnectionString)
        {
            Database = candidateDbName
        };
        ConnectionString = testDbBuilder.ConnectionString;
    }

    private async Task InitializeOnTestcontainersAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder("postgres:18-alpine")
                .WithDatabase("tavosoft_test")
                .WithUsername("tavosoft_test")
                .WithPassword(Guid.NewGuid().ToString("N"))
                .Build();

            await _container.StartAsync();
            ConnectionString = _container.GetConnectionString();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "Real PostgreSQL is required for integration tests (fake SQLite/InMemory DBs are forbidden). " +
                "Set the TEST_PG_CONNECTION environment variable pointing to a local PostgreSQL server (non-superuser CREATEDB role) " +
                "or start Docker Desktop for Testcontainers.",
                ex);
        }
    }

    private async Task ApplyMigrationsAsync()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using AppDbContext db = new(options);
        await db.Database.MigrateAsync();
    }
}
