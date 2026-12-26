using System.Text.Json;
using FluentValidation;
using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Endpoints;
using JobRotator.Api.Http;
using Microsoft.Extensions.Options;

namespace JobRotator.Api.Services;

/// <summary>What one form needs to be saved and emailed. <c>Email</c> is null for a form the team is not emailed about.</summary>
public record FormSpec<T>(
    string Kind,
    string SuccessMessage,
    Func<T, Dictionary<string, object?>> Payload,
    Func<T, TeamEmail?> Email);

public record TeamEmail(string Subject, IReadOnlyList<(string Label, string? Value)> Fields, string? ReplyTo);

/// <summary>
/// The path every anonymous form takes: drop bots quietly, validate, save the submission, then email the team.
/// The submission is saved first so a failed email never loses what a visitor wrote; <c>email_sent</c> records whether it went.
/// </summary>
public class FormSubmitter(
    AppDbContext db, IMailer mailer, IOptions<AppOptions> options, TimeProvider time, IServiceProvider services, ILogger<FormSubmitter> log)
{
    public async Task<IResult> SubmitAsync<T>(T input, FormSpec<T> spec, CancellationToken ct) where T : notnull, IHoneypot
    {
        // The bot is told it worked and nothing is kept.
        if (!string.IsNullOrWhiteSpace(input.JrHp)) return Envelope.Ok(new { message = spec.SuccessMessage });

        var result = await services.GetRequiredService<IValidator<T>>().ValidateAsync(input, ct);
        if (!result.IsValid) throw ApiException.Validation(ValidationFilter<T>.FieldErrors(result));

        var row = new SubmissionEntity
        {
            Id = Guid.NewGuid(),
            Kind = spec.Kind,
            Payload = JsonSerializer.Serialize(spec.Payload(input), Json.Options),
            CreatedAt = time.GetUtcNow(),
        };
        db.Submissions.Add(row);
        await db.SaveChangesAsync(ct);

        if (spec.Email(input) is { } email) await EmailTeamAsync(row, email, ct);
        return Envelope.Ok(new { message = spec.SuccessMessage });
    }

    private async Task EmailTeamAsync(SubmissionEntity row, TeamEmail email, CancellationToken ct)
    {
        if (!await SendToTeamAsync(MailTemplates.TeamNotification(email.Subject, email.Fields, email.ReplyTo), $"{row.Kind} submission {row.Id}", ct)) return;
        row.EmailSent = true;
        try
        {
            // The visitor's request may end while the email goes out; the flag should still be recorded.
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Emailed {Kind} submission {Id} but could not record that", row.Kind, row.Id);
        }
    }

    /// <summary>Emails the team inbox. True when the mailer accepted it; a failure is logged, never thrown.</summary>
    public async Task<bool> SendToTeamAsync(MailMessage message, string about, CancellationToken ct)
    {
        if (options.Value.ContactInbox is not { Length: > 0 } inbox)
        {
            log.LogWarning("CONTACT_INBOX is not set, so {About} was saved but not emailed", about);
            return false;
        }
        return await SendAsync(message with { To = [inbox] }, about, ct);
    }

    /// <summary>Sends one email. True when the mailer accepted it; a failure is logged, never thrown, since what it is about is already saved.</summary>
    public async Task<bool> SendAsync(MailMessage message, string about, CancellationToken ct)
    {
        try
        {
            await mailer.SendAsync(message, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Could not send the email about {About}", about);
            return false;
        }
    }
}
