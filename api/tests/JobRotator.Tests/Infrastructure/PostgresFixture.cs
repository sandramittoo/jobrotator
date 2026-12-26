using JobRotator.Api.Config;
using JobRotator.Api.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Respawn;
using Respawn.Graph;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(JobRotator.Tests.Infrastructure.PostgresFixture))]

namespace JobRotator.Tests.Infrastructure;

/// <summary>
/// One Postgres container for the whole test run, migrated once. Set TEST_DATABASE_URL to an empty, throwaway database to run without Docker. Test classes that touch data share the
/// <see cref="Collection"/> collection (so they never run at the same time) and call <see cref="ResetAsync"/> between tests.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Collection = "Database";

    private static readonly string? External = Environment.GetEnvironmentVariable("TEST_DATABASE_URL") is { Length: > 0 } url ? url : null;

    private readonly PostgreSqlContainer? _container = External is null ? new PostgreSqlBuilder("postgres:17").Build() : null;
    private Respawner? _respawner;

    /// <summary>Railway-style URL, so tests exercise the same DATABASE_URL conversion production uses.</summary>
    public string DatabaseUrl => External ??
        $"postgres://{PostgreSqlBuilder.DefaultUsername}:{PostgreSqlBuilder.DefaultPassword}" +
        $"@{_container!.Hostname}:{_container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort)}/{PostgreSqlBuilder.DefaultDatabase}";

    public async ValueTask InitializeAsync()
    {
        if (_container is not null) await _container.StartAsync();
        else RefuseSharedDatabase();

        await using (var dataSource = DbSetup.CreateDataSource(DatabaseUrl))
        await using (var db = new AppDbContext(DbSetup.Options(dataSource).Options))
            await db.Database.MigrateAsync();

        await using var connection = await OpenPlainConnectionAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            // The agreements table holds the sample version the migration adds; members point at it, as in production.
            TablesToIgnore = [new Table("__EFMigrationsHistory"), new Table("agreements")],
        });
    }

    /// <summary>Deletes every row in every table except the migration history and the sample agreement.</summary>
    public async Task ResetAsync()
    {
        await using var connection = await OpenPlainConnectionAsync();
        await _respawner!.ResetAsync(connection);
        // Back to the sample agreement alone, as the migration leaves it.
        await using var drop = new NpgsqlCommand("DELETE FROM agreements WHERE version > 1", connection);
        await drop.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenPlainConnectionAsync()
    {
        var connection = new NpgsqlConnection(AppOptions.ToConnectionString(DatabaseUrl));
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>Every test wipes the tables, so only a database on this machine is ever accepted.</summary>
    private static void RefuseSharedDatabase()
    {
        if (!Uri.TryCreate(External, UriKind.Absolute, out var uri) || !uri.IsLoopback)
            throw new InvalidOperationException("TEST_DATABASE_URL must be a postgres:// URL on this machine: the tests delete every row in it.");
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null) await _container.DisposeAsync();
    }
}
