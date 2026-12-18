using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(JobRotator.Tests.Infrastructure.PostgresFixture))]

namespace JobRotator.Tests.Infrastructure;

/// <summary>One Postgres container for the whole test run.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();

    /// <summary>Railway-style URL, so tests exercise the same DATABASE_URL conversion production uses.</summary>
    public string DatabaseUrl =>
        $"postgres://{PostgreSqlBuilder.DefaultUsername}:{PostgreSqlBuilder.DefaultPassword}" +
        $"@{_container.Hostname}:{_container.GetMappedPublicPort(PostgreSqlBuilder.PostgreSqlPort)}/{PostgreSqlBuilder.DefaultDatabase}";

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
