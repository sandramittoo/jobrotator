using System.Collections.Concurrent;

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
