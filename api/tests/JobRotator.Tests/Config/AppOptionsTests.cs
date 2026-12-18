using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using JobRotator.Api.Config;
using JobRotator.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobRotator.Tests.Config;

public class AppOptionsTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static AppOptions Valid() => new()
    {
        DatabaseUrl = "postgres://u:p@h:5432/db",
        AllowedOrigins = "https://a.test",
        SiteUrl = "https://a.test",
        ClerkIssuer = "https://clerk.test",
        ClerkAuthorizedParties = "https://a.test",
    };

    private static ValidateOptionsResult Check(AppOptions o, string env = "Testing") =>
        new AppOptionsValidator(new Env(env)).Validate(null, o);

    [Fact]
    public void Valid_testing_options_pass() => Assert.True(Check(Valid()).Succeeded);

    [Fact]
    public void Missing_database_url_fails_naming_it()
    {
        var o = Valid();
        o.DatabaseUrl = null;
        var result = Check(o);
        Assert.True(result.Failed);
        Assert.Contains("DATABASE_URL", result.FailureMessage);
    }

    [Fact]
    public void Bad_origin_fails_naming_it()
    {
        var o = Valid();
        o.AllowedOrigins = "https://a.test,not-a-url";
        var result = Check(o);
        Assert.True(result.Failed);
        Assert.Contains("not-a-url", result.FailureMessage);
    }

    [Fact]
    public void Non_http_origin_is_rejected()
    {
        var o = Valid();
        o.AllowedOrigins = "ftp://a.test";
        Assert.Contains("ftp://a.test", Check(o).FailureMessage);
    }

    [Fact]
    public void Origins_are_normalised_without_trailing_slash_or_path()
    {
        var o = Valid();
        o.AllowedOrigins = "https://a.test/, http://localhost:3000/app";
        Assert.Equal(["https://a.test", "http://localhost:3000"], o.Origins);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Deployed_environments_require_storage_and_mail_settings(string env)
    {
        var result = Check(Valid(), env);
        Assert.True(result.Failed);
        Assert.Contains("S3_BUCKET", result.FailureMessage);
        Assert.Contains("RESEND_API_KEY", result.FailureMessage);
    }

    private static AppOptions Deployed(string? secretKey, string? webhookSecret)
    {
        var o = Valid();
        o.ClerkSecretKey = "sk";
        o.ClerkWebhookSecret = "whsec";
        o.S3Bucket = "b";
        o.S3Endpoint = "https://s3.test";
        o.S3AccessKeyId = "k";
        o.S3SecretAccessKey = "s";
        o.ResendApiKey = "re";
        o.ContactInbox = "team@a.test";
        o.StripeSecretKey = secretKey;
        o.StripeWebhookSecret = webhookSecret;
        return o;
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "  ")]
    [InlineData("sk_test_x", "whsec_x")]
    public void Stripe_settings_are_both_or_neither_so_both_set_and_neither_set_pass(string? key, string? hook) =>
        Assert.True(Check(Deployed(key, hook), "Production").Succeeded);

    [Fact]
    public void A_stripe_key_without_its_webhook_secret_fails_naming_the_missing_one()
    {
        var result = Check(Deployed("sk_test_x", null), "Production");
        Assert.True(result.Failed);
        Assert.Contains("STRIPE_WEBHOOK_SECRET", result.FailureMessage);
        Assert.Contains("must be set together", result.FailureMessage);
    }

    [Fact]
    public void A_stripe_webhook_secret_without_its_key_fails_naming_the_missing_one()
    {
        var result = Check(Deployed(null, "whsec_x"), "Production");
        Assert.True(result.Failed);
        Assert.Contains("STRIPE_SECRET_KEY is missing", result.FailureMessage);
        Assert.Contains("must be set together", result.FailureMessage);
    }

    [Fact]
    public void Development_does_not_require_storage_and_mail_settings() =>
        Assert.True(Check(Valid(), "Development").Succeeded);

    [Fact]
    public void ToString_never_prints_secrets()
    {
        var o = Valid();
        o.ClerkSecretKey = "sk_secret_value";
        o.DatabaseUrl = "postgres://u:hunter2@h/db";
        Assert.DoesNotContain("sk_secret_value", o.ToString());
        Assert.DoesNotContain("hunter2", o.ToString());
    }

    [Fact]
    public void Defaults_are_applied()
    {
        var o = new AppOptions();
        Assert.Equal(8080, o.Port);
        Assert.Equal("Job Rotator <onboarding@resend.dev>", o.EmailFrom);
    }

    [Fact]
    public void Railway_url_converts_to_npgsql_connection_string() =>
        Assert.Equal("Host=h;Port=5432;Username=u;Password=p;Database=db",
            AppOptions.ToConnectionString("postgres://u:p@h:5432/db"));

    [Fact]
    public void Url_without_port_uses_5432() =>
        Assert.Equal("Host=h;Port=5432;Username=u;Password=p;Database=db",
            AppOptions.ToConnectionString("postgresql://u:p@h/db"));

    [Fact]
    public void Url_encoded_password_is_decoded_and_quoted_when_needed()
    {
        // p@ss:w/rd;"x"  encoded as Railway would hand it out
        var url = "postgres://us%40er:p%40ss%3Aw%2Frd%3B%22x%22@h.railway.internal:6543/rail%20way";
        Assert.Equal("Host=h.railway.internal;Port=6543;Username=us@er;Password=\"p@ss:w/rd;\"\"x\"\"\";Database=rail way",
            AppOptions.ToConnectionString(url));
    }

    [Fact]
    public void Plain_url_encoded_password_round_trips_through_npgsql()
    {
        var cs = AppOptions.ToConnectionString("postgres://u:a%25b%2Bc@h:5432/db");
        var parsed = new Npgsql.NpgsqlConnectionStringBuilder(cs);
        Assert.Equal("a%b+c", parsed.Password);
    }

    [Fact]
    public void Sslmode_query_is_carried_over() =>
        Assert.Equal("Host=h;Port=5432;Username=u;Password=p;Database=db;SSL Mode=require",
            AppOptions.ToConnectionString("postgres://u:p@h:5432/db?sslmode=require"));

    [Fact]
    public void Non_url_value_passes_through() =>
        Assert.Equal("Host=x;Database=y", AppOptions.ToConnectionString("Host=x;Database=y"));

    [Fact]
    public void Starting_without_database_url_fails_naming_it()
    {
        var settings = ApiFactory.Settings("unused");
        settings.Remove("DATABASE_URL");
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.ConfigureLogging(l => l.ClearProviders());
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(settings));
        });

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("DATABASE_URL", ex.Message);
    }
}
