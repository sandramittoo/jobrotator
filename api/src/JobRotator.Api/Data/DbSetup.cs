using JobRotator.Api.Config;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace JobRotator.Api.Data;

/// <summary>Builds the Npgsql data source and DbContext options the same way for the host, the design-time tools and the tests.</summary>
public static class DbSetup
{
    /// <param name="databaseUrl">A Railway-style postgres:// URL or an Npgsql connection string.</param>
    public static NpgsqlDataSource CreateDataSource(string databaseUrl)
    {
        var builder = new NpgsqlDataSourceBuilder(AppOptions.ToConnectionString(databaseUrl));
        PgEnums.RegisterAll(new DataSourceEnums(builder));
        return builder.Build();
    }

    public static DbContextOptionsBuilder<AppDbContext> Options(NpgsqlDataSource dataSource) =>
        (DbContextOptionsBuilder<AppDbContext>)Configure(new DbContextOptionsBuilder<AppDbContext>(), dataSource);

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, o => PgEnums.RegisterAll(new ModelEnums(o)))
            .UseSnakeCaseNamingConvention();

    private sealed class DataSourceEnums(NpgsqlDataSourceBuilder builder) : IPgEnumRegistrar
    {
        public void Add<T>(string pgName) where T : struct, Enum => builder.MapEnum<T>(pgName);
    }

    private sealed class ModelEnums(NpgsqlDbContextOptionsBuilder options) : IPgEnumRegistrar
    {
        public void Add<T>(string pgName) where T : struct, Enum => options.MapEnum<T>(pgName);
    }
}
