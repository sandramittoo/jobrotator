using System.Text;
using System.Text.Json;
using JobRotator.Api.Config;
using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Http;
using JobRotator.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Webhook = Svix.Webhook;
using WebHeaderCollection = System.Net.WebHeaderCollection;

namespace JobRotator.Api.Endpoints;

/// <summary>Clerk tells us when someone changes their email or deletes their sign-in. Stripe's webhook lives with payments.</summary>
public static class WebhooksEndpoints
{
    public const string Actor = "webhook:clerk";
    public const string DeletedMember = "Deleted member";
    public const string DeletedEmployer = "Deleted employer";

    private static readonly string[] SvixHeaders = ["svix-id", "svix-timestamp", "svix-signature"];

    public static void MapWebhooks(this RouteGroupBuilder v1) =>
        // Anonymous, but nothing is read until the signature over the raw body checks out.
        v1.MapPost("/webhooks/clerk", ClerkAsync).AllowAnonymous().DisableAntiforgery();

    private static async Task<IResult> ClerkAsync(
        HttpRequest request, ClerkUserSync sync, IOptions<AppOptions> options, CancellationToken ct)
    {
        var secret = options.Value.ClerkWebhookSecret;
        if (string.IsNullOrWhiteSpace(secret)) throw new ApiException(503, "Clerk webhooks are not configured on this deployment.");
        var webhook = new Webhook(secret);

        // The signature covers the exact bytes Clerk sent, so the body is read as text and never bound to a model.
        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);

        var headers = new WebHeaderCollection();
        foreach (var name in SvixHeaders) headers.Set(name, request.Headers[name].ToString());
        try
        {
            // Svix also rejects a timestamp more than five minutes from now, which stops a captured request being replayed later.
            webhook.Verify(body, headers);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw ApiException.BadRequest("That webhook could not be verified.");
        }

        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw ApiException.BadRequest("That webhook could not be read.");
        }

        using (json)
        {
            var root = json.RootElement;
            var type = Text(root, "type");
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object || Text(data, "id") is not { Length: > 0 } clerkId)
                return Envelope.Ok();

            switch (type)
            {
                case "user.updated":
                    await sync.UpdateEmailAsync(clerkId, PrimaryEmail(data), ct);
                    break;
                case "user.deleted":
                    await sync.DeleteAsync(clerkId, ct);
                    break;
            }
        }
        return Envelope.Ok();
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The address Clerk marks as primary, or null when the payload does not say.</summary>
    private static string? PrimaryEmail(JsonElement user)
    {
        if (Text(user, "primary_email_address_id") is not { } primaryId
            || !user.TryGetProperty("email_addresses", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var entry in list.EnumerateArray())
            if (Text(entry, "id") == primaryId && Text(entry, "email_address") is { Length: > 0 } email) return email.Trim();
        return null;
    }
}

/// <summary>
/// Applies Clerk user changes to our own rows. Every method is safe to repeat, because Clerk retries a webhook until it gets a 200.
/// </summary>
public class ClerkUserSync(
    AppDbContext db, RotationEngine engine, OfferNotifier notifier, IStorage storage, TimeProvider time, ILogger<ClerkUserSync> log)
{
    /// <summary>Copies a changed primary email onto the member or employer. A person who is unknown, or whose email did not change, is skipped.</summary>
    public async Task UpdateEmailAsync(string clerkId, string? email, CancellationToken ct)
    {
        if (email is null) return;
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.ClerkUserId == clerkId, ct);
        if (account is null) return;

        if (account.MemberId is { } memberId)
        {
            var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct);
            if (member is null || !Changed(member.Email, email)) return;
            member.Email = email;
        }
        else if (account.EmployerId is { } employerId)
        {
            var employer = await db.Employers.FirstOrDefaultAsync(e => e.Id == employerId, ct);
            if (employer is null || !Changed(employer.Email, email)) return;
            employer.Email = email;
        }
        else return;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (IsUniqueViolation(ex))
        {
            // Another profile already uses this address. Clerk's own change stands; ours stays as it was, and a retry would fail the same way.
            log.LogWarning("Not copying a changed email for Clerk user {ClerkId}: another profile has it", clerkId);
        }
    }

    /// <summary>
    /// Withdraws the person's offers through the engine, then removes them. A profile nothing else points at is deleted;
    /// one a buyout points at is anonymised instead, so the buyout record stays whole.
    /// </summary>
    public async Task DeleteAsync(string clerkId, CancellationToken ct)
    {
        var account = await db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.ClerkUserId == clerkId, ct);
        if (account is null) return;
        if (account.MemberId is { } memberId) await DeleteMemberAsync(memberId, ct);
        else if (account.EmployerId is { } employerId) await DeleteEmployerAsync(employerId, ct);
        else
        {
            // An admin: the sign-in is gone, so the row goes.
            await db.Accounts.Where(a => a.ClerkUserId == clerkId).ExecuteDeleteAsync(ct);
            db.Record(time, WebhooksEndpoints.Actor, "account.delete", clerkId);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task DeleteMemberAsync(Guid memberId, CancellationToken ct)
    {
        var before = await db.Members.AsNoTracking().Where(m => m.Id == memberId).Select(m => (MemberStatus?)m.Status).FirstOrDefaultAsync(ct);
        if (before is null) return;

        // Pausing takes their offers back to the line at once. The engine rereads everything under its lock, so this is safe beside other actions.
        try
        {
            await notifier.SendAsync(await engine.SetMemberStatusAsync(memberId, MemberStatus.Paused, ct), ct);
        }
        catch (EngineException e) when (e.Error == EngineError.NotFound)
        {
            return;
        }

        var proofKeys = await db.Credentials.AsNoTracking().Where(c => c.MemberId == memberId && c.ProofKey != null).Select(c => c.ProofKey!).ToListAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Buyouts.AnyAsync(b => b.MemberId == memberId, ct))
        {
            // The account, skills, credentials, placements, line places and subscription go with the member row.
            await db.Members.Where(m => m.Id == memberId).ExecuteDeleteAsync(ct);
            db.Record(time, WebhooksEndpoints.Actor, "account.delete", $"member:{memberId}");
        }
        else
        {
            await db.Credentials.Where(c => c.MemberId == memberId).ExecuteDeleteAsync(ct);
            await db.MemberSkills.Where(s => s.MemberId == memberId).ExecuteDeleteAsync(ct);
            await db.Subscriptions.Where(s => s.MemberId == memberId).ExecuteDeleteAsync(ct);
            await db.Accounts.Where(a => a.MemberId == memberId).ExecuteDeleteAsync(ct);
            // A hired or placed person stays that way in the records; only the pause that withdrew their offers is undone.
            var status = before is MemberStatus.Hired or MemberStatus.Placed ? before.Value : MemberStatus.Paused;
            await db.Members.Where(m => m.Id == memberId).ExecuteUpdateAsync(set => set
                .SetProperty(m => m.Name, WebhooksEndpoints.DeletedMember)
                .SetProperty(m => m.Email, $"deleted+{memberId}@invalid")
                .SetProperty(m => m.Phone, "")
                .SetProperty(m => m.Headline, "")
                .SetProperty(m => m.About, "")
                .SetProperty(m => m.ReferredBy, "")
                .SetProperty(m => m.Groups, Array.Empty<Group>())
                .SetProperty(m => m.Status, status), ct);
            db.Record(time, WebhooksEndpoints.Actor, "account.anonymise", $"member:{memberId}");
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await DeleteFilesAsync(proofKeys);
    }

    private async Task DeleteEmployerAsync(Guid employerId, CancellationToken ct)
    {
        if (!await db.Employers.AnyAsync(e => e.Id == employerId, ct)) return;

        // Closing an opening takes back every offer on it; nobody should be left holding an offer from a company that is gone.
        var open = await db.Openings.AsNoTracking().Where(o => o.EmployerId == employerId && o.Status != OpeningStatus.Closed).Select(o => o.Id).ToListAsync(ct);
        foreach (var id in open)
        {
            try
            {
                await notifier.SendAsync(await engine.SetOpeningStatusAsync(id, OpeningStatus.Closed, ct), ct);
            }
            catch (EngineException e) when (e.Error == EngineError.NotFound)
            {
                // Deleted since the list was read: nothing to close.
            }
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (!await db.Buyouts.AnyAsync(b => b.EmployerId == employerId, ct))
        {
            // Openings are restricted by the employer's key, so they go first (their lines go with them).
            await db.Openings.Where(o => o.EmployerId == employerId).ExecuteDeleteAsync(ct);
            await db.Employers.Where(e => e.Id == employerId).ExecuteDeleteAsync(ct);
            db.Record(time, WebhooksEndpoints.Actor, "account.delete", $"employer:{employerId}");
        }
        else
        {
            await db.Accounts.Where(a => a.EmployerId == employerId).ExecuteDeleteAsync(ct);
            await db.Employers.Where(e => e.Id == employerId).ExecuteUpdateAsync(set => set
                .SetProperty(e => e.Name, WebhooksEndpoints.DeletedEmployer)
                .SetProperty(e => e.Contact, "")
                .SetProperty(e => e.Email, $"deleted+{employerId}@invalid"), ct);
            db.Record(time, WebhooksEndpoints.Actor, "account.anonymise", $"employer:{employerId}");
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>After the rows are gone: a file that cannot be deleted is logged and left, never a reason to fail the webhook.</summary>
    private async Task DeleteFilesAsync(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Could not delete a stored proof file of a deleted member; it is orphaned");
            }
        }
    }

    private static bool Changed(string? current, string incoming) => !string.Equals(current?.Trim(), incoming.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsUniqueViolation(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) return true;
        return false;
    }
}
