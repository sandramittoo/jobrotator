using System.Text.Json;
using JobRotator.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace JobRotator.Api.Services;

/// <summary>Who a Clerk user is: their name, primary email and when they signed up.</summary>
public sealed record ClerkPerson(string Id, string Name, string? Email, DateTimeOffset SignedUpAt, DateTimeOffset UpdatedAt)
{
    /// <summary>Reads Clerk's user JSON, the same shape in webhooks and in GET /v1/users/{id}. Times Clerk leaves out become <paramref name="now"/>.</summary>
    public static ClerkPerson? Read(JsonElement user, DateTimeOffset now)
    {
        if (Str(user, "id") is not { Length: > 0 } id) return null;
        var name = string.Join(' ', new[] { Str(user, "first_name"), Str(user, "last_name") }
            .Select(part => part?.Trim()).Where(part => !string.IsNullOrEmpty(part)));
        return new ClerkPerson(id, name, PrimaryEmail(user), Time(user, "created_at") ?? now, Time(user, "updated_at") ?? now);
    }

    /// <summary>The address Clerk marks as primary, or null when the payload does not say.</summary>
    public static string? PrimaryEmail(JsonElement user)
    {
        if (Str(user, "primary_email_address_id") is not { } primaryId
            || !user.TryGetProperty("email_addresses", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var entry in list.EnumerateArray())
            if (Str(entry, "id") == primaryId && Str(entry, "email_address") is { Length: > 0 } email) return email.Trim();
        return null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateTimeOffset? Time(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var ms) && ms > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
}

/// <summary>Keeps the users table in step with Clerk.</summary>
public static class UserDirectory
{
    /// <summary>
    /// Adds the person, or updates them when this is news. Safe to repeat and to run twice at once. A name is never replaced
    /// by nothing: someone who signed up without one keeps the name they later typed on their profile.
    /// </summary>
    public static Task SaveUserAsync(this AppDbContext db, ClerkPerson person, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"""
            INSERT INTO users (clerk_user_id, name, email, signed_up_at, updated_at)
            VALUES ({person.Id}, {person.Name}, {person.Email}, {person.SignedUpAt.ToUniversalTime()}, {person.UpdatedAt.ToUniversalTime()})
            ON CONFLICT (clerk_user_id) DO UPDATE SET
                name = COALESCE(NULLIF(excluded.name, ''), users.name),
                email = COALESCE(excluded.email, users.email),
                signed_up_at = LEAST(users.signed_up_at, excluded.signed_up_at),
                updated_at = excluded.updated_at
            WHERE users.updated_at <= excluded.updated_at
            """, ct);

    /// <summary>For when a profile is made: Clerk's details, with the name typed on the form if Clerk has none.</summary>
    public static Task SaveUserAsync(this AppDbContext db, string clerkId, ClerkContact contact, string typedName, DateTimeOffset now, CancellationToken ct)
    {
        var person = contact.Person ?? new ClerkPerson(clerkId, "", contact.VerifiedEmail, now, now);
        return db.SaveUserAsync(person.Name.Length > 0 ? person : person with { Name = typedName.Trim() }, ct);
    }
}
