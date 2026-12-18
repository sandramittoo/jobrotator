using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JobRotator.Tests.Infrastructure;

public class ApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    public const string AllowedOrigin = "https://jobrotator.test";

    public MemoryStorage Storage => Services.GetRequiredService<MemoryStorage>();
    public MemoryMailer Mailer => Services.GetRequiredService<MemoryMailer>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(l => l.ClearProviders());
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Settings(postgres.DatabaseUrl)));
        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, ThrowingRoutes>());
    }

    public static Dictionary<string, string?> Settings(string databaseUrl) => new()
    {
        ["DATABASE_URL"] = databaseUrl,
        ["ALLOWED_ORIGINS"] = $"{AllowedOrigin},https://other.jobrotator.test",
        ["SITE_URL"] = AllowedOrigin,
        ["CLERK_ISSUER"] = "https://clerk.jobrotator.test",
        ["CLERK_AUTHORIZED_PARTIES"] = AllowedOrigin,
    };
}

/// <summary>Test-only routes that throw, appended after the app's own pipeline so they run inside its error handling.</summary>
file sealed class ThrowingRoutes : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        next(app);
        app.Use(async (ctx, nextMiddleware) =>
        {
            switch (ctx.Request.Path.Value)
            {
                case "/__test/conflict": throw ApiException.Conflict("x");
                case "/__test/boom": throw new InvalidOperationException("secret detail");
                default: await nextMiddleware(ctx); break;
            }
        });
    };
}
