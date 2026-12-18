using JobRotator.Api.Http;
using Npgsql;

namespace JobRotator.Api.Endpoints;

public static class HealthEndpoints
{
    public static void MapHealth(this RouteGroupBuilder v1) =>
        v1.MapGet("/health", async (NpgsqlDataSource db, CancellationToken ct) =>
        {
            try
            {
                await using var cmd = db.CreateCommand("SELECT 1");
                await cmd.ExecuteScalarAsync(ct);
            }
            catch (NpgsqlException)
            {
                throw ApiException.Upstream("The database is not reachable.");
            }
            return Envelope.Ok(new { db = "up" });
        });
}
