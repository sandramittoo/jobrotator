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
public sealed class ResendMailer(IServiceScopeFactory scopes, IOptions<AppOptions> options) : IMailer
{
    public async Task SendAsync(MailMessage m, CancellationToken ct)
    {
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
