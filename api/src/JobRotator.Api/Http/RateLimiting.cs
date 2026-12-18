using System.Threading.RateLimiting;
using JobRotator.Api.Config;
using JobRotator.Api.Endpoints;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Http;

public static class RateLimiting
{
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
                        PermitLimit = Math.Max(1, http.RequestServices.GetRequiredService<IOptions<AppOptions>>().Value.FormsPerMinute),
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
        });
}
