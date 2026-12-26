using System.Text.Json;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Services;
using Npgsql;

namespace JobRotator.Api.Commands;

/// <summary>
/// <c>worker</c>: one pass of the rotation clock, run every 5 minutes by a Railway cron. Expires offers nobody answered,
/// frees members whose work has ended, offers the next people in line, emails them, closes roles that are over, and sends the reminders that are due.
/// </summary>
public static class Worker
{
    /// <summary>Session-level advisory lock that keeps two workers from running a pass at once. The engine's own transaction lock is 4243.</summary>
    private const long SingleInstanceLockKey = 4242;

    private const string LogCategory = "JobRotator.Worker";

    /// <summary>
    /// One pass. Returns null (and logs why) when another worker holds the lock, otherwise what the pass did.
    /// Throws if the pass itself fails; the lock is released either way.
    /// </summary>
    public static async Task<TickReport?> RunOnceAsync(IServiceProvider services, CancellationToken ct)
    {
        var log = services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);

        // The lock belongs to this connection's session, so it stays on one dedicated connection for the whole pass.
        await using var lockConnection = await services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync(ct);
        if (!await TryLockAsync(lockConnection, ct))
        {
            log.LogInformation("Worker pass skipped: already running");
            return null;
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var report = await scope.ServiceProvider.GetRequiredService<RotationEngine>().TickAsync(ct);
            // The tick has committed; mail failures are logged and swallowed inside the notifier.
            var notifier = scope.ServiceProvider.GetRequiredService<OfferNotifier>();
            await notifier.SendAsync(report.Offers, ct);
            await notifier.RemindAsync(ct);
            await notifier.RemindStintsAsync(ct);
            await notifier.RemindOnceAsync(ct);
            log.LogInformation("Worker pass done: {Report}", JsonSerializer.Serialize(report, Json.Options));
            return report;
        }
        finally
        {
            await UnlockAsync(lockConnection, log);
        }
    }

    /// <summary>The <c>worker</c> command: one pass, exit code 0 unless the pass failed. SIGTERM cancels it cleanly.</summary>
    public static async Task<int> RunAsync(IServiceProvider services, CancellationToken ct)
    {
        var log = services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        try
        {
            await RunOnceAsync(services, ct);
            return 0;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            log.LogInformation("Worker pass cancelled");
            return 0;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Worker pass failed");
            return 1;
        }
    }

    private static async Task<bool> TryLockAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock($1)", connection) { Parameters = { new() { Value = SingleInstanceLockKey } } };
        return (bool)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task UnlockAsync(NpgsqlConnection connection, ILogger log)
    {
        try
        {
            await using var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock($1)", connection) { Parameters = { new() { Value = SingleInstanceLockKey } } };
            await cmd.ExecuteScalarAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Closing the connection drops a session lock anyway.
            log.LogWarning(ex, "Could not release the worker lock");
        }
    }
}
