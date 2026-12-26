using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Config;

/// <summary>Settings bound from flat environment variable names.</summary>
public sealed class AppOptions
{
    public const int DefaultPort = 8080;
    /// <summary>How many anonymous form posts one address may make a minute.</summary>
    public const int DefaultFormsPerMinute = 10;
    /// <summary>How many changes one signed-in account may make a minute. Reads are not counted.</summary>
    public const int DefaultWritesPerMinute = 30;
    /// <summary>How many QR card lookups one address may make a minute.</summary>
    public const int DefaultCardLookupsPerMinute = 60;
    public const string DefaultEmailFrom = "Job Rotator <onboarding@resend.dev>";

    [ConfigurationKeyName("DATABASE_URL")] public string? DatabaseUrl { get; set; }
    [ConfigurationKeyName("ALLOWED_ORIGINS")] public string? AllowedOrigins { get; set; }
    [ConfigurationKeyName("CLERK_ISSUER")] public string? ClerkIssuer { get; set; }
    [ConfigurationKeyName("CLERK_AUTHORIZED_PARTIES")] public string? ClerkAuthorizedParties { get; set; }
    [ConfigurationKeyName("CLERK_SECRET_KEY")] public string? ClerkSecretKey { get; set; }
    [ConfigurationKeyName("CLERK_WEBHOOK_SECRET")] public string? ClerkWebhookSecret { get; set; }
    [ConfigurationKeyName("S3_BUCKET")] public string? S3Bucket { get; set; }
    [ConfigurationKeyName("S3_ENDPOINT")] public string? S3Endpoint { get; set; }
    [ConfigurationKeyName("S3_REGION")] public string? S3Region { get; set; }
    [ConfigurationKeyName("S3_ACCESS_KEY_ID")] public string? S3AccessKeyId { get; set; }
    [ConfigurationKeyName("S3_SECRET_ACCESS_KEY")] public string? S3SecretAccessKey { get; set; }
    [ConfigurationKeyName("RESEND_API_KEY")] public string? ResendApiKey { get; set; }
    [ConfigurationKeyName("EMAIL_FROM")] public string EmailFrom { get; set; } = DefaultEmailFrom;
    [ConfigurationKeyName("CONTACT_INBOX")] public string? ContactInbox { get; set; }
    [ConfigurationKeyName("STRIPE_SECRET_KEY")] public string? StripeSecretKey { get; set; }
    [ConfigurationKeyName("STRIPE_WEBHOOK_SECRET")] public string? StripeWebhookSecret { get; set; }
    /// <summary>On once Stripe Connect is switched on for the same Stripe account: members can then be paid into their own bank accounts.</summary>
    [ConfigurationKeyName("STRIPE_PAYOUTS")] public bool StripePayouts { get; set; }
    /// <summary>Development only: the address of a stand-in for Stripe, so payments can be tried with no Stripe account. Ignored anywhere else.</summary>
    [ConfigurationKeyName("STRIPE_API_BASE")] public string? StripeApiBase { get; set; }
    [ConfigurationKeyName("SITE_URL")] public string? SiteUrl { get; set; }
    [ConfigurationKeyName("FORMS_PER_MINUTE")] public int FormsPerMinute { get; set; } = DefaultFormsPerMinute;
    [ConfigurationKeyName("WRITES_PER_MINUTE")] public int WritesPerMinute { get; set; } = DefaultWritesPerMinute;
    [ConfigurationKeyName("CARD_LOOKUPS_PER_MINUTE")] public int CardLookupsPerMinute { get; set; } = DefaultCardLookupsPerMinute;
    [ConfigurationKeyName("PORT")] public int Port { get; set; } = DefaultPort;

    /// <summary>Npgsql connection string derived from <see cref="DatabaseUrl"/>.</summary>
    public string ConnectionString => ToConnectionString(
        DatabaseUrl ?? throw new InvalidOperationException("DATABASE_URL is not set."));

    /// <summary>Normalised origins (scheme + host + port) from ALLOWED_ORIGINS; invalid entries are skipped.</summary>
    public IReadOnlyList<string> Origins => ParseOrigins(AllowedOrigins).Origins;

    // Secrets must never reach logs, so printing this object prints nothing useful.
    public override string ToString() => nameof(AppOptions);

    public static (List<string> Origins, List<string> Invalid) ParseOrigins(string? value)
    {
        var origins = new List<string>();
        var invalid = new List<string>();
        foreach (var raw in (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
                origins.Add(uri.GetLeftPart(UriPartial.Authority));
            else
                invalid.Add(raw);
        }
        return (origins, invalid);
    }

    /// <summary>
    /// Converts Railway's <c>postgres://user:pass@host:port/db</c> into an Npgsql connection string.
    /// Credentials are percent-decoded. A value that is not a URL is passed through unchanged.
    /// </summary>
    public static string ToConnectionString(string databaseUrl)
    {
        if (!Uri.TryCreate(databaseUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("postgres" or "postgresql"))
            return databaseUrl;

        var userInfo = uri.UserInfo;
        var colon = userInfo.IndexOf(':');
        var user = Uri.UnescapeDataString(colon < 0 ? userInfo : userInfo[..colon]);
        var password = colon < 0 ? null : Uri.UnescapeDataString(userInfo[(colon + 1)..]);

        var sb = new StringBuilder();
        sb.Append("Host=").Append(Quote(uri.Host));
        sb.Append(";Port=").Append(uri.IsDefaultPort || uri.Port < 0 ? 5432 : uri.Port);
        if (user.Length > 0) sb.Append(";Username=").Append(Quote(user));
        if (password is not null) sb.Append(";Password=").Append(Quote(password));
        sb.Append(";Database=").Append(Quote(Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))));

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq > 0 && pair[..eq].Equals("sslmode", StringComparison.OrdinalIgnoreCase))
                sb.Append(";SSL Mode=").Append(Quote(Uri.UnescapeDataString(pair[(eq + 1)..])));
        }
        return sb.ToString();
    }

    // Npgsql connection strings need quoting when a value holds ';', '"', '=' or edge whitespace.
    private static string Quote(string value) =>
        value.IndexOfAny([';', '"', '=', '\'']) >= 0 || value != value.Trim()
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
}

public sealed class AppOptionsValidator(Microsoft.Extensions.Hosting.IHostEnvironment env) : IValidateOptions<AppOptions>
{
    public ValidateOptionsResult Validate(string? name, AppOptions o)
    {
        var failures = new List<string>();

        void Require(string key, string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) failures.Add($"{key} is required but missing.");
        }

        // Always needed, including local development and tests.
        Require("DATABASE_URL", o.DatabaseUrl);
        Require("ALLOWED_ORIGINS", o.AllowedOrigins);
        Require("SITE_URL", o.SiteUrl);
        Require("CLERK_ISSUER", o.ClerkIssuer);
        Require("CLERK_AUTHORIZED_PARTIES", o.ClerkAuthorizedParties);

        foreach (var bad in AppOptions.ParseOrigins(o.AllowedOrigins).Invalid)
            failures.Add($"ALLOWED_ORIGINS contains '{bad}', which is not an absolute http(s) URL.");

        // Real storage and mail settings are only optional where the in-memory
        // implementations are used: Development and Testing.
        if (!env.IsDevelopment() && !env.IsEnvironment("Testing"))
        {
            Require("CLERK_SECRET_KEY", o.ClerkSecretKey);
            Require("CLERK_WEBHOOK_SECRET", o.ClerkWebhookSecret);
            Require("S3_BUCKET", o.S3Bucket);
            Require("S3_ENDPOINT", o.S3Endpoint);
            Require("S3_ACCESS_KEY_ID", o.S3AccessKeyId);
            Require("S3_SECRET_ACCESS_KEY", o.S3SecretAccessKey);
            Require("RESEND_API_KEY", o.ResendApiKey);
            Require("CONTACT_INBOX", o.ContactInbox);

            // Payments are optional, but half set up is a mistake: both keys or neither.
            var hasKey = !string.IsNullOrWhiteSpace(o.StripeSecretKey);
            var hasHook = !string.IsNullOrWhiteSpace(o.StripeWebhookSecret);
            if (hasKey && !hasHook) failures.Add("STRIPE_WEBHOOK_SECRET is missing: STRIPE_SECRET_KEY and STRIPE_WEBHOOK_SECRET must be set together.");
            if (hasHook && !hasKey) failures.Add("STRIPE_SECRET_KEY is missing: STRIPE_SECRET_KEY and STRIPE_WEBHOOK_SECRET must be set together.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
