using System.Threading.RateLimiting;
using JobRotator.Api.Config;
using JobRotator.Api.Endpoints;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Http;

public static class RateLimiting
{
    /// <summary>Anonymous reads that look something up by a secret (a QR card): per caller address.</summary>
    public const string PublicReads = "public-reads";

    /// <summary>Signed-in changes: per Clerk user, so one account scripting requests cannot hold up everyone else. Reads are not limited.</summary>
    public const string UserWrites = "user-writes";

    /// <summary>Anonymous form posts: a fixed number a minute per caller address, over that is a 429 envelope.</summary>
    public static IServiceCollection AddFormsRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = (ctx, _) =>
            {
                ctx.HttpContext.Response.Headers.RetryAfter = "60";
                return new ValueTask(Envelope.Fail(StatusCodes.Status429TooManyRequests, "Too many requests. Please wait a minute and try again.")
                    .ExecuteAsync(ctx.HttpContext));
            };
            o.AddPolicy(FormsEndpoints.RateLimitPolicy, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = Math.Max(1, Options(http).FormsPerMinute),
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
            o.AddPolicy(PublicReads, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, Options(http).CardLookupsPerMinute), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            o.AddPolicy(UserWrites, http =>
                HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method)
                    ? RateLimitPartition.GetNoLimiter("reads")
                    : RateLimitPartition.GetFixedWindowLimiter(
                        // The policy sits behind RequireAuthorization, so "sub" is there; the address is a fallback only.
                        http.User.FindFirst("sub")?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, Options(http).WritesPerMinute), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

    private static AppOptions Options(HttpContext http) => http.RequestServices.GetRequiredService<IOptions<AppOptions>>().Value;
}
