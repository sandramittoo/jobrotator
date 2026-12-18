using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using JobRotator.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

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
