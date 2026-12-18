using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace JobRotator.Api.Data;

public static class StartupMigrations
{
    /// <summary>Arbitrary app-wide key, so two instances starting together run the migrations one at a time.</summary>
    public const long LockKey = 4241;

    public static async Task ApplyAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var dataSource = scope.ServiceProvider.GetRequiredService<NpgsqlDataSource>();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Session-level lock: held by this connection until it is closed, even if migrating throws.
        await using var lockConnection = await dataSource.OpenConnectionAsync(ct);
        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_lock($1)", lockConnection))
        {
            cmd.Parameters.AddWithValue(LockKey);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        try
        {
            await db.Database.MigrateAsync(ct);
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock($1)", lockConnection);
            unlock.Parameters.AddWithValue(LockKey);
            await unlock.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
