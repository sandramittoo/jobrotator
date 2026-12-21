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
/// One Postgres container for the whole test run, migrated once. Test classes that touch data share the
/// <see cref="Collection"/> collection (so they never run at the same time) and call <see cref="ResetAsync"/> between tests.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    public const string Collection = "Database";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();
    private Respawner? _respawner;

    /// <summary>Railway-style URL, so tests exercise the same DATABASE_URL conversion production uses.</summary>
    public string DatabaseUrl =>
        $"postgres://{PostgreSqlBuilder.DefaultUsername}:{PostgreSqlBuilder.DefaultPassword}" +
        $"@{_container.Hostname}:{_container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort)}/{PostgreSqlBuilder.DefaultDatabase}";

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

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

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
