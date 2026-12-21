using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace JobRotator.Tests.Infrastructure;

public class ApiFactory(PostgresFixture postgres) : WebApplicationFactory<Program>
{
    public const string AllowedOrigin = "https://jobrotator.test";
    public const string ContactInbox = "team@inbox.test";

    public MemoryStorage Storage => Services.GetRequiredService<MemoryStorage>();
    public MemoryMailer Mailer => Services.GetRequiredService<MemoryMailer>();
    public FakeStripeGateway Stripe => Services.GetRequiredService<FakeStripeGateway>();
    public const string StripeWebhookSecret = "whsec_test_secret";
    /// <summary>A Svix signing secret for tests: "whsec_" plus the base64 of the key.</summary>
    public static readonly string ClerkWebhookSecret = "whsec_" + Convert.ToBase64String("test-clerk-webhook-secret-key!"u8.ToArray());
    public FakeClerkClient Clerk => Services.GetRequiredService<FakeClerkClient>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(l => l.ClearProviders());
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Settings(postgres.DatabaseUrl)));
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<IStartupFilter, ThrowingRoutes>();
            services.AddSingleton<FakeClerkClient>();
            services.AddSingleton<IClerkClient>(sp => sp.GetRequiredService<FakeClerkClient>());
            services.AddSingleton<FakeStripeGateway>();
            services.AddSingleton<IStripeGateway>(sp => sp.GetRequiredService<FakeStripeGateway>());
            // Only where the signing keys come from changes: tokens are checked against the test key
            // instead of Clerk's JWKS. Issuer, algorithm, lifetime and azp rules are the production ones.
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = TestTokens.Issuer };
                configuration.SigningKeys.Add(TestTokens.VerificationKey);
                o.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            });
        });
    }

    public static Dictionary<string, string?> Settings(string databaseUrl) => new()
    {
        ["DATABASE_URL"] = databaseUrl,
        ["ALLOWED_ORIGINS"] = $"{AllowedOrigin},https://other.jobrotator.test",
        ["SITE_URL"] = AllowedOrigin,
        ["CLERK_ISSUER"] = "https://clerk.test",
        ["CLERK_AUTHORIZED_PARTIES"] = AllowedOrigin,
        ["CONTACT_INBOX"] = ContactInbox,
        ["STRIPE_WEBHOOK_SECRET"] = StripeWebhookSecret,
        ["CLERK_WEBHOOK_SECRET"] = ClerkWebhookSecret,
        // High enough that no test trips a limiter by accident; the rate limit tests lower them.
        ["FORMS_PER_MINUTE"] = "1000",
        ["WRITES_PER_MINUTE"] = "1000",
        ["CARD_LOOKUPS_PER_MINUTE"] = "1000",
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
