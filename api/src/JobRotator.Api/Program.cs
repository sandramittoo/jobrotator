using JobRotator.Api.Auth;
using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Domain;
using JobRotator.Api.Endpoints;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Options;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var optionsBuilder = builder.Services.AddOptions<AppOptions>().BindConfiguration("");
// The OpenAPI document generator starts the app with no settings, and the CORS setup reads them
// lazily, so there the validator is not registered at all.
if (!BuildContext.IsOpenApiGeneration)
{
    builder.Services.AddSingleton<IValidateOptions<AppOptions>, AppOptionsValidator>();
    optionsBuilder.ValidateOnStart();
}

if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddSingleton<MemoryStorage>();
    builder.Services.AddSingleton<IStorage>(sp => sp.GetRequiredService<MemoryStorage>());
    // Tests always collect mail in memory; a developer with a Resend key can send real mail from Development.
    if (builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(builder.Configuration["RESEND_API_KEY"]))
        builder.Services.AddResendMailer();
    else
    {
        builder.Services.AddSingleton<MemoryMailer>();
        builder.Services.AddSingleton<IMailer>(sp => sp.GetRequiredService<MemoryMailer>());
    }
}
else
{
    // Startup validation has already required the S3 and Resend settings here.
    builder.Services.AddSingleton<IStorage, S3Storage>();
    builder.Services.AddResendMailer();
}

builder.Services.AddSingleton(sp => DbSetup.CreateDataSource(sp.GetRequiredService<IOptions<AppOptions>>().Value.DatabaseUrl
    ?? throw new InvalidOperationException("DATABASE_URL is not set.")));
builder.Services.AddDbContext<AppDbContext>((sp, o) => DbSetup.Configure(o, sp.GetRequiredService<NpgsqlDataSource>()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<RotationEngine>();
builder.Services.AddHttpClient(ClerkHttpClient.HttpClientName, c =>
{
    c.BaseAddress = new Uri("https://api.clerk.com/v1/");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<IClerkClient, ClerkHttpClient>();
builder.Services.AddScoped<OfferNotifier>();
builder.Services.AddScoped<ClerkUserSync>();
builder.Services.AddScoped<FormSubmitter>();
// Deployed environments run payments only when the Stripe settings are set (startup validation rejects exactly one).
// Read when the gateway is first needed, so the final configuration decides.
builder.Services.AddSingleton<IStripeGateway>(sp => PaymentsAreOff(sp.GetRequiredService<IHostEnvironment>(), sp.GetRequiredService<IOptions<AppOptions>>().Value)
    ? new DisabledStripeGateway()
    : ActivatorUtilities.CreateInstance<StripeGateway>(sp));
builder.Services.AddScoped<StripeWebhookProcessor>();
builder.Services.AddValidators();

// Envelope.Ok and the OpenAPI generator read these, so the host speaks the same JSON as Json.Options.
builder.Services.ConfigureHttpJsonOptions(o => Json.Configure(o.SerializerOptions));
builder.Services.AddApiDocument();

builder.Services.AddHttpContextAccessor();
builder.Services.AddClerkAuth();
builder.Services.AddRolePolicies();

builder.Services.AddFormsRateLimit();
builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IOptions<AppOptions>>((cors, app) =>
    cors.AddDefaultPolicy(p => p.WithOrigins([.. app.Value.Origins]).AllowAnyHeader().AllowAnyMethod()));

builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 6 * 1024 * 1024);
// The test server ignores Kestrel's limit, so the form reader enforces the same ceiling itself.
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = CredentialsEndpoints.FormLimit);
if (builder.Configuration["PORT"] is { Length: > 0 } port && !builder.Environment.IsEnvironment("Testing"))
    builder.WebHost.UseUrls($"http://+:{port}");

var app = builder.Build();

if (!BuildContext.IsOpenApiGeneration && PaymentsAreOff(app.Environment, app.Services.GetRequiredService<IOptions<AppOptions>>().Value))
    app.Logger.LogInformation("Payments are disabled: STRIPE_SECRET_KEY and STRIPE_WEBHOOK_SECRET are not set.");

if (args is ["grant-admin", ..])
    return await JobRotator.Api.Commands.GrantAdmin.RunAsync(app.Services, args, Console.Out, CancellationToken.None);

if (args is ["seed", ..])
    return await JobRotator.Api.Commands.Seed.RunAsync(app.Services, args, Console.Out, CancellationToken.None);

if (args is ["worker", ..])
{
    // Railway stops a cron container with SIGTERM: cancel the pass instead of killing it mid-write.
    using var stop = new CancellationTokenSource();
    using var sigterm = System.Runtime.InteropServices.PosixSignalRegistration.Create(
        System.Runtime.InteropServices.PosixSignal.SIGTERM, ctx => { ctx.Cancel = true; stop.Cancel(); });
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
    return await JobRotator.Api.Commands.Worker.RunAsync(app.Services, stop.Token);
}

// Behind Railway's proxy the caller's address is the last X-Forwarded-For entry the proxy added; the form rate limit keys on it.
// Railway's edge is the only way in, so its hop is trusted wherever it connects from. The lists must be cleared: an
// empty collection initializer adds nothing and leaves the loopback-only defaults, which ignored the header entirely.
var forwarded = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    ForwardLimit = 1,
};
forwarded.KnownIPNetworks.Clear();
forwarded.KnownProxies.Clear();
app.UseForwardedHeaders(forwarded);

// CORS first so every response, including error envelopes, is stamped before anything can replace it.
app.UseCors();
app.UseEnvelopeErrors();
app.UseAuthentication();
// After authentication, so the per-account limit can see who is asking.
app.UseRateLimiter();
app.UseAuthorization();

var v1 = app.MapGroup("/v1");
v1.MapHealth();
v1.MapPublic();
v1.MapMembers();
v1.MapTrust();
v1.MapRotation();
v1.MapCandidates();
v1.MapOffers();
v1.MapBuyouts();
v1.MapEmployers();
v1.MapCredentials();
v1.MapAdmin();
v1.MapForms();
v1.MapPayments();
v1.MapReceipts();
v1.MapPayouts();
v1.MapWebhooks();
app.MapDomainCatalogForDocument();

// The test fixture migrates its own database, and the OpenAPI generator has no database at all.
if (!app.Environment.IsEnvironment("Testing") && !BuildContext.IsOpenApiGeneration && !app.Configuration.GetValue<bool>("SKIP_STARTUP_MIGRATIONS"))
    await StartupMigrations.ApplyAsync(app.Services);

app.Run();
return 0;

static bool PaymentsAreOff(IHostEnvironment env, AppOptions o) =>
    !env.IsDevelopment() && !env.IsEnvironment("Testing")
    && string.IsNullOrWhiteSpace(o.StripeSecretKey) && string.IsNullOrWhiteSpace(o.StripeWebhookSecret);

public partial class Program;
