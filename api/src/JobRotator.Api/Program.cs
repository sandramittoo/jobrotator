using JobRotator.Api.Config;
using JobRotator.Api.Endpoints;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Options;
using Npgsql;

// Admin and cron commands share this binary; each arrives in its own task.
if (args.Length > 0 && args[0] is "worker" or "grant-admin" or "seed")
{
    Console.WriteLine($"{args[0]}: not implemented");
    return;
}

var builder = WebApplication.CreateBuilder(args);

var optionsBuilder = builder.Services.AddOptions<AppOptions>().BindConfiguration("");
builder.Services.AddSingleton<IValidateOptions<AppOptions>, AppOptionsValidator>();
// The OpenAPI document generator starts the app with no settings; skip validation there.
if (!BuildContext.IsOpenApiGeneration) optionsBuilder.ValidateOnStart();

if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddSingleton<MemoryStorage>();
    builder.Services.AddSingleton<IStorage>(sp => sp.GetRequiredService<MemoryStorage>());
    builder.Services.AddSingleton<MemoryMailer>();
    builder.Services.AddSingleton<IMailer>(sp => sp.GetRequiredService<MemoryMailer>());
}

builder.Services.AddSingleton(sp => NpgsqlDataSource.Create(sp.GetRequiredService<IOptions<AppOptions>>().Value.ConnectionString));

builder.Services.AddCors();
builder.Services.AddOptions<CorsOptions>().Configure<IOptions<AppOptions>>((cors, app) =>
    cors.AddDefaultPolicy(p => p.WithOrigins([.. app.Value.Origins]).AllowAnyHeader().AllowAnyMethod()));

builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 6 * 1024 * 1024);
if (builder.Configuration["PORT"] is { Length: > 0 } port && !builder.Environment.IsEnvironment("Testing"))
    builder.WebHost.UseUrls($"http://+:{port}");

var app = builder.Build();

// CORS first so every response, including error envelopes, is stamped before anything can replace it.
app.UseCors();
app.UseEnvelopeErrors();

var v1 = app.MapGroup("/v1");
v1.MapHealth();

app.Run();

public partial class Program;
