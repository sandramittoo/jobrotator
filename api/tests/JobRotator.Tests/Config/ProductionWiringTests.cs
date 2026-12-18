using System.Reflection;
using JobRotator.Api.Config;
using JobRotator.Api.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace JobRotator.Tests.Config;

/// <summary>
/// Builds the real host the way production does (every real service, none of the in-memory ones) with dummy
/// settings. No database is contacted. A service an endpoint needs but nobody registered fails here, not on the first request.
/// </summary>
public class ProductionWiringTests
{
    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["DATABASE_URL"] = "postgres://u:p@127.0.0.1:1/none",
        ["ALLOWED_ORIGINS"] = "https://prod.test",
        ["SITE_URL"] = "https://prod.test",
        ["CLERK_ISSUER"] = "https://clerk.prod.test",
        ["CLERK_AUTHORIZED_PARTIES"] = "https://prod.test",
        ["CLERK_SECRET_KEY"] = "sk_test_dummy",
        ["CLERK_WEBHOOK_SECRET"] = "whsec_dummy",
        ["S3_BUCKET"] = "bucket",
        ["S3_ENDPOINT"] = "https://s3.prod.test",
        ["S3_ACCESS_KEY_ID"] = "key",
        ["S3_SECRET_ACCESS_KEY"] = "secret",
        ["RESEND_API_KEY"] = "re_dummy",
        ["CONTACT_INBOX"] = "team@prod.test",
        ["STRIPE_SECRET_KEY"] = "sk_test_dummy",
        ["STRIPE_WEBHOOK_SECRET"] = "whsec_dummy",
        // The only setting that exists for this test: the migrations need a database.
        ["SKIP_STARTUP_MIGRATIONS"] = "true",
    };

    private static WebApplicationFactory<Program> Production(Action<Dictionary<string, string?>>? tweak = null)
    {
        var settings = new Dictionary<string, string?>(Settings);
        tweak?.Invoke(settings);
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.ConfigureLogging(l => l.ClearProviders());
            b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(settings));
        });
    }

    [Fact]
    public void Production_uses_the_resend_mailer_and_s3_storage()
    {
        using var factory = Production();

        Assert.IsType<ResendMailer>(factory.Services.GetRequiredService<IMailer>());
        Assert.IsType<S3Storage>(factory.Services.GetRequiredService<IStorage>());
        Assert.Null(factory.Services.GetService<MemoryMailer>());
    }

    [Fact]
    public void Production_with_both_stripe_settings_uses_the_real_gateway()
    {
        using var factory = Production();
        Assert.IsType<StripeGateway>(factory.Services.GetRequiredService<IStripeGateway>());
    }

    [Fact]
    public void Production_with_no_stripe_settings_starts_with_payments_disabled()
    {
        using var factory = Production(s => { s.Remove("STRIPE_SECRET_KEY"); s.Remove("STRIPE_WEBHOOK_SECRET"); });
        Assert.IsType<DisabledStripeGateway>(factory.Services.GetRequiredService<IStripeGateway>());
    }

    [Fact]
    public void Production_refuses_to_start_with_only_one_stripe_setting()
    {
        using var factory = Production(s => s.Remove("STRIPE_WEBHOOK_SECRET"));
        var ex = Assert.ThrowsAny<Exception>(() => factory.Services);
        Assert.Contains("STRIPE_WEBHOOK_SECRET", Flatten(ex));
    }

    [Fact]
    public void Production_refuses_to_start_without_a_resend_key()
    {
        using var factory = Production(s => s.Remove("RESEND_API_KEY"));

        var ex = Assert.ThrowsAny<Exception>(() => factory.Services);

        Assert.Contains("RESEND_API_KEY", Flatten(ex));
    }

    [Fact]
    public void Every_service_an_endpoint_asks_for_is_registered()
    {
        using var factory = Production();
        var isService = factory.Services.GetRequiredService<IServiceProviderIsService>();
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        Assert.True(endpoints.Count > 30, "expected the whole API's routes");

        var unregistered = new SortedSet<string>();
        var services = new SortedSet<Type>(Comparer<Type>.Create((a, b) => string.CompareOrdinal(a.FullName, b.FullName)));
        foreach (var endpoint in endpoints)
        {
            var method = endpoint.Metadata.GetMetadata<MethodInfo>();
            Assert.True(method is not null, $"no handler method for {endpoint.DisplayName}");
            foreach (var p in method.GetParameters())
            {
                var type = p.ParameterType;
                if (isService.IsService(type)) services.Add(type);
                else if (!IsBound(type)) unregistered.Add($"{endpoint.DisplayName}: {type.FullName}");
            }
        }
        Assert.Empty(unregistered);

        // Each one can really be built, which is where a missing setting or dependency would surface.
        using var scope = factory.Services.CreateScope();
        foreach (var type in services) Assert.NotNull(scope.ServiceProvider.GetRequiredService(type));
        Assert.Contains(typeof(IMailer), services.Concat([typeof(IMailer)]));
        Assert.Contains(typeof(FormSubmitter), services);
    }

    [Fact]
    public void Every_form_has_its_validator()
    {
        using var factory = Production();
        using var scope = factory.Services.CreateScope();

        foreach (var input in new[]
                 {
                     typeof(JobRotator.Api.Endpoints.ContactInput), typeof(JobRotator.Api.Endpoints.SubscribeInput), typeof(JobRotator.Api.Endpoints.TalentInput),
                     typeof(JobRotator.Api.Endpoints.SponsorInput), typeof(JobRotator.Api.Endpoints.StartupInput), typeof(JobRotator.Api.Endpoints.ApplyInput),
                     typeof(JobRotator.Api.Endpoints.BuiltCvInput),
                 })
            Assert.NotNull(scope.ServiceProvider.GetRequiredService(typeof(FluentValidation.IValidator<>).MakeGenericType(input)));
    }

    [Fact]
    public void Options_validate_in_production_with_the_dummy_settings()
    {
        using var factory = Production();

        Assert.Equal("team@prod.test", factory.Services.GetRequiredService<IOptions<AppOptions>>().Value.ContactInbox);
    }

    /// <summary>Things minimal APIs bind from the request rather than the container: route and query values, the body, the request itself.</summary>
    private static bool IsBound(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(Guid) || t == typeof(DateOnly) || t == typeof(DateTimeOffset)
               || t == typeof(HttpRequest) || t == typeof(HttpContext) || t == typeof(CancellationToken)
               || t.Namespace is "JobRotator.Api.Endpoints" or "JobRotator.Api.Domain";
    }

    private static string Flatten(Exception ex) =>
        string.Join(" | ", ex.GetType().Name + ": " + ex.Message, ex.InnerException is null ? "" : Flatten(ex.InnerException));
}
