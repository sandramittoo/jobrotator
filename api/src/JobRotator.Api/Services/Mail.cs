using System.Collections.Concurrent;
using JobRotator.Api.Config;
using Microsoft.Extensions.Options;
using Resend;

namespace JobRotator.Api.Services;

public record MailAttachment(string FileName, byte[] Content);

public record MailMessage(
    IReadOnlyList<string> To,
    string Subject,
    string Html,
    string Text,
    string? ReplyTo,
    IReadOnlyList<MailAttachment> Attachments);

public interface IMailer
{
    Task SendAsync(MailMessage m, CancellationToken ct);
}

/// <summary>Collects messages in memory for Development and Testing only.</summary>
public sealed class MemoryMailer : IMailer
{
    private readonly ConcurrentQueue<MailMessage> _sent = new();

    public IReadOnlyList<MailMessage> Sent => _sent.ToArray();

    public void Clear() => _sent.Clear();

    public Task SendAsync(MailMessage m, CancellationToken ct)
    {
        _sent.Enqueue(m);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Sends through Resend. A failed send throws, so each caller decides what a lost email means: the forms keep the
/// submission and mark it unsent, the offer notifier logs and moves on.
/// The mailer lives for the whole process but takes a fresh <see cref="IResend"/> (and so an HttpClient from the
/// factory) for every send, so connection handlers rotate and DNS changes are picked up.
/// </summary>
public sealed class ResendMailer(IServiceScopeFactory scopes, IOptions<AppOptions> options, ILogger<ResendMailer> log) : IMailer
{
    public async Task SendAsync(MailMessage m, CancellationToken ct)
    {
        var recipients = m.To.Where(a => !MailGuard.IsReserved(a)).ToList();
        if (recipients.Count < m.To.Count)
            log.LogInformation("Not emailing {Count} address(es) on reserved or undeliverable domains", m.To.Count - recipients.Count);
        if (recipients.Count == 0) return;
        m = m with { To = recipients };

        await using var scope = scopes.CreateAsyncScope();
        var resend = scope.ServiceProvider.GetRequiredService<IResend>();
        var message = new EmailMessage
        {
            From = options.Value.EmailFrom,
            Subject = m.Subject,
            HtmlBody = m.Html,
            TextBody = m.Text,
        };
        message.To.AddRange(m.To.Select(a => (EmailAddress)a));
        if (m.ReplyTo is { Length: > 0 } replyTo) message.ReplyTo = replyTo;
        if (m.Attachments.Count > 0)
            message.Attachments = [.. m.Attachments.Select(a => new EmailAttachment { Filename = a.FileName, Content = a.Content })];
        await resend.EmailSendAsync(message, ct);
    }
}

/// <summary>
/// Addresses nobody can receive mail at: the domains reserved for examples and tests, and our own markers for deleted people.
/// Seeded staging data and anonymised profiles therefore never cost a bounce or reach a stranger.
/// </summary>
public static class MailGuard
{
    private static readonly string[] ReservedDomains = ["example.com", "example.org", "example.net", "localhost"];
    private static readonly string[] ReservedSuffixes = [".test", ".invalid", ".example", ".localhost"];

    public static bool IsReserved(string address)
    {
        var at = address.LastIndexOf('@');
        // No "@" means no mailbox to send to. An angle-bracket address is judged on what follows its last "@".
        if (at < 0) return true;
        var domain = address[(at + 1)..].Trim().TrimEnd('>').TrimEnd('.').ToLowerInvariant();
        return domain.Length == 0
               || domain is "test" or "invalid" or "example"
               || ReservedDomains.Any(d => domain == d || domain.EndsWith("." + d, StringComparison.Ordinal))
               || ReservedSuffixes.Any(s => domain.EndsWith(s, StringComparison.Ordinal));
    }
}

public static class MailRegistration
{
    /// <summary>Wires <see cref="ResendMailer"/>. The key is required at startup outside Development and Testing, so a missing one cannot reach here in production.</summary>
    public static IServiceCollection AddResendMailer(this IServiceCollection services)
    {
        services.AddOptions<ResendClientOptions>().Configure<IOptions<AppOptions>>((o, app) =>
            o.ApiToken = app.Value.ResendApiKey ?? throw new InvalidOperationException("RESEND_API_KEY is not set."));
        services.AddHttpClient<ResendClient>();
        services.AddTransient<IResend, ResendClient>();
        services.AddSingleton<IMailer, ResendMailer>();
        return services;
    }
}
